using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>
/// The computer player: its shots are legal, it takes no longer than it may, it misses like a human, and it can play every
/// game to its end. The small referee of <see cref="PoolRobotReferee"/> judges what it does, from the contacts of the real
/// shots. With POOL_ROBOT_LONG set in the environment the numbers are those of the plan: 500 positions, 200 racks.
/// </summary>
internal static partial class PoolRobotTests
{
    private static readonly PoolGame[] Games =
    {
        PoolGame.EightBall, PoolGame.NineBall, PoolGame.TenBall, PoolGame.Straight, PoolGame.Blackball, PoolGame.Snooker,
        PoolGame.Killer, PoolGame.Speed,
    };

    private static readonly bool IsLong = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("POOL_ROBOT_LONG"));
    private static readonly ParallelOptions Four = new() { MaxDegreeOfParallelism = 4 };

    public static void Run()
    {
        TrialsAreRealShots();
        Aims();
        Pockets();
        Fouls();
        Positions();
        EasyPots();
        Beliefs();
        SafeShots();
        TouchingBalls();
        Hidden();
        Hands();
        Choices();
        Errors();
        SameSeed();
        Times();
        Garbage();
        WholeGames();
        Levels();
        RunCue();
    }

    private static PoolRobotTable Table(PoolGame game, PoolLevel level, int seed) => new(PoolRules.Usual(game), level, level, seed);

    // ---------- What it thinks with ----------

    /// <summary>The shot that it thinks of ends exactly as the film that players see.</summary>
    private static void TrialsAreRealShots()
    {
        var chance = new Random(11);
        var trial = new PoolTrial();
        int others = 0, shots = 160;
        double worst = 0;
        for (int i = 0; i < shots; i++)
        {
            PoolRules rules = PoolRules.Usual(Games[i % Games.Length]);
            rules.IsStrict = i % 5 == 0;
            var table = new PoolRobotTable(rules, PoolLevel.Hard, PoolLevel.Hard, i);
            if (i % 8 != 0)
            {
                table.Scatter();
                Lean(table, PoolBalls.Lowest(table.Layout.On & ~1u), 2 * table.Table.Radius - 0.00004, chance);
            }
            double turn = 2 * Math.PI * chance.NextDouble(), lift = i % 4 == 0 ? 0.5 * chance.NextDouble() : 0.04;
            PoolStrike strike = PoolStrike.Round(new V3(Math.Cos(turn), Math.Sin(turn), -lift), 0.4 + 5 * chance.NextDouble(),
                0.008 * (chance.NextDouble() - 0.5), 0.02 * (chance.NextDouble() - 0.5), CueKind.Usual, rules.IsStrict);
            trial.Start(rules.Table, rules.Cloth, table.Layout, in strike);
            while (!trial.IsDone)
            {
                trial.Step();
            }
            table.Strike(in strike);
            PoolLayout real = table.Run.End;
            others += trial.End.On != real.On || trial.IsCueGone != (table.Facts.IsCueBallPotted || table.Facts.IsCueBallOff) ? 1 : 0;
            for (int ball = 0; ball < PoolBalls.Most; ball++)
            {
                if (PoolBalls.Has(trial.End.On & real.On, ball))
                {
                    worst = Math.Max(worst, Math.Abs(trial.End.XOf(ball) - real.XOf(ball)) + Math.Abs(trial.End.YOf(ball) - real.YOf(ball)));
                }
            }
        }
        Check("robot: the shots that it thinks of are the real ones", others == 0 && worst < 1e-9,
            $"{others} of {shots} differ, worst {worst * 1000:0.000} mm");
    }

    /// <summary>Lays a ball at the cue ball, on any side where there is room.</summary>
    /// <param name="apart">Metres between the two middles.</param>
    private static void Lean(PoolRobotTable table, int ball, double apart, Random chance)
    {
        double x, y, inside = 1.01 * table.Table.Radius;
        do
        {
            double turn = 2 * Math.PI * chance.NextDouble();
            x = table.Layout.XOf(0) + apart * Math.Cos(turn);
            y = table.Layout.YOf(0) + apart * Math.Sin(turn);
        }
        while ((table.Layout.Nearest(x, y, 1 | PoolBalls.Bit(ball), out _) < 2.01 * table.Table.Radius && chance.Next(200) > 0)
            || Math.Abs(x) > table.Table.Length / 2 - inside || Math.Abs(y) > table.Table.Width / 2 - inside);
        table.Layout.Put(ball, x, y);
    }

    /// <summary>It knows without a try where a ball has to be met. One try is then enough to put that right.</summary>
    private static void Aims()
    {
        foreach (TableSize size in new[] { TableSize.Pool8, TableSize.English7, TableSize.Snooker9 })
        {
            var chance = new Random(5);
            TablePlan table = TablePlan.Of(size);
            TableBody body = TableBodies.Of(size, ClothSpeed.Normal);
            var aim = new PoolAim(table, body);
            var trial = new PoolTrial { Wanted = 0 }; // It ends at the first ball.
            var layout = new PoolLayout();
            var errors = new double[2][];
            errors[0] = new double[200];
            errors[1] = new double[200];
            for (int i = 0; i < 200;)
            {
                double way = 2 * Math.PI * chance.NextDouble(), far = 0.15 + 0.6 * chance.NextDouble(),
                    cut = 2 * (chance.NextDouble() - 0.5);
                double x = (chance.NextDouble() - 0.5) * (table.Length - 0.2), y = (chance.NextDouble() - 0.5) * (table.Width - 0.2);
                double high = 0.35 * (chance.Next(3) - 1) * body.R, ballX = x + far * Math.Cos(way), ballY = y + far * Math.Sin(way);
                if (Math.Abs(ballX) > table.Length / 2 - 0.06 || Math.Abs(ballY) > table.Width / 2 - 0.06)
                {
                    continue;
                }
                layout.Put(0, x, y);
                layout.Put(1, ballX, ballY);
                double tip = 0.8 + 2.5 * chance.NextDouble(), wanted = way + cut, left = wanted;
                bool isDone = true;
                for (int turn = 0; turn < 2 && isDone; turn++)
                {
                    isDone = aim.TryWay(layout.XOf(0), layout.YOf(0), layout.XOf(1), layout.YOf(1), Math.Cos(left), Math.Sin(left), tip,
                        high,
                        out double toX, out double toY);
                    double rise = aim.Rise(layout, x, y, toX, toY, high);
                    PoolStrike strike = PoolStrike.Round(new V3(toX, toY, -rise), tip, 0, high, CueKind.Usual, false);
                    trial.Start(size, ClothSpeed.Normal, layout, in strike);
                    while (!trial.IsDone)
                    {
                        trial.Step();
                    }
                    isDone &= trial.First != 0 && trial.RailsBefore == 0 && rise < 0.15; // A steep cue bends the way.
                    double off = Math.IEEERemainder(Math.Atan2(trial.HitY, trial.HitX) - wanted, 2 * Math.PI);
                    errors[turn][i] = off * 180 / Math.PI;
                    left -= off;
                }
                i += isDone ? 1 : 0;
            }
            double first = Spread(errors[0]), second = Spread(errors[1]);
            Check($"robot: it aims well, {size}", first < 0.35 && second < 0.04,
                $"{first:0.000} degrees off, and {second:0.000} after one try");
        }
    }

    private static PocketFeel Feel(TableSize table)
    {
        PocketFeel feel = PocketFeel.Of(table, ClothSpeed.Normal);
        while (!feel.IsReady)
        {
            feel.Learn();
        }
        return feel;
    }

    /// <summary>What it has learned of the pockets makes sense, and the second one who asks needn't learn again.</summary>
    private static void Pockets()
    {
        string wrong = "";
        foreach (TableSize size in new[] { TableSize.Pool8, TableSize.Pool9, TableSize.English7, TableSize.Snooker9, TableSize.Snooker12 })
        {
            PocketFeel feel = Feel(size);
            double radius = TablePlan.Of(size).Radius;
            for (int pocket = 0; pocket < 6; pocket += 5)
            {
                bool isOpen = feel.TryEdges(pocket, 0, out double low, out double high);
                double wide = high - low;
                wrong += isOpen && wide > 0.8 * radius && wide < 4 * radius && Math.Abs(low + high) < 0.012 ? ""
                    : $"{size} {pocket}: {low:0.000} to {high:0.000}; ";
                feel.TryEdges(pocket, 0.3, out low, out high);
                feel.TryEdges(pocket, -0.3, out double low2, out double high2);
                wrong += Math.Abs(low + high2) < 1e-12 && Math.Abs(high + low2) < 1e-12 ? ""
                    : $"{size} {pocket}: not the same from both sides; ";
                wrong += feel.TryEdges(pocket, 1.4, out _, out _) ? $"{size} {pocket}: open along the cushion; " : "";
            }
            wrong += PocketFeel.Of(size, ClothSpeed.Normal).IsReady ? "" : $"{size}: forgotten; ";
        }
        Check("robot: it knows how wide the pockets are", wrong == "", wrong);
    }

    // ---------- Its shots ----------

    /// <summary>It knows the rules: shots at random, good and bad ones, are fouls for it when they are fouls for the referee.</summary>
    private static void Fouls()
    {
        int count = IsLong ? 1200 : 400;
        foreach (PoolGame game in Games)
        {
            var wrong = new string[count];
            var fouls = new int[count];
            Parallel.For(0, count, Four, i =>
            {
                var chance = new Random(i);
                PoolRobotTable table = Table(game, PoolLevel.Hard, 11000 + i);
                table.Scatter();
                PoolSituation now = table.Judge.Now;
                uint left = now.Left & ~1u, on = now.On;
                bool isLine = now.Hand == CueBallHand.Line && table.Layout.XOf(0) < table.Table.LineX && i % 5 != 0;
                now.Hand = isLine ? CueBallHand.Line : CueBallHand.No;
                table.Judge.Place(in now, table.Judge.On);
                if (i % 5 == 0)
                {
                    Lean(table, PoolBalls.Lowest(left), 2 * table.Table.Radius + 0.00002, chance);
                }
                int Any(uint balls)
                {
                    int ball = 0;
                    for (int skip = chance.Next(PoolBalls.Count(balls)); skip >= 0; balls &= balls - 1, skip--)
                    {
                        ball = PoolBalls.Lowest(balls);
                    }
                    return ball;
                }
                int ball = Any(on), says = ball;
                ball = chance.Next(4) == 0 ? Any(left) : ball; // Sometimes at another one than it says.
                double dx = table.Layout.XOf(ball) - table.Layout.XOf(0), dy = table.Layout.YOf(ball) - table.Layout.YOf(0);
                double turn = Math.Atan2(dy, dx) + 0.1 * (chance.NextDouble() - 0.5) + (i % 5 == 0 ? 2 : 0),
                    speed = 0.3 + 3 * Math.Pow(chance.NextDouble(), 2);
                PoolStrike strike = PoolStrike.Round(new V3(Math.Cos(turn), Math.Sin(turn), -0.05), speed, 0, 0, CueKind.Usual, false);
                table.Player.Start(table.Judge, table.Layout);
                bool thinks = table.Player.IsFoul(in strike, says);
                table.Plan = new RobotPlan { CalledPocket = 7, Aim = (byte)(says >= PoolBalls.FirstColour ? says : 0) };
                table.Strike(in strike);
                table.Judge.Step(new PoolAct { Kind = PoolActKind.Shot, Facts = table.Facts });
                bool isLost = game is PoolGame.EightBall or PoolGame.Blackball && PoolBalls.Has(table.Facts.Potted, PoolBalls.Eight);
                fouls[i] = table.Judge.WasFoul ? 1 : 0;
                wrong[i] = thinks == table.Judge.WasFoul || isLost ? "" : $"{i}: {(thinks ? "it thinks a foul" : table.Judge.Why)}; ";
            });
            int others = Array.FindAll(wrong, x => x != "").Length;
            Check($"robot: it knows the rules of {game}", others <= count / 100 && Sum(fouls) > count / 40,
                $"{Sum(fouls)} fouls in {count}, {others} seen otherwise: {string.Concat(wrong)}");
        }
    }

    /// <summary>Random positions of every game: what it means to do is no foul, and it follows the rules with its hands.</summary>
    private static void Positions()
    {
        int count = IsLong ? 500 : 80;
        foreach (PoolGame game in Games)
        {
            Feel(TablePlan.Usual(game));
            foreach (PoolLevel level in IsLong ? new[] { PoolLevel.Easy, PoolLevel.Normal, PoolLevel.Hard } : new[] { PoolLevel.Normal })
            {
                var fouls = new string[count];
                var wrong = new string[count];
                Parallel.For(0, count, Four, i =>
                {
                    PoolRobotTable table = Table(game, level, 1000 + i);
                    table.Scatter();
                    table.Think();
                    table.Put();
                    table.Strike(table.Player.Meant);
                    table.Judge.Step(new PoolAct { Kind = PoolActKind.Shot, Facts = table.Facts });
                    fouls[i] = table.Judge.WasFoul ? $"{i}: {table.Judge.Why}" : "";
                    wrong[i] = table.Wrong;
                });
                int bad = Array.FindAll(fouls, x => x != "").Length;
                double most = level == PoolLevel.Easy ? 0.02 : 0.01;
                Check($"robot: it means to play by the rules, {game} {level}", bad <= Math.Max(1, most * count),
                    $"{bad} fouls in {count}: {string.Join("; ", Array.FindAll(fouls, x => x != ""))}");
                Check($"robot: it only does what it may, {game} {level}", string.Concat(wrong) == "", string.Concat(wrong));
            }
        }
    }

    /// <summary>A ball straight in front of a pocket, and the cue ball behind it.</summary>
    /// <returns>False when the cue ball would lie in a cushion.</returns>
    private static bool SetStraight(PoolRobotTable table, double cueWay, double ballWay, int seed)
    {
        var chance = new Random(seed);
        bool isSnooker = table.Judge.Rules.Game == PoolGame.Snooker;
        PocketPlan pocket = table.Table.Pockets[chance.Next(6)];
        double turn = 0.6 * (chance.NextDouble() - 0.5), sine = Math.Sin(turn), cosine = Math.Cos(turn);
        double dx = -(pocket.AxisX * cosine - pocket.AxisY * sine), dy = -(pocket.AxisY * cosine + pocket.AxisX * sine);
        double x = pocket.MouthX + ballWay * dx, y = pocket.MouthY + ballWay * dy, cueX = x + cueWay * dx, cueY = y + cueWay * dy;
        if (Math.Abs(cueX) > table.Table.Length / 2 - 0.06 || Math.Abs(cueY) > table.Table.Width / 2 - 0.06)
        {
            return false;
        }
        int last = isSnooker ? PoolBalls.Black : PoolBalls.Eight;
        table.Layout.Clear();
        table.Layout.Put(0, cueX, cueY);
        table.Layout.Put(1, x, y);
        table.Layout.Put(last, -x, -y);
        table.Judge.Place(new PoolSituation
        {
            Game = table.Judge.Rules.Game, Phase = PoolPhase.Shot, Turn = Side.A, Left = PoolBalls.Bit(1) | PoolBalls.Bit(last),
            Group = isSnooker ? BallGroup.None : BallGroup.Low,
        }, PoolBalls.Reds);
        return true;
    }

    /// <summary>How often it pots a straight one, in percent.</summary>
    private static double Straight(PoolGame game, PoolLevel level, double cueWay, double ballWay, int count)
    {
        Feel(TablePlan.Usual(game));
        var potted = new int[count];
        Parallel.For(0, count, Four, i =>
        {
            PoolRobotTable table = Table(game, level, 300 + i);
            for (int seed = i; !SetStraight(table, cueWay, ballWay, seed); seed += count)
            {
            }
            table.Think();
            table.Strike(table.Plan.Strike);
            potted[i] = PoolBalls.Has(table.Facts.Potted, 1) && !table.Facts.IsCueBallPotted ? 1 : 0;
        });
        return 100.0 * Sum(potted) / count;
    }

    private static int Sum(int[] numbers)
    {
        int sum = 0;
        foreach (int number in numbers)
        {
            sum += number;
        }
        return sum;
    }

    /// <summary>What anybody would call easy goes in, and what is harder goes in less often for whoever plays worse.</summary>
    private static void EasyPots()
    {
        int count = IsLong ? 500 : 150;
        foreach (PoolGame game in new[] { PoolGame.EightBall, PoolGame.Snooker })
        {
            double near = Straight(game, PoolLevel.Normal, 0.5, 0.25, count), half = Straight(game, PoolLevel.Normal, 0.25, 0.5, count);
            Check($"robot: Normal pots the easy ones, {game}", near >= 95 && half >= 91,
                $"cue ball half a metre behind it {near:0.0} %, the pocket half a metre away {half:0.0} %");
        }
        double easy = Straight(PoolGame.EightBall, PoolLevel.Easy, 0.5, 0.5, count),
            normal = Straight(PoolGame.EightBall, PoolLevel.Normal, 0.5, 0.5, count),
            hard = Straight(PoolGame.EightBall, PoolLevel.Hard, 0.5, 0.5, count);
        Check("robot: a straight one with half a metre on both sides", easy > 35 && easy < 75 && normal > 75 && normal < 96 && hard > 90
            && hard > normal,
            $"Easy {easy:0} %, Normal {normal:0} %, Hard {hard:0} %");
    }

    /// <summary>As often as it says that a ball falls, it does. Without that it can't choose well.</summary>
    private static void Beliefs()
    {
        int count = IsLong ? 1500 : 400;
        foreach (PoolLevel level in new[] { PoolLevel.Easy, PoolLevel.Normal, PoolLevel.Hard })
        {
            var said = new double[count];
            var fell = new int[count];
            Parallel.For(0, count, Four, i =>
            {
                PoolRobotTable table = Table(i % 2 == 0 ? PoolGame.EightBall : PoolGame.Snooker, level, 7000 + i);
                table.Scatter();
                table.Think();
                table.Put();
                table.Strike(table.Plan.Strike);
                said[i] = table.Aimed.IsSafe ? -1 : table.Aimed.Chance;
                fell[i] = PoolBalls.Has(table.Facts.Potted, table.Aimed.Falls) ? 1 : 0;
            });
            string text = "";
            bool isRight = true;
            for (int part = 0; part < 3; part++)
            {
                double sum = 0;
                int shots = 0, potted = 0;
                for (int i = 0; i < count; i++)
                {
                    if (said[i] >= part / 3.0 && said[i] < (part == 2 ? 2 : (part + 1) / 3.0))
                    {
                        shots++;
                        sum += said[i];
                        potted += fell[i];
                    }
                }
                double thinks = sum / Math.Max(1, shots), really = (double)potted / Math.Max(1, shots);
                isRight &= shots > 20 && Math.Abs(really - thinks) < 0.2;
                text += $"{thinks:0.00} is {really:0.00} ({shots}), ";
            }
            Check($"robot: it knows how hard a pot is, {level}", isRight, text);
        }
    }

    /// <summary>
    /// On Hard it plays safe when nothing can be potted: without a foul, and it leaves the next player less than Easy does
    /// from the same place, when the same hand strikes both.
    /// </summary>
    private static void SafeShots()
    {
        int count = IsLong ? 800 : 240;
        PocketFeel feel = Feel(TableSize.Pool9);
        var fouls = new int[count];
        var shots = new int[count];
        var hard = new double[count];
        var easy = new double[count];
        Parallel.For(0, count, Four, i =>
        {
            PoolRobotTable table = Table(PoolGame.NineBall, PoolLevel.Hard, 3000 + i);
            table.Scatter();
            if (table.Judge.Now.Hand != CueBallHand.No)
            {
                return;
            }
            table.Think();
            if (!table.Aimed.IsSafe)
            {
                return;
            }
            var other = new PoolRobot(PoolLevel.Easy, i);
            other.Start(table.Judge, table.Layout);
            while (!other.Work(500))
            {
            }
            var look = new PoolSurvey();
            PoolSkill skill = PoolSkill.Of(PoolLevel.Hard);
            double end = CueKinds.Of(TableSize.Pool9, CueKind.Usual).EndMass;
            look.Set(table.Table, feel, skill.Way(TableBodies.Of(TableSize.Pool9, ClothSpeed.Normal), end), skill.Throw);
            shots[i] = 1;
            hard[i] = Leaves(table, look, table.Player.Meant, out bool isFoul);
            easy[i] = Leaves(table, look, other.Meant, out _);
            fouls[i] = isFoul ? 1 : 0;
        });
        double all = Math.Max(1, Sum(shots)), mine = 0, theirs = 0;
        for (int i = 0; i < count; i++)
        {
            mine += hard[i] / all;
            theirs += easy[i] / all;
        }
        Check("robot: its safe shots are safe", all > 0.2 * count && Sum(fouls) <= 0.02 * all && mine < 0.85 * theirs,
            $"{all} shots, {Sum(fouls)} meant as a foul, the next player pots {mine * 100:0} %, "
            + $"and {theirs * 100:0} % after a safe shot of Easy");
    }

    /// <summary>
    /// How likely the next player pots something after a shot, on average over a few that are a little off. A foul counts as
    /// a ball that is sure, and a ball that falls as nothing.
    /// </summary>
    private static double Leaves(PoolRobotTable table, PoolSurvey look, PoolStrike strike, out bool isFoul)
    {
        var chance = new Random(1);
        double sum = 0;
        isFoul = false;
        for (int turn = 0; turn < 9; turn++)
        {
            double off = turn == 0 ? 0 : 0.012 * (chance.NextDouble() - 0.5), harder = turn == 0 ? 1
                : 1 + 0.16 * (chance.NextDouble() - 0.5);
            V3 way = strike.Way + new V3(-strike.Way.y, strike.Way.x, 0) * off;
            table.Strike(PoolStrike.Round(way, strike.MetresPerSecond * harder, strike.SideMetres, strike.HighMetres, CueKind.Usual,
                false));
            PoolFacts facts = table.Facts;
            if ((facts.First & table.Judge.Now.On) == 0 || !facts.HasRailAfter || facts.IsCueBallPotted || facts.IsCueBallOff)
            {
                isFoul |= turn == 0;
                sum += 1;
            }
            else if (facts.Potted == 0)
            {
                look.Start(table.Run.End, PoolBalls.Bit(PoolBalls.Lowest(table.Run.End.On & ~1u)));
                while (!look.IsDone)
                {
                    look.Step();
                }
                double best = 0;
                for (int i = 0; i < look.Count; i++)
                {
                    best = Math.Max(best, look.Pots[i].Chance);
                }
                sum += best;
            }
        }
        return sum / 9;
    }

    /// <summary>Snooker and blackball: a ball that lies at the cue ball may not be pushed. Away from it, or at another one.</summary>
    private static void TouchingBalls()
    {
        int count = 60;
        foreach (PoolGame game in new[] { PoolGame.Snooker, PoolGame.Blackball })
        {
            Feel(TablePlan.Usual(game));
            var fouls = new int[count];
            Parallel.For(0, count, Four, i =>
            {
                PoolRobotTable table = Table(game, PoolLevel.Normal, 5000 + i);
                table.Scatter();
                PoolSituation now = table.Judge.Now;
                now.Hand = CueBallHand.No;
                now.IsFree = false;
                table.Judge.Place(in now, table.Judge.On);
                Lean(table, PoolBalls.Lowest(i % 3 == 0 ? now.Left & ~1u : table.Judge.Now.On), 2 * table.Table.Radius + 0.00002,
                    new Random(i));
                table.Think();
                table.Strike(table.Player.Meant);
                table.Judge.Step(new PoolAct { Kind = PoolActKind.Shot, Facts = table.Facts });
                fouls[i] = table.Facts.TouchingBefore == 0 || table.Judge.WasFoul ? 1 : 0;
            });
            Check($"robot: it doesn't push a ball that touches the cue ball, {game}", Sum(fouls) <= 1, $"{Sum(fouls)} of {count}");
        }
    }

    /// <summary>The ball that is on is hidden behind a wall of others: over a cushion then.</summary>
    private static void Hidden()
    {
        int count = 60;
        Feel(TableSize.Pool9);
        var meant = new int[count];
        var hits = new int[count];
        Parallel.For(0, count, Four, i =>
        {
            var chance = new Random(i);
            PoolRobotTable table = Table(PoolGame.NineBall, PoolLevel.Hard, i);
            table.Layout.Clear();
            double y = 0.5 * (chance.NextDouble() - 0.5);
            table.Layout.Put(0, -0.7 + 0.2 * chance.NextDouble(), y);
            table.Layout.Put(1, 0.6 + 0.3 * chance.NextDouble(), y);
            table.Layout.Put(2, -0.2, y);
            table.Layout.Put(3, -0.2, y + 0.06);
            table.Layout.Put(9, -0.2, y - 0.06);
            table.Judge.Place(new PoolSituation { Game = PoolGame.NineBall, Phase = PoolPhase.Shot, Turn = Side.A,
                Left = 1 << 1 | 1 << 2 | 1 << 3 | 1 << 9 }, 0);
            table.Think();
            table.Strike(table.Player.Meant);
            meant[i] = table.Facts.First == 2 && table.Facts.HasRailAfter && !table.Facts.IsCueBallPotted ? 1 : 0;
            table.Strike(table.Plan.Strike);
            hits[i] = table.Facts.First == 2 ? 1 : 0;
        });
        Check("robot: it finds a way over the cushions to a hidden ball", Sum(meant) >= count - 1, $"{Sum(meant)} of {count}");
        Check("robot: and then hits it more often than not", Sum(hits) > 0.55 * count && Sum(hits) < count, $"{Sum(hits)} of {count}");
    }

    /// <summary>The cue ball in its hand: it makes something of it.</summary>
    private static void Hands()
    {
        int count = 40;
        foreach (CueBallHand hand in new[] { CueBallHand.Anywhere, CueBallHand.Line })
        {
            var potted = new int[count];
            var wrong = new string[count];
            Parallel.For(0, count, Four, i =>
            {
                PoolRobotTable table = Table(PoolGame.EightBall, PoolLevel.Normal, 40 + i);
                table.Scatter();
                PoolSituation now = table.Judge.Now;
                now.Hand = hand;
                table.Judge.Place(in now, 0);
                table.Play();
                potted[i] = table.Facts.Potted != 0 ? 1 : 0;
                wrong[i] = table.Wrong;
            });
            Check($"robot: ball in hand, {hand}", string.Concat(wrong) == ""
                && Sum(potted) > (hand == CueBallHand.Anywhere ? 0.8 : 0.5) * count,
                $"{Sum(potted)} of {count} potted {string.Concat(wrong)}");
        }
    }

    /// <summary>After a foul it plays when there is something to pot, and else lets you play.</summary>
    private static void Choices()
    {
        PoolRobotTable table = Table(PoolGame.Snooker, PoolLevel.Hard, 1);
        SetStraight(table, 0.3, 0.3, 4);
        PoolChoice Ask(PoolChoice may, double cueX, double cueY, PoolLevel level = PoolLevel.Hard)
        {
            PoolSituation now = table.Judge.Now;
            now.Phase = PoolPhase.Choice;
            now.Choices = may;
            table.Judge.Place(in now, PoolBalls.Reds);
            table.Layout.Put(0, cueX, cueY);
            var robot = new PoolRobot(level, 5);
            robot.Start(table.Judge, table.Layout);
            while (!robot.Work(500))
            {
            }
            return robot.Plan.Choice;
        }
        double x = table.Layout.XOf(0), y = table.Layout.YOf(0);
        PoolChoice usual = PoolChoice.Play | PoolChoice.Again;
        PoolChoice good = Ask(usual, x, y);
        // Now the black hides the only red.
        double nearX = -0.9, nearY = -0.3;
        table.Layout.Put(1, 0.3, 0.1);
        table.Layout.Put(PoolBalls.Black, -0.3, -0.1);
        PoolChoice bad = Ask(usual, nearX, nearY), back = Ask(usual | PoolChoice.Back, nearX, nearY),
            easy = Ask(usual | PoolChoice.Back, nearX, nearY, PoolLevel.Easy);
        PoolChoice anywhere = Ask(usual | PoolChoice.Anywhere, nearX, nearY);
        PoolChoice rack = Ask(PoolChoice.Play | PoolChoice.RackForMe | PoolChoice.RackForYou, nearX, nearY);
        Check("robot: what it chooses", good == PoolChoice.None && bad == PoolChoice.Again && back == PoolChoice.Back
            && easy == PoolChoice.Again
            && anywhere == PoolChoice.Anywhere && rack == PoolChoice.RackForMe, $"{good} {bad} {back} {easy} {anywhere} {rack}");
    }

    /// <summary>The errors are those of the plan, and none of them is a miscue.</summary>
    private static void Errors()
    {
        int count = 300;
        double[] degrees = { 0.80, 0.34, 0.185 }, speeds = { 0.12, 0.07, 0.04 };
        Feel(TableSize.Pool8);
        for (int k = 0; k < 3; k++)
        {
            var turns = new double[count];
            var parts = new double[count];
            var offs = new double[count];
            int level = k;
            Parallel.For(0, count, Four, i =>
            {
                PoolRobotTable table = Table(PoolGame.EightBall, (PoolLevel)level, 900 + i);
                table.Scatter();
                table.Think();
                V3 meant = table.Player.Meant.Way, way = table.Plan.Strike.Way;
                turns[i] = Math.Atan2(meant.x * way.y - meant.y * way.x, meant.x * way.x + meant.y * way.y) * 180 / Math.PI;
                parts[i] = table.Plan.Strike.MetresPerSecond / table.Player.Meant.MetresPerSecond - 1;
                double side = table.Plan.Strike.SideMetres, high = table.Plan.Strike.HighMetres;
                offs[i] = Math.Sqrt(side * side + high * high) / table.Table.Radius;
            });
            double turn = Spread(turns), speed = Spread(parts), off = 0, most = 0;
            for (int i = 0; i < count; i++)
            {
                off = Math.Max(off, offs[i]);
                most = Math.Max(most, Math.Abs(turns[i]));
            }
            Check($"robot: it errs like a hand, {(PoolLevel)k}", Math.Abs(turn / degrees[k] - 1) < 0.2
                && Math.Abs(speed / speeds[k] - 1) < 0.2 && off < 0.45
                && most < 3.3 * degrees[k],
                $"{turn:0.000} degrees, at most {most:0.00}, speed {speed * 100:0.0} %, offset at most {off:0.00} R");
        }
    }

    private static double Spread(double[] numbers)
    {
        double sum = 0;
        foreach (double number in numbers)
        {
            sum += number * number;
        }
        return Math.Sqrt(sum / numbers.Length);
    }

    private static void SameSeed()
    {
        int same = 0, other = 0, pieces = 0, count = 12;
        for (int i = 0; i < count; i++)
        {
            PoolRobotTable table = Table(Games[i % Games.Length], PoolLevel.Hard, 60 + i);
            table.Scatter();
            var plans = new RobotPlan[3];
            for (int k = 0; k < 3; k++)
            {
                var robot = new PoolRobot(PoolLevel.Hard, k == 2 ? 78 : 77);
                robot.Start(table.Judge, table.Layout);
                while (!robot.Work(k == 1 ? 37 : 1000))
                {
                    pieces++;
                }
                plans[k] = robot.Plan;
            }
            same += IsSame(plans[0], plans[1]) ? 1 : 0;
            other += IsSame(plans[0], plans[2]) ? 0 : 1;
        }
        Check("robot: the same seed gives the same plan, however it is cut into pieces", same == count && pieces > 100,
            $"{same} of {count}");
        Check("robot: another seed gives another one", other >= count - 1, $"{other} of {count}");
    }

    private static bool IsSame(in RobotPlan a, in RobotPlan b) => a.Strike.Equals(b.Strike) && a.CueX == b.CueX && a.CueY == b.CueY
        && a.CalledPocket == b.CalledPocket && a.IsSafety == b.IsSafety && a.Aim == b.Aim && a.Choice == b.Choice;

    // ---------- Time and garbage ----------

    /// <summary>Half a millisecond in each picture, and never more than two seconds of that.</summary>
    private static void Times()
    {
        var pieces = new List<double>();
        double all = 0, most = 0, piece = double.MaxValue;
        int turns = 0, spent = 0;
        for (int attempt = 0; attempt < 3 && piece >= 0.25; attempt++) // Something else may run on this PC in the meantime.
        {
            pieces.Clear();
            all = most = 0;
            turns = 0;
            foreach (PoolGame game in Games)
            {
                Feel(TablePlan.Usual(game));
                for (int i = 0; i < 12; i++)
                {
                    PoolRobotTable table = Table(game, PoolLevel.Hard, 500 + i);
                    if (i > 1)
                    {
                        table.Scatter();
                    }
                    PoolRobot robot = table.Player;
                    double turn = ThinkThrough(robot, table, i > 0 ? pieces : null);
                    all += turn;
                    most = Math.Max(most, turn);
                    spent = Math.Max(spent, robot.Spent);
                    turns++;
                }
            }
            pieces.Sort();
            piece = pieces[pieces.Count * 99 / 100];
        }
        // A shared PC: the usual times count, not the one time that something else ran in between.
        Check("robot: one piece of its work is small", piece < 0.25,
            $"99 of 100 take less than {piece:0.000} ms, the middle one {pieces[pieces.Count / 2]:0.000}");
        Check("robot: it never thinks for longer than it may", spent <= 2 * PoolRobot.MostThought + 2000, $"{spent} steps");
        Check("robot: a turn is thought out soon", all / turns < 40, $"{all / turns:0.0} ms in all, {most:0.0} at most");
        PoolRobotTable hurried = Table(PoolGame.EightBall, PoolLevel.Normal, 3);
        hurried.Scatter();
        hurried.Player.Start(hurried.Judge, hurried.Layout);
        hurried.Player.Hurry();
        RobotPlan plan = hurried.Player.Plan;
        Check("robot: it has a plan at once when it has to hurry", hurried.Player.Work(1) && plan.Strike.MetresPerSecond > 1
            && plan.Choice == PoolChoice.None);
    }

    /// <returns>Milliseconds for the whole turn.</returns>
    private static double ThinkThrough(PoolRobot robot, PoolRobotTable table, List<double> pieces)
    {
        robot.Start(table.Judge, table.Layout);
        double turn = 0;
        for (bool isDone = false; !isDone;)
        {
            long before = Stopwatch.GetTimestamp();
            isDone = robot.Work(200);
            double took = (Stopwatch.GetTimestamp() - before) * 1000.0 / Stopwatch.Frequency;
            turn += took;
            pieces?.Add(took);
        }
        return turn;
    }

    /// <summary>A turn leaves a few small objects behind, a picture none.</summary>
    private static void Garbage()
    {
        PoolRobotTable table = Table(PoolGame.EightBall, PoolLevel.Hard, 9);
        table.Scatter();
        PoolRobot robot = table.Player;
        int turns = 60;
        void Think()
        {
            robot.Start(table.Judge, table.Layout);
            while (!robot.Work(200))
            {
            }
            for (int picture = 0; picture < 400; picture++)
            {
                robot.Pose(picture * 0.01, table.Table, table.Layout, out _, out _);
                robot.Wait(picture * 0.01, table.Table, out _);
            }
        }
        for (int i = 0; i < 5; i++)
        {
            Think();
        }
        AppDomain.MonitoringIsEnabled = true;
        long before = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
        for (int i = 0; i < turns; i++)
        {
            Think();
        }
        double each = (AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - before) / (double)turns;
        Check("robot: hardly any garbage in a turn", each < 2048, $"{each:0} bytes in a turn");
    }

    // ---------- Whole games ----------

    private static PoolRobotTable PlayOut(PoolRules rules, PoolLevel a, PoolLevel b, int seed, int mostTurns = 700)
    {
        var table = new PoolRobotTable(rules, a, b, seed, seed % 2 == 0 ? Side.A : Side.B);
        for (int turn = 0; table.Judge.Now.Phase != PoolPhase.Over && turn < mostTurns; turn++)
        {
            table.Play();
        }
        return table;
    }

    /// <summary>Two computers play every game to its end, and a whole frame with all the reds.</summary>
    private static void WholeGames()
    {
        var games = new List<(PoolRules Rules, PoolLevel A, PoolLevel B, string Name)>();
        foreach (PoolGame game in Games)
        {
            games.Add((PoolRules.Usual(game, MatchLength.Short), PoolLevel.Normal, PoolLevel.Hard, game.ToString()));
            Feel(TablePlan.Usual(game));
        }
        PoolRules frame = PoolRules.Usual(PoolGame.Snooker);
        frame.Reds = 15;
        games.Add((frame, PoolLevel.Hard, PoolLevel.Hard, "Snooker with 15 reds"));
        PoolRules strict = PoolRules.Usual(PoolGame.EightBall);
        strict.IsStrict = strict.IsLineAfterFoul = true;
        games.Add((strict, PoolLevel.Hard, PoolLevel.Normal, "EightBall, strict"));
        games.Add((PoolRules.Usual(PoolGame.EightBall), PoolLevel.Easy, PoolLevel.Easy, "EightBall, both Easy"));
        var results = new PoolRobotTable[games.Count];
        Parallel.For(0, games.Count, Four, i => results[i] = PlayOut(games[i].Rules, games[i].A, games[i].B, 21 + i));
        for (int i = 0; i < games.Count; i++)
        {
            PoolRobotTable table = results[i];
            PoolSituation now = table.Judge.Now;
            Check($"robot: a whole game of {games[i].Name}", now.Phase == PoolPhase.Over && table.Wrong == "",
                $"{table.Judge.Shots} shots, {table.Pots} potted, {table.Judge.Fouls} fouls, {now.PointsA}:{now.PointsB}, "
                + $"won by {now.Winner} {table.Wrong}");
        }
    }

    private static double Wins(PoolGame game, PoolLevel a, PoolLevel b, int racks, out string text)
    {
        Feel(TablePlan.Usual(game));
        var wins = new int[racks];
        var ends = new int[racks];
        Parallel.For(0, racks, Four, i =>
        {
            PoolRobotTable table = PlayOut(PoolRules.Usual(game), a, b, 100 + i);
            ends[i] = table.Judge.Now.Phase == PoolPhase.Over ? 1 : 0;
            wins[i] = ends[i] == 1 && table.Judge.Now.Winner == Side.A ? 1 : 0;
        });
        double share = 100.0 * Sum(wins) / Math.Max(1, Sum(ends));
        text = $"{share:0} % of {racks}, {Sum(ends)} played out";
        return share;
    }

    /// <summary>Whoever plays better wins more often, but not always. The limits of the plan hold for 200 racks.</summary>
    private static void Levels()
    {
        int racks = IsLong ? 200 : 40;
        double slack = IsLong ? 0 : 14;
        double hard = Wins(PoolGame.EightBall, PoolLevel.Hard, PoolLevel.Normal, racks, out string text);
        Check("robot: Hard over Normal", hard >= 60 - slack && hard <= 80 + slack, text);
        double normal = Wins(PoolGame.EightBall, PoolLevel.Normal, PoolLevel.Easy, racks, out text);
        Check("robot: Normal over Easy", normal >= 65 - slack && normal <= 90 + slack, text);
    }
}
