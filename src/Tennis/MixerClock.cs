using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// What the time is on the clock of the sound mixer. The mixer works in blocks of 21 ms, so its clock stands still and
/// then jumps. How far it is ahead of the real time is known best right after a jump: that is when the difference is
/// largest. So the largest difference of the last while counts.
/// Plain numbers, no clock of its own.
/// </summary>
internal sealed class MixerClock
{
    private const double Window = 0.4;    // Seconds. Twenty blocks.
    private const double Jump = 0.1;      // More than this isn't a block, but a pause or another sound device.

    private double _now, _before, _started; // The largest of this window, and of the one before.
    private bool _isKnown;

    public bool IsKnown => _isKnown;

    public void Forget() => _isKnown = false;

    /// <summary>Called in every frame.</summary>
    public void Feed(double now, double mixer)
    {
        double ahead = mixer - now;
        if (!_isKnown || Math.Abs(ahead - Math.Max(_now, _before)) > Jump)
        {
            _isKnown = true;
            _now = _before = ahead;
            _started = now;
            return;
        }
        if (now - _started > Window)
        {
            _before = _now;
            _now = ahead;
            _started = now;
        }
        _now = Math.Max(_now, ahead);
    }

    /// <summary>The mixer's clock at a moment of the real one, in seconds.</summary>
    public double At(double now) => now + Math.Max(_now, _before);
}
