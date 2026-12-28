using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// The cue ball in the bridge hand: the trigger near it takes it, it follows the hand over the cloth, and letting go puts
/// it down. It only goes where the rules allow, so putting it down wrong is no foul.
/// </summary>
internal sealed class BallInHand
{
    // Metres from the palm to the middle of the ball, for the cue ball and for the others of the practice table. The same
    // trigger plants the bridge, and with many balls on the table one of them is always near that hand. So a ball is only
    // meant when the hand is right over it, where no bridge could stand.
    private static double _reach = 0.09, _others = 0.06;
    private static double _comes = 0.15;                    // Seconds until the ball is under the palm.
    private static double _air = 0.0005, _inside = 0.0001;  // To other balls, and to every border: places are rounded when they are sent.
    private static double _lies = 0.03;                     // So near to where it lay it goes back there, if it may stay.
    private static double _longestLost = 0.5;               // Seconds without the hand. Then it is put down.
    private const int MostRings = PoolBalls.Most + 6;

    // The circles that the middle of the ball must stay out of. Only one player uses this, on one thread.
    private static readonly double[] RingX = new double[MostRings], RingY = new double[MostRings], RingR = new double[MostRings];
    private static int _rings;

    private bool _wasHeld = true;
    private int _ball = -1;
    private double _offX, _offY, _since, _lost, _x, _y;

    /// <summary>It is held right now, so the trigger doesn't plant a bridge.</summary>
    public bool IsHeld => _ball >= 0;

    /// <summary>
    /// One picture. True in the one in which it is put down. Until then the layout has to keep the place where it lay:
    /// a ball that may stay goes back there.
    /// </summary>
    /// <param name="ball">The cue ball. On the practice table any ball near the hand.</param>
    /// <param name="at">Where it is drawn.</param>
    public bool Step(in CueInput input, CueScene scene, CueBallHand hand, bool isPractice, out int ball, out V3 at)
    {
        bool isPulled = input.IsPlantHeld && !_wasHeld, isUseful = input.IsBridgeSeen && !double.IsNaN(input.Bridge.x + input.Bridge.y + input.Bridge.z);
        _wasHeld = input.IsPlantHeld || (_wasHeld && !input.IsBridgeSeen);
        ball = _ball;
        at = default;
        if (_ball < 0)
        {
            if (!isPulled || !isUseful || !input.IsReady || !TryTake(input.Bridge, scene, hand, isPractice, out _ball))
            {
                return false;
            }
            ball = _ball;
            _x = scene.Layout.XOf(ball);
            _y = scene.Layout.YOf(ball);
            _offX = _x - input.Bridge.x;
            _offY = _y - input.Bridge.y;
            _since = _lost = 0;
        }
        else if (!PoolBalls.Has(scene.Layout.On, _ball) || (hand == CueBallHand.No && !isPractice))
        {
            Drop(); // The rules or the friend have taken it away in the meantime.
            ball = -1;
            return false;
        }
        _since += input.Seconds;
        _lost = isUseful ? 0 : _lost + input.Seconds;
        if (isUseful)
        {
            double left = Math.Max(0, 1 - _since / _comes);
            left *= left;
            _x = input.Bridge.x + left * _offX;
            _y = input.Bridge.y + left * _offY;
            Allowed(scene, isPractice ? CueBallHand.Anywhere : hand, _ball, ref _x, ref _y);
        }
        at = new V3(_x, _y, scene.Table.Radius);
        if (input.IsReady && ((isUseful && input.IsPlantHeld) || (!isUseful && _lost < _longestLost)))
        {
            return false;
        }
        _ball = -1;
        return true;
    }

    private static bool TryTake(V3 palm, CueScene scene, CueBallHand hand, bool isPractice, out int ball)
    {
        double nearest = double.MaxValue;
        ball = -1;
        for (int i = 0; i < PoolBalls.Most; i++)
        {
            double away = (new V3(scene.Layout.XOf(i), scene.Layout.YOf(i), scene.Table.Radius) - palm).Len;
            if (PoolBalls.Has(scene.Layout.On, i) && (isPractice || (i == PoolBalls.Cue && hand != CueBallHand.No)) && away < nearest
                && away < (i == PoolBalls.Cue ? _reach : _others))
            {
                nearest = away;
                ball = i;
            }
        }
        return ball >= 0;
    }

    /// <summary>A trigger that is still pulled takes no other ball. It may even be the other hand's by now.</summary>
    public void Drop()
    {
        _ball = -1;
        _wasHeld = true;
    }

    // ---------- Where it may lie ----------

    /// <summary>The nearest place that the rules allow, with half a millimetre of air to every other ball.</summary>
    public static void Allowed(CueScene scene, CueBallHand hand, int ball, ref double x, ref double y)
    {
        TablePlan table = scene.Table;
        PoolLayout layout = scene.Layout;
        double lay = Away(x - layout.XOf(ball), y - layout.YOf(ball));
        if (hand == CueBallHand.No || (hand == CueBallHand.Optional && lay < _lies && PoolBalls.Has(layout.On, ball)))
        {
            x = layout.XOf(ball);
            y = layout.YOf(ball);
            return;
        }
        var area = new Area(table, ball == PoolBalls.Cue && hand != CueBallHand.Anywhere);
        _rings = 0;
        for (int i = 0; i < PoolBalls.Most; i++)
        {
            if (i != ball && PoolBalls.Has(layout.On, i))
            {
                Ring(layout.XOf(i), layout.YOf(i), 2 * table.Radius + _air + _inside);
            }
        }
        foreach (PocketPlan pocket in table.Pockets)
        {
            Ring(pocket.DropX, pocket.DropY, pocket.DropRadius + _inside); // There it would fall.
        }
        x = double.IsNaN(x) ? 0 : x;
        y = double.IsNaN(y) ? 0 : y;
        double toX = x, toY = y, least = double.MaxValue;
        area.Nearest(ref x, ref y);
        if (IsFree(x, y, area))
        {
            return;
        }
        // The nearest free place is on the edge of one circle, or where two edges meet: of circles, or of one and the border.
        double bestX = table.CueBallStart.x, bestY = table.CueBallStart.y;
        for (int i = 0; i < _rings; i++)
        {
            double dx = toX - RingX[i], dy = toY - RingY[i], away = Away(dx, dy);
            Try(RingX[i] + (away > 1e-9 ? dx / away : 1) * RingR[i], RingY[i] + (away > 1e-9 ? dy / away : 0) * RingR[i], area);
            for (int k = 0; k < i; k++)
            {
                Cross(RingX[i], RingY[i], RingR[i], RingX[k], RingY[k], RingR[k], area);
            }
            if (area.Bend > 0)
            {
                Cross(RingX[i], RingY[i], RingR[i], area.MiddleX, 0, area.Bend, area);
            }
            Upright(i, area.Left, area);
            Upright(i, area.Right, area);
            Level(i, area.Top, area);
            Level(i, -area.Top, area);
        }
        double corner = area.Bend > 0 ? area.Corner : area.Top;
        for (int i = 0; i < 4; i++)
        {
            Try(i < 2 ? area.Left : area.Right, i % 2 == 0 ? corner : -corner, area);
        }
        x = bestX;
        y = bestY;

        void Try(double atX, double atY, in Area inside)
        {
            double away = Away(atX - toX, atY - toY);
            if (away < least && IsFree(atX, atY, inside))
            {
                (bestX, bestY, least) = (atX, atY, away);
            }
        }

        void Cross(double aX, double aY, double a, double bX, double bY, double b, in Area inside)
        {
            double dx = bX - aX, dy = bY - aY, away = Away(dx, dy);
            if (away < 1e-9 || away > a + b || away < Math.Abs(a - b))
            {
                return;
            }
            double along = (away * away + a * a - b * b) / (2 * away), aside = Math.Sqrt(Math.Max(0, a * a - along * along));
            dx /= away;
            dy /= away;
            Try(aX + along * dx - aside * dy, aY + along * dy + aside * dx, inside);
            Try(aX + along * dx + aside * dy, aY + along * dy - aside * dx, inside);
        }

        void Upright(int ring, double atX, in Area inside)
        {
            double off = atX - RingX[ring], square = RingR[ring] * RingR[ring] - off * off;
            if (square >= 0)
            {
                Try(atX, RingY[ring] + Math.Sqrt(square), inside);
                Try(atX, RingY[ring] - Math.Sqrt(square), inside);
            }
        }

        void Level(int ring, double atY, in Area inside)
        {
            double off = atY - RingY[ring], square = RingR[ring] * RingR[ring] - off * off;
            if (square >= 0)
            {
                Try(RingX[ring] + Math.Sqrt(square), atY, inside);
                Try(RingX[ring] - Math.Sqrt(square), atY, inside);
            }
        }
    }

    private static void Ring(double x, double y, double radius)
    {
        if (_rings < MostRings)
        {
            (RingX[_rings], RingY[_rings], RingR[_rings]) = (x, y, radius);
            _rings++;
        }
    }

    private static bool IsFree(double x, double y, in Area area)
    {
        const double fuzz = 1e-9;
        for (int i = 0; i < _rings; i++)
        {
            if (Away(x - RingX[i], y - RingY[i]) < RingR[i] - fuzz)
            {
                return false;
            }
        }
        return area.Has(x, y, fuzz);
    }

    private static double Away(double x, double y) => Math.Sqrt(x * x + y * y);

    /// <summary>Between the cushions, or behind the line, or in the D.</summary>
    private readonly struct Area
    {
        public readonly double Left, Right, Top, MiddleX;
        /// <summary>The radius of the D, or 0.</summary>
        public readonly double Bend;

        public Area(TablePlan table, bool isBehindLine)
        {
            Right = 0.5 * table.Length - table.Radius - _inside;
            Top = 0.5 * table.Width - table.Radius - _inside;
            Left = -Right;
            MiddleX = table.LineX;
            Bend = isBehindLine && table.DRadius > 0 ? table.DRadius - _inside : 0;
            Right = isBehindLine ? table.LineX - _inside : Right;
        }

        /// <summary>How far from the middle the D meets its line, which is a breath behind the middle of the circle.</summary>
        public double Corner => Math.Sqrt(Math.Max(0, Bend * Bend - (Right - MiddleX) * (Right - MiddleX)));

        public bool Has(double x, double y, double fuzz) => x >= Left - fuzz && x <= Right + fuzz && Math.Abs(y) <= Top + fuzz
            && (Bend <= 0 || Away(x - MiddleX, y) <= Bend + fuzz);

        public void Nearest(ref double x, ref double y)
        {
            if (Bend <= 0)
            {
                x = Math.Max(Left, Math.Min(Right, x));
                y = Math.Max(-Top, Math.Min(Top, y));
                return;
            }
            double away = Away(x - MiddleX, y);
            double share = away > Bend ? Bend / away : 1;
            if (x <= Right)
            {
                x = MiddleX + (x - MiddleX) * share;
                y *= share;
                x = Math.Min(x, Right);
                return;
            }
            x = Right;
            y = Math.Max(-Corner, Math.Min(Corner, y));
        }
    }
}
