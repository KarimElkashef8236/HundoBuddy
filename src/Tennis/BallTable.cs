using System;

namespace HundoBuddy.Tennis;

/// <summary>What else of the table a ball can meet: its edge, the side below it, and the net.</summary>
public static partial class Ball
{
    /// <summary>The table's top, the net (it reaches out to both sides of the table), and how thick the table is for the ball.</summary>
    public const double HalfLength = 1.37, HalfWidth = 0.7625, NetHeight = 0.1525, NetHalfWidth = 0.9150, Under = -0.06;

    private const double Cord = 0.004, Spring = 98.1, Damping = 0.12; // The net's upper edge: radius, N/m, N s/m.

    /// <summary>The ball touches the net when its middle is this close to it. Above the second height it meets the cord.</summary>
    internal const double NetReach = R + Cord, CordHeight = NetHeight - Cord;

    /// <summary>Whether the ball's middle is over the table's top.</summary>
    internal static bool IsOverTop(V3 p) => Math.Abs(p.x) <= HalfLength && Math.Abs(p.y) <= HalfWidth;

    /// <summary>A ball whose middle is beside the top: it meets the edge or the side. True when it bounced off.</summary>
    /// <param name="isTop">The edge, which is good. False: the side below it.</param>
    public static bool EdgeBounce(V3 p, ref V3 v, ref V3 w, out bool isTop) => EdgeBounce(p, ref v, ref w, out isTop, out _);

    internal static bool EdgeBounce(V3 p, ref V3 v, ref V3 w, out bool isTop, out double impact)
    {
        double qx = p.x < -HalfLength ? -HalfLength : (p.x > HalfLength ? HalfLength : p.x);
        double qy = p.y < -HalfWidth ? -HalfWidth : (p.y > HalfWidth ? HalfWidth : p.y);
        double qz = p.z > 0.0 ? 0.0 : (p.z < Under ? Under : p.z);
        V3 d = new V3(p.x - qx, p.y - qy, p.z - qz);
        double l = d.Len;
        isTop = p.z > 0.0;
        impact = 0.0;
        if (l >= R || l < 1e-9 || V3.Dot(v, d) >= 0.0)
        {
            return false;
        }
        V3 n = d * (1.0 / l);
        double vn = -V3.Dot(v, n), e = vn < 5.0 ? 0.935 - 0.0035 * vn : 0.9175 - 0.026 * (vn - 5.0);
        if (!(e > 0.65))
        {
            e = 0.65;
        }
        impact = vn;
        Contact(ref v, ref w, n, new V3(0, 0, 0), e, 0.4, 0.25, 0.97);
        return true;
    }

    /// <summary>
    /// The net's push during one short step (0.25 ms). True when the ball touches it. The cord at the top is a spring
    /// that throws the ball back; below it the mesh swallows nearly all of its speed.
    /// </summary>
    public static bool NetStep(V3 p, ref V3 v, ref V3 w, double h)
    {
        if (Math.Abs(p.y) > NetHalfWidth || Math.Abs(p.x) > R + Cord)
        {
            return false;
        }
        double dz = p.z - (NetHeight - Cord);
        if (dz < 0.0)
        {
            double side = v.x > 0.0 ? -1.0 : 1.0;
            if (p.x * side < 0.0 || Math.Abs(p.x) > R)
            {
                return false;
            }
            v = new V3(-0.10 * v.x, 0.3 * v.y, 0.6 * v.z);
            w = w * 0.4;
            return true;
        }
        double d = Math.Sqrt(p.x * p.x + dz * dz);
        if (d >= R + Cord)
        {
            return false;
        }
        V3 n = new V3(p.x / d, 0.0, dz / d);
        double f = Spring * (R + Cord - d) - Damping * V3.Dot(v, n);
        if (f <= 0.0)
        {
            return true;
        }
        V3 s = V3.Add(V3.Add(v, n, -V3.Dot(v, n)), V3.Cross(w, n), -R);
        double sm = s.Len, j = f * h / M, a = 0.0;
        if (sm > 1e-9)
        {
            a = 0.25 * j / sm;
            if (a > 0.4)
            {
                a = 0.4;
            }
        }
        v = V3.Add(V3.Add(v, n, j), s, -a);
        w = V3.Add(w, V3.Cross(n, s), Kappa * a / R);
        return true;
    }

    /// <summary>How hard a ball meets the net, in m/s towards it.</summary>
    internal static double NetImpact(V3 p, V3 v)
    {
        double dz = p.z - CordHeight, d = Math.Sqrt(p.x * p.x + dz * dz);
        double towards = dz < 0.0 || d < 1e-9 ? Math.Abs(v.x) : -(v.x * p.x + v.z * dz) / d;
        return towards > 0.0 ? towards : 0.0;
    }
}
