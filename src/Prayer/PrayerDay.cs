using System;
using System.Collections.Generic;

namespace HundoBuddy.Prayers;

internal enum Prayer { Fajr, Dhuhr, Asr, Maghrib, Isha }

/// <summary>
/// When to pray on one day at one place. Each time is a moment, with the clock of that place beside it, so summer and
/// winter time and the PC's own time zone can't move it.
/// </summary>
internal sealed class PrayerDay
{
    /// <summary>What the times are called where they come from, in the order in which they are kept.</summary>
    internal static readonly string[] Names = { "Fajr", "Sunrise", "Dhuhr", "Asr", "Maghrib", "Isha" };

    private const int AtSunrise = 1, AtDhuhr = 2;
    private static readonly TimeSpan OneDay = TimeSpan.FromDays(1);

    private readonly DateTimeOffset[] _times;

    /// <summary>The day in the calendar of that place.</summary>
    public readonly DateTime Date;

    private PrayerDay(DateTime date, DateTimeOffset[] times)
    {
        Date = date;
        _times = times;
    }

    public DateTimeOffset Sunrise => _times[AtSunrise];

    public DateTimeOffset At(Prayer prayer) => _times[prayer == Prayer.Fajr ? 0 : (int)prayer + 1];

    /// <summary>In the order of Names.</summary>
    internal IReadOnlyList<DateTimeOffset> All => _times;

    /// <summary>
    /// Puts the times in order, or answers null when they can't be true.
    ///
    /// In a northern summer Isha comes after midnight, and is still told with the date of the evening. And where the sun
    /// doesn't rise or set for weeks, most of the times are one and the same. Nobody should be told to pray by those. Where it
    /// only just rises, Asr alone falls on the minute of Dhuhr. Then it follows a minute later.
    /// </summary>
    /// <param name="times">In the order of Names.</param>
    public static PrayerDay Make(DateTime date, DateTimeOffset[] times)
    {
        if (times == null || times.Length != Names.Length)
        {
            return null;
        }
        times = (DateTimeOffset[])times.Clone();
        if (Math.Abs((times[AtDhuhr].DateTime - date.Date.AddHours(12)).TotalHours) > 5)
        {
            return null; // Not of this day.
        }
        if (times[AtDhuhr + 1] == times[AtDhuhr])
        {
            times[AtDhuhr + 1] += TimeSpan.FromMinutes(1);
        }
        for (int i = AtDhuhr - 1; i >= 0; i--)
        {
            if (times[i] > times[i + 1])
            {
                times[i] -= OneDay;
            }
        }
        for (int i = AtDhuhr + 1; i < times.Length; i++)
        {
            if (times[i] < times[i - 1])
            {
                times[i] += OneDay;
            }
        }
        for (int i = 1; i < times.Length; i++)
        {
            if (times[i] <= times[i - 1])
            {
                return null;
            }
        }
        // From the first light of one day to the first light of the next, at the most.
        return times[times.Length - 1] - times[0] < OneDay ? new PrayerDay(date.Date, times) : null;
    }
}
