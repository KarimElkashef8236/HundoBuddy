using System;
using System.Collections.Generic;

namespace HundoBuddy.Prayers;

/// <summary>Something that was asked on the internet. An interface, so that the tests can be the internet.</summary>
internal interface IPrayerAnswer
{
    bool IsDone { get; }

    /// <summary>Null when there was none.</summary>
    string Text { get; }

    /// <summary>What time it is, as far as whoever answered knows. Null when they didn't say.</summary>
    DateTimeOffset? Clock { get; }

    void Drop();
}

/// <summary>
/// Looks up the times once a day: when the day on your PC's calendar is another one than that of the last time. However
/// often you start the game on one day, it isn't done again. When there is no answer it is tried a few more times, ever
/// more rarely, and until then the times that came with an earlier day count.
/// </summary>
internal sealed class PrayerKeeper
{
    /// <summary>How far a PC's clock may be off before it is worth a word.</summary>
    internal static readonly TimeSpan Slack = TimeSpan.FromMinutes(2);

    private readonly PrayerBook _book;
    private readonly Func<string, IPrayerAnswer> _ask;
    private readonly Action _changed;

    private IPrayerAnswer _answer;
    private PrayerPlace _for;
    private DateTime _day;
    private PrayerWay _way;
    private AsrTime _asr;
    private double _nextTry, _notBefore;

    /// <param name="ask">Gets an address.</param>
    /// <param name="changed">There is something new to save.</param>
    public PrayerKeeper(PrayerBook book, Func<string, IPrayerAnswer> ask, Action changed)
    {
        _book = book;
        _ask = ask;
        _changed = changed;
    }

    /// <summary>How many tries in a row brought nothing.</summary>
    public int Fails { get; private set; }

    /// <summary>How far your PC's clock is ahead of the right time. Known since the last time it was looked up.</summary>
    public TimeSpan Ahead { get; private set; }

    public bool IsAsking => _answer != null;

    /// <summary>Call it as often as you like.</summary>
    /// <param name="seconds">A clock that only runs forward.</param>
    /// <param name="now">The PC's.</param>
    /// <param name="way">As it is set.</param>
    public void Tick(double seconds, DateTimeOffset now, PrayerWay way, AsrTime asr)
    {
        if (_answer != null)
        {
            if (!_answer.IsDone)
            {
                return;
            }
            IPrayerAnswer answer = _answer;
            _answer = null;
            List<PrayerDay> days = PrayerAnswers.ReadTimes(answer.Text);
            if (days == null)
            {
                Fails++;
                _nextTry = seconds + PrayerRules.RetryAfter(Fails);
            }
            else if (_for.IsAt(_book.Place)) // Else you have moved meanwhile.
            {
                Take(_day, _way, _asr, days, answer.Clock, now);
            }
            answer.Drop();
        }
        way = PrayerWays.For(way, _book.Place?.Country);
        if (seconds >= _nextTry && seconds >= _notBefore && _book.NeedsCheck(now.Date, way, asr))
        {
            _for = _book.Place;
            _day = now.Date;
            _way = way;
            _asr = asr;
            _answer = _ask(PrayerAnswers.Times(_for, _day, way, asr));
        }
    }

    /// <summary>They have come, by this or by another way.</summary>
    /// <param name="way">Not Automatic, but the one that was asked for.</param>
    public void Take(DateTime day, PrayerWay way, AsrTime asr, List<PrayerDay> days, DateTimeOffset? clock, DateTimeOffset now)
    {
        Fails = 0;
        _nextTry = 0;
        Ahead = clock is DateTimeOffset right && (now - right).Duration() > Slack ? now - right : TimeSpan.Zero;
        _book.Checked(day, way, asr, days);
        _book.Ahead = (int)Ahead.TotalMinutes;
        _changed();
    }

    /// <summary>Not before this. For somebody who is still turning a switch.</summary>
    public void Wait(double until) => _notBefore = until;

    /// <summary>The session is over.</summary>
    public void Drop()
    {
        _answer?.Drop();
        _answer = null;
    }
}
