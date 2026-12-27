using System;
using System.Diagnostics;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>A strike as numbers, and the film of a shot.</summary>
internal static class PoolRunTests
{
    public static void Run()
    {
        Rounding();
        Touches();
        Straight();
        Twice();
        Breaks();
    }

    private static void Rounding()
    {
        var chance = new Random(1);
        double worst = 0, length = 0;
        bool isKept = true;
        for (int i = 0; i < 20000; i++)
        {
            double turn = 2 * Math.PI * chance.NextDouble(), lift = 0.5 * Math.PI * chance.NextDouble();
            var way = new V3(Math.Cos(lift) * Math.Cos(turn), Math.Cos(lift) * Math.Sin(turn), -Math.Sin(lift));
            PoolStrike strike = PoolStrike.Round(way * 3, 12 * chance.NextDouble(), 0.03 * (chance.NextDouble() - 0.5), 0.03 * (chance.NextDouble() - 0.5),
                CueKind.Usual, false);
            strike.Level(out double x, out double y);
            worst = Math.Max(worst, Math.Abs(x * Math.Sin(turn) - y * Math.Cos(turn)));
            length = Math.Max(length, Math.Abs(strike.Way.Len - 1));
            PoolStrike again = PoolStrike.Round(strike.Way, strike.MetresPerSecond, strike.SideMetres, strike.HighMetres, CueKind.Usual, false);
            isKept &= again.Around == strike.Around && again.Speed == strike.Speed && again.Lift == strike.Lift && again.Side == strike.Side
                && again.High == strike.High;
        }
        Check("pool: a strike keeps its direction to 0.001 degrees", worst * 180 / Math.PI < 0.001 && length < 1e-15, $"{worst * 180 / Math.PI:0.00000}");
        Check("pool: rounding a rounded strike changes nothing", isKept);
        PoolStrike none = PoolStrike.Round(default, double.NaN, double.NaN, double.PositiveInfinity, CueKind.Usual, false);
        Check("pool: a strike of no numbers at all is still one", none.Speed >= 1 && Math.Abs(none.Way.Len - 1) < 1e-12);
    }

    /// <summary>One touch, at the same moment, from a breath to the hardest break, on every table.</summary>
    private static void Touches()
    {
        string wrong = "";
        double worst = 0;
        foreach (TableSize table in Enum.GetValues(typeof(TableSize)))
        {
            foreach (double speed in new[] { 0.06, 0.3, 1, 3, 7, 12 })
            {
                var layout = new PoolLayout();
                layout.Put(PoolBalls.Cue, 0, 0);
                TableBody body = TableBodies.Of(table, ClothSpeed.Normal);
                var ball = new PoolBall { Mode = BallMode.Rest, z = body.R };
                var stick = new CueStick(8);
                PoolStrike.Round(new V3(1, 0.2, 0), speed, 0, 0, CueKind.Usual, false).ToStick(stick, table, body, ball);
                var sim = new PoolSim(body);
                sim.Start(new[] { ball }, stick);
                while (sim.Tick < 40)
                {
                    sim.Step();
                }
                wrong += stick.Touches == 1 && stick.Last < PoolStrike.TouchAt + 0.005 ? "" : $" {table} {speed}: {stick.Touches} until {stick.Last}";
                worst = Math.Max(worst, Math.Abs(stick.First - PoolStrike.TouchAt));
            }
        }
        Check("pool: every strike touches once and is over in time", wrong.Length == 0, wrong);
        Check("pool: the tip meets the ball when it says so", worst < 0.00002, $"{worst * 1e6:0.0} us");
    }

    private static PoolLayout Two(double x)
    {
        var layout = new PoolLayout();
        layout.Put(PoolBalls.Cue, -0.5, 0);
        layout.Put(1, x, 0);
        return layout;
    }

    private static void Straight()
    {
        var run = new PoolRun();
        run.Start(TableSize.Pool8, ClothSpeed.Normal, Two(0.2), PoolStrike.Round(new V3(1, 0, 0), 1.5, 0, 0, CueKind.Usual, false), null);
        while (!run.Work(100))
        {
        }
        bool isFirst = run.TryNote(1, out ShotNote cue) && cue.Kind == NoteKind.Cue;
        var views = new BallView[PoolBalls.Most];
        run.At(-1, views);
        bool isStart = Math.Abs(views[0].Place.x + 0.5) < 1e-4 && views[1].IsThere && !views[2].IsThere;
        run.At(run.Known + 1, views);
        bool isEnd = Math.Abs(views[1].Place.x - run.End.XOf(1)) < 1e-4;
        Check("pool: a straight shot begins and ends where it should", isFirst && isStart && isEnd && run.Off == 0, $"{run.Known:0.0} s");
        var truth = new PoolLayout();
        truth.CopyFrom(run.End);
        truth.Put(1, run.End.XOf(1) + 0.02, 0.01);
        run.Lead(truth);
        run.At(run.Known - 0.6, views);
        double before = views[1].Place.y;
        run.At(run.Known, views);
        Check("pool: the friend's result leads the balls there in the last half second", Math.Abs(before) < 1e-3 && Math.Abs(views[1].Place.y - 0.01) < 1e-4);
    }

    private static void Twice()
    {
        var chance = new Random(5);
        PoolRun one = new(), other = new();
        bool isSame = true;
        for (int i = 0; i < 12; i++)
        {
            var layout = new PoolLayout();
            PoolGame game = i % 2 == 0 ? PoolGame.Snooker : PoolGame.EightBall;
            TableSize table = TablePlan.Usual(game);
            PoolRacks.Set(game, TablePlan.Of(table), 15, chance, layout);
            PoolStrike strike = PoolStrike.Round(new V3(1, 0.02 * chance.NextDouble(), -0.05), 2 + 6 * chance.NextDouble(), 0.004, 0.003, CueKind.Usual, false);
            one.Start(table, ClothSpeed.Fast, layout, in strike, null);
            other.Start(table, ClothSpeed.Fast, layout, in strike, null);
            while (!one.Work(1000))
            {
            }
            while (!other.Work(1 + chance.Next(9)))
            {
            }
            isSame &= one.End.Check() == other.End.Check() && one.Known == other.Known;
        }
        Check("pool: the same numbers give the same shot, in large and small pieces", isSame);
    }

    private static void Breaks()
    {
        var chance = new Random(9);
        var run = new PoolRun();
        var layout = new PoolLayout();
        int potted = 0, lost = 0;
        double longest = 0;
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < 40; i++)
        {
            PoolRacks.Set(PoolGame.EightBall, TablePlan.Of(TableSize.Pool8), 15, chance, layout);
            run.Start(TableSize.Pool8, ClothSpeed.Normal, layout, PoolStrike.Round(new V3(1, 0.01 * (chance.NextDouble() - 0.5), -0.05), 6.5, 0, 0, CueKind.Break, false), null);
            while (!run.Work(1000))
            {
            }
            potted += 16 - PoolBalls.Count(run.End.On | run.Off);
            lost += PoolBalls.Count(run.Off);
            longest = Math.Max(longest, run.Known);
        }
        Check("pool: a hard break pots a ball now and then and keeps the rest on the table", potted is > 5 and < 140 && lost < 20 && longest < 25,
            $"{potted / 40.0:0.0} potted, {lost / 40.0:0.00} off the table, {longest:0.0} s at most, {clock.Elapsed.TotalMilliseconds / 40:0.0} ms each");
    }
}
