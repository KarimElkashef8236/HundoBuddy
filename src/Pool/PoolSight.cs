using System;

namespace HundoBuddy.Pool;

/// <summary>
/// How well a ball that is on can be hit: 0 not at all, 1 a part of it, 2 full, 3 past both of its edges, which means
/// "not snookered". Straight ways only (rules.md 4.3). And where a ball goes whose spot is taken (4.4).
/// </summary>
internal static class PoolSight
{
    /// <summary>
    /// Metres of air at which two balls still count as touching. A layout rounds each of them by half a step of 0.03 mm,
    /// so balls that touch can seem to lie this far apart.
    /// </summary>
    internal const double Touching = 0.00006;

    /// <summary>
    /// Metres of air that are left when a ball is put back: at pool just enough that the two don't start in contact, at
    /// snooker, where it must never touch, enough to be sure.
    /// </summary>
    internal const double PoolAir = 0.0001, SnookerAir = 0.0005;

    private const double Tiny = 1e-9;
    private const int WaysBeside = 60; // To each side of the middle of a ball.

    /// <summary>From one place of the cue ball. Costs at most 120 ways past every ball.</summary>
    /// <param name="on">One bit for each ball that may be hit first.</param>
    public static int From(double x, double y, PoolLayout layout, uint on, double radius)
    {
        on &= layout.On & ~1u;
        int best = 0;
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            if (!PoolBalls.Has(on, ball))
            {
                continue;
            }
            var ways = new Ways(x, y, layout, on, ball, radius);
            if (ways.AreEdgesFree)
            {
                return 3;
            }
            if (best < 2)
            {
                best = ways.IsFree(0) ? 2 : best == 1 || ways.IsAnyFree() ? 1 : 0;
            }
        }
        return best;
    }

    /// <summary>The same without the ways between the edges and the middle: only a 3 is sure, and it is quick.</summary>
    internal static int Quick(double x, double y, PoolLayout layout, uint on, double radius)
    {
        on &= layout.On & ~1u;
        int best = 0;
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            if (!PoolBalls.Has(on, ball))
            {
                continue;
            }
            var ways = new Ways(x, y, layout, on, ball, radius);
            bool isLeft = ways.IsFree(1), isRight = ways.IsFree(-1);
            if (isLeft && isRight)
            {
                return 3;
            }
            best = best == 2 || ways.IsFree(0) ? 2 : best == 1 || isLeft || isRight ? 1 : 0;
        }
        return best;
    }

    /// <summary>
    /// For <see cref="PoolFacts.SightBefore"/>, which whoever strikes writes into <see cref="ShotLog.Before"/>: how well
    /// he can hit a ball that is on, with the cue ball where he has put it.
    /// </summary>
    public static byte AtStrike(in PoolSituation now, PoolLayout layout, TablePlan table) =>
        (byte)From(layout.XOf(PoolBalls.Cue), layout.YOf(PoolBalls.Cue), layout, now.On, table.Radius);

    /// <summary>Balls that touch the cue ball, one bit each.</summary>
    public static uint TouchingCueBall(PoolLayout layout, double radius)
    {
        uint touching = 0;
        double x = layout.XOf(PoolBalls.Cue), y = layout.YOf(PoolBalls.Cue), near = 2 * radius + Touching;
        for (int ball = 1; ball < PoolBalls.Most && PoolBalls.Has(layout.On, PoolBalls.Cue); ball++)
        {
            double dx = layout.XOf(ball) - x, dy = layout.YOf(ball) - y;
            touching |= PoolBalls.Has(layout.On, ball) && dx * dx + dy * dy < near * near ? PoolBalls.Bit(ball) : 0;
        }
        return touching;
    }

    /// <summary>
    /// The one ball that hides the balls on. When several stand in the way of a ball, the nearest to the cue ball is the
    /// one that counts. 0 when nothing is hidden, or when different balls hide different ones.
    /// </summary>
    internal static int Hider(PoolLayout layout, uint on, double radius)
    {
        on &= layout.On & ~1u;
        int hider = 0;
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            if (!PoolBalls.Has(on, ball))
            {
                continue;
            }
            int before = new Ways(layout.XOf(PoolBalls.Cue), layout.YOf(PoolBalls.Cue), layout, on, ball, radius).NearestInTheWay();
            if (before == 0 || (hider != 0 && before != hider))
            {
                return 0;
            }
            hider = before;
        }
        return hider;
    }

    /// <summary>
    /// A place on the long middle line, as near to the spot as it goes, towards the foot cushion if there is room.
    /// </summary>
    /// <param name="gap">Metres of air to the next ball.</param>
    public static double SpotPlace(double spotX, PoolLayout layout, int ball, TablePlan table, double gap) =>
        SpotPlace(spotX, 0, layout, ball, table, gap);

    /// <param name="y">Of a line beside the middle one: the yellow and the green have their own.</param>
    internal static double SpotPlace(double spotX, double y, PoolLayout layout, int ball, TablePlan table, double gap)
    {
        double near = 2 * table.Radius + gap, top = 0.5 * table.Length - table.Radius, up = double.MaxValue, down = double.MinValue;
        if (IsRoom(spotX, y, layout, ball, near))
        {
            return spotX;
        }
        // The nearest place is one where it just clears another ball.
        for (int other = 0; other < PoolBalls.Most; other++)
        {
            double dy = layout.YOf(other) - y;
            if (other == ball || !PoolBalls.Has(layout.On, other) || Math.Abs(dy) >= near)
            {
                continue;
            }
            double beside = Math.Sqrt(near * near - dy * dy), x = layout.XOf(other);
            if (x + beside >= spotX && x + beside <= top && x + beside < up && IsRoom(x + beside, y, layout, ball, near))
            {
                up = x + beside;
            }
            if (x - beside < spotX && x - beside >= -top && x - beside > down && IsRoom(x - beside, y, layout, ball, near))
            {
                down = x - beside;
            }
            if (x - beside >= spotX && x - beside <= top && x - beside < up && IsRoom(x - beside, y, layout, ball, near))
            {
                up = x - beside;
            }
            if (x + beside < spotX && x + beside >= -top && x + beside > down && IsRoom(x + beside, y, layout, ball, near))
            {
                down = x + beside;
            }
        }
        return up < double.MaxValue ? up : down > double.MinValue ? down : spotX;
    }

    private static bool IsRoom(double x, double y, PoolLayout layout, int ball, double near) =>
        layout.Nearest(x, y, PoolBalls.Bit(ball), out _) >= near - Tiny;

    /// <summary>All straight ways from the cue ball to one ball, and what stands in them.</summary>
    private readonly struct Ways
    {
        private readonly PoolLayout _layout;
        private readonly double _x, _y, _alongX, _alongY, _far, _width, _half, _sine, _cosine;
        /// <summary>Balls that may be in one of the ways. Balls that are on hide nothing.</summary>
        private readonly uint _others;
        private readonly bool _isTouching;

        public Ways(double x, double y, PoolLayout layout, uint on, int ball, double radius)
        {
            _layout = layout;
            _x = x;
            _y = y;
            _width = 2 * radius;
            double dx = layout.XOf(ball) - x, dy = layout.YOf(ball) - y;
            _far = Math.Sqrt(dx * dx + dy * dy);
            _isTouching = _far <= _width + Touching;
            _alongX = dx / _far;
            _alongY = dy / _far;
            _sine = _isTouching ? 1 : _width / _far;
            _cosine = Math.Sqrt(1 - _sine * _sine);
            _half = Math.Asin(_sine);
            _others = 0;
            for (int other = 1; other < PoolBalls.Most && !_isTouching; other++)
            {
                if (!PoolBalls.Has(layout.On & ~on, other))
                {
                    continue;
                }
                double ox = layout.XOf(other) - x, oy = layout.YOf(other) - y, along = ox * _alongX + oy * _alongY, side = Math.Abs(oy * _alongX - ox * _alongY);
                bool isNear = along > -_width && ox * ox + oy * oy < (_far + _width) * (_far + _width) && side * _cosine - along * _sine < _width;
                _others |= isNear ? PoolBalls.Bit(other) : 0;
            }
        }

        public bool AreEdgesFree => IsFree(1) && IsFree(-1);

        /// <param name="share">0 the middle of the ball, 1 and -1 its edges.</param>
        public bool IsFree(double share)
        {
            if (_others == 0)
            {
                return true;
            }
            Turn(share, out double wayX, out double wayY, out double reach);
            for (int other = 1; other < PoolBalls.Most; other++)
            {
                if (PoolBalls.Has(_others, other) && IsInTheWay(other, wayX, wayY, reach))
                {
                    return false;
                }
            }
            return true;
        }

        public bool IsAnyFree()
        {
            for (int way = 1; way < WaysBeside; way++)
            {
                double share = (double)way / WaysBeside;
                if (IsFree(share) || IsFree(-share))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Of all that hide an edge the nearest to the cue ball, or 0. Whatever hides the middle hides an edge, too.</summary>
        public int NearestInTheWay()
        {
            int nearest = 0;
            double least = double.MaxValue;
            for (int edge = -1; edge <= 1 && _others != 0; edge += 2)
            {
                Turn(edge, out double wayX, out double wayY, out double reach);
                for (int other = 1; other < PoolBalls.Most; other++)
                {
                    double dx = _layout.XOf(other) - _x, dy = _layout.YOf(other) - _y, square = dx * dx + dy * dy;
                    if (PoolBalls.Has(_others, other) && square < least && IsInTheWay(other, wayX, wayY, reach))
                    {
                        least = square;
                        nearest = other;
                    }
                }
            }
            return nearest;
        }

        /// <param name="reach">How far the cue ball rolls until it meets the ball there.</param>
        private void Turn(double share, out double wayX, out double wayY, out double reach)
        {
            double angle = _half * share * 0.9999, sine = Math.Sin(angle), cosine = Math.Cos(angle), aside = _far * sine;
            wayX = _alongX * cosine - _alongY * sine;
            wayY = _alongY * cosine + _alongX * sine;
            reach = _far * cosine - Math.Sqrt(Math.Max(0, _width * _width - aside * aside));
        }

        private bool IsInTheWay(int other, double wayX, double wayY, double reach)
        {
            double dx = _layout.XOf(other) - _x, dy = _layout.YOf(other) - _y, along = dx * wayX + dy * wayY, side = Math.Abs(dx * wayY - dy * wayX);
            return side < _width - Tiny && along > 0 && along - Math.Sqrt(_width * _width - side * side) < reach - Tiny;
        }
    }
}
