using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using BepInEx.Configuration;
using HundoBuddy;
using HundoBuddy.Prayers;
using Newtonsoft.Json.Linq;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>
/// The times of prayer: read from real answers of the three services (tests/Prayer/data, all about well-known cities), in
/// the weeks in which clocks change and where the sun hardly sets, looked up once a day, and told once.
/// </summary>
internal static class PrayerTests
{
    private static readonly Prayer[] Five = { Prayer.Fajr, Prayer.Dhuhr, Prayer.Asr, Prayer.Maghrib, Prayer.Isha };

    public static void Run()
    {
        ReadsRealAnswers();
        ClocksChange();
        FarNorth();
        BrokenAnswers();
        WhatIsDue();
        OnceADay();
        ToldAgain();
        Ways();
        WithoutInternet();
        TwoPlayers();
        Remembers();
        ClockOfThisPc();
        ClockApart();
        Addresses();
        Cities();
        Words();
        Sound();
        Settings();
    }

    private static string Data(string name)
    {
        using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Prayer." + name + ".json"));
        return reader.ReadToEnd();
    }

    private static List<PrayerDay> Days(string name) => PrayerAnswers.ReadTimes(Data(name));

    private static DateTimeOffset T(string text) => DateTimeOffset.ParseExact(text, "yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture);

    // ---------- Reading ----------

    private static void ReadsRealAnswers()
    {
        List<PrayerDay> days = Days("newyork-december");
        Check("prayer: a week and more is read", days.Count == 9 && days[1].Date == new DateTime(2026, 12, 28), $"{days.Count} days from {days[0].Date:d}");
        PrayerDay day = days[1];
        string five = string.Join(" ", Five.Select(p => day.At(p).ToString("HH:mm", CultureInfo.InvariantCulture)));
        Check("prayer: the five times of a day are the ones in the answer", five == "05:57 11:58 14:18 16:36 17:58", five);
        Check("prayer: sunrise isn't a prayer, but known", day.Sunrise == T("2026-12-28 07:19 -05:00"));
        Check("prayer: each time knows the clock it is by", day.At(Prayer.Asr).UtcDateTime == new DateTime(2026, 12, 28, 19, 18, 0));
    }

    /// <summary>The sun knows nothing of summer time: from one day to the next, a prayer moves by a few minutes at the most.</summary>
    private static void ClocksChange()
    {
        foreach ((string file, string change, int hours) in new[]
        {
            ("newyork-march", "2027-03-14", 1), ("newyork-november", "2027-11-07", -1), ("london-march", "2027-03-28", 1),
            ("cairo-april", "2027-04-30", 1), ("sydney-april", "2027-04-04", -1),
        })
        {
            List<PrayerDay> days = Days(file);
            DateTime date = DateTime.ParseExact(change, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            double most = 0;
            for (int i = 1; i < days.Count; i++)
            {
                most = Math.Max(most, Five.Max(p => Math.Abs((days[i].At(p) - days[i - 1].At(p)).TotalMinutes - 1440)));
            }
            PrayerDay before = days.Find(d => d.Date == date.AddDays(-1)), after = days.Find(d => d.Date == date);
            Check($"prayer: {file}: the prayers go on when the clock changes", days.Count >= 5 && most <= 4, $"at the most {most} minutes a day");
            Check($"prayer: {file}: and the clock on the wall is an hour off from that day on",
                Five.All(p => (after.At(p).Offset - before.At(p).Offset).TotalHours == hours)
                && Math.Abs((after.At(Prayer.Dhuhr).TimeOfDay - before.At(Prayer.Dhuhr).TimeOfDay).TotalMinutes - 60 * hours) <= 4);
        }
    }

    private static void FarNorth()
    {
        foreach (string file in new[] { "oslo-june", "umea-june", "fairbanks-june" })
        {
            List<PrayerDay> days = Days(file);
            bool ordered = days.Count >= 3 && days.All(d => Enumerable.Range(1, 5).All(i => d.All[i] > d.All[i - 1]));
            for (int i = 1; i < days.Count; i++)
            {
                ordered &= days[i].At(Prayer.Fajr) > days[i - 1].At(Prayer.Isha);
            }
            PrayerDay day = days[0];
            Check($"prayer: {file}: Isha after midnight belongs to the evening before", ordered && day.At(Prayer.Isha).Date == day.Date.AddDays(1),
                $"Maghrib {day.At(Prayer.Maghrib):dd HH:mm}, Isha {day.At(Prayer.Isha):dd HH:mm}");
        }
        Check("prayer: in Fairbanks the sun itself sets after midnight", Days("fairbanks-june").All(d => d.At(Prayer.Maghrib).Date == d.Date.AddDays(1)));
        List<PrayerDay> lulea = Days("lulea-december");
        Check("prayer: where the sun only just rises, Asr follows Dhuhr by a minute", lulea.Count == 9 && lulea.All(d => d.At(Prayer.Asr) == d.At(Prayer.Dhuhr).AddMinutes(1) && d.At(Prayer.Asr) < d.At(Prayer.Maghrib)), $"{lulea.Count} days");
        Check("prayer: and both are told there", PrayerRules.IsNow(lulea, lulea[1].At(Prayer.Dhuhr), out _, out Prayer noon) && noon == Prayer.Dhuhr
            && PrayerRules.IsNow(lulea, lulea[1].At(Prayer.Asr), out _, out Prayer after) && after == Prayer.Asr);
        foreach (string file in new[] { "tromso-june", "tromso-december" })
        {
            List<PrayerDay> days = Days(file);
            Check($"prayer: {file}: no sunrise, no made-up times", days != null && days.Count == 0);
        }
    }

    private static void BrokenAnswers()
    {
        foreach (string text in new[]
        {
            null, "", "Bad gateway", "<html>", "{", "[]", "{}", "[1]", "7", "\"text\"", "{\"data\":null}", "{\"data\":[]}", "{\"data\":[1,null,\"x\",[]]}", Data("no-answer"),
            "{\"data\":[{\"timings\":7,\"date\":{}}]}", "{\"data\":[{\"timings\":{},\"date\":7}]}", "{\"data\":[{\"timings\":{},\"date\":{\"gregorian\":{\"date\":\"28-12-2026\"}}}]}",
            new string('[', 100000),
        })
        {
            Check("prayer: no answer is no answer", PrayerAnswers.ReadTimes(text) == null, text == null ? "null" : text.Length > 40 ? text.Substring(0, 40) : text);
        }
        string good = Data("newyork-december");
        Check("prayer: a day with a broken time is left out, the others stay",
            PrayerAnswers.ReadTimes(good.Replace("2026-12-28T14:18:00-05:00", "14:18")).Select(d => d.Date.Day).SequenceEqual(new[] { 27, 29, 30, 31, 1, 2, 3, 4 }));
        Check("prayer: a day with another day's times is left out", PrayerAnswers.ReadTimes(good.Replace("\"28-12-2026\"", "\"25-12-2026\"")).Count == 8);
        Check("prayer: Asr before Dhuhr isn't taken for one after midnight",
            PrayerAnswers.ReadTimes(good.Replace("2026-12-28T14:18:00-05:00", "2026-12-28T11:40:00-05:00")).Count == 8);
        CultureInfo was = Thread.CurrentThread.CurrentCulture;
        try
        {
            foreach (string culture in new[] { "ar-SA", "fa-IR", "th-TH", "de-DE", "tr-TR" })
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo(culture);
                PrayerBook book = Kept(Days("newyork-december"), new DateTime(2026, 12, 28));
                string address = PrayerAnswers.Times(book.Place, new DateTime(2026, 12, 28), PrayerWay.Jafari, AsrTime.Hanafi);
                PrayerBook again = PrayerBook.Read(book.Write());
                Check($"prayer: also on a PC with another calendar and comma ({culture})", address.Contains("/from/27-12-2026/to/04-01-2027?latitude=40.71&longitude=-74.01&method=0&school=1&")
                    && address.EndsWith("&iso8601=true") && again.Days.Count == 9 && again.CheckedOn == new DateTime(2026, 12, 28) && again.Place.IsAt(book.Place), address);
            }
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = was;
        }
    }

    // ---------- What is due ----------

    private static void WhatIsDue()
    {
        List<PrayerDay> days = Days("newyork-december");
        foreach ((string clock, string due, string next) in new[]
        {
            ("2026-12-28 05:56", "", "Fajr 28"), ("2026-12-28 05:57", "Fajr 28", "Dhuhr 28"), ("2026-12-28 07:18", "Fajr 28", "Dhuhr 28"),
            ("2026-12-28 07:19", "", "Dhuhr 28"), ("2026-12-28 11:57", "", "Dhuhr 28"), ("2026-12-28 11:58", "Dhuhr 28", "Asr 28"),
            ("2026-12-28 14:17", "Dhuhr 28", "Asr 28"), ("2026-12-28 14:18", "Asr 28", "Maghrib 28"), ("2026-12-28 16:36", "Maghrib 28", "Isha 28"),
            ("2026-12-28 17:58", "Isha 28", "Fajr 29"), ("2026-12-28 23:10", "Isha 28", "Fajr 29"), ("2026-12-28 23:20", "", "Fajr 29"),
        })
        {
            DateTimeOffset now = T(clock + " -05:00");
            string isDue = PrayerRules.IsNow(days, now, out PrayerDay day, out Prayer prayer) ? $"{prayer} {day.Date.Day}" : "";
            string isNext = PrayerRules.Next(days, now, out day, out prayer) ? $"{prayer} {day.Date.Day}" : "";
            Check($"prayer: at {clock.Substring(11)} it is time for {(due == "" ? "none" : due)}", isDue == due && isNext == next, $"{isDue}, then {isNext}");
        }
        List<PrayerDay> oslo = Days("oslo-june");
        PrayerDay first = oslo[0];
        DateTimeOffset isha = first.At(Prayer.Isha);
        Check("prayer: Isha after midnight is still told", PrayerRules.IsNow(oslo, isha.AddMinutes(1), out PrayerDay of, out Prayer which) && which == Prayer.Isha && of.Date == first.Date);
        Check("prayer: in a night of two hours, Isha is told until Fajr", PrayerRules.IsNow(oslo, isha.AddMinutes(100), out of, out which) && which == Prayer.Isha && of.Date == first.Date
            && PrayerRules.IsNow(oslo, oslo[1].At(Prayer.Fajr), out of, out which) && which == Prayer.Fajr);
        Check("prayer: before the first known day nothing is due", !PrayerRules.IsNow(days, T("2026-12-20 12:40 -05:00"), out _, out _));
        Check("prayer: long after the last one neither", !PrayerRules.IsNow(days, T("2027-02-01 12:40 -05:00"), out _, out _)
            && !PrayerRules.Next(days, T("2027-02-01 12:40 -05:00"), out _, out _));
        Check("prayer: without any days nothing happens", !PrayerRules.IsNow(new List<PrayerDay>(), T("2026-12-28 12:40 -05:00"), out _, out _));
        // Second by second through a night with a change of the clock: each prayer is due once, in order.
        foreach (string file in new[] { "newyork-march", "newyork-november", "london-march", "sydney-april", "oslo-june", "umea-june", "fairbanks-june" })
        {
            days = Days(file);
            var told = new List<string>();
            var late = new List<double>();
            for (DateTimeOffset now = days[0].At(Prayer.Fajr).AddHours(-1); now < days[days.Count - 1].At(Prayer.Isha).AddHours(1); now = now.AddSeconds(20))
            {
                if (PrayerRules.IsNow(days, now.ToOffset(TimeSpan.FromHours(3)), out PrayerDay day, out Prayer prayer) && !told.Contains($"{day.Date:MMdd} {prayer}"))
                {
                    told.Add($"{day.Date:MMdd} {prayer}");
                    late.Add((now - day.At(prayer)).TotalSeconds);
                }
            }
            var all = days.SelectMany(d => Five.Select(p => $"{d.Date:MMdd} {p}")).ToList();
            Check($"prayer: {file}: each of {all.Count} prayers is told once, in order and on time", told.SequenceEqual(all) && late.Max() < 20, $"{told.Count} told");
        }
    }

    // ---------- Looking them up ----------

    private sealed class Answer : IPrayerAnswer
    {
        public bool IsDone { get; set; }
        public string Text { get; set; }
        public DateTimeOffset? Clock { get; set; }
        public bool IsDropped;
        public void Drop() => IsDropped = true;
    }

    /// <summary>The times service for one PC: answers with what is asked for, a little later.</summary>
    private sealed class Service
    {
        public readonly List<string> Asked = new();
        public readonly List<Answer> Answers = new();
        public bool IsDown;
        public TimeSpan Offset = TimeSpan.FromHours(-5);
        public DateTimeOffset? Clock;

        public IPrayerAnswer Ask(string address)
        {
            Asked.Add(address);
            var answer = new Answer { Text = IsDown ? null : Make(address), Clock = Clock };
            Answers.Add(answer);
            return answer;
        }

        private string Make(string address)
        {
            string[] parts = address.Split('/', '?');
            DateTime from = Day(parts[Array.IndexOf(parts, "from") + 1]), to = Day(parts[Array.IndexOf(parts, "to") + 1]);
            var data = new JArray();
            for (DateTime day = from; day <= to; day = day.AddDays(1))
            {
                var times = new JObject();
                double[] at = { 6.5, 8, 12.5, address.Contains("school=1") ? 15.5 : 14.8, 17.1, 18.5 };
                for (int i = 0; i < at.Length; i++)
                {
                    times[PrayerDay.Names[i]] = PrayerAnswers.Write(new DateTimeOffset(day.AddHours(at[i]), Offset));
                }
                data.Add(new JObject { ["timings"] = times, ["date"] = new JObject { ["gregorian"] = new JObject { ["date"] = day.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) } } });
            }
            return new JObject { ["code"] = 200, ["data"] = data }.ToString();
        }

        private static DateTime Day(string text) => DateTime.ParseExact(text, "dd-MM-yyyy", CultureInfo.InvariantCulture);
    }

    private static readonly PrayerPlace London = PrayerPlace.Make("London", 51.5085, -0.1257), NewYork = PrayerPlace.Make("New York", 40.71, -74.01);

    private static PrayerBook Kept(List<PrayerDay> days, DateTime on)
    {
        var book = new PrayerBook();
        book.Move(NewYork);
        book.Checked(on, PrayerWay.Automatic, AsrTime.Standard, days);
        return book;
    }

    /// <summary>Plays for so long, second by second, and is told about prayers.</summary>
    private static void Play(PrayerKeeper keeper, PrayerBook book, Service service, DateTimeOffset from, double hours, List<string> told = null,
        PrayerWay way = PrayerWay.Automatic, AsrTime asr = AsrTime.Standard)
    {
        double start = (from - T("2026-01-01 00:00 +00:00")).TotalSeconds;
        for (double second = 0; second < hours * 3600; second += 5)
        {
            DateTimeOffset now = from.AddSeconds(second);
            keeper.Tick(start + second, now, way, asr);
            service.Answers.ForEach(a => a.IsDone = true);
            if (book.IsDue(now, out PrayerDay day, out Prayer prayer))
            {
                book.Told(day, prayer);
                told?.Add($"{day.Date.Day} {prayer} {now:HH:mm}");
            }
        }
    }

    private static void OnceADay()
    {
        var service = new Service();
        string file = "";
        var book = new PrayerBook();
        book.Move(NewYork);
        var told = new List<string>();
        int saved = 0;
        // Five starts of the game on one day. Each begins with what is in the file.
        foreach (string clock in new[] { "2026-12-28 09:00", "2026-12-28 10:30", "2026-12-28 13:00", "2026-12-28 17:00", "2026-12-28 21:00" })
        {
            var keeper = new PrayerKeeper(book, service.Ask, () => saved++);
            Play(keeper, book, service, T(clock + " -05:00"), 1, told);
            file = book.Write();
            book = PrayerBook.Read(file);
        }
        Check("prayer: five starts on one day look them up once", service.Asked.Count == 1 && saved == 1, $"asked {service.Asked.Count} times");
        Check("prayer: and each prayer is told once", string.Join(", ", told) == "28 Dhuhr 13:00, 28 Asr 17:00, 28 Maghrib 17:06, 28 Isha 21:00", string.Join(", ", told));
        var next = new PrayerKeeper(book, service.Ask, () => saved++);
        told.Clear();
        Play(next, book, service, T("2026-12-29 14:00 -05:00"), 2, told);
        Check("prayer: on the next day they are looked up again, once", service.Asked.Count == 2 && service.Asked[1].Contains("/from/28-12-2026/to/05-01-2027?"));
        Check("prayer: who comes on in the middle of one is told that it began", string.Join(", ", told) == "29 Dhuhr 14:00, 29 Asr 14:48", string.Join(", ", told));
        told.Clear();
        Play(next, book, service, T("2026-12-30 17:00 -05:00"), 60, told);
        Check("prayer: through three midnights in one go: each day once", service.Asked.Count == 6, $"asked {service.Asked.Count} times in all");
        Check("prayer: and every prayer in them, once and on time",
            told.Count == 13 && told.Distinct().Count() == 13 && told[0] == "30 Asr 17:00" && told[1] == "30 Maghrib 17:06" && told[3] == "31 Fajr 06:30", string.Join(", ", told));
        Play(next, book, service, T("2027-01-02 05:00 -05:00"), 0.1, null, PrayerWay.Egypt);
        Check("prayer: another way of calculating counts at once", service.Asked.Count == 7 && service.Asked[6].Contains("&method=5&"), service.Asked.Last());
        Play(next, book, service, T("2027-01-02 05:10 -05:00"), 0.1, null, PrayerWay.Egypt, AsrTime.Hanafi);
        Check("prayer: so does the Hanafi Asr", service.Asked.Count == 8 && service.Asked[7].Contains("school=1") && book.Find(new DateTime(2027, 1, 2)).At(Prayer.Asr).Hour == 15);
        book.Move(London);
        service.Offset = TimeSpan.Zero;
        Check("prayer: another city forgets the times of the one before", book.Days.Count == 0 && book.CheckedOn == null);
        Play(next, book, service, T("2027-01-02 11:00 +00:00"), 0.1, null, PrayerWay.Egypt, AsrTime.Hanafi);
        Check("prayer: and looks up its own", service.Asked.Count == 9 && service.Asked[8].Contains("latitude=51.51&longitude=-0.13") && book.Days.Count == 9);
        book.Move(PrayerPlace.Make("London, again", 51.51, -0.13));
        Check("prayer: the same place under another name doesn't", book.Days.Count == 9 && book.CheckedOn != null);

        // You move while the answer is on its way.
        var slow = new Service();
        var moving = new PrayerBook();
        moving.Move(NewYork);
        var keeps = new PrayerKeeper(moving, slow.Ask, () => { });
        DateTimeOffset at = T("2027-01-02 11:00 -05:00");
        keeps.Tick(1, at, PrayerWay.Automatic, AsrTime.Standard);
        keeps.Tick(2, at, PrayerWay.Automatic, AsrTime.Standard);
        moving.Move(London);
        slow.Answers[0].IsDone = true;
        keeps.Tick(3, at, PrayerWay.Automatic, AsrTime.Standard);
        Check("prayer: an answer for the place you have left isn't used", slow.Asked.Count == 2 && moving.Days.Count == 0 && slow.Answers[0].IsDropped && slow.Asked[1].Contains("latitude=51.51"));
        keeps.Drop();
        Check("prayer: the end of the session drops what was asked", slow.Answers[1].IsDropped && !keeps.IsAsking);
        keeps = new PrayerKeeper(moving, slow.Ask, () => { });
        keeps.Wait(100);
        keeps.Tick(50, at, PrayerWay.Automatic, AsrTime.Standard);
        int early = slow.Asked.Count;
        keeps.Tick(101, at, PrayerWay.Automatic, AsrTime.Standard);
        Check("prayer: it waits while you turn a switch", early == 2 && slow.Asked.Count == 3);
        SwitchesInARow();
    }

    private static void WithoutInternet()
    {
        var service = new Service();
        var book = new PrayerBook();
        book.Move(NewYork);
        var keeper = new PrayerKeeper(book, service.Ask, () => { });
        Play(keeper, book, service, T("2026-12-28 20:00 -05:00"), 0.1);
        service.IsDown = true;
        int before = service.Asked.Count;
        var told = new List<string>();
        Play(keeper, book, service, T("2026-12-29 06:00 -05:00"), 14, told);
        int tries = service.Asked.Count - before;
        Check("prayer: a day without internet goes by the times of the day before", told.Count == 5 && book.CheckedOn == new DateTime(2026, 12, 28), string.Join(", ", told));
        Check("prayer: and tries again, ever more rarely", tries is >= 15 and <= 18 && keeper.Fails == tries, $"{tries} tries in 14 hours");
        service.IsDown = false;
        Play(keeper, book, service, T("2026-12-29 20:00 -05:00"), 3);
        Check("prayer: until there is an answer", service.Asked.Count == before + tries + 1 && keeper.Fails == 0 && book.CheckedOn == new DateTime(2026, 12, 29));
        service.IsDown = true;
        told.Clear();
        Play(keeper, book, service, T("2027-01-07 06:00 -05:00"), 14, told);
        Check("prayer: after more than a week without it says nothing rather than something wrong", told.Count == 0 && !book.Has(new DateTime(2027, 1, 7)));
        Check("prayer: the first try is after a minute", PrayerRules.RetryAfter(1) == 60 && PrayerRules.RetryAfter(2) == 300 && PrayerRules.RetryAfter(3) == 900 && PrayerRules.RetryAfter(50) == 3600);
        service = new Service { Clock = T("2026-12-28 20:00 -05:00") };
        book = new PrayerBook();
        book.Move(NewYork);
        keeper = new PrayerKeeper(book, service.Ask, () => { });
        Play(keeper, book, service, T("2026-12-28 21:00 -05:00"), 0.01);
        Check("prayer: a PC's clock that is an hour fast is noticed", keeper.Ahead.TotalMinutes is >= 60 and < 60.2 && book.Ahead == 60, $"{keeper.Ahead}");
        Check("prayer: a minute isn't worth a word", Ahead("2026-12-28 20:01") == TimeSpan.Zero && Ahead("2026-12-28 19:59") == TimeSpan.Zero && Ahead("2026-12-28 19:30").TotalMinutes == -30);

        static TimeSpan Ahead(string clock)
        {
            var book = new PrayerBook();
            book.Move(NewYork);
            var keeper = new PrayerKeeper(book, _ => null, () => { });
            keeper.Take(new DateTime(2026, 12, 28), PrayerWay.Automatic, AsrTime.Standard, new List<PrayerDay>(), T("2026-12-28 20:00 -05:00"), T(clock + " -05:00"));
            return keeper.Ahead;
        }
    }

    /// <summary>One press a second through all the ways, while an answer is on its way each time.</summary>
    private static void SwitchesInARow()
    {
        var service = new Service();
        var book = new PrayerBook();
        book.Move(NewYork);
        var keeper = new PrayerKeeper(book, service.Ask, () => { });
        DateTimeOffset now = T("2026-12-28 20:00 -05:00");
        double second = 0;
        keeper.Tick(second, now, PrayerWay.Jafari, AsrTime.Standard);
        foreach (PrayerWay way in Enum.GetValues(typeof(PrayerWay)))
        {
            keeper.Wait(second + 5);
            service.Answers.ForEach(a => a.IsDone = true);
            keeper.Tick(++second, now, way, AsrTime.Standard);
        }
        Check("prayer: stepping through all the ways asks nothing", service.Asked.Count == 1, $"asked {service.Asked.Count} times");
        keeper.Tick(second + 6, now, PrayerWay.Jordan, AsrTime.Standard);
        Check("prayer: only the one where you stop", service.Asked.Count == 2 && service.Asked[1].Contains("&method=23&"));
    }

    /// <summary>A prayer that you were told about too early comes again at its right time.</summary>
    private static void ToldAgain()
    {
        var service = new Service();
        var book = new PrayerBook();
        book.Move(NewYork);
        var keeper = new PrayerKeeper(book, service.Ask, () => { });
        var told = new List<string>();
        Play(keeper, book, service, T("2026-12-28 14:00 -05:00"), 1, told);
        Play(keeper, book, service, T("2026-12-28 15:00 -05:00"), 1, told, PrayerWay.Automatic, AsrTime.Hanafi);
        Check("prayer: who switches to the Hanafi Asr after the standard one is told again at its time", string.Join(", ", told) == "28 Dhuhr 14:00, 28 Asr 14:48, 28 Asr 15:30", string.Join(", ", told));
        told.Clear();
        Play(keeper, book, service, T("2026-12-28 17:06 -05:00"), 0.02, told, PrayerWay.Automatic, AsrTime.Hanafi);
        Play(keeper, book, service, T("2026-12-28 17:04 -05:00"), 0.2, told, PrayerWay.Automatic, AsrTime.Hanafi);
        Check("prayer: a clock that is set back by two minutes doesn't tell twice", told.Count == 1, string.Join(", ", told));
        Play(keeper, book, service, T("2026-12-28 16:06 -05:00"), 1.2, told, PrayerWay.Automatic, AsrTime.Hanafi);
        Check("prayer: a clock that was an hour fast tells again at the right time", told.Count == 2 && told[1] == "28 Maghrib 17:06", string.Join(", ", told));
        book.Leave(new DateTime(2026, 12, 28));
        PrayerBook again = PrayerBook.Read(book.Write());
        Check("prayer: without a city nothing is looked up or told, also after a new start", book.Place == null && again.Place == null && again.LeftOn == new DateTime(2026, 12, 28)
            && !again.NeedsCheck(new DateTime(2026, 12, 29), PrayerWay.Automatic, AsrTime.Standard) && !again.IsDue(T("2026-12-28 17:10 -05:00"), out _, out _));
        again.Move(London);
        Check("prayer: until there is one", again.LeftOn == null && again.NeedsCheck(new DateTime(2026, 12, 28), PrayerWay.Automatic, AsrTime.Standard));
    }

    /// <summary>The service itself would take the authority that is nearest on the map.</summary>
    private static void Ways()
    {
        foreach ((string country, PrayerWay way) in new[]
        {
            ("DE", PrayerWay.MuslimWorldLeague), ("AT", PrayerWay.MuslimWorldLeague), ("GB", PrayerWay.MuslimWorldLeague), ("AU", PrayerWay.MuslimWorldLeague), (null, PrayerWay.MuslimWorldLeague),
            ("FR", PrayerWay.France), ("US", PrayerWay.NorthAmerica), ("CA", PrayerWay.NorthAmerica), ("EG", PrayerWay.Egypt), ("SA", PrayerWay.Makkah), ("TR", PrayerWay.Turkey), ("PK", PrayerWay.Karachi),
        })
        {
            Check($"prayer: the usual way in {country ?? "an unknown country"}", PrayerWays.For(PrayerWay.Automatic, country) == way && PrayerWays.For(PrayerWay.Jafari, country) == PrayerWay.Jafari);
        }
        var service = new Service();
        var book = new PrayerBook();
        book.Move(PrayerPlace.Make("Berlin", 52.52, 13.41, "de"));
        book = PrayerBook.Read(book.Write());
        Play(new PrayerKeeper(book, service.Ask, () => { }), book, service, T("2026-12-28 14:00 +01:00"), 0.1);
        Check("prayer: the country is remembered, and counts", book.Place.Country == "DE" && service.Asked.Single().Contains("&method=3&"));
        Check("prayer: both services that know cities say the country", PrayerAnswers.ReadCities(Data("cities-london"))[1].Country == "CA"
            && PrayerAnswers.ReadHere("{\"city\":\"Paris\",\"country\":\"France\",\"country_code\":\"FR\",\"latitude\":\"48.85\",\"longitude\":\"2.35\"}").Country == "FR");
        foreach (string address in new[] { "http://127.0.0.1:9/x", "file:///C:/x", "ftp://127.0.0.1/x", "", "https://" })
        {
            var web = new PrayerWeb(address);
            Check("prayer: only encrypted addresses are asked, and a wrong one does no harm", SpinWait.SpinUntil(() => web.IsDone, 5000) && web.Text == null && web.Clock == null, address);
            web.Drop();
        }
    }

    /// <summary>Two PCs in two countries, in one session: each goes by its own.</summary>
    private static void TwoPlayers()
    {
        Service one = new(), two = new() { Offset = TimeSpan.Zero };
        PrayerBook mine = new(), theirs = new();
        mine.Move(NewYork);
        theirs.Move(London);
        List<string> toMe = new(), toThem = new();
        DateTimeOffset begin = T("2026-12-28 12:00 -05:00");
        Play(new PrayerKeeper(mine, one.Ask, () => { }), mine, one, begin, 3, toMe);
        Play(new PrayerKeeper(theirs, two.Ask, () => { }), theirs, two, begin.ToOffset(TimeSpan.Zero), 3, toThem);
        Check("prayer: in the same three hours each player is told by their own clock", string.Join(", ", toMe) == "28 Dhuhr 12:30, 28 Asr 14:48"
            && string.Join(", ", toThem) == "28 Asr 17:00, 28 Maghrib 17:06, 28 Isha 18:30", $"{string.Join(", ", toMe)} | {string.Join(", ", toThem)}");
        Check("prayer: and asks for their own city", one.Asked.Single().Contains("latitude=40.71") && two.Asked.Single().Contains("latitude=51.51"));
    }

    // ---------- The file ----------

    private static void Remembers()
    {
        PrayerBook book = Kept(Days("oslo-june"), new DateTime(2027, 6, 21));
        book.Apart = -60;
        book.Ahead = 3;
        book.Told(book.Days[0], Prayer.Isha);
        PrayerBook again = PrayerBook.Read(book.Write());
        Check("prayer: the file brings everything back", again.Write() == book.Write() && again.Days.Count == book.Days.Count && again.Days[0].At(Prayer.Isha).EqualsExact(book.Days[0].At(Prayer.Isha))
            && again.Place.Name == "New York" && again.Apart == -60 && again.Ahead == 3 && again.WasTold(again.Days[0], Prayer.Isha) && !again.WasTold(again.Days[1], Prayer.Isha));
        Check("prayer: and nothing is looked up again that day", !again.NeedsCheck(new DateTime(2027, 6, 21), PrayerWay.Automatic, AsrTime.Standard)
            && again.NeedsCheck(new DateTime(2027, 6, 22), PrayerWay.Automatic, AsrTime.Standard) && again.NeedsCheck(new DateTime(2027, 6, 20), PrayerWay.Automatic, AsrTime.Standard));
        for (int i = 0; i < 40; i++)
        {
            book.Told(book.Days[i % 4], (Prayer)(i % 5));
        }
        Check("prayer: it doesn't grow", book.Write().Length < 4000 && PrayerBook.Read(book.Write()).WasTold(book.Days[39 % 4], (Prayer)(39 % 5)));
        string text = again.Write();
        int broken = 0;
        for (int cut = 0; cut < text.TrimEnd().Length; cut += 7)
        {
            PrayerBook half = PrayerBook.Read(text.Substring(0, cut));
            broken += half.Place != null || half.Days.Count > 0 ? 1 : 0;
        }
        Check("prayer: half a file is no file", broken == 0);
        Check("prayer: a broken day in it is left out", PrayerBook.Read(text.Replace("\"date\": \"2027-06-21\"", "\"date\": \"2027-13-21\"")).Days.Count == 3);
        Check("prayer: without its day of checking everything is looked up again", PrayerBook.Read(text.Replace("checkedOn", "on")).NeedsCheck(new DateTime(2027, 6, 21), PrayerWay.Automatic, AsrTime.Standard));
        string folder = Path.Combine(Path.GetTempPath(), "HundoBuddyPrayer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "prayer.json");
            PrayerBook.Save(path, "1");
            PrayerBook.Save(path, text);
            Check("prayer: it is saved in place of the old one", File.ReadAllText(path) == text && Directory.GetFiles(folder).Length == 1);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    // ---------- Clocks ----------

    private static void ClockOfThisPc()
    {
        TimeZoneInfo zone = TimeZoneInfo.Local;
        var wrong = new List<string>();
        for (var utc = new DateTime(2026, 1, 1, 0, 30, 0, DateTimeKind.Utc); utc.Year < 2029; utc = utc.AddHours(1))
        {
            DateTimeOffset at = PcClock.At(new DateTimeOffset(utc));
            if (at.Offset != zone.GetUtcOffset(utc) || at.UtcDateTime != utc)
            {
                wrong.Add($"{utc:u} {at.Offset}");
            }
        }
        // Which zone it is stays out of the text: it says where this PC is.
        Check("prayer: this PC's clock is right in every hour of three years, summer and winter", wrong.Count == 0, $"{wrong.Count} wrong");
        Func<DateTime> was = PcClock.Utc;
        try
        {
            PcClock.Utc = () => new DateTime(2027, 3, 14, 12, 0, 1);
            Check("prayer: another day can be tried out", PcClock.Now.UtcDateTime == new DateTime(2027, 3, 14, 12, 0, 1) && PcClock.Today == PcClock.Now.Date);
        }
        finally
        {
            PcClock.Utc = was;
        }
        string text = PcClock.Text(DateTimeOffset.UtcNow);
        Check("prayer: a time is short and plain", text.Length is >= 4 and <= 14 && text.Any(char.IsDigit) && text.All(c => c is >= ' ' and <= '~'));
        Check("prayer: letters that the game may lack aren't used", PcClock.Readable("5:08\u202fPM") == "5:08 PM" && PcClock.Readable("17:08") == "17:08" && PcClock.Readable("5:08 م") == null
            && PcClock.Readable("") == null);
        Check("prayer: a web server's clock, fresh and out of its store",
            PrayerWeb.Read("Mon, 28 Dec 2026 19:42:25 GMT", null) == T("2026-12-28 19:42 +00:00").AddSeconds(25)
            && PrayerWeb.Read("Mon, 28 Dec 2026 19:42:25 GMT", "103") == T("2026-12-28 19:44 +00:00").AddSeconds(8)
            && PrayerWeb.Read("Mon, 28 Dec 2026 19:42:25 GMT", "x") == T("2026-12-28 19:42 +00:00").AddSeconds(25)
            && PrayerWeb.Read(null, null) == null && PrayerWeb.Read("yesterday", "5") == null);
    }

    private static void ClockApart()
    {
        List<PrayerDay> march = Days("newyork-march");
        TimeSpan winter = TimeSpan.FromHours(-5), summer = TimeSpan.FromHours(-4);
        Check("prayer: the clock of the same zone fits", PrayerRules.Apart(march, T("2027-03-13 15:00 -05:00"), winter) == TimeSpan.Zero && PrayerRules.Apart(march, T("2027-03-14 15:00 -04:00"), summer) == TimeSpan.Zero);
        Check("prayer: in the night of the change nothing is said",
            new[] { winter, summer, TimeSpan.FromHours(-6) }.All(o => PrayerRules.Apart(march, T("2027-03-14 01:59 -05:00"), o) == null && PrayerRules.Apart(march, T("2027-03-14 03:01 -04:00"), o) == null));
        Check("prayer: a PC that doesn't change to summer time is noticed", PrayerRules.Apart(march, T("2027-03-15 15:00 -04:00"), winter) == TimeSpan.FromHours(-1));
        Check("prayer: another country is noticed", PrayerRules.Apart(march, T("2027-03-15 15:00 -04:00"), TimeSpan.FromHours(2)) == TimeSpan.FromHours(6));
        Check("prayer: without days nothing can be said", PrayerRules.Apart(new List<PrayerDay>(), T("2027-03-15 15:00 -04:00"), winter) == null);
    }

    // ---------- Asking ----------

    private static void Addresses()
    {
        string address = PrayerAnswers.Times(PrayerPlace.Make("x", 21.422487, 39.826206), new DateTime(2027, 1, 1), PrayerWay.Makkah, AsrTime.Standard);
        Check("prayer: the address of the times", address == "https://api.aladhan.com/v1/calendar/from/31-12-2026/to/08-01-2027?latitude=21.42&longitude=39.83&method=4&school=0&iso8601=true", address);
        address = PrayerAnswers.City(" Al Ain & ä/?# ");
        Check("prayer: a typed name can't change the address", address.StartsWith("https://geocoding-api.open-meteo.com/v1/search?") && address.EndsWith("&name=Al%20Ain%20%26%20%C3%A4%2F%3F%23"), address);
        Check("prayer: a place is only known to a kilometre", London.Latitude == 51.51 && London.Longitude == -0.13);
        foreach ((double latitude, double longitude) in new[] { (51.63033, 0.00051), (51.6868, -0.00421), (0.00268, 32.04), (-0.001, -0.001) })
        {
            string there = PrayerAnswers.Times(PrayerPlace.Make("x", latitude, longitude), new DateTime(2027, 1, 1), PrayerWay.MuslimWorldLeague, AsrTime.Standard);
            Check("prayer: the service refuses a 0, so it is never asked for one", !there.Contains("itude=0&") && !there.Contains("itude=-0&"), there);
        }
        Check("prayer: nowhere is no place", PrayerPlace.Make("x", 91, 0) == null && PrayerPlace.Make("x", 0, 181) == null && PrayerPlace.Make("x", double.NaN, 0) == null
            && PrayerPlace.Make(" ", 1, 1) == null && PrayerPlace.Make(null, 1, 1) == null);
        // The numbers of the ways are the service's own.
        var theirs = JObject.Parse(Data("methods"))["data"].Children<JProperty>().Select(m => (int)m.Value["id"]).Where(id => id != 99).OrderBy(id => id);
        var ours = Enum.GetValues(typeof(PrayerWay)).Cast<PrayerWay>().Where(w => w != PrayerWay.Automatic).Select(w => (int)w - 1).OrderBy(id => id);
        Check("prayer: every way of calculating that the service knows is there", theirs.SequenceEqual(ours), string.Join(" ", ours));
    }

    private static void Cities()
    {
        List<PrayerPlace> cities = PrayerAnswers.ReadCities(Data("cities-london"));
        Check("prayer: a name brings its cities, the largest first", cities.Count == 3 && cities[0].Name == "London, England, United Kingdom" && cities[1].Name == "London, Ontario, Canada"
            && cities[0].IsAt(London), string.Join(" | ", cities.Select(c => c.Name)));
        Check("prayer: an unknown name brings none", PrayerAnswers.ReadCities(Data("cities-none")).Count == 0);
        Check("prayer: no answer isn't the same as none", PrayerAnswers.ReadCities(null) == null && PrayerAnswers.ReadCities("<html>") == null && PrayerAnswers.ReadCities("{\"error\":true,\"reason\":\"x\"}") == null);
        Check("prayer: parks and airports aren't cities",
            PrayerAnswers.ReadCities("{\"results\":[{\"name\":\"Park\",\"feature_code\":\"PRK\",\"latitude\":1,\"longitude\":1},{\"name\":\"Town\",\"latitude\":1,\"longitude\":1}]}").Single().Name == "Town");
        Check("prayer: a city that is its own country is named once",
            PrayerAnswers.ReadCities("{\"results\":[{\"name\":\"Singapore\",\"country\":\"Singapore\",\"admin1\":\"Singapore\",\"latitude\":1.3,\"longitude\":103.8}]}").Single().Name == "Singapore");
        Check("prayer: an old town in a city isn't asked about after the city", PrayerPlace.Make("x", 41.01, 28.98).IsNear(PrayerPlace.Make("y", 41.01, 28.95)) && !cities[0].IsNear(cities[1])
            && PrayerPlace.Make("x", 1, 179.99).IsNear(PrayerPlace.Make("y", 1, -179.99)));
        Check("prayer: a guess that only knows the country isn't used", PrayerAnswers.ReadHere(Data("here-vague")) == null
            && PrayerAnswers.ReadHere("{\"city\":\"London\",\"country\":\"United Kingdom\",\"accuracy\":1000,\"latitude\":\"51.5\",\"longitude\":\"-0.1\"}") == null);
        PrayerPlace here = PrayerAnswers.ReadHere("{\"city\":\"London\",\"region\":\"England\",\"country\":\"United Kingdom\",\"accuracy\":20,\"latitude\":\"51.5085\",\"longitude\":\"-0.1257\",\"timezone\":\"Europe\\/London\"}");
        Check("prayer: a good one is, with its numbers written as text", here != null && here.Name == "London, England, United Kingdom" && here.IsAt(London));
        Check("prayer: nonsense isn't", new[] { null, "", "x", "[]", "{}", "{\"city\":7}", "{\"city\":\"A\",\"latitude\":\"nil\",\"longitude\":\"nil\"}" }.All(t => PrayerAnswers.ReadHere(t) == null));
    }

    // ---------- Words, sound, settings ----------

    private static void Words()
    {
        List<PrayerDay> days = Days("newyork-december");
        string text = PrayerWords.Place("London <b>", days, new DateTime(2026, 12, 28), PrayerWay.NorthAmerica, false);
        Check("prayer: the question shows all five times", Five.All(p => text.Contains(p.ToString())) && text.EndsWith("Is this where you are?") && text.Contains("Way of calculating: ISNA, North America") && !text.Contains("<b>"), text.Replace("\n", " / "));
        Check("prayer: and says when the clock doesn't fit", PrayerWords.Place("London", days, new DateTime(2026, 12, 28), PrayerWay.NorthAmerica, true).Contains("another time zone"));
        Check("prayer: it can ask without times, too", PrayerWords.Place("London", null, new DateTime(2026, 12, 28), PrayerWay.NorthAmerica, false).Contains("can't be looked up")
            && PrayerWords.Place("Tromso", new List<PrayerDay>(), new DateTime(2026, 12, 28), PrayerWay.NorthAmerica, false).Contains("hardly rises or sets"));
        Check("prayer: the first question says what a yes does", PrayerWords.Question.StartsWith("Are you Muslim?") && PrayerWords.Question.Contains("internet") && PrayerWords.Question.Length < 330, $"{PrayerWords.Question.Length} letters");
        Check("prayer: a wrong clock", PrayerWords.WrongClock(TimeSpan.FromMinutes(60)).Contains("60 minutes fast") && PrayerWords.WrongClock(TimeSpan.FromMinutes(60)).Contains("too early")
            && PrayerWords.WrongClock(TimeSpan.FromMinutes(-5)).Contains("5 minutes slow") && PrayerWords.WrongClock(TimeSpan.FromHours(-30)).Contains("30 hours slow") && PrayerWords.WrongClock(TimeSpan.FromDays(3)).Contains("3 days fast"));
        DateTimeOffset asr = days[1].At(Prayer.Asr);
        Check("prayer: just begun and begun a while ago are said differently", PrayerTimes.Words(Prayer.Asr, asr, asr.AddSeconds(1)).StartsWith("It's time for Asr\n")
            && PrayerTimes.Words(Prayer.Asr, asr, asr.AddMinutes(40)).StartsWith("It's Asr time\n") && PrayerTimes.Words(Prayer.Asr, asr, asr.AddMinutes(40)).Contains("It began at "));
    }

    private static void Sound()
    {
        float[] sound = PrayerCall.Make();
        double most = sound.Max(s => Math.Abs((double)s));
        double steepest = 0;
        for (int i = 1; i < sound.Length; i++)
        {
            steepest = Math.Max(steepest, Math.Abs(sound[i] - sound[i - 1]));
        }
        Check("prayer: the tone is soft: no louder than a third, and without a click", most is > 0.3 and <= 0.35 && Math.Abs(sound[0]) < 0.001 && Math.Abs(sound[sound.Length - 1]) < 0.001 && steepest < 0.05,
            $"loudest {most:0.00}, steepest step {steepest:0.000}, {sound.Length / 48000.0:0.0} s");
        int early = sound.Take(48000 / 50).Count(s => Math.Abs(s) > 0.05);
        Check("prayer: nothing is struck: it swells", early == 0);
    }

    private static void Settings()
    {
        string path = Path.GetTempFileName();
        try
        {
            var config = new ConfigFile(path, false);
            PrayerTimes.Bind(config);
            string[] settings = TableTennisTests.Data("SETTINGS.md").Split('\n');
            var wrong = new List<string>();
            foreach (KeyValuePair<ConfigDefinition, ConfigEntryBase> setting in config)
            {
                string row = $"| `Prayer.{setting.Key.Key}` | `{setting.Value.DefaultValue}` |";
                if (!settings.Any(line => line.StartsWith(row)) || !OptionsPage.CanShow(setting.Value))
                {
                    wrong.Add(row);
                }
            }
            Check("prayer: every setting is in docs/SETTINGS.md and on the options page", config.Count == 3 && wrong.Count == 0, string.Join("; ", wrong));
            Check("prayer: nobody is taken for anything before they were asked", config[new ConfigDefinition("Prayer", "RemindMe")].BoxedValue.Equals(RemindMe.AskMe));
            string[] ways = Enum.GetNames(typeof(PrayerWay)).Select(n => OptionsPage.Choice(typeof(PrayerWay), n)).ToArray();
            Check("prayer: the first way is the usual one, and each has a name of its own", ways[0] == "Usual in your country" && ways.Distinct().Count() == ways.Length && ways.All(w => w.Length <= 28), string.Join(", ", ways));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
