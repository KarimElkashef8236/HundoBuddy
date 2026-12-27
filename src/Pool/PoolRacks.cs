using System;

namespace HundoBuddy.Pool;

/// <summary>
/// The balls at the start of a rack. The PC of whoever is at the table makes it, with chance, and sends the places: a
/// rack is never made twice.
/// </summary>
internal static class PoolRacks
{
    // Metres between two balls of a rack at most. A perfect rack would break in the same way every time, and a looser one
    // breaks badly: with 0.1 mm nine of ten soft breaks didn't drive four balls to a rail.
    private const double Loose = 0.00003;

    /// <summary>All balls of a game on their places, the cue ball where it starts.</summary>
    /// <param name="reds">15, 10 or 6 at snooker.</param>
    public static void Set(PoolGame game, TablePlan table, int reds, Random chance, PoolLayout to)
    {
        to.Clear();
        double spot = table.FootSpotX, gap = Apart(table);
        switch (game)
        {
            case PoolGame.NineBall:
                Diamond(table, chance, to);
                break;
            case PoolGame.TenBall:
                Triangle(Order(chance, 10, (0, 1), (4, 10), Corners(chance, 6, 9, 2, 3)), 10, spot, table, chance, to);
                break;
            case PoolGame.Blackball:
                Triangle(Blackball, 15, spot - 2 * gap * Row, table, chance, to);
                break;
            case PoolGame.Snooker:
                // As close behind the pink as can be without touching it.
                int[] all = Order(chance, reds);
                Triangle(all, reds, spot + 2 * table.Radius + 0.001, table, chance, to);
                for (int i = 0; i < table.ColourSpots.Length; i++)
                {
                    to.Put(PoolBalls.Yellow + i, table.ColourSpots[i].x, table.ColourSpots[i].y);
                }
                break;
            case PoolGame.Straight:
            case PoolGame.Speed:
                Triangle(Order(chance, 15), 15, spot, table, chance, to);
                break;
            default:
                Triangle(EightBall(chance), 15, spot, table, chance, to);
                break;
        }
        to.Put(PoolBalls.Cue, table.CueBallStart.x, table.CueBallStart.y);
    }

    /// <summary>Straight pool goes on with fourteen new balls and an empty place in front. Balls on the table stay.</summary>
    /// <param name="fallen">The balls that come back.</param>
    public static void SetFourteen(TablePlan table, uint fallen, Random chance, PoolLayout to)
    {
        var order = new int[15];
        int count = 1;
        for (int ball = 1; ball <= 15; ball++)
        {
            if (PoolBalls.Has(fallen, ball) && count < 15)
            {
                order[count++] = ball;
            }
        }
        Shuffle(order, 1, count, chance);
        Triangle(order, count, table.FootSpotX, table, chance, to, first: 1);
    }

    // Reds are 1 to 7 and yellows 9 to 15, as they lie in the rules of blackball, from the front, the far side first.
    private static readonly int[] Blackball = { 1, 2, 9, 10, 8, 3, 4, 11, 5, 12, 13, 6, 14, 15, 7 };

    private static readonly double Row = Math.Sqrt(3) / 2;

    private static int[] EightBall(Random chance)
    {
        int solid = 1 + chance.Next(7), stripe = 9 + chance.Next(7);
        return Order(chance, 15, (4, PoolBalls.Eight), Corners(chance, 10, 14, solid, stripe));
    }

    private static (int, int, int, int) Corners(Random chance, int left, int right, int one, int other) =>
        chance.Next(2) == 0 ? (left, one, right, other) : (left, other, right, one);

    private static int[] Order(Random chance, int count, (int At, int Ball) fixedOne, (int, int, int, int) corners) =>
        Order(chance, count, (corners.Item1, corners.Item2), (corners.Item3, corners.Item4), fixedOne);

    private static int[] Order(Random chance, int count, (int At, int Ball) one, (int At, int Ball) two, (int, int, int, int) corners) =>
        Order(chance, count, (corners.Item1, corners.Item2), (corners.Item3, corners.Item4), one, two);

    /// <summary>The balls from 1 on in any order, but some of them on certain places.</summary>
    private static int[] Order(Random chance, int count, params (int At, int Ball)[] known)
    {
        var order = new int[count];
        var rest = new int[count];
        int left = 0;
        for (int ball = 1; ball <= count; ball++)
        {
            if (!Array.Exists(known, one => one.Ball == ball))
            {
                rest[left++] = ball;
            }
        }
        Shuffle(rest, 0, left, chance);
        foreach ((int at, int ball) in known)
        {
            order[at] = ball;
        }
        for (int i = 0; i < count; i++)
        {
            order[i] = order[i] != 0 ? order[i] : rest[--left];
        }
        return order;
    }

    private static void Shuffle(int[] balls, int from, int to, Random chance)
    {
        for (int i = to - 1; i > from; i--)
        {
            int other = from + chance.Next(i - from + 1);
            (balls[i], balls[other]) = (balls[other], balls[i]);
        }
    }

    private static double Apart(TablePlan table) => 2 * table.Radius + 0.5 * Loose;

    private static void Triangle(int[] order, int count, double front, TablePlan table, Random chance, PoolLayout to, int first = 0)
    {
        double gap = Apart(table);
        var rack = new Rack(table, chance);
        for (int row = 0, at = 0; at < count; row++)
        {
            for (int i = 0; i <= row && at < count; i++, at++)
            {
                if (at >= first)
                {
                    rack.Add(order[at], front + row * gap * Row, (0.5 * row - i) * gap);
                }
            }
        }
        rack.Put(to);
    }

    /// <summary>One, two, three, two, one: the 1 in front and the 9 in the middle, which lies on the foot spot.</summary>
    private static void Diamond(TablePlan table, Random chance, PoolLayout to)
    {
        int[] order = Order(chance, 9, (0, 1), (4, 9));
        double gap = Apart(table);
        var rack = new Rack(table, chance);
        for (int row = 0, at = 0; row < 5; row++)
        {
            int wide = row < 3 ? row : 4 - row;
            for (int i = 0; i <= wide; i++, at++)
            {
                rack.Add(order[at], table.FootSpotX + (row - 2) * gap * Row, (0.5 * wide - i) * gap);
            }
        }
        rack.Put(to);
    }

    /// <summary>
    /// Balls that touch, but lie in whole steps of a layout. One step is as wide as the widest gap that is allowed, so
    /// rounding each place by itself doesn't do. The balls are put down one after the other, each on a step near its
    /// place that fits all its neighbours, and when there is none, the one before it is put elsewhere.
    /// </summary>
    private sealed class Rack
    {
        private const int Reach = 2, Wide = 2 * Reach + 1, Places = Wide * Wide;
        private const int Most = 100000; // Places tried. It takes some hundred, seldom a few thousand.

        private readonly double _apart, _near;
        private readonly Random _chance;
        private readonly int[] _balls = new int[15], _x = new int[15], _y = new int[15];
        private readonly double[] _wantX = new double[15], _wantY = new double[15];
        private int _count, _tried;

        public Rack(TablePlan table, Random chance)
        {
            _apart = 2 * table.Radius * PoolLayout.Steps;
            _near = 1.1 * _apart;
            _chance = chance;
        }

        public void Add(int ball, double x, double y)
        {
            _balls[_count] = ball;
            _wantX[_count] = x * PoolLayout.Steps;
            _wantY[_count++] = y * PoolLayout.Steps;
        }

        public void Put(PoolLayout to)
        {
            if (!Lay(0))
            {
                throw new InvalidOperationException("No tight rack was found.");
            }
            for (int i = 0; i < _count; i++)
            {
                to.Put(_balls[i], (double)_x[i] / PoolLayout.Steps, (double)_y[i] / PoolLayout.Steps);
            }
        }

        private bool Lay(int ball)
        {
            if (ball == _count)
            {
                return true;
            }
            // Where the ball before it lies aside, this one has to go along.
            double x = _wantX[ball], y = _wantY[ball];
            if (ball > 0)
            {
                x += _x[ball - 1] - _wantX[ball - 1];
                y += _y[ball - 1] - _wantY[ball - 1];
            }
            int start = _chance.Next(Places), stride = 1 + _chance.Next(Wide - 1) + Wide * _chance.Next(Wide);
            for (int i = 0; i < Places && _tried < Most; i++)
            {
                int place = (start + i * stride) % Places;
                _x[ball] = (int)Math.Floor(x + 0.5) + place % Wide - Reach;
                _y[ball] = (int)Math.Floor(y + 0.5) + place / Wide - Reach;
                _tried++;
                if (Fits(ball) && Lay(ball + 1))
                {
                    return true;
                }
            }
            return false;
        }

        private bool Fits(int ball)
        {
            for (int i = 0; i < ball; i++)
            {
                double x = _wantX[ball] - _wantX[i], y = _wantY[ball] - _wantY[i];
                if (x * x + y * y > _near * _near)
                {
                    continue;
                }
                double dx = _x[ball] - _x[i], dy = _y[ball] - _y[i], gap = Math.Sqrt(dx * dx + dy * dy) - _apart;
                if (gap < 0 || gap > Loose * PoolLayout.Steps)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
