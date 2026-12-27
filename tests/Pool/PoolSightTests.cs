using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>What can be hit from where, where balls are put back, and the look at the table after a shot.</summary>
internal static class PoolSightTests
{
    public static void Run()
    {
        Cases();
        SightAnotherWay();
        SpotsByChance();
        AfterAShot();
        FromTheD();
        StraightPool();
        Costs();
    }

    // ---------- The cases of the model, in millimetres and with y along the table ----------

    private static void Cases()
    {
        int count = 0, wrong = 0;
        foreach (Dictionary<string, object> file in PoolCases.All().Where(one => (string)one["game"] == "geometry"))
        {
            count++;
            var step = (Dictionary<string, object>)((List<object>)file["do"])[0];
            string key = step.Keys.First();
            Dictionary<string, object> data = step.Part(key);
            var layout = new PoolLayout();
            double want = (double)file.Part("expect")[key == "sight" ? "sight" : "y"], got;
            if (key == "sight")
            {
                foreach (KeyValuePair<string, object> ball in data.Part("balls"))
                {
                    (double x, double y) = Place(ball.Value, 0);
                    layout.Put(int.Parse(ball.Key), x, y);
                }
                (double cueX, double cueY) = Place(data["cue"], 0);
                got = PoolSight.From(cueX, cueY, layout, PoolCases.Bits(data.List("on")), 0.0005 * (double)data["d"]);
            }
            else
            {
                double middle = 0.5 * (double)data["top"];
                int next = 1;
                foreach (object ball in data.List("balls"))
                {
                    (double x, double y) = Place(ball, middle);
                    layout.Put(next++, x, y);
                }
                TablePlan table = TablePlan.Of(TableSize.Pool9);
                got = 1000 * PoolSight.SpotPlace(0.001 * ((double)data["spot"] - middle), layout, 15, table, 0.001 * (double)data["gap"]) + middle;
            }
            if (Math.Abs(got - want) > (key == "sight" ? 0 : 0.05))
            {
                wrong++;
                Program.Check($"pool sight: {file["id"]} {file["name"]}", false, $"{got}, expected {want}");
            }
        }
        Program.Check("pool sight: all cases", count == 17 && wrong == 0, $"{count} cases, {wrong} differ");
    }

    private static (double, double) Place(object pair, double middle)
    {
        var two = (List<object>)pair;
        return (0.001 * ((double)two[1] - middle), -0.001 * (double)two[0]);
    }

    // ---------- Against another way to work it out ----------

    /// <summary>
    /// Rolls the cue ball along a way and looks which ball it meets first, by the time at which each one is met, instead of
    /// asking what lies beside the way.
    /// </summary>
    private static bool Meets(double x, double y, PoolLayout layout, uint on, int ball, double angle, double width)
    {
        double wayX = Math.Cos(angle), wayY = Math.Sin(angle), target = double.MaxValue, first = double.MaxValue;
        for (int i = 1; i < PoolBalls.Most; i++)
        {
            if (!PoolBalls.Has(layout.On, i) || (i != ball && PoolBalls.Has(on, i)))
            {
                continue;
            }
            // |c + t w - b| = width
            double dx = x - layout.XOf(i), dy = y - layout.YOf(i), half = dx * wayX + dy * wayY, rest = dx * dx + dy * dy - width * width, root = half * half - rest;
            if (root < 0 || half > 0)
            {
                continue;
            }
            double time = -half - Math.Sqrt(root);
            if (i == ball)
            {
                target = time;
            }
            else
            {
                first = Math.Min(first, time);
            }
        }
        return target < double.MaxValue && target <= first;
    }

    /// <summary>Past both edges of the ball.</summary>
    private static bool IsOpen(double x, double y, PoolLayout layout, uint on, int ball, double radius, out double middle, out double half)
    {
        double dx = layout.XOf(ball) - x, dy = layout.YOf(ball) - y;
        middle = Math.Atan2(dy, dx);
        half = 0.9999 * Math.Asin(2 * radius / Math.Sqrt(dx * dx + dy * dy));
        return Meets(x, y, layout, on, ball, middle + half, 2 * radius) && Meets(x, y, layout, on, ball, middle - half, 2 * radius);
    }

    private static int Brute(double x, double y, PoolLayout layout, uint on, double radius)
    {
        int best = 0;
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            if (!PoolBalls.Has(on & layout.On, ball))
            {
                continue;
            }
            int now = IsOpen(x, y, layout, on, ball, radius, out double middle, out double half) ? 3 : Meets(x, y, layout, on, ball, middle, 2 * radius) ? 2 : 0;
            for (int i = -400; i <= 400 && now == 0; i++)
            {
                now = Meets(x, y, layout, on, ball, middle + half * i / 400, 2 * radius) ? 1 : 0;
            }
            best = Math.Max(best, now);
        }
        return best;
    }

    private static PoolLayout RandomTable(Random chance, TablePlan table, IEnumerable<int> balls, double share = 1)
    {
        var layout = new PoolLayout();
        foreach (int ball in balls)
        {
            double x, y;
            do
            {
                x = share * (chance.NextDouble() - 0.5) * (table.Length - 2.5 * table.Radius);
                y = share * (chance.NextDouble() - 0.5) * (table.Width - 2.5 * table.Radius);
            }
            while (layout.Nearest(x, y, 0, out _) < 2 * table.Radius + 0.0001);
            layout.Put(ball, x, y);
        }
        return layout;
    }

    private static void SightAnotherWay()
    {
        var chance = new Random(3);
        TablePlan table = TablePlan.Of(TableSize.Snooker9);
        var seen = new int[4];
        int wrong = 0, quickWrong = 0, thin = 0;
        for (int i = 0; i < 3000; i++)
        {
            PoolLayout layout = RandomTable(chance, table, Enumerable.Range(0, 22).Where(ball => ball == 0 || chance.Next(3) > 0), 0.3 + 0.7 * chance.NextDouble());
            uint on = i % 3 == 0 ? PoolBalls.Bit(chance.Next(16, 22)) : i % 3 == 1 ? 0x0E : PoolBalls.Colours;
            on &= layout.On;
            if (on == 0)
            {
                continue;
            }
            double x = layout.XOf(0), y = layout.YOf(0);
            int got = PoolSight.From(x, y, layout, on, table.Radius), want = Brute(x, y, layout, on, table.Radius),
                quick = PoolSight.Quick(x, y, layout, on, table.Radius);
            seen[want]++;
            // Between 120 ways and 800 a gap can be missed that is thinner than a sixtieth of a ball.
            thin += got == 0 && want == 1 ? 1 : 0;
            wrong += got != want && !(got == 0 && want == 1) ? 1 : 0;
            quickWrong += (quick == 3) != (want == 3) || quick > want ? 1 : 0;
        }
        Program.Check("pool sight: 3000 tables by chance, the same as rolling the ball along each way", wrong == 0 && quickWrong == 0 && thin <= 6 && seen.Min() > 60,
            $"{wrong} wrong, {quickWrong} quick ones, {thin} thinner than a sixtieth; seen {string.Join(" ", seen)}");
    }

    // ---------- Balls back on their spots ----------

    private static void SpotsByChance()
    {
        var chance = new Random(8);
        int wrong = 0, moved = 0, before = 0, thin = 0;
        for (int i = 0; i < 4000; i++)
        {
            TablePlan table = TablePlan.Of(i % 2 == 0 ? TableSize.Pool8 : TableSize.Snooker9);
            double spot = i % 4 == 0 ? table.FootSpotX : i % 4 == 1 ? table.HeadSpotX : table.Length / 2 - table.Radius - 0.15 * chance.NextDouble(),
                gap = i % 2 == 0 ? 0.0001 : 0.0005;
            var layout = new PoolLayout();
            for (int ball = 0; ball < 16; ball++)
            {
                double x = spot + (chance.NextDouble() - 0.5) * 0.6, y = (chance.NextDouble() - 0.5) * 0.12;
                if (Math.Abs(x) < table.Length / 2 - table.Radius && layout.Nearest(x, y, 0, out _) >= 2 * table.Radius)
                {
                    layout.Put(ball, x, y);
                }
            }
            layout.Take(1);
            double place = PoolSight.SpotPlace(spot, layout, 1, table, gap), near = 2 * table.Radius + gap, top = table.Length / 2 - table.Radius, want = double.NaN;
            for (double x = spot; x <= top && double.IsNaN(want); x += 0.00005)
            {
                want = layout.Nearest(x, 0, 0, out _) >= near ? x : double.NaN;
            }
            for (double x = spot; x >= -top && double.IsNaN(want); x -= 0.00005)
            {
                want = layout.Nearest(x, 0, 0, out _) >= near ? x : double.NaN;
            }
            moved += place != spot ? 1 : 0;
            before += place < spot ? 1 : 0;
            // A hole between two balls that is thinner than the steps is only seen by the sums.
            bool isThin = Math.Abs(place - spot) < Math.Abs(want - spot) && layout.Nearest(place, 0, 0, out _) >= near - 1e-8;
            thin += isThin && Math.Abs(place - want) > 0.00006 ? 1 : 0;
            wrong += (Math.Abs(place - want) > 0.00006 && !isThin) || layout.Nearest(place, 0, 0, out _) < near - 1e-8 ? 1 : 0;
        }
        Program.Check("pool sight: 4000 taken spots, as near to them as walking along the line finds a place", wrong == 0 && moved > 1500 && before > 20 && thin <= 4,
            $"{wrong} wrong, {moved} moved, {before} of them towards the head, {thin} into a hole thinner than a step");
    }

    // ---------- The look after a shot ----------

    private static PoolReferee Snooker(uint left, byte on, int reds = 15)
    {
        PoolRules rules = PoolRules.Usual(PoolGame.Snooker);
        rules.Reds = (byte)reds;
        var match = new PoolReferee(in rules, Side.A);
        match.Standing.Phase = PoolPhase.Shot;
        match.Standing.Hand = CueBallHand.No;
        match.Standing.Left = left;
        match.Standing.On = on;
        return match;
    }

    private static PoolFacts Look(AfterLook look, PoolJudge judge, in PoolFacts facts, PoolLayout end)
    {
        look.Start(judge, in facts, end);
        for (int i = 0; !look.Work(40); i++)
        {
            if (i > 100)
            {
                throw new InvalidOperationException("The look never ends.");
            }
        }
        return look.Facts;
    }

    private static double Far(PoolLayout layout, int ball, V3 place)
    {
        double x = layout.XOf(ball) - place.x, y = layout.YOf(ball) - place.y;
        return Math.Sqrt(x * x + y * y);
    }

    private static void AfterAShot()
    {
        TablePlan table = TablePlan.Of(TableSize.Snooker9);
        V3[] spots = table.ColourSpots;
        var look = new AfterLook();
        // Blue potted with a foul, a red on its spot and the pink away from its own: the blue goes to the highest free spot.
        PoolReferee match = Snooker(0x3F0006, 0);
        var end = new PoolLayout();
        for (int i = 0; i < 6; i++)
        {
            end.Put(PoolBalls.Yellow + i, spots[i].x, spots[i].y);
        }
        end.Take(PoolBalls.Blue);
        end.Put(PoolBalls.Pink, -0.3, -0.5);
        end.Put(1, 0.02, 0.01);
        end.Put(2, 1.0, -0.5);
        end.Put(0, -1.0, 0.05);
        int before = match.Check();
        PoolFacts facts = Look(look, match, PoolCases.FactsOf(new[] { "hit 19", "pot 19 3" }), end);
        Program.Check("pool sight: blue potted by a foul, its spot taken: it goes to the pink's",
            facts.TakenSpots == 0b101111 && Far(look.Placed, PoolBalls.Blue, spots[4]) < 0.0001 && match.Check() == before, $"taken {facts.TakenSpots:X}");

        // All spots taken: the yellow goes beside its own, towards the top.
        for (int i = 0; i < 6; i++)
        {
            end.Put(i == 0 ? 3 : PoolBalls.Yellow + i, spots[i].x, spots[i].y);
        }
        end.Take(PoolBalls.Yellow);
        match = Snooker(0x3F000E, 0);
        facts = Look(look, match, PoolCases.FactsOf(new[] { "hit 16", "pot 16 3" }), end);
        double x = look.Placed.XOf(PoolBalls.Yellow), y = look.Placed.YOf(PoolBalls.Yellow);
        Program.Check("pool sight: all spots taken: the yellow goes just beyond the ball on its own, on the same line",
            facts.TakenSpots == 63 && Math.Abs(y - spots[0].y) < 0.0001 && Math.Abs(x - spots[0].x - 0.053) < 0.0001,
                $"{1000 * (x - spots[0].x):0.00} mm further, {1000 * (y - spots[0].y):0.00} mm beside");

        // A foul that leaves the friend behind the black: a free ball, and the referee gives it.
        end.Clear();
        end.Put(0, 0, 0);
        end.Put(PoolBalls.Black, 0.3, 0.004);
        end.Put(1, 0.9, 0);
        for (int i = 0; i < 5; i++)
        {
            end.Put(PoolBalls.Yellow + i, -1, -0.4 + 0.2 * i);
        }
        match = Snooker(0x3F0002, 0);
        facts = Look(look, match, PoolCases.FactsOf(new[] { "hit 16" }), end);
        var act = new PoolAct { Kind = PoolActKind.Shot, Facts = facts };
        match.Step(in act);
        Program.Check("pool sight: a foul that leaves the red behind the black gives a free ball",
            facts.SightAfter == 0 && facts.HiddenBy == PoolBalls.Black && match.Now.IsFree && match.Say.Contains(PoolCodes.FreeBall) && facts.TouchingAfter == 0,
            $"sight {facts.SightAfter}, hidden by {facts.HiddenBy}");
        end.Put(PoolBalls.Black, 0.3, 0.2);
        end.Put(PoolBalls.Pink, 0.0525, 0);
        facts = Look(look, Snooker(0x3F0002, 0), PoolCases.FactsOf(new[] { "hit 1", "rail 1" }), end);
        Program.Check("pool sight: a pink that touches the cue ball is seen, and hides the red", facts.TouchingAfter == 1u << PoolBalls.Pink
            && facts.SightAfter < 3 && facts.HiddenBy == PoolBalls.Pink,
            $"touching {facts.TouchingAfter:X}, sight {facts.SightAfter}, by {facts.HiddenBy}");

        // Two reds, each behind another ball: no single ball is to blame.
        end.Clear();
        end.Put(0, 0, 0);
        end.Put(1, 0.9, 0);
        end.Put(2, -0.9, 0);
        end.Put(PoolBalls.Black, 0.3, 0);
        end.Put(PoolBalls.Pink, -0.3, 0);
        bool isNone = PoolSight.Hider(end, 6, table.Radius) == 0;
        end.Put(2, 0.95, 0.06);
        end.Put(PoolBalls.Pink, 0.6, 0);
        Program.Check("pool sight: of two balls in the way the nearer one counts, and two for two reds are none",
            isNone && PoolSight.Hider(end, 2, table.Radius) == PoolBalls.Black, $"{isNone}, {PoolSight.Hider(end, 2, table.Radius)}");

        // A touching red is never hidden, whatever lies beside it, and although its place is rounded.
        double least = 3, wide = 2 * table.Radius;
        for (double air = -0.00004; air < 0.00005; air += 0.00001)
        {
            end.Clear();
            end.Put(0, 0, 0);
            end.Put(1, wide + air, 0);
            end.Put(PoolBalls.Pink, 0.5 * wide, 0.8661 * wide);
            end.Put(PoolBalls.Black, 0.5 * wide, -0.8661 * wide);
            least = Math.Min(least, PoolSight.From(0, 0, end, 2, table.Radius));
        }
        Program.Check("pool sight: a red that touches the cue ball is seen past its neighbours", least == 3, least.ToString());

        // A red in the D with all colours tightly around it, and the cue ball in the hand: no place in the D is any good.
        end.Clear();
        end.Put(1, table.LineX - 0.12, 0);
        for (int i = 0; i < 6; i++)
        {
            double angle = i * Math.PI / 3;
            end.Put(PoolBalls.Yellow + i, table.LineX - 0.12 + (wide + 0.0001) * Math.Cos(angle), (wide + 0.0001) * Math.Sin(angle));
        }
        facts = Look(look, Snooker(0x3F0006, 0), PoolCases.FactsOf(new[] { "hit 1", "pot 2 3", "pot 0 1" }), end);
        Program.Check("pool sight: the cue ball can't be put into other balls in the D to see a red", facts.SightAfter == 0, facts.SightAfter.ToString());

        // 8 ball: the 8 at the break goes back beside the cue ball that lies on its spot.
        PoolRules rules = PoolRules.Usual(PoolGame.EightBall);
        var pool = new PoolReferee(in rules, Side.A);
        end = new PoolLayout();
        PoolRacks.Set(PoolGame.EightBall, TablePlan.Of(TableSize.Pool8), 15, new Random(1), end);
        end = RandomTable(new Random(4), TablePlan.Of(TableSize.Pool8), Enumerable.Range(1, 15).Where(ball => ball != 8), 0.3);
        end.Put(0, TablePlan.Of(TableSize.Pool8).FootSpotX, 0);
        facts = Look(look, pool, PoolCases.FactsOf(new[] { "hit 1", "pot 8 2" }), end);
        double gap = look.Placed.Nearest(look.Placed.XOf(8), look.Placed.YOf(8), 1u << 8, out int next) - 2 * 0.028575;
        Program.Check("pool sight: the 8 of the break goes back behind the cue ball on its spot, and nearly touches it",
            PoolBalls.Has(look.Placed.On, 8) && next == 0 && gap is > 0.00003 and < 0.0002 && look.Placed.XOf(8) > look.Placed.XOf(0), $"{1000 * gap:0.000} mm of air");

        var practice = new PoolPractice(in rules, 0xFFFE);
        facts = Look(look, practice, PoolCases.FactsOf(new[] { "hit 1", "pot 8 2" }), end);
        Program.Check("pool sight: in practice nothing is put back", look.Placed.Check() == end.Check() && facts.Potted == 1u << 8);
    }

    /// <summary>The cue ball is in the hand after a foul: snookered only when there is no place in the whole D from where a red is free.</summary>
    private static void FromTheD()
    {
        var chance = new Random(12);
        var look = new AfterLook();
        int hidden = 0, open = 0, wrong = 0, missed = 0, most = 0;
        long slowest = 0;
        for (int i = 0; i < 400; i++)
        {
            TablePlan table = TablePlan.Of(i % 2 == 0 ? TableSize.Snooker9 : TableSize.Snooker12);
            // One red, and the colours in front of the D like a wall.
            var end = new PoolLayout();
            for (int ball = PoolBalls.Yellow; ball <= PoolBalls.Black; ball++)
            {
                double x, y;
                do
                {
                    x = table.LineX + 0.07 + 0.1 * chance.NextDouble();
                    y = (chance.NextDouble() - 0.5) * 2.2 * table.DRadius;
                }
                while (end.Nearest(x, y, 0, out _) < 2 * table.Radius + 0.0001);
                end.Put(ball, x, y);
            }
            double redX = table.LineX + 0.3 + 0.5 * chance.NextDouble();
            end.Put(1, redX, (chance.NextDouble() - 0.5) * 0.3);
            PoolRules rules = PoolRules.Usual(PoolGame.Snooker);
            rules.Table = table.Kind;
            var match = new PoolReferee(in rules, Side.A);
            match.Standing.Phase = PoolPhase.Shot;
            match.Standing.Left = 0x3F0002;
            PoolFacts shot = PoolCases.FactsOf(new[] { "hit 1", "pot 0 1" });
            look.Start(match, in shot, end);
            int turns = 1;
            var clock = Stopwatch.StartNew();
            while (!look.Work(40))
            {
                slowest = i > 20 ? Math.Max(slowest, clock.ElapsedTicks) : 0;
                clock.Restart();
                turns++;
            }
            most = Math.Max(most, turns);
            bool isFree = false;
            for (double x = 0; x <= table.DRadius && !isFree; x += 0.007)
            {
                double half = Math.Sqrt(table.DRadius * table.DRadius - x * x);
                for (double y = -half; y <= half && !isFree; y += 0.007)
                {
                    isFree = end.Nearest(table.LineX - x, y, 0, out _) >= 2 * table.Radius && IsOpen(table.LineX - x, y, end, 2, 1, table.Radius, out _, out _);
                }
            }
            bool isSeen = look.Facts.SightAfter == 3;
            hidden += isFree ? 0 : 1;
            open += isFree ? 1 : 0;
            wrong += isSeen && !isFree ? 1 : 0;
            missed += isFree && !isSeen ? 1 : 0;
        }
        Program.Check("pool sight: from the D, against another grid that is finer", hidden > 80 && open > 200 && wrong <= 6 && missed <= 14 && most <= 26,
            $"{open} open, {hidden} snookered, {missed} not seen (a place between two of the grid), " +
            $"{wrong} seen that the other grid hasn't, at most {most} pieces, the slowest {slowest * 1000.0 / Stopwatch.Frequency:0.00} ms");
    }

    private static void StraightPool()
    {
        PoolRules rules = PoolRules.Usual(PoolGame.Straight);
        TablePlan table = TablePlan.Of(rules.Table);
        double foot = table.FootSpotX, head = table.HeadSpotX;
        var wrong = new List<string>();
        void Try(string name, double ballX, double ballY, double cueX, double cueY, NearRack ball, NearRack cue)
        {
            var match = new PoolReferee(in rules, Side.A);
            match.Standing.Phase = PoolPhase.Shot;
            match.Standing.Left = 0x210;
            var end = new PoolLayout();
            end.Put(9, ballX, ballY);
            end.Put(0, cueX, cueY);
            PoolFacts facts = Look(new AfterLook(), match, PoolCases.FactsOf(new[] { "hit 4", "pot 4 1" }), end);
            if (facts.LastBallAt != ball || facts.CueBallAt != cue)
            {
                wrong.Add($"{name}: {facts.LastBallAt} and {facts.CueBallAt}");
            }
        }
        Try("both away", 0, 0.3, 0, -0.3, NearRack.Free, NearRack.Free);
        Try("the ball on the foot spot, where the new rack is empty", foot - 0.012, 0, 0, -0.3, NearRack.Free, NearRack.Free);
        Try("the ball in the last row", foot + 0.2, 0.1, 0, -0.3, NearRack.InTheRack, NearRack.Free);
        Try("beside the last row", foot + 0.2, 0.18, 0, -0.3, NearRack.Free, NearRack.Free);
        Try("the cue ball in it, the ball behind the line", head - 0.1, 0.2, foot + 0.1, 0, NearRack.BehindTheLine, NearRack.InTheRack);
        Try("the ball on the head spot", head + 0.03, 0.03, foot + 0.1, 0, NearRack.OnHeadSpot, NearRack.InTheRack);
        Try("the cue ball on the head spot", foot + 0.1, 0, head, 0.01, NearRack.InTheRack, NearRack.OnHeadSpot);
        Program.Check("pool sight: where the last ball and the cue ball lie when fourteen new ones come", wrong.Count == 0, string.Join("; ", wrong));
    }

    private static void Costs()
    {
        PoolReferee match = Snooker(0x3FFFFE, 0);
        var look = new AfterLook();
        PoolLayout end = RandomTable(new Random(2), TablePlan.Of(TableSize.Snooker9), Enumerable.Range(1, 20));
        PoolFacts facts = PoolCases.FactsOf(new[] { "hit 21", "pot 21 2", "pot 0 1" });
        long garbage = PoolRefereeTests.Garbage(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                look.Start(match, in facts, end);
                while (!look.Work(40))
                {
                }
            }
        });
        Program.Check("pool sight: no garbage", garbage == 0, garbage + " bytes");
    }
}
