using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// Works backwards: which speed brings a ball to a place on the table, and which stroke gives it that speed. For the
/// computer player and the ball machine. Only the one who strikes works this out, so it may use sines.
/// </summary>
internal static class Aim
{
    private const double Close = 0.002;  // Metres from the goal that are good enough.
    private const int Tries = 25;

    /// <summary>
    /// Speed for a ball from p that first comes down at (goalX, goalY), with this upward speed and spin. The net isn't
    /// looked at: ask <see cref="Flight.CardOf(in Launch, out V3)"/> whether the ball really lands.
    /// </summary>
    public static bool Solve(V3 p, V3 spin, double upward, double goalX, double goalY, out V3 speed)
    {
        // Start as if only gravity pulled, a bit faster because of the air. Then Newton on the speeds forward and sideways.
        double drop = upward * upward + 2.0 * Ball.G * Math.Max(0.0, p.z - Ball.R);
        double time = Math.Max(0.1, (upward + Math.Sqrt(drop)) / Ball.G);
        speed = new V3((goalX - p.x) / time * 1.15, (goalY - p.y) / time * 1.15, upward);
        const double E = 0.02;
        for (int i = 0; i < Tries; i++)
        {
            if (!ComesDown(p, speed, spin, out V3 at))
            {
                speed = new V3(speed.x * 0.8, speed.y * 0.8, upward);
                continue;
            }
            double ex = goalX - at.x, ey = goalY - at.y;
            if (Math.Abs(ex) + Math.Abs(ey) < Close)
            {
                return true;
            }
            if (!ComesDown(p, new V3(speed.x + E, speed.y, upward), spin, out V3 b) || !ComesDown(p, new V3(speed.x, speed.y + E, upward), spin, out V3 c))
            {
                return false;
            }
            double xx = (b.x - at.x) / E, xy = (c.x - at.x) / E, yx = (b.y - at.y) / E, yy = (c.y - at.y) / E;
            double det = xx * yy - xy * yx;
            if (Math.Abs(det) < 1e-9)
            {
                return false;
            }
            double dx = (yy * ex - xy * ey) / det, dy = (xx * ey - yx * ex) / det;
            double share = Math.Min(1.0, 3.0 / (Math.Abs(dx) + Math.Abs(dy) + 1e-9));
            speed = new V3(speed.x + share * dx, speed.y + share * dy, upward);
        }
        return false;
    }

    // Where the ball first comes down on the table's plane, as if the table had no end. A goal near the rim is then
    // reached from outside it, too.
    private static bool ComesDown(V3 p, V3 v, V3 w, out V3 place)
    {
        for (int k = 0; k < 625 && p.z > -1.0; k++)
        {
            if (Ball.Advance(ref p, ref v, ref w, Flight.Step, out _, out place))
            {
                return true;
            }
        }
        place = p;
        return false;
    }

    // ---------- The bat ----------

    private const int Unknowns = 5;               // Two angles of the face, three of the blade's speed.
    private const double SpinShare = 0.02;        // So much counts a rad/s of wrong spin against a m/s of wrong speed.
    private const double GoodEnough = 0.02, StillFine = 0.5;

    // Kept, so that nothing is allocated. The game works all of this out on one thread; each thread of a test has its own.
    [ThreadStatic] private static double[] _x, _try, _off, _offTry, _step;
    [ThreadStatic] private static double[,] _slopes, _sums;

    /// <summary>Face and speed of the bat that turn a ball of speed v and spin w into about the wanted one.</summary>
    /// <param name="top">Wanted spin about the table's y axis, rad/s: topspin for a ball that flies towards x > 0.</param>
    /// <param name="side">Wanted spin about the upright axis, rad/s.</param>
    /// <param name="normal">Out of the side that strikes.</param>
    public static bool BatFor(Bat bat, V3 v, V3 w, V3 wanted, double top, double side, out V3 normal, out V3 bladeSpeed)
    {
        _x ??= new double[Unknowns];
        _try ??= new double[Unknowns];
        _off ??= new double[Unknowns];
        _offTry ??= new double[Unknowns];
        _step ??= new double[Unknowns];
        _slopes ??= new double[Unknowns, Unknowns];
        _sums ??= new double[Unknowns, Unknowns + 1];

        // Start with a plain push along the change of speed.
        V3 change = wanted - v;
        double size = change.Len;
        if (!(size > 1e-6))
        {
            normal = new V3(wanted.x < 0.0 ? -1.0 : 1.0, 0, 0);
            bladeSpeed = default;
            return false;
        }
        V3 n = change * (1.0 / size), push = n * ((V3.Dot(wanted, n) + 0.7 * V3.Dot(v, n)) / 1.7);
        _x[0] = Math.Atan2(n.y, n.x);
        _x[1] = Math.Asin(Math.Max(-1.0, Math.Min(1.0, n.z)));
        _x[2] = push.x;
        _x[3] = push.y;
        _x[4] = push.z;
        double error = Off(bat, v, w, wanted, top, side, _x, _off);
        for (int i = 0; i < 30 && error >= GoodEnough && TryStep(bat, v, w, wanted, top, side, ref error); i++)
        {
        }
        normal = Face(_x);
        bladeSpeed = new V3(_x[2], _x[3], _x[4]);
        return error <= StillFine;
    }

    private static V3 Face(double[] x) => new V3(Math.Cos(x[1]) * Math.Cos(x[0]), Math.Cos(x[1]) * Math.Sin(x[0]), Math.Sin(x[1]));

    // What is still wrong with the struck ball: speed and spin.
    private static double Off(Bat bat, V3 v, V3 w, V3 wanted, double top, double side, double[] x, double[] off)
    {
        Ball.RacketHit(bat, ref v, ref w, Face(x), new V3(x[2], x[3], x[4]), default, default);
        off[0] = v.x - wanted.x;
        off[1] = v.y - wanted.y;
        off[2] = v.z - wanted.z;
        off[3] = SpinShare * (w.y - top);
        off[4] = SpinShare * (w.z - side);
        return Math.Sqrt(off[0] * off[0] + off[1] * off[1] + off[2] * off[2] + off[3] * off[3] + off[4] * off[4]);
    }

    // One step of Gauss and Newton, made shorter until it helps.
    private static bool TryStep(Bat bat, V3 v, V3 w, V3 wanted, double top, double side, ref double error)
    {
        for (int k = 0; k < Unknowns; k++)
        {
            double h = k < 2 ? 0.001 : 0.01, kept = _x[k];
            _x[k] = kept + h;
            Off(bat, v, w, wanted, top, side, _x, _offTry);
            _x[k] = kept;
            for (int i = 0; i < Unknowns; i++)
            {
                _slopes[k, i] = (_offTry[i] - _off[i]) / h;
            }
        }
        for (int a = 0; a < Unknowns; a++)
        {
            for (int b = 0; b <= Unknowns; b++)
            {
                double sum = a == b ? 1e-4 : 0.0;
                for (int i = 0; i < Unknowns; i++)
                {
                    sum += _slopes[a, i] * (b < Unknowns ? _slopes[b, i] : -_off[i]);
                }
                _sums[a, b] = sum;
            }
        }
        if (!SolveSums())
        {
            return false;
        }
        for (double share = 1.0; share > 0.02; share *= 0.5)
        {
            for (int k = 0; k < Unknowns; k++)
            {
                _try[k] = _x[k] + share * _step[k];
            }
            double now = Off(bat, v, w, wanted, top, side, _try, _offTry);
            if (now < error)
            {
                (_x, _try) = (_try, _x);
                (_off, _offTry) = (_offTry, _off);
                error = now;
                return true;
            }
        }
        return false;
    }

    // Five equations with five unknowns.
    private static bool SolveSums()
    {
        for (int c = 0; c < Unknowns; c++)
        {
            int best = c;
            for (int r = c + 1; r < Unknowns; r++)
            {
                if (Math.Abs(_sums[r, c]) > Math.Abs(_sums[best, c]))
                {
                    best = r;
                }
            }
            if (Math.Abs(_sums[best, c]) < 1e-12)
            {
                return false;
            }
            for (int k = 0; k <= Unknowns; k++)
            {
                (_sums[c, k], _sums[best, k]) = (_sums[best, k], _sums[c, k]);
            }
            for (int r = 0; r < Unknowns; r++)
            {
                if (r == c)
                {
                    continue;
                }
                double f = _sums[r, c] / _sums[c, c];
                for (int k = c; k <= Unknowns; k++)
                {
                    _sums[r, k] -= f * _sums[c, k];
                }
            }
        }
        for (int i = 0; i < Unknowns; i++)
        {
            _step[i] = _sums[i, Unknowns] / _sums[i, i];
        }
        return true;
    }
}
