using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

/// <summary>The whole way of a ball: where it is, what it meets, how it ends.</summary>
internal static partial class FlightTests
{
    private const double Rps = 2.0 * Math.PI;
    private static readonly Flight One = new(), Two = new();

    public static void Run()
    {
        AgainstTheModel();
        Cards();
        Rims();
        Strays();
        Joints();
        Later();
        BothEnds();
        Passing();
        Cost();
    }

    private static Launch From(double x, double y, double z, double vx, double vy, double vz, double top = 0.0, double side = 0.0, HitKind kind = HitKind.Return, Side by = Side.A) =>
        new Launch { P = new V3(x, y, z), V = new V3(vx, vy, vz), W = new V3(0, top * Rps, side * Rps), By = by, Kind = kind };

    /// <summary>A stroke as people make them, some good, some wild.</summary>
    internal static Launch AnyStroke(Random random, HitKind kind = HitKind.Return)
    {
        double speed = Between(random, 3, 22), up = Between(random, -10, 25) * Math.PI / 180, side = Between(random, -14, 14) * Math.PI / 180;
        return new Launch
        {
            P = new V3(Between(random, -2.2, -1.0), Between(random, -0.6, 0.6), Between(random, 0.05, 0.6)),
            V = new V3(speed * Math.Cos(up) * Math.Cos(side), speed * Math.Cos(up) * Math.Sin(side), speed * Math.Sin(up)),
            W = new V3(Between(random, -150, 150), Between(random, -400, 700), Between(random, -300, 300)),
            By = Side.A,
            Kind = kind,
        };
    }

    /// <summary>The other end of the table: everything turned half round.</summary>
    internal static Launch Across(in Launch a) => new Launch
    {
        P = new V3(-a.P.x, -a.P.y, a.P.z), V = new V3(-a.V.x, -a.V.y, a.V.z), W = new V3(-a.W.x, -a.W.y, a.W.z), By = Sides.Other(a.By), Kind = a.Kind,
    };

    private static void AgainstTheModel()
    {
        double worst = 0.0, worstAtNet = 0.0;
        int count = 0, events = 0, cards = 0;
        foreach (string line in TableTennisTests.Data("flights.txt").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            double[] d = Array.ConvertAll(line.Split(' '), c => double.Parse(c, CultureInfo.InvariantCulture));
            var start = new Launch { P = new V3(d[0], d[1], d[2]), V = new V3(d[3], d[4], d[5]), W = new V3(d[6], d[7], d[8]), By = Side.A };
            double time = d[9] * Flight.Step;
            One.Compute(start);
            One.At(time, out V3 p, out _, out _);
            double off = (p - new V3(d[10], d[11], d[12])).Len * 1000.0;
            int bounces = 0, nets = 0;
            for (int i = 0; i < One.EventCount; i++)
            {
                FlightEvent e = One.Event(i);
                bounces += e.What == Mark.Court && e.Time <= time ? 1 : 0;
                nets += e.What == Mark.Net && e.Time <= time ? 1 : 0;
            }
            if (d[14] > 0)
            {
                worstAtNet = Math.Max(worstAtNet, off);
            }
            else
            {
                worst = Math.Max(worst, off);
            }
            events += bounces == (int)d[13] && nets == (int)d[14] ? 1 : 0;
            cards += Flight.CardOf(start, out _) == One.Card ? 1 : 0;
            count++;
        }
        Check("tennis flight: 500 strokes are where the model has them", count == 500 && worst < 1.0 && worstAtNet < 2.0, $"worst {worst:F4} mm, after the net {worstAtNet:F4} mm");
        Check("tennis flight: with the same bounces and touches of the net", events == count, $"{events} of {count}");
        Check("tennis flight: the quick look gives the same card", cards == count, $"{cards}");
    }

    private static string Story(Flight flight)
    {
        string story = "";
        for (int i = 0; i < flight.EventCount && i < 6; i++)
        {
            FlightEvent e = flight.Event(i);
            story += (i > 0 ? " " : "") + e.What + (e.On == Side.None ? "" : e.On.ToString()) + (e.IsEdge ? "!" : "");
        }
        return story;
    }

    // One ball for each way in which a stroke can end.
    private static void Cards()
    {
        void Ends(string name, Launch start, int card, string story)
        {
            One.Compute(start);
            byte quick = Flight.CardOf(start, out _);
            Two.Compute(Across(start));
            bool isTold = Story(One).StartsWith(story, StringComparison.Ordinal);
            Check($"tennis card {card}: {name}", One.Card == card && quick == card && Two.Card == card && isTold, $"card {One.Card}, quick {quick}, other end {Two.Card}: {Story(One)}");
        }
        Ends("a drive lands", From(-1.5, 0, 0.25, 7, 0, 1.4, 15), 0, "CourtB");
        Ends("over the cord and in", From(-1.5, 0, 0.158, 7, 0, 1.23), 1, "Net CourtB");
        Ends("into the own half", From(-1.5, 0, 0.25, 4, 0, -1), 2, "CourtA");
        Ends("into the net and back", From(-1.5, 0, 0.2, 7, 0, 0.7), 3, "Net CourtA");
        Ends("too long", From(-1.5, 0, 0.25, 12, 0, 2), 4, "PastB Wall");
        Ends("over the cord and out", From(-1.5, 0, 0.158, 16, 0, 0.5), 5, "Net PastB");
        Ends("against the side of the table", From(-1.2, 1.2, -0.02, 2.0, -5, 0.4), 6, "Side");
        Ends("against the wall", From(-1.5, 0, 0.3, 2, 12, 2), 9, "Wall");
        Ends("against the ceiling", From(-1.5, 0, 0.3, 3, 0, 11), 9, "Wall");
        Ends("beside the table to the floor", From(-1.5, 0.9, 0.1, 1, 1, 0), 4, "Floor");

        Ends("a serve that lands", From(-1.55, 0.15, 0.18, 5.64, 0.37, -2.0, -5, 0, HitKind.Serve), 0, "CourtA CourtB");
        Ends("a serve that touches the net", From(-1.55, 0, 0.18, 5.0, 0, -2.42, 0, 0, HitKind.Serve), 1, "CourtA Net CourtB");
        Ends("a serve twice on the own half", From(-1.55, 0, 0.18, 2.5, 0, -1.0, 0, 0, HitKind.Serve), 2, "CourtA CourtA");
        Ends("a serve into the net", From(-1.55, 0, 0.18, 9, 0, -1.27, 0, 0, HitKind.Serve), 3, "CourtA Net CourtA");
        Ends("a serve that is too long", From(-1.55, 0, 0.3, 12, 0, -5.0, 0, 0, HitKind.Serve), 4, "CourtA PastB");
        Ends("a serve that misses the own half", From(-1.55, 0, 0.25, 7, 0, 1.4, 15, 0, HitKind.Serve), 7, "CourtB");
        Ends("a serve straight into the net", From(-1.55, 0, 0.12, 7, 0, 0.8, 0, 0, HitKind.Serve), 8, "Net");

        Ends("in free play the own half may come first", From(-1.55, 0.15, 0.18, 5.64, 0.37, -2.0, -5, 0, HitKind.Free), 0, "CourtA CourtB");
        Ends("in free play it need not", From(-1.5, 0, 0.25, 7, 0, 1.4, 15, 0, HitKind.Free), 0, "CourtB");
        Ends("in free play twice is still twice", From(-1.55, 0, 0.18, 2.5, 0, -1.0, 0, 0, HitKind.Free), 2, "CourtA CourtA");
        Ends("in free play a ball that falls behind the own end is the own one", From(-1.9, 0.1, 0.33, 0.1, 0, 1.8, 0, 0, HitKind.Free), 2, "Floor");
        Ends("in free play also after the own half", From(-1.2, 0, 0.18, -0.8, 0, -1.0, 0, 0, HitKind.Free), 2, "CourtA Floor");
        Ends("in free play one that flies past the other end isn't", From(-1.5, 0, 0.25, 12, 0, 2, 0, 0, HitKind.Free), 4, "PastB Wall");
    }

    private static void Rims()
    {
        // Balls that come down past the end line by so many millimetres.
        int edges = 0, sides = 0, lost = 0;
        for (int mm = -10; mm <= 40; mm++)
        {
            double x = Ball.HalfLength + mm * 0.001, t = 0.1;
            One.Compute(From(x - 0.5 * t, 0, Ball.R + 2.0 * t + 0.5 * Ball.G * t * t, 0.5, 0, -2.0));
            FlightEvent first = One.Event(0);
            edges += first.What == Mark.Court && first.IsEdge && first.On == Side.B && One.Card == 0 ? 1 : 0;
            sides += first.What == Mark.Side ? 1 : 0;
            lost += first.What == Mark.Past && One.Card == 4 ? 1 : 0;
        }
        Check("tennis rim: a ball on the edge is good, one past it is out", edges >= 15 && edges <= 20 && sides == 0 && lost >= 15, $"{edges} on the edge, {lost} past it, {sides} on the side");

        One.Compute(From(-1.0, 1.0, -0.03, 0.5, -4, 0.2));
        Check("tennis rim: the side below the edge isn't the court", One.Card == 6 && One.Event(0).What == Mark.Side && double.IsNaN(One.Lands), Story(One));

        // Struck in the moment of the bounce: rounding may put the ball a hair into the table.
        One.Compute(From(-1.0, 0, Ball.R - 0.0002, 6, 0, 2.3));
        Two.Compute(From(-1.0, 0, Ball.R - 0.0002, 5, 0, -0.5));
        var lying = new V3(-1.0, 0, Ball.R);
        V3 still = default, noSpin = default;
        Ball.Advance(ref lying, ref still, ref noSpin, 0.004, out _, out _);
        Check("tennis rim: a ball that lies exactly on the table stays a number", lying.Len < 2.0 && still.Len < 1.0);
        Check("tennis rim: a ball struck off the table doesn't sink into it", One.Card == 0 && Two.Card == 2, $"{Story(One)} / {Story(Two)}");
    }

    // Thousands of balls from everywhere: never through the table, the net, the floor or a wall.
    private static void Strays()
    {
        var random = new Random(12);
        int count = TableTennisTests.IsLong ? 60000 : 1500, inTable = 0, throughNet = 0, outside = 0, broken = 0, rolling = 0;
        string worst = "";
        for (int i = 0; i < count; i++)
        {
            Launch start = i % 3 == 0 ? AnyStroke(random) : new Launch { P = new V3(Between(random, -2.9, 2.9), Between(random, -2.0, 2.0), Between(random, -0.7, 1.2)), V = Any(random, i % 3 == 1 ? 4 : 25), W = Any(random, 600), By = i % 2 == 0 ? Side.A : Side.B };
            if (IsInTable(start.P, 0.0))
            {
                continue;
            }
            One.Compute(start);
            V3 last = start.P;
            double deep = 0.004 + start.V.Len * 0.00025; // A touch is found at the end of a small step.
            for (int k = 1; k <= (int)(One.End / 0.002); k++)
            {
                One.At(k * 0.002, out V3 p, out V3 v, out _);
                if (!(p.Len < 10.0) || !(v.Len < 60.0))
                {
                    broken++;
                    break;
                }
                if (IsInTable(p, deep))
                {
                    inTable++;
                    worst = $"ball {i} at {k * 0.002:F3} s: {p.x:F4} {p.y:F4} {p.z:F4}";
                    break;
                }
                if (p.z < Ball.FloorHeight + Ball.R - 0.002 || Math.Abs(p.x) > Ball.WallX - Ball.R + 0.002 || Math.Abs(p.y) > Ball.WallY - Ball.R + 0.002 || p.z > Ball.Ceiling)
                {
                    outside++;
                    break;
                }
                if (last.x * p.x < 0.0 && Math.Max(p.z, last.z) < Ball.NetHeight - 0.03 && Math.Min(p.z, last.z) > 0.0 && Math.Abs(p.y) < Ball.NetHalfWidth - 0.02 && Math.Abs(last.y) < Ball.NetHalfWidth - 0.02)
                {
                    throughNet++;
                    worst = $"ball {i} at {k * 0.002:F3} s through the net: {p.x:F4} {p.y:F4} {p.z:F4}";
                    break;
                }
                last = p;
            }
            One.At(5.0, out V3 end, out V3 still, out _);
            rolling += Ball.IsOverTop(end) && end.z < Ball.R + 0.001 && still.Len == 0.0 ? 1 : 0;
        }
        Check($"tennis flight: {count} balls from everywhere stay out of the table", inTable == 0, inTable + " " + worst);
        Check("tennis flight: and don't go through the net", throughNet == 0, throughNet + " " + worst);
        Check("tennis flight: and stay in the hall", outside == 0 && broken == 0, $"{outside} outside, {broken} broken; {rolling} ended on the table");

        // The bounces of a ball that comes to rest get shorter than a step. It has to lie down instead of trembling.
        One.Compute(From(-1.0, 0, Ball.R + 0.02, 0.15, 0, 0));
        One.At(2.0, out V3 lying, out V3 rolls, out _);
        Check("tennis flight: a ball that hardly bounces any more lies down and rolls", lying.z == Ball.R && rolls.z == 0.0 && rolls.x > 0.02 && One.EventCount < 40, $"{One.EventCount} bounces, height {lying.z * 1000:F3} mm, {rolls.x:F3} m/s");
    }

    // The ball's middle inside the table, or closer to it than its own radius.
    private static bool IsInTable(V3 p, double spare)
    {
        double x = Math.Max(0.0, Math.Abs(p.x) - Ball.HalfLength), y = Math.Max(0.0, Math.Abs(p.y) - Ball.HalfWidth), z = Math.Max(0.0, Math.Max(p.z, Ball.Under - p.z));
        return Math.Sqrt(x * x + y * y + z * z) < Ball.R - spare;
    }

    // Asked every tenth of a millisecond, the ball never jumps, not even at a bounce.
    private static void Joints()
    {
        var random = new Random(5);
        double worst = 0.0, worstSpeed = 0.0;
        for (int i = 0; i < (TableTennisTests.IsLong ? 2000 : 60); i++)
        {
            One.Compute(AnyStroke(random));
            One.At(0.0, out V3 last, out V3 lastSpeed, out _);
            for (int k = 1; k <= 12000; k++)
            {
                double time = k * 0.0001;
                One.At(time, out V3 p, out V3 v, out _);
                worst = Math.Max(worst, (p - last).Len - Math.Max(v.Len, lastSpeed.Len) * 0.0001);
                last = p;
                lastSpeed = v;
            }
            for (int k = 1; k < 100; k++)
            {
                // The speed that is told is the speed at which it goes.
                double time = k * 0.0107;
                One.At(time - 1e-5, out V3 a, out V3 before, out _);
                One.At(time + 1e-5, out V3 b, out V3 after, out _);
                if (time + 1e-5 < One.End && (after - before).Len < 0.05)
                {
                    worstSpeed = Math.Max(worstSpeed, ((b - a) * (1.0 / 2e-5) - before).Len);
                }
            }
        }
        Check("tennis flight: no jump anywhere", worst < 0.0001, $"{worst * 1000:F4} mm");
        Check("tennis flight: its speed is the speed of its places", worstSpeed < 0.2, $"{worstSpeed:F3} m/s");

        Launch start = From(-1.5, 0, 0.25, 7, 0, 1.4, 15);
        One.Compute(start);
        One.At(-1.0, out V3 first, out V3 firstSpeed, out _);
        Check("tennis flight: before the hit it is at the bat", Same(first, start.P) && Same(firstSpeed, start.V));
        RollsOut();
    }

    /// <summary>After its last hop on the floor it rolls on, ever slower, until it lies still.</summary>
    private static void RollsOut()
    {
        var random = new Random(5);
        var ways = new List<double>();
        var times = new List<double>();
        int wrong = 0, atWall = 0, balls = TableTennisTests.IsLong ? 5000 : 400;
        string worst = "";
        for (int i = 0; i < balls; i++)
        {
            One.Compute(From(-1.5, Between(random, -0.8, 0.8), 0.25, Between(random, 1, 14), Between(random, -3, 3), Between(random, -1, 3), Between(random, -80, 80)));
            One.At(One.End - 1e-9, out V3 from, out _, out _);
            if (from.z > Ball.FloorHeight + Ball.R + 1e-6)
            {
                continue; // It still flies or rolls on the table when the book is full.
            }
            V3 last = from, still = default;
            double before = 9.0, lasts = 0.0;
            V3 way0 = default;
            bool isBad = false, hasTurned = false;
            for (double t = 0.0; t < 20.0; t += 0.01)
            {
                One.At(One.End + t, out V3 p, out V3 v, out _);
                still = v;
                double moved = (p - last).Len;
                // Only a wall turns it, or stops it at once when it comes straight.
                bool isTurning = V3.Dot(v, way0) < 0.9999 * v.Len * way0.Len || (v.Len == 0.0 && before > 0.01);
                hasTurned |= isTurning;
                isBad |= moved > 0.01 * before + 1e-6 || v.Len > before || Math.Abs(p.z - Ball.FloorHeight - Ball.R) > 1e-6;
                isBad |= Math.Abs(p.x) > Ball.WallX || Math.Abs(p.y) > Ball.WallY || (t > 0.0 && !isTurning && Math.Abs(moved - 0.005 * (before + v.Len)) > 1e-4);
                lasts = v.Len > 0.0 ? t : lasts;
                before = v.Len;
                way0 = v;
                last = p;
            }
            isBad |= still.Len > 0.0;
            wrong += isBad ? 1 : 0;
            atWall += hasTurned ? 1 : 0;
            worst = isBad ? $"ball {i} from {from.x:F2} {from.y:F2}" : worst;
            ways.Add((last - from).Len);
            times.Add(lasts);
        }
        ways.Sort();
        times.Sort();
        double way = ways[ways.Count / 2], time = times[times.Count / 2];
        Check("tennis flight: on the floor it rolls on, ever slower, and lies still in the end", wrong == 0 && way > 0.2 && way < 1.0 && time > 1.5 && time < 5.0 && atWall > 0,
            $"{wrong} of {ways.Count} wrong {worst}; {way:F2} m in {time:F1} s for most, {atWall} came to a wall");
    }

    private static void BothEnds()
    {
        var random = new Random(31);
        int same = 0, across = 0, count = 200;
        for (int i = 0; i < count; i++)
        {
            Launch start = AnyStroke(random, (HitKind)(i % 3));
            One.Compute(start);
            Two.Compute(start);
            bool isSame = One.Card == Two.Card && Same(One.End, Two.End) && One.EventCount == Two.EventCount, isAcross = true;
            for (double t = 0.0; t < 2.0; t += 0.0137)
            {
                One.At(t, out V3 a, out V3 av, out V3 aw);
                Two.At(t, out V3 b, out V3 bv, out V3 bw);
                isSame &= Same(a, b) && Same(av, bv) && Same(aw, bw);
            }
            Two.Compute(Across(start));
            isAcross &= One.Card == Two.Card && One.CardTime == Two.CardTime && One.EventCount == Two.EventCount;
            for (double t = 0.0; t < 2.0; t += 0.0137)
            {
                One.At(t, out V3 a, out _, out _);
                Two.At(t, out V3 b, out _, out _);
                isAcross &= a.x == -b.x && a.y == -b.y && a.z == b.z;
            }
            same += isSame ? 1 : 0;
            across += isAcross ? 1 : 0;
        }
        Check("tennis flight: the same start gives the same bits, also in a flight that was used before", same == count, $"{same} of {count}");
        Check("tennis flight: both ends of the table are the same", across == count, $"{across} of {count}");
    }

    private static void Passing()
    {
        One.Compute(From(-1.5, 0, 0.25, 7, 0, 1.4, 15));
        double at = One.PassesAt(0.15);
        One.At(at, out V3 p, out _, out _);
        Check("tennis flight: it knows when it passes the end line", at > One.Lands && Math.Abs(p.x - 1.52) < 0.001, $"lands {One.Lands:F3} s, passes {at:F3} s at {p.x:F4}");
        One.Compute(Across(From(-1.5, 0, 0.25, 7, 0, 1.4, 15)));
        Check("tennis flight: at the other end, too", Math.Abs(One.PassesAt(0.15) - at) < 1e-12);
        One.Compute(From(-1.5, 0, 0.25, 12, 0, 2));
        Check("tennis flight: a ball that is out never passes after landing", double.IsNaN(One.Lands) && double.IsNaN(One.PassesAt(0.15)) && One.Event(0).What == Mark.Past && Math.Abs(One.Event(0).Place.x - 1.39) < 1e-9);
        One.Compute(From(-0.3, 0, 0.2, 0.9, 0, 2.5));
        Check("tennis flight: a ball that dies on the table doesn't pass", One.Card == 0 && double.IsNaN(One.PassesAt(0.6)), Story(One) + $" {One.End:F2} s");
    }

    // The frame of a hit has room for this, and no garbage may be left behind.
    private static void Cost()
    {
        var random = new Random(77);
        var starts = new Launch[300];
        for (int i = 0; i < starts.Length; i++)
        {
            starts[i] = AnyStroke(random);
        }
        double worst = 0.0, sum = 0.0;
        long before = 0;
        for (int pass = 0; pass < 3; pass++)
        {
            worst = sum = 0.0;
            before = GC.CollectionCount(0);
            for (int i = 0; i < starts.Length; i++)
            {
                double best = double.MaxValue;
                for (int again = 0; again < 3; again++)
                {
                    long from = Stopwatch.GetTimestamp();
                    One.Compute(starts[i]);
                    best = Math.Min(best, (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency);
                }
                worst = Math.Max(worst, best);
                sum += best;
            }
        }
        // 0.25 and 0.55 ms in the game's own Mono. The limits are wide, because this PC may be busy with something else.
        Check("tennis flight: fast enough for the frame of a hit", sum / starts.Length < 0.6 && worst < 2.0, $"mean {sum / starts.Length:F3} ms, worst {worst:F3} ms");
        Check("tennis flight: leaves no garbage", Allocates(() =>
        {
            One.Compute(starts[0]);
            One.At(0.3, out _, out _, out _);
            Flight.CardOf(starts[1], out _);
        }) == 0);
    }

    /// <summary>Bytes that one call leaves behind, on average.</summary>
    internal static double Allocates(Action call)
    {
        AppDomain.MonitoringIsEnabled = true;
        call();
        long before = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
        const int Calls = 400;
        for (int i = 0; i < Calls; i++)
        {
            call();
        }
        // The runtime counts in blocks of 8 KB.
        long after = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
        return after - before <= 8192 ? 0.0 : (after - before) / (double)Calls;
    }
}
