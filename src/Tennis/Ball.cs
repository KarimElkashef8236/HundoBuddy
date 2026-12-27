using System;

namespace HundoBuddy.Tennis;

/// <summary>A place, a speed or a spin in the axes of the table (metres, seconds, radians).</summary>
public struct V3
{
    public double x, y, z;

    public V3(double a, double b, double c)
    {
        x = a;
        y = b;
        z = c;
    }

    public double Len => Math.Sqrt(x * x + y * y + z * z);

    public static V3 operator *(V3 a, double k) => new V3(a.x * k, a.y * k, a.z * k);
    public static V3 operator +(V3 a, V3 b) => new V3(a.x + b.x, a.y + b.y, a.z + b.z);
    public static V3 operator -(V3 a, V3 b) => new V3(a.x - b.x, a.y - b.y, a.z - b.z);

    /// <summary>a + b k.</summary>
    public static V3 Add(V3 a, V3 b, double k) => new V3(a.x + k * b.x, a.y + k * b.y, a.z + k * b.z);
    public static double Dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
    public static V3 Cross(V3 a, V3 b) => new V3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
}

/// <summary>What a rubber does to a ball.</summary>
public sealed class Bat
{
    // Bounce: e0 less e1 for each m/s it is struck with, at least emin.
    // Grip: a0 less a1 for each m/s the ball slips over the rubber, between amin and amax. mu: friction when it slides.
    public double e0, e1, emin, a0, a1, amin, amax, mu;

    public Bat(double e0, double e1, double emin, double a0, double a1, double amin, double amax, double mu)
    {
        this.e0 = e0;
        this.e1 = e1;
        this.emin = emin;
        this.a0 = a0;
        this.a1 = a1;
        this.amin = amin;
        this.amax = amax;
        this.mu = mu;
    }

    public static readonly Bat AllRound = new Bat(0.855, 0.0176, 0.45, 0.720, 0.0078, 0.45, 0.75, 1.0);
    public static readonly Bat Spinny = new Bat(0.878, 0.0200, 0.45, 0.728, 0.0040, 0.45, 0.75, 1.3);
    public static readonly Bat Slow = new Bat(0.803, 0.0178, 0.38, 0.700, 0.0078, 0.45, 0.75, 0.8);
    public static readonly Bat LongPimples = new Bat(0.745, 0.0069, 0.50, 0.195, -0.0226, 0.0, 0.44, 0.8);
    public static readonly Bat Anti = new Bat(0.533, 0.0, 0.533, 0.400, 0.0, 0.0, 0.40, 0.197);
}

/// <summary>
/// How a table tennis ball flies, bounces and leaves a bat, with the numbers that were measured for it (drag and lift that
/// change with speed and spin, the loss at a bounce, the grip of rubbers).
///
/// Both PCs work out the same flight, each for itself, so they have to come to the same bits. That is why there is
/// nothing but + - * / and the square root here, on doubles, and why no sum may be written in another order: the same
/// numbers in another order are another number in the last digit. The tests compare the bits with those of the model
/// that all of this was tried out in.
/// </summary>
public static partial class Ball
{
    /// <summary>Mass, radius, gravity, density of air, and m r^2 / I of a hollow ball.</summary>
    public const double M = 0.0027, R = 0.020, G = 9.81, Rho = 1.204, Kappa = 1.5;

    private const double Area = Math.PI * R * R, Vol = 4.0 / 3.0 * Math.PI * R * R * R;
    private const double DragShare = 0.5 * Rho * Area / M, LiftShare = Rho * Vol / M;

    // Drag. A row for each speed; in a row the skin's speed against the ball's own, and what the drag is there.
    private static readonly double[] DragSpeeds = { 2.5, 7.5, 12.5, 17.5 };
    private static readonly double[] DragSpins =
    {
        0, .3, .7, .95, 1.5, 2,
        0, .4, .75, 1.1, 1.3, 2,
        0, .4, .62, .95, 1.3, 2,
        0, .4, .5, .84, 1.2, 2,
    };
    private static readonly double[] Drags =
    {
        .55, .55, .55, .55, .55, .55,
        .49, .49, .55, .48, .53, .53,
        .47, .47, .53, .41, .48, .48,
        .47, .47, .51, .37, .45, .45,
    };

    // Lift. A row for each speed: the speed, a straight line up to a spin, that spin, and a parabola above it.
    private const int LiftRow = 7;
    private static readonly double[] Lifts =
    {
        2.0, 0.0, 0.08, 150.0, -1.852e-7, -1.296e-4, 0.0983,
        3.5, -1.1e-3, 0.31, 200.0, -1.667e-7, -3.333e-5, 0.1,
        7.5, -8.0e-4, 0.37, 350.0, -2.0e-7, 1.7e-4, 0.0587,
        10.5, -6.58e-4, 0.375, 440.0, -2.604e-7, 3.646e-4, -0.0225,
        13.5, -5.6e-4, 0.383, 550.0, -3.571e-7, 5.357e-4, -0.0893,
        17.0, -4.48e-4, 0.371, 650.0, -1.0e-7, 2.3e-4, -0.0375,
    };

    // ---------- Air ----------

    private static double DragInRow(int row, double ratio)
    {
        int k = row * 6;
        if (ratio >= 2.0)
        {
            return Drags[k + 5];
        }
        int i = k + 1;
        while (ratio > DragSpins[i])
        {
            i++;
        }
        return Drags[i - 1] + (Drags[i] - Drags[i - 1]) * (ratio - DragSpins[i - 1]) / (DragSpins[i] - DragSpins[i - 1]);
    }

    private static double Drag(double v, double w)
    {
        if (v <= DragSpeeds[0])
        {
            return 0.55;
        }
        double ratio = R * w / v;
        int i = 1;
        while (i < 3 && v > DragSpeeds[i])
        {
            i++;
        }
        double vv = v < 30.0 ? v : 30.0, a = DragInRow(i - 1, ratio), b = DragInRow(i, ratio);
        double c = a + (b - a) * (vv - DragSpeeds[i - 1]) / (DragSpeeds[i] - DragSpeeds[i - 1]);
        return c < 0.30 ? 0.30 : (c > 0.65 ? 0.65 : c);
    }

    private static double LiftInRow(int k, double w)
    {
        double c = w <= Lifts[k + 3] ? Lifts[k + 1] * w + Lifts[k + 2] : (Lifts[k + 4] * w + Lifts[k + 5]) * w + Lifts[k + 6];
        return c > 0.0 ? c : 0.0;
    }

    private static double Lift(double v, double w)
    {
        if (v <= Lifts[0])
        {
            return LiftInRow(0, w);
        }
        if (v >= Lifts[5 * LiftRow])
        {
            return LiftInRow(5 * LiftRow, w);
        }
        int k = LiftRow;
        while (v > Lifts[k])
        {
            k += LiftRow;
        }
        double a = LiftInRow(k - LiftRow, w);
        return a + (LiftInRow(k, w) - a) * (v - Lifts[k - LiftRow]) / (Lifts[k] - Lifts[k - LiftRow]);
    }

    private static V3 Accel(V3 v, V3 w, double wm)
    {
        double s = v.Len, d = -DragShare * Drag(s, wm) * s, m = LiftShare * Lift(s, wm);
        return new V3(
            d * v.x + m * (w.y * v.z - w.z * v.y),
            d * v.y + m * (w.z * v.x - w.x * v.z),
            d * v.z + m * (w.x * v.y - w.y * v.x) - G);
    }

    /// <summary>How fast a spin fades, as a share a second.</summary>
    private static double Decay(double v, double wm) => 0.0035 * Math.Sqrt(wm) + 0.010 * v;

    /// <summary>The ball after h seconds in free air (Runge-Kutta of the fourth order).</summary>
    public static void Step(ref V3 p, ref V3 v, ref V3 w, double h)
    {
        double wm = w.Len, f = 1.0 - 0.5 * h * Decay(v.Len, wm), wmh = wm * f;
        V3 wh = w * f;
        V3 a1 = Accel(v, wh, wmh), v2 = V3.Add(v, a1, 0.5 * h);
        V3 a2 = Accel(v2, wh, wmh), v3 = V3.Add(v, a2, 0.5 * h);
        V3 a3 = Accel(v3, wh, wmh), v4 = V3.Add(v, a3, h);
        V3 a4 = Accel(v4, wh, wmh);
        double k = h / 6.0;
        p = new V3(
            p.x + k * (v.x + 2.0 * (v2.x + v3.x) + v4.x),
            p.y + k * (v.y + 2.0 * (v2.y + v3.y) + v4.y),
            p.z + k * (v.z + 2.0 * (v2.z + v3.z) + v4.z));
        v = new V3(
            v.x + k * (a1.x + 2.0 * (a2.x + a3.x) + a4.x),
            v.y + k * (a1.y + 2.0 * (a2.y + a3.y) + a4.y),
            v.z + k * (a1.z + 2.0 * (a2.z + a3.z) + a4.z));
        double q = h * Decay(v3.Len, wmh);
        w = w * (1.0 - q + 0.5 * q * q);
    }

    // ---------- Contacts ----------

    /// <summary>The ball against any surface. All bounces and hits go through here.</summary>
    /// <param name="n">Out of the surface, towards the ball.</param>
    /// <param name="us">Speed of the surface where they touch.</param>
    /// <param name="e">Share of the speed it comes back with.</param>
    /// <param name="alpha">Grip: 0.4 lets it roll off, more throws it back sideways like rubber.</param>
    /// <param name="mu">Friction, for a ball that slides.</param>
    /// <param name="eSpin">Share that is left of the spin about n.</param>
    private static void Contact(ref V3 v, ref V3 w, V3 n, V3 us, double e, double alpha, double mu, double eSpin)
    {
        V3 u = V3.Add(v, us, -1.0);
        double vn = V3.Dot(u, n);
        V3 s = V3.Add(V3.Add(u, n, -vn), V3.Cross(w, n), -R); // How the ball's skin slips over the surface.
        double sm = s.Len;
        if (sm > 1e-9)
        {
            double lim = mu * (1.0 + e) * -vn / sm;
            if (lim < alpha)
            {
                alpha = lim;
            }
        }
        v = V3.Add(V3.Add(v, s, -alpha), n, -(1.0 + e) * vn);
        double wn = V3.Dot(w, n);
        w = V3.Add(V3.Add(w, V3.Cross(n, s), Kappa * alpha / R), n, (eSpin - 1.0) * wn);
    }

    /// <summary>A bounce on the table. A fast ball dents, and comes back with a smaller share of its speed.</summary>
    public static void TableBounce(ref V3 v, ref V3 w)
    {
        double vn = -v.z, e = vn < 5.0 ? 0.935 - 0.0035 * vn : 0.9175 - 0.026 * (vn - 5.0);
        if (!(e > 0.65))
        {
            e = 0.65;
        }
        Contact(ref v, ref w, new V3(0, 0, 1), new V3(0, 0, 0), e, 0.4, 0.25, 0.97);
    }

    /// <summary>A bat strikes the ball. False, and nothing changes, when the two move apart.</summary>
    /// <param name="n">Out of the side that strikes.</param>
    /// <param name="vr">Speed of the middle of the blade.</param>
    /// <param name="wr">How the blade turns.</param>
    /// <param name="rc">From the middle of the blade to where the ball touches it.</param>
    public static bool RacketHit(Bat b, ref V3 v, ref V3 w, V3 n, V3 vr, V3 wr, V3 rc)
    {
        V3 us = V3.Add(vr, V3.Cross(wr, rc), 1.0), u = V3.Add(v, us, -1.0);
        double vn = -V3.Dot(u, n);
        if (vn <= 0.0)
        {
            return false;
        }
        double sm = V3.Add(V3.Add(u, n, vn), V3.Cross(w, n), -R).Len, e = b.e0 - b.e1 * vn, a = b.a0 - b.a1 * sm;
        if (!(e > b.emin))
        {
            e = b.emin;
        }
        a = a < b.amin ? b.amin : (a > b.amax ? b.amax : a);
        Contact(ref v, ref w, n, us, e, a, b.mu, 0.805);
        return true;
    }

    // ---------- A step with a bounce in it ----------

    /// <summary>One step over a table without end. A bounce is placed at its own moment within the step.</summary>
    /// <param name="u">The part of the step before the bounce.</param>
    public static bool Advance(ref V3 p, ref V3 v, ref V3 w, double h, out double u, out V3 where)
    {
        if (Advance(ref p, ref v, ref w, h, true, out Bounce bounce))
        {
            u = bounce.Part;
            where = bounce.Place;
            return true;
        }
        u = 1.0;
        where = p;
        return false;
    }

    /// <summary>A bounce within a step.</summary>
    internal struct Bounce
    {
        public double Part; // Of the step, before it.
        public V3 Place;    // Of the ball's middle.
        public V3 SpeedBefore, SpinBefore, SpeedAfter, SpinAfter;
    }

    /// <summary>The same with the real table. Where the ball comes down beside it, there is nothing to bounce on.</summary>
    internal static bool Advance(ref V3 p, ref V3 v, ref V3 w, double h, bool isEndless, out Bounce bounce)
    {
        V3 p0 = p, v0 = v, w0 = w;
        Step(ref p, ref v, ref w, h);
        bounce = default;
        if (!(p.z < R && R <= p0.z && v.z < 0.0))
        {
            return false;
        }
        // Height within the step as a cubic through both ends, then six steps of Newton to where it is one radius.
        double z0 = p0.z - R, z1 = p.z - R, m0 = v0.z * h, m1 = v.z * h;
        double c3 = 2.0 * (z0 - z1) + m0 + m1, c2 = 3.0 * (z1 - z0) - 2.0 * m0 - m1;
        double u = z0 / (z0 - z1);
        for (int i = 0; i < 6; i++)
        {
            u = u - (((c3 * u + c2) * u + m0) * u + z0) / ((3.0 * c3 * u + 2.0 * c2) * u + m0);
        }
        u = u < 0.0 ? 0.0 : (u > 1.0 ? 1.0 : u);
        if (double.IsNaN(u))
        {
            u = 0.0; // It lay on the table without moving up or down.
        }
        V3 pb = p0, vb = v0, wb = w0;
        Step(ref pb, ref vb, ref wb, u * h);
        if (!isEndless && !IsOverTop(pb))
        {
            return false;
        }
        pb.z = R;
        bounce.Part = u;
        bounce.Place = pb;
        bounce.SpeedBefore = vb;
        bounce.SpinBefore = wb;
        TableBounce(ref vb, ref wb);
        bounce.SpeedAfter = vb;
        bounce.SpinAfter = wb;
        p = pb;
        v = vb;
        w = wb;
        Step(ref p, ref v, ref w, (1.0 - u) * h);
        return true;
    }
}
