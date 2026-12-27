using System;
using System.Collections.Generic;
using HarmonyLib;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// How all of this gets to the friend's game, through Nitrox: strikes and wishes as events, results as mail, cues and
/// hands with the movements. The counterpart of TennisWire, with its own numbers beside it. It decides nothing.
/// </summary>
internal sealed class PoolWire : IPoolLine, IPoolCrowd
{
    private const string Processor = "NitroxClient.Communication.Packets.Processors.VehicleMovementsProcessor";
    private const float TrySheetFor = 10f, TrySheetEvery = 0.5f;
    private const int MostSheets = 4;

    // Seconds between two pictures of my cue: while it is planted, and else.
    private static double _planted = 1 / 60.0, _other = 1 / 20.0;

    private static readonly HookGuard Guard = new("playing pool with a friend");
    private static readonly byte[][] Ids = new byte[3][];
    private static readonly float[] Going = new float[21], TheirCue = new float[7], TheirHands = new float[7], TheirOther = new float[7];
    private static readonly Queue<string> Sheets = new(); // Not sent yet.
    private static float _sheetUntil, _nextSheet;
    private static double _nextStream;
    private static byte _sequence;

    public static Action<ushort, PoolTableMessage> OnTable;

    /// <summary>The match with this player and his cue, or null. The cue also when I only look on.</summary>
    public static Func<ushort, PoolMatch> MatchWith;
    public static Func<ushort, FriendCue> CueOf;

    /// <summary>While I look on: whoever sees what this player plays. Null: nobody does.</summary>
    public static PoolOnlooker Onlooker;

    /// <summary>This Nitrox has all that a match with a friend needs.</summary>
    public static bool IsThere => Guard.On && NitroxBridge.Pool.Resolve();

    /// <summary>Listens to events, mail and movements. Before the hooks are installed.</summary>
    public static void Register()
    {
        Listen(PeerEvents.PoolTable);
        Listen(PeerEvents.PoolStrike);
        Listen(PeerEvents.PoolAct);
        Listen(PeerEvents.PoolBeat);
        Listen(PeerEvents.PoolTouches);
        Listen(PeerEvents.PoolSeen);
        PeerMail.Listen(PeerMail.Pool, HeardSheet);
        PeerMail.Listen(PeerMail.PoolSeen, HeardSeen);
        Hooks.Add(Hooks.Client, Processor, "Process", typeof(PoolWire), prefix: nameof(Process_Prefix), priority: Priority.First);
    }

    private static void Listen(byte type) =>
        PeerEvents.Listen(type, (sender, data, position, rotation) => Heard(type, sender, data, position, rotation));

    // ---------- Sending ----------

    /// <summary>Tells everybody. False when nobody is there to hear it.</summary>
    public static bool SendTable(in PoolTableMessage message) => Send(PeerEvents.PoolTable, 0, PoolCodec.Pack(message));

    private static bool Send(byte type, byte data, in Seven f) =>
        PeerEvents.Send(type, data, new Vector3(f.A, f.B, f.C), new Quaternion(f.D, f.E, f.F, f.G));

    public void Strike(in StrikeMessage message)
    {
        Send(PeerEvents.PoolStrike, 0, PoolCodec.Pack(message));
        NitroxBridge.Tennis.WakeNetwork(); // His balls begin to run a tenth of a second later at the most.
    }

    public void Touches(in TouchMessage message)
    {
        Seven floats = PoolCodec.Pack(message, out byte data);
        Send(PeerEvents.PoolTouches, data, floats);
        NitroxBridge.Tennis.WakeNetwork();
    }

    public void Act(in ActMessage message) => Send(PeerEvents.PoolAct, 0, PoolCodec.Pack(message));

    public void Beat(in PoolBeat message) => Send(PeerEvents.PoolBeat, 0, PoolCodec.Pack(message));

    /// <summary>
    /// Who can read mail is only looked up once a second, so right after a friend came back nobody can. Then it waits here,
    /// and the next ones behind it.
    /// </summary>
    public void Sheet(string text)
    {
        if (text == null)
        {
            return;
        }
        if (Sheets.Count >= MostSheets)
        {
            Sheets.Dequeue();
        }
        Sheets.Enqueue(text);
        _sheetUntil = Time.unscaledTime + TrySheetFor;
        _nextSheet = 0f;
        Tick();
    }

    // For those who only look on. Players don't read any of it, so it can't get into a match.
    public void Struck(in StrikeMessage message, double at)
    {
        StrikeMessage seen = message;
        seen.At = Stamp(at);
        Send(PeerEvents.PoolSeen, 0, PoolCodec.Pack(seen, PeerEvents.PoolSeen));
        NitroxBridge.Tennis.WakeNetwork();
    }

    public void Touched(in TouchMessage message)
    {
        Seven floats = PoolCodec.Pack(message, out byte data, PeerEvents.PoolSeen);
        Send(PeerEvents.PoolSeen, data, floats);
    }

    /// <summary>One at a time, or on a bad line they would be in the way of a match. When it gets lost he asks again.</summary>
    public void Lies(string text)
    {
        PeerMail.Drop(PeerMail.PoolSeen);
        PeerMail.Send(PeerMail.PoolSeen, text);
    }

    /// <summary>My cue and hands, as often as the state needs it. Only while a friend is at the table or looks on.</summary>
    /// <param name="shown">The time that goes with them. <see cref="Stamp"/> of the strike is on the same clock.</param>
    /// <param name="hasOther">Somebody looks on, so he gets the other cue as well: the computer's, or the friend's as I see it.</param>
    public static void Stream(double shown, in CueMessage cue, in HandsMessage hands, bool hasOther, in CueMessage other)
    {
        bool isOthersShot = hasOther && other.State is CueState.Planted or CueState.OnRest;
        if (!IsDue(shown, isOthersShot ? other.State : cue.State) || !NitroxBridge.InSession(out ushort me))
        {
            return;
        }
        _sequence++;
        CueMessage myCue = cue;
        HandsMessage myHands = hands;
        myCue.Sequence = myHands.Sequence = _sequence;
        Ids[0] = NitroxBridge.Pool.Entry(PoolCodec.CueEntry, me);
        Ids[1] = NitroxBridge.Pool.Entry(PoolCodec.HandsEntry, me);
        Lay(PoolCodec.Pack(myCue), 0);
        Lay(PoolCodec.Pack(myHands), 7);
        if (hasOther)
        {
            Ids[2] = NitroxBridge.Pool.Entry(PoolCodec.OtherCueEntry, me);
            Lay(PoolCodec.Pack(other, PoolCodec.OtherCueEntry), 14);
        }
        NitroxBridge.Pool.SendStream(shown, Ids, Going, hasOther ? 3 : 2);
    }

    /// <summary>
    /// Pictures come 72 to 120 times a second. What is left of a step counts for the next one, so that it is sixty times on
    /// average and not thirty-six.
    /// </summary>
    internal static bool IsDue(double shown, CueState state)
    {
        double every = state is CueState.Planted or CueState.OnRest ? _planted : _other;
        if (shown < _nextStream && _nextStream - shown <= _other)
        {
            return false;
        }
        _nextStream = Math.Min(shown + every, Math.Max(_nextStream + every, shown + 0.25 * every));
        return true;
    }

    private static void Lay(in Seven f, int at)
    {
        Going[at] = f.A;
        Going[at + 1] = f.B;
        Going[at + 2] = f.C;
        Going[at + 3] = f.D;
        Going[at + 4] = f.E;
        Going[at + 5] = f.F;
        Going[at + 6] = f.G;
    }

    public static int Stamp(double shown) => (int)((long)Math.Floor(shown * 1000) & 0xFFFF);

    /// <summary>Every frame.</summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (Sheets.Count == 0 || now < _nextSheet)
        {
            return;
        }
        _nextSheet = now + TrySheetEvery;
        while (Sheets.Count > 0 && (PeerMail.Send(PeerMail.Pool, Sheets.Peek()) || now > _sheetUntil))
        {
            Sheets.Dequeue();
        }
    }

    public static void Reset()
    {
        Sheets.Clear();
        _nextStream = 0;
    }

    // ---------- Hearing ----------

    // Errors are counted here. PeerEvents and PeerMail would count them as well, but they only stop listening, and a match
    // whose messages nobody reads any more would stand still without a word. Like this IsThere says no, and it ends.
    private static void Heard(byte type, ushort sender, byte data, Vector3 p, Quaternion r)
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            double now = TennisHub.Now;
            Hear(type, sender, data, new Seven { A = p.x, B = p.y, C = p.z, D = r.x, E = r.y, F = r.z, G = r.w }, now, now + TennisHub.Lead);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <param name="shown">When the next picture is seen.</param>
    internal static void Hear(byte type, ushort sender, byte data, in Seven floats, double now, double shown)
    {
        if (type == PeerEvents.PoolTable)
        {
            if (PoolCodec.TryRead(floats, out PoolTableMessage message))
            {
                OnTable?.Invoke(sender, message);
            }
            return;
        }
        if (type == PeerEvents.PoolSeen)
        {
            Onlooker?.Hear(sender, data, floats, shown);
            return;
        }
        PoolMatch match = MatchWith?.Invoke(sender);
        if (match == null)
        {
            return;
        }
        switch (type)
        {
            case PeerEvents.PoolStrike when PoolCodec.TryRead(floats, out StrikeMessage strike):
                match.Hear(strike, CueOf?.Invoke(sender)?.SeenAt(strike.At, shown) ?? shown);
                break;
            case PeerEvents.PoolTouches when PoolCodec.TryRead(data, floats, out TouchMessage touches):
                match.Hear(touches);
                break;
            case PeerEvents.PoolAct when PoolCodec.TryRead(floats, out ActMessage act):
                match.Hear(act);
                break;
            case PeerEvents.PoolBeat when PoolCodec.TryRead(floats, out PoolBeat beat):
                match.Hear(beat, now);
                break;
        }
    }

    private static void HeardSheet(ushort sender, string text)
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            MatchWith?.Invoke(sender)?.HearSheet(text);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void HeardSeen(ushort sender, string text)
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            Onlooker?.HearSheet(sender, text);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // Prefix on NitroxClient...VehicleMovementsProcessor.Process, beside that of the tennis. Takes the cues out and leaves
    // everything else in it for Nitrox and for whoever comes after this. Skips them only when nothing else was in the packet.
    public static bool Process_Prefix(object __0)
    {
        if (!Guard.On)
        {
            return true;
        }
        try
        {
            if (!NitroxBridge.Pool.TakeStream(__0, TheirCue, TheirHands, TheirOther, out byte found, out ushort sender, out double head,
                out bool isEmpty))
            {
                return true;
            }
            FriendCue friend = CueOf?.Invoke(sender);
            if (friend != null && (found & 1) != 0 && PoolCodec.TryRead(TennisWire.ToSeven(TheirCue), out CueMessage cue))
            {
                friend.Hear(head, cue, TennisHub.Now);
            }
            if (friend != null && (found & 2) != 0 && PoolCodec.TryRead(TennisWire.ToSeven(TheirHands), out HandsMessage hands))
            {
                friend.Hear(head, hands, TennisHub.Now);
            }
            FriendCue other = (found & 4) != 0 ? Onlooker?.OtherCueOf(sender) : null;
            if (other != null && PoolCodec.TryRead(TennisWire.ToSeven(TheirOther), out CueMessage otherCue, PoolCodec.OtherCueEntry))
            {
                other.Hear(head, otherCue, TennisHub.Now);
            }
            return !isEmpty;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
    }
}
