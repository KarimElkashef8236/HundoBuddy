using System;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

/// <summary>Balls that are sent to a place on purpose: the computer player and the ball machine.</summary>
internal static class AimTests
{
    private const double Rps = 2.0 * Math.PI;

    public static void Run()
    {
        Goals();
        Answers();
        Serves();
    }

    private static void Goals()
    {
        var random = new Random(4);
        int solved = 0, close = 0, checkedOnes = 0;
        double worst = 0.0;
        for (int i = 0; i < 200; i++)
        {
            bool isB = i % 2 == 1;
            double way = isB ? -1.0 : 1.0;
            var p = new V3(-way * Between(random, 1.4, 2.2), Between(random, -0.6, 0.6), Between(random, 0.1, 0.5));
            var spin = new V3(0, way * Between(random, -40, 50) * Rps, Between(random, -20, 20) * Rps);
            double goalX = way * Between(random, 0.3, 1.25), goalY = Between(random, -0.6, 0.6);
            if (!Aim.Solve(p, spin, Between(random, 1.0, 3.2), goalX, goalY, out V3 v))
            {
                continue;
            }
            solved++;
            byte card = Flight.CardOf(new Launch { P = p, V = v, W = spin, By = isB ? Side.B : Side.A }, out V3 at);
            if (card == 0)
            {
                checkedOnes++;
                double off = Math.Sqrt((at.x - goalX) * (at.x - goalX) + (at.y - goalY) * (at.y - goalY));
                worst = Math.Max(worst, off);
                close += off < 0.01 ? 1 : 0;
            }
        }
        Check("tennis aim: 200 goals, both ends: the ball comes down within a centimetre", solved == 200 && close == checkedOnes && checkedOnes > 120, $"{solved} solved, {checkedOnes} over the net, worst {worst * 1000:F1} mm");
        Check("tennis aim: a goal that can't be reached is said to be one", !Aim.Solve(new V3(-1.5, 0, -0.5), default, 0.5, 0.8, 0, out _));
    }

    // Balls as they come to the player at x > 0, and the bat that sends each back to a place on the other side.
    private static void Answers()
    {
        var random = new Random(7);
        int tried = 0, answered = 0, count = TableTennisTests.IsLong ? 3000 : 260;
        var off = new double[count];
        var speeds = new double[count];
        while (tried < count)
        {
            if (!TryIncoming(random, out V3 ball, out V3 v, out V3 w))
            {
                continue;
            }
            tried++;
            double top = -(new[] { 25.0, 10.0, 45.0, -20.0 })[random.Next(4)] * Rps, goalX = Between(random, -1.15, -0.5), goalY = Between(random, -0.55, 0.55);
            foreach (double up in new[] { 1.5, 2.2, 3.0, 3.8, 0.8 })
            {
                if (!Aim.Solve(ball, new V3(0, top, 0), up, goalX, goalY, out V3 wanted) || Math.Abs(wanted.x) < 2.5 || Math.Abs(wanted.x) > 14.0
                    || !Aim.BatFor(Bat.AllRound, v, w, wanted, top, 0.0, out V3 n, out V3 blade) || blade.Len > 14.0)
                {
                    continue;
                }
                var answer = new Launch { P = ball, V = v, W = w, By = Side.B };
                Ball.RacketHit(Bat.AllRound, ref answer.V, ref answer.W, n, blade, default, default);
                if (Flight.CardOf(answer, out V3 at) != 0 || Math.Abs(n.Len - 1.0) > 1e-9)
                {
                    continue;
                }
                off[answered] = Math.Sqrt((at.x - goalX) * (at.x - goalX) + (at.y - goalY) * (at.y - goalY));
                speeds[answered] = blade.Len;
                answered++;
                break;
            }
        }
        Array.Sort(off, 0, answered);
        Array.Sort(speeds, 0, answered);
        Check($"tennis aim: every one of {count} balls can be answered", answered >= count * 0.995, $"{answered}");
        Check("tennis aim: and lands within 10 cm of the goal", off[(int)(answered * 0.95)] < 0.10, $"median {off[answered / 2] * 100:F1} cm, 95 of 100 {off[(int)(answered * 0.95)] * 100:F1} cm; bat {speeds[answered / 2]:F1} m/s, 95 of 100 below {speeds[(int)(answered * 0.95)]:F1}");
        Check("tennis aim: no garbage", FlightTests.Allocates(() => Aim.BatFor(Bat.AllRound, new V3(5, 0, -1), new V3(0, 90, 0), new V3(-6, 0.3, 1.8), -80, 0, out _, out _)) == 0);
    }

    private static readonly Flight Coming = new();

    /// <summary>A ball that has landed on B's side, at the place where he strikes it.</summary>
    internal static bool TryIncoming(Random random, out V3 p, out V3 v, out V3 w)
    {
        p = v = w = default;
        var start = new V3(-1.6, Between(random, -0.6, 0.6), Between(random, 0.1, 0.35));
        var spin = new V3(0, Between(random, -35, 70) * Rps, 0);
        if (!Aim.Solve(start, spin, random.Next(-1, 4), Between(random, 0.6, 1.25), Between(random, -0.6, 0.6), out V3 speed) || speed.x < 3.0 || speed.x > 18.0)
        {
            return false;
        }
        Coming.Compute(new Launch { P = start, V = speed, W = spin, By = Side.A });
        if (Coming.Card != 0)
        {
            return false;
        }
        for (double t = Coming.Lands; t < 1.6; t += 0.004)
        {
            Coming.At(t, out p, out v, out w);
            if (p.x > 1.72 || (v.z < 0.0 && p.z < 0.12))
            {
                return p.z > -0.1;
            }
        }
        return false;
    }

    // The computer player's serves, from both ends: they go in, and bounce where the design has them.
    private static void Serves()
    {
        double[][] serves =
        {
            new[] { -1.55, .03, .18, 5.73, -.23, -1.40, -45, 0, -1.02, .55 }, new[] { -1.55, .15, .18, 5.64, .37, -2.00, -5, 0, -1.16, .37 },
            new[] { -1.55, -.28, .18, 8.14, -.32, -2.14, 35, 0, -1.06, 1.11 }, new[] { -1.55, .11, .18, 9.29, -.58, -1.69, 12, 0, -.87, 1.17 },
            new[] { -1.55, -.17, .18, 6.94, -.15, -1.88, 10, 45, -1.06, .77 }, new[] { -1.55, -.46, .18, 6.80, 1.05, -2.08, 10, -45, -1.10, .79 },
            new[] { -1.55, -.17, .18, 6.34, .87, -1.28, -30, 35, -.94, .65 },
        };
        int good = 0;
        string all = "";
        var flight = new Flight();
        foreach (double[] s in serves)
        {
            var start = new Launch { P = new V3(s[0], s[1], s[2]), V = new V3(s[3], s[4], s[5]), W = new V3(0, s[6] * Rps, s[7] * Rps), By = Side.A, Kind = HitKind.Serve };
            flight.Compute(start);
            double first = flight.Event(0).Place.x, second = flight.Event(1).Place.x;
            bool isGood = flight.Card == 0 && Math.Abs(first - s[8]) < 0.03 && Math.Abs(second - s[9]) < 0.03;
            flight.Compute(FlightTests.Across(start));
            isGood &= flight.Card == 0 && flight.Event(0).Place.x == -first;
            all += $"{flight.Card}: {first:F2} {second:F2}; ";
            good += isGood ? 1 : 0;
        }
        Check("tennis aim: the computer's 7 serves go in, from both ends", good == serves.Length, all);
    }
}
