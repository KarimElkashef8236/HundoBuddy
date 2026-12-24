using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The sums behind showing a ship or vehicle someone else drives. Kept apart from SmoothRide so they can be tested
/// without the game.
///
/// Holds the last positions received, joins them with straight lines, and rounds off the corners: the shown position is
/// the average of that line over a fifth of a second, weighted toward the middle. The line is known a little ahead of the
/// shown moment, because Nitrox shows everything slightly late, so this adds no delay. Worked out exactly rather than by
/// adding up samples, so the shown speed has no steps in it.
/// </summary>
internal sealed class RideTrack
{
    /// <summary>How far to each side the average reaches (seconds).</summary>
    internal const double Reach = 0.1;
    /// <summary>Longer without a position than this means it stood still, not that it crept.</summary>
    private const double Gap = 0.5;
    private const double RampAfterGap = 0.15;
    private const float TeleportSpeed = 120f;
    private const int Capacity = 32;

    private struct Knot
    {
        public double Time;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    private readonly Knot[] _knots = new Knot[Capacity];
    private int _count;

    public int Count => _count;

    public void Clear() => _count = 0;

    public void Add(double time, Vector3 position, Quaternion rotation)
    {
        float norm = rotation.x * rotation.x + rotation.y * rotation.y + rotation.z * rotation.z + rotation.w * rotation.w;
        if (!Finite(position.x + position.y + position.z) || !Finite(norm) || norm < 0.25f || double.IsNaN(time) || double.IsInfinity(time))
        {
            return; // Ignore a malformed packet; the next one replaces it.
        }
        while (_count > 0 && _knots[_count - 1].Time >= time - 0.001)
        {
            _count--; // The clock was set back a little. The newest word counts.
        }
        rotation = Normalized(rotation, norm);
        if (_count > 0)
        {
            Knot last = _knots[_count - 1];
            double step = time - last.Time;
            if ((position - last.Position).magnitude > TeleportSpeed * Math.Min(step, Gap))
            {
                _count = 0; // Moved by a command or a new owner. Don't fly there.
            }
            else
            {
                if (step > Gap)
                {
                    Push(time - RampAfterGap, last.Position, last.Rotation);
                }
                if (Dot(last.Rotation, rotation) < 0f)
                {
                    rotation = new Quaternion(-rotation.x, -rotation.y, -rotation.z, -rotation.w);
                }
            }
        }
        Push(time, position, rotation);
    }

    private void Push(double time, Vector3 position, Quaternion rotation)
    {
        if (_count == Capacity)
        {
            Array.Copy(_knots, 1, _knots, 0, Capacity - 1);
            _count--;
        }
        _knots[_count++] = new Knot { Time = time, Position = position, Rotation = rotation };
    }

    /// <summary>
    /// Where it is at a moment. False when there is nothing to show: no two positions yet, before the first one, or so
    /// long after the last one that it has settled there.
    /// </summary>
    public bool At(double time, out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        if (_count < 2 || time < _knots[0].Time || time > _knots[_count - 1].Time + Reach)
        {
            return false;
        }
        // Forget what no longer counts.
        int drop = 0;
        while (drop < _count - 2 && _knots[drop + 1].Time < time - Reach)
        {
            drop++;
        }
        if (drop > 0)
        {
            Array.Copy(_knots, drop, _knots, 0, _count - drop);
            _count -= drop;
        }

        // Standing still before the first position and after the last, with a change of speed at each one in between.
        Knot origin = _knots[0];
        double x = 0, y = 0, z = 0, qx = 0, qy = 0, qz = 0, qw = 0;
        double vx = 0, vy = 0, vz = 0, wx = 0, wy = 0, wz = 0, ww = 0;
        for (int i = 0; i < _count; i++)
        {
            double nvx = 0, nvy = 0, nvz = 0, nwx = 0, nwy = 0, nwz = 0, nww = 0;
            if (i + 1 < _count)
            {
                Knot a = _knots[i], b = _knots[i + 1];
                double per = 1.0 / (b.Time - a.Time);
                nvx = ((double)b.Position.x - a.Position.x) * per;
                nvy = ((double)b.Position.y - a.Position.y) * per;
                nvz = ((double)b.Position.z - a.Position.z) * per;
                nwx = ((double)b.Rotation.x - a.Rotation.x) * per;
                nwy = ((double)b.Rotation.y - a.Rotation.y) * per;
                nwz = ((double)b.Rotation.z - a.Rotation.z) * per;
                nww = ((double)b.Rotation.w - a.Rotation.w) * per;
            }
            double ramp = Ramp(time - _knots[i].Time);
            x += (nvx - vx) * ramp; y += (nvy - vy) * ramp; z += (nvz - vz) * ramp;
            qx += (nwx - wx) * ramp; qy += (nwy - wy) * ramp; qz += (nwz - wz) * ramp; qw += (nww - ww) * ramp;
            vx = nvx; vy = nvy; vz = nvz; wx = nwx; wy = nwy; wz = nwz; ww = nww;
        }
        position = new Vector3((float)(origin.Position.x + x), (float)(origin.Position.y + y), (float)(origin.Position.z + z));
        var q = new Quaternion((float)(origin.Rotation.x + qx), (float)(origin.Rotation.y + qy), (float)(origin.Rotation.z + qz), (float)(origin.Rotation.w + qw));
        float norm = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
        if (norm < 0.01f)
        {
            return false;
        }
        rotation = Normalized(q, norm);
        return true;
    }

    /// <summary>
    /// How far something has come, a time after it started moving at speed 1, when the start is rounded off: 0 until just
    /// before, and the plain time from just after.
    /// </summary>
    internal static double Ramp(double since)
    {
        if (since <= -Reach)
        {
            return 0;
        }
        if (since >= Reach)
        {
            return since;
        }
        double s = since + Reach;
        return s * s / (4 * Reach) - Reach / (2 * Math.PI * Math.PI) * (Math.Cos(Math.PI * since / Reach) + 1);
    }

    /// <summary>How much of a jump is still to be made up for: 1 at first, 0 at the end, without a jolt at either.</summary>
    internal static float GlideLeft(float share)
    {
        float s = Math.Max(0f, Math.Min(1f, share));
        return 1f - s * s * s * (s * (6f * s - 15f) + 10f);
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private static float Dot(Quaternion a, Quaternion b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;

    private static Quaternion Normalized(Quaternion q, float norm)
    {
        float by = 1f / (float)Math.Sqrt(norm);
        return new Quaternion(q.x * by, q.y * by, q.z * by, q.w * by);
    }
}

/// <summary>
/// A clock that runs as evenly as the frames do, and stays with a shared clock that is read at uneven moments.
/// </summary>
internal sealed class SteadyClock
{
    private const double Settle = 2.0;
    private const double Jump = 0.25;

    private double _now;
    private bool _set;

    public void Reset() => _set = false;

    /// <summary>
    /// How long ago the clock was last asked. The pilot's game often asks only when it sends, about every third frame.
    /// Counting one frame each time would let the clock fall behind and jump, and the ship lurch in the other game.
    /// </summary>
    /// <param name="frames">How many frames ago that was.</param>
    /// <param name="frame">The length of this frame. Used when it can be, because the game's time goes in steps of a
    /// millisecond or more after some hours.</param>
    /// <param name="time">The game's time in this frame.</param>
    /// <param name="asked">The game's time when it was last asked.</param>
    internal static float Since(int frames, float frame, float time, float asked) => frames == 1 ? frame : time - asked;

    /// <param name="shared">The shared clock, read some time during this frame.</param>
    /// <param name="passed">The time since the last tick.</param>
    public double Tick(double shared, double passed)
    {
        _now += passed;
        double off = shared - _now;
        if (!_set || Math.Abs(off) > Jump)
        {
            _now = shared;
            _set = true;
            return _now;
        }
        _now += off * (1 - Math.Exp(-passed / Settle));
        return _now;
    }
}

/// <summary>How late to show something. Follows what Nitrox wants, but never in a jump, because that would show as a jolt.</summary>
internal sealed class RideDelay
{
    private const double Rate = 0.1;
    private const double Jump = 1.0;

    private double _delay = -1;

    public void Reset() => _delay = -1;

    public double Tick(double wanted, double frame)
    {
        double off = wanted - _delay;
        if (_delay < 0 || Math.Abs(off) > Jump)
        {
            _delay = wanted;
        }
        else
        {
            double most = Rate * frame;
            _delay += Math.Max(-most, Math.Min(most, off));
        }
        return _delay;
    }
}
