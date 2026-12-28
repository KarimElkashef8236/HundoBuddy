using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>
/// The cushions of the two pool tables against what others have measured on real ones: high-speed films (HSV B.15, B.11 and
/// TP B.28 of billiards.colostate.edu), the lengths of TP B.6, and what players know of side and of the corner-5 system.
/// Then the slate under the cue, a hair of air at the rail, and that nothing ever gains energy.
/// </summary>
internal static class PoolCushionTests
{
    private const double Diamonds = 8, Inch = 0.0254, Mph = 0.44704;

    private static readonly TableSize[] PoolTables = { TableSize.Pool8, TableSize.Pool9 };
    private static readonly ParallelOptions Four = new() { MaxDegreeOfParallelism = 4 };

    public static void Run()
    {
        Numbers();
        Straight();
        Banks();
        Side();
        ThreeRails();
        Lengths();
        Corner();
        Jaws();
        Hair();
        HairInACrowd();
        InTheAir();
        Slate();
        NeverMore();
        OnTheNose();
        Hanging();
    }

    // ---------- Tools ----------

    private static TableBody Body(TableSize table) => TableBodies.Of(table, ClothSpeed.Normal);

    private static PoolBall Ball(TableBody body, double x, double y, double vx, double vy, double roll = 1, double side = 0) => new()
    {
        x = x, y = y, z = body.R, vx = vx, vy = vy, wx = -roll * vy / body.R, wy = roll * vx / body.R, wz = side / body.R, Mode = BallMode.Table,
    };

    private static PoolSim Start(TableBody body, params PoolBall[] balls)
    {
        var sim = new PoolSim(body);
        sim.Start(balls, null);
        return sim;
    }

    /// <summary>A ball that touches the upper long rail in the next moment. The way in is an angle from straight at it.</summary>
    /// <param name="roll">1: it rolls. 0: it slides without topspin or backspin.</param>
    /// <param name="side">How fast its side spin turns the skin, as a part of the speed.</param>
    private static PoolBall AtRail(TableBody body, double speed, double wayIn, double roll, double side, out PoolSim sim, double up = 0)
    {
        PoolBall ball = Ball(body, -0.2 * body.L, 0.5 * body.W - body.cR - 1e-7, speed * Math.Sin(wayIn), speed * Math.Cos(wayIn), roll, side * speed);
        ball.z += up;
        ball.Mode = up > 0 ? BallMode.Air : BallMode.Table;
        sim = Start(body, ball);
        return ball;
    }

    /// <summary>What is left of the speed once the ball rolls again after a hit straight on.</summary>
    private static double Rolled(TableBody body, double speed)
    {
        PoolBall ball = AtRail(body, speed, 0, 1, 0, out PoolSim sim);
        while (sim.Step(1) && Math.Abs(ball.vy + body.R * ball.wx) > 1e-4)
        {
        }
        return Math.Abs(ball.vy) / speed;
    }

    private static TableBody Copy(TableBody body)
    {
        const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        return (TableBody)typeof(object).GetMethod("MemberwiseClone", own).Invoke(body, null);
    }

    private static string List(IEnumerable<double> all, string format) => string.Join(" ", all.Select(one => one.ToString(format)));

    private static bool AreIn(IEnumerable<double> all, double least, double most) => all.All(one => one >= least && one <= most);

    // ---------- Against real tables ----------

    /// <summary>The pool tables have one cushion, and the others keep theirs.</summary>
    private static void Numbers()
    {
        string wrong = "";
        foreach (TableSize table in (TableSize[])Enum.GetValues(typeof(TableSize)))
        {
            foreach (ClothSpeed cloth in (ClothSpeed[])Enum.GetValues(typeof(ClothSpeed)))
            {
                TableBody p = TableBodies.Of(table, cloth);
                bool isPool = PoolTables.Contains(table);
                bool isRight = isPool ? (p.ec0, p.ec1, p.muW, p.muJ, p.eT, p.above) == (0.74, 0.01, 0.23, 0.14, 0.4, 0.02)
                    : p.muW == p.muJ && p.eT == 0 && p.above == 0 && p.ec0 > 0.9;
                wrong += isRight ? "" : $"{table} {cloth} ";
                for (int nose = 0; nose < p.Segs.Length && isPool; nose++)
                {
                    wrong += p.Segs[nose][4] == (p.IsJaw[nose] ? 0.96 : 1.0) ? "" : $"{table} nose {nose} ";
                }
            }
        }
        Check("pool cushion: both pool tables have the measured one, and the other tables keep theirs", wrong.Length == 0, wrong);
    }

    private static void Straight()
    {
        double[] now = PoolTables.Select(table =>
        {
            PoolBall ball = AtRail(Body(table), 1.38, 0, 1, 0, out PoolSim sim);
            sim.Step(1);
            return -ball.vy / 1.38;
        }).ToArray(), later = PoolTables.Select(table => Rolled(Body(table), 1.38)).ToArray();
        Check("pool cushion: straight on at 1.38 m/s it gives back what the film shows", AreIn(now, 0.72, 0.77), List(now, "0.000"));
        Check("pool cushion: and as much is left when the ball rolls again", AreIn(later, 0.52, 0.57), List(later, "0.000"));

        // The rubber folds round the ball and turns it a little away from the rail.
        double Turned(double roll)
        {
            PoolBall ball = AtRail(Body(TableSize.Pool9), 1.5, 0, roll, 0, out PoolSim sim);
            sim.Step(1);
            return ball.wx * Body(TableSize.Pool9).R / -ball.vy;
        }
        double slid = Turned(0), rolled = Turned(1);
        Check("pool cushion: a ball that slides straight into it comes back with a little topspin, and one that rolls hardly turns",
            slid is > 0.01 and < 0.2 && rolled is > 0 and < 0.25, $"{slid:0.00} and {rolled:0.00} of rolling");

        // Nobody has measured it above 3.5 m/s: there it has to go on smoothly, and no ball may leave the cloth.
        TableBody body = Body(TableSize.Pool9);
        double last = 1, most = 0, hop = 0;
        bool isFalling = true;
        for (double speed = 1; speed <= 14; speed += 0.25)
        {
            PoolBall ball = AtRail(body, speed, 0, 1, 0, out PoolSim sim);
            sim.Step(1);
            double back = -ball.vy / speed;
            isFalling &= back < last + 1e-6;
            most = speed > 1 ? Math.Max(most, last - back) : 0;
            last = back;
            for (int i = 0; i < 40 && sim.Step(1); i++)
            {
                hop = Math.Max(hop, ball.z - body.R);
            }
        }
        Check("pool cushion: the faster the less, without a step, up to the hardest break", isFalling && most < 0.006 && last > 0.62 && hop < 1e-5,
            $"{last:0.000} at 14 m/s, steps of {most:0.0000}, {hop * 1000:0.00} mm up");
    }

    /// <summary>Balls that slide into the rail at 3.5 m/s, as filmed on three tables: the way back across the table is shorter.</summary>
    private static void Banks()
    {
        var ratios = new List<double>();
        foreach (TableSize table in PoolTables)
        {
            TableBody body = Body(table);
            foreach (double slope in new[] { 0.2, 0.4, 0.6, 0.8, 1.0, 1.2 })
            {
                PoolBall ball = AtRail(body, 3.5, Math.Atan(slope), 0, 0, out PoolSim sim);
                double x = ball.x, y = ball.y, wide = Math.Min(48.25 * Inch, body.W - 2 * body.cR - 0.004);
                while (y - ball.y < wide && sim.Step(1))
                {
                }
                ratios.Add((ball.x - x) / (y - ball.y) / slope);
            }
        }
        Check("pool cushion: sliding balls come back 0.70 to 0.82 times as wide as they went", AreIn(ratios, 0.70, 0.82), List(ratios, "0.00"));
    }

    /// <summary>
    /// Straight across the table at 2 m/s, with a third, two thirds and all of the side that a tip can give: known are one
    /// diamond, two, and three. The cue aims so that the ball goes straight at the rail.
    /// </summary>
    private static void Side()
    {
        const TableSize table = TableSize.Pool9;
        TableBody body = Body(table);
        double Kick(double offset)
        {
            // The tip is round: its middle is further out than the place where it touches the ball.
            double x = -0.25 * body.L, turn = Math.PI / 2, at = double.NaN, beside = offset * (body.R + CueKinds.Of(table, CueKind.Usual).TipRadius);
            PoolBall ball = null;
            for (int time = 0; time < 2; time++)
            {
                var stick = new CueStick(8);
                ball = new PoolBall { x = x, y = 0, z = body.R };
                double down = 3 * Math.PI / 180;
                var way = new V3(Math.Cos(down) * Math.Cos(turn), Math.Cos(down) * Math.Sin(turn), -Math.Sin(down));
                PoolStrike.Round(way, 2, beside, 0, CueKind.Usual, false).ToStick(stick, table, body, ball);
                var sim = new PoolSim(body);
                sim.Start(new[] { ball }, stick);
                while (sim.Step(1) && ball.vy >= 0)
                {
                    sim.Stick = stick.First >= 0 && !stick.Touch ? null : sim.Stick;
                    if (time == 0 && sim.Tick == 30)
                    {
                        turn += Math.PI / 2 - Math.Atan2(ball.vy, ball.vx); // So much the side throws it off the line.
                        break;
                    }
                }
                at = ball.x;
                while (time == 1 && ball.y > body.cR + 0.002 - 0.5 * body.W && sim.Step(1))
                {
                }
            }
            return Math.Abs(ball.x - at) / (body.L / Diamonds);
        }
        double[] kicks = { Kick(0), Kick(0.5 / 3), Kick(1.0 / 3), Kick(0.5) };
        Check("pool cushion: a third, two thirds and all of the side are one, two and nearly three diamonds",
            kicks[0] < 0.02 && kicks[1] is > 0.9 and < 1.15 && kicks[2] is > 1.7 and < 2.05 && kicks[3] is > 2.3 and < 3.0, List(kicks, "0.00"));
    }

    /// <summary>
    /// Corner-5 (Billiards Digest, December 2010): a rolling ball with running side that comes from number D and is aimed at
    /// number F on the opposite rail. On most pool tables 6 to 3, 5 to 2, 4.5 to 1.5 and 4 to 1 all end at the same corner
    /// pocket, and one number more or less is one diamond beside it.
    /// </summary>
    private static void ThreeRails()
    {
        TableBody body = Body(TableSize.Pool9);
        double one = body.L / Diamonds, outside = 3.6875 * Inch;
        (double Third, double End) Route(double from, double to, double speed, double side)
        {
            double x = -0.5 * body.L + (from <= 5 ? (5 - from) * 2 * one : -outside), y = -0.5 * body.W + (from <= 5 ? -outside : (from - 5) * one),
                turn = Math.Atan2(0.5 * body.W + outside - y, 0.5 * body.L - to * one - x), c = Math.Cos(turn), s = Math.Sin(turn),
                free = 0.12 + Math.Max((0.01 + body.cR - 0.5 * body.W - y) / s, (0.01 + body.cR - 0.5 * body.L - x) / c);
            PoolBall ball = Ball(body, x + free * c, y + free * s, speed * c, speed * s, 1, side * speed);
            PoolSim sim = Start(body, ball);
            double third = double.NaN;
            int rails = 0, seen = 0;
            while (sim.Step(1))
            {
                for (; seen < sim.NoteCount; seen++)
                {
                    rails += sim.Notes[seen].Kind == NoteKind.Cushion ? 1 : 0;
                    third = rails == 3 && double.IsNaN(third) ? (0.5 * body.L - sim.Notes[seen].At.x) / one : third;
                }
                if (rails == 3 && ball.x < body.cR + 0.03 - 0.5 * body.L)
                {
                    return (third, (0.5 * body.W - ball.y) / one); // On the end rail: it goes long.
                }
                if (rails == 3 && ball.y > 0.5 * body.W - body.cR - 0.03)
                {
                    return (third, -(ball.x + 0.5 * body.L) / one); // On the long rail: it goes short.
                }
            }
            return (third, double.NaN);
        }
        var ends = new List<double>();
        var thirds = new List<double>();
        foreach ((double from, double to) in new[] { (6.0, 3.0), (5, 2), (4.5, 1.5), (4, 1) })
        {
            foreach ((double speed, double side) in new[] { (2.5, 0.9), (3, 0.6), (3, 0.9), (4, 0.6), (4, 0.9) })
            {
                (double third, double end) = Route(from, to, speed, side);
                ends.Add(end);
                thirds.Add(third);
            }
        }
        Check("pool cushion: the four ways of the corner-5 system over three rails end at the corner pocket", AreIn(ends, -0.6, 0.8) && Math.Abs(ends.Average()) < 0.5,
            $"diamonds from it: {List(ends, "0.0")}; on the third rail {List(thirds, "0.0")}, by the system 3");
        double less = Route(5, 3, 3, 0.9).End, more = Route(5, 1, 3, 0.9).End, right = Route(5, 2, 3, 0.9).End;
        Check("pool cushion: aimed one diamond beside it, it ends about one beside it", right - less is > 0.7 and < 1.7 && more - right is > 0.3 and < 1.7,
            $"{less:0.0} {right:0.0} {more:0.0}");
    }

    private static void Lengths()
    {
        TableBody body = Body(TableSize.Pool9);
        double[] far = new[] { 3.465, 7, 12, 20 }.Select(mph =>
        {
            PoolBall ball = Ball(body, 0.002 + body.R - 0.5 * body.L, 0.3, mph * Mph, 0);
            PoolSim sim = Start(body, ball);
            double sum = 0, last = ball.x;
            while (sim.Step(1))
            {
                sum += Math.Abs(ball.x - last);
                last = ball.x;
            }
            return sum / body.L;
        }).ToArray(), wanted = { 2, 3, 3.7, 4.7 };
        Check("pool cushion: 3.5, 7, 12 and 20 miles an hour are 2, 3, 3.7 and 4.7 lengths of the table",
            Enumerable.Range(0, 4).All(i => Math.Abs(far[i] - wanted[i]) < 0.4), List(far, "0.00"));
    }

    /// <summary>How wide the corner pocket is for a ball that comes from the side, in millimetres that go in.</summary>
    private static double Mouth(TableBody body, double degrees, double speed, double roll)
    {
        double turn = degrees * Math.PI / 180, c = Math.Cos(turn), s = Math.Sin(turn);
        int fallen = 0;
        for (int beside = -75; beside <= 75; beside++)
        {
            double x = 0.5 * body.L - body.R - c + 0.001 * beside * s, y = 0.5 * body.W - body.R - s - 0.001 * beside * c;
            if (y > 0.5 * body.W - body.cR - 1e-4)
            {
                continue;
            }
            PoolBall ball = Ball(body, x, y, speed * c, speed * s, roll);
            PoolSim sim = Start(body, ball);
            while (sim.Tick < 6000 && ball.Mode < BallMode.Down && sim.Step(1))
            {
            }
            int rails = 0;
            for (int i = 0; i < sim.NoteCount; i++)
            {
                rails += sim.Notes[i].Kind == NoteKind.Cushion && !sim.Notes[i].IsJaw ? 1 : 0;
            }
            fallen += ball.Mode == BallMode.Down && rails <= 1 && body.Holes[ball.Pocket][0] > 0.4 * body.L && body.Holes[ball.Pocket][1] > 0 ? 1 : 0;
        }
        return fallen;
    }

    private static void Corner()
    {
        var jobs = new List<(TableSize Table, double Degrees, double Speed, double Roll)>();
        foreach (TableSize table in PoolTables)
        {
            jobs.Add((table, 8.5, 5, 0));
            jobs.Add((table, 8.5, 7, 0));
            jobs.Add((table, 8.5, 1.5, 1));
            jobs.Add((table, 45, 5, 0));
        }
        var wide = new double[jobs.Count];
        Parallel.For(0, jobs.Count, Four, i => wide[i] = Mouth(Body(jobs[i].Table), jobs[i].Degrees, jobs[i].Speed, jobs[i].Roll));
        double[] hard = wide.Where((_, i) => i % 4 < 2).ToArray(), soft = wide.Where((_, i) => i % 4 == 2).ToArray(), open = wide.Where((_, i) => i % 4 == 3).ToArray();
        Check("pool cushion: a hard ball along the rail, 8.5 degrees from it, has 40 to 55 mm of the corner pocket", AreIn(hard, 40, 55), List(hard, "0"));
        Check("pool cushion: a soft one has twice as much, and straight into the pocket nothing has changed", AreIn(soft, 90, 125) && AreIn(open, 64, 74),
            $"soft {List(soft, "0")}, 45 degrees {List(open, "0")}");
    }

    /// <summary>Another friction on the straight rails and another spring there change nothing at the jaws, and the other way round.</summary>
    private static void Jaws()
    {
        TableBody body = Body(TableSize.Pool9), rails = Copy(body), jaws = Copy(body);
        (rails.muW, rails.eT) = (0.3, 0.6);
        jaws.muJ = 0.3;
        rails.Ready();
        jaws.Ready();
        int same = 0, other = 0, atJaws = 0, atRails = 0;
        for (int i = 0; i < 3000; i++)
        {
            PoolBall[] balls = new[] { body, rails, jaws }.Select(one =>
            {
                PoolBall ball = AtANose(one, new Random(i));
                PoolSim sim = Start(one, ball);
                sim.Step(1);
                ball.Id = sim.NoteCount == 1 && sim.Notes[0].Kind == NoteKind.Cushion ? sim.Notes[0].IsJaw ? 1 : 2 : 0;
                return ball;
            }).ToArray();
            bool isJaw = balls[0].Id == 1;
            if (balls[0].Id == 0 || balls[1].Id != balls[0].Id || balls[2].Id != balls[0].Id)
            {
                continue;
            }
            bool Same(int k) => balls[k].vx == balls[0].vx && balls[k].vy == balls[0].vy && balls[k].wz == balls[0].wz;
            atJaws += isJaw ? 1 : 0;
            atRails += isJaw ? 0 : 1;
            same += Same(isJaw ? 1 : 2) ? 1 : 0;
            other += Same(isJaw ? 2 : 1) ? 0 : 1;
        }
        Check("pool cushion: the jaws of the pockets have a friction of their own and no spring to the side",
            atJaws > 500 && atRails > 500 && same == atJaws + atRails && other > 0.9 * same, $"{atJaws} hits at jaws, {atRails} at rails, {same} the same, {other} not");
    }

    // ---------- Off the cloth ----------

    /// <summary>
    /// A cue that points down leaves every ball a hair of air. The rubber pushes for 3 ms, longer than such a ball needs down to
    /// the slate: it has to come back like one that lies on it. It used to lose a sixth of its speed and hop up to 45 mm.
    /// </summary>
    private static void Hair()
    {
        double worst = 0, hop = 0;
        foreach (double speed in new[] { 1.0, 2, 4, 6 })
        {
            double lying = 0;
            foreach (double up in new[] { 0, 1e-6, 1e-5, 1e-4, 2e-4 })
            {
                TableBody body = Body(TableSize.Pool9);
                PoolBall ball = AtRail(body, speed, 0, 1, 0, out PoolSim sim, up);
                double top = 0;
                sim.Step(1);
                double back = -ball.vy;
                for (int i = 0; i < 200 && sim.Step(1); i++)
                {
                    top = Math.Max(top, ball.z - body.R);
                }
                lying = up == 0 ? back : lying;
                worst = Math.Max(worst, Math.Abs(back / lying - 1));
                hop = Math.Max(hop, top);
            }
        }
        Check("pool cushion: with a hair of air under it a ball comes back like one that lies on the cloth", worst < 0.01 && hop < 0.0003,
            $"{100 * worst:0.0} % off, {hop * 1000:0.00} mm up");
    }

    /// <summary>The same with a ball on either side that it doesn't touch: then the ticks are cut into elastic steps.</summary>
    private static void HairInACrowd()
    {
        TableBody body = Body(TableSize.Pool9);
        double worst = 0, hop = 0;
        int elastic = 0;
        foreach (double speed in new[] { 1.0, 2, 4 })
        {
            double lying = 0;
            foreach (double up in new[] { 0, 1e-5, 1.5e-4, 2.5e-4 })
            {
                double beside = 2 * body.R + 0.0004, y = 0.5 * body.W - body.cR;
                PoolBall ball = Ball(body, 0.6, y - 1e-7, 0, speed);
                ball.z += up;
                ball.Mode = up > 0 ? BallMode.Air : BallMode.Table;
                PoolBall left = new() { Id = 1, x = 0.6 - beside, y = y - 0.001, z = body.R }, right = new() { Id = 2, x = 0.6 + beside, y = y - 0.001, z = body.R };
                PoolSim sim = Start(body, ball, left, right);
                sim.Step(1);
                double back = -ball.vy, top = 0;
                elastic += sim.MicroTicks;
                for (int i = 0; i < 200 && sim.Step(1); i++)
                {
                    top = Math.Max(top, ball.z - body.R);
                }
                lying = up == 0 ? back : lying;
                worst = Math.Max(worst, Math.Abs(back / lying - 1));
                hop = Math.Max(hop, top);
            }
        }
        Check("pool cushion: and also between two other balls", worst < 0.015 && hop < 0.0004 && elastic > 0, $"{100 * worst:0.0} % off, {hop * 1000:0.00} mm up, {elastic} elastic ticks");
    }

    /// <summary>Higher up its topspin climbs the rubber. But no ordinary shot may throw it over the rail for that.</summary>
    private static void InTheAir()
    {
        TableBody body = Body(TableSize.Pool9);
        double[] tops = new[] { (2, 0.005), (4, 0.005), (6, 0.005), (2, 0.01), (4, 0.01) }.Select(one =>
        {
            PoolBall ball = AtRail(body, one.Item1, 0, 1, 0, out PoolSim sim, one.Item2);
            double top = 0;
            for (int i = 0; i < 300 && sim.Step(1); i++)
            {
                top = Math.Max(top, ball.z - body.R);
            }
            return 1000 * top;
        }).ToArray();
        Check("pool cushion: a ball in the air climbs no higher up the rail than its topspin takes it",
            tops[0] < 12 && tops[1] < 30 && tops[2] < 60 && tops[3] < 35 && tops[4] < 90, $"{List(tops, "0")} mm");
    }

    /// <summary>How high the cue ball hops on its way to the middle of the table, in millimetres.</summary>
    private static double Hop(TableSize table, CueKind cue, double degrees, double speed, bool isStrict)
    {
        TableBody body = Body(table);
        double down = degrees * Math.PI / 180, top = 0;
        var layout = new PoolLayout();
        layout.Put(0, -0.4 * body.L, 0);
        PoolStrike strike = PoolStrike.Round(new V3(Math.Cos(down), 0, -Math.Sin(down)), speed, 0, 0, cue, isStrict);
        var shot = new PoolShot(false);
        shot.Start(table, body, layout, in strike);
        var none = new PoolTouch[1];
        while (shot.Step(none, 0) && shot.Sim.Tick < 1500 && shot.Balls[0].x < 0.4 * body.L)
        {
            top = Math.Max(top, shot.Balls[0].z - body.R);
        }
        return 1000 * top;
    }

    /// <summary>
    /// The cue is gone after a millisecond, but the slate may still have to give back what it has pushed the ball down with. That
    /// was lost unless double hits counted, and then the same strike hopped higher.
    /// </summary>
    private static void Slate()
    {
        var known = new[]
        {
            (CueKind.Usual, 5.0, 7.0, 7.0), (CueKind.Usual, 5, 8, 9.1), (CueKind.Usual, 5, 9, 11.5), (CueKind.Jump, 20, 2, 7.6), (CueKind.Jump, 20, 3, 17.0),
        };
        string heights = "";
        bool isRight = true;
        foreach ((CueKind cue, double degrees, double speed, double wanted) in known)
        {
            double loose = Hop(TableSize.Pool9, cue, degrees, speed, false), strict = Hop(TableSize.Pool9, cue, degrees, speed, true);
            isRight &= Math.Abs(loose / wanted - 1) < 0.03 && Math.Abs(strict / wanted - 1) < 0.03;
            heights += $"{loose:0.0}/{strict:0.0} ";
        }
        Check("pool slate: the cue ball hops 7, 9 and 11 mm at 5 degrees, and with the jump cue 8 and 17 mm at 20", isRight, heights);

        var jobs = new List<(TableSize Table, CueKind Cue, double Degrees)>();
        foreach (CueKind cue in new[] { CueKind.Usual, CueKind.Jump, CueKind.Break, CueKind.LowSquirt })
        {
            foreach (TableSize table in new[] { TableSize.Pool9, TableSize.Snooker12 })
            {
                for (double degrees = 0; degrees <= 70; degrees += 10)
                {
                    jobs.Add((table, cue, degrees));
                }
            }
        }
        var wrong = new string[jobs.Count];
        int count = 0;
        Parallel.For(0, jobs.Count, Four, i =>
        {
            (TableSize table, CueKind cue, double degrees) = jobs[i];
            double last = 0;
            for (double speed = 1; speed <= 9; speed += 0.5)
            {
                double loose = Hop(table, cue, degrees, speed, false), strict = Hop(table, cue, degrees, speed, true);
                System.Threading.Interlocked.Increment(ref count);
                wrong[i] += Math.Abs(loose - strict) > 0.02 + 0.01 * strict ? $"{table} {cue} {degrees} deg {speed} m/s: {loose:0.0} or {strict:0.0} mm; " : "";
                wrong[i] += loose < 0.9 * last - 0.5 ? $"{table} {cue} {degrees} deg {speed} m/s: {loose:0.0} after {last:0.0} mm; " : "";
                last = loose;
            }
        });
        string all = string.Concat(wrong);
        Check("pool slate: with and without the rule of double hits it hops the same, and higher when it is struck harder", all.Length == 0, $"{count} strikes {all}");
    }

    // ---------- Energy ----------

    /// <summary>
    /// Balls that meet any nose of a table with any speed, way and spin, on the cloth, a hair above it or in the air. The
    /// rubber gives back part of the slip and turns the ball: together never more than the ball has brought.
    /// </summary>
    private static void NeverMore()
    {
        const int Parts = 40, Each = 5600;
        var more = new int[Parts];
        var count = new int[Parts];
        var most = new double[Parts];
        Parallel.For(0, Parts, Four, part =>
        {
            TableBody body = Body(PoolTables[part % 2]);
            var random = new Random(part);
            var sim = new PoolSim(body);
            for (int i = 0; i < Each; i++)
            {
                PoolBall ball = AtANose(body, random);
                double before = Energy(body, ball);
                sim.Start(new[] { ball }, null);
                for (int turn = 0; turn < 40 && sim.NoteCount == 0 && sim.Step(1); turn++)
                {
                }
                if (sim.NoteCount == 0 || sim.Notes[0].Kind != NoteKind.Cushion)
                {
                    continue;
                }
                double share = Energy(body, ball) / before;
                count[part]++;
                more[part] += share <= 1 + 1e-9 ? 0 : 1; // Also when it isn't a number.
                most[part] = Math.Max(most[part], share);
            }
        });
        Check("pool cushion: 200,000 balls at any speed and with any spin, and none has more energy than before", more.Sum() == 0 && count.Sum() >= 200000,
            $"{more.Sum()} of {count.Sum()}, {most.Max():0.000000} at most");

        // The hardest case for it: a ball that falls along the rail and turns with it, so that nothing slips. Friction costs it
        // nothing then, and the rubber turns it further the way it turns already.
        TableBody table = Body(TableSize.Pool9);
        double highest = 0;
        for (int i = 0; i < 20000; i++)
        {
            var random = new Random(i);
            double speed = 1 + 4 * random.NextDouble(), wayIn = (85 + 4.9 * random.NextDouble()) * Math.PI / 180;
            PoolBall ball = AtRail(table, speed, wayIn, 0, 0, out PoolSim sim, 0.006 + 0.004 * random.NextDouble());
            double falls = speed * random.NextDouble(), about = 0.95 + 0.1 * random.NextDouble();
            (ball.vz, ball.wx, ball.wz) = (-falls, about * falls / table.R, about * ball.vx / table.R);
            double before = Energy(table, ball);
            sim.Step(1);
            highest = Math.Max(highest, Energy(table, ball) / before);
        }
        Check("pool cushion: nor has one that only grazes the rail", highest <= 1 + 1e-9, $"{highest:0.0000000}");
    }

    private static double Energy(TableBody body, PoolBall ball) => PoolSim.G * (ball.z - body.R) + 0.5 * (ball.vx * ball.vx + ball.vy * ball.vy
        + ball.vz * ball.vz + 0.4 * body.R * body.R * (ball.wx * ball.wx + ball.wy * ball.wy + ball.wz * ball.wz));

    private static PoolBall AtANose(TableBody body, Random random)
    {
        int nose = random.Next(body.IsJaw.Length);
        double part = random.NextDouble(), x, y, outX, outY; // A place on the nose, and the way out of the rubber.
        if (nose < body.Segs.Length)
        {
            double[] s = body.Segs[nose];
            double ex = s[2] - s[0], ey = s[3] - s[1], length = Math.Sqrt(ex * ex + ey * ey);
            (x, y, outX, outY) = (s[0] + part * ex, s[1] + part * ey, -ey / length, ex / length);
            if (body.ToNose(x + 0.001 * outX, y + 0.001 * outY, out _, out _, out _) < 0)
            {
                (outX, outY) = (-outX, -outY);
            }
        }
        else
        {
            double[] s = body.Arcs[nose - body.Segs.Length];
            double mx = s[3] + part * (s[5] - s[3]), my = s[4] + part * (s[6] - s[4]), length = Math.Sqrt(mx * mx + my * my);
            (outX, outY) = (mx / length, my / length);
            (x, y) = (s[0] + s[2] * outX, s[1] + s[2] * outY);
        }
        double speed = 0.02 + 11 * random.NextDouble() * random.NextDouble(), turn = 3.1 * (random.NextDouble() - 0.5), far = body.cR + 1e-4 * speed,
            c = Math.Cos(turn), n = Math.Sin(turn), spin = 6 * speed / body.R * (random.Next(10) == 0 ? 10 : 1);
        PoolBall ball = Ball(body, x + far * outX, y + far * outY, speed * (-outX * c - outY * n), speed * (outX * n - outY * c));
        (ball.wx, ball.wy, ball.wz) = (spin * (random.NextDouble() - 0.5), spin * (random.NextDouble() - 0.5), spin * (random.NextDouble() - 0.5));
        int air = random.Next(4);
        ball.z += air == 1 ? 0.0006 * random.NextDouble() : air == 2 ? 0.012 * random.NextDouble() : 0;
        ball.vz = air == 2 ? speed * (random.NextDouble() - 0.5) : 0;
        ball.Mode = air is 1 or 2 ? BallMode.Air : BallMode.Table;
        return ball;
    }

    /// <summary>The middle of a ball right over the nose, or right below it: there the rubber has no way out that is level.</summary>
    private static void OnTheNose()
    {
        var cases = new List<(TableSize Table, double Up, double Vz)>();
        foreach (TableSize table in new[] { TableSize.Pool8, TableSize.Snooker12 })
        {
            TableBody body = Body(table);
            foreach (double up in new[] { -0.02, -0.01, 0, 0.004, body.h - body.R, body.h, body.top + body.R })
            {
                cases.AddRange(new[] { -1.0, 0, 0.3, 2 }.Select(vz => (table, up, vz)));
            }
        }
        var wrong = new string[cases.Count];
        Parallel.For(0, cases.Count, Four, i =>
        {
            (TableSize table, double up, double vz) = cases[i];
            TableBody body = Body(table);
            PoolBall ball = Ball(body, 0.3, 0.5 * body.W, 0.2, 0);
            ball.z += up;
            ball.vz = vz;
            ball.Mode = BallMode.Air;
            PoolSim sim = Start(body, ball);
            // One that sits deep in the slate, where no game brings it, stays pressed against the rubber. That is slow to work
            // out, and after a third of a second nothing new happens to it.
            while (sim.Tick < 3000 && sim.MicroTicks < 330 && sim.Step(1))
            {
            }
            bool isThere = Math.Abs(ball.x) < 99 && Math.Abs(ball.y) < 99 && Math.Abs(ball.z) < 9999 && Math.Abs(ball.wx) < 9999; // Not so when it isn't a number.
            wrong[i] = isThere ? "" : $"{table} {up * 1000:0.0} mm up, {vz} m/s; ";
        });
        Check("pool cushion: a ball right over the nose is still somewhere afterwards", wrong.All(w => w.Length == 0), string.Concat(wrong));
    }

    // ---------- The shot of 60 seconds ----------

    /// <summary>
    /// The cue ball has flown away, and one of the other four hangs over the corner pocket, held by the two beside it. All
    /// three touch, and there nobody counted how long it hangs: the shot ended only after the minute that is its limit.
    /// </summary>
    private static void Hanging()
    {
        double[] places =
        {
            1.0454417354903605, -0.494411840630959, 1.1020671392844228, -0.48637604276296059, 1.1619772959155732, -0.5387240676121321,
            1.1409395109675273, -0.5918591820633059, 1.1050244572742058, -0.5434671336003547,
        };
        string took = "";
        bool isShort = true;
        foreach (bool isOldRubber in new[] { true, false }) // It hung there with the old cushions.
        {
            TableBody body = Body(TableSize.Pool8);
            if (isOldRubber)
            {
                body = OldRubber(body);
            }
            var balls = new PoolBall[5];
            for (int i = 0; i < balls.Length; i++)
            {
                balls[i] = new PoolBall { Id = i, x = places[2 * i], y = places[2 * i + 1], z = body.R };
            }
            var strike = new PoolStrike { Around = 152578, Speed = 4512, Lift = 3, Side = 221, High = -109, Cue = CueKind.Jump };
            var stick = new CueStick(8);
            strike.ToStick(stick, TableSize.Pool8, body, balls[0]);
            var sim = new PoolSim(body);
            sim.Start(balls, stick);
            while (sim.Tick < 60000 && sim.Step(1))
            {
                sim.Stick = stick.First >= 0 && !stick.Touch ? null : sim.Stick;
            }
            isShort &= sim.Tick < 40000 && balls.All(ball => ball.Mode is BallMode.Rest or BallMode.Down or BallMode.Off);
            took += $"{0.001 * sim.Tick:0.0} s ";
        }
        Check("pool: a ball that hangs over a pocket between two others is pushed in too, and the shot ends", isShort, took);
    }

    /// <summary>The pool table as it was before its cushions were measured.</summary>
    private static TableBody OldRubber(TableBody body)
    {
        TableBody old = Copy(body);
        (old.ec0, old.ec1, old.muW, old.muJ, old.eT, old.above) = (0.95, 0.04, 0.14, 0.14, 0, 0);
        old.Segs = body.Segs.Select((s, i) => new[] { s[0], s[1], s[2], s[3], body.IsJaw[i] ? 0.75 : 1 }).ToArray();
        return old.Ready();
    }
}
