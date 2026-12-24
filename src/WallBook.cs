using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HundoBuddy;

/// <summary>
/// Which picture hangs in which frame, who hung it, and when.
///
/// Everyone keeps this for themselves and tells the others about changes. As with the ship's lights (see LightMemory),
/// the latest change counts, by the seconds the world has been running. So everybody ends up with the same, in whatever
/// order the messages arrive, and whoever was away catches up. A frame has the same id in every game, given by Nitrox.
///
/// A picture is named after what is in it: the start of its SHA-256 sum. So two PCs agree on the name of a picture, and
/// nothing about the file it was made from is told to anyone.
/// </summary>
internal sealed class WallBook
{
    /// <summary>For all worlds together. The frames that weren't seen for the longest time drop out first.</summary>
    internal const int Most = 64;

    /// <summary>What a frame holds when the ship's log hangs in it, in place of a picture's name.</summary>
    internal const string Log = "log";

    internal const int NameLength = 16, LongestPlayerName = 24;
    private const int LastSecond = 1 << 30, LastDay = 99999;
    private const string OwnMark = "|own";

    internal sealed class Record
    {
        public Guid Frame;

        /// <summary>The picture's name, or Log. Empty when it was taken down.</summary>
        public string What = "";

        /// <summary>Who hung it, or took it down.</summary>
        public string By = "";

        public int Day, Since;

        /// <summary>Whether it was done on this PC. Only kept here, never sent.</summary>
        public bool Own;
    }

    private static readonly Regex Quoted = new("\"([0-9a-f]{32}\\|[^\"\\\\]*)\"");

    private readonly List<Record> _records = new(); // The one used last is at the end.

    public int Count => _records.Count;

    /// <summary>Null when nobody ever hung anything there.</summary>
    public Record Get(Guid frame)
    {
        int i = Find(frame);
        return i < 0 ? null : _records[i];
    }

    /// <summary>The picture that should hang in this frame, Log, or "".</summary>
    public string What(Guid frame) => Get(frame)?.What ?? "";

    /// <summary>The frame is in this world, so it is kept longer than those that aren't.</summary>
    public void Touch(Guid frame)
    {
        int i = Find(frame);
        if (i >= 0)
        {
            Record record = _records[i];
            _records.RemoveAt(i);
            _records.Add(record);
        }
    }

    /// <summary>You changed it just now.</summary>
    /// <param name="now">In whole seconds of the world. If the world was set back to an older save, it still counts as later.</param>
    public void Change(Guid frame, string what, string by, int day, int now)
    {
        int since = Math.Min(Math.Max(now, (Get(frame)?.Since ?? 0) + 1), LastSecond);
        day = Math.Max(0, Math.Min(day, LastDay));
        Put(new Record { Frame = frame, What = what, By = PlayerName(by), Day = day, Since = since, Own = true });
    }

    /// <summary>Another player says what hangs there. True when that is news.</summary>
    public bool Hear(Record heard)
    {
        Record known = Get(heard.Frame);
        int since = known?.Since ?? 0;
        if (heard.Since < since || heard.Since == 0
            || (heard.Since == since && string.CompareOrdinal(heard.What, known?.What ?? "") <= 0))
        {
            return false;
        }
        Put(new Record { Frame = heard.Frame, What = heard.What, By = heard.By, Day = heard.Day, Since = heard.Since });
        return true;
    }

    /// <summary>The names of all pictures that hang somewhere, in any world.</summary>
    public HashSet<string> Pictures()
    {
        var names = new HashSet<string>();
        foreach (Record record in _records)
        {
            if (IsPicture(record.What))
            {
                names.Add(record.What);
            }
        }
        return names;
    }

    private void Put(Record record)
    {
        int i = Find(record.Frame);
        if (i >= 0)
        {
            _records.RemoveAt(i);
        }
        else if (_records.Count >= Most)
        {
            _records.RemoveAt(0);
        }
        _records.Add(record);
    }

    private int Find(Guid frame)
    {
        for (int i = _records.Count - 1; i >= 0; i--)
        {
            if (_records[i].Frame == frame)
            {
                return i;
            }
        }
        return -1;
    }

    // ---------- As text ----------

    /// <summary>Whether this can be a picture's name. Only such a name may ever become part of a file's path.</summary>
    public static bool IsPicture(string name)
    {
        if (name == null || name.Length != NameLength)
        {
            return false;
        }
        foreach (char c in name)
        {
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>One line for a mail: the frame, the picture, since when, the day, and who.</summary>
    public static string Line(Record record) => string.Join("|", record.Frame.ToString("N"), record.What,
        record.Since.ToString(CultureInfo.InvariantCulture), record.Day.ToString(CultureInfo.InvariantCulture),
        MailCodec.Pack(record.By));

    /// <summary>Reads a line from outside. False when anything in it isn't as Line writes it.</summary>
    public static bool TryRead(string line, out Record record)
    {
        record = null;
        string[] parts = line.Split('|');
        if (parts.Length != 5 || !Guid.TryParseExact(parts[0], "N", out Guid frame)
            || (parts[1].Length > 0 && parts[1] != Log && !IsPicture(parts[1]))
            || !TryNumber(parts[2], LastSecond, out int since) || !TryNumber(parts[3], LastDay, out int day)
            || !(MailCodec.Unpack(parts[4]) is string by))
        {
            return false;
        }
        record = new Record { Frame = frame, What = parts[1], Since = since, Day = day, By = PlayerName(by) };
        return true;
    }

    private static bool TryNumber(string text, int most, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number <= most;

    /// <summary>Short, and on one line. Whoever shows it still has to call ChatText.Literal.</summary>
    internal static string PlayerName(string name)
    {
        string clean = ChatText.Clean(name);
        if (clean.Length > LongestPlayerName)
        {
            int length = char.IsHighSurrogate(clean[LongestPlayerName - 1]) ? LongestPlayerName - 1 : LongestPlayerName;
            clean = clean.Substring(0, length).Trim(); // Never half an emoji.
        }
        return clean;
    }

    internal string ToText()
    {
        var text = new StringBuilder("{\n  \"frames\": [");
        for (int i = 0; i < _records.Count; i++)
        {
            text.Append(i == 0 ? "\n    \"" : ",\n    \"").Append(Line(_records[i])).Append(_records[i].Own ? OwnMark : "").Append('"');
        }
        return text.Append("\n  ]\n}\n").ToString();
    }

    /// <summary>Takes from the text what can be read. Whatever is broken is left out.</summary>
    internal static WallBook FromText(string text)
    {
        var book = new WallBook();
        foreach (Match match in Quoted.Matches(text))
        {
            string line = match.Groups[1].Value;
            bool own = line.EndsWith(OwnMark, StringComparison.Ordinal);
            if (TryRead(own ? line.Substring(0, line.Length - OwnMark.Length) : line, out Record record))
            {
                record.Own = own;
                book.Put(record);
            }
        }
        return book;
    }
}
