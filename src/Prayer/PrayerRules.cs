using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace HundoBuddy.Prayers;

/// <summary>Whether you want to be told when it is time to pray.</summary>
internal enum RemindMe
{
    AskMe,
    No, // Between the two, so that nobody steps over Yes on the way to it.
    Yes,
}

/// <summary>From when on the shadow is long enough for Asr.</summary>
internal enum AsrTime
{
    [Description("Standard (Shafi'i, Maliki, Hanbali)")] Standard,
    Hanafi,
}

/// <summary>Whose angles of the sun count for Fajr and Isha. The numbers are those of the AlAdhan service, and one more.</summary>
internal enum PrayerWay
{
    [Description("Usual in your country")] Automatic = 0,
    [Description("Shia Ithna-Ashari, Qum")] Jafari = 1,
    [Description("Islamic Sciences, Karachi")] Karachi = 2,
    [Description("ISNA, North America")] NorthAmerica = 3,
    [Description("Muslim World League")] MuslimWorldLeague = 4,
    [Description("Umm al-Qura, Makkah")] Makkah = 5,
    [Description("Egypt")] Egypt = 6,
    [Description("Tehran")] Tehran = 8,
    [Description("Gulf region")] Gulf = 9,
    [Description("Kuwait")] Kuwait = 10,
    [Description("Qatar")] Qatar = 11,
    [Description("Singapore")] Singapore = 12,
    [Description("France")] France = 13,
    [Description("Diyanet, Turkey")] Turkey = 14,
    [Description("Russia")] Russia = 15,
    [Description("Moonsighting Committee")] Moonsighting = 16,
    [Description("Dubai")] Dubai = 17,
    [Description("JAKIM, Malaysia")] Malaysia = 18,
    [Description("Tunisia")] Tunisia = 19,
    [Description("Algeria")] Algeria = 20,
    [Description("Indonesia")] Indonesia = 21,
    [Description("Morocco")] Morocco = 22,
    [Description("Portugal")] Portugal = 23,
    [Description("Jordan")] Jordan = 24,
}

/// <summary>
/// Which way is the usual one in a country: that of its own authority where the list has one, and otherwise that of the
/// Muslim World League. Left alone, the service would take the authority that is nearest on the map. For Germany and
/// Austria that is the French one, which has Fajr 40 minutes later and Isha half an hour earlier than usual there.
/// </summary>
internal static class PrayerWays
{
    private static readonly Dictionary<string, PrayerWay> Own = new(StringComparer.Ordinal)
    {
        ["US"] = PrayerWay.NorthAmerica, ["CA"] = PrayerWay.NorthAmerica, ["EG"] = PrayerWay.Egypt, ["SA"] = PrayerWay.Makkah, ["IR"] = PrayerWay.Tehran,
        ["KW"] = PrayerWay.Kuwait, ["QA"] = PrayerWay.Qatar, ["AE"] = PrayerWay.Dubai, ["BH"] = PrayerWay.Gulf, ["OM"] = PrayerWay.Gulf,
        ["PK"] = PrayerWay.Karachi, ["IN"] = PrayerWay.Karachi, ["BD"] = PrayerWay.Karachi, ["AF"] = PrayerWay.Karachi,
        ["SG"] = PrayerWay.Singapore, ["MY"] = PrayerWay.Malaysia, ["BN"] = PrayerWay.Malaysia, ["ID"] = PrayerWay.Indonesia,
        ["FR"] = PrayerWay.France, ["TR"] = PrayerWay.Turkey, ["RU"] = PrayerWay.Russia, ["PT"] = PrayerWay.Portugal,
        ["TN"] = PrayerWay.Tunisia, ["DZ"] = PrayerWay.Algeria, ["MA"] = PrayerWay.Morocco, ["JO"] = PrayerWay.Jordan,
    };

    /// <param name="country">Its two letters, or null.</param>
    public static PrayerWay For(PrayerWay setting, string country) => setting != PrayerWay.Automatic ? setting
        : country != null && Own.TryGetValue(country, out PrayerWay own) ? own : PrayerWay.MuslimWorldLeague;
}

/// <summary>What is due, and what comes next. Pure, so all of it can be tried out without waiting for the sun.</summary>
internal static class PrayerRules
{
    /// <summary>Minutes. Up to here a prayer has only just begun.</summary>
    internal const double JustNow = 5;

    /// <summary>The prayer whose time it is now. False between sunrise and noon, and late in the night.</summary>
    public static bool IsNow(IReadOnlyList<PrayerDay> days, DateTimeOffset now, out PrayerDay day, out Prayer prayer)
    {
        day = null;
        prayer = default;
        foreach (PrayerDay one in days)
        {
            for (Prayer p = Prayer.Fajr; p <= Prayer.Isha; p++)
            {
                if (one.At(p) <= now && (day == null || one.At(p) > day.At(prayer)))
                {
                    day = one;
                    prayer = p;
                }
            }
        }
        return day != null && now < Ends(days, day, prayer);
    }

    /// <summary>Until when it makes sense to speak of it.</summary>
    internal static DateTimeOffset Ends(IReadOnlyList<PrayerDay> days, PrayerDay day, Prayer prayer)
    {
        switch (prayer)
        {
            case Prayer.Fajr:
                return day.Sunrise;
            case Prayer.Isha:
                DateTimeOffset evening = day.At(Prayer.Maghrib), morning = day.At(Prayer.Fajr).AddDays(1);
                foreach (PrayerDay other in days)
                {
                    if (other.Date == day.Date.AddDays(1))
                    {
                        morning = other.At(Prayer.Fajr);
                    }
                }
                // Half of the night. In a short one that is just after Isha has begun, or even before it.
                DateTimeOffset half = evening + TimeSpan.FromTicks((morning - evening).Ticks / 2), least = day.At(Prayer.Isha).AddHours(2);
                DateTimeOffset end = half > least ? half : least;
                return end < morning ? end : morning;
            default:
                return day.At(prayer + 1);
        }
    }

    /// <summary>The one that begins next. False when nothing is known that far ahead.</summary>
    public static bool Next(IReadOnlyList<PrayerDay> days, DateTimeOffset now, out PrayerDay day, out Prayer prayer)
    {
        day = null;
        prayer = default;
        foreach (PrayerDay one in days)
        {
            for (Prayer p = Prayer.Fajr; p <= Prayer.Isha; p++)
            {
                if (one.At(p) > now && (day == null || one.At(p) < day.At(prayer)))
                {
                    day = one;
                    prayer = p;
                }
            }
        }
        return day != null;
    }

    /// <summary>
    /// How far the PC's clock is ahead of the clock on the wall at the place whose times these are. Null when nothing can
    /// be said: without times, and in the hours around a change to summer or winter time there.
    /// </summary>
    /// <param name="pc">How far the PC's clock is ahead of UTC now.</param>
    public static TimeSpan? Apart(IReadOnlyList<PrayerDay> days, DateTimeOffset now, TimeSpan pc)
    {
        DateTimeOffset? before = null, after = null;
        foreach (PrayerDay day in days)
        {
            for (int i = 0; i < day.All.Count; i++)
            {
                DateTimeOffset time = day.All[i];
                if (time <= now && (before == null || time > before))
                {
                    before = time;
                }
                if (time > now && (after == null || time < after))
                {
                    after = time;
                }
            }
        }
        if ((before == null && after == null) || (before != null && after != null && before.Value.Offset != after.Value.Offset))
        {
            return null;
        }
        return pc - (before ?? after.Value).Offset;
    }

    /// <summary>Seconds until the next try, after so many that failed.</summary>
    public static double RetryAfter(int fails) => fails <= 1 ? 60 : fails == 2 ? 300 : fails == 3 ? 900 : 3600;
}
