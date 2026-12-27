using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// "Line up": which ball it is about, and where you stand for it. The way to the table is pressing one button, also for
/// somebody in a chair.
/// </summary>
internal sealed class LineUp
{
    private static double _look = 0.9781;             // The cosine of 12 degrees.
    private static double _again = 3.0;               // Seconds.
    private static double _behind = 0.75, _least = 0.45;
    private static double _roomX = 2.90, _roomHead = 2.00, _roomFoot = 1.75; // The hall round the middle of the table: x, -y and y.
    private const int Ways = 32;                      // To each side of the ball's middle.

    private uint _shown;
    private int _last = -1;
    private double _at = double.NegativeInfinity;

    /// <summary>
    /// The ball that you look at if it is legal and can be hit, else the nearest one that can. Again within three
    /// seconds: the next one, for which you turn the least. -1 when none can be hit: then it is the way you look.
    /// </summary>
    public int Choose(CueScene scene, uint on, V3 eyes, V3 look, double now)
    {
        bool isAgain = now - _at <= _again && _last >= 0;
        _at = now;
        _shown = isAgain ? _shown : 0;
        CueBall(scene, out double fromX, out double fromY);
        uint can = 0;
        for (int i = 1; i < PoolBalls.Most; i++)
        {
            can |= PoolBalls.Has(on & scene.Layout.On, i) && TryWay(scene, i, out _, out _) ? PoolBalls.Bit(i) : 0;
        }
        if ((can & ~_shown) == 0)
        {
            // Once round. It begins again, but not with the one that he has right now.
            _shown = _last >= 0 && (can & ~PoolBalls.Bit(_last)) != 0 && isAgain ? PoolBalls.Bit(_last) : 0;
        }
        int seen = -1, nearest = -1;
        double most = _look, least = double.MaxValue, lastX = 0, lastY = 0;
        if (isAgain)
        {
            lastX = scene.Layout.XOf(_last) - fromX;
            lastY = scene.Layout.YOf(_last) - fromY;
        }
        for (int i = 1; i < PoolBalls.Most; i++)
        {
            if (!PoolBalls.Has(can & ~_shown, i))
            {
                continue;
            }
            double x = scene.Layout.XOf(i), y = scene.Layout.YOf(i), away = (x - fromX) * (x - fromX) + (y - fromY) * (y - fromY);
            V3 to = new V3(x, y, scene.Table.Radius) - eyes;
            double near = V3.Dot(to, look) / Math.Max(1e-6, to.Len * look.Len);
            if (isAgain)
            {
                // By now you look along the last line, so the look says nothing any more. This is 0 for the same way and 2 for the way back.
                away = 1 - ((x - fromX) * lastX + (y - fromY) * lastY) / Math.Max(1e-9, Math.Sqrt(away * (lastX * lastX + lastY * lastY)));
            }
            else if (near > most)
            {
                (seen, most) = (i, near);
            }
            if (away < least)
            {
                (nearest, least) = (i, away);
            }
        }
        _last = seen >= 0 ? seen : nearest;
        _shown |= _last >= 0 ? PoolBalls.Bit(_last) : 0;
        return _last;
    }

    /// <summary>The place for your eyes over the cloth, 0.75 m behind the cue ball, and the way you look there.</summary>
    /// <param name="ball">From <see cref="Choose"/>.</param>
    public static void Stand(CueScene scene, int ball, V3 look, out double x, out double y, out V3 ahead)
    {
        CueBall(scene, out double fromX, out double fromY);
        ahead = default;
        if (ball < 0 || !TryWay(scene, ball, out ahead.x, out ahead.y))
        {
            // Along the look over the cloth. Straight down that is no way, and then it is the middle of the table.
            ahead = new V3(look.x, look.y, 0);
            ahead = ahead.Len > 0.1 * look.Len ? ahead : new V3(-fromX, -fromY, 0);
            ahead = ahead.Len > 1e-6 ? ahead * (1 / ahead.Len) : new V3(1, 0, 0);
        }
        double away = Math.Min(_behind, Math.Min(Until(fromX, -ahead.x, _roomX, _roomX), Until(fromY, -ahead.y, _roomFoot, _roomHead)));
        away = Math.Max(_least, away);
        x = fromX - away * ahead.x;
        y = fromY - away * ahead.y;
    }

    public void Restart()
    {
        _shown = 0;
        _last = -1;
        _at = double.NegativeInfinity;
    }

    private static double Until(double from, double way, double up, double down) =>
        way > 1e-9 ? (up - from) / way : way < -1e-9 ? (-down - from) / way : double.MaxValue;

    private static void CueBall(CueScene scene, out double x, out double y)
    {
        bool isThere = PoolBalls.Has(scene.Layout.On, PoolBalls.Cue);
        x = isThere ? scene.Layout.XOf(PoolBalls.Cue) : scene.Table.CueBallStart.x;
        y = isThere ? scene.Layout.YOf(PoolBalls.Cue) : scene.Table.CueBallStart.y;
    }

    /// <summary>
    /// A straight way of the cue ball to a ball, past all others: the one that meets it as full as it goes.
    /// </summary>
    /// <returns>False when none of them gets there.</returns>
    internal static bool TryWay(CueScene scene, int ball, out double x, out double y)
    {
        CueBall(scene, out double fromX, out double fromY);
        double dx = scene.Layout.XOf(ball) - fromX, dy = scene.Layout.YOf(ball) - fromY, away = Math.Sqrt(dx * dx + dy * dy);
        x = 1;
        y = 0;
        if (away < 1e-6)
        {
            return false;
        }
        dx /= away;
        dy /= away;
        // The thinnest cut that is still a hit, and not only a breath at the edge.
        double widest = Math.Min(0.999, 1.98 * scene.Table.Radius / away);
        for (int i = 0; i <= 2 * Ways; i++)
        {
            double aside = widest * ((i + 1) / 2) / Ways * (i % 2 == 0 ? 1 : -1), along = Math.Sqrt(1 - aside * aside);
            x = along * dx - aside * dy;
            y = along * dy + aside * dx;
            PoolAids.First(scene.Table, scene.Layout, fromX, fromY, x, y, out int first);
            if (first == ball)
            {
                return true;
            }
        }
        return false;
    }
}
