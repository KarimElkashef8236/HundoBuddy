using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace HundoBuddy;

/// <summary>
/// Which light mood each Cyclops has and whether its high beams are on, and since when.
///
/// Everyone keeps this for themselves and tells the others about changes. The latest change counts, by the seconds the
/// world has been running, which are the same for all players and are saved with the world. So it doesn't matter who
/// joins whom, or in which order messages arrive: everybody ends up with the same. Two changes in the same second are
/// settled the same way in every game too.
///
/// It is also kept in a file of its own, for the next time you play. Nitrox's saves are left alone.
/// </summary>
internal sealed class LightMemory
{
    internal const int MostShips = 32;
    private const byte MoodBits = 7, BeamsBit = 8;

    private struct Entry
    {
        public long Ship;
        public byte State;
        public int Since;
    }

    private static readonly Regex Line = new(
        "\"([0-9a-f]{12})\"\\s*:\\s*\\{\\s*\"mood\"\\s*:\\s*([0-7])\\s*,\\s*\"highBeams\"\\s*:\\s*(true|false)\\s*,\\s*\"since\"\\s*:\\s*([0-9]{1,8})\\s*\\}");

    private static readonly object Disk = new();

    private readonly List<Entry> _entries = new(); // The latest change last.

    public int Count => _entries.Count;

    public static byte Pack(int mood, bool beams) => (byte)((mood & MoodBits) | (beams ? BeamsBit : 0));

    public static int Mood(byte state) => state & MoodBits;

    public static bool Beams(byte state) => (state & BeamsBit) != 0;

    /// <summary>The ship's lights: normal, without high beams, unless somebody changed them.</summary>
    public byte State(long ship)
    {
        int i = Find(ship);
        return i < 0 ? (byte)0 : _entries[i].State;
    }

    /// <summary>When they were last changed. 0 for never.</summary>
    public int Since(long ship)
    {
        int i = Find(ship);
        return i < 0 ? 0 : _entries[i].Since;
    }

    /// <summary>You changed them just now.</summary>
    /// <param name="now">In whole seconds of the world. If the world was set back to an older save, it still counts as later.</param>
    public void Change(long ship, byte state, int now)
    {
        Put(ship, state, Math.Min(Math.Max(now, Since(ship) + 1), ShipId.Limit - 1));
    }

    /// <summary>Another player says how the lights are. True when that is news.</summary>
    public bool Hear(long ship, byte state, int since)
    {
        int known = Since(ship);
        if (ship == 0 || since <= 0 || since < known || (since == known && state <= State(ship)))
        {
            return false;
        }
        Put(ship, state, since);
        return true;
    }

    private void Put(long ship, byte state, int since)
    {
        int i = Find(ship);
        if (i >= 0)
        {
            _entries.RemoveAt(i);
        }
        else if (_entries.Count >= MostShips)
        {
            _entries.RemoveAt(0);
        }
        _entries.Add(new Entry { Ship = ship, State = state, Since = since });
    }

    private int Find(long ship)
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (_entries[i].Ship == ship)
            {
                return i;
            }
        }
        return -1;
    }

    // ---------- The file ----------

    internal string ToText()
    {
        var text = new StringBuilder("{\n  \"ships\": {\n");
        for (int i = 0; i < _entries.Count; i++)
        {
            Entry entry = _entries[i];
            text.Append("    \"").Append(entry.Ship.ToString("x12", CultureInfo.InvariantCulture)).Append("\": { \"mood\": ")
                .Append(Mood(entry.State).ToString(CultureInfo.InvariantCulture)).Append(", \"highBeams\": ")
                .Append(Beams(entry.State) ? "true" : "false").Append(", \"since\": ")
                .Append(entry.Since.ToString(CultureInfo.InvariantCulture)).Append(i < _entries.Count - 1 ? " },\n" : " }\n");
        }
        return text.Append("  }\n}\n").ToString();
    }

    /// <summary>Takes over what a file says. Anything it can't read is ignored.</summary>
    internal void FromText(string text)
    {
        foreach (Match match in Line.Matches(text))
        {
            long ship = long.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int since = int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);
            if (since < ShipId.Limit)
            {
                Hear(ship, Pack(match.Groups[2].Value[0] - '0', match.Groups[3].Value == "true"), since);
            }
        }
    }

    public void Load(string path)
    {
        if (File.Exists(path))
        {
            FromText(File.ReadAllText(path));
        }
    }

    /// <summary>Written next to the old file first, so a crash in the middle never leaves half a file.</summary>
    internal static void Write(string path, string text)
    {
        lock (Disk)
        {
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
}
