using System;
using HundoBuddy.Pool;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>The sizes of the tables, the racks, and the balls as whole numbers.</summary>
internal static class PoolTableTests
{
    public static void Run()
    {
        Sizes();
        Racks();
        Layouts();
        Books();
    }

    private static void Sizes()
    {
        string wrong = "";
        foreach (TableSize size in Enum.GetValues(typeof(TableSize)))
        {
            TablePlan plan = TablePlan.Of(size);
            foreach (ClothSpeed cloth in Enum.GetValues(typeof(ClothSpeed)))
            {
                TableBody body = TableBodies.Of(size, cloth);
                bool fits = plan.Kind == size && Near(plan.Length, body.L) && Near(plan.Width, body.W) && Near(plan.Radius, body.R) && Near(plan.RailTop, body.top)
                    && plan.Pockets.Length == body.Holes.Length && plan.OuterLength > plan.Length && plan.OuterWidth > plan.Width;
                for (int i = 0; i < plan.Pockets.Length && fits; i++)
                {
                    PocketPlan pocket = plan.Pockets[i];
                    double[] hole = body.Holes[i]; // cx cy r lip lx ly lr ox oy
                    fits = Near(pocket.DropX, hole[4]) && Near(pocket.DropY, hole[5]) && Near(pocket.DropRadius, hole[6]) && Near(pocket.AxisX, hole[7])
                        && Near(pocket.AxisY, hole[8]) && Math.Abs(pocket.MouthX) <= plan.Length / 2 && Math.Abs(pocket.MouthY) <= plan.Width / 2;
                }
                wrong += fits ? "" : $" {size} {cloth}";
            }
        }
        Check("pool: every table is as large in the picture as in the physics", wrong.Length == 0, wrong);
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < 2e-6;

    private static void Racks()
    {
        var chance = new Random(3);
        var layout = new PoolLayout();
        string wrong = "";
        for (int i = 0; i < 300; i++)
        {
            var game = (PoolGame)(i % 8);
            int reds = i % 3 == 0 ? 15 : i % 3 == 1 ? 10 : 6;
            TablePlan table = TablePlan.Of(TablePlan.Usual(game));
            PoolRacks.Set(game, table, reds, chance, layout);
            int balls = game switch { PoolGame.NineBall => 9, PoolGame.TenBall => 10, PoolGame.Snooker => reds + 6, _ => 15 };
            bool isGood = PoolBalls.Count(layout.On) == balls + 1 && Closest(layout) > 2 * table.Radius - 0.00005;
            isGood &= game != PoolGame.EightBall || Is(layout, PoolBalls.Eight, table.FootSpotX + 2 * Row(table), 0);
            isGood &= game != PoolGame.NineBall || (Is(layout, 9, table.FootSpotX, 0) && Is(layout, 1, table.FootSpotX - 2 * Row(table), 0));
            isGood &= game != PoolGame.TenBall || (Is(layout, 1, table.FootSpotX, 0) && Is(layout, 10, table.FootSpotX + 2 * Row(table), 0));
            isGood &= game != PoolGame.Blackball || Is(layout, PoolBalls.Eight, table.FootSpotX, 0);
            isGood &= game != PoolGame.Snooker || Is(layout, PoolBalls.Black, table.ColourSpots[5].x, 0);
            wrong += isGood ? "" : $" {game} {reds}";
        }
        Check("pool: every rack has its balls in their places, and none in another", wrong.Length == 0, wrong);

        PoolRacks.Set(PoolGame.Straight, TablePlan.Of(TableSize.Pool9), 15, chance, layout);
        for (int ball = 1; ball <= 15; ball++)
        {
            if (ball != 6)
            {
                layout.Take(ball);
            }
        }
        layout.Put(6, 0.1, 0.1);
        PoolRacks.SetFourteen(TablePlan.Of(TableSize.Pool9), PoolBalls.Reds & ~PoolBalls.Bit(6), chance, layout);
        bool isFrontFree = layout.Nearest(TablePlan.Of(TableSize.Pool9).FootSpotX, 0, 0, out _) > 0.05;
        Check("pool: fourteen new balls leave the front place empty", PoolBalls.Count(layout.On) == 16 && isFrontFree && Closest(layout) > 0.0571);
    }

    private static double Row(TablePlan table) => 2 * table.Radius * Math.Sqrt(0.75);

    private static bool Is(PoolLayout layout, int ball, double x, double y) =>
        PoolBalls.Has(layout.On, ball) && Math.Abs(layout.XOf(ball) - x) < 0.0004 && Math.Abs(layout.YOf(ball) - y) < 0.0004;

    private static double Closest(PoolLayout layout)
    {
        double closest = double.MaxValue;
        for (int ball = 0; ball < PoolBalls.Most; ball++)
        {
            if (PoolBalls.Has(layout.On, ball))
            {
                closest = Math.Min(closest, layout.Nearest(layout.XOf(ball), layout.YOf(ball), PoolBalls.Bit(ball), out _));
            }
        }
        return closest;
    }

    private static void Layouts()
    {
        PoolLayout one = new(), other = new();
        one.Put(3, 1.234567, -0.4567);
        other.Put(3, one.XOf(3), one.YOf(3));
        bool isSame = one.Check() == other.Check() && Math.Abs(one.XOf(3) - 1.234567) < 0.000016;
        other.X[3]++;
        Check("pool: a ball that lies one step elsewhere is noticed", isSame && one.Check() != other.Check());
        one.Put(4, 99, double.NaN);
        Check("pool: a place outside of all tables is cut off", one.XOf(4) < 2.01 && Math.Abs(one.YOf(4)) <= 1);
    }

    private static void Books()
    {
        var chance = new Random(2);
        BitBook to = new(), from = new();
        int good = 0, caught = 0;
        for (int i = 0; i < 300; i++)
        {
            var values = new ulong[1 + chance.Next(60)];
            to.Clear();
            for (int k = 0; k < values.Length; k++)
            {
                values[k] = (ulong)chance.Next(1 << 20);
                to.Put(values[k], 20 + k % 13);
            }
            string text = to.ToText();
            bool isGood = from.TryFrom(text);
            for (int k = 0; k < values.Length; k++)
            {
                isGood &= from.TakeLong(20 + k % 13) == values[k];
            }
            good += isGood && !from.IsPastEnd && from.At == from.Length ? 1 : 0;
            char[] letters = text.ToCharArray();
            int at = chance.Next(Math.Max(1, letters.Length - 4));
            letters[at] = letters[at] == 'A' ? 'B' : 'A';
            caught += from.TryFrom(new string(letters)) ? 0 : 1;
        }
        Check("pool: bits go through text and back", good == 300, $"{good}");
        Check("pool: a wrong letter is noticed", caught >= 298 && !from.TryFrom("no") && !from.TryFrom(null) && !from.TryFrom("###"), $"{caught} of 300");
    }
}
