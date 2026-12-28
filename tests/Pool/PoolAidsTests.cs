using System;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>The lines on the cloth, "Line up", the cue ball in the hand, what the cue passes over, and the buttons.</summary>
internal static class PoolAidsTests
{
    private const double Degree = Math.PI / 180;

    public static void Run()
    {
        Clearance();
        NearRail();
        CueLine();
        Path();
        PathGarbage();
        LiningUp();
        Allowed();
        Holding();
        Buttons();
        Places();
        Feels();
        Diary();
    }

    private static double Between(System.Random chance, double from, double to) => from + (to - from) * chance.NextDouble();

    private static TablePlan Table(int i) => TablePlan.Of((TableSize)(i % 6));

    /// <summary>Balls anywhere, none in another.</summary>
    private static CueScene Scene(System.Random chance, TablePlan table, int balls)
    {
        var scene = new CueScene { Table = table };
        for (int i = 0; i < balls; i++)
        {
            for (int tries = 0; tries < 200; tries++)
            {
                double x = Between(chance, -0.5, 0.5) * (table.Length - 2.2 * table.Radius), y = Between(chance, -0.5, 0.5) * (table.Width - 2.2 * table.Radius);
                if (scene.Layout.Nearest(x, y, 0, out _) > 2.05 * table.Radius)
                {
                    scene.Layout.Put(i, x, y);
                    break;
                }
            }
        }
        return scene;
    }

    // ---------- The cue over rails and balls ----------

    /// <summary>
    /// Any bridge, any way, any balls: the lifted cue, looked at every 5 mm, is in no ball and in no rail, keeps its way over
    /// the cloth, and isn't lifted higher than it has to be.
    /// </summary>
    private static void Clearance()
    {
        var chance = new System.Random(5);
        double deepest = 1, turned = 0;
        int lifted = 0, wasted = 0, flat = 0;
        for (int i = 0; i < 6000; i++)
        {
            TablePlan table = Table(i);
            CueScene scene = Scene(chance, table, 1 + chance.Next(16));
            double x = Between(chance, -0.5, 0.5) * table.Length, y = Between(chance, -0.5, 0.5) * table.Width, angle = Between(chance, -Math.PI, Math.PI);
            var over = new V3(x, y, CueClearance.BridgeHeight(scene, x, y));
            var way = new V3(Math.Cos(angle), Math.Sin(angle), Between(chance, -0.1, 0.05));
            way *= 1 / way.Len;
            double ahead = 0.2, behind = table.CueLength - ahead;
            V3 free = CueClearance.Lift(scene, over, way, ahead, behind, true);
            turned = Math.Max(turned, Math.Abs(free.x * way.y - free.y * way.x));
            double least = Least(scene, over, free, ahead, behind);
            deepest = Math.Min(deepest, least);
            bool isSteeper = -free.z > Math.Max(0, -way.z) + 1e-6;
            lifted += isSteeper ? 1 : 0;
            flat += isSteeper ? 0 : 1;
            // A little lower has to touch something, or it was lifted for nothing. A ball right under the hand is the exception.
            V3 lower = free + new V3(0, 0, 0.01);
            wasted += isSteeper && Least(scene, over, lower * (1 / lower.Len), ahead, behind, true) > 0.004 ? 1 : 0;
        }
        Check("aids: the cue is never in a ball or a rail", deepest > 0, $"{deepest * 1000:0.0} mm of air at the least, {lifted} lifted, {flat} not");
        Check("aids: it is lifted, never turned, and no more than it has to be", turned < 1e-9 && wasted <= 5, $"{wasted} lifted too high");
    }

    /// <summary>Metres of air under the cue behind the bridge.</summary>
    private static double Least(CueScene scene, V3 over, V3 way, double ahead, double behind, bool all = false)
    {
        double least = 1, radius = scene.Table.Radius;
        for (double back = 0.02; back < behind; back += 0.005)
        {
            V3 at = V3.Add(over, way, -back);
            double thick = 0.0064 + 0.0055 * (ahead + back);
            bool isOver = Math.Abs(at.x) < 0.5 * scene.Table.OuterLength && Math.Abs(at.y) < 0.5 * scene.Table.OuterWidth;
            bool isCloth = Math.Abs(at.x) < 0.5 * scene.Table.Length && Math.Abs(at.y) < 0.5 * scene.Table.Width;
            least = isOver ? Math.Min(least, at.z - thick - (isCloth ? 0 : scene.Table.RailTop)) : least;
            for (int i = 0; i < PoolBalls.Most; i++)
            {
                if (PoolBalls.Has(scene.Layout.On, i))
                {
                    double gap = (at - new V3(scene.Layout.XOf(i), scene.Layout.YOf(i), radius)).Len - radius - thick;
                    // A ball right under the bridge hand is the hand's own business.
                    least = all || Math.Abs(scene.Layout.XOf(i) - over.x) + Math.Abs(scene.Layout.YOf(i) - over.y) > 3 * radius ? Math.Min(least, gap) : least;
                }
            }
        }
        return least;
    }

    /// <summary>High on the ball near a rail: the fingers rise a little and the tip stays where it points.</summary>
    private static void NearRail()
    {
        double worst = 0, rose = 0;
        for (int i = 0; i < 60; i++)
        {
            TablePlan table = Table(i);
            var scene = new CueScene { Table = table };
            double x = -0.5 * table.Length + 0.35 + 0.01 * i, high = 0.45 * table.Radius;
            scene.Layout.Put(PoolBalls.Cue, x, 0);
            var over = new V3(x - 0.25, 0, CueClearance.BridgeHeight(scene, x - 0.25, 0));
            V3 aim = new V3(x - table.Radius, 0, table.Radius + high) - over, way = aim * (1 / aim.Len), wanted = way;
            double rise = CueClearance.Raise(scene, over, ref way, 0.25 - table.Radius, 1.2);
            double there = over.z + rise + way.z / way.x * (0.25 - table.Radius);
            worst = Math.Max(worst, wanted.z < 0 ? Math.Abs(there - table.Radius - high) : 0);
            rose = Math.Max(rose, rise);
        }
        Check("aids: near a rail the tip stays as high as it points", worst < 0.0005 && rose > 0.001 && rose < 0.03,
            $"{worst * 1000:0.00} mm off, the fingers rise {rose * 1000:0.0} mm at the most");
    }

    // ---------- The lines ----------

    private static CueView Aimed(CueScene scene, double angle, double side = 0, double high = 0)
    {
        double lift = 3 * Degree;
        var way = new V3(Math.Cos(lift) * Math.Cos(angle), Math.Cos(lift) * Math.Sin(angle), -Math.Sin(lift));
        return new CueView { State = CueState.Planted, Way = way, Side = side, High = high, FromMiddle = Math.Sqrt(side * side + high * high) / scene.Table.Radius, Solid = 1 };
    }

    /// <summary>The line ends where the ball meets something in the real physics, and names the right ball.</summary>
    private static void CueLine()
    {
        var chance = new System.Random(7);
        var aids = new PoolAids();
        int right = 0, all = 0, red = 0, wrongRed = 0;
        double worst = 0, longest = 0;
        int wrongOn = 0, unseen = 0;
        for (int i = 0; i < 900; i++)
        {
            TablePlan table = Table(i);
            CueScene scene = Scene(chance, table, 2 + chance.Next(9));
            CueView cue = Aimed(scene, Between(chance, -Math.PI, Math.PI));
            uint on = 0x5554;
            aids.Step(LineHelp.CueLine, cue, scene, ClothSpeed.Normal, on, 2, out AimPicture picture);
            red += picture.IsWrongBall ? 1 : 0;
            wrongRed += picture.IsWrongBall != (picture.Ball >= 0 && (on & (1u << picture.Ball)) == 0) ? 1 : 0;
            if (picture.Ball >= 0 && picture.BallPoints > 0)
            {
                // Straight on from the ball that is hit, away from the ring, and into no other ball.
                V3 hitAt = new V3(scene.Layout.XOf(picture.Ball), scene.Layout.YOf(picture.Ball), table.Radius), last = aids.BallWay[picture.BallPoints - 1];
                V3 along = last - hitAt, centres = hitAt - picture.To;
                wrongOn += (aids.BallWay[0] - hitAt).Len > 1e-9 || Math.Abs(centres.Len - 2 * table.Radius) > 1e-6 || V3.Cross(along, centres).Len > 1e-9 || V3.Dot(along, centres) < -1e-12
                    || scene.Layout.Nearest(last.x, last.y, 1u | 1u << picture.Ball, out _) < 2 * table.Radius - 1e-6 ? 1 : 0;
                longest = Math.Max(longest, along.Len);
            }
            var run = new PoolRun();
            run.Start(table.Kind, ClothSpeed.Normal, scene.Layout, PoolStrike.Round(cue.Way, 3, 0, 0, CueKind.Usual, false), null);
            double least = 1;
            int hit = -1;
            for (int k = 0; k < 4000 && hit < 0 && !run.IsDone; k++)
            {
                run.Work(1);
                PoolBall ball = run.Ball(0);
                least = Math.Min(least, Math.Sqrt(Math.Pow(ball.x - picture.To.x, 2) + Math.Pow(ball.y - picture.To.y, 2)));
                for (int b = 1; b < PoolBalls.Most; b++)
                {
                    hit = PoolBalls.Has(scene.Layout.On, b) && run.Ball(b).Speed > 0.001 ? b : hit;
                }
                if (picture.Ball < 0 && least < 0.01 && ball.vx * cue.Way.x + ball.vy * cue.Way.y < 0.9 * ball.Speed)
                {
                    break; // It has come off the cushion.
                }
            }
            unseen += picture.Ball < 0 && hit >= 0 ? 1 : 0;
            if (picture.Ball >= 0)
            {
                all++;
                right += hit == picture.Ball ? 1 : 0;
                worst = Math.Max(worst, hit == picture.Ball ? least : 0);
            }
        }
        // A hit as thin as a hair can go either way.
        Check("aids: the cue line ends at the ball that is really hit", all > 80 && right >= all * 0.97 && worst < 0.02 && unseen <= 3,
            $"{right} of {all}, {worst * 1000:0.0} mm at the most, {unseen} not foreseen");
        Check("aids: the line of the hit ball goes straight on from the ring", wrongOn == 0 && Math.Abs(longest - 0.5) < 1e-6, $"{wrongOn} wrong, {longest:0.00} m");
        Check("aids: the ring is red for a ball that isn't on", wrongRed == 0 && red > 20, $"{red}");
        CueScene one = Scene(chance, Table(0), 3);
        CueView idle = Aimed(one, 0);
        idle.State = CueState.InBothHands;
        aids.Step(LineHelp.CueLine, idle, one, ClothSpeed.Normal, 0, 2, out AimPicture none);
        aids.Step(LineHelp.Off, Aimed(one, 0), one, ClothSpeed.Normal, 0, 2, out AimPicture off);
        Check("aids: no line without a bridge, or without the help", !none.IsThere && !off.IsThere);
    }

    /// <summary>Every point of the drawn ways lies on the way that the ball really goes when it is struck like that.</summary>
    private static void Path()
    {
        var chance = new System.Random(11);
        var aids = new PoolAids();
        double worst = 0, spacing = 0;
        int drawn = 0, late = 0, wrong = 0;
        for (int i = 0; i < 120; i++)
        {
            TablePlan table = Table(i);
            CueScene scene = Scene(chance, table, 2 + chance.Next(5));
            double speed = Between(chance, 1, 4), side = Between(chance, -0.3, 0.3) * table.Radius, high = Between(chance, -0.3, 0.3) * table.Radius;
            CueView cue = default;
            int target = -1;
            for (int tries = 0; tries < 50 && target < 0; tries++)
            {
                cue = Aimed(scene, Between(chance, -Math.PI, Math.PI), side, high);
                PoolAids.First(table, scene.Layout, scene.Layout.XOf(0), scene.Layout.YOf(0), cue.Way.x, cue.Way.y, out target);
            }
            if (target < 0)
            {
                continue; // Straight into a pocket there is nothing to draw.
            }
            AimPicture picture = default;
            int pictures = 0;
            for (; pictures < 200 && picture.CuePoints == 0; pictures++)
            {
                aids.Step(LineHelp.Path, cue, scene, ClothSpeed.Normal, ~0u, speed, out picture);
            }
            late = Math.Max(late, pictures);
            drawn += picture.BallPoints > 5 ? 1 : 0;

            var run = new PoolRun();
            run.Start(table.Kind, ClothSpeed.Normal, scene.Layout, PoolStrike.Round(cue.Way, speed, side, high, CueKind.Usual, false), null);
            var hit = new double[2 * PoolAids.Points];
            for (int k = 0; k < hit.Length; k++)
            {
                hit[k] = 1;
            }
            int first = -1;
            V3 cueBefore = default, ballBefore = default;
            while (!run.IsDone)
            {
                cueBefore = new V3(run.Ball(0).x, run.Ball(0).y, 0);
                ballBefore = first >= 0 ? new V3(run.Ball(first).x, run.Ball(first).y, 0) : ballBefore;
                run.Work(1);
                for (int b = 1; b < PoolBalls.Most && first < 0; b++)
                {
                    first = PoolBalls.Has(scene.Layout.On, b) && run.Ball(b).Speed > 0.001 ? b : -1;
                    ballBefore = first >= 0 ? new V3(scene.Layout.XOf(b), scene.Layout.YOf(b), 0) : default;
                }
                for (int k = 0; k < PoolAids.Points; k++)
                {
                    hit[k] = k < picture.BallPoints && first >= 0 ? Math.Min(hit[k], Away(ballBefore, run.Ball(first), aids.BallWay[k])) : hit[k];
                    hit[k + PoolAids.Points] = k < picture.CuePoints ? Math.Min(hit[k + PoolAids.Points], Away(cueBefore, run.Ball(0), aids.CueWay[k])) : hit[k + PoolAids.Points];
                }
            }
            for (int k = 0; k < PoolAids.Points; k++)
            {
                worst = k < picture.BallPoints ? Math.Max(worst, hit[k]) : worst;
                worst = k < picture.CuePoints ? Math.Max(worst, hit[k + PoolAids.Points]) : worst;
                spacing = k > 0 && k < picture.BallPoints ? Math.Max(spacing, (aids.BallWay[k] - aids.BallWay[k - 1]).Len) : spacing;
            }
            wrong += picture.IsThere ? 0 : 1;
        }
        Check("aids: the balls really go along the drawn ways", drawn > 80 && wrong == 0 && worst < 0.012, $"{drawn} drawn, {worst * 1000:0.0} mm at the most");
        Check("aids: their points are 3 cm apart", spacing < 0.5 / 15 + 1e-6, $"{spacing * 100:0.0} cm");
        Check("aids: a new way is there after a few pictures", late <= 60, $"{late} pictures at the most");

        // He turns the cue all the time: the ways follow, and never stay away.
        CueScene turning = new() { Table = Table(1) };
        turning.Layout.Put(0, -0.5, 0);
        turning.Layout.Put(1, 0.3, 0);
        int empty = 0, changes = 0;
        V3 last = default;
        for (int i = 0; i < 300; i++)
        {
            aids.Step(LineHelp.Path, Aimed(turning, 0.05 * Math.Sin(0.02 * i)), turning, ClothSpeed.Normal, ~0u, 2, out AimPicture picture);
            empty += i > 30 && picture.BallPoints == 0 ? 1 : 0;
            changes += (aids.BallWay[10] - last).Len > 1e-4 ? 1 : 0;
            last = aids.BallWay[10];
        }
        Check("aids: the ways follow a cue that turns", empty == 0 && changes > 15, $"{changes} times in 300 pictures, {empty} empty");
        turning.Layout.Put(1, 0.3, 0.2);
        aids.Step(LineHelp.Path, Aimed(turning, 0), turning, ClothSpeed.Normal, ~0u, 2, out AimPicture after);
        Check("aids: and are gone when the balls lie elsewhere", after.BallPoints == 0 && after.IsThere);
    }

    /// <summary>From a point to the way of a ball in one step.</summary>
    private static double Away(V3 before, PoolBall ball, V3 at)
    {
        var step = new V3(ball.x - before.x, ball.y - before.y, 0);
        var to = new V3(at.x - before.x, at.y - before.y, 0);
        double share = V3.Dot(step, step) > 0 ? Math.Max(0, Math.Min(1, V3.Dot(to, step) / V3.Dot(step, step))) : 0;
        return (to - step * share).Len;
    }

    private static void PathGarbage()
    {
        var chance = new System.Random(3);
        CueScene scene = Scene(chance, Table(0), 16);
        var aids = new PoolAids();
        aids.Step(LineHelp.Path, Aimed(scene, 0), scene, ClothSpeed.Normal, ~0u, 2, out _);
        GC.Collect(); // Or one that was due anyway is counted here.
        int before = GC.CollectionCount(0), points = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 20000; i++)
        {
            aids.Step(LineHelp.Path, Aimed(scene, 0.0007 * i), scene, ClothSpeed.Normal, ~0u, 2, out AimPicture picture);
            points += picture.CuePoints;
        }
        int collected = GC.CollectionCount(0) - before;
        Check("aids: the lines leave nothing behind", collected == 0 && points > 1000,
            $"{collected} collections in 20000 pictures, {watch.Elapsed.TotalMilliseconds / 20000:0.000} ms each");
    }

    // ---------- Line up ----------

    private static void LiningUp()
    {
        var scene = new CueScene { Table = Table(0) };
        scene.Layout.Put(0, -0.6, 0);
        scene.Layout.Put(1, 0.2, 0);      // In front.
        scene.Layout.Put(2, 0.6, 0);      // Right behind the first one.
        scene.Layout.Put(3, -0.2, 0.4);
        scene.Layout.Put(4, -0.55, -0.3); // The nearest one.
        var line = new LineUp();
        var eyes = new V3(-1.8, 0, 0.8);
        V3 look = new V3(-0.2, 0.4, 0.028) - eyes;
        look *= 1 / look.Len;
        int seen = line.Choose(scene, 0x1E, eyes, look, 10);
        int next = line.Choose(scene, 0x1E, eyes, look, 11), third = line.Choose(scene, 0x1E, eyes, look, 12), fourth = line.Choose(scene, 0x1E, eyes, look, 13);
        int later = line.Choose(scene, 0x1E, eyes, look, 20);
        Check("aids: line up takes the ball that you look at", seen == 3 && later == 3, $"{seen}, {later}");
        Check("aids: pressed again the next one, and round and round", next == 1 && third == 4 && fourth == 1, $"{next}, {third}, {fourth}");
        line.Restart();
        Check("aids: never one that is hidden or isn't on", line.Choose(scene, 0x4, eyes, look, 30) == -1 && line.Choose(scene, 0x12, eyes, look, 40) == 4);

        var chance = new System.Random(13);
        int off = 0, blocked = 0, far = 0;
        for (int i = 0; i < 2000; i++)
        {
            CueScene any = Scene(chance, Table(i), 2 + chance.Next(14));
            line.Restart();
            V3 way = new V3(Between(chance, -1, 1), Between(chance, -1, 1), Between(chance, -1, 0));
            int ball = line.Choose(any, ~1u, new V3(Between(chance, -2, 2), 1.2, 0.8), way, i * 10);
            LineUp.Stand(any, ball, way, out double x, out double y, out V3 ahead);
            double fromX = any.Layout.XOf(0), fromY = any.Layout.YOf(0), away = Math.Sqrt((x - fromX) * (x - fromX) + (y - fromY) * (y - fromY));
            far += away < 0.4499 || away > 0.7501 || Math.Abs(ahead.Len - 1) > 1e-9 || x is < -2.95 or > 2.95 || y is < -2.05 or > 1.8 ? 1 : 0;
            off += Math.Abs((fromX - x) * ahead.y - (fromY - y) * ahead.x) > 1e-9 || (fromX - x) * ahead.x + (fromY - y) * ahead.y < 0 ? 1 : 0;
            PoolAids.First(any.Table, any.Layout, fromX, fromY, ahead.x, ahead.y, out int first);
            blocked += ball >= 0 && first != ball ? 1 : 0;
        }
        Check("aids: you stand behind the cue ball, and that way it hits the ball", off == 0 && blocked == 0 && far == 0, $"{off}, {blocked}, {far}");
        // Everything is hidden: the way of the look. Straight down is no way, and then it is the middle of the table.
        var alone = new CueScene { Table = Table(0) };
        alone.Layout.Put(0, -0.6, 0.2);
        LineUp.Stand(alone, -1, new V3(0, 1, -0.2), out _, out _, out V3 along);
        LineUp.Stand(alone, -1, new V3(0, 0, -1), out _, out _, out V3 middle);
        Check("aids: without a ball it is the way you look", Math.Abs(along.y - 1) < 1e-9 && middle.x > 0.9 && middle.y < 0);
    }

    // ---------- The ball in the hand ----------

    /// <summary>Whatever place is asked for: the answer is allowed, and no other allowed place nearby is nearer.</summary>
    private static void Allowed()
    {
        var chance = new System.Random(17);
        int wrong = 0, nearer = 0, moved = 0, looked = 0;
        string which = "";
        for (int i = 0; i < 12000; i++)
        {
            TablePlan table = Table(i);
            CueScene scene = Scene(chance, table, 1 + chance.Next(16));
            if (i % 3 == 0)
            {
                // A rack: balls that touch, and gaps in which there is no room.
                for (int b = 1, row = 0; row < 5; row++)
                {
                    for (int k = 0; k <= row; k++, b++)
                    {
                        scene.Layout.Put(b, table.LineX - 0.2 + row * 1.74 * table.Radius, (2 * k - row) * 1.002 * table.Radius);
                    }
                }
            }
            CueBallHand hand = i % 4 == 0 ? CueBallHand.Line : i % 4 == 1 ? CueBallHand.Optional : CueBallHand.Anywhere;
            double x = Between(chance, -0.7, 0.7) * table.Length, y = Between(chance, -0.7, 0.7) * table.Width;
            if (i % 3 == 0)
            {
                x = table.LineX + Between(chance, -0.3, 0.2);
                y = Between(chance, -0.15, 0.15);
            }
            double atX = x, atY = y;
            BallInHand.Allowed(scene, hand, 0, ref atX, ref atY);
            var sent = new PoolLayout();
            sent.CopyFrom(scene.Layout);
            sent.Put(0, atX, atY);
            if (!Is(scene, hand, sent.XOf(0), sent.YOf(0), 2 * table.Radius + 0.0004))
            {
                wrong++;
                which += which.Length < 200 ? $" {table.Kind} {hand} {x:0.000} {y:0.000} -> {atX:0.0000} {atY:0.0000};" : "";
            }
            double away = Math.Sqrt((atX - x) * (atX - x) + (atY - y) * (atY - y));
            moved += away > 1e-9 ? 1 : 0;
            bool goesBack = hand == CueBallHand.Optional && Math.Abs(atX - scene.Layout.XOf(0)) + Math.Abs(atY - scene.Layout.YOf(0)) < 1e-9; // Near where it lay.
            for (int k = 0; k < 60; k++)
            {
                double angle = Between(chance, 0, 2 * Math.PI), far = away * Math.Sqrt(chance.NextDouble());
                double hereX = x + far * Math.Cos(angle), hereY = y + far * Math.Sin(angle);
                looked++;
                bool isNearer = far < away - 0.001 && Is(scene, hand, hereX, hereY, 2 * table.Radius + 0.0007);
                nearer += isNearer && !goesBack ? 1 : 0;
            }
        }
        Check("aids: the ball in the hand never lies where it mustn't", wrong == 0, $"{wrong}{which}");
        Check("aids: and always at the nearest place that it may", nearer == 0 && moved > 6000, $"{nearer} of {looked} looks were nearer, {moved} moved");
    }

    private static bool Is(CueScene scene, CueBallHand hand, double x, double y, double air)
    {
        TablePlan table = scene.Table;
        double oldX = scene.Layout.XOf(0), oldY = scene.Layout.YOf(0);
        if (hand == CueBallHand.Optional && Math.Abs(x - oldX) < 1e-9 && Math.Abs(y - oldY) < 1e-9)
        {
            return true;
        }
        bool isIn = Math.Abs(x) <= 0.5 * table.Length - table.Radius && Math.Abs(y) <= 0.5 * table.Width - table.Radius;
        if (hand != CueBallHand.Anywhere)
        {
            isIn &= x <= table.LineX;
            isIn &= table.DRadius <= 0 || (x - table.LineX) * (x - table.LineX) + y * y <= table.DRadius * table.DRadius;
        }
        foreach (PocketPlan pocket in table.Pockets)
        {
            isIn &= (x - pocket.DropX) * (x - pocket.DropX) + (y - pocket.DropY) * (y - pocket.DropY) >= pocket.DropRadius * pocket.DropRadius;
        }
        return isIn && scene.Layout.Nearest(x, y, 1, out _) >= air;
    }

    private static void Holding()
    {
        var scene = new CueScene { Table = Table(0) };
        scene.Layout.Put(0, -0.6, 0);
        scene.Layout.Put(5, 0.3, 0.2);
        var held = new BallInHand();
        V3 at = default;
        int ball = -1;
        double time = 0, worst = 0;
        V3 last = new(-0.6, 0, 0);
        bool Go(V3 palm, bool isPulled, bool isSeen = true, CueBallHand hand = CueBallHand.Anywhere, bool isPractice = false, bool isReady = true)
        {
            time += 1 / 90.0;
            var input = new CueInput { Shown = time, Seconds = 1 / 90.0, IsReady = isReady, IsBridgeSeen = isSeen, IsPlantHeld = isPulled && isSeen, Bridge = palm };
            bool isDown = held.Step(input, scene, hand, isPractice, out ball, out at);
            if (held.IsHeld)
            {
                worst = Math.Max(worst, (at - last).Len);
                last = at;
            }
            return isDown;
        }
        var near = new V3(-0.55, 0.05, 0.08);
        last = new V3(-0.6, 0, scene.Table.Radius);
        Go(near, true);
        bool wasHeld = held.IsHeld; // The trigger was held already when it began.
        Go(near, false);
        Go(near, true, hand: CueBallHand.No);
        bool isNo = held.IsHeld;
        Go(near, false);
        Go(new V3(-0.4, 0.2, 0.05), true);
        bool isFar = held.IsHeld;
        Go(near, false);
        Go(near, true);
        bool isTaken = held.IsHeld && ball == 0;
        for (int i = 0; i < 60; i++)
        {
            Go(new V3(-0.55 + 0.01 * i, 0.05, 0.08), true);
        }
        bool follows = Math.Abs(at.x - 0.04) < 0.001 && Math.Abs(at.y - 0.05) < 0.001;
        Go(new V3(double.NaN, 0, 0), true);
        bool stays = held.IsHeld && Math.Abs(at.x - 0.04) < 0.001;
        for (int i = 0; i < 20; i++)
        {
            stays &= !Go(default, true, isSeen: false) && Math.Abs(at.x - 0.04) < 0.001;
        }
        bool isDown = Go(new V3(0.04, 0.05, 0.08), false);
        Check("aids: the trigger near the cue ball takes it, when that is allowed", !wasHeld && !isNo && !isFar && isTaken);
        Check("aids: it follows the hand without a jump", follows && worst < 0.03, $"{worst * 100:0.0} cm in a picture at the most");
        Check("aids: a hand that is lost for a moment keeps it", stays);
        Check("aids: letting go puts it down", isDown && !held.IsHeld && ball == 0 && Math.Abs(at.x - 0.04) < 0.001);
        Go(new V3(0.3, 0.2, 0.05), false);
        Go(new V3(0.3, 0.2, 0.05), true);
        bool isOther = held.IsHeld;
        Go(new V3(0.3, 0.2, 0.05), false);
        Go(new V3(0.3, 0.2, 0.05), true, isPractice: true, hand: CueBallHand.No);
        Check("aids: other balls only on the practice table", !isOther && held.IsHeld && ball == 5);
        Check("aids: a menu puts it down as well", Go(new V3(0.3, 0.2, 0.05), true, isPractice: true, isReady: false) && !held.IsHeld);
    }

    // ---------- Buttons ----------

    private static void Buttons()
    {
        var buttons = new PoolButtons();
        HandWishes Go(Vector2 stick = default, bool lower = false, bool trigger = false, bool isFree = true, bool otherLower = false, Vector2 walk = default,
            bool upper = false, bool isSeen = true, bool isCalm = false)
        {
            var cue = new HallHands.Reading { Stick = stick, Lower = lower, Trigger = trigger, Upper = upper, IsSeen = isSeen };
            var other = new HallHands.Reading { Stick = walk, Lower = otherLower };
            buttons.Step(cue, other, isFree, isCalm, 1f / 72f, out HandWishes wishes);
            return wishes;
        }
        buttons.Restart();
        HandWishes held = Go(new Vector2(1, 0), true, true, true, true);
        bool isNothing = !held.WantsLineUp && !held.WantsCall && !held.WantsLowOrHigh && held.Turn == 0;
        Go();
        HandWishes all = Go(new Vector2(0.9f, 0.2f), true, true, true, true, new Vector2(0.1f, 0.5f));
        HandWishes again = Go(new Vector2(0.9f, 0.2f), true, true, true, true);
        Check("aids: each press is one wish, and what was held before is none", isNothing && all.WantsLineUp && all.WantsCall
            && all.WantsLowOrHigh && all.Turn == 1 && all.Lean == 0
            && all.Walk.y == 0.5f && !again.WantsLineUp && !again.WantsCall && !again.WantsLowOrHigh && again.Turn == 0);
        int turns = 0, leans = 0;
        foreach (float x in new[] { 0f, 0.8f, 0.6f, 0.8f, 0.4f, 0.75f, 0.29f, 0.8f, 0f, -0.9f, 0f })
        {
            turns += Go(new Vector2(x, 0)).Turn != 0 ? 1 : 0;
        }
        foreach (float y in new[] { 0.9f, 0f, -0.9f, 0f })
        {
            leans = leans * 10 + Go(new Vector2(0, y)).Lean;
        }
        Check("aids: a stick has to come back before it counts again", turns == 3, $"{turns}");
        Check("aids: forward is higher and back is lower", leans == 990, $"{leans}");
        HandWishes planted = Go(new Vector2(0.9f, 0), true, true, false, true, new Vector2(0, 1));
        HandWishes after = Go(new Vector2(0.9f, 0), true, true, true, true, new Vector2(0, 1));
        Check("aids: a tight hand on the bridge presses nothing, also not when it lets go", planted.Turn == 0 && !planted.WantsLineUp && planted.Walk == Vector2.zero
            && after.Turn == 0 && !after.WantsLineUp && !after.WantsCall && after.Walk.y == 1f);

        // The upper button of the cue hand, for so many pictures. How often is another cue wanted?
        int Press(int pictures, int plantedAt = -1, int lostAt = -1)
        {
            int wishes = 0;
            for (int i = 0; i < pictures + 5; i++)
            {
                wishes += Go(upper: i < pictures && i != lostAt, isFree: i != plantedAt, isSeen: i != lostAt).WantsNextCue ? 1 : 0;
            }
            return wishes;
        }
        Go();
        string found = $"{Press(1)}{Press(10)}{Press(25)} {Press(32)}{Press(60)} {Press(10, plantedAt: 0)}{Press(10, plantedAt: 4)}{Press(10, plantedAt: 9)}{Press(10, lostAt: 5)}";
        Check("aids: a short press of the upper button wants another cue, a long one the panel", found.StartsWith("111 00 "), found);
        Check("aids: no other cue when the bridge stood meanwhile, or the hand was gone", found.EndsWith(" 0000"), found);
        Go(upper: true);
        buttons.Restart();
        Check("aids: nor when it was held before one came to the table", !Go(upper: true).WantsNextCue && !Go().WantsNextCue && Press(5) == 1);
    }

    /// <summary>A controller somewhere in the room, the table elsewhere and turned: the fist comes out where it is.</summary>
    private static void Places()
    {
        float half = Mathf.Sqrt(0.5f);
        var quarter = new Quaternion(0, half, 0, half); // A quarter round the upright: ahead becomes right.
        var way = new ToTable(new Vector3(1, 0, 2), Quaternion.identity, new Vector3(1, 0.8f, 3), quarter);
        var frame = new HallFrame { Now = 10, Shown = 10.02, Seconds = 0.011f, IsNewPath = true };
        var cue = new HallHands.Reading { Place = new Vector3(0, 1, 0), Measured = new Vector3(0, 1, -0.01f), Way = Quaternion.identity, IsSeen = true, Trigger = true };
        var other = new HallHands.Reading { Place = new Vector3(0, 0.9f, 0.6f), Way = Quaternion.identity, IsSeen = false, Trigger = true, Grip = true };
        PoolHands.Fill(frame, cue, other, way, new Vector3(0, 0, 0.1f), new Vector3(0, 0, 1), new Vector3(0, -0.05f, 0), out CueInput input);
        // In the room the fist is at (0, 1, 0.1). The table's right (+x) is the room's -z, its ahead (y here) the room's +x.
        bool isFist = (input.Grip - new V3(1 - 0.1, 0, 0.2)).Len < 1e-5, isAlone = (input.Alone - new V3(-1, 0, 0)).Len < 1e-5;
        Check("aids: the hands come out in the axes of the table", isFist && isAlone && (input.Bridge - new V3(0.4, 0, 0.05)).Len < 1e-5,
            $"{input.Grip.x:0.000} {input.Grip.y:0.000} {input.Grip.z:0.000}");
        Check("aids: with the measured place and how old it is", Math.Abs(input.Lead - 0.02) < 1e-9
            && (input.GripNow - input.Grip - new V3(0.01, 0, 0)).Len < 1e-5 && input.IsNewPath);
        Check("aids: a hand that isn't seen holds no button", input.IsTriggerHeld && !input.IsPlantHeld && !input.IsHighHeld);
        cue.Measured = cue.Place;
        PoolHands.Fill(frame, cue, other, way, default, new Vector3(0, 0, 1), default, out input);
        Check("aids: without a measured place there is no age", input.Lead == 0);
    }

    private static void Feels()
    {
        PoolHands.Pulses(CueFeel.Struck | CueFeel.Slid, 0.5, false, out HandPulse soft, out HandPulse other);
        PoolHands.Pulses(CueFeel.Struck, 6, false, out HandPulse hard, out _);
        PoolHands.Pulses(CueFeel.Struck, 3, true, out HandPulse slipped, out _);
        PoolHands.Pulses(CueFeel.Slid, 3, false, out HandPulse still, out HandPulse slid);
        PoolHands.Pulses(CueFeel.Leans | CueFeel.Planted, 0, false, out HandPulse warns, out HandPulse warnsToo);
        Check("aids: a hard strike is felt harder than a soft one", Math.Abs(soft.Strength - 0.3f) < 1e-5 && Math.Abs(hard.Strength - 1f) < 1e-5
            && Math.Abs(other.Strength - 0.15f) < 1e-5);
        Check("aids: a slip is rough, sliding is only in the bridge hand, and leaning in both", slipped.Hertz < hard.Hertz
            && slipped.Seconds > hard.Seconds && still.Strength == 0
            && slid.Strength > 0 && warns.Seconds >= 0.4f && warnsToo.Strength == 1f);
    }

    private static void Diary()
    {
        MadeUpHands hands = new(41) { Tremble = MadeUpHands.Rough, Missing = 0 };
        var diary = new StrokeDiary();
        double touch = hands.Swing(2, MadeUpHands.Kind.Even);
        hands.Seen = (input, view, _) => diary.See(input, view);
        hands.Disturb = (double now, ref CueInput input) => input.IsPlantHeld &= now < touch + 0.3; // He lets go while the balls still roll.
        hands.Until(touch + 1.5);
        string line = diary.Line(hands.Strikes[0], SteadyHelp.Half, true);
        int from = line.IndexOf("trembles ", StringComparison.Ordinal) + 9;
        double trembles = double.Parse(line.Substring(from, line.IndexOf(" mm", from, StringComparison.Ordinal) - from), System.Globalization.CultureInfo.InvariantCulture);
        Check("aids: the diary knows how much a hand trembles", Math.Abs(trembles - 1) < 0.2 && line.Contains("steady Half")
            && line.EndsWith(" potted.") && !line.Contains("NaN") && !line.Contains(" 0 pictures"), line);
    }
}
