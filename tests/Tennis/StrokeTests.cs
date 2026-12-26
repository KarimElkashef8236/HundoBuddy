using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

/// <summary>From the contact to the ball: the bats, the guard against a jump of the tracking, and the help.</summary>
internal static class StrokeTests
{
    public static void Run()
    {
        Returns();
        ServesThatFail();
        Limits();
        Bats();
        Fleeing();
        Resting();
        Guard();
    }

    private struct Case
    {
        public Launch Start;
        public string Player;
        public bool Lands, Little, Lot; // In the model.
    }

    private static List<Case> Read(string name, Side by, HitKind kind)
    {
        var all = new List<Case>();
        foreach (string line in TableTennisTests.Data(name).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] c = line.Split(' ');
            double D(int i) => double.Parse(c[i], CultureInfo.InvariantCulture);
            all.Add(new Case
            {
                Player = c[0],
                Start = new Launch { P = new V3(D(1), D(2), D(3)), V = new V3(D(4), D(5), D(6)), W = new V3(D(7), D(8), D(9)), By = by, Kind = kind },
                Lands = c[10][0] == '1', Little = c[10][1] == '1', Lot = c[10][2] == '1',
            });
        }
        return all;
    }

    // The strokes and serves of the model again. The shares that land with and without help have to come out the same.
    private static void Compare(string what, List<Case> cases, Func<byte, bool> lands)
    {
        foreach (string player in Players(cases))
        {
            int count = 0, same = 0;
            int[] here = new int[3], there = new int[3];
            foreach (Case one in cases)
            {
                if (one.Player != player)
                {
                    continue;
                }
                count++;
                bool plain = lands(Flight.CardOf(one.Start, out _)), little = Helped(one.Start, HelpLevel.ALittle, lands), lot = Helped(one.Start, HelpLevel.ALot, lands);
                here[0] += plain ? 1 : 0;
                here[1] += little ? 1 : 0;
                here[2] += lot ? 1 : 0;
                there[0] += one.Lands ? 1 : 0;
                there[1] += one.Little ? 1 : 0;
                there[2] += one.Lot ? 1 : 0;
                same += plain == one.Lands && little == one.Little && lot == one.Lot ? 1 : 0;
            }
            bool isClose = true;
            string numbers = "";
            for (int i = 0; i < 3; i++)
            {
                isClose &= Math.Abs(here[i] - there[i]) <= 0.03 * count;
                numbers += $"{100.0 * here[i] / count:F0} ({100.0 * there[i] / count:F0}) ";
            }
            Check($"tennis help: {what}, {player}: as many land as in the model", isClose && here[0] <= here[1] && here[1] <= here[2] && count >= 100, $"without, a little, a lot: {numbers}%, {same} of {count} alike");
        }
    }

    private static IEnumerable<string> Players(List<Case> cases)
    {
        var seen = new HashSet<string>();
        foreach (Case one in cases)
        {
            if (seen.Add(one.Player))
            {
                yield return one.Player;
            }
        }
    }

    private static bool Helped(Launch start, HelpLevel help, Func<byte, bool> lands)
    {
        if (start.Kind == HitKind.Serve)
        {
            Stroke.HelpServe(ref start, help, out _);
        }
        else
        {
            Stroke.Help(ref start, help, out _);
        }
        return lands(Flight.CardOf(start, out _));
    }

    private static void Returns() => Compare("returns", Read("returns.txt", Side.B, HitKind.Return), card => card <= 1);

    private static void ServesThatFail() => Compare("serves", Read("serves.txt", Side.A, HitKind.Serve), card => card == 0);

    // What the help may never do.
    private static void Limits()
    {
        var all = Read("returns.txt", Side.B, HitKind.Return);
        all.AddRange(Read("serves.txt", Side.A, HitKind.Serve));
        var random = new Random(6);
        for (int i = 0; i < (TableTennisTests.IsLong ? 20000 : 150); i++)
        {
            all.Add(new Case { Start = FlightTests.AnyStroke(random, i % 2 == 0 ? HitKind.Return : HitKind.Serve) });
        }
        int offChanged = 0, goodChanged = 0, otherChanged = 0, useless = 0, wrongTold = 0;
        double[] turn = new double[4], speed = new double[4];
        double slowest = 0.0;
        foreach (Case one in all)
        {
            bool isServe = one.Start.Kind == HitKind.Serve;
            byte before = Flight.CardOf(one.Start, out _);
            for (int level = 0; level <= 2; level++)
            {
                Launch ball = one.Start;
                long from = Stopwatch.GetTimestamp();
                bool isHelped = isServe ? Stroke.HelpServe(ref ball, (HelpLevel)level, out double degrees) : Stroke.Help(ref ball, (HelpLevel)level, out degrees);
                slowest = Math.Max(slowest, (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency);
                bool isChanged = !Same(ball.V, one.Start.V);
                offChanged += level == 0 && (isChanged || degrees != 0.0) ? 1 : 0;
                goodChanged += before == 0 && isChanged ? 1 : 0;
                otherChanged += Same(ball.P, one.Start.P) && Same(ball.W, one.Start.W) && ball.By == one.Start.By && ball.Kind == one.Start.Kind ? 0 : 1;
                byte after = Flight.CardOf(ball, out _);
                useless += isChanged != isHelped || (isChanged && after > (isServe ? 0 : 1)) ? 1 : 0;
                if (level > 0 && isChanged)
                {
                    int k = level - 1 + (isServe ? 2 : 0);
                    double angle = Angle(ball.V, one.Start.V);
                    turn[k] = Math.Max(turn[k], angle);
                    speed[k] = Math.Max(speed[k], Math.Abs(ball.V.Len / one.Start.V.Len - 1.0));
                    wrongTold += angle > degrees + 0.01 ? 1 : 0;
                }
            }
        }
        Check("tennis help: off changes nothing", offChanged == 0, $"{offChanged}");
        Check("tennis help: a ball that lands isn't touched", goodChanged == 0, $"{goodChanged}");
        Check("tennis help: place, spin and player are never touched", otherChanged == 0, $"{otherChanged}");
        Check("tennis help: a ball is only changed when it lands then", useless == 0, $"{useless}");
        Check("tennis help: never more than 3 and 7 degrees, 7 and 15 % for a return", turn[0] <= 3.01 && turn[1] <= 7.01 && speed[0] <= 0.0701 && speed[1] <= 0.1501 && turn[0] > 2 && turn[1] > 5,
            $"{turn[0]:F2}, {turn[1]:F2}, {speed[0] * 100:F1}, {speed[1] * 100:F1}");
        Check("tennis help: never more than 6 and 9 degrees, 15 and 25 % for a serve", turn[2] <= 6.01 && turn[3] <= 9.01 && speed[2] <= 0.1501 && speed[3] <= 0.2501 && turn[2] > 5 && turn[3] > 8,
            $"{turn[2]:F2}, {turn[3]:F2}, {speed[2] * 100:F1}, {speed[3] * 100:F1}");
        Check("tennis help: tells at least how far it turned the ball", wrongTold == 0, $"{wrongTold}; slowest {slowest:F2} ms");

        // Far out: nothing helps, and nothing is tried.
        var wild = new Launch { P = new V3(-1.5, 0, 0.3), V = new V3(14, 0, 4), By = Side.A };
        Launch same = wild;
        Check("tennis help: a wild ball stays wild", !Stroke.Help(ref same, HelpLevel.ALot, out double none) && none == 0.0 && Same(same.V, wild.V));
        var ceiling = new Launch { P = new V3(-1.5, 0, 0.3), V = new V3(3, 0, 11), By = Side.A };
        Check("tennis help: neither does it help against the ceiling", !Stroke.Help(ref ceiling, HelpLevel.ALot, out _));

        // Beside the table, a hand's breadth: turned back sideways.
        var beside = new Launch { P = new V3(-1.5, 0.3, 0.3), V = new V3(6, 1.55, 1.6), By = Side.A };
        byte was = Flight.CardOf(beside, out V3 at);
        bool isSaved = Stroke.Help(ref beside, HelpLevel.ALittle, out double by);
        byte now = Flight.CardOf(beside, out V3 lands);
        Check("tennis help: a ball just beside the table is turned in", was == 4 && isSaved && now == 0 && Math.Abs(at.y) > Ball.HalfWidth, $"from y {at.y:F2} to {lands.y:F2} with {by:F1} degrees");
        beside = FlightTests.Across(new Launch { P = new V3(-1.5, -0.3, 0.3), V = new V3(6, -1.55, 1.6), By = Side.A });
        Check("tennis help: on the other side of the other end, too", Stroke.Help(ref beside, HelpLevel.ALittle, out _));
    }

    private static double Angle(V3 a, V3 b) => Math.Atan2(V3.Cross(a, b).Len, V3.Dot(a, b)) * 180.0 / Math.PI;

    private static Contact Drive(double swing) => new Contact
    {
        Ball = new V3(-1.6, 0, 0.25), BallSpeed = new V3(-5, 0, -0.5), BallSpin = new V3(0, -120, 0), Normal = new V3(1, 0, 0),
        BladeSpeed = new V3(swing * 0.9, 0, swing * 0.4), Turning = new V3(0, -swing, 0), Arm = new V3(0.007, 0.01, 0.02), Impact = 5 + swing * 0.9,
    };

    private static void Bats()
    {
        double Speed(BatKind bat, double swing)
        {
            Stroke.Strike(Drive(swing), bat, Side.A, HitKind.Return, HelpLevel.Off, out Launch ball, out _);
            return ball.V.Len;
        }
        Check("tennis bats: spinny is faster than all-round, slow is slower", Speed(BatKind.Spinny, 6) > Speed(BatKind.AllRound, 6) && Speed(BatKind.AllRound, 6) > Speed(BatKind.Slow, 6) * 1.2,
            $"{Speed(BatKind.Spinny, 6):F1}, {Speed(BatKind.AllRound, 6):F1}, {Speed(BatKind.Slow, 6):F1} m/s");

        // The slow bat strikes like one that was swung at 70 %.
        Contact swung = Drive(6);
        Stroke.Strike(swung, BatKind.Slow, Side.A, HitKind.Return, HelpLevel.Off, out Launch slow, out StrokeFacts facts);
        V3 v = swung.BallSpeed, w = swung.BallSpin;
        Ball.RacketHit(Bat.Slow, ref v, ref w, swung.Normal, swung.BladeSpeed * 0.7, swung.Turning * 0.7, swung.Arm);
        Check("tennis bats: the slow one counts 70 % of the swing", Same(slow.V, v) && Same(slow.W, w) && Stroke.Share(BatKind.Slow) == 0.70 && Stroke.Share(BatKind.AllRound) == 1.0 && Stroke.Share(BatKind.Spinny) == 1.0);
        Check("tennis bats: what is told about a stroke", Math.Abs(facts.Kmh - v.Len * 3.6) < 1e-9 && Math.Abs(facts.TurnsPerSecond - w.Len / (2 * Math.PI)) < 1e-9 && facts.HelpedDegrees == 0.0
            && facts.Impact == swung.Impact && facts.Card == Flight.CardOf(slow, out _), $"{facts.Kmh:F0} km/h, {facts.TurnsPerSecond:F0} turns a second");
        Check("tennis bats: the ball starts where it was struck", Same(slow.P, swung.Ball) && slow.By == Side.A && slow.Kind == HitKind.Return);

        Contact away = swung;
        away.BallSpeed = new V3(12, 0, 0);
        Check("tennis bats: no stroke when the ball flies away faster than the bat", !Stroke.Strike(away, BatKind.AllRound, Side.A, HitKind.Return, HelpLevel.Off, out Launch still, out _) && Same(still.V, away.BallSpeed));
    }

    // A ball that flies in front of the bat, always a bit slower than that. Whichever bat it is, it has to get away from it.
    private static void Fleeing()
    {
        foreach (BatKind bat in new[] { BatKind.AllRound, BatKind.Spinny, BatKind.Slow })
        {
            int through = 0, count = 0;
            double leap = 0.0, least = 99.0;
            foreach (double blade in new[] { 0.5, 2.0, 4.0, 9.0 })
            {
                double last = double.NaN;
                for (double part = 0.0; part < 0.995; part += 0.01)
                {
                    var normal = new V3(Math.Cos(0.5), 0, Math.Sin(0.5));
                    var contact = new Contact { Ball = new V3(-1.6, 0, 0.3), BallSpeed = normal * (part * blade), Normal = normal, Arm = normal * (Swing.Reach - Ball.R) };
                    contact.SetBlade(normal * blade, default);
                    bool isStruck = Stroke.Strike(contact, bat, Side.A, HitKind.Return, HelpLevel.Off, out Launch ball, out _);
                    double after = V3.Dot(ball.V, normal);
                    least = Math.Min(least, after - blade);
                    through += isStruck && after > blade ? 0 : 1;
                    leap = double.IsNaN(last) ? leap : Math.Max(leap, Math.Abs(after - last));
                    last = after;
                    count++;
                }
            }
            Check($"tennis bats: a ball that flees never goes through the bat: {bat}", through == 0 && leap < 0.3, $"{through} of {count}, gets away with {least:F2} m/s, at most {leap:F2} m/s from one to the next");
        }
    }

    // On a bat that is held flat a ball hops lower and lower, but never so low that it would sink in.
    private static void Resting()
    {
        double After(V3 normal, double falls, HitKind kind)
        {
            var contact = new Contact { Ball = new V3(-1.8, 0, 0.3), BallSpeed = new V3(0, 0, -falls), Normal = normal, Arm = normal * (Swing.Reach - Ball.R) };
            contact.SetBlade(default, default);
            return Stroke.Strike(contact, BatKind.AllRound, Side.A, kind, HelpLevel.Off, out Launch ball, out _) ? V3.Dot(ball.V, normal) : double.NaN;
        }
        double Real(double falls)
        {
            V3 v = new V3(0, 0, -falls), w = default;
            Ball.RacketHit(Bat.AllRound, ref v, ref w, new V3(0, 0, 1), default, default, default);
            return v.z;
        }
        V3 up = new V3(0, 0, 1), steep = new V3(Math.Sin(1.0), 0, Math.Cos(1.0));
        Check("tennis bats: a ball that comes to rest on the bat goes on hopping 3 cm high", Math.Abs(After(up, 0.05, HitKind.Free) - 0.8) < 1e-9 && Math.Abs(After(up, 0.9, HitKind.Free) - 0.8) < 1e-9);
        Check("tennis bats: a higher one does what it always did, and so does a ball that counts or a bat that isn't flat",
            Math.Abs(After(up, 2.0, HitKind.Free) - Real(2.0)) < 1e-9 && Math.Abs(After(up, 0.5, HitKind.Serve) - Real(0.5)) < 1e-9
            && Math.Abs(After(up, 0.5, HitKind.Return) - Real(0.5)) < 1e-9 && After(steep, 0.5, HitKind.Free) < 0.4,
            $"{After(up, 2.0, HitKind.Free):F2}, {After(up, 0.5, HitKind.Serve):F2}, {After(steep, 0.5, HitKind.Free):F2} m/s");
    }

    private static void Guard()
    {
        Contact mad = Drive(60);
        mad.BladeSpeed = new V3(40, 0, 45);
        Stroke.Strike(mad, BatKind.Spinny, Side.A, HitKind.Return, HelpLevel.Off, out Launch ball, out _);
        V3 v = mad.BallSpeed, w = mad.BallSpin;
        Ball.RacketHit(Bat.Spinny, ref v, ref w, mad.Normal, mad.BladeSpeed, mad.Turning, mad.Arm);
        Check("tennis guard: no ball is faster than 45 m/s or spins with more than 1000 rad/s", v.Len > 46 && w.Len > 1001 && Math.Abs(ball.V.Len - 45) < 1e-9 && Math.Abs(ball.W.Len - 1000) < 1e-6
            && Angle(ball.V, v) < 1e-6, $"would be {v.Len:F0} m/s, {w.Len:F0} rad/s");
    }
}
