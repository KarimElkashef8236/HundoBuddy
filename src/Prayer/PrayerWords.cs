using System;
using System.Collections.Generic;
using System.Text;

namespace HundoBuddy.Prayers;

/// <summary>What the questions say.</summary>
internal static class PrayerWords
{
    public const string Question = "Are you Muslim?\n\nIf you are, HundoBuddy can tell you when it is time to pray. Your PC then looks up "
        + "your city, and once a day its prayer times, on the internet. You are asked this once, and no other player sees your answer.";

    /// <param name="days">Null when they couldn't be looked up.</param>
    /// <param name="way">How they were worked out.</param>
    /// <param name="isApart">The PC's clock is by another time zone than that city.</param>
    public static string Place(string name, List<PrayerDay> days, DateTime today, PrayerWay way, bool isApart)
    {
        var text = new StringBuilder();
        PrayerDay day = days?.Find(d => d.Date == today.Date);
        name = ChatText.Literal(name);
        if (day != null)
        {
            text.Append("Prayer times today in ").Append(name).Append(":\n\n");
            for (Prayer p = Prayer.Fajr; p <= Prayer.Isha; p++)
            {
                text.Append(p == Prayer.Fajr ? "" : p == Prayer.Asr ? ",\n" : ", ").Append(p).Append(' ').Append(PcClock.Text(day.At(p)));
            }
            text.Append("\nWay of calculating: ").Append(OptionsPage.Choice(typeof(PrayerWay), way.ToString())).Append("\n\n");
        }
        else
        {
            text.Append("You seem to be in ").Append(name).Append(days == null ? ". Its prayer times can't be looked up right now.\n\n"
                : ". The sun hardly rises or sets there now, so there are no prayer times for today.\n\n");
        }
        if (isApart)
        {
            text.Append("Your PC's clock is set to another time zone.\n");
        }
        return text.Append("Is this where you are?").ToString();
    }

    /// <param name="apart">Minutes that the PC's clock is ahead of the one there.</param>
    public static string Moved(string name, DateTimeOffset now, int apart) =>
        $"Your PC's clock says {PcClock.Text(now)}, but in {ChatText.Literal(name)} it is {PcClock.Text(now.AddMinutes(-apart))}.\n\nAre you still there?";

    public static string WrongClock(TimeSpan ahead)
    {
        double minutes = Math.Round(Math.Abs(ahead.TotalMinutes));
        string far = minutes < 90 ? $"{minutes:0} minutes" : minutes < 2880 ? $"{minutes / 60:0} hours" : $"{minutes / 1440:0} days";
        return $"Your PC's clock is {far} {(ahead > TimeSpan.Zero ? "fast" : "slow")}, so you are told about prayers too {(ahead > TimeSpan.Zero ? "early" : "late")}. "
            + "Windows can set it by itself: Settings, Time and language.";
    }
}
