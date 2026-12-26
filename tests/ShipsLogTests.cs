using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using BepInEx.Configuration;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;
using Entry = HundoBuddy.LogBook.Entry;

namespace HundoBuddyTests;

/// <summary>The ship's log: what is written down, what two copies become when they are put together, and how it reads.</summary>
internal static class ShipsLogTests
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly Guid Ship = new("00112233-4455-6677-8899-aabbccddeeff");
    private static readonly Deed[] Deeds = (Deed[])Enum.GetValues(typeof(Deed));

    public static void Run()
    {
        Words();
        PlacesAndCreatures();
        Doubles();
        Together();
        Full();
        Short();
        Sums();
        AsMail();
        Broken();
        AsFile();
        Pages();
        Welcome();
        Depths();
        Places();
        Creatures();
        Hull();
        Rows();
        News();
        Evenings();
        Writers();
        Sailing();
        InAFrame();
        Members();
    }

    private static Entry Make(int since, Deed kind, int value = 0, string what = "", string place = "", params string[] names) =>
        new(since, since / 1200 + 1, kind, value, what, place, names);

    private static LogBook Book(params Entry[] entries)
    {
        var book = new LogBook(Ship);
        foreach (Entry entry in entries) book.Add(entry);
        return book;
    }

    private static string Read(LogBook book) => string.Join(" / ", book.Shown.Select(LogWords.Text));

    private static Entry Sample(System.Random random, int since)
    {
        Deed kind = Deeds[random.Next(Deeds.Length)];
        string[] places = { "dunes", "grandreef", "lostriver", "kelpforest" }, names = { "Anna", "Ben", "Cem" };
        string what = kind is Deed.ShipPlace or Deed.DivePlace ? places[random.Next(4)] : kind == Deed.Match ? "2-0-1-9.11" : kind == Deed.Creature ? "reaper" : "";
        return Make(since, kind, random.Next(1, 1500), what, random.Next(3) == 0 ? "" : places[random.Next(4)], names.Take(random.Next(1, 4)).ToArray());
    }

    // ---------- Words ----------

    private static void Words()
    {
        string Text(int since, Deed kind, int value = 0, string what = "", string place = "", params string[] names) =>
            LogWords.Text(Make(since, kind, value, what, place, names));

        Check("log: how it reads", Text(2, Deed.ShipDepth, 912, "", "lostriver", "Ben", "Anna") == "Anna and Ben took the Cyclops down to 912 m in the Lost River."
            && Text(2, Deed.Fires, 4, "", "", "Ben") == "Ben put out 4 fires on board."
            && Text(2, Deed.Fires, 1, "", "dunes", "Ben") == "Ben put out a fire on board in the Dunes."
            && Text(2, Deed.Creature, 12, "ghost", "grandreef", "Ben") == "A ghost leviathan came within 12 m of the Cyclops in the Grand Reef."
            && Text(2, Deed.Night, 63, "", "kelpforest", "Anna", "Ben") == "Anna and Ben slept on board 63 m down in the Kelp Forest."
            && Text(2, Deed.Lost, 340, "", "dunes") == "The Cyclops was lost 340 m down in the Dunes."
            && Text(2, Deed.Start, 0, "", "", "Anna") == "Anna began this log.");

        string wrong = "";
        var examples = new List<string>();
        foreach (Deed kind in Deeds)
        {
            for (int i = 0; i < 16; i++)
            {
                string what = kind is Deed.ShipPlace or Deed.DivePlace ? "void" : kind == Deed.Match ? "1-4-3-11.0-0.11-11.0-0.11-11.0-0.11-11.0" : kind == Deed.Creature ? "ampeel" : "";
                string[] names = (i & 8) == 0 ? new string[0] : new[] { "ben" };
                string text = Text(i & 1, kind, (i & 2) == 0 ? 0 : 42, what, (i & 4) == 0 ? "" : "dunes", names);
                if (i == 14 || i == 15) examples.Add(text);
                bool isGood = text.EndsWith(".") && !text.Contains("  ") && !text.Contains(" .") && !text.Contains(" ,")
                              && (char.IsUpper(text[0]) || char.IsDigit(text[0]) || text.StartsWith("ben")) && text.All(c => c < 127);
                if (!isGood) wrong += text + " | ";
            }
        }
        Check("log: every kind of entry makes a sentence, whatever is known about it", wrong == "", wrong);
        foreach (string example in examples.Distinct()) Console.WriteLine("      " + example);

        string dive = Text(1, Deed.DiveDepth, 300, "", "dunes", "Ben");
        Check("log: the depth of the ship is only what this log knows of it", dive == "Ben went down to 300 m in the Dunes, deeper than the Cyclops had been in this log so far.", dive);

        string nasty = Text(2, Deed.Died, 5, "", "", "<size=900>|\n\"x");
        Check("log: a strange name does no harm", !nasty.Contains("<size") && !nasty.Contains("\n") && nasty.Contains("900"), nasty);
    }

    private static void PlacesAndCreatures()
    {
        Check("log: the game's names for places are known", LogWords.PlaceOf("LostRiver_BonesField_Corridor") == "lostriver"
            && LogWords.PlaceOf("bloodKelpTwo") == "bloodkelp" && LogWords.PlaceOf("ILZChamber") == "inactivelavazone"
            && LogWords.PlaceOf("kooshZone") == "kooshzone" && LogWords.PlaceOf("crashedShip") == "crashedship"
            && LogWords.PlaceOf("unassigned") == "" && LogWords.PlaceOf("") == "" && LogWords.PlaceOf("_") == "" && LogWords.PlaceOf("Lifepod") == "");
        TechType[] attackers = { TechType.CrabSquid, TechType.Shocker, TechType.GhostLeviathan, TechType.GhostLeviathanJuvenile, TechType.ReaperLeviathan, TechType.SeaDragon };
        Check("log: there are words for everything that attacks a ship", attackers.All(one => LogWords.IsKnown(Deed.Creature, LogWords.CreatureOf(one)))
            && attackers.Select(LogWords.CreatureOf).Distinct().Count() == attackers.Length && LogWords.CreatureOf(TechType.Peeper) == null);
    }

    // ---------- The book ----------

    private static void Doubles()
    {
        LogBook book = Book(Make(1000, Deed.Start, 60, "", "", "Anna"), Make(1300, Deed.Start, 950, "", "", "Ben"),
            Make(5000, Deed.ShipDepth, 312, "", "dunes", "Anna", "Ben"), Make(5002, Deed.ShipDepth, 310, "", "dunes", "Anna", "Ben"),
            Make(6000, Deed.ShipDepth, 260), Make(9000, Deed.ShipPlace, 0, "dunes"), Make(9003, Deed.ShipPlace, 0, "dunes"),
            Make(9900, Deed.DivePlace, 0, "dunes"), Make(20000, Deed.Creature, 12, "reaper"), Make(20004, Deed.Creature, 9, "reaper"),
            Make(20010, Deed.Creature, 30, "ghost"), Make(30000, Deed.Creature, 20, "reaper"));
        Check("log: what two games saw is there once", book.Shown.Select(e => e.Since).SequenceEqual(new[] { 1000, 5000, 9000, 20000, 20010, 30000 }),
            string.Join(",", book.Shown.Select(e => e.Since)));

        LogBook fires = Book(Make(1000, Deed.Fires, 2, "", "dunes", "Ben"), Make(1100, Deed.Fires, 3, "", "dunes", "Anna"), Make(5000, Deed.Fires, 1, "", "", "Ben"));
        LogBook close = Book(Make(1000, Deed.CloseCall, 8, "", "dunes"), Make(1002, Deed.CloseCall, 9));
        LogBook late = Book(Make(1000, Deed.CloseCall, 8, "", "dunes"), Make(2300, Deed.CloseCall, 8, "", "grandreef"));
        Check("log: a close call is there once when everyone writes it at the same moment, but not when one does it later", close.Shown.Count == 1 && late.Shown.Count == 2);
        Check("log: two people at one fire are told together", Read(fires) == "Anna and Ben put out 5 fires on board in the Dunes. / Ben put out a fire on board.", Read(fires));

        // In an hour that is full already, you put out fires, weld outside, and put out more. Leaving the ship cuts that in two.
        LogBook busy = Book(Make(1000, Deed.ShipPlace, 0, "dunes"), Make(1100, Deed.DivePlace, 0, "grandreef"), Make(1200, Deed.ShipDepth, 300), Make(1300, Deed.Creature, 9, "reaper"));
        string rooms = "";
        foreach (Entry row in new[] { Make(1400, Deed.Fires, 2, "", "dunes", "Anna"), Make(1500, Deed.Fires, 3, "", "dunes", "Anna"), Make(1800, Deed.Fires, 1, "", "dunes", "Anna") })
        {
            rooms += busy.HasRoomFor(row) ? "y" : "n";
            if (busy.HasRoomFor(row)) busy.Add(row);
        }
        Check("log: more fires always fit into a line that is there, but not a new one", rooms == "yyn" && busy.Shown.Last().Value == 5, $"{rooms} {busy.Shown.Last().Value}");

        // The ship is lost, and you put back a backup from before that.
        LogBook back = Book(Make(6000, Deed.Start, 20), Make(7000, Deed.ShipPlace, 0, "dunes"), Make(8300, Deed.ShipDepth, 320), Make(8334, Deed.Lost, 300));
        string Kinds() => string.Join(",", back.Shown.Select(e => e.Kind));
        string all = Kinds();
        back.SetWorld(8340, false); string lost = Kinds();
        back.SetWorld(7500, true); string restored = Kinds(); bool again = back.IsNewShipDepth(320);
        back.SetWorld(8400, true); string later = Kinds(); bool once = back.IsNewShipDepth(320);
        back.SetWorld(9000, false); string gone = Kinds();
        back.SetWorld(100, true); bool isBefore = back.IsEmpty && back.IsWorthKeeping;
        Check("log: after going back to an older save the ship wasn't lost, and what came after that save hasn't happened",
            all == "Start,ShipPlace,ShipDepth,Lost" && lost == all && restored == "Start,ShipPlace" && again && later == "Start,ShipPlace,ShipDepth" && !once && gone == all && isBefore,
            $"{all} | {lost} | {restored} {again} | {later} {once} | {gone} | {isBefore}");

        LogBook deep = Book(Make(1, Deed.Start, 650));
        Check("log: a ship that was deep already isn't news", !deep.IsNewShipDepth(690) && deep.IsNewShipDepth(701) && !deep.IsNewDiveDepth(520));
        deep.Add(Make(10, Deed.DiveDepth, 930));
        Check("log: somebody was deeper than the ship", !deep.IsNewDiveDepth(1050) && deep.IsNewDiveDepth(1100) && deep.IsNewShipDepth(905));
    }

    private static void Together()
    {
        var random = new System.Random(11);
        bool same = true, enough = true;
        for (int round = 0; round < 60; round++)
        {
            var books = new[] { new LogBook(Ship), new LogBook(Ship), new LogBook(Ship) };
            for (int i = 0; i < 60; i++)
            {
                LogBook one = books[random.Next(3)];
                one.Add(Sample(random, random.Next(1, 40000)));
                one.AddMetres(random.Next(2) == 0 ? "Anna" : "Ben", random.Next(500));
                one.AddFires("Cem", random.Next(3));
                one.WasAt(random.Next(1500));
            }
            string[] mails = books.Select(book => book.ToMail(null, true)).ToArray();
            foreach (LogBook book in books)
            {
                foreach (string mail in mails.OrderBy(_ => random.Next()).Concat(mails.Take(1)))
                {
                    LogBook.TryReadMail(mail, out LogBook heard, out _);
                    book.Merge(heard);
                }
            }
            string first = Read(books[0]) + LogWords.Sums(books[0], 3) + LogWords.AtTheHelm(books[0]);
            same &= books.All(book => Read(book) + LogWords.Sums(book, 3) + LogWords.AtTheHelm(book) == first);
            enough &= books.All(book => books.All(other => !book.KnowsMoreThan(other)));
        }
        Check("log: everyone reads the same in the end, whatever the order", same);
        Check("log: then nobody has anything left to say", enough);

        LogBook mine = Book(Make(1, Deed.Start)), theirs = Book(Make(1, Deed.Start));
        Check("log: the same twice is no news", !mine.Merge(theirs) && !mine.KnowsMoreThan(theirs));
        theirs.AddMetres("Ben", 5);
        Check("log: a longer way is", theirs.KnowsMoreThan(mine) && !mine.KnowsMoreThan(theirs) && mine.Merge(theirs) && !mine.Merge(theirs));
    }

    private static void Full()
    {
        var book = new LogBook(Ship);
        book.Add(Make(1, Deed.Start, 60));
        book.Add(Make(2, Deed.ShipPlace, 0, "dunes"));
        for (int i = 0; i < 1000; i++) book.Add(Make(1000 + i * 4000, Deed.Night, 60, "", "", "Anna"));
        Check("log: a full one lets go of the oldest, but not of the first times", book.Shown.Count == LogBook.Most
            && book.Shown[0].Kind == Deed.Start && book.Shown[1].Kind == Deed.ShipPlace && book.Shown.Last().Since == 1000 + 999 * 4000);
        Check("log: something too old for a full one isn't news", !book.Add(Make(1500, Deed.Night, 60)));

        string[] names = Enumerable.Range(0, 4).Select(i => string.Concat(Enumerable.Repeat("\U0001F600", 11)) + i).ToArray();
        var large = new LogBook(Ship);
        for (int i = 0; i < LogBook.Most; i++) large.Add(new Entry(1000000000 + i * 4000 % 70000000, 99999, Deed.Night, 9999, "", "inactivelavazone", names));
        for (int i = 0; i < 40; i++) large.AddMetres(names[0].Substring(0, 20) + i, 1 << 30);
        string mail = large.ToMail(null, true);
        Check("log: the fullest one fits into a mail", mail.Length <= PeerMail.LongestText && MailCodec.IsPlain(mail) && large.Totals.Count == LogBook.MostTotals
            && large.Metres > 0, $"{mail.Length} letters");
        string usual = Book(Enumerable.Range(0, 100).Select(i => Make(1000 + i * 4000, Deed.Night, 60, "", "grandreef", "Anna", "Ben")).ToArray()).ToMail(null, true);
        Check("log: a usual one is a short mail", usual.Length < 40 * MailCodec.PieceLength / 4, $"{usual.Length} letters");
    }

    /// <summary>Ten hours in which something happens every ten seconds.</summary>
    private static void Short()
    {
        var random = new System.Random(5);
        var book = new LogBook(Ship);
        book.Add(Make(1, Deed.Start, 60));
        for (int now = 10; now < 36000; now += 10)
        {
            Entry entry = Sample(random, now);
            if (!(entry.Kind is Deed.CloseCall or Deed.Lost or Deed.Distance or Deed.Start) && book.HasRoomFor(entry)) book.Add(entry);
        }
        int Most(bool deaths) => book.Shown.Max(one =>
            book.Shown.Count(other => other.Since >= one.Since && other.Since < one.Since + LogBook.Hour && (deaths || other.Kind != Deed.Died)));
        Check("log: never more than a few entries in an hour", Most(false) <= 5 && Most(true) <= 8 && book.Shown.Count > 20,
            $"at most {Most(false)}, with deaths {Most(true)}, {book.Shown.Count} in ten hours");

        LogBook busy = Book(Make(1000, Deed.Died, 1, "", "", "A"), Make(1100, Deed.Died, 1, "", "", "B"), Make(1200, Deed.ShipDepth, 200), Make(1300, Deed.ShipDepth, 300), Make(1400, Deed.ShipDepth, 500));
        Check("log: a lost ship is always written down", busy.HasRoomFor(Make(1500, Deed.Lost)) && busy.HasRoomFor(Make(1500, Deed.CloseCall, 5)) && !busy.HasRoomFor(Make(1500, Deed.ShipDepth, 700)));
        LogBook sad = Book(Make(1000, Deed.Died, 6), Make(1400, Deed.Died, 30), Make(1800, Deed.Died, 28), Make(2200, Deed.Died, 22), Make(2600, Deed.Died, 21));
        Check("log: whoever died five times this hour still reads who pulled them out", sad.HasRoomFor(Make(2700, Deed.PulledOut, 12)) && !sad.HasRoomFor(Make(3600, Deed.Died, 5)) && !sad.HasRoomFor(Make(3600, Deed.ShipDepth, 700)),
            $"{sad.Shown.Count} deaths");
        Check("log: small things wait for a quiet hour", !Book(Make(1000, Deed.ShipDepth, 200), Make(1001, Deed.ShipDepth, 300), Make(1002, Deed.ShipDepth, 500)).HasRoomFor(Make(1100, Deed.ShipPlace, 0, "dunes")));
        LogBook met = Book(Make(1000, Deed.Creature, 9, "crabsquid"), Make(1000, Deed.Creature, 9, "reaper"));
        Check("log: a crabsquid is a story once, a leviathan once an hour", !met.HasRoomFor(Make(90000, Deed.Creature, 9, "crabsquid"))
            && met.HasRoomFor(Make(90000, Deed.Creature, 9, "reaper")) && !met.HasRoomFor(Make(4000, Deed.Creature, 9, "reaper")));
        LogBook hung = Book(Make(1000, Deed.Picture, 0, "", "", "Ben"));
        Check("log: one entry for a wall full of pictures", !hung.HasRoomFor(Make(1200, Deed.Picture, 0, "", "", "Ben")) && hung.HasRoomFor(Make(1200, Deed.Picture, 0, "", "", "Anna")));
        LogBook later = Book(Enumerable.Range(0, 9).Select(i => Make(50000 + i * 400, Deed.Night)).ToArray());
        Check("log: entries from before the world was set back don't count", later.HasRoomFor(Make(20000, Deed.Night)));
    }

    private static void Sums()
    {
        var book = new LogBook(Ship);
        Check("log: nothing to add up yet", LogWords.Sums(book, 1) == "Day 1" && LogWords.AtTheHelm(book) == "" && book.NewKilometres() == 0);
        book.AddMetres("Anna", 30100);
        book.WasAt(912.7f);
        for (int i = 0; i < 14; i++) book.AddFires("Ben", 1);
        Check("log: the sums", LogWords.Sums(book, 41) == "Day 41 - 30.1 km sailed - deepest 912 m - 14 fires put out" && LogWords.AtTheHelm(book) == "", LogWords.Sums(book, 41));
        book.AddMetres("Ben", 8120);
        book.AddMetres("", 5000);
        Check("log: who steered how far", LogWords.AtTheHelm(book) == "At the helm: Anna 30.1 km, Ben 8.1 km", LogWords.AtTheHelm(book));
        Check("log: a round number of kilometres is told once", book.NewKilometres() == 42 && book.Add(Make(5, Deed.Distance, 42)) && book.NewKilometres() == 0);
        Check("log: only a deeper dive changes the deepest", !book.WasAt(900f) && book.WasAt(913f) && book.Deepest == 913);
    }

    // ---------- As text ----------

    private static void AsMail()
    {
        var random = new System.Random(3);
        LogBook book = Book(Enumerable.Range(1, 80).Select(i => Sample(random, i * 700)).ToArray());
        book.AddMetres("An|na \"\u00e9", 1234);
        book.AddFires("Ben", 3);
        book.WasAt(77f);
        string mail = book.ToMail(null, true);
        bool read = LogBook.TryReadMail(mail, out LogBook heard, out bool ask);
        Check("log: a mail is read as it was written", read && ask && heard.Ship == Ship && heard.ToMail(null, true) == mail && Read(heard) == Read(book));
        string news = book.ToMail(new[] { book.Shown[0] }, false);
        Check("log: what is new brings the sums along", LogBook.TryReadMail(news, out heard, out ask) && !ask && heard.Shown.Count == 1 && heard.Metres == 1234 && heard.Fires == 3 && heard.Deepest == 77);
    }

    private static void Broken()
    {
        string head = $"b|{Ship:N}|10|1";
        int Count(string line) => LogBook.TryReadMail(head + "\n" + line, out LogBook book, out _) ? book.Shown.Count + book.Totals.Count : -1;
        string good = Make(5, Deed.Creature, 9, "reaper", "dunes", "Ben").Line;
        string[] bad =
        {
            "", "|", "e", "e|", good + "|", good.Replace("reaper", "<size=900>"), good.Replace("|6|", "|14|"), good.Replace("|6|", "|0|"),
            good.Replace("|5|", "|-5|"), good.Replace("|5|", "|99999999999|"), good.Replace("|9|", "|10000|"), "e|5|1|4|0||dunes|", "e|5|1|9|0|reaper||",
            "t|!!|1|1", "t|QW5uYQ==|-1|1", "t|QW5uYQ==|1", "t|QW5uYQ==|1|2147483647", "x|1",
        };
        string let = string.Join(" ; ", bad.Where(line => Count(line) != 0));
        Check("log: broken lines are left out", Count(good) == 1 && let == "", let);
        Check("log: an unknown region or a broken name costs only itself", Count(good.Replace("dunes", "nowhere")) == 1 && Count(Make(5, Deed.Lost).Line + "!!") == 1);
        bool heads = new[] { "", "b", "b|x|1|1", $"b|{Ship:N}|1", $"b|{Ship:N}|x|1", $"c|{Ship:N}|1|1", $"b|{Ship:D}|1|1", "\n\n" }.All(text => !LogBook.TryReadMail(text, out _, out _));
        Check("log: a mail about no ship is turned down", heads);

        string many = head + string.Concat(Enumerable.Range(0, 20000).Select(i => "\n" + Make(i, Deed.Night, 1, "", "", "N" + i).Line))
                      + string.Concat(Enumerable.Range(0, 500).Select(i => $"\nt|{MailCodec.Pack("N" + i)}|1|1"));
        LogBook.TryReadMail(many, out LogBook large, out _);
        Check("log: a mail without end fills no more than one log", large.Shown.Count <= LogBook.Most && large.Totals.Count <= LogBook.MostTotals);

        var random = new System.Random(8);
        string mail = Book(Enumerable.Range(1, 40).Select(i => Sample(random, i * 700)).ToArray()).ToMail(null, true);
        string problem = "";
        for (int i = 0; i < 3000; i++)
        {
            char[] letters = mail.ToCharArray();
            for (int n = random.Next(1, 6); n > 0; n--) letters[random.Next(letters.Length)] = (char)random.Next(10, 127);
            try
            {
                if (LogBook.TryReadMail(new string(letters).Substring(random.Next(3) == 0 ? random.Next(50) : 0), out LogBook heard, out _))
                {
                    LogWords.Page(heard, 1, 12, 62);
                    LogWords.Sheet(heard, 1, 0, 20, 34, out _);
                    heard.HasRoomFor(Make(700, Deed.Creature, 1, "ghost"));
                }
            }
            catch (Exception e) { problem = e.Message; }
        }
        Check("log: 3,000 damaged mails cause no error", problem == "", problem);
    }

    private static void AsFile()
    {
        var random = new System.Random(2);
        LogBook a = Book(Enumerable.Range(1, 30).Select(i => Sample(random, i * 900)).ToArray()), b = new(Guid.NewGuid());
        a.AddMetres("An\\na\"", 999);
        a.PlayedFrom = 100;
        a.PlayedTo = 27000;
        a.PlayedAt = 1900000000;
        b.Add(Make(7, Deed.Start, 3, "", "", "Ben"));
        string text = LogBook.ToFile(new[] { a, b });
        List<LogBook> back = LogBook.FromFile(text);
        Check("log: the file is read as it was written", back.Count == 2 && LogBook.ToFile(back) == text && back[0].PlayedAt == 1900000000 && back[0].PlayedTo == 27000 && back[0].PlayedFrom == 100);
        Check("log: an empty file is an empty shelf", LogBook.FromFile("").Count == 0 && LogBook.FromFile(LogBook.ToFile(new LogBook[0])).Count == 0);
        List<LogBook> half = LogBook.FromFile(text.Substring(0, text.Length / 2));
        Check("log: of a broken file, the rest still counts", half.Count == 1 && half[0].Shown.Count > 3);
        List<LogBook> lost = LogBook.FromFile(text.Replace(Ship.ToString("N"), "zz"));
        Check("log: entries without their ship don't end up with another one", lost.Count == 1 && lost[0].Shown.Count == 1);
    }

    // ---------- Pages ----------

    private static int LinesOf(string text, int letters) => text.Split('\n').Sum(line => Math.Max(1, (line.Length + letters - 1) / letters));

    private static void Pages()
    {
        var random = new System.Random(4);
        LogBook book = Book(Enumerable.Range(1, 120).Select(i => Sample(random, i * 2000)).ToArray());
        book.AddMetres("Anna", 5000);
        book.AddMetres("Ben", 7000);
        int read = 0, sheets = 0, most = 0;
        var seen = new List<string>();
        for (int skip = 0; skip < book.Shown.Count;)
        {
            string sheet = LogWords.Sheet(book, 200, skip, 20, 34, out int count);
            seen.AddRange(sheet.Split(new[] { "\n\n" }, StringSplitOptions.None).Skip(1));
            most = Math.Max(most, LinesOf(sheet, 34));
            read += count;
            skip += count;
            sheets++;
            if (count == 0) break;
        }
        Check("log: turning over the sheets shows every entry once, the newest first", read == book.Shown.Count
            && seen.SequenceEqual(book.Shown.Reverse().Select(e => $"Day {e.Day}: {LogWords.Text(e)}")), $"{read} on {sheets} sheets");
        Check("log: a sheet fits into the PDA", most <= 21, $"{most} lines");
        string[] longest = Enumerable.Range(0, 4).Select(i => new string('W', 23) + i).ToArray();
        LogWords.Sheet(Book(Make(5, Deed.Night, 1500, "", "inactivelavazone", longest)), 1, 0, 3, 34, out int one);
        Check("log: even a very long entry gets a sheet", one == 1);
        LogWords.Sheet(book, 1, 5000, 20, 34, out int none);
        Check("log: beyond the end there is nothing", none == 0 && LogWords.Sheet(new LogBook(Ship), 1, 0, 20, 34, out none) == "Day 1");

        string page = Regex.Replace(LogWords.Page(book, 200, 12, 62), "<[^>]*>", "");
        Check("log: a page fits into a frame", LinesOf(page.TrimEnd('\n'), 62) <= 15, $"{LinesOf(page.TrimEnd('\n'), 62)} lines");
        Check("log: the newest entry is on it", page.Contains(LogWords.Text(book.Shown.Last())));
        Console.WriteLine("      " + page.Replace("\n", "\n      "));
    }

    private static void Welcome()
    {
        LogBook book = Book(Make(100, Deed.Start, 5, "", "", "Anna"), Make(5000, Deed.Night, 60), Make(5500, Deed.ShipDepth, 912, "", "lostriver", "Anna"),
            Make(6000, Deed.Picture, 0, "", "", "Ben"), Make(9000, Deed.ShipPlace, 0, "dunes", "", "Ben"), Make(9900, Deed.Fires, 2, "", "", "Ben"));
        Check("welcome: the best of the last time", book.Best(4000, 7000).Kind == Deed.ShipDepth && book.Best(5600, 7000).Kind == Deed.Picture && book.Best(7000, 8000) == null);
        Check("welcome: what a friend did meanwhile", book.Best(7001, 20000).Kind == Deed.ShipPlace);
        book.AddMetres("Anna", 38200);
        Check("welcome: the greeting", WelcomeBack.Greeting(book, 41, true) == "Welcome back aboard. Day 41, 38.2 km sailed so far."
            && WelcomeBack.Greeting(new LogBook(Ship), 2, false) == "Welcome back. It is day 2.");
        Check("welcome: every kind of entry has its rank", Deeds.All(kind => ((Deed[])typeof(LogBook).GetField("Remarkable", Any).GetValue(null)).Count(one => one == kind) == 1));
    }

    // ---------- What is watched ----------

    private static void Depths()
    {
        string Dive(Func<float, float> depth, float until)
        {
            var watch = new DepthWatch();
            string told = "";
            for (float t = 0; t <= until; t += 1f)
            {
                if (watch.Next(t, depth(t), depth(t) > 500 ? "lostriver" : "dunes", out int metres, out string at)) told += $"{metres}@{at}@{t} ";
            }
            return told.Trim();
        }
        string there = Dive(t => t < 100 ? t * 8 : Mathf.Max(0f, 800 - (t - 100) * 8), 190);
        Check("log: a dive is told when it is over, from its deepest place", there == "800@lostriver@104", there);
        string twice = Dive(t => t < 50 ? 300 : t < 60 ? 260 : t < 80 ? 200 : 400, 240);
        Check("log: a second dive is told too", twice == "300@dunes@50 400@dunes@200", twice);
        string stays = Dive(t => Mathf.Min(t * 8, 900) + Mathf.Sin(t) * 0.4f, 250);
        Check("log: staying down counts too", Regex.IsMatch(stays, "^900@lostriver@2[0-9]+$"), stays);
        var left = new DepthWatch();
        left.Next(0f, 300f, "dunes", out _, out _);
        Check("log: leaving the ship ends its dive", left.End(out int deep, out string where) && deep == 300 && where == "dunes" && !left.End(out _, out _));
    }

    private static void Places()
    {
        var watch = new PlaceWatch();
        string told = "";
        string[] way = Enumerable.Repeat("dunes", 30).Concat(Enumerable.Repeat("grandreef", 10)).Concat(Enumerable.Repeat("dunes", 30))
            .Concat(Enumerable.Repeat("", 40)).Concat(Enumerable.Repeat("lostriver", 60)).ToArray();
        for (int t = 0; t < way.Length; t++) told += watch.Next(t, way[t]) is string place ? $"{place}@{t} " : "";
        Check("log: a place counts after a while, but not where you began", told == "lostriver@130 ", told);
        watch.Reset();
        Check("log: nor where you came out of the ship", watch.Next(200, "dunes") == null && watch.Next(300, "dunes") == null);
    }

    private static void Creatures()
    {
        var watch = new CreatureWatch();
        string told = "";
        for (int t = 0; t < 200; t++)
        {
            if (t < 100) watch.See("reaper", Mathf.Abs(t - 50) + 12, t);
            if (t > 20 && t < 60) watch.See("ghost", 60, t);
            while (watch.Left(t, out string gone, out int closest)) told += $"{gone} {closest}@{t} ";
        }
        Check("log: a creature is told only once it is gone", told == "reaper 12@119 " || told == "reaper 12@120 ", told);
        Check("log: one that turns back is one visit", Enumerable.Range(0, 60).Count(t =>
        {
            watch.See("ghost", t % 20 < 10 ? 20 : 100, t);
            return watch.Left(t, out _, out _);
        }) == 0);
    }

    private static void Hull()
    {
        var watch = new HullWatch();
        string told = "";
        foreach (float left in new[] { 1f, 0.6f, 0.2f, 0.4f, 0.9f, 0.14f, 0.08f, 0.3f, 0.5f, 0.51f, 0.9f, 0.6f })
        {
            told += watch.Next(left, out int percent) ? $"{percent}@{left:0.00} " : "";
        }
        Check("log: a close call is told once the hull is well again", told.Replace(',', '.') == "8@0.51 ", told);
    }

    private static void Rows()
    {
        var watch = new RowWatch();
        string told = "";
        string Tell(RowWatch.Row row) => $"{row.Count} {string.Join("+", row.Names)} {row.Place}";
        for (int t = 0; t < 300; t++)
        {
            if (t is 10 or 40) watch.Another(t, "dunes", "Anna");
            if (t is 95) watch.Another(t, "grandreef", "Anna", "Ben");
            if (t is 200) watch.Another(t, "", "Anna");
            told += watch.Next(t, out RowWatch.Row row) ? $"{Tell(row)}@{t} " : "";
        }
        Check("log: fires are counted together until it is quiet", told == "3 Anna+Ben grandreef@155 1 Anna @260 ", told);

        // You put out two, and go outside half a minute later to weld. The ship sails on, and you are back after 20 minutes.
        watch.Another(1000f, "dunes", "Anna");
        watch.Another(1010f, "dunes", "Anna");
        bool waits = !watch.Next(1040f, out _);
        Check("log: when you leave the ship, the fires are told at once, and not again later", waits && watch.End(out RowWatch.Row left) && Tell(left) == "2 Anna dunes"
            && !watch.End(out _) && !watch.Next(2210f, out _));
        watch.Another(3000f, "dunes", "Anna");
        watch.Reset();
        Check("log: those of another ship are forgotten", !watch.End(out _));
        Set("_day", 41);
        Check("log: when the session ends and the world is gone, they are still from that day", !DayNightCycle.main && (int)Call("Today") == 41);
        Set("_day", 0);
    }

    private static void News()
    {
        var said = new NewsWatch();
        string told = "";
        // The ship reaches a new depth and is lost there. The friend's mails about it come in one after the other, and with
        // each of them everything that is still new is looked at again.
        foreach (var (now, kinds) in new[] { (0f, "D"), (20f, "L"), (21f, "DL"), (25f, "DL"), (40f, "DL"), (49f, "DL"), (62f, "L"), (81f, "L"), (400f, "D") })
        {
            foreach (char kind in kinds)
            {
                if (said.Next(kind == 'D' ? Deed.ShipDepth : Deed.Lost, now)) told += $"{kind}@{now:F0} ";
            }
        }
        Check("log: a new depth and the loss of the ship are said once each", told == "D@0 L@20 L@81 D@400 ", told);
        Check("log: other things are only written down", Deeds.Count(kind => new NewsWatch().Next(kind, 5f)) == 3 && !said.Next(Deed.Fires, 500f));
        said.Reset();
        Check("log: a new session starts afresh", said.Next(Deed.ShipDepth, 401f));
        float stillNews = (float)typeof(ShipsLog).GetField("NewsFor", Any).GetRawConstantValue();
        Check("log: an entry is old before it could be said again, even with a clock that is 5 seconds off", stillNews + 5f < NewsWatch.Pause);
    }

    // ---------- From one evening to the next ----------

    private enum End { GameCloses, PowerCut, SessionEnds }

    /// <summary>
    /// Evenings that end in every way there is, with the plugin's own steps and a real file. Only the clock is turned by
    /// hand, because Unity isn't running: LookRound saves ten seconds after an entry, and at least every five minutes.
    /// </summary>
    private static void Evenings()
    {
        string folder = Path.Combine(Path.GetTempPath(), "HundoBuddyTests-" + Guid.NewGuid().ToString("N")), file = Path.Combine(folder, "HundoBuddy-log.json");
        PropertyInfo config = typeof(BepInEx.Paths).GetProperty("ConfigPath");
        object usual = config.GetValue(null);
        T Const<T>(string name) => (T)typeof(ShipsLog).GetField(name, Any).GetRawConstantValue();
        int saveAfter = (int)Const<float>("SaveAfter"), markEvery = (int)Const<float>("MarkEvery");

        void Save(Action how)
        {
            File.Delete(file);
            how();
            for (int i = 0; i < 2000 && !File.Exists(file); i++) Thread.Sleep(1); // It is written on another thread.
        }

        // Returns what the greeting is about: the last time, and what a friend did meanwhile.
        string Evening(int from, int to, End end, Entry[] friends, params Entry[] happens)
        {
            Set("_books", null); // The game has just started, so there is only the file.
            var book = (LogBook)Call("BookOf", Ship);
            book.PlayedAt = Math.Max(0L, book.PlayedAt - 20 * 3600); // That was yesterday.
            Set("_seconds", from);
            Call("Take", book, null, 0f);
            foreach (Entry entry in friends) book.Add(entry);
            T Welcome<T>(string field) => (T)typeof(WelcomeBack).GetField(field, Any).GetValue(null);
            string About(Entry entry) => entry == null ? "-" : $"{entry.Kind}@{entry.Since}";
            string greeting = Welcome<object>("_stage").ToString() != "Ready" ? "none"
                : $"{About(book.Best(Welcome<int>("_from"), Welcome<int>("_to")))} {About(book.Best(Welcome<int>("_to") + 1, from - 1))}";

            int saveAt = int.MaxValue;
            for (int now = from; now <= to; now++)
            {
                Set("_seconds", now);
                foreach (Entry entry in happens.Where(one => one.Since == now)) book.Add(entry);
                if (happens.Any(one => one.Since == now) || (now > from && (now - from) % markEvery == 0)) saveAt = Math.Min(saveAt, now + saveAfter);
                if (now < saveAt) continue;
                saveAt = int.MaxValue;
                Save(() => Call("Save"));
            }
            if (end == End.GameCloses) typeof(Application).GetMethod("Internal_ApplicationQuit", Any).Invoke(null, null); // What Unity calls.
            if (end == End.SessionEnds) Save(ShipsLog.Reset);
            Set("_book", null);
            WelcomeBack.Reset();
            return greeting;
        }

        void Two(string name, string expected, int to, End end, params Entry[] happens)
        {
            File.Delete(file);
            Evening(1000, to, end, new Entry[0], happens);
            string greeting = Evening(20000, 20001, End.PowerCut, new[] { Make(9000, Deed.Picture, 0, "", "", "Ben") });
            Check("evening: " + name, greeting == expected, greeting);
        }

        Directory.CreateDirectory(folder);
        config.SetValue(null, folder);
        ShipsLog.Register();
        try
        {
            Entry start = Make(1010, Deed.Start, 60, "", "", "Anna"), night = Make(4950, Deed.Night, 60, "", "dunes", "Anna", "Ben");
            Two("what you did in the last minute was the last time, not while you were away", "Night@4950 Picture@9000", 5000, End.GameCloses, start, night);
            Two("also when you close the game three seconds later", "Night@4950 Picture@9000", 4953, End.GameCloses, start, night);
            Two("also when the session ends before the game does", "Night@4950 Picture@9000", 4953, End.SessionEnds, start, night);
            Two("when the PC is switched off, the last save counts", "Night@4950 Picture@9000", 4990, End.PowerCut, start, night, Make(4985, Deed.Lost, 60));
            Two("an evening of two minutes", "Night@1090 Picture@9000", 1120, End.GameCloses, start, Make(1090, Deed.Night, 60));
            Two("an evening of two minutes, and the PC is switched off", "Night@1090 Picture@9000", 1120, End.PowerCut, start, Make(1090, Deed.Night, 60));
            Two("an evening of five seconds after the first entry", "Start@1010 Picture@9000", 1015, End.GameCloses, start);

            // A short evening in which nothing happens lies between a long one and today.
            File.Delete(file);
            Evening(1000, 5000, End.GameCloses, new Entry[0], start, night);
            Evening(6000, 6100, End.GameCloses, new Entry[0]);
            string after = Evening(20000, 20001, End.PowerCut, new[] { Make(9000, Deed.Picture, 0, "", "", "Ben") });
            Check("evening: after a short one without an entry, nothing older is told", after == "- Picture@9000", after);
            File.Delete(file);
            typeof(Application).GetMethod("Internal_ApplicationQuit", Any).Invoke(null, null);
            Check("evening: closing the game in the main menu writes nothing", !File.Exists(file));
        }
        finally
        {
            Set("_books", null);
            Set("_book", null);
            config.SetValue(null, usual);
            Directory.Delete(folder, true);
        }
    }

    private static object Call(string name, params object[] args) => typeof(ShipsLog).GetMethod(name, Any).Invoke(null, args);

    private static void Set(string field, object value) => typeof(ShipsLog).GetField(field, Any).SetValue(null, value);

    /// <summary>Who of the others keeps a log, which decides who counts the kilometres of a friend, and a fire you put out together.</summary>
    private static void Writers()
    {
        const ushort Me = 20;
        var isOn = (ConfigEntry<bool>)FormatterServices.GetUninitializedObject(typeof(ConfigEntry<bool>)); // Off.
        Set("_keepLog", isOn);
        bool Someone(Predicate<ushort> which) => (bool)Call("SomeoneElseWrites", which);
        PeerMail.Reset();
        bool alone = !Someone(_ => true);
        PeerMail.Readers.AddRange(new ushort[] { 7, 30 });
        bool silent = !Someone(_ => true);
        Check("log: a friend whose log is switched off counts nothing, so you do", alone && silent);
        Call("Heard", (ushort)30, "");
        Check("log: a friend who keeps one counts for himself", Someone(_ => true));
        bool mine = !Someone(id => id < Me);
        Call("Heard", (ushort)7, "");
        Check("log: of those who put out a fire together, one counts it", mine && Someone(id => id < Me) && !Someone(id => id < 7));
        PeerMail.Readers.Clear();
        PeerMail.Readers.Add(30);
        Check("log: until he leaves", Someone(_ => true) && !Someone(id => id < Me));
        Call("SomeoneCame"); // Before he is among the readers again, and before his first mail.
        PeerMail.Readers.Add(7);
        Check("log: when he comes back, he has to show again that he keeps one, and the others don't", !Someone(id => id < Me) && Someone(_ => true));
        ShipsLog.Reset();
        Check("log: in the next session it is found out again", !Someone(_ => true));
        PeerMail.Reset();
        Set("_keepLog", null);
    }

    private static void Sailing()
    {
        Check("log: only sailing counts as a way", ShipsLog.IsSailed(9f, 1f) && ShipsLog.IsSailed(20f, 2f) && !ShipsLog.IsSailed(300f, 1f) && !ShipsLog.IsSailed(0.1f, 1f));
        Check("log: how far something is from the hull", ShipsLog.FromHull(new Vector3(0f, 0f, 0f)) == 0f && Mathf.Abs(ShipsLog.FromHull(new Vector3(17f, 0f, 20f)) - 12f) < 0.01f
            && Mathf.Abs(ShipsLog.FromHull(new Vector3(0f, 0f, -51f)) - 20f) < 0.01f);
    }

    // ---------- In a frame ----------

    private static void InAFrame()
    {
        Guid frame = Guid.NewGuid();
        var mine = new WallBook();
        mine.Change(frame, WallBook.Log, "Anna", 3, 100);
        bool heard = WallBook.TryRead(WallBook.Line(mine.Get(frame)), out WallBook.Record record);
        var theirs = new WallBook();
        Check("log: a friend hears that it hangs in a frame", heard && theirs.Hear(record) && theirs.What(frame) == WallBook.Log && !theirs.Get(frame).Own);
        Check("log: nobody looks for it among the pictures", theirs.Pictures().Count == 0 && !WallBook.IsPicture(WallBook.Log));
        Check("log: it hangs there again the next time", WallBook.FromText(mine.ToText()).What(frame) == WallBook.Log);
        Check("log: what you read when you point at it", PhotoWall.Words(PhotoWall.Look.Log, mine.Get(frame)) == "The ship's log, hung by you"
            && PhotoWall.Words(PhotoWall.Look.Log, theirs.Get(frame)) == "The ship's log, hung by Anna");
    }

    /// <summary>The private part of the game that is used by name.</summary>
    private static void Members()
    {
        FieldInfo asks = typeof(uGUI_GalleryTab).GetField("selectListener", Any);
        Check("log: the game still notes which frame wants a picture", asks != null && asks.FieldType == typeof(uGUI_GalleryTab.ImageSelectListener)
            && typeof(PictureFrame).GetMethod("SelectImage", Any) != null);
    }
}
