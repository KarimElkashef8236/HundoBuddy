using System;
using System.Collections;
using System.Reflection;
using HundoBuddy;
using HundoBuddy.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

/// <summary>The wiring: axes, the way to the friend's game, what the panel offers, and everything else that is decided at the table.</summary>
internal static class PlaceTests
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly System.Random Chance = new(5);

    public static void Run()
    {
        CheckAxes();
        CheckGrip();
        CheckStream();
        TalkTests.Run();
        PagesTests.Run();
        QuestionTests.Run();
        KeeperTests.Run();
        EndTests.Run();
        StuckTests.Run();
        CheckKept();
        CheckWatches();
        CheckHints();
        CheckLostServes();
        CheckNumbers();
        CheckKeyOverCue();
    }

    // The model has the key 1.85 m high and 6 cm from the wall, and the upper cue 1.69 m and 12.6 cm.
    private static void CheckKeyOverCue()
    {
        var key = new Vector3(0f, 1.85f, 0.06f);
        const float CueHigh = 1.69f, CueOut = 0.126f, InReach = 0.09f;
        int fingers = 0, inReach = 0, taken = 0, grips = 0, refused = 0;
        for (int degrees = 0; degrees <= 60; degrees += 5)
        {
            for (float off = 0f; off <= 0.03f; off += 0.01f)
            {
                double up = degrees * Math.PI / 180.0;
                var way = new Vector3(0f, (float)Math.Sin(up), -(float)Math.Cos(up));
                Vector3 palm = key + new Vector3(off, 0f, 0f) - way * 0.14f;
                fingers++;
                bool isNearCue = new Vector2(palm.y - CueHigh, palm.z - CueOut).magnitude < InReach;
                inReach += isNearCue ? 1 : 0;
                taken += isNearCue && !RoomKey.PointsAt(palm, palm - way * 0.09f, key) ? 1 : 0;
            }
        }
        // A fist round the cue: the hand comes from the room, level or up to 45 degrees upwards.
        for (int degrees = 0; degrees <= 45; degrees += 5)
        {
            double up = degrees * Math.PI / 180.0;
            var way = new Vector3(0f, (float)Math.Sin(up), -(float)Math.Cos(up));
            var palm = new Vector3(0f, CueHigh, CueOut + 0.02f);
            grips++;
            refused += RoomKey.PointsAt(palm, palm - way * 0.09f, key) ? 1 : 0;
        }
        Check("tennis place: a finger on its way to the key above the cues takes no cue", taken == 0 && inReach > 5, $"{inReach} of {fingers} ways are near the cue, {taken} take it");
        Check("tennis place: and a hand that reaches for the cue under the key gets it", refused <= 3, $"{refused} of {grips} refused");
    }

    private static float Some(float most) => ((float)Chance.NextDouble() * 2f - 1f) * most;

    private static Quaternion SomeTurn()
    {
        float x = Some(1f), y = Some(1f), z = Some(1f), w = Some(1f), size = (float)Math.Sqrt(x * x + y * y + z * z + w * w);
        return new Quaternion(x / size, y / size, z / size, w / size);
    }

    private static double Gap(V3 a, V3 b) => Math.Abs(a.x - b.x) + Math.Abs(a.y - b.y) + Math.Abs(a.z - b.z);

    // ---------- Axes ----------

    private static void CheckAxes()
    {
        double back = 0, cross = 0, turned = 0;
        for (int i = 0; i < 500; i++)
        {
            var a = new Vector3(Some(3f), Some(3f), Some(3f));
            var b = new Vector3(Some(3f), Some(3f), Some(3f));
            Quaternion turn = SomeTurn();
            back = Math.Max(back, (TennisAxes.ToTable(TennisAxes.ToCourt(a)) - a).magnitude);
            V3 p = TennisAxes.ToCourt(a), q = TennisAxes.ToCourt(b);
            var product = new V3(p.y * q.z - p.z * q.y, p.z * q.x - p.x * q.z, p.x * q.y - p.y * q.x);
            cross = Math.Max(cross, Gap(product, TennisAxes.ToCourt(Vector3.Cross(a, b))));
            turned = Math.Max(turned, Gap(TennisAxes.ToCourt(turn).Turn(p), TennisAxes.ToCourt(turn * a)));
        }
        Check("tennis place: there and back is the same place", back == 0, $"{back}");
        Check("tennis place: a spin keeps its sign between the two kinds of axes", cross < 1e-4, $"{cross:0.0e0}");
        Check("tennis place: a turned bat is turned in the same way in both", turned < 1e-5, $"{turned:0.0e0}");
        V3 up = TennisAxes.ToCourt(new Vector3(0f, 1f, 0f)), along = TennisAxes.ToCourt(new Vector3(0f, 0f, 1f));
        Check("tennis place: up is up, and along the table is along the table", up.z == 1 && along.x == 1);
    }

    /// <summary>The hand of the avatar, worked out from the bat, must be a hand that holds this bat.</summary>
    private static void CheckGrip()
    {
        bool isRight = true;
        string worst = "";
        for (int i = 0; i < 200; i++)
        {
            bool isLeft = i % 2 == 0;
            Quaternion way = SomeTurn();
            var place = new Vector3(Some(2f), Some(1f), Some(2f));
            var bat = new BatPose { Place = TennisAxes.ToCourt(place), Way = TennisAxes.ToCourt(way) };
            FriendGrip.Wrist(bat, isLeft, false, out Vector3 wrist, out Quaternion hand);
            Vector3 fingers = hand * new Vector3(0f, 0f, 1f), palm = hand * new Vector3(0f, 1f, 0f);
            Vector3 tip = way * new Vector3(0f, 1f, 0f), red = way * new Vector3(0f, 0f, 1f), handle = place - tip * 0.11f;
            // The same sum as HandReach.PalmFaces, solved for the side of the thumb.
            Vector3 thumb = Vector3.Cross(palm, fingers) * (isLeft ? -1f : 1f);
            float along = Vector3.Dot(handle - wrist, fingers), into = Vector3.Dot(handle - wrist, palm);
            bool isGood = Vector3.Dot(palm, red) > 0.999f && Vector3.Dot(thumb, tip) > 0.999f && along > 0.05f && along < 0.09f && into > 0.01f && into < 0.04f;
            if (!isGood && isRight)
            {
                isRight = false;
                worst = $"left {isLeft}: palm {Vector3.Dot(palm, red):0.00}, thumb {Vector3.Dot(thumb, tip):0.00}, {along:0.000} along, {into:0.000} into";
            }
        }
        Check("tennis place: a friend's hand is closed around the handle, thumb to the blade, palm to the red side", isRight, worst);

        // The same hand with a bat in a fist and like a pen: the friend's hand has to stay where it is.
        float off = 0f;
        foreach (bool isLeft in new[] { true, false })
        {
            BatGrip fist = BatGrip.Start(isLeft), pen = fist.AsPen(isLeft);
            Vector3 At(BatGrip grip, bool isPen, out Quaternion hand)
            {
                var bat = new BatPose { Place = TennisAxes.ToCourt(grip.Blade), Way = TennisAxes.ToCourt(grip.Way) };
                FriendGrip.Wrist(bat, isLeft, isPen, out Vector3 wrist, out hand);
                return wrist;
            }
            off = Math.Max(off, (At(fist, false, out Quaternion one) - At(pen, true, out Quaternion other)).magnitude + BatGrip.Degrees(one * BatGrip.Back(other)) / 100f);
        }
        Check("tennis place: and it is the same hand when they hold it like a pen", off < 1e-3f, $"{off:0.0e0}");
    }

    // ---------- The way to the friend ----------

    private static void CheckStream()
    {
        WireTests.LoadNitrox();
        Check("tennis place: Nitrox has everything for the bats", NitroxBridge.Tennis.Resolve());
        Check("tennis place: Nitrox has everything for being told at once, and for a lost connection", NitroxBridge.Tennis.ResolveLine());
        Check("tennis place: Nitrox has everything for the walking copy", NitroxBridge.Tennis.ResolveMotor());

        Type packetType = Hooks.FindType("Nitrox.Model", "Nitrox.Model.Packets.Packet");
        packetType.GetMethod("InitSerializer", Any).Invoke(null, null);
        MethodInfo serialize = packetType.GetMethod("Serialize", Type.EmptyTypes);
        MethodInfo deserialize = packetType.GetMethod("Deserialize", new[] { typeof(byte[]) });
        object Relay(object packet) => deserialize.Invoke(null, new[] { serialize.Invoke(packet, null) });

        const ushort me = 712;
        var ids = new byte[3][];
        float[] going = new float[21], bat = new float[7], copy = new float[7], hand = new float[7];
        float[][] into = { bat, copy, hand, new float[7], new float[7] };
        bool isSame = true, isWhole = true;
        for (int n = 0; n < 2000; n++)
        {
            int kinds = n % 4; // The bat alone, with a copy, with a hand, with both.
            int entries = 0;
            ids[entries++] = NitroxBridge.Tennis.Entry(NitroxBridge.Tennis.Bat, me);
            if ((kinds & 1) != 0)
            {
                ids[entries++] = NitroxBridge.Tennis.Entry(NitroxBridge.Tennis.Copy, me);
            }
            if ((kinds & 2) != 0)
            {
                ids[entries++] = NitroxBridge.Tennis.Entry(NitroxBridge.Tennis.Hand, me);
            }
            for (int i = 0; i < entries * 7; i++)
            {
                going[i] = Chance.Next(1 << 24); // Every whole number that a float can hold.
            }
            double head = Math.Floor(Chance.NextDouble() * (1L << 53));
            object packet = Relay(NitroxBridge.Tennis.Packet(head, ids, going, entries));
            isWhole &= NitroxBridge.Tennis.TakeStream(packet, into, out byte found, out ushort sender, out double gotHead, out bool isEmpty)
                && isEmpty && sender == me && gotHead == head && found == (1 | (kinds & 1) << 1 | (kinds & 2) << 1);
            for (int i = 0; i < 7; i++)
            {
                isSame &= bat[i] == going[i] && ((kinds & 1) == 0 || copy[i] == going[7 + i]) && ((kinds & 2) == 0 || hand[i] == going[(entries - 1) * 7 + i]);
            }
        }
        Check("tennis place: 2,000 bats come through Nitrox's own packets to the last bit", isSame);
        Check("tennis place: with their sender, their number and nothing left over", isWhole);

        CheckForOnlookers(into, Relay);
        CheckForOthers(ids, going, into, Relay);
        CheckTable();
    }

    /// <summary>What a player sends for who looks on: the other end's bat and the ball, with his own bat or without it.</summary>
    private static void CheckForOnlookers(float[][] into, Func<object, object> relay)
    {
        const ushort me = 65535;
        var ids = new[]
        {
            NitroxBridge.Tennis.Entry(NitroxBridge.Tennis.OtherBat, me), NitroxBridge.Tennis.Entry(NitroxBridge.Tennis.Ball, me),
            NitroxBridge.Tennis.Entry(NitroxBridge.Tennis.Bat, me),
        };
        var going = new float[21];
        for (int i = 0; i < going.Length; i++)
        {
            going[i] = i + 0.25f;
        }
        bool isWhole = NitroxBridge.Tennis.TakeStream(relay(NitroxBridge.Tennis.Packet(5, ids, going, 3)), into, out byte found, out ushort sender, out double head,
            out bool isEmpty) && found == (1 | 8 | 16) && sender == me && head == 5 && isEmpty;
        for (int i = 0; i < 7; i++)
        {
            isWhole &= into[3][i] == going[i] && into[4][i] == going[7 + i] && into[0][i] == going[14 + i];
        }
        Check("tennis place: the other bat and the ball for who looks on come through the same packets", isWhole);
        bool isOld = false;
        foreach (byte[] id in ids)
        {
            isOld |= id[3] is >= 2 and <= 4 or >= 8 and <= 10 || NitroxBridge.Pool.TryReadId(id, out _, out _);
        }
        Check("tennis place: and nobody else's entries have their numbers", !isOld);
    }

    /// <summary>What must not notice any of this: real vehicles, the hands of HundoBuddy 0.6, and a Nitrox without HundoBuddy.</summary>
    private static void CheckForOthers(byte[][] ids, float[] going, float[][] into, Func<object, object> relay)
    {
        const ushort me = 712;
        ids[0] = NitroxBridge.Tennis.Entry(NitroxBridge.Tennis.Bat, me);
        object ours = NitroxBridge.Tennis.Packet(1, ids, going, 1);
        object vehicle = NitroxBridge.PosePacket(Guid.NewGuid().ToByteArray(), Guid.NewGuid().ToByteArray(), new float[14], 1, ids[0], null);
        PropertyInfo data = ours.GetType().GetProperty("Data");
        ((IList)data.GetValue(ours)).Insert(0, ((IList)data.GetValue(vehicle))[0]);
        ours = relay(ours);
        bool took = NitroxBridge.Tennis.TakeStream(ours, into, out byte found, out _, out _, out bool isEmpty);
        Check("tennis place: a real vehicle in the same packet is left for Nitrox",
            took && found == 1 && !isEmpty && ((IList)data.GetValue(ours)).Count == 1);

        object foreign = relay(vehicle);
        int before = ((IList)data.GetValue(foreign)).Count;
        Check("tennis place: a packet with vehicles alone isn't touched",
            !NitroxBridge.Tennis.TakeStream(foreign, into, out _, out _, out _, out _) && ((IList)data.GetValue(foreign)).Count == before);

        bool isLeftAlone = true;
        foreach (byte kind in new[] { NitroxBridge.Tennis.Bat, NitroxBridge.Tennis.Copy, NitroxBridge.Tennis.Hand })
        {
            isLeftAlone &= !HandCodec.IsPoseId(NitroxBridge.Tennis.Entry(kind, me), out _, out _);
        }
        for (byte kind = 0; kind < 5; kind++)
        {
            isLeftAlone &= !NitroxBridge.Tennis.TryReadId(HandCodec.PoseId(kind, me), out _, out _);
        }
        ids[1] = NitroxBridge.Tennis.Entry(NitroxBridge.Tennis.Copy, me);
        object bats = relay(NitroxBridge.Tennis.Packet(1, ids, going, 2));
        bool isTaken = NitroxBridge.TakePose(bats, new float[14], new float[7], out _, out _, out _, out _);
        Check("tennis place: a friend with HundoBuddy 0.6 doesn't take bats for hands, and we don't take hands for bats",
            isLeftAlone && !isTaken && ((IList)data.GetValue(bats)).Count == 2);
    }

    /// <summary>What the table says goes as an event: one byte and seven floats.</summary>
    private static void CheckTable()
    {
        bool isSame = true;
        for (int i = 0; i < 300; i++)
        {
            var sent = new TableMessage
            {
                What = (TableKind)Chance.Next(1, 8), Version = TennisTalk.Version, Spot = (byte)Chance.Next(4), Side = (Side)Chance.Next(3),
                DoesAsk = Chance.Next(2) == 0, Help = (HelpLevel)Chance.Next(3), Round = (byte)Chance.Next(4),
                MatchId = (uint)Chance.Next(1, 1 << 24), KeptMatch = (uint)Chance.Next(0, 1 << 24),
                Rules = new MatchRules
                {
                    Mode = Chance.Next(2) == 0 ? PlayMode.Match : PlayMode.Free, Serve = (ServeRules)Chance.Next(3), BestOf = (byte)(Chance.Next(4) * 2 + 1),
                    ChangeEnds = Chance.Next(2) == 0, First = (Side)Chance.Next(1, 3),
                },
            };
            isSame &= Codec.TryRead((byte)sent.What, Codec.Pack(sent), out TableMessage got) && got.What == sent.What && got.Side == sent.Side
                && got.Version == sent.Version && (sent.What != TableKind.Hello || (got.DoesAsk == sent.DoesAsk && got.Spot == sent.Spot))
                && (sent.What != TableKind.Start || (got.MatchId == sent.MatchId && got.Round == sent.Round && got.KeptMatch == sent.KeptMatch
                    && got.Rules.BestOf == sent.Rules.BestOf && got.Rules.First == sent.Rules.First && got.Rules.Mode == sent.Rules.Mode));
        }
        Check("tennis place: what the table says arrives as it was said", isSame);
    }

    // ---------- What is kept, and what is watched ----------

    private static void CheckKept()
    {
        var kept = new KeptMatch
        {
            Id = 0xabc123, NameA = "Ann|\"x\"", NameB = "Ben", Sheet = "1|2|three\n", GamesA = 1, GamesB = 0, A = 5, B = 7,
            Rules = new MatchRules { Serve = ServeRules.Easy, BestOf = 5, ChangeEnds = true, First = Side.B },
        };
        string line = kept.ToString();
        bool isSame = KeptMatch.TryRead(line, out KeptMatch got) && got.Id == kept.Id && got.NameA == kept.NameA && got.NameB == "Ben" && got.Sheet == kept.Sheet
            && got.GamesA == 1 && got.GamesB == 0 && got.A == 5 && got.B == 7 && got.Rules.BestOf == 5 && got.Rules.First == Side.B && got.Rules.ChangeEnds
            && got.Rules.Serve == ServeRules.Easy && !got.IsOver;
        Check("tennis place: a match that isn't finished is kept as it is", isSame, line);
        Check("tennis place: it is told with your points first", got.ScoreFor("Ben") == "0-1, 7:5" && got.ScoreFor("Ann|\"x\"") == "1-0, 5:7");
        Check("tennis place: and never offered to somebody who didn't play it", got.EndOf("Cat") == Side.None && got.EndOf("Ben") == Side.B);
        bool isRefused = !KeptMatch.TryRead(null, out _) && !KeptMatch.TryRead("", out _);
        for (int cut = 0; cut < line.Length - 1; cut++)
        {
            isRefused &= !KeptMatch.TryRead(line.Substring(0, cut), out KeptMatch part) || part.Sheet != kept.Sheet;
        }
        Check("tennis place: a kept match that was cut off doesn't throw", isRefused);
    }

    private static void CheckWatches()
    {
        var alarm = new AlarmWatch();
        bool isRight = !alarm.See(0, ShipNeed.None) && alarm.See(1, ShipNeed.Attack) && alarm.Need == ShipNeed.Attack && !alarm.See(1.5, ShipNeed.None);
        isRight &= !alarm.See(3, ShipNeed.Leak) && alarm.Need == ShipNeed.Attack && !alarm.See(3.5, ShipNeed.None) && !alarm.See(6, ShipNeed.None);
        isRight &= alarm.See(6.6, ShipNeed.None) && alarm.Need == ShipNeed.None && alarm.See(7, ShipNeed.Fire) && alarm.See(7.5, ShipNeed.Sinking);
        Check("tennis place: an alarm lasts until it was quiet for three seconds, and only a worse one is news", isRight);

        var head = new HeadRest();
        float now = 0f;
        bool wasOff = false, wentOff = false, cameBack = false;
        Vector3 place = Vector3.zero;
        var still = new Quaternion(0f, 0f, 0f, 1f);
        for (; now < 20f; now += 0.011f)
        {
            place += new Vector3(Some(0.001f), Some(0.001f), 0f); // As still as somebody can stand.
            head.See(now, HeadsetWatch.InUse, place, still);
            wasOff |= head.IsOff;
        }
        for (float until = now + 1.3f; now < until; now += 0.011f)
        {
            head.See(now, HeadsetWatch.InUse, place, still);
            wentOff |= head.IsOff;
        }
        head.See(now, HeadsetWatch.InUse, place + Vector3.one * 0.01f, still);
        bool isStillOff = head.IsOff;
        for (float until = now + 1.5f; now < until; now += 0.011f)
        {
            place += new Vector3(Some(0.002f), Some(0.002f), 0f);
            head.See(now, HeadsetWatch.InUse, place, still);
        }
        cameBack = !head.IsOff;
        Check("tennis place: a headset on a head is never taken for one on a table", !wasOff);
        Check("tennis place: a headset that lies still stops the match after a second, and one knock doesn't go on with it", wentOff && isStillOff);
        Check("tennis place: a second on the head, and it goes on", cameBack);
        head.See(now, HeadsetWatch.Standby, place, still);
        Check("tennis place: a headset that says itself that it is off is believed at once", head.IsOff);

        Check("tennis place: leaning over the table and stepping back is playing", StandArea.Away(new V3(-0.6, 0.3, 0.7), Side.A) < 1
            && StandArea.Away(new V3(2.9, -1.7, 0.7), Side.B) == 0);
        Check("tennis place: the other end and the far corner aren't", StandArea.IsFar(new V3(1.8, 0, 0.7), Side.A, false)
            && StandArea.IsFar(new V3(2, 3, 0.7), Side.B, false));
        Check("tennis place: leaning over to the panel isn't coming back", !StandArea.IsFar(new V3(3.9, 0, 0.7), Side.B, false)
            && StandArea.IsFar(new V3(4.1, 0, 0.7), Side.B, false) && StandArea.IsFar(new V3(3.7, 0, 0.7), Side.B, true)
            && !StandArea.IsFar(new V3(3.5, 0, 0.7), Side.B, true));

        var rate = new RateWatch();
        bool isSlow = false;
        for (int i = 0; i < 4000; i++)
        {
            isSlow |= rate.See(1 / 60.0, i % 500 >= 380 ? 90 : 60, i % 700 < 600); // Every eight seconds it is fast again.
        }
        Check("tennis place: a PC that is slow now and then isn't told off", !isSlow);
        for (int i = 0; i < 1200 && !isSlow; i++)
        {
            isSlow |= rate.See(1 / 60.0, 60, i % 100 < 60);
        }
        Check("tennis place: one that is slow all the time is, and pauses don't count", isSlow);
    }

    private static void CheckHints()
    {
        // Pictures at 90 a second: the end of the handle on its way to a button, in a stroke, and on its way back.
        var handle = new SlowHandle();
        float now = 5f, at = 0f;
        bool IsAlways(bool isSlow, float speed, float seconds)
        {
            bool isAlways = true;
            for (float until = now + seconds; now < until; now += 1f / 90f)
            {
                isAlways &= handle.IsSlow(now, new Vector3(0f, 0f, at += speed / 90f)) == isSlow;
            }
            return isAlways;
        }
        Check("tennis place: a handle that is moved to a button may press it", IsAlways(true, 0.5f, 1f));
        Check("tennis place: one that comes by in a stroke may not, nor right after it", IsAlways(false, 4f, 0.2f) && IsAlways(false, 0.3f, 0.15f));
        IsAlways(true, 0.3f, 0.1f);
        Check("tennis place: a moment later it may", IsAlways(true, 0.3f, 0.5f));

        var ready = new HintWatch.Facts
        {
            Game = GameKind.Points, Phase = HundoBuddy.Tennis.Phase.Hold, IsMyBall = true, IsReady = true, IsFriendReady = true, IsBallHeld = true, HasFreeHand = true,
        };
        HintWatch.Facts busy = ready, alone = ready, far = ready;
        busy.IsFriendReady = busy.IsBallHeld = false;
        alone.HasFreeHand = false;
        far.Game = GameKind.WarmUp;
        far.IsMyBall = far.IsBallHeld = false;
        Check("tennis place: no hint while everything is as it should be", After(ready, 60) == TennisHint.None);
        Check("tennis place: a friend who isn't ready is named after a second, not before", After(busy, 0.8) == TennisHint.None && After(busy, 1.2) == TennisHint.FriendIsBusy);
        HintWatch.Facts reading = busy, his = busy, robot = busy;
        reading.IsReady = false;
        his.IsMyBall = false;
        robot.Game = GameKind.Computer;
        Check("tennis place: but not when I am the one who isn't, when he serves, or against the computer",
            After(reading, 9) == TennisHint.None && After(his, 9) == TennisHint.None && After(robot, 9) == TennisHint.None);
        bool isTold = After(alone, 0.1) == TennisHint.ThrowBall;
        alone.HasThrown = true;
        Check("tennis place: with one controller you are told how to throw the ball up, until you have done it", isTold && After(alone, 9) == TennisHint.None);
        HintWatch.Facts match = far;
        match.Game = GameKind.Points;
        Check("tennis place: how to get the ball is said after a while, in the warm-up only",
            After(far, 4) == TennisHint.None && After(far, 6) == TennisHint.GetBall && After(match, 9) == TennisHint.None);
    }

    /// <summary>What the board says when it has been like this for so many seconds.</summary>
    private static TennisHint After(HintWatch.Facts facts, double seconds)
    {
        var hints = new HintWatch();
        hints.See(10, default);
        hints.See(10, facts);
        return hints.See(10 + seconds, facts);
    }

    /// <summary>Real matches in which A's serves go wrong, one after the other. After the fifth one the board has a word for it.</summary>
    private static void CheckLostServes()
    {
        string wrong = null;
        foreach (ServeRules rules in new[] { ServeRules.Easy, ServeRules.Normal, ServeRules.Strict })
        {
            // How many of A's serves are bad before a good one comes. B serves well, and wins or loses.
            foreach (int bad in new[] { 4, 5, 12 })
            {
                var referee = new Referee(new MatchRules { Mode = PlayMode.Match, BestOf = 5, Serve = rules, First = Side.A });
                var mine = new ServeWatch();
                var his = new ServeWatch();
                int inRow = 0, told = 0, toldHim = 0, toldAt = 0;
                for (int i = 0; i < 200 && !referee.Score.IsOver; i++)
                {
                    referee.Step(new RefereeEvent { Kind = Fact.Next });
                    Side server = referee.Score.Server, other = Sides.Other(server);
                    bool isBad = server == Side.A && inRow < bad;
                    referee.Step(new RefereeEvent { Kind = Fact.Toss, Who = server });
                    referee.Step(new RefereeEvent { Kind = Fact.Hit, Who = server, Kmh = 20 });
                    Call call = isBad ? default : referee.Step(new RefereeEvent { Kind = Fact.Court, Who = server });
                    call = referee.Step(isBad ? new RefereeEvent { Kind = Fact.Net } : new RefereeEvent { Kind = Fact.Court, Who = other });
                    call = isBad ? call : referee.Step(new RefereeEvent { Kind = Fact.Floor });
                    inRow = isBad ? inRow + 1 : server == Side.A ? 0 : inRow;
                    if (mine.See(call, Side.A, referee.Strokes, referee.LastHitter, referee.Score.Server))
                    {
                        told++;
                        toldAt = inRow;
                    }
                    toldHim += his.See(call, Side.B, referee.Strokes, referee.LastHitter, referee.Score.Server) ? 1 : 0;
                }
                bool isRight = told == (bad >= 5 ? 1 : 0) && (bad < 5 || toldAt == 5) && toldHim == 0;
                wrong ??= isRight ? null : $"{rules}, {bad} bad ones: told {told} times, after {toldAt}, the other one {toldHim} times";
            }
        }
        Check("tennis place: after five lost serves in a row the board says once that there is more help", wrong == null, wrong ?? "");
        Check("tennis place: two rubbers are named by their colour, two alike once", TennisWords.Bat(BatKind.Slow) == "slow"
            && TennisWords.Bat(new Rubbers(BatKind.Spinny, BatKind.LongPimples)) == "red spinny, black long pimples");
    }

    private static void CheckNumbers()
    {
        double good = 0, bad = 0;
        for (int i = 0; i < 30; i++)
        {
            good = TableTennis.FriendlyErrors(good, hasLostPoint: true);
            bad = TableTennis.FriendlyErrors(bad, hasLostPoint: false);
        }
        Check("tennis place: the friendly computer gets better and worse with you, within limits",
            good == 1 && bad == 3 && Math.Abs(TableTennis.FriendlyErrors(0, true) - 1.35) < 1e-9);
        double delay = 0.025;
        for (int i = 0; i < 20; i++)
        {
            delay = TableTennis.Step(delay, 0.010, 0, 0.080);
        }
        bool isMost = delay == 0.080;
        for (int i = 0; i < 20; i++)
        {
            delay = TableTennis.Step(delay, -0.010, 0, 0.080);
        }
        Check("tennis place: a delay can't be moved out of its range", isMost && delay == 0);
    }
}
