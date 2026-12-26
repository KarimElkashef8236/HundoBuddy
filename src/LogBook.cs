using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HundoBuddy;

/// <summary>What an entry in the ship's log is about. The numbers are stored and sent, so they never change.</summary>
internal enum Deed : byte
{
    Start = 1,
    ShipDepth = 2, // The Cyclops was deeper than before.
    DiveDepth = 3, // Somebody was deeper than the Cyclops.
    ShipPlace = 4,
    DivePlace = 5,
    Creature = 6,
    Fires = 7,
    CloseCall = 8,
    Lost = 9,
    Night = 10,
    Picture = 11,
    Distance = 12,
    Died = 13,
    Toast = 14,     // Since 0.7.0, as the next two. An older one leaves them out.
    PulledOut = 15, // Somebody had no air left, and a friend brought them to some. Value: see LogWords.WithDepth.
    Reaper = 16,    // One had a Seamoth or Prawn Suit in its jaws and let go. Value: the same.
    Match = 17,     // Table tennis. Value: the longest rally. What: who won and the points, see LogWords.IsScore.
    LongRally = 18, // A new record at the table. Value: how many strokes.
}

/// <summary>
/// The log of one Cyclops: what happened, and how far everyone steered it.
///
/// Everyone writes their own copy and tells the others. An entry never changes, so two copies are put together by
/// adding what is missing, and the totals only grow, so the larger one is right. The order in which messages arrive
/// doesn't matter, and whoever was away catches up.
///
/// Two players aboard see the same things, and both write them down. So what is shown isn't simply all entries: Shown
/// leaves out what is there twice. It depends on nothing but the entries, so everyone reads the same log.
/// </summary>
internal sealed class LogBook
{
    internal const int Most = 300, MostTotals = 12, MostNames = 4;
    internal const int Hour = 3600;
    private const int SameWithin = 300; // Seconds. Two games never see something at exactly the same moment.
    private const int LastSecond = 1 << 30, LastDay = 99999, LastValue = 9999, LastMetre = 1 << 30;

    /// <summary>Every so many metres down is worth an entry. The game's deepest places are at about 1,500.</summary>
    private static readonly int[] Depths = { 200, 300, 500, 700, 900, 1100, 1300, 1500 };

    /// <summary>And every so many kilometres. 42 is a marathon.</summary>
    private static readonly int[] Kilometres = { 1, 5, 10, 25, 42, 50, 100, 200, 500, 1000 };

    internal sealed class Entry
    {
        /// <summary>In seconds the world has been running.</summary>
        public readonly int Since;
        public readonly int Day;
        public readonly Deed Kind;

        /// <summary>Metres, percent, or how many. Depends on the kind.</summary>
        public readonly int Value;

        /// <summary>Which creature, or which place was reached. See LogWords.</summary>
        public readonly string What;

        /// <summary>Where it happened, or "".</summary>
        public readonly string Place;
        public readonly string[] Names;

        /// <summary>All of it as text. Two entries are the same when this is.</summary>
        public readonly string Line;

        public Entry(int since, int day, Deed kind, int value, string what, string place, IEnumerable<string> names)
        {
            Since = Within(since, LastSecond);
            Day = Within(day, LastDay);
            Kind = kind;
            Value = Within(value, LastValue);
            What = what;
            Place = LogWords.IsPlace(place) ? place : "";
            var clean = new List<string>();
            foreach (string name in names)
            {
                string one = WallBook.PlayerName(name);
                if (one.Length > 0 && !clean.Contains(one) && clean.Count < MostNames)
                {
                    clean.Add(one);
                }
            }
            clean.Sort(string.CompareOrdinal); // Every game lists the crew in its own order.
            Names = clean.ToArray();
            Line = string.Join("|", "e", Text(Since), Text(Day), Text((int)kind), Text(Value), What, Place,
                string.Join(",", clean.ConvertAll(MailCodec.Pack)));
        }
    }

    /// <summary>What one player did, added up.</summary>
    internal sealed class Total
    {
        /// <summary>"" for a friend without HundoBuddy, whose name isn't known here.</summary>
        public string Name;
        public int Metres, Fires;
    }

    private sealed class InOrder : IComparer<Entry>
    {
        public int Compare(Entry a, Entry b) =>
            a.Since != b.Since ? a.Since.CompareTo(b.Since) : string.CompareOrdinal(a.Line, b.Line);
    }

    private static readonly InOrder Order = new();
    private static readonly Regex Quoted = new("\"([bte]\\|[^\"\\\\]*)\"");

    private readonly List<Entry> _entries = new(); // The oldest first.
    private readonly List<Total> _totals = new();
    private List<Entry> _shown;
    private int _shipDepth, _diveDepth, _kilometres; // The best that is written down. Found together with _shown.
    private int _now = int.MaxValue, _next = int.MaxValue; // The world's time, and when an entry that is still to come is due.
    private bool _isAlive;

    /// <summary>Nitrox's id of the ship.</summary>
    public readonly Guid Ship;

    /// <summary>The deepest the ship has been, in metres.</summary>
    public int Deepest { get; private set; }

    // Only about this PC, never sent: when you began to play the last time, up to when, and when that was on the clock.
    public int PlayedFrom, PlayedTo;
    public long PlayedAt;

    // Only for this session, never stored.
    public bool IsHere;   // The ship is in this world.
    public bool TellAll;  // The others have to be told everything,
    public bool Ask;      // and asked for what is missing here.
    public readonly List<Entry> News = new();

    public LogBook(Guid ship) => Ship = ship;

    /// <summary>Nothing to read. There may still be something to keep, see SetWorld.</summary>
    public bool IsEmpty => Shown.Count == 0;

    public bool IsWorthKeeping => _entries.Count > 0;

    public IReadOnlyList<Total> Totals => _totals;

    /// <summary>What to read, the oldest first.</summary>
    public IReadOnlyList<Entry> Shown => _shown ??= WithoutDoubles();

    /// <summary>
    /// A world can be set back to an older save, for example to get a lost ship back. What the log says about the time after
    /// that save hasn't happened then, and a ship that is alive wasn't lost. Nothing is taken out, because the newer save may
    /// be played again. It just isn't shown.
    /// </summary>
    public void SetWorld(int now, bool isAlive)
    {
        if (isAlive != _isAlive || now >= _next || now < _now - SameWithin)
        {
            _shown = null;
        }
        _now = now;
        _isAlive = isAlive;
    }

    private bool HasHappened(Entry entry)
    {
        if (entry.Since > _now && entry.Since - _now > SameWithin) // The clocks of two games are never quite the same.
        {
            _next = Math.Min(_next, entry.Since - SameWithin);
            return false;
        }
        return !_isAlive || entry.Kind != Deed.Lost;
    }

    // ---------- Adding ----------

    /// <summary>False when it is there already, or too old to be kept.</summary>
    public bool Add(Entry entry)
    {
        int at = _entries.BinarySearch(entry, Order);
        if (at >= 0)
        {
            return false;
        }
        _entries.Insert(~at, entry);
        _shown = null;
        if (_entries.Count <= Most)
        {
            return true;
        }
        // The first time somewhere is kept for good. There are only so many places and depths.
        int drop = _entries.FindIndex(old => !IsOnlyOnce(old.Kind));
        drop = drop < 0 ? _entries.Count - 1 : drop;
        bool isKept = _entries[drop] != entry;
        _entries.RemoveAt(drop);
        return isKept;
    }

    private static bool IsOnlyOnce(Deed kind) =>
        kind is Deed.Start or Deed.ShipDepth or Deed.DiveDepth or Deed.ShipPlace or Deed.DivePlace or Deed.Distance;

    public void AddMetres(string name, int metres) => TotalOf(name, total => total.Metres = Within(total.Metres + metres, LastMetre));

    public void AddFires(string name, int fires) => TotalOf(name, total => total.Fires = Within(total.Fires + fires, LastMetre));

    public bool WasAt(float depth)
    {
        int metres = Within((int)depth, LastValue);
        bool isDeeper = metres > Deepest;
        Deepest = Math.Max(Deepest, metres);
        return isDeeper;
    }

    private void TotalOf(string name, Action<Total> change)
    {
        name = WallBook.PlayerName(name);
        Total total = _totals.Find(one => one.Name == name);
        if (total == null)
        {
            if (_totals.Count >= MostTotals)
            {
                return;
            }
            total = new Total { Name = name };
            _totals.Add(total);
        }
        change(total);
    }

    public int Metres => Sum(total => total.Metres);

    public int Fires => Sum(total => total.Fires);

    private int Sum(Func<Total, int> part)
    {
        long sum = 0;
        foreach (Total total in _totals)
        {
            sum += part(total);
        }
        return (int)Math.Min(sum, int.MaxValue);
    }

    /// <summary>Adds what another player's copy has and this one doesn't. True when there was something.</summary>
    public bool Merge(LogBook heard)
    {
        bool changed = heard.Deepest > Deepest;
        Deepest = Math.Max(Deepest, heard.Deepest);
        foreach (Entry entry in heard._entries)
        {
            changed |= Add(entry);
        }
        foreach (Total theirs in heard._totals)
        {
            TotalOf(theirs.Name, mine =>
            {
                changed |= theirs.Metres > mine.Metres || theirs.Fires > mine.Fires;
                mine.Metres = Math.Max(mine.Metres, theirs.Metres);
                mine.Fires = Math.Max(mine.Fires, theirs.Fires);
            });
        }
        return changed;
    }

    /// <summary>Whether that copy lacks something that is in this one.</summary>
    public bool KnowsMoreThan(LogBook other)
    {
        if (Deepest > other.Deepest || _entries.Exists(entry => other._entries.BinarySearch(entry, Order) < 0))
        {
            return true;
        }
        return _totals.Exists(mine =>
        {
            Total theirs = other._totals.Find(total => total.Name == mine.Name);
            return mine.Metres > (theirs?.Metres ?? 0) || mine.Fires > (theirs?.Fires ?? 0);
        });
    }

    // ---------- What is worth an entry ----------

    /// <summary>How many of the depths that count are above this one.</summary>
    internal static int DepthsAbove(int metres) => Array.FindAll(Depths, depth => depth <= metres).Length;

    /// <summary>Whether the ship was never written down as this deep.</summary>
    public bool IsNewShipDepth(int metres)
    {
        _ = Shown; // Also finds the best so far.
        return DepthsAbove(metres) > _shipDepth;
    }

    /// <summary>Whether nobody was, with or without the ship.</summary>
    public bool IsNewDiveDepth(int metres)
    {
        _ = Shown;
        return DepthsAbove(metres) > Math.Max(_shipDepth, _diveDepth);
    }

    /// <summary>The kilometres that are full since the last entry about them, or 0.</summary>
    public int NewKilometres()
    {
        _ = Shown;
        int sailed = Metres / 1000;
        int full = Array.FindLast(Kilometres, kilometres => kilometres <= sailed);
        return full > _kilometres ? full : 0;
    }

    public bool HasPlace(Deed kind, string place)
    {
        foreach (Entry entry in Shown)
        {
            if (entry.What == place && (entry.Kind == Deed.ShipPlace || entry.Kind == kind))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Keeps the log short: a few entries for an hour of play. Something small waits for a quiet hour, and what happens
    /// again and again is written down once. A ship that was lost, or nearly, always gets its entry.
    /// </summary>
    public bool HasRoomFor(Entry entry)
    {
        int lately = 0;
        bool isFirst = true;
        foreach (Entry old in Shown)
        {
            int ago = entry.Since - old.Since;
            bool isAlike = IsAlike(old, entry);
            isFirst &= !isAlike;
            if (isAlike && ago >= Hour && ago < Pause(entry))
            {
                return false;
            }
            if (ago >= Hour || ago < -SameWithin)
            {
                continue; // The second one is from before the world was set back to an older save.
            }
            if (entry.Kind == Deed.Fires && isAlike && ago < SameWithin)
            {
                return true; // It only makes that line longer, see PutTogether.
            }
            // Whoever dies a lot in an evening shall still find the good moments in it.
            lately += old.Kind == Deed.Died && IsGoodMoment(entry.Kind) ? 0 : 1;
            if (isAlike && ago < Pause(entry))
            {
                return false;
            }
        }
        if (entry.Kind == Deed.Creature && !isFirst && !LogWords.IsHuge(entry.What))
        {
            return false;
        }
        return lately < MostInAnHour(entry.Kind, isFirst);
    }

    private static bool IsGoodMoment(Deed kind) => kind is Deed.PulledOut or Deed.Reaper or Deed.Toast or Deed.Match or Deed.LongRally;

    private static int Pause(Entry entry) => entry.Kind switch
    {
        Deed.Toast => 3 * Hour, // Once an evening.
        Deed.Creature or Deed.Picture => Hour,
        Deed.Night => Hour / 2,
        Deed.CloseCall or Deed.Died or Deed.PulledOut or Deed.Reaper or Deed.LongRally => Hour / 4,
        Deed.Lost => SameWithin,
        _ => 0,
    };

    private static int MostInAnHour(Deed kind, bool isFirst) => kind switch
    {
        Deed.Start or Deed.CloseCall or Deed.Lost or Deed.Distance => int.MaxValue,
        Deed.ShipDepth or Deed.DiveDepth or Deed.Died or Deed.PulledOut or Deed.Reaper or Deed.Fires or Deed.Toast => 5,
        Deed.Creature when isFirst => 5,
        _ => 3,
    };

    private static bool IsAlike(Entry a, Entry b)
    {
        // These are about one person. The others are about the ship, so the same for everyone aboard.
        bool isPersonal = a.Kind is Deed.Picture or Deed.Died or Deed.PulledOut or Deed.Reaper or Deed.Match or Deed.LongRally;
        return a.Kind == b.Kind && a.What == b.What && (!isPersonal || string.Join("|", a.Names) == string.Join("|", b.Names));
    }

    private List<Entry> WithoutDoubles()
    {
        var shown = new List<Entry>();
        _shipDepth = _diveDepth = _kilometres = 0;
        _next = int.MaxValue;
        foreach (Entry entry in _entries)
        {
            if (!HasHappened(entry))
            {
                continue;
            }
            bool isNew;
            switch (entry.Kind)
            {
                case Deed.Start:
                    isNew = !shown.Exists(old => old.Kind == Deed.Start);
                    _shipDepth = isNew ? Math.Max(_shipDepth, DepthsAbove(entry.Value)) : _shipDepth;
                    break;
                case Deed.ShipDepth:
                    isNew = DepthsAbove(entry.Value) > _shipDepth;
                    _shipDepth = Math.Max(_shipDepth, DepthsAbove(entry.Value));
                    break;
                case Deed.DiveDepth:
                    isNew = DepthsAbove(entry.Value) > Math.Max(_shipDepth, _diveDepth);
                    _diveDepth = Math.Max(_diveDepth, DepthsAbove(entry.Value));
                    break;
                case Deed.Distance:
                    isNew = entry.Value > _kilometres;
                    _kilometres = Math.Max(_kilometres, entry.Value);
                    break;
                case Deed.ShipPlace:
                case Deed.DivePlace:
                    isNew = !shown.Exists(old => old.What == entry.What && (old.Kind == Deed.ShipPlace || old.Kind == entry.Kind));
                    break;
                case Deed.Fires:
                    isNew = !PutTogether(shown, entry);
                    break;
                default:
                    isNew = !shown.Exists(old => entry.Since - old.Since < SameWithin && IsAlike(old, entry));
                    break;
            }
            if (isNew)
            {
                shown.Add(entry);
            }
        }
        return shown;
    }

    // Two people with an extinguisher each: "Ann and Ben put out 6 fires".
    private static bool PutTogether(List<Entry> shown, Entry entry)
    {
        int i = shown.FindLastIndex(old => old.Kind == Deed.Fires);
        if (i < 0 || entry.Since - shown[i].Since >= SameWithin)
        {
            return false;
        }
        Entry first = shown[i];
        var names = new List<string>(first.Names);
        names.AddRange(entry.Names);
        shown[i] = new Entry(first.Since, first.Day, first.Kind, first.Value + entry.Value, first.What, first.Place, names);
        return true;
    }

    /// <summary>The most remarkable thing between two moments, or null.</summary>
    public Entry Best(int from, int to)
    {
        Entry best = null;
        foreach (Entry entry in Shown)
        {
            if (entry.Since >= from && entry.Since <= to && (best == null || Rank(entry.Kind) <= Rank(best.Kind)))
            {
                best = entry; // Of two alike the later one.
            }
        }
        return best;
    }

    private static int Rank(Deed kind) => Array.IndexOf(Remarkable, kind);

    private static readonly Deed[] Remarkable =
    {
        Deed.Lost, Deed.CloseCall, Deed.PulledOut, Deed.Reaper, Deed.ShipDepth, Deed.DiveDepth, Deed.Creature, Deed.Distance,
        Deed.Died, Deed.Match, Deed.ShipPlace, Deed.DivePlace, Deed.LongRally, Deed.Fires, Deed.Night, Deed.Toast, Deed.Picture,
        Deed.Start,
    };

    // ---------- As text ----------

    private static int Within(int value, int most) => Math.Max(0, Math.Min(value, most));

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static bool TryNumber(string text, int most, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number <= most;

    /// <summary>For a mail. Everything, or only these entries. The totals always come along.</summary>
    /// <param name="ask">Whoever knows more than this shall say so.</param>
    public string ToMail(IEnumerable<Entry> entries, bool ask)
    {
        var text = new StringBuilder(string.Join("|", "b", Ship.ToString("N"), Text(Deepest), ask ? "1" : "0"));
        foreach (string line in Lines(entries ?? _entries))
        {
            text.Append('\n').Append(line);
        }
        return text.ToString();
    }

    /// <summary>Reads a mail. What isn't as ToMail writes it is left out. False when it isn't about a ship at all.</summary>
    public static bool TryReadMail(string text, out LogBook book, out bool ask)
    {
        book = null;
        ask = false;
        string[] lines = text.Split(new[] { '\n' }, Most + MostTotals + 2);
        string[] head = lines[0].Split('|');
        if (head.Length != 4 || head[0] != "b" || !Guid.TryParseExact(head[1], "N", out Guid ship)
            || !TryNumber(head[2], LastValue, out int deepest))
        {
            return false;
        }
        book = new LogBook(ship) { Deepest = deepest };
        ask = head[3] == "1";
        for (int i = 1; i < lines.Length; i++)
        {
            book.Read(lines[i]);
        }
        return true;
    }

    private IEnumerable<string> Lines(IEnumerable<Entry> entries)
    {
        foreach (Total total in _totals)
        {
            yield return string.Join("|", "t", MailCodec.Pack(total.Name), Text(total.Metres), Text(total.Fires));
        }
        foreach (Entry entry in entries)
        {
            yield return entry.Line;
        }
    }

    private void Read(string line)
    {
        string[] parts = line.Split('|');
        if (parts[0] == "e" && TryRead(parts, out Entry entry))
        {
            Add(entry);
        }
        else if (parts[0] == "t" && parts.Length == 4 && MailCodec.Unpack(parts[1]) is string name
                 && TryNumber(parts[2], LastMetre, out int metres) && TryNumber(parts[3], LastMetre, out int fires))
        {
            TotalOf(name, total =>
            {
                total.Metres = Math.Max(total.Metres, metres);
                total.Fires = Math.Max(total.Fires, fires);
            });
        }
    }

    private static bool TryRead(string[] parts, out Entry entry)
    {
        entry = null;
        if (parts.Length != 8 || !TryNumber(parts[1], LastSecond, out int since) || !TryNumber(parts[2], LastDay, out int day)
            || !TryNumber(parts[3], (int)Deed.LongRally, out int kind) || kind < (int)Deed.Start
            || !TryNumber(parts[4], LastValue, out int value) || !LogWords.IsKnown((Deed)kind, parts[5]))
        {
            return false;
        }
        var names = new List<string>();
        foreach (string packed in parts[7].Split(new[] { ',' }, MostNames + 1))
        {
            if (MailCodec.Unpack(packed) is string name)
            {
                names.Add(name);
            }
        }
        entry = new Entry(since, day, (Deed)kind, value, parts[5], parts[6], names);
        return true;
    }

    /// <summary>All books in one file.</summary>
    internal static string ToFile(IEnumerable<LogBook> books)
    {
        var text = new StringBuilder("{\n  \"logs\": [");
        string before = "\n    \"";
        foreach (LogBook book in books)
        {
            text.Append(before).Append(string.Join("|", "b", book.Ship.ToString("N"), Text(book.Deepest), Text(book.PlayedFrom),
                Text(book.PlayedTo), book.PlayedAt.ToString(CultureInfo.InvariantCulture))).Append('"');
            before = ",\n    \"";
            foreach (string line in book.Lines(book._entries))
            {
                text.Append(before).Append(line).Append('"');
            }
        }
        return text.Append("\n  ]\n}\n").ToString();
    }

    /// <summary>Takes from the text what can be read. Whatever is broken is left out.</summary>
    internal static List<LogBook> FromFile(string text)
    {
        var books = new List<LogBook>();
        LogBook book = null;
        foreach (Match match in Quoted.Matches(text))
        {
            string line = match.Groups[1].Value;
            if (line[0] != 'b')
            {
                book?.Read(line);
                continue;
            }
            book = null; // What follows a broken head belongs to no ship.
            string[] parts = line.Split('|');
            if (parts.Length == 6 && Guid.TryParseExact(parts[1], "N", out Guid ship) && !books.Exists(other => other.Ship == ship)
                && TryNumber(parts[2], LastValue, out int deepest) && TryNumber(parts[3], LastSecond, out int from)
                && TryNumber(parts[4], LastSecond, out int to)
                && long.TryParse(parts[5], NumberStyles.None, CultureInfo.InvariantCulture, out long at))
            {
                book = new LogBook(ship) { Deepest = deepest, PlayedFrom = from, PlayedTo = to, PlayedAt = at };
                books.Add(book);
            }
        }
        return books;
    }
}
