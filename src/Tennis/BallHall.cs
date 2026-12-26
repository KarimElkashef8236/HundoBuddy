using System;

namespace HundoBuddy.Tennis;

/// <summary>Where a ball goes that has left the table or lies still on it: floor, walls, ceiling, and rolling.</summary>
public static partial class Ball
{
    // The hall around the table. The floor is where the player's own floor is. The walls are as far as the ship's room
    // allows, and the ceiling comes down to them on a slope, like the ship's hull. The same on both ends, because the
    // table turns when the players change ends.
    internal const double FloorHeight = -0.76, WallX = 2.98, WallY = 2.12, Ceiling = 2.60;
    private const double SlopeFoot = 1.35, SlopeTop = 2.00; // It starts at this height on the wall, and ends this far from the middle.
    internal const double FloorBounce = 0.70;
    private const double WallBounce = 0.55, BelowBounce = 0.50;

    /// <summary>Slower than this after a bounce on the table, the ball rolls. It would come down again within the same step.</summary>
    internal const double CalmBounce = 0.05;

    private const double RollingLoss = 0.3; // Share of its speed that a rolling ball loses in a second.

    private static readonly double SlopeLength = Math.Sqrt((WallX - SlopeTop) * (WallX - SlopeTop) + (Ceiling - SlopeFoot) * (Ceiling - SlopeFoot));
    private static readonly double SlopeInX = (Ceiling - SlopeFoot) / SlopeLength, SlopeInZ = (WallX - SlopeTop) / SlopeLength;

    internal const int Planes = 8, FloorPlane = 0;

    /// <summary>A quick look: whether nothing of the hall is near.</summary>
    internal static bool IsWellInside(V3 p) =>
        p.x > -1.9 && p.x < 1.9 && p.y > -2.0 && p.y < 2.0 && p.z > FloorHeight + 0.05 && p.z < 2.5;

    /// <summary>The way out of a wall into the hall, and how far the ball's skin is from it. Negative: inside the wall.</summary>
    internal static double Gap(int plane, V3 p, out V3 n)
    {
        switch (plane)
        {
            case FloorPlane:
                n = new V3(0, 0, 1);
                return p.z - FloorHeight - R;
            case 1:
                n = new V3(0, 0, -1);
                return Ceiling - p.z - R;
            case 2:
                n = new V3(1, 0, 0);
                return p.x + WallX - R;
            case 3:
                n = new V3(-1, 0, 0);
                return WallX - p.x - R;
            case 4:
                n = new V3(0, 1, 0);
                return p.y + WallY - R;
            case 5:
                n = new V3(0, -1, 0);
                return WallY - p.y - R;
            case 6:
                n = new V3(SlopeInX, 0, -SlopeInZ);
                return (p.x + WallX) * SlopeInX - (p.z - SlopeFoot) * SlopeInZ - R;
            default:
                n = new V3(-SlopeInX, 0, -SlopeInZ);
                return (WallX - p.x) * SlopeInX - (p.z - SlopeFoot) * SlopeInZ - R;
        }
    }

    /// <summary>A bounce on the floor, a wall, the slope or the ceiling.</summary>
    internal static void HallBounce(int plane, V3 n, ref V3 v, ref V3 w) =>
        Contact(ref v, ref w, n, new V3(0, 0, 0), plane == FloorPlane ? FloorBounce : WallBounce, 0.4, 0.25, 0.97);

    /// <summary>From below against the table.</summary>
    internal static void BounceBelow(ref V3 v, ref V3 w) =>
        Contact(ref v, ref w, new V3(0, 0, -1), new V3(0, 0, 0), BelowBounce, 0.4, 0.25, 0.97);

    /// <summary>A ball that lies on the table: it slides until it rolls, and gets slower.</summary>
    internal static void Roll(ref V3 p, ref V3 v, ref V3 w, double h)
    {
        V3 before = v;
        V3 slip = new V3(v.x - R * w.y, v.y + R * w.x, 0.0);
        double size = slip.Len;
        if (size > 1e-9)
        {
            double a = 0.25 * G * h / size;
            if (a > 0.4)
            {
                a = 0.4;
            }
            v = V3.Add(v, slip, -a);
            w = V3.Add(w, new V3(-slip.y, slip.x, 0.0), Kappa * a / R);
        }
        double left = 1.0 - RollingLoss * h;
        v = v * left;
        w = w * left;
        p = new V3(p.x + 0.5 * h * (before.x + v.x), p.y + 0.5 * h * (before.y + v.y), R);
        v.z = 0.0;
    }
}
