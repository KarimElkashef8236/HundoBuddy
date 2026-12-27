using System;

namespace HundoBuddy.Tennis;

/// <summary>Where a bat is on its evened way, and how it moves there.</summary>
internal struct CalmPose
{
    /// <summary>On the clock of the poses.</summary>
    public double Time;
    /// <summary>Pull: how much the speed changes in a second.</summary>
    public V3 Place, Speed, Turning, Pull;
}

/// <summary>
/// The last moments of a bat's way with the trembling taken out: a parabola laid through all poses of a stretch of time,
/// so that the squares of what is left are smallest. A slow bat's speed is lost in the noise of the tracking when it is
/// taken from three pictures only, and the more pictures there are in a second, the more so.
/// </summary>
internal sealed class CalmWay
{
    private const int Room = 32; // Poses. 117 ms at 240 pictures a second need 28.

    private struct Seen
    {
        public double Time;
        public V3 Place;
        public Rot Way;
    }

    private readonly Seen[] _seen = new Seen[Room];
    private int _count, _newest;

    public void Restart() => _count = 0;

    /// <summary>The next pose. When the clock was set back, the way starts anew.</summary>
    public void Push(double time, V3 place, Rot way)
    {
        if (_count > 0 && !(time - _seen[_newest].Time > 1e-4))
        {
            _count = 0;
        }
        _newest = (_newest + 1) % Room;
        _seen[_newest] = new Seen { Time = time, Place = place, Way = way };
        _count = Math.Min(Room, _count + 1);
    }

    /// <summary>The evened pose at a moment. False when there are too few poses.</summary>
    /// <param name="seconds">How long the stretch is that ends with the newest pose.</param>
    /// <param name="fewest">But so many poses at least. Three or more.</param>
    /// <param name="on">Place and speed are asked for this point of the bat, in its own axes from the middle of the blade.</param>
    public bool At(double time, double seconds, int fewest, V3 on, out CalmPose pose) => Fit(0, time, seconds, fewest, on, out pose);

    /// <summary>The evened pose in the middle of a stretch, where it is known best.</summary>
    /// <param name="skipped">The stretch ends so many poses before the newest one.</param>
    public bool AtMiddle(int skipped, double seconds, int fewest, V3 on, out CalmPose pose) => Fit(skipped, double.NaN, seconds, fewest, on, out pose);

    /// <summary>
    /// How steadily the bat has moved. Of one that is held or pushed evenly the poses lie on a straight line, but for the
    /// noise of the tracking. A jab bends that line, and when it has only just begun, its newest pose is off the others.
    /// False when the stretch isn't seen as a whole.
    /// </summary>
    /// <param name="noise">Metres, on average, that the poses are off the line.</param>
    /// <param name="off">The same, or how far the newest one is off, if that is more.</param>
    public bool IsSeen(double seconds, V3 on, out double noise, out double off)
    {
        noise = off = double.PositiveInfinity;
        if (_count < 4)
        {
            return false;
        }
        Seen last = _seen[_newest];
        V3 from = last.Place + last.Way.Turn(on), a0 = default, a1 = default;
        double s1 = 0.0, s2 = 0.0, squares = 0.0, covered = 0.0;
        int n = 1; // The newest one, where time and place are 0.
        for (; n < _count; n++)
        {
            ref Seen seen = ref _seen[(_newest - n + Room) % Room];
            double t = seen.Time - last.Time;
            if (n >= 4 && covered >= seconds)
            {
                break;
            }
            covered = -t;
            V3 p = seen.Place + seen.Way.Turn(on) - from;
            s1 += t;
            s2 += t * t;
            a0 += p;
            a1 += p * t;
            squares += V3.Dot(p, p);
        }
        if (covered < seconds)
        {
            return false;
        }
        // The squares that are left beside the best line, with the newest pose and without it.
        double Left(double count)
        {
            V3 along = V3.Add(a1, a0, -s1 / count);
            return Math.Max(0.0, squares - V3.Dot(a0, a0) / count - V3.Dot(along, along) / (s2 - s1 * s1 / count));
        }
        double all = Left(n), newest = Math.Max(0.0, all - Left(n - 1));
        noise = Math.Sqrt(all / (3 * (n - 2)));
        off = Math.Max(noise, Math.Sqrt(newest / 3.0));
        return true;
    }

    private bool Fit(int skipped, double time, double seconds, int fewest, V3 on, out CalmPose pose)
    {
        pose = default;
        int count = _count - skipped, newest = (_newest - skipped + Room) % Room;
        if (count < fewest)
        {
            return false;
        }
        Seen last = _seen[newest];
        Rot back = last.Way.Back();
        V3 from = last.Place + last.Way.Turn(on);
        double s1 = 0.0, s2 = 0.0, s3 = 0.0, s4 = 0.0, oldest = last.Time;
        V3 a0 = default, a1 = default, a2 = default, b0 = default, b1 = default, b2 = default;
        int n = 0;
        for (; n < count; n++)
        {
            ref Seen seen = ref _seen[(newest - n + Room) % Room];
            double t = seen.Time - last.Time, tt = t * t;
            if (n >= fewest && -t > seconds)
            {
                break;
            }
            oldest = seen.Time;
            // Seen from the newest pose, so that small numbers are summed up.
            V3 p = seen.Place + seen.Way.Turn(on) - from, r = seen.Way.After(back).ToVector();
            s1 += t;
            s2 += tt;
            s3 += tt * t;
            s4 += tt * tt;
            a0 += p;
            a1 += p * t;
            a2 += p * tt;
            b0 += r;
            b1 += r * t;
            b2 += r * tt;
        }
        double c0 = s2 * s4 - s3 * s3, c1 = s2 * s3 - s1 * s4, c2 = s1 * s3 - s2 * s2;
        double d1 = n * s4 - s2 * s2, d2 = s1 * s2 - n * s3, e2 = n * s2 - s1 * s1;
        double all = n * c0 + s1 * c1 + s2 * c2;
        if (!(Math.Abs(all) > 1e-24))
        {
            return false;
        }
        double by = 1.0 / all, u = double.IsNaN(time) ? 0.5 * (oldest - last.Time) : time - last.Time;
        V3 start = (a0 * c0 + a1 * c1 + a2 * c2) * by, speed = (a0 * c1 + a1 * d1 + a2 * d2) * by, half = (a0 * c2 + a1 * d2 + a2 * e2) * by;
        V3 turning = (b0 * c1 + b1 * d1 + b2 * d2) * by, halfTurn = (b0 * c2 + b1 * d2 + b2 * e2) * by;
        pose.Time = last.Time + u;
        pose.Place = from + start + speed * u + half * (u * u);
        pose.Speed = V3.Add(speed, half, 2.0 * u);
        pose.Turning = V3.Add(turning, halfTurn, 2.0 * u);
        pose.Pull = half * 2.0;
        return true;
    }
}
