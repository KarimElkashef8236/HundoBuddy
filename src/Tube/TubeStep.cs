using System;

namespace HundoBuddy.Tube;

/// <summary>
/// Where the player is in a video, out of what the page says a few times a second, and whether its time really runs.
/// While an advert plays or nothing comes from the internet, YouTube often still says "plays", but the time stands still.
/// Pure code, for testing.
/// </summary>
internal sealed class TubeTime
{
    private const int Most = 16;
    private const double Over = 0.9, Forget = 2.5, Slowest = 0.8, Fastest = 1.2, TrustFor = 1.5;

    private readonly double[] _at = new double[Most], _into = new double[Most];
    private int _count, _state = TubeReport.NotBegun;
    private double _last;

    /// <summary>A new video, or a jump in this one: what was before says nothing any more.</summary>
    public void Clear()
    {
        _count = 0;
        _last = 0;
        _state = TubeReport.NotBegun;
    }

    /// <param name="at">When it was said.</param>
    public void Add(double at, double into, int state)
    {
        if (state != TubeReport.Plays)
        {
            _count = 0;
        }
        else
        {
            if (_count == Most)
            {
                Drop(1);
            }
            _at[_count] = at;
            _into[_count++] = into;
            int old = 0;
            while (old < _count - 1 && at - _at[old] > Forget)
            {
                old++;
            }
            Drop(old);
        }
        _state = state;
        _last = into;
    }

    private void Drop(int count)
    {
        _count -= count;
        Array.Copy(_at, count, _at, 0, _count);
        Array.Copy(_into, count, _into, 0, _count);
    }

    /// <summary>It has moved on for about a second, as fast as time does.</summary>
    public bool Runs(double now)
    {
        if (_count < 2 || now - _at[_count - 1] > TrustFor)
        {
            return false;
        }
        for (int i = _count - 2; i >= 0; i--)
        {
            double passed = _at[_count - 1] - _at[i];
            if (passed >= Over)
            {
                double speed = (_into[_count - 1] - _into[i]) / passed;
                return speed is > Slowest and < Fastest;
            }
        }
        return false;
    }

    /// <summary>Seconds into the video.</summary>
    public double Into(double now) =>
        _state == TubeReport.Plays && _count > 0 ? _last + Math.Min(Math.Max(now - _at[_count - 1], 0), TrustFor) : _last;
}

/// <summary>What to do to be where everybody else is.</summary>
internal struct TubeMove
{
    internal enum Kind : byte { None, Seek, Hold }

    public Kind What;

    /// <summary>For Seek the second to go to, for Hold how many seconds to wait.</summary>
    public double Seconds;
}

/// <summary>
/// Gets the player back in step with the friend's. Each PC knows from the radio which second it should be at, and moves only
/// itself. Every move can be heard, so it needs a reason: more than a third of a second off, for a while, while the video
/// really runs. After an advert that only one of the two got, that one jumps ahead.
///
/// When a few moves in a row don't help, it leaves it at that: music that is a little off is better than music that jumps
/// all the time. Only when it is off by much more later, for example after the next advert, does it try again.
/// Pure code, for testing.
/// </summary>
internal sealed class TubeStep
{
    // Not constants, so they can be tried out while the game runs. Seconds.
    internal static double Allowed = 0.3, OffFor = 0.5, LongestHold = 5, InStepFor = 8, AnotherReason = 3;
    internal static int MostInARow = 4, MostInAll = 12;

    private const double FirstAhead = 0.3, MostAhead = 2;

    private int _inARow, _inAll;
    private double _offSince = double.NaN, _goodSince = double.NaN, _gaveUpAt;
    private bool _learns;

    /// <summary>Finding another place takes a moment, and the friend's goes on meanwhile. So it aims this far ahead. Learned.</summary>
    public double Ahead { get; private set; } = FirstAhead;

    /// <summary>How far behind the others it was when it was last looked at. Below 0: ahead of them.</summary>
    public double Late { get; private set; }

    public int Moves => _inAll;

    /// <summary>Another video.</summary>
    public void Begin()
    {
        _inARow = _inAll = 0;
        _learns = false;
        Rest();
    }

    /// <summary>It was paused or doesn't run.</summary>
    public void Rest() => _offSince = _goodSince = double.NaN;

    /// <param name="wanted">The second that everybody has to be at.</param>
    /// <param name="heard">The one it is at.</param>
    /// <param name="runs">See TubeTime.Runs. Never moves while it doesn't: that may be an advert.</param>
    /// <param name="length">Of the video, 0 when it isn't known.</param>
    public TubeMove Look(double now, double wanted, double heard, bool runs, double length)
    {
        if (!runs)
        {
            Rest();
            return default;
        }
        Late = wanted - heard;
        if (_learns)
        {
            // The first look after a jump says how long the jump took.
            _learns = false;
            Ahead = Math.Min(Math.Max(0, Ahead + Late), MostAhead);
        }
        if (Math.Abs(Late) <= Allowed)
        {
            _offSince = double.NaN;
            _goodSince = double.IsNaN(_goodSince) ? now : _goodSince;
            if (now - _goodSince >= InStepFor)
            {
                _inARow = 0;
            }
            return default;
        }
        _goodSince = double.NaN;
        _offSince = double.IsNaN(_offSince) ? now : _offSince;
        if (now - _offSince < OffFor || _inAll >= MostInAll || (length > 0 && wanted + Ahead > length - 1))
        {
            return default;
        }
        if (_inARow >= MostInARow)
        {
            if (Math.Abs(Late - _gaveUpAt) < AnotherReason)
            {
                return default;
            }
            _inARow = 0;
        }
        _inARow++;
        _inAll++;
        _gaveUpAt = Late;
        _offSince = double.NaN;
        if (Late < 0 && Late >= -LongestHold)
        {
            return new TubeMove { What = TubeMove.Kind.Hold, Seconds = -Late };
        }
        _learns = true;
        return new TubeMove { What = TubeMove.Kind.Seek, Seconds = Math.Max(0, wanted + Ahead) };
    }
}
