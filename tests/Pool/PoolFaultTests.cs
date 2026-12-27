using System;
using System.Collections.Generic;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>
/// Faults that somebody found who measured the first physics, each with the numbers that were wrong then. They lie at
/// the edges: a ball frozen to a cushion, one that hops over the rail, one that lies half over a hole.
/// </summary>
internal static class PoolFaultTests
{
    private const int Longest = 60000; // Ticks.

    private static readonly TableSize[] Tables = { TableSize.Pool8, TableSize.English7, TableSize.Snooker12 };

    public static void Run()
    {
        Neighbour();
        Rail();
        OnTheRail();
        MiddlePockets();
        AlongTheRail();
        HardShots();
        Notes();
        WhoWasFirst();
        TipInside();
        TipSpeeds();
        Edges();
        Squeezed();
        Clusters();
        InThePocket();
        Crowded();
        FallenInAContact();
        Loosened();
        Mirrored();
        Racks();
    }

    // ---------- Tools ----------

    private static TableBody Body(TableSize table, ClothSpeed cloth = ClothSpeed.Normal) => TableBodies.Of(table, cloth);

    private static PoolBall Lying(TableBody body, int id, double x, double y) => new() { Id = id, x = x, y = y, z = body.R };

    /// <summary>A ball that rolls, or slides without any spin.</summary>
    private static PoolBall Going(TableBody body, int id, double x, double y, double vx, double vy, bool isRolling = true)
    {
        PoolBall ball = Lying(body, id, x, y);
        ball.vx = vx;
        ball.vy = vy;
        ball.wx = isRolling ? -vy / body.R : 0;
        ball.wy = isRolling ? vx / body.R : 0;
        ball.Mode = BallMode.Table;
        return ball;
    }

    private static PoolSim Play(TableBody body, int ticks, params PoolBall[] balls) => Play(body, ticks, null, balls);

    private static PoolSim Play(TableBody body, int ticks, CueStick stick, params PoolBall[] balls)
    {
        var sim = new PoolSim(body);
        sim.Start(balls, stick);
        while (sim.Tick < ticks && sim.Step(Math.Min(PoolSim.MaxStep, ticks - sim.Tick)))
        {
        }
        return sim;
    }

    /// <summary>Metres per second, squared and halved: the height counts too.</summary>
    private static double Energy(TableBody body, PoolBall ball) => PoolSim.G * (ball.z - body.R) + 0.5 * (ball.vx * ball.vx + ball.vy * ball.vy
        + ball.vz * ball.vz + 0.4 * body.R * body.R * (ball.wx * ball.wx + ball.wy * ball.wy + ball.wz * ball.wz));

    private static bool IsAPlace(PoolBall ball) => Math.Abs(ball.x) < 9 && Math.Abs(ball.y) < 9 && Math.Abs(ball.z) < 9;

    /// <summary>The middle of a ball is behind the line of the noses, lower than they are, and not at a pocket.</summary>
    private static bool IsInTheRail(TableBody body, PoolBall ball)
    {
        if (ball.Mode >= BallMode.Down || ball.z >= body.h || Math.Max(Math.Abs(ball.x) - body.L / 2, Math.Abs(ball.y) - body.W / 2) <= 0)
        {
            return false;
        }
        foreach (double[] hole in body.Holes)
        {
            double x = ball.x - hole[0], y = ball.y - hole[1], near = hole[2] + 0.09;
            if (x * x + y * y < near * near)
            {
                return false;
            }
        }
        return true;
    }

    private static int CountOff(PoolSim sim)
    {
        int count = 0;
        for (int i = 0; i < sim.NoteCount; i++)
        {
            count += sim.Notes[i].Kind == NoteKind.Off ? 1 : 0;
        }
        return count;
    }

    // ---------- Cushions ----------

    /// <summary>
    /// A ball that touches the cushion is hit straight on. A third ball lies beside it and is never touched. It used to
    /// make the rubber lose nothing: 0.96 of the speed came back instead of 0.68.
    /// </summary>
    private static void Neighbour()
    {
        double worst = 0, least = 1, most = 0;
        string at = "";
        foreach (TableSize table in Tables)
        {
            TableBody body = Body(table);
            foreach (double speed in new[] { 1.0, 2, 4, 6 })
            {
                foreach (double angle in new[] { 0, 0.5 })
                {
                    double[] alone = Frozen(body, speed, angle, -1);
                    foreach (double gap in new[] { 0.0002, 0.0006, 0.003 })
                    {
                        double[] beside = Frozen(body, speed, angle, gap);
                        double off = Math.Max(Math.Abs(beside[0] - alone[0]), Math.Abs(beside[1] - alone[1])) / speed;
                        if (off >= worst)
                        {
                            worst = off;
                            at = $"{table} {speed} m/s, {angle} rad, {gap * 1000} mm";
                        }
                        double back = angle > 0 ? 0.65 : -beside[1] / speed;
                        least = Math.Min(least, back);
                        most = Math.Max(most, back);
                    }
                }
            }
        }
        Check("pool: a ball frozen to the cushion comes back the same with and without a neighbour", worst < 0.02 && least > 0.5 && most < 0.8,
            $"{100 * worst:0.0} % of the speed at {at}; {least:0.00} to {most:0.00} of it come back");
    }

    /// <summary>The speed of the ball that hits, along and across the cushion.</summary>
    private static double[] Frozen(TableBody body, double speed, double angle, double gap)
    {
        double x = 0.25 * body.L, y = 0.5 * body.W - body.cR, far = 2 * body.R + 0.05;
        PoolBall one = Going(body, 0, x - far * Math.Sin(angle), y - far * Math.Cos(angle), speed * Math.Sin(angle), speed * Math.Cos(angle), false),
            frozen = Lying(body, 1, x, y);
        int ticks = (int)(1000 * (0.05 / speed + 0.012));
        // On the side to which the frozen ball doesn't go.
        Play(body, ticks, gap < 0 ? new[] { one, frozen } : new[] { one, frozen, Lying(body, 2, x - 2 * body.R - gap, y) });
        return new[] { one.vx, one.vy };
    }

    /// <summary>
    /// Balls that hop against the rail and over it. One in a hundred used to sink into the wood, and then lay under the
    /// table. Whatever comes to rest lies on the cloth or is off the table.
    /// </summary>
    private static void Rail()
    {
        var chance = new Random(5);
        string wrong = "";
        double gain = 0;
        int off = 0, down = 0;
        const int shots = 2500;
        foreach (TableSize table in Tables)
        {
            TableBody body = Body(table);
            var sim = new PoolSim(body);
            int sunk = 0, unsaid = 0, endless = 0;
            for (int i = 0; i < shots; i++)
            {
                double speed = 1 + 6 * chance.NextDouble(), angle = 2 * Math.PI * chance.NextDouble();
                PoolBall ball = Going(body, 0, (chance.NextDouble() - 0.5) * 0.9 * body.L, (chance.NextDouble() - 0.5) * 0.8 * body.W, speed * Math.Cos(angle),
                    speed * Math.Sin(angle));
                ball.vz = 0.3 + 1.6 * chance.NextDouble();
                ball.Mode = BallMode.Air;
                sim.Start(new[] { ball }, null);
                bool isIn = false;
                double energy = Energy(body, ball);
                while (sim.Tick < Longest && sim.Step())
                {
                    isIn |= IsInTheRail(body, ball) || !IsAPlace(ball);
                    double now = Energy(body, ball);
                    gain = Math.Max(gain, now - energy);
                    energy = now;
                }
                sunk += isIn ? 1 : 0;
                endless += sim.Tick >= Longest ? 1 : 0;
                bool isLying = ball.Mode == BallMode.Rest && ball.zb == 0;
                unsaid += CountOff(sim) != (ball.Mode == BallMode.Off ? 1 : 0) || (ball.Mode < BallMode.Down && !isLying) ? 1 : 0;
                off += ball.Mode == BallMode.Off ? 1 : 0;
                down += ball.Mode == BallMode.Down ? 1 : 0;
            }
            wrong += sunk + unsaid + endless > 0 ? $" {table}: {sunk} in the rail, {unsaid} lost without a word, {endless} endless;" : "";
        }
        Check("pool: no ball goes through the rail", wrong.Length == 0 && off > 100 && down > 100, $"{3 * shots} shots, {off} off the table, {down} potted{wrong}");
        // Half a centimetre of height, where the wood of a pocket meets the rubber.
        Check("pool: no ball gets faster or higher by itself", gain < 0.05, $"{gain:0.00000} m2/s2");
    }

    /// <summary>A ball that comes down on the rail and stays there. It used to lie there for the rest of the game.</summary>
    private static void OnTheRail()
    {
        int good = 0, count = 0;
        foreach (TableSize table in Tables)
        {
            TableBody body = Body(table);
            for (int side = 0; side < 4; side++)
            {
                double x = side == 0 ? 0.5 * body.L + 0.05 : side == 2 ? -0.5 * body.L - 0.05 : 0.3, y = side == 1 ? 0.5 * body.W + 0.05 : side == 3 ? -0.5 * body.W - 0.05 : 0.2;
                PoolBall ball = Going(body, 0, x, y, side % 2 == 0 ? 0 : 0.05, side % 2 == 0 ? 0.05 : 0);
                ball.z = body.top + body.R + 0.01;
                ball.Mode = BallMode.Air;
                PoolSim sim = Play(body, Longest, ball);
                count++;
                good += ball.Mode == BallMode.Off && CountOff(sim) == 1 && ball.z > body.top && !IsInTheRail(body, ball) ? 1 : 0;
            }
        }
        Check("pool: a ball that stays lying on the rail is off the table, and is reported", good == count, $"{good} of {count}");
    }

    // ---------- Pockets ----------

    private static bool Drops(TableBody body, double speed, double off, double degrees, int pocket)
    {
        double[] hole = body.Holes[pocket];
        double angle = degrees * Math.PI / 180, x = Math.Cos(angle), y = Math.Sin(angle), mouthX = hole[0] - hole[7] * hole[2], mouthY = hole[1] - hole[8] * hole[2];
        PoolBall ball = Going(body, 0, mouthX - 0.5 * x - off * y, mouthY - 0.5 * y + off * x, speed * x, speed * y);
        Play(body, Longest, ball);
        return ball.Mode == BallMode.Down;
    }

    /// <summary>
    /// How wide the way into a middle pocket is, in mm. The slate used to have a lip at the back of the hole as well, and
    /// threw every fast ball out again: 10 mm were left at the snooker table, and none at 60 degrees at the English one.
    /// </summary>
    private static void MiddlePockets()
    {
        double least = 99, leastAcross = 99;
        string all = "";
        foreach (TableSize table in Tables)
        {
            foreach (double speed in new[] { 2.0, 3, 4 })
            {
                foreach (double degrees in new[] { 90.0, 60 })
                {
                    double wide = 0;
                    for (double off = -0.05; off < 0.0505; off += 0.002)
                    {
                        wide += Drops(Body(table), speed, off, degrees, 4) ? 2 : 0;
                    }
                    all += $" {wide:0}";
                    least = degrees > 80 ? Math.Min(least, wide) : least;
                    leastAcross = degrees < 80 ? Math.Min(leastAcross, wide) : leastAcross;
                }
            }
            all += ",";
        }
        Check("pool: a middle pocket takes fast balls", least >= 58 && leastAcross >= 44, $"mm wide at 2, 3 and 4 m/s, each straight and from the side:{all}");
    }

    /// <summary>
    /// Along the cushion into the corner of the snooker table, 5 mm off the rubber, from 0.8 m. The jaws were as lively
    /// as the cushion, so that half a degree was all that went in.
    /// </summary>
    private static void AlongTheRail()
    {
        TableBody body = Body(TableSize.Snooker12);
        double least = 9;
        string all = "";
        foreach (double speed in new[] { 1.0, 2, 3, 4 })
        {
            double wide = 0;
            for (double degrees = -1; degrees < 4; degrees += 0.05)
            {
                double angle = degrees * Math.PI / 180;
                PoolBall ball = Going(body, 0, 0.5 * body.L - 0.8, 0.5 * body.W - body.cR - 0.005, speed * Math.Cos(angle), speed * Math.Sin(angle));
                Play(body, Longest, ball);
                wide += ball.Mode == BallMode.Down ? 0.05 : 0;
            }
            least = Math.Min(least, wide);
            all += $" {wide:0.00}";
        }
        Check("pool: balls along the cushion go into the corner of the snooker table", least > 1.6, $"degrees at 1, 2, 3 and 4 m/s:{all}");
    }

    /// <summary>A hard shot up and down the snooker table. The rubber used to die above 3.5 m/s, so that nothing got past 4 lengths.</summary>
    private static void HardShots()
    {
        double normal = Lengths(Body(TableSize.Snooker12), 12), fast = Lengths(Body(TableSize.Snooker12, ClothSpeed.Fast), 12),
            middle = Lengths(Body(TableSize.Snooker12, ClothSpeed.Fast), 8);
        Check("pool: a hard shot goes up and down the snooker table five times", normal is > 4.9 and < 6 && fast is > 5.2 and < 6.5 && middle > 4.4,
            $"{normal:0.0} lengths at 12 m/s, {fast:0.0} on fast cloth, {middle:0.0} at 8 m/s");
    }

    private static double Lengths(TableBody body, double speed)
    {
        PoolBall ball = Going(body, 0, -0.5 * body.L + 0.3, 0.1, speed, 0);
        var sim = new PoolSim(body);
        sim.Start(new[] { ball }, null);
        double way = 0, x = ball.x;
        while (sim.Tick < Longest && sim.Step())
        {
            way += Math.Abs(ball.x - x);
            x = ball.x;
        }
        return way / body.L;
    }

    /// <summary>A ball put down with its middle over a hole falls, and one that is only rounded over the edge doesn't.</summary>
    private static void Edges()
    {
        string wrong = "";
        foreach (TableSize table in Tables)
        {
            TableBody body = Body(table);
            for (int pocket = 0; pocket < body.Holes.Length; pocket++)
            {
                double[] hole = body.Holes[pocket];
                foreach (double over in new[] { -0.001, 0.00002, 0.001, 0.004, 0.010 })
                {
                    double from = hole[2] + hole[3] - over;
                    PoolBall ball = Lying(body, 0, hole[0] - from * hole[7], hole[1] - from * hole[8]), other = Going(body, 1, 0, 0, 0.1, 0);
                    PoolBall[] both = { ball, other };
                    PoolSim.Loosen(body, both);
                    Play(body, Longest, both);
                    bool falls = over > 0.0005;
                    wrong += ball.Mode != (falls ? BallMode.Down : BallMode.Rest) || (falls && ball.Pocket != pocket) ? $" {table} {pocket} {1000 * over} mm: {ball.Mode}" : "";
                }
            }
        }
        Check("pool: a ball that is put over a hole falls into it", wrong.Length == 0, wrong);
    }

    // ---------- What is written down ----------

    /// <summary>
    /// Every contact of soft and hard shots into a pile. The speed was taken anew in each millisecond, so that more than
    /// a third had none, and the hardest hit of a break made no sound. The times went back in one shot of four.
    /// </summary>
    private static void Notes()
    {
        var chance = new Random(12);
        var layout = new PoolLayout();
        int count = 0, silent = 0, back = 0, misplaced = 0, wrongRail = 0, jaws = 0, soft = 0;
        foreach (TableSize table in Tables)
        {
            TableBody body = Body(table);
            for (int i = 0; i < 12; i++)
            {
                PoolRacks.Set(table == TableSize.Snooker12 ? PoolGame.Snooker : PoolGame.EightBall, TablePlan.Of(table), 15, chance, layout);
                var balls = new PoolBall[PoolBalls.Count(layout.On)];
                int at = 0;
                for (int ball = 0; ball < PoolBalls.Most; ball++)
                {
                    if (PoolBalls.Has(layout.On, ball))
                    {
                        balls[at++] = Lying(body, ball, layout.XOf(ball), layout.YOf(ball));
                    }
                }
                PoolSim.Loosen(body, balls);
                double speed = i % 3 == 0 ? 1 : i % 3 == 1 ? 2.5 : 6;
                var stick = new CueStick(8);
                PoolStrike.Round(new V3(1, 0.03 * (chance.NextDouble() - 0.5), -0.05), speed, 0, 0, CueKind.Usual, false).ToStick(stick, table, body, balls[0]);
                PoolSim sim = Play(body, Longest, stick, balls);
                double first = 0;
                for (int n = 0; n < sim.NoteCount; n++)
                {
                    ShotNote note = sim.Notes[n];
                    count++;
                    silent += note.Speed > 0 || note.Kind == NoteKind.Free ? 0 : 1;
                    back += n > 0 && note.Time < sim.Notes[n - 1].Time ? 1 : 0;
                    if (note.Kind == NoteKind.Ball)
                    {
                        double full = Math.Abs(note.Other.x - note.At.x) / (2 * body.R);
                        first = first == 0 && note.Time < 3 / speed ? note.Speed / full : first;
                        misplaced += Math.Abs((note.At - note.Other).Len - 2 * body.R) < 0.0002 ? 0 : 1;
                    }
                    if (note.Kind == NoteKind.Cushion)
                    {
                        jaws += note.IsJaw ? 1 : 0;
                        double x = note.Rail == 0 ? 0.5 * body.L - note.At.x : 0.5 * body.L + note.At.x, y = note.Rail == 1 ? 0.5 * body.W - note.At.y : 0.5 * body.W + note.At.y;
                        double from = note.Rail % 2 == 0 ? x : y;
                        wrongRail += note.IsJaw || (note.Rail >= 0 && Math.Abs(from - body.cR) < 0.004) ? 0 : 1;
                    }
                }
                soft += first == 0 || (first > 0.6 * speed && first < 2 * speed) ? 0 : 1;
            }
        }
        Check("pool: every contact has a speed", silent == 0 && soft == 0 && count > 1500, $"{silent} of {count} without; {soft} first hits too soft");
        Check("pool: the contacts come in the order of their times", back == 0, $"{back} of {count} go back");
        Check("pool: a contact knows its place and its cushion", misplaced == 0 && wrongRail == 0 && jaws > 10, $"{misplaced} and {wrongRail} wrong, {jaws} at pockets");
    }

    /// <summary>The cue ball meets two balls, one a moment after the other: the referee asks which was first.</summary>
    private static void WhoWasFirst()
    {
        TableBody body = Body(TableSize.Pool8);
        string wrong = "";
        double far = 2 * body.R;
        foreach (double speed in new[] { 0.5, 1, 3, 8 })
        {
            foreach (double gap in new[] { 0.00002, 0.0001, 0.0002, 0.0005 })
            {
                foreach (int first in new[] { 1, 2 })
                {
                    double near = first == 1 ? 0 : gap, other = first == 1 ? gap : 0;
                    PoolBall one = Lying(body, 1, far * Math.Cos(0.61) + near, far * Math.Sin(0.61)), two = Lying(body, 2, far * Math.Cos(0.70) + other, -far * Math.Sin(0.70));
                    PoolSim sim = Play(body, 200 + (int)(100 / speed), Going(body, 0, -0.05, 0, speed, 0), one, two);
                    int hit = 0;
                    for (int i = sim.NoteCount - 1; i >= 0; i--)
                    {
                        hit = sim.Notes[i].Kind == NoteKind.Ball && Math.Min(sim.Notes[i].A, sim.Notes[i].B) == 0 ? Math.Max(sim.Notes[i].A, sim.Notes[i].B) : hit;
                    }
                    wrong += hit == first ? "" : $" {speed} m/s {1000 * gap} mm: {hit}";
                }
            }
        }
        Check("pool: of two balls the one that was touched first is written down first", wrong.Length == 0, wrong);
    }

    // ---------- The cue ----------

    private static CueStick Held(TableBody body, Func<double, V3> tip, V3 way, double seconds)
    {
        var stick = new CueStick(512);
        CueKinds.Set(stick, CueKinds.Of(TableSize.Pool8, CueKind.Usual), body);
        stick.Clear();
        for (double time = 0; time < seconds; time += 1 / 90.0)
        {
            V3 at = tip(time);
            stick.Sample(time, at.x, at.y, at.z, way.x, way.y, way.z);
        }
        return stick;
    }

    /// <summary>
    /// A tip that is in the ball already, as when the headset wakes up or the ball is put down there: it used to shoot
    /// away with up to 62 m/s. Swept through the ball from the side it isn't a stroke either.
    /// </summary>
    private static void TipInside()
    {
        TableBody body = Body(TableSize.Pool8);
        double fastest = 0, sideways = 0, turned = 0, deep = 0;
        foreach (double inside in new[] { 0.0005, 0.001, 0.002, 0.005, 0.010, 0.020 })
        {
            PoolBall ball = Lying(body, 0, 0, 0);
            Play(body, 300, Held(body, _ => new V3(-body.R + inside, 0, body.R), new V3(1, 0, 0), 0.4), ball);
            fastest = Math.Max(fastest, Math.Abs(ball.x) + ball.Speed);
            // Drawn back until it is free, and then pushed: now it is a stroke.
            ball = Lying(body, 0, 0, 0);
            PoolSim sim = Play(body, 600, Held(body, t => new V3(-body.R + (t < 0.2 ? inside - 0.2 * t : inside - 0.04 + 0.5 * (t - 0.2)), 0, body.R), new V3(1, 0, 0), 0.8), ball);
            turned += sim.NoteCount > 0 && ball.x > 0.05 ? 1 : 0;
        }
        foreach (double behind in new[] { 0.003, 0.010, 0.028 })
        {
            PoolBall ball = Lying(body, 0, 0, 0);
            Play(body, 300, Held(body, t => new V3(-body.R + behind, -0.1 + t, body.R), new V3(1, 0, 0), 0.4), ball);
            sideways = Math.Max(sideways, ball.Speed);
        }
        // Frozen to a cushion, and the hand goes on through both.
        foreach (double speed in new[] { 0.5, 3, 8 })
        {
            PoolBall ball = Lying(body, 0, 0.5 * body.L - body.cR, 0.2);
            double from = ball.x - body.R - 0.05;
            var sim = new PoolSim(body);
            sim.Start(new[] { ball }, Held(body, t => new V3(from + speed * t, 0.2, body.R), new V3(1, 0, 0), 0.05 / speed + 0.4));
            while (sim.Tick < 1000 && sim.Step())
            {
                deep = Math.Max(deep, IsInTheRail(body, ball) || !IsAPlace(ball) ? 99 : ball.Speed / speed);
            }
        }
        Check("pool: a tip that is in the ball already pushes nothing until it has been outside", fastest == 0 && turned == 6, $"{fastest:0.00} m/s, {turned} of 6 strokes after it");
        Check("pool: a tip that is swept through the ball from the side pushes nothing", sideways == 0, $"{sideways:0.00} m/s");
        Check("pool: a cue that goes on into the cushion doesn't shoot the ball away", deep is > 0.3 and < 2, $"{deep:0.0} times as fast as the hand");
    }

    /// <summary>What stops a tip that is too deep doesn't touch a stroke, however hard.</summary>
    private static void TipSpeeds()
    {
        double least = 9, most = 0;
        foreach (TableSize table in Tables)
        {
            TableBody body = Body(table);
            foreach (CueKind cue in new[] { CueKind.Usual, CueKind.Break, CueKind.Jump, CueKind.LowSquirt })
            {
                foreach (double speed in new[] { 0.1, 1, 5, 12 })
                {
                    PoolBall ball = Lying(body, 0, 0, 0);
                    var stick = new CueStick(8);
                    PoolStrike strike = PoolStrike.Round(new V3(1, 0, 0), speed, 0, 0, cue, false);
                    strike.ToStick(stick, table, body, ball);
                    Play(body, 10, stick, ball);
                    CueKinds.Numbers kind = CueKinds.Of(table, cue);
                    double wanted = strike.MetresPerSecond * (1 + kind.Bounce) * kind.Mass / (kind.Mass + body.m), share = ball.Speed / wanted;
                    least = Math.Min(least, share);
                    most = Math.Max(most, share);
                }
            }
        }
        Check("pool: a straight stroke gives the speed that the masses say, slow or hard", least > 0.93 && most < 1.03, $"{least:0.000} to {most:0.000} of it");
    }

    // ---------- Many at once ----------

    /// <summary>Balls in a row that touch each other and a cushion or lie in a corner, hit hard: nothing may explode.</summary>
    private static void Squeezed()
    {
        var chance = new Random(8);
        string wrong = "";
        double most = 0;
        foreach (TableSize table in Tables)
        {
            TableBody body = Body(table);
            for (int i = 0; i < 60; i++)
            {
                double speed = 0.5 + 9 * chance.NextDouble(), angle = i % 3 * 0.4, side = 0.5 * body.W - body.cR, x = i % 2 == 0 ? 0.3 : 0.5 * body.L - body.cR - 0.1;
                double gap = i % 4 * 0.00001, step = 2 * body.R + gap;
                var balls = new PoolBall[2 + i % 4];
                for (int n = 1; n < balls.Length; n++)
                {
                    balls[n] = Lying(body, n, x + (n - 1) * step * Math.Sin(angle), side - (n - 1) * step * Math.Cos(angle));
                }
                PoolBall last = balls[balls.Length - 1];
                balls[0] = Going(body, 0, last.x + 0.003, last.y - 2 * body.R - 0.03, 0.01, speed);
                var sim = new PoolSim(body);
                sim.Start(balls, null);
                double before = 1;
                bool isWrong = false;
                foreach (PoolBall ball in balls)
                {
                    before += Energy(body, ball);
                }
                while (sim.Tick < Longest && sim.Step())
                {
                    double energy = 1;
                    foreach (PoolBall ball in balls)
                    {
                        energy += ball.Mode < BallMode.Down ? Energy(body, ball) : 0;
                        isWrong |= IsInTheRail(body, ball) || !IsAPlace(ball);
                    }
                    most = Math.Max(most, energy / before);
                }
                wrong += isWrong || sim.Tick >= Longest || !sim.IsCalm ? $" {table} {i}" : "";
            }
        }
        Check("pool: a row of balls between the cue ball and the cushion doesn't explode", wrong.Length == 0 && most < 1.01, $"{most:0.000} of the energy{wrong}");
    }

    /// <summary>
    /// Heaps of 2 to 8 balls anywhere, half of them at the cushions and in the pockets, and one ball that is shot into the
    /// others, with any spin and sometimes in the air. Whatever happens: no energy from nowhere, no ball in the rail or in
    /// another one, and an end.
    /// </summary>
    private static void Clusters()
    {
        const int Shots = 150;
        var chance = new Random(12);
        string wrong = "";
        double most = 0;
        int count = 0;
        foreach (TableSize table in Tables)
        {
            TableBody body = Body(table);
            for (int i = 0; i < Shots; i++)
            {
                PoolBall[] balls = Heap(body, chance, i);
                PoolBall shot = balls[0], other = balls[balls.Length - 1];
                double angle = Math.Atan2(other.y - shot.y, other.x - shot.x) + 1.5 * (chance.NextDouble() - 0.5), speed = 0.3 + 11 * chance.NextDouble();
                shot.vx = speed * Math.Cos(angle);
                shot.vy = speed * Math.Sin(angle);
                shot.wx = -2 * chance.NextDouble() * shot.vy / body.R;
                shot.wy = 2 * chance.NextDouble() * shot.vx / body.R;
                shot.wz = 100 * (chance.NextDouble() - 0.5);
                shot.vz = i % 3 == 0 ? 1.5 * chance.NextDouble() : 0;
                shot.Mode = i % 3 == 0 ? BallMode.Air : BallMode.Table;
                double before = 0.05 + Energy(body, shot), top = 0;
                var sim = new PoolSim(body);
                sim.Start(balls, null);
                bool isWrong = false;
                while (sim.Tick < Longest && sim.Step())
                {
                    double energy = 0;
                    foreach (PoolBall ball in balls)
                    {
                        energy += ball.Mode < BallMode.Down ? Energy(body, ball) : 0;
                        isWrong |= IsInTheRail(body, ball) || !IsAPlace(ball);
                    }
                    top = Math.Max(top, energy / before);
                }
                for (int a = 0; a < balls.Length; a++)
                {
                    for (int b = 0; b < a; b++)
                    {
                        isWrong |= balls[a].Mode == BallMode.Rest && balls[b].Mode == BallMode.Rest && Apart(balls[a], balls[b]) < 2 * body.R - 2e-6;
                    }
                }
                most = Math.Max(most, top);
                count++;
                wrong += isWrong || top > 1.02 || sim.Tick >= Longest || !sim.IsCalm ? $" {table} {i}" : "";
            }
        }
        Check("pool: heaps of balls at cushions and pockets stay in one piece", wrong.Length == 0, $"{count} shots, {most:0.000} of the energy at the most{wrong}");
    }

    private static double Apart(PoolBall a, PoolBall b) => Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));

    /// <summary>Balls that touch or almost touch, one beside another.</summary>
    private static PoolBall[] Heap(TableBody body, Random chance, int number)
    {
        double farX = body.L / 2 - body.cR, farY = body.W / 2 - body.cR;
        var balls = new List<PoolBall>
        {
            Lying(body, 0, number % 2 == 0 ? farX - 0.1 * chance.NextDouble() : farX * (2 * chance.NextDouble() - 1),
                number % 3 == 0 ? 0.1 * chance.NextDouble() - farY : farY * (2 * chance.NextDouble() - 1)),
        };
        int wanted = 2 + chance.Next(7);
        for (int tries = 0; tries < 400 && (balls.Count < wanted || balls.Count < 2); tries++)
        {
            PoolBall from = balls[chance.Next(balls.Count)];
            double angle = 2 * Math.PI * chance.NextDouble(), away = 2 * body.R * (chance.Next(3) == 0 ? 1 : 1 + 0.3 * chance.NextDouble());
            PoolBall next = Lying(body, balls.Count, Math.Max(-farX, Math.Min(farX, from.x + away * Math.Cos(angle))),
                Math.Max(-farY, Math.Min(farY, from.y + away * Math.Sin(angle))));
            if (balls.TrueForAll(ball => Apart(ball, next) > 2 * body.R - 1e-5))
            {
                balls.Add(next);
            }
        }
        PoolBall[] all = balls.ToArray();
        PoolSim.Loosen(body, all);
        return all;
    }

    /// <summary>A ball that is shot into a pocket: from one side in front of it, more or less at its middle.</summary>
    private static PoolBall IntoPocket(TableBody body, Random chance, int id, double[] hole, double seconds)
    {
        double angle = 2.4 * (chance.NextDouble() - 0.5), away = 0.06 + 0.25 * chance.NextDouble();
        double farX = body.L / 2 - body.cR, farY = body.W / 2 - body.cR, cos = Math.Cos(angle), sin = Math.Sin(angle);
        double x = Math.Max(-farX, Math.Min(farX, hole[0] - away * (hole[7] * cos - hole[8] * sin)));
        double y = Math.Max(-farY, Math.Min(farY, hole[1] - away * (hole[8] * cos + hole[7] * sin)));
        double vx = (hole[0] - x + 0.03 * (chance.NextDouble() - 0.5)) / seconds, vy = (hole[1] - y + 0.03 * (chance.NextDouble() - 0.5)) / seconds;
        PoolBall ball = Going(body, id, x, y, vx, vy);
        ball.wz = 60 * (chance.NextDouble() - 0.5);
        return ball;
    }

    /// <summary>
    /// The walls of a pocket began all at once, at an angle or at a height, and put a ball that came round them up to
    /// 12 mm elsewhere. One that lay there already was then thrown out with many times the energy.
    /// </summary>
    private static void InThePocket()
    {
        var chance = new Random(14);
        double most = 0;
        string where = "";
        int down = 0;
        foreach (TableSize table in Tables)
        {
            TableBody body = Body(table);
            for (int i = 0; i < 1200; i++)
            {
                int pocket = chance.Next(body.Holes.Length);
                PoolBall ball = IntoPocket(body, chance, 0, body.Holes[pocket], 0.03 + 0.4 * chance.NextDouble());
                var sim = new PoolSim(body);
                sim.Start(new[] { ball }, null);
                double x = ball.x, y = ball.y, z = ball.z, speed = ball.Speed;
                int tick = 0;
                while (sim.Tick < 1500 && sim.Step())
                {
                    double moved = Math.Sqrt((ball.x - x) * (ball.x - x) + (ball.y - y) * (ball.y - y) + (ball.z - z) * (ball.z - z));
                    double jump = moved - Math.Max(speed, ball.Speed) * (sim.Tick - tick) * PoolSim.TickTime;
                    if (jump > most)
                    {
                        most = jump;
                        where = $"{table}, pocket {pocket}, shot {i}, {sim.Tick} ms";
                    }
                    (x, y, z, speed, tick) = (ball.x, ball.y, ball.z, ball.Speed, sim.Tick);
                }
                down += ball.Mode == BallMode.Down ? 1 : 0;
            }
        }
        // One that is pushed by a wall may be 1 mm in a tick further than by its own speed.
        Check("pool: a ball doesn't jump in a pocket", most < 0.0011 && down > 1000, $"{1000 * most:0.00} mm at the most: {where}; {down} potted");
    }

    /// <summary>Two to five balls that come to one pocket in the same moment.</summary>
    private static void Crowded()
    {
        var chance = new Random(15);
        double most = 0;
        string wrong = "";
        int shots = 0, down = 0;
        foreach (TableSize table in Tables)
        {
            TableBody body = Body(table);
            for (int i = 0; i < 400; i++)
            {
                double[] hole = body.Holes[chance.Next(body.Holes.Length)];
                double seconds = 0.03 + 0.1 * chance.NextDouble(), before = 0.05;
                var heap = new List<PoolBall>();
                for (int tries = 0, wanted = 2 + chance.Next(4); tries < 60 && heap.Count < wanted; tries++)
                {
                    PoolBall next = IntoPocket(body, chance, heap.Count, hole, seconds);
                    if (heap.TrueForAll(ball => Apart(ball, next) > 2 * body.R + 1e-5))
                    {
                        heap.Add(next);
                        before += Energy(body, next);
                    }
                }
                PoolBall[] balls = heap.ToArray();
                var sim = new PoolSim(body);
                sim.Start(balls, null);
                double top = 0;
                bool isWrong = false;
                while (sim.Tick < Longest && sim.Step())
                {
                    double energy = 0;
                    foreach (PoolBall ball in balls)
                    {
                        energy += Math.Max(0, Energy(body, ball));
                        isWrong |= IsInTheRail(body, ball) || !IsAPlace(ball);
                    }
                    top = Math.Max(top, energy / before);
                }
                sim.EndNotes();
                for (int n = 1; n < sim.NoteCount; n++)
                {
                    isWrong |= sim.Notes[n].Time < sim.Notes[n - 1].Time;
                }
                foreach (PoolBall ball in balls)
                {
                    down += ball.Mode == BallMode.Down ? 1 : 0;
                    isWrong |= ball.Mode < BallMode.Down && ball.Mode != BallMode.Rest;
                }
                shots++;
                most = Math.Max(most, top);
                wrong += isWrong || top > 1.02 ? $" {table} {i}" : "";
            }
        }
        Check("pool: five balls at once in one pocket don't fly out of it", wrong.Length == 0 && down > 1000, $"{shots} shots, {most:0.000} of the energy at the most, {down} potted{wrong}");
    }

    /// <summary>
    /// A ball counts as fallen while others push it from above. Their contact was never over then, and as the contacts
    /// come in their order, none after it was heard or judged until the end of the shot.
    /// </summary>
    private static void FallenInAContact()
    {
        TableBody body = Body(TableSize.Pool8);
        double[] hole = body.Holes[4];
        PoolBall Falling(int id, double off, double z, double speed) => new()
        {
            Id = id, x = hole[4], y = hole[5] + off, z = z, vz = -speed, Mode = BallMode.Rim,
        };
        int stuck = 0, shots = 0;
        for (double gap = 0.0005; gap < 0.0125; gap += 0.00003)
        {
            double low = 0.003 - 1.2 * body.R, next = low + 2 * body.R + gap;
            var balls = new[]
            {
                Falling(0, 0, low, 2), Falling(1, -0.001, next, 5), Falling(2, -0.001, next + 2 * body.R + 0.0001, 5),
                Going(body, 3, -0.3, 0, 0.5, 0),
            };
            PoolSim sim = Play(body, 60, balls);
            stuck += sim.Ready < sim.NoteCount || !sim.IsCalm ? 1 : 0;
            shots++;
        }
        Check("pool: a contact is over when one of the two has fallen", stuck == 0, $"{stuck} of {shots} open");
    }

    /// <summary>Balls that lie in each other, in the rubber or in both, as rounding or a hand may leave them.</summary>
    private static void Loosened()
    {
        var chance = new Random(6);
        double deepest = 0, moved = 0;
        foreach (TableSize table in Tables)
        {
            TableBody body = Body(table);
            for (int i = 0; i < 200; i++)
            {
                double x = 0.2 + 0.2 * chance.NextDouble(), y = 0.5 * body.W - body.cR + 0.00005 * (chance.NextDouble() - 0.5), step = 2 * body.R - 0.00003;
                PoolBall[] balls = { Lying(body, 0, x, y), Lying(body, 1, x + step, y), Lying(body, 2, x + 0.5 * step, y - 0.866 * step), Lying(body, 3, x - 0.5 * step, y - 0.866 * step) };
                PoolSim.Loosen(body, balls);
                for (int a = 0; a < balls.Length; a++)
                {
                    deepest = Math.Max(deepest, balls[a].y + body.cR - 0.5 * body.W);
                    moved = Math.Max(moved, a == 0 ? Math.Abs(balls[a].x - x) + Math.Abs(balls[a].y - y) : 0);
                    for (int b = a + 1; b < balls.Length; b++)
                    {
                        double dx = balls[a].x - balls[b].x, dy = balls[a].y - balls[b].y;
                        deepest = Math.Max(deepest, 2 * body.R - Math.Sqrt(dx * dx + dy * dy));
                    }
                }
            }
        }
        Check("pool: balls are parted from each other and from the rubber before a shot", deepest < 1e-9 && moved < 0.0002, $"{1e6 * deepest:0.000} and {1e6 * moved:0} millionths of a metre");
    }

    /// <summary>What goes left goes the same way to the right.</summary>
    private static void Mirrored()
    {
        var chance = new Random(3);
        double worst = 0;
        foreach (TableSize table in Tables)
        {
            TableBody body = Body(table);
            for (int i = 0; i < 40; i++)
            {
                double x = 0.3 * chance.NextDouble(), y = 0.2 * chance.NextDouble(), vx = 1 + 2 * chance.NextDouble(), vy = 1 + chance.NextDouble();
                PoolBall one = Going(body, 0, x, y, vx, vy), other = Going(body, 0, x, -y, vx, -vy);
                one.wz = 30;
                other.wz = -30;
                Play(body, 1500, one);
                Play(body, 1500, other);
                worst = Math.Max(worst, one.Mode == other.Mode ? Math.Abs(one.x - other.x) + Math.Abs(one.y + other.y) : 9);
            }
        }
        Check("pool: a shot to the left is the mirror of one to the right", worst < 1e-6, $"{worst:0.0e0} m");
    }

    /// <summary>
    /// The gaps of a rack, in the whole steps that are sent. With gaps of 0.1 mm nine of ten soft breaks sent no four
    /// balls to a rail.
    /// </summary>
    private static void Racks()
    {
        var chance = new Random(4);
        var layout = new PoolLayout();
        double widest = 0, closest = 9;
        foreach (PoolGame game in Enum.GetValues(typeof(PoolGame)))
        {
            foreach (TableSize table in Enum.GetValues(typeof(TableSize)))
            {
                double far = 2 * TablePlan.Of(table).Radius;
                for (int i = 0; i < 25; i++)
                {
                    PoolRacks.Set(game, TablePlan.Of(table), i % 2 == 0 ? 15 : 10, chance, layout);
                    for (int a = 1; a < PoolBalls.Most; a++)
                    {
                        for (int b = a + 1; b < PoolBalls.Most; b++)
                        {
                            double x = layout.XOf(a) - layout.XOf(b), y = layout.YOf(a) - layout.YOf(b), gap = Math.Sqrt(x * x + y * y) - far;
                            if (PoolBalls.Has(layout.On, a) && PoolBalls.Has(layout.On, b) && gap < 0.0009)
                            {
                                widest = Math.Max(widest, gap);
                                closest = Math.Min(closest, gap);
                            }
                        }
                    }
                }
            }
        }
        Check("pool: the balls of a rack touch, to 0.03 mm", closest >= 0 && widest <= 0.0000301, $"{1000 * closest:0.0000} to {1000 * widest:0.0000} mm");

        TableBody body = Body(TableSize.Pool8);
        int legal = 0;
        for (int i = 0; i < 20; i++)
        {
            PoolRacks.Set(PoolGame.EightBall, TablePlan.Of(TableSize.Pool8), 15, chance, layout);
            var balls = new PoolBall[16];
            for (int ball = 0; ball < 16; ball++)
            {
                balls[ball] = Lying(body, ball, layout.XOf(ball), layout.YOf(ball));
            }
            PoolSim.Loosen(body, balls);
            balls[0].vx = 3;
            balls[0].wy = 3 / body.R;
            balls[0].Mode = BallMode.Table;
            PoolSim sim = Play(body, Longest, balls);
            uint driven = 0;
            for (int n = 0; n < sim.NoteCount; n++)
            {
                driven |= sim.Notes[n].A > 0 && sim.Notes[n].Kind is NoteKind.Cushion or NoteKind.Pocket ? PoolBalls.Bit(sim.Notes[n].A) : 0;
            }
            legal += PoolBalls.Count(driven & ~1u) >= 4 ? 1 : 0;
        }
        Check("pool: a soft break sends four balls to the rails", legal >= 19, $"{legal} of 20 at 3 m/s");
    }
}
