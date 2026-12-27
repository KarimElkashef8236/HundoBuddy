using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// How fast the ball rolls on my own bat, for the sound of it. Seen from the blade, from one picture to the next. No game
/// objects.
/// </summary>
internal sealed class RollingBall
{
    private const double OnIt = 0.0002;   // Metres. A ball that lies there is drawn exactly on the rubber.
    private const int Surely = 3;         // Pictures. A hand may carry the ball past the blade.
    private const double Evens = 0.040;   // Seconds.
    private const double Ends = 0.010;    // m/s. Slower than this is still.
    private const double LongGap = 0.1;

    private V3 _last;
    private double _lastAt = double.NaN, _speed;
    private int _seen;

    /// <summary>Once for each picture.</summary>
    /// <returns>m/s. 0 when no ball rolls there. When it leaves the bat this goes down within a few pictures, or it would click.</returns>
    public double See(double shown, in Picture picture)
    {
        double since = shown - _lastAt;
        _lastAt = shown;
        V3 on = picture.MyBat.Way.Back().Turn(picture.Ball - picture.MyBat.Place);
        bool isThere = picture.HasBall && Math.Abs(Math.Abs(on.x) - Swing.Reach) < OnIt && Swing.IsWithin(on.y, on.z, 0.0);
        if (!(since > 1e-4 && since < LongGap))
        {
            _seen = 0;
            _speed = 0.0;
            return 0.0;
        }
        _seen = isThere ? _seen + 1 : 0;
        double now = _seen >= Surely ? (on - _last).Len / since : 0.0;
        _last = on;
        _speed += (now - _speed) * (1.0 - Math.Exp(-since / Evens));
        return _speed > Ends ? _speed : 0.0;
    }
}
