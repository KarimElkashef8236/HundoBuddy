using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace HundoBuddy.Prayers;

/// <summary>
/// What is remembered on this PC, and nowhere else: your city, its times for the next days, on which day they were last
/// looked up, and which prayers you were told about already.
/// </summary>
internal sealed class PrayerBook
{
    private const int MostTold = 15; // Three days.
    private const string DayFormat = "yyyy-MM-dd";

    private static readonly CultureInfo Plain = CultureInfo.InvariantCulture;

    /// <summary>A PC's clock may be set back, or a time move, by this much without anybody being told twice.</summary>
    private static readonly TimeSpan Nudge = TimeSpan.FromMinutes(5);

    private readonly List<string> _told = new();

    public PrayerPlace Place { get; private set; }
    public PrayerWay Way { get; private set; }
    public AsrTime Asr { get; private set; }

    /// <summary>The day on this PC's calendar on which the times were last looked up.</summary>
    public DateTime? CheckedOn { get; private set; }

    public IReadOnlyList<PrayerDay> Days { get; private set; } = Array.Empty<PrayerDay>();

    /// <summary>Minutes. You have said that your PC's clock is right although it is that far from the one at your place.</summary>
    public int Apart { get; set; }

    /// <summary>Minutes that the PC's clock was fast when the times were last looked up. Then it says nothing about where you are.</summary>
    public int Ahead { get; set; }

    public bool Has(DateTime date) => Find(date) != null;

    public PrayerDay Find(DateTime date)
    {
        foreach (PrayerDay day in Days)
        {
            if (day.Date == date.Date)
            {
                return day;
            }
        }
        return null;
    }

    /// <summary>Another place. What was known about the one before is of no use there.</summary>
    public void Move(PrayerPlace place)
    {
        if (!place.IsAt(Place))
        {
            Days = Array.Empty<PrayerDay>();
            CheckedOn = null;
        }
        Place = place;
        LeftOn = null;
        Apart = 0;
    }

    /// <summary>The day on which you were last asked for your city and gave none.</summary>
    public DateTime? LeftOn { get; private set; }

    /// <summary>You aren't there, and it isn't known where you are.</summary>
    public void Leave(DateTime today)
    {
        LeftOn = today.Date;
        Place = null;
        Days = Array.Empty<PrayerDay>();
        CheckedOn = null;
        Apart = 0;
    }

    /// <summary>Once a day. And when you have moved, or want them worked out in another way.</summary>
    public bool NeedsCheck(DateTime today, PrayerWay way, AsrTime asr) => Place != null && (CheckedOn != today.Date || way != Way || asr != Asr);

    public void Checked(DateTime today, PrayerWay way, AsrTime asr, List<PrayerDay> days)
    {
        CheckedOn = today.Date;
        Way = way;
        Asr = asr;
        Days = days;
    }

    /// <summary>The prayer whose time it is, if you haven't been told yet.</summary>
    public bool IsDue(DateTimeOffset now, out PrayerDay day, out Prayer prayer)
    {
        Untell(now);
        return PrayerRules.IsNow(Days, now, out day, out prayer) && !WasTold(day, prayer);
    }

    public bool WasTold(PrayerDay day, Prayer prayer) => _told.Contains(Key(day, prayer));

    public void Told(PrayerDay day, Prayer prayer)
    {
        _told.Add(Key(day, prayer));
        while (_told.Count > MostTold)
        {
            _told.RemoveAt(0);
        }
    }

    /// <summary>
    /// Forgets that you were told about prayers which haven't begun. That is so when you were told too early: by the
    /// standard Asr although you pray the Hanafi one, by another way or city, or by a clock that was wrong.
    /// </summary>
    private void Untell(DateTimeOffset now) => _told.RemoveAll(told =>
    {
        int space = told.IndexOf(' ');
        return space < 0 || !TryDay(told.Substring(0, space), out DateTime date) || !Enum.TryParse(told.Substring(space + 1), out Prayer prayer)
            || (Find(date) is PrayerDay day && day.At(prayer) > now + Nudge);
    });

    private static string Key(PrayerDay day, Prayer prayer) => day.Date.ToString(DayFormat, Plain) + " " + prayer;

    // ---------- The file ----------

    internal string Write()
    {
        var days = new JArray();
        foreach (PrayerDay day in Days)
        {
            var times = new JArray();
            foreach (DateTimeOffset time in day.All)
            {
                times.Add(PrayerAnswers.Write(time));
            }
            days.Add(new JObject { ["date"] = day.Date.ToString(DayFormat, Plain), ["times"] = times });
        }
        var all = new JObject();
        if (Place != null)
        {
            all["city"] = Place.Name;
            all["latitude"] = Place.Latitude;
            all["longitude"] = Place.Longitude;
            all["country"] = Place.Country;
        }
        all["leftOn"] = LeftOn?.ToString(DayFormat, Plain);
        all["way"] = Way.ToString();
        all["asr"] = Asr.ToString();
        all["checkedOn"] = CheckedOn?.ToString(DayFormat, Plain);
        all["apart"] = Apart;
        all["ahead"] = Ahead;
        all["told"] = new JArray(_told);
        all["days"] = days;
        return all.ToString(Formatting.Indented) + "\n";
    }

    /// <summary>Takes from the text what can be read. Whatever is broken is left out, and looked up again.</summary>
    internal static PrayerBook Read(string text)
    {
        var book = new PrayerBook();
        if (PrayerAnswers.Parse(text) is not JObject all)
        {
            return book;
        }
        if (PrayerAnswers.Text(all, "city") is string city && PrayerAnswers.Number(all, "latitude") is double latitude
            && PrayerAnswers.Number(all, "longitude") is double longitude)
        {
            book.Place = PrayerPlace.Make(city, latitude, longitude, PrayerAnswers.Text(all, "country"));
        }
        foreach (JToken told in all["told"] as JArray ?? new JArray())
        {
            if (told.Type == JTokenType.String && book._told.Count < MostTold)
            {
                book._told.Add((string)told);
            }
        }
        if (book.Place == null)
        {
            book.LeftOn = TryDay(PrayerAnswers.Text(all, "leftOn"), out DateTime left) ? left : null;
            return book;
        }
        book.Apart = Minutes(all, "apart");
        book.Ahead = Minutes(all, "ahead");
        var days = new List<PrayerDay>();
        foreach (JToken one in all["days"] as JArray ?? new JArray())
        {
            if (one is not JObject day || !TryDay(PrayerAnswers.Text(day, "date"), out DateTime date) || day["times"] is not JArray times)
            {
                continue;
            }
            var read = new List<DateTimeOffset>();
            foreach (JToken time in times)
            {
                if (time.Type == JTokenType.String && PrayerAnswers.TryTime((string)time, out DateTimeOffset at))
                {
                    read.Add(at);
                }
            }
            if (PrayerDay.Make(date, read.ToArray()) is PrayerDay made)
            {
                days.Add(made);
            }
        }
        // Without all of these it isn't known what the times are, so they are looked up again.
        if (Enum.TryParse(PrayerAnswers.Text(all, "way"), out PrayerWay way) && Enum.TryParse(PrayerAnswers.Text(all, "asr"), out AsrTime asr)
            && TryDay(PrayerAnswers.Text(all, "checkedOn"), out DateTime checkedOn))
        {
            book.Checked(checkedOn, way, asr, days);
        }
        return book;
    }

    private static int Minutes(JObject from, string name) => (int)Math.Max(-1e6, Math.Min(1e6, PrayerAnswers.Number(from, name) ?? 0));

    private static bool TryDay(string text, out DateTime day) => DateTime.TryParseExact(text, DayFormat, Plain, DateTimeStyles.None, out day);

    /// <summary>Beside the old one first, so that a game that ends in the middle of it leaves one that is whole.</summary>
    internal static void Save(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string fresh = path + ".new";
        File.WriteAllText(fresh, text);
        if (File.Exists(path))
        {
            File.Replace(fresh, path, null);
        }
        else
        {
            File.Move(fresh, path);
        }
    }
}
