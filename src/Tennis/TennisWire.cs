using System;
using HarmonyLib;
using HundoBuddy.Halls;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// How a match gets to your friend's game and back, through Nitrox.
///
/// What must arrive goes as events, one after the other: strokes, points, questions. Bats and hands go sixty times a
/// second in a packet that may get lost, along with a copy of your last message, so that a lost event is made good before
/// the ball is there. A whole match, after a gap, goes as mail.
///
/// Everything that comes in is given to the match with that player, or to the onlooker when I only look on at him, and to
/// nobody when there is neither. Nothing here decides anything. What goes out for others who look on is CrowdLink's.
/// </summary>
internal sealed class TennisWire : ITennisLink
{
    private const string Processor = "NitroxClient.Communication.Packets.Processors.VehicleMovementsProcessor";
    private const int ForPlayers = 1 | 2 | 4, ForOnlookers = 1 | 8 | 16; // What TakeStream has found. The bat is for both.
    private const float TrySheetFor = 10f, TrySheetEvery = 0.5f;

    // What a match hears. The table's own messages go to the conductor.
    private static readonly byte[] ForTheMatch =
        { PeerEvents.TennisHit, PeerEvents.TennisSpin, PeerEvents.TennisBall, PeerEvents.TennisScore, PeerEvents.TennisClock };

    private static readonly HookGuard Guard = new("playing table tennis with a friend");
    private static readonly byte[][] Ids = new byte[3][];
    private static readonly float[] Going = new float[21];
    private static readonly float[][] Theirs = { new float[7], new float[7], new float[7], new float[7], new float[7] };
    private static bool _isHurry;
    private static string _sheet; // Not sent yet.
    private static float _sheetUntil, _nextSheet;

    /// <summary>Who is at the table, and what they want.</summary>
    public static Action<ushort, TableMessage> OnTable;

    /// <summary>The match with this player, or null.</summary>
    public static Func<ushort, TennisMatch> MatchWith;

    /// <summary>What I see of this player's game while I only look on at it, or null.</summary>
    public static Func<ushort, TennisOnlooker> OnlookerOf;

    /// <summary>"Play me", or the answer to it. For the pool, too, so it doesn't matter whether the tennis is on.</summary>
    public static Action<ushort, TableMessage> OnStepIn;

    /// <summary>Whether this Nitrox has all that a match with a friend needs. Alone you can always play.</summary>
    public static bool IsThere => Guard.On && NitroxBridge.Tennis.Resolve() && NitroxBridge.Tennis.ResolveLine();

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.TennisTable, HeardTable);
        foreach (byte type in ForTheMatch)
        {
            byte mine = type;
            PeerEvents.Listen(type, (sender, data, position, rotation) => Heard(mine, sender, data, position, rotation));
        }
        PeerEvents.Listen(Codec.SeenEvent, HeardSeen);
        PeerMail.Listen(PeerMail.Tennis, HeardSheet);
        Hooks.Add(Hooks.Client, Processor, "Process", typeof(TennisWire), prefix: nameof(Process_Prefix), priority: Priority.First);
    }

    // ---------- Sending ----------

    /// <summary>Tells everybody. False when nobody is there to hear it.</summary>
    public static bool SendTable(in TableMessage message) => Send(PeerEvents.TennisTable, (byte)message.What, Codec.Pack(message));

    /// <summary>For everybody who looks on at my game.</summary>
    internal static void SendSeen(SeenKind kind, in Seven floats) => Send(Codec.SeenEvent, (byte)kind, floats);

    private static bool Send(byte type, byte data, in Seven f) =>
        PeerEvents.Send(type, data, new Vector3(f.A, f.B, f.C), new Quaternion(f.D, f.E, f.F, f.G));

    public void Event(byte type, byte data, in Seven floats, bool isUrgent)
    {
        Send(type, data, floats);
        if (isUrgent)
        {
            NitroxBridge.Tennis.WakeNetwork();
            _isHurry = true; // The packet with the bat and the copy comes right after this.
        }
    }

    public void Stream(double head, in Seven bat, bool hasCopy, in Seven copy, bool hasHand, in Seven hand)
    {
        if (!NitroxBridge.InSession(out ushort me))
        {
            return;
        }
        int entries = 0;
        Add(Ids, Going, NitroxBridge.Tennis.Bat, me, bat, ref entries);
        if (hasCopy)
        {
            Add(Ids, Going, NitroxBridge.Tennis.Copy, me, copy, ref entries);
        }
        if (hasHand)
        {
            Add(Ids, Going, NitroxBridge.Tennis.Hand, me, hand, ref entries);
        }
        NitroxBridge.Tennis.SendStream(head, Ids, Going, entries);
        if (_isHurry)
        {
            _isHurry = false;
            NitroxBridge.Tennis.WakeNetwork();
        }
    }

    internal static void Add(byte[][] ids, float[] going, byte type, ushort me, in Seven f, ref int entries)
    {
        int at = entries * 7;
        ids[entries++] = NitroxBridge.Tennis.Entry(type, me);
        going[at] = f.A;
        going[at + 1] = f.B;
        going[at + 2] = f.C;
        going[at + 3] = f.D;
        going[at + 4] = f.E;
        going[at + 5] = f.F;
        going[at + 6] = f.G;
    }

    /// <summary>Only the newest one counts, so one that is still waiting is dropped.</summary>
    public void Sheet(string text)
    {
        _sheet = MailCodec.Pack(text); // There are names in it, which a mail can't carry as they are.
        _sheetUntil = Time.unscaledTime + TrySheetFor;
        _nextSheet = 0f;
        PeerMail.Drop(PeerMail.Tennis);
        Tick();
    }

    /// <summary>
    /// Every frame. Who can read mail is only looked up once a second, so right after a friend came back nobody can, and a
    /// sheet has to be offered again.
    /// </summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (_sheet == null || now < _nextSheet)
        {
            return;
        }
        _nextSheet = now + TrySheetEvery;
        if (PeerMail.Send(PeerMail.Tennis, _sheet) || now > _sheetUntil)
        {
            _sheet = null;
        }
    }

    public static void Reset()
    {
        _sheet = null;
        _isHurry = false;
    }

    // ---------- Hearing ----------

    // Errors are counted here. PeerEvents and PeerMail would count them as well, but they only stop listening, and a match
    // whose messages nobody reads any more would stand still without a word. Like this IsThere says no, and it ends.
    private static void HeardTable(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            if (Codec.TryRead(data, ToSeven(position, rotation), out TableMessage message))
            {
                (message.What is TableKind.WantsIn or TableKind.PlayMe ? OnStepIn : OnTable)?.Invoke(sender, message);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void Heard(byte type, ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            MatchWith?.Invoke(sender)?.OnEvent(type, data, ToSeven(position, rotation), TennisHub.Now);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void HeardSeen(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            if ((SeenKind)data == SeenKind.Room)
            {
                RoomTalk.Hear(sender, ToSeven(position, rotation), TennisHub.Now);
                return;
            }
            OnlookerOf?.Invoke(sender)?.OnEvent((SeenKind)data, ToSeven(position, rotation), TennisHub.Now);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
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
            if (MatchWith?.Invoke(sender) is TennisMatch match && MailCodec.Unpack(text) is string sheet)
            {
                match.OnSheet(sheet, TennisHub.Now);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // Prefix on NitroxClient...VehicleMovementsProcessor.Process. Takes the bats out and leaves everything else in it for
    // Nitrox and for whoever comes after this. Skips them only when nothing else was in the packet.
    public static bool Process_Prefix(object __0)
    {
        if (!Guard.On)
        {
            return true;
        }
        try
        {
            if (!NitroxBridge.Tennis.TakeStream(__0, Theirs, out byte found, out ushort sender, out double head, out bool isEmpty))
            {
                return true;
            }
            if ((found & ForPlayers) != 0 && MatchWith?.Invoke(sender) is TennisMatch match)
            {
                match.OnStream(head, (found & 1) != 0, ToSeven(Theirs[0]), (found & 2) != 0, ToSeven(Theirs[1]),
                    (found & 4) != 0, ToSeven(Theirs[2]), TennisHub.Now + TennisHub.Lead);
            }
            else if ((found & ForOnlookers) != 0 && OnlookerOf?.Invoke(sender) is TennisOnlooker onlooker)
            {
                onlooker.OnStream(head, (found & 1) != 0, ToSeven(Theirs[0]), (found & 8) != 0, ToSeven(Theirs[3]),
                    (found & 16) != 0, ToSeven(Theirs[4]), TennisHub.Now + TennisHub.Lead);
            }
            return !isEmpty;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
    }

    internal static Seven ToSeven(float[] f) => new Seven { A = f[0], B = f[1], C = f[2], D = f[3], E = f[4], F = f[5], G = f[6] };

    private static Seven ToSeven(Vector3 p, Quaternion r) => new Seven { A = p.x, B = p.y, C = p.z, D = r.x, E = r.y, F = r.z, G = r.w };
}
