using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HundoBuddy.Tennis;

/// <summary>
/// What is remembered of the table tennis on this PC: the matches of each pair of players, one unfinished match for each
/// pair, how the bat sits, and the best at the computer and the ball machine.
///
/// All of it is kept as short lines of plain text. Whoever reads a file takes the lines that are whole and leaves the rest,
/// so a file that was cut off or edited costs only what is broken. Pairs go by their names, not by ship, so a lost Cyclops
/// doesn't take the history with it. The file itself is somebody else's business, see TableTennis.
/// </summary>
internal sealed class TennisRecords
{
    private const int MostMatches = 3000, MostOthers = 200;
    private static readonly Regex Quoted = new("\"([a-z]\\|[^\"\\\\\r\n]*)\"", RegexOptions.CultureInvariant);

    /// <summary>One thing that is remembered under a name, such as how a bat sits. The one that changed last comes first.</summary>
    private sealed class Shelf
    {
        private readonly List<KeyValuePair<string, string>> _items = new();

        public string Get(string key)
        {
            int at = _items.FindIndex(item => item.Key == key);
            return at < 0 ? null : _items[at].Value;
        }

        /// <param name="value">Null takes it off the shelf.</param>
        public void Put(string key, string value)
        {
            _items.RemoveAll(item => item.Key == key);
            if (value != null)
            {
                _items.Insert(0, new KeyValuePair<string, string>(key, value));
            }
            if (_items.Count > MostOthers)
            {
                _items.RemoveAt(_items.Count - 1);
            }
        }

        public void Write(List<string> into, char kind)
        {
            for (int i = _items.Count - 1; i >= 0; i--) // The oldest first, so that reading them gives the same order.
            {
                into.Add($"{kind}|{MailCodec.Pack(_items[i].Key)}|{MailCodec.Pack(_items[i].Value)}");
            }
        }
    }

    private readonly List<TennisResult> _matches = new(); // In the order in which they were added.
    private readonly Shelf _kept = new(), _grips = new(), _times = new(), _bests = new();

    // ---------- The file ----------

    /// <summary>Takes from the text what can be read. Two files in one text are put together.</summary>
    public static TennisRecords Read(string text)
    {
        var records = new TennisRecords();
        foreach (Match match in Quoted.Matches(text ?? ""))
        {
            string line = match.Groups[1].Value;
            if (line[0] == 'm')
            {
                records.AddMatch(line);
                continue;
            }
            string[] parts = line.Split('|');
            if (parts.Length != 3 || MailCodec.Unpack(parts[1]) is not string key || MailCodec.Unpack(parts[2]) is not string value)
            {
                continue;
            }
            switch (line[0])
            {
                case 'k':
                    records._kept.Put(key, value);
                    break;
                case 'g':
                    records._grips.Put(key, value);
                    break;
                case 't' when TryTimes(value, out _):
                    records._times.Put(key, value);
                    break;
                case 'b' when TryNumber(value, out int best):
                    records.KeepBest(key, best);
                    break;
            }
        }
        return records;
    }

    public string Write()
    {
        var lines = new List<string>();
        foreach (TennisResult match in _matches)
        {
            lines.Add(match.Line);
        }
        _kept.Write(lines, 'k');
        _grips.Write(lines, 'g');
        _times.Write(lines, 't');
        _bests.Write(lines, 'b');
        var text = new StringBuilder("{\n  \"tennis\": [");
        for (int i = 0; i < lines.Count; i++)
        {
            text.Append(i == 0 ? "\n    \"" : ",\n    \"").Append(lines[i]).Append('"');
        }
        return text.Append("\n  ]\n}\n").ToString();
    }

    private static bool TryNumber(string text, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);

    // ---------- Matches ----------

    /// <summary>False when it is known. A line with the same match id and a higher count replaces the old one.</summary>
    public bool AddMatch(string line)
    {
        if (!TennisResult.TryRead(line, out TennisResult match))
        {
            return false;
        }
        int at = _matches.FindIndex(match.IsSameMatch);
        if (at >= 0)
        {
            if (_matches[at].Count >= match.Count)
            {
                return false;
            }
            _matches[at] = match; // The last point was taken back, and the match went on.
            return true;
        }
        _matches.Add(match);
        if (_matches.Count > MostMatches)
        {
            _matches.RemoveAt(0);
        }
        return true;
    }

    /// <summary>Whether this match has been written down before, also with another end.</summary>
    public bool HasMatch(string line) => TennisResult.TryRead(line, out TennisResult match) && _matches.Exists(match.IsSameMatch);

    /// <summary>
    /// A finished match as one line, or null when nobody has won yet. Both PCs must write the same one, so day and time
    /// have to come from the match's last message, and never from this PC's own clock.
    /// </summary>
    /// <param name="count">Chain messages.</param>
    public string MatchLine(uint matchId, int count, string nameA, string nameB, IReferee referee, long day, double worldSeconds) =>
        TennisResult.LineOf(matchId, count, nameA, nameB, referee, day, worldSeconds);

    /// <summary>How many matches each of the two has won against the other.</summary>
    public void Standing(string me, string friend, out int won, out int lost)
    {
        string mine = TennisResult.Clean(me), pair = PairOf(me, friend);
        won = lost = 0;
        foreach (TennisResult match in _matches)
        {
            if (PairOf(match.NameA, match.NameB) == pair)
            {
                bool isMine = match.NameOf(match.Score.Winner) == mine;
                won += isMine ? 1 : 0;
                lost += isMine ? 0 : 1;
            }
        }
    }

    /// <summary>
    /// The records of these two that this match has broken, as text for the board. It doesn't matter whether the match was
    /// added already. The first match of two players breaks none, or everything would be one.
    /// </summary>
    public IReadOnlyList<string> News(string line)
    {
        var news = new List<string>();
        if (!TennisResult.TryRead(line, out TennisResult match))
        {
            return news;
        }
        int rally = 0, smash = 0, row = 0, game = 0;
        foreach (TennisResult old in OthersOf(match))
        {
            rally = Math.Max(rally, old.LongestRally);
            smash = Math.Max(smash, old.FastestKmh);
            row = Math.Max(row, old.LongestRow);
            game = Math.Max(game, old.LongestGame(out _));
        }
        if (game == 0)
        {
            return news;
        }
        if (match.LongestRally > rally)
        {
            news.Add($"New record: {match.LongestRally} strokes");
        }
        if (match.FastestKmh > smash)
        {
            news.Add($"New record: {match.FastestKmh} km/h");
        }
        if (match.LongestRow > row)
        {
            news.Add($"New record: {match.LongestRow} points in a row");
        }
        if (match.LongestGame(out string points) > game)
        {
            news.Add($"New record: a game of {points}");
        }
        return news;
    }

    /// <summary>The longest rally of this match if these two never had a longer one in a match, or else 0. For the ship's log.</summary>
    public int NewLongestRally(string line)
    {
        if (!TennisResult.TryRead(line, out TennisResult match))
        {
            return 0;
        }
        foreach (TennisResult old in OthersOf(match))
        {
            if (old.LongestRally >= match.LongestRally)
            {
                return 0;
            }
        }
        return match.LongestRally;
    }

    /// <summary>What the ship's log keeps of a match, see LogWords.IsScore. Null when it isn't a match.</summary>
    internal static string LogWhat(string line) => TennisResult.TryRead(line, out TennisResult match) ? match.ForLog() : null;

    private IEnumerable<TennisResult> OthersOf(TennisResult match)
    {
        string pair = PairOf(match.NameA, match.NameB);
        foreach (TennisResult old in _matches)
        {
            if (!old.IsSameMatch(match) && PairOf(old.NameA, old.NameB) == pair)
            {
                yield return old;
            }
        }
    }

    // The same for both of them. A cleaned name has no line break in it.
    private static string PairOf(string one, string other)
    {
        one = TennisResult.Clean(one);
        other = TennisResult.Clean(other);
        return string.CompareOrdinal(one, other) <= 0 ? one + "\n" + other : other + "\n" + one;
    }

    // ---------- What else is kept ----------

    /// <summary>The sheet of the match that these two haven't finished, or null.</summary>
    public string Kept(string me, string friend) => _kept.Get(PairOf(me, friend));

    /// <param name="sheetOrNull">Null: there is nothing to go on with any more.</param>
    public void Keep(string me, string friend, string sheetOrNull) => _kept.Put(PairOf(me, friend), sheetOrNull);

    /// <summary>How the bat sits in this hand with these controllers, or null.</summary>
    public string Grip(string driver, bool isLeft) => _grips.Get(HandOf(driver, isLeft));

    public void KeepGrip(string driver, bool isLeft, string grip) => _grips.Put(HandOf(driver, isLeft), grip);

    private static string HandOf(string driver, bool isLeft) => (isLeft ? "left " : "right ") + driver;

    /// <summary>How much later or earlier buzz, sound and bat come with these controllers, in seconds. False: nothing is kept.</summary>
    public bool Times(string driver, out double buzz, out double sound, out double batAhead)
    {
        bool isKept = TryTimes(_times.Get(driver ?? ""), out double[] times);
        buzz = isKept ? times[0] : 0;
        sound = isKept ? times[1] : 0;
        batAhead = isKept ? times[2] : 0;
        return isKept;
    }

    public void KeepTimes(string driver, double buzz, double sound, double batAhead) => _times.Put(driver ?? "",
        string.Join(" ", Array.ConvertAll(new[] { buzz, sound, batAhead }, time => time.ToString("0.####", CultureInfo.InvariantCulture))));

    private static bool TryTimes(string text, out double[] times)
    {
        const double Longest = 0.5; // Seconds. Nothing on the panel goes that far.
        string[] parts = (text ?? "").Split(' ');
        times = new double[3];
        bool isGood = parts.Length == times.Length;
        for (int i = 0; i < times.Length && isGood; i++)
        {
            isGood = double.TryParse(parts[i], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out times[i]) && Math.Abs(times[i]) <= Longest;
        }
        return isGood;
    }

    /// <summary>
    /// The highest number that was kept under this name, or 0. For everything that is only a number: the best series with a
    /// program of the ball machine, wins against a computer player, the longest warm-up, a card that was seen.
    /// </summary>
    public int Best(string what) => TryNumber(_bests.Get(what), out int best) ? best : 0;

    /// <summary>True when it is higher than before.</summary>
    public bool KeepBest(string what, int number)
    {
        if (number <= Best(what))
        {
            return false;
        }
        _bests.Put(what, number.ToString(CultureInfo.InvariantCulture));
        return true;
    }

    /// <summary>The name for Best under which the longest warm-up of these two is kept.</summary>
    internal static string WarmUpOf(string me, string friend) => "warm-up\n" + PairOf(me, friend);
}
