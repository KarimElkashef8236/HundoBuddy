using System;

namespace HundoBuddy.Pool;

internal enum BallMode : byte
{
    Rest = 0,
    /// <summary>On the cloth, or on a rail.</summary>
    Table = 1,
    Air = 2,
    /// <summary>On the edge of a pocket.</summary>
    Rim = 3,
    /// <summary>In a pocket.</summary>
    Down = 4,
    /// <summary>It has left the table.</summary>
    Off = 5,
}

/// <summary>
/// A ball while a shot runs. Metres, seconds, radians, in the axes of the table: x along it, y across, z up.
/// </summary>
internal sealed class PoolBall
{
    public int Id, Pocket = -1, Still, Hung;
    /// <summary>For the physics: its place in the list of balls.</summary>
    internal int Slot;
    public double x, y, z, vx, vy, vz, wx, wy, wz, zb;
    public BallMode Mode;
    public double Speed => Math.Sqrt(vx * vx + vy * vy + vz * vz);

    public void Set(PoolBall a)
    {
        x = a.x; y = a.y; z = a.z; vx = a.vx; vy = a.vy; vz = a.vz; wx = a.wx; wy = a.wy; wz = a.wz;
        Mode = a.Mode; zb = a.zb;
    }
}
