using System;

namespace HundoBuddy.Tennis;

/// <summary>The middle one of the last so many values. Holds everything it needs from the start.</summary>
internal sealed class Middle
{
    private readonly double[] _inOrder, _sorted;
    private int _next;

    public Middle(int size)
    {
        _inOrder = new double[size];
        _sorted = new double[size];
    }

    public int Count { get; private set; }

    /// <summary>Between two when there is an even number of them; 0 when there is none.</summary>
    public double Value => Count == 0 ? 0.0 : (_sorted[Count / 2] + _sorted[(Count - 1) / 2]) / 2.0;

    /// <summary>One of the lower ones: only a fifth is below it. 0 when there is none.</summary>
    public double Low => Count == 0 ? 0.0 : _sorted[Count / 5];

    /// <summary>
    /// The mean of the middle half. As sure as the middle one against a few that are far out, but it doesn't leap when the
    /// values come in two heaps, as arrivals do that wait for the next picture.
    /// </summary>
    public double MiddleHalf
    {
        get
        {
            int from = Count / 4, to = Count - from;
            double sum = 0.0;
            for (int i = from; i < to; i++)
            {
                sum += _sorted[i];
            }
            return Count == 0 ? 0.0 : sum / (to - from);
        }
    }

    public void Clear()
    {
        Count = 0;
        _next = 0;
    }

    public void Add(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return;
        }
        if (Count == _inOrder.Length)
        {
            int gone = Array.BinarySearch(_sorted, 0, Count, _inOrder[_next]);
            Count--;
            Array.Copy(_sorted, gone + 1, _sorted, gone, Count - gone);
        }
        int place = Array.BinarySearch(_sorted, 0, Count, value);
        place = place < 0 ? ~place : place;
        Array.Copy(_sorted, place, _sorted, place + 1, Count - place);
        _sorted[place] = value;
        Count++;
        _inOrder[_next] = value;
        _next = (_next + 1) % _inOrder.Length;
    }
}

/// <summary>
/// Ball time of the ball that flies away from me.
///
/// The friend sees it start a little later than I do, and I see his bat that much late. So the ball leaves my bat at
/// real speed and then flies a little slower, until it is as far on its way in my picture as it is in his. From then on
/// it runs at real speed again, and ball and bat fit together whenever he strikes.
/// The whole way is worked out when it starts, so it can be asked for any moment, also for one that is still to come.
/// </summary>
internal sealed class OutgoingBall
{
    /// <summary>A guess that is this close to the truth is left alone.</summary>
    private const double CloseEnough = 0.001;
    private const double SoonestMeeting = 0.020;

    private double _hit, _start, _meet;
    private bool _slides, _isCorrected;
    // From _from on at _firstRate, from _easeAt on changing over to _rate for _ease seconds, from _lockAt on in his time.
    private double _from, _fromTime, _firstRate, _easeAt, _easeTime, _ease, _rate, _lockAt;

    /// <summary>At the moment that was asked for last.</summary>
    public double Rate { get; private set; } = 1.0;

    /// <summary>In the friend's time at the moment that was asked for last.</summary>
    public bool IsLocked { get; private set; }

    /// <summary>When his picture of this ball started, in my time. NaN as long as that is only guessed.</summary>
    public double StartedForHim => _isCorrected ? _start : double.NaN;

    /// <summary>The ball time at which both pictures should agree: shortly after it landed, at the latest shortly before he usually strikes.</summary>
    public static double MeetTime(double lands, double usualContact) => Math.Max(lands + 0.020, usualContact - 0.040);

    /// <param name="roundTrip">From my hit to when I can see that his picture of this ball starts.</param>
    /// <param name="meetTime">Ball time by which it should be in his time.</param>
    /// <param name="doSlide">False for a ball that he can't strike anyway: it flies on at real speed.</param>
    public void Start(double shownHit, double roundTrip, double meetTime, bool doSlide)
    {
        _hit = shownHit;
        _start = shownHit + (roundTrip > 0.0 ? roundTrip : 0.0);
        _meet = meetTime > SoonestMeeting ? meetTime : SoonestMeeting;
        _slides = doSlide;
        _isCorrected = false;
        Rate = 1.0;
        IsLocked = false;
        Plan(shownHit, 0.0, 1.0, Math.Min(TennisNumbers.FullFor, 0.3 * _meet));
    }

    /// <summary>Once, from the friend's stream: when his picture of the ball started, in my time.</summary>
    public void Correct(double shownStart, double shown)
    {
        if (_isCorrected || !_slides || double.IsNaN(shownStart))
        {
            return;
        }
        _isCorrected = true;
        if (shown >= _lockAt || Math.Abs(shownStart - _start) < CloseEnough)
        {
            return;
        }
        double time = Planned(shown, out double rate);
        // When his ball is ahead of mine already, mine doesn't jump there. It just isn't slowed any further.
        _start = Math.Max(shownStart, shown - time);
        Plan(shown, time, rate, Math.Max(0.0, _easeAt - shown));
    }

    public double BallTime(double shown)
    {
        if (!_slides)
        {
            return Math.Max(0.0, shown - _hit);
        }
        IsLocked = shown >= _lockAt;
        if (IsLocked)
        {
            Rate = 1.0;
            return shown - _start;
        }
        double time = Planned(shown, out double rate);
        Rate = rate;
        return Math.Max(0.0, time);
    }

    /// <summary>The other way round: when will my picture show this ball time? For sounds that have to start ahead.</summary>
    public double ShownAt(double ballTime)
    {
        if (!_slides)
        {
            return _hit + ballTime;
        }
        double early = _from, late = Math.Max(_from, _start + ballTime);
        if (late >= _lockAt)
        {
            return late;
        }
        // Not in his time yet then: it is shown before he could see it, somewhere between now and that moment.
        for (int i = 0; i < 40; i++)
        {
            double middle = (early + late) / 2.0;
            if (Planned(middle, out _) < ballTime)
            {
                early = middle;
            }
            else
            {
                late = middle;
            }
        }
        return late;
    }

    /// <summary>
    /// Goes on at the given rate for a while, eases to another one and keeps that, so that the ball time of the meeting
    /// is shown when his ball is there too.
    /// </summary>
    private void Plan(double shown, double ballTime, double rate, double wait)
    {
        _from = shown;
        _fromTime = ballTime;
        _firstRate = rate;
        _easeAt = shown + wait;
        _easeTime = ballTime + rate * wait;
        double time = _start + _meet - _easeAt, left = _meet - _easeTime;
        _ease = Math.Max(0.001, Math.Min(TennisNumbers.Ease, 0.5 * time));
        _rate = TennisNumbers.SlowestRate;
        if (time > _ease && left > 0.0)
        {
            _rate = Math.Max(TennisNumbers.SlowestRate, Math.Min(1.0, (left - rate * _ease / 2.0) / (time - _ease / 2.0)));
        }
        _lockAt = LockMoment(wait);
    }

    /// <summary>When the ball has lost its lead on his. It never comes for a ball that doesn't fly slower than his.</summary>
    private double LockMoment(double wait)
    {
        double lead = _fromTime - (_from - _start);
        if (lead <= 0.0)
        {
            return _from;
        }
        double after = lead + (_firstRate - 1.0) * wait;
        if (after <= 0.0)
        {
            return _from + lead / (1.0 - _firstRate);
        }
        double afterEase = after + ((_firstRate + _rate) / 2.0 - 1.0) * _ease;
        if (afterEase <= 0.0)
        {
            double slope = 1.0 - _firstRate, bend = (_rate - _firstRate) / (2.0 * _ease);
            return _easeAt + 2.0 * after / (slope + Math.Sqrt(Math.Max(0.0, slope * slope - 4.0 * bend * after)));
        }
        return _rate < 1.0 ? _easeAt + _ease + afterEase / (1.0 - _rate) : double.PositiveInfinity;
    }

    private double Planned(double shown, out double rate)
    {
        double since = shown - _easeAt;
        if (since <= 0.0)
        {
            rate = _firstRate;
            return _fromTime + _firstRate * (shown - _from);
        }
        if (since < _ease)
        {
            rate = _firstRate + (_rate - _firstRate) * since / _ease;
            return _easeTime + (_firstRate + rate) / 2.0 * since;
        }
        rate = _rate;
        return _easeTime + (_firstRate + _rate) / 2.0 * _ease + _rate * (since - _ease);
    }
}

/// <summary>
/// The gap between where my picture had the ball and where it really starts. The new ball starts at the old place and
/// slides onto its true way. A large gap stays a jump. Only the picture slides: the bat always meets the true ball.
/// </summary>
internal sealed class GapBlend
{
    private double _start;
    private V3 _gap;

    public void Start(double shown, V3 drawnBefore, V3 truePlace)
    {
        _start = shown;
        _gap = V3.Add(drawnBefore, truePlace, -1.0);
        if (!(_gap.Len <= TennisNumbers.MostBlend))
        {
            _gap = default;
        }
    }

    public V3 Add(double shown, V3 truePlace)
    {
        double u = (shown - _start) / TennisNumbers.Blend;
        return u >= 1.0 ? truePlace : V3.Add(truePlace, _gap, Fading(u));
    }

    /// <summary>From 1 at 0 softly down to 0 at 1.</summary>
    internal static double Fading(double u) => u <= 0.0 ? 1.0 : u >= 1.0 ? 0.0 : 1.0 - u * u * (3.0 - 2.0 * u);
}
