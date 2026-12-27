using System;
using System.Collections.Generic;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>
/// Its cue in the air: it comes, aims, strokes to and fro and strikes, without a jump and without going through anything.
/// </summary>
internal static partial class PoolRobotTests
{
    private const double Picture = 0.001;

    private static void RunCue()
    {
        // Half a millisecond of work in each of 90 pictures a second: one step takes 0.33 millionths of a second in the game.
        const double stepsInSecond = 90 * 0.0005 / 0.33e-6;
        var totals = new List<double>();
        double waits = 0, jump = 0, turn = 0, late = 0, slow = 0, beside = 0, handOver = 0, stroll = 0, low = double.MaxValue,
            inBall = double.MaxValue;
        int few = 99, many = 0, early = 0;
        string wrong = "";
        for (int i = 0; i < 48; i++)
        {
            PoolGame game = Games[i % Games.Length];
            PoolRobotTable table = Table(game, (PoolLevel)(i % 3), 80 + i);
            if (i >= Games.Length)
            {
                table.Scatter();
            }
            PoolRobot robot = table.Player;
            double shown = 3.7 + i;
            CueView before = default, view;
            table.Think();
            robot.Start(table.Judge, table.Layout); // Once more, and now it walks while it thinks.
            for (int k = 0; k < 1000; k++)
            {
                robot.Wait(shown + k * Picture, table.Table, out view);
                stroll = k == 0 ? stroll : Math.Max(stroll, (view.Grip - before.Grip).Len / Picture);
                before = view;
            }
            while (!robot.Work(500))
            {
            }
            table.Plan = robot.Plan;
            table.Put();
            if (table.Plan.Choice != PoolChoice.None)
            {
                continue;
            }
            robot.Pose(0, table.Table, table.Layout, out view, out double strikesAt);
            handOver = Math.Max(handOver, (view.Tip - before.Tip).Len + (view.Grip - before.Grip).Len);
            before = view;
            totals.Add(strikesAt);
            waits = Math.Max(waits, strikesAt + robot.Spent / stepsInSecond);
            int strokes = 0;
            bool goesBack = false;
            for (double at = Picture; at < strikesAt + 2.5; at += Picture)
            {
                robot.Pose(at, table.Table, table.Layout, out view, out double again);
                wrong += again == strikesAt ? "" : "the moment of the strike moves; ";
                wrong += Math.Abs(view.Way.Len - 1) < 1e-9 && Math.Abs((view.Tip - view.Grip).Len - 1.08) < 1e-6 ? ""
                    : "the cue changes its length; ";
                double goes = Math.Max((view.Tip - before.Tip).Len, (view.Grip - before.Grip).Len) / Picture;
                jump = Math.Max(jump, goes * (game == PoolGame.Speed ? 0.65 : 1)); // There it has to run.
                turn = Math.Max(turn, (view.Way - before.Way).Len / Picture);
                if (at < strikesAt)
                {
                    var middle = new V3(table.Layout.XOf(0), table.Layout.YOf(0), table.Table.Radius);
                    inBall = Math.Min(inBall, (view.Tip - middle).Len - table.Table.Radius);
                }
                if (view.State == CueState.Planted)
                {
                    low = at < strikesAt ? Math.Min(low, Air(table, view)) : low;
                    strokes += goesBack && view.Speed > 0 && view.Behind > 0.04 ? 1 : 0; // It turns round, away from the ball.
                    goesBack = view.Speed < 0 || (goesBack && view.Speed == 0);
                }
                before = view;
            }
            few = Math.Min(few, strokes);
            many = Math.Max(many, strokes);
            early += strikesAt < (game == PoolGame.Speed ? 1.0 : 3.0) || strikesAt > (game == PoolGame.Speed ? 3.3 : 5.0) ? 1 : 0; // It comes from where it kept out of your way.
            robot.Pose(strikesAt - Picture / 2, table.Table, table.Layout, out CueView shortly, out _);
            robot.Pose(strikesAt, table.Table, table.Layout, out view, out _);
            PoolStrike strike = table.Plan.Strike;
            slow = Math.Max(slow, Math.Abs((view.Tip - shortly.Tip).Len / (Picture / 2) / strike.MetresPerSecond - 1));
            turn = Math.Max(turn, (view.Way - strike.Way).Len / Picture);
            var stick = new CueStick(8);
            var ball = new PoolBall { x = table.Layout.XOf(0), y = table.Layout.YOf(0), z = table.Table.Radius };
            strike.ToStick(stick, table.Table.Kind, TableBodies.Of(table.Table.Kind, ClothSpeed.Normal), ball);
            stick.At(PoolStrike.TouchAt);
            // The physics speaks of the middle of the round tip, the picture of its front.
            var real = new V3(stick.r[0] + stick.rt * strike.Way.x, stick.r[1] + stick.rt * strike.Way.y,
                stick.r[2] + stick.rt * strike.Way.z);
            beside = Math.Max(beside, (view.Tip - real).Len);
            late = Math.Max(late, Math.Abs(view.Behind));
            robot.Pose(strikesAt + 60, table.Table, table.Layout, out view, out _);
            robot.Wait(shown + 90, table.Table, out before);
            handOver = Math.Max(handOver, (view.Tip - before.Tip).Len + (view.Grip - before.Grip).Len);
        }
        double sum = 0, most = 0;
        foreach (double total in totals)
        {
            sum += total;
            most = Math.Max(most, total);
        }
        Check("robot's cue: it takes as long as somebody who plays", early == 0,
            $"{early} of {totals.Count} too short or too long, {sum / totals.Count:0.0} s, {most:0.0} at most");
        Check("robot's cue: nobody waits for more than six seconds", waits < 6, $"{waits:0.0} s with all that it thinks");
        Check("robot's cue: one to three strokes to and fro, and the strike", few == 2 && many == 4, $"{few} to {many}");
        Check("robot's cue: it never jumps", jump < 9 && turn < 10 && handOver < 0.002 && stroll < 3.5 && stroll > 1,
            $"{stroll:0.0} m/s while it thinks, {jump:0.0} m/s, {turn:0.0} rad/s, {handOver * 1000:0.0} mm when it is handed over");
        Check("robot's cue: at the strike it is at the ball, as fast as the strike", beside < 0.0005 && slow < 0.02 && late < 1e-9,
            $"{beside * 1000:0.00} mm beside it, {slow * 100:0.0} % off");
        Check("robot's cue: it doesn't touch the ball before", inBall > -0.0005, $"{inBall * 1000:0.0} mm");
        Check("robot's cue: it doesn't go through the rail or another ball", low > -0.005, $"{low * 1000:0.0} mm of air");
        Check("robot's cue: the same line, whatever it does", wrong == "", wrong);
        Interrupted();
    }

    /// <summary>
    /// Its turn may end at any moment, by a choice, a hurry or because the next one begins at once. The cue slides on from
    /// where it was seen last, and never vanishes in one place to come up in another.
    /// </summary>
    private static void Interrupted()
    {
        var chance = new Random(3);
        double most = 0, clock = 10;
        for (int i = 0; i < 12; i++)
        {
            PoolRobotTable table = Table(Games[i % Games.Length], PoolLevel.Easy, 700 + i);
            PoolRobot robot = table.Player;
            CueView before = default;
            bool isShown = false;
            void Look(double seconds, bool isPose)
            {
                for (double at = 0; at < seconds; at += Picture)
                {
                    clock += Picture;
                    CueView view;
                    if (isPose)
                    {
                        robot.Pose(at, table.Table, table.Layout, out view, out _);
                    }
                    else
                    {
                        robot.Wait(clock, table.Table, out view);
                    }
                    most = isShown ? Math.Max(most, Math.Max((view.Tip - before.Tip).Len, (view.Grip - before.Grip).Len) / Picture) : most;
                    before = view;
                    isShown = true;
                }
            }
            for (int turn = 0; turn < 12; turn++)
            {
                table.Scatter();
                Look(0.6 * chance.NextDouble(), false);
                robot.Start(table.Judge, table.Layout); // Sometimes nothing comes of it, as when it chooses to let you play.
                Look(1.2 * chance.NextDouble(), false);
                if (chance.Next(3) > 0)
                {
                    robot.Hurry();
                    Look(6 * chance.NextDouble(), true);
                }
            }
        }
        Check("robot's cue: it never jumps, whenever its turn ends", most > 1 && most < 13, $"{most:0.0} m/s at most");
    }

    /// <summary>The least air between the planted cue and the rail or another ball. Metres.</summary>
    private static double Air(PoolRobotTable table, in CueView view)
    {
        double least = double.MaxValue, halfX = table.Table.Length / 2, halfY = table.Table.Width / 2;
        for (double along = 0; along < table.Table.CueLength; along += 0.02)
        {
            V3 at = V3.Add(view.Tip, view.Way, -along);
            double thick = 0.0065 + 0.006 * along;
            if (Math.Abs(at.x) > halfX || Math.Abs(at.y) > halfY)
            {
                least = Math.Min(least, at.z - thick - table.Table.RailTop);
            }
            for (int ball = 1; ball < PoolBalls.Most; ball++)
            {
                if (PoolBalls.Has(table.Layout.On, ball))
                {
                    double away = (at - new V3(table.Layout.XOf(ball), table.Layout.YOf(ball), table.Table.Radius)).Len;
                    least = Math.Min(least, away - table.Table.Radius - thick);
                }
            }
        }
        return least;
    }
}
