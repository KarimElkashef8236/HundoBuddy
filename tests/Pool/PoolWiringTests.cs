using System;
using System.Collections;
using System.Reflection;
using HundoBuddy;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>That everything is registered, and that the settings are there.</summary>
internal static class PoolWiringTests
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private const ushort Me = 712;

    private static readonly Random Chance = new(5);

    public static void Run()
    {
        FriendCueTests.Run();
        Messages();
        Rate();
        Stream();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("pool wire: " + name, ok, detail);

    /// <summary>Keeps what a match sends.</summary>
    private sealed class Catch : IPoolLine
    {
        public StrikeMessage Struck;
        public ActMessage Acted;
        public PoolBeat Beaten;
        public string Mail;

        public void Strike(in StrikeMessage message) => Struck = message;

        public void Touches(in TouchMessage message)
        {
        }

        public void Act(in ActMessage message) => Acted = message;

        public void Beat(in PoolBeat message) => Beaten = message;

        public void Sheet(string text) => Mail = text;
    }

    /// <summary>What comes from a player goes to the match with him and to nobody else.</summary>
    private static void Messages()
    {
        var sent = new Catch();
        PoolRules rules = PoolRules.Usual(PoolGame.EightBall);
        var his = new PoolMatch(3, Side.A, Side.A, rules, Side.A, 1, sent, new MadeUpKit());
        var mine = new PoolMatch(3, Side.B, Side.B, rules, Side.A, 2, new Catch(), new MadeUpKit());
        PoolTableWord word = PoolTableWord.None;
        PoolWire.MatchWith = sender => sender == Me ? mine : null;
        PoolWire.CueOf = _ => null;
        PoolWire.OnTable = (sender, message) => word = sender == Me ? message.Word : word;
        try
        {
            his.Step(10);
            mine.Step(500);
            Seven hello = PoolCodec.Pack(new PoolTableMessage { Word = PoolTableWord.Hello });
            PoolWire.Hear(PeerEvents.PoolTable, Me, 0, hello, 500, 500);
            his.Strike(Side.A, PoolStrike.Round(new V3(1, 0, 0), 2, 0, 0, CueKind.Usual, false), 10.1, 0);
            Seven strike = PoolCodec.Pack(sent.Struck);
            PoolWire.Hear(PeerEvents.PoolStrike, Me + 1, 0, strike, 500, 500.03);
            bool isDeaf = mine.Moment == PoolMoment.Rest;
            PoolWire.Hear(PeerEvents.PoolStrike, Me, 0, strike, 500, 500.03);
            Check("a strike goes to the match with the one who struck", word == PoolTableWord.Hello && isDeaf && mine.Moment == PoolMoment.Shot
                && Math.Abs(mine.RunBegan - 500.03 + PoolStrike.TouchAt) < 1e-9);
            his.Step(10.2);
            PoolWire.Hear(PeerEvents.PoolBeat, Me, 0, PoolCodec.Pack(sent.Beaten), 501, 501);
            mine.Step(503);
            Check("a beat says that he is still there", mine.Silence is > 1.9 and < 2.1, $"{mine.Silence:0.00} s ago");
            PoolWire.Hear(PeerEvents.PoolAct, Me, 0, new Seven { A = 5 }, 503, 503);
            PoolWire.MatchWith = null;
            PoolWire.CueOf = null;
            PoolWire.OnTable = null;
            PoolWire.Hear(PeerEvents.PoolStrike, Me, 0, strike, 503, 503);
            PoolWire.Hear(PeerEvents.PoolTable, Me, 0, hello, 503, 503);
            Check("without a match nothing happens", mine.Moment != PoolMoment.Rest);
        }
        finally
        {
            PoolWire.MatchWith = null;
            PoolWire.CueOf = null;
            PoolWire.OnTable = null;
        }
    }

    private static void Rate()
    {
        string bad = "", all = "";
        foreach (int pictures in new[] { 72, 80, 90, 120, 144 })
        {
            foreach (CueState state in new[] { CueState.Planted, CueState.InBothHands })
            {
                PoolWire.Reset();
                int sent = 0;
                double longest = 0, last = 100;
                for (int i = 1; i <= pictures * 10; i++)
                {
                    double shown = 100 + (double)i / pictures;
                    if (PoolWire.IsDue(shown, state))
                    {
                        sent++;
                        longest = Math.Max(longest, shown - last);
                        last = shown;
                    }
                }
                double rate = sent / 10.0, wanted = state == CueState.Planted ? 60 : 20;
                all += $"{rate:0} ";
                bad += Math.Abs(rate - wanted) < 2 && longest < 2.1 / wanted ? "" : $"{state} at {pictures}: {rate}, {1000 * longest:0} ms apart; ";
            }
        }
        PoolWire.Reset();
        Check("sixty pictures of my cue a second while it is planted, else twenty", bad.Length == 0, bad.Length == 0 ? all : bad);
    }

    // ---------- Through Nitrox's own packets ----------

    private static void Stream()
    {
        WireTests.LoadNitrox();
        Check("Nitrox has everything for the cues", NitroxBridge.Pool.Resolve());
        Type packetType = Hooks.FindType("Nitrox.Model", "Nitrox.Model.Packets.Packet");
        packetType.GetMethod("InitSerializer", Any).Invoke(null, null);
        MethodInfo serialize = packetType.GetMethod("Serialize", Type.EmptyTypes);
        MethodInfo deserialize = packetType.GetMethod("Deserialize", new[] { typeof(byte[]) });
        object Relay(object packet) => deserialize.Invoke(null, new[] { serialize.Invoke(packet, null) });

        var ids = new byte[3][];
        float[] going = new float[21], cue = new float[7], hands = new float[7], other = new float[7];
        bool isSame = true, isWhole = true;
        for (int n = 0; n < 1000; n++)
        {
            ids[0] = NitroxBridge.Pool.Entry(PoolCodec.CueEntry, Me);
            ids[1] = NitroxBridge.Pool.Entry(PoolCodec.HandsEntry, Me);
            ids[2] = NitroxBridge.Pool.Entry(PoolCodec.OtherCueEntry, Me);
            for (int i = 0; i < 21; i++)
            {
                going[i] = Chance.Next(1 << 24); // Every whole number that a float can hold.
            }
            double head = 1e6 * Chance.NextDouble();
            int entries = 1 + n % 3;
            object packet = Relay(NitroxBridge.Pool.Packet(head, ids, going, entries));
            isWhole &= NitroxBridge.Pool.TakeStream(packet, cue, hands, other, out byte found, out ushort sender, out double gotHead,
                out bool isEmpty) && isEmpty && sender == Me && gotHead == head && found == (1 << entries) - 1;
            for (int i = 0; i < 7; i++)
            {
                isSame &= cue[i] == going[i] && (entries == 1 || hands[i] == going[7 + i]) && (entries < 3 || other[i] == going[14 + i]);
            }
        }
        Check("1,000 cues come through Nitrox's own packets to the last bit", isSame);
        Check("with their sender, their time and nothing left over", isWhole);
        ForOthers(ids, going, Relay);
        Hook(ids, Relay);
    }

    /// <summary>What must not notice any of this: real vehicles, the bats, the hands, and a friend with an older version.</summary>
    private static void ForOthers(byte[][] ids, float[] going, Func<object, object> relay)
    {
        float[] one = new float[7], two = new float[7], three = new float[7];
        object cues = NitroxBridge.Pool.Packet(1, ids, going, 2);
        object vehicle = NitroxBridge.PosePacket(Guid.NewGuid().ToByteArray(), Guid.NewGuid().ToByteArray(), new float[14], 1, ids[0], null);
        PropertyInfo data = cues.GetType().GetProperty("Data");
        int before = ((IList)data.GetValue(vehicle)).Count;
        Check("a packet with vehicles alone isn't touched",
            !NitroxBridge.Pool.TakeStream(vehicle, one, two, three, out _, out _, out _, out _) && ((IList)data.GetValue(vehicle)).Count == before);
        ((IList)data.GetValue(cues)).Insert(1, ((IList)data.GetValue(vehicle))[0]);
        object mixed = relay(cues);
        bool isTennis = NitroxBridge.Tennis.TakeStream(mixed, new[] { one, two, three, one, two }, out _, out _, out _, out _);
        bool isTaken = NitroxBridge.Pool.TakeStream(mixed, one, two, three, out byte found, out _, out _, out bool isEmpty);
        Check("the tennis leaves the cues alone, as it does in 0.7.0", !isTennis);
        Check("a real vehicle in the same packet is left for Nitrox", isTaken && found == 3 && !isEmpty
            && ((IList)data.GetValue(mixed)).Count == 1);
        byte[][] bats = { NitroxBridge.Tennis.Entry(NitroxBridge.Tennis.Bat, Me) };
        object bat = relay(NitroxBridge.Tennis.Packet(1, bats, new float[7], 1));
        bool isHand = HandCodec.IsPoseId(ids[0], out _, out _) || HandCodec.IsPoseId(ids[1], out _, out _);
        Check("and the cues leave the bats and the hands alone", !NitroxBridge.Pool.TakeStream(bat, one, two, three, out _, out _, out _, out _)
            && !isHand);
    }

    /// <summary>The hook itself, as Nitrox calls it.</summary>
    private static void Hook(byte[][] ids, Func<object, object> relay)
    {
        var friend = new FriendCue();
        PoolWire.CueOf = sender => sender == Me ? friend : null;
        try
        {
            var floats = new float[14];
            Seven cue = PoolCodec.Pack(new CueMessage { Tip = new V3(0.5, 0.25, 0.1), Way = new V3(0, 1, 0), State = CueState.Planted, Fist = 1 });
            Seven hands = PoolCodec.Pack(new HandsMessage { Bridge = new V3(1, 0.5, 0.1), Eyes = new V3(1, 1, 1), HoldsBall = true });
            Lay(cue, floats, 0);
            Lay(hands, floats, 7);
            object packet = relay(NitroxBridge.Pool.Packet(12.5, ids, floats, 2));
            bool isSkipped = !PoolWire.Process_Prefix(packet);
            double now = TennisHub.Now;
            bool isSeen = friend.TryCue(now, out CueMessage seen) && Math.Abs(seen.Tip.y - 0.25) < 0.001 && friend.TryHands(now,
                out HandsMessage his) && his.HoldsBall;
            Check("the friend's cue and hands get from the packet to his picture", isSkipped && isSeen);
            object vehicle = NitroxBridge.PosePacket(Guid.NewGuid().ToByteArray(), Guid.NewGuid().ToByteArray(), new float[14], 1, ids[0], null);
            Check("Nitrox still gets everything else, also what makes no sense", PoolWire.Process_Prefix(vehicle) && PoolWire.Process_Prefix(null)
                && PoolWire.Process_Prefix("no packet") && PoolWire.IsThere);
        }
        finally
        {
            PoolWire.CueOf = null;
        }
        MethodInfo process = Hooks.FindType("NitroxClient",
            "NitroxClient.Communication.Packets.Processors.VehicleMovementsProcessor")?.GetMethod("Process", Any);
        Check("the place of the hook is there in this Nitrox", process != null && process.GetParameters().Length >= 1);
    }

    private static void Lay(in Seven f, float[] to, int at)
    {
        to[at] = f.A;
        to[at + 1] = f.B;
        to[at + 2] = f.C;
        to[at + 3] = f.D;
        to[at + 4] = f.E;
        to[at + 5] = f.F;
        to[at + 6] = f.G;
    }
}
