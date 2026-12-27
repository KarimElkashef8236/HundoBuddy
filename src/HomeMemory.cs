using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What HundoBuddy remembers about your home on this PC, because Nitrox's server doesn't: the ships and bases you were
/// in, when each medical cabinet is ready again, the pictures in your frames, the air in each tank, which crates and
/// databoxes are open, whom each cuddlefish follows, what lockers were called before they became machines, whose bunk is
/// whose, which vehicles are parked on the hull, and what stays in your bag when you put it away.
///
/// Everything is listed under Nitrox's ids. Those are never the same twice, so one file does for every server. It is
/// written a few seconds after something changed, away from the game's own thread, and never into Nitrox's saves. What
/// is still waiting when the game closes is written right then.
/// </summary>
internal sealed class HomeMemory
{
    private const float WriteAfter = 5f;

    /// <summary>A list with an id and a short text on each line. The newest come first, and the oldest drop out.</summary>
    internal sealed class Shelf
    {
        private readonly List<KeyValuePair<Guid, string>> _items = new();
        private readonly int _most;

        public Shelf(int most) => _most = most;

        public int Count => _items.Count;

        public Guid IdAt(int index) => _items[index].Key;

        public string Get(Guid id)
        {
            int at = Find(id);
            return at < 0 ? null : _items[at].Value;
        }

        /// <summary>Puts it first. False when it was there already, the same.</summary>
        public bool Put(Guid id, string value)
        {
            int at = Find(id);
            if (at == 0 && _items[0].Value == value)
            {
                return false;
            }
            if (at >= 0)
            {
                _items.RemoveAt(at);
            }
            _items.Insert(0, new KeyValuePair<Guid, string>(id, value));
            if (_items.Count > _most)
            {
                _items.RemoveAt(_items.Count - 1);
            }
            return true;
        }

        /// <summary>False when it wasn't there.</summary>
        public bool Remove(Guid id)
        {
            int at = Find(id);
            if (at < 0)
            {
                return false;
            }
            _items.RemoveAt(at);
            return true;
        }

        private int Find(Guid id)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Key == id)
                {
                    return i;
                }
            }
            return -1;
        }

        internal void Write(StringBuilder into, string name)
        {
            into.Append("  \"").Append(name).Append("\": [");
            for (int i = 0; i < _items.Count; i++)
            {
                into.Append(i == 0 ? "\n    \"" : ",\n    \"").Append(_items[i].Key.ToString("D"));
                if (_items[i].Value.Length > 0)
                {
                    into.Append(' ').Append(Escaped(_items[i].Value));
                }
                into.Append('"');
            }
            into.Append(_items.Count > 0 ? "\n  ]" : "]");
        }

        internal void Read(string text, string name)
        {
            const string Item = @"""(?:[^""\\]|\\.)*""";
            Match list = Regex.Match(text, "\"" + name + @"""\s*:\s*\[((?:\s*" + Item + @"\s*,?)*)");
            MatchCollection items = Regex.Matches(list.Groups[1].Value, Item);
            for (int i = items.Count - 1; i >= 0; i--)
            {
                string line = Regex.Replace(items[i].Value.Substring(1, items[i].Length - 2), @"\\(.)", "$1");
                int space = line.IndexOf(' ');
                if (Guid.TryParse(space < 0 ? line : line.Substring(0, space), out Guid id))
                {
                    Put(id, space < 0 ? "" : line.Substring(space + 1));
                }
            }
        }

        private static string Escaped(string text) => Regex.Replace(Regex.Replace(text, @"[\x00-\x1f]", ""), @"([""\\])", @"\$1");
    }

    /// <summary>Ships and bases you were in.</summary>
    public readonly Shelf Places = new(30);

    /// <summary>The game time at which a medical cabinet is ready.</summary>
    public readonly Shelf Cabinets = new(200);

    /// <summary>The file name of the screenshot in a picture frame.</summary>
    public readonly Shelf Pictures = new(200);

    /// <summary>The seconds of air in an oxygen tank, and when that was. See TankAir.</summary>
    public readonly Shelf Tanks = new(50);

    /// <summary>Supply crates and databoxes that somebody opened.</summary>
    public readonly Shelf Opened = new(800);

    /// <summary>Whose each cuddlefish is, and what it was told. See PetSync.</summary>
    public readonly Shelf Pets = new(60);

    /// <summary>The own name of a wall locker that is a machine now. See ShipMachines.</summary>
    public readonly Shelf Lockers = new(200);

    /// <summary>Whose bunk it is, and since when. See OwnBunk.</summary>
    public readonly Shelf Bunks = new(60);
    /// <summary>Which vehicle is parked at which place on the outside of which ship. See HullParking.</summary>
    public readonly Shelf Parked = new(20);

    /// <summary>The kinds of things that stay in your bag when it is put away. See StoreNet.Keep.</summary>
    public readonly Shelf Kept = new(200);

    internal string Write()
    {
        var text = new StringBuilder("{\n");
        Places.Write(text, "places");
        text.Append(",\n");
        Cabinets.Write(text, "cabinets");
        text.Append(",\n");
        Pictures.Write(text, "pictures");
        text.Append(",\n");
        Tanks.Write(text, "tanks");
        text.Append(",\n");
        Opened.Write(text, "opened");
        text.Append(",\n");
        Pets.Write(text, "pets");
        text.Append(",\n");
        Lockers.Write(text, "lockers");
        text.Append(",\n");
        Bunks.Write(text, "bunks");
        text.Append(",\n");
        Parked.Write(text, "parked");
        text.Append(",\n");
        Kept.Write(text, "kept");
        return text.Append("\n}\n").ToString();
    }

    /// <summary>Takes from the text what can be read. Whatever is broken is left out.</summary>
    internal static HomeMemory Read(string text)
    {
        var memory = new HomeMemory();
        memory.Places.Read(text, "places");
        memory.Cabinets.Read(text, "cabinets");
        memory.Pictures.Read(text, "pictures");
        memory.Tanks.Read(text, "tanks");
        memory.Opened.Read(text, "opened");
        memory.Pets.Read(text, "pets");
        memory.Lockers.Read(text, "lockers");
        memory.Bunks.Read(text, "bunks");
        memory.Parked.Read(text, "parked");
        memory.Kept.Read(text, "kept");
        return memory;
    }

    // ---------- The one in use, and its file ----------

    private static HomeMemory _mine;
    private static float _writeAt = float.PositiveInfinity;
    private static readonly object Disk = new();
    private static volatile string _problem;

    private static string FilePath => Path.Combine(BepInEx.Paths.ConfigPath, "HundoBuddy-home.json");

    public static HomeMemory Mine => _mine ??= Load(FilePath);

    /// <summary>Something in Mine changed. It is written soon.</summary>
    public static void Changed()
    {
        if (float.IsPositiveInfinity(_writeAt))
        {
            _writeAt = Time.unscaledTime + WriteAfter;
        }
    }

    public static void Tick()
    {
        if (Time.unscaledTime >= _writeAt)
        {
            WriteNow();
        }
        if (_problem != null)
        {
            Plugin.LogOnce("home-memory", $"Couldn't save what HundoBuddy remembers about your ship: {_problem}");
            _problem = null;
        }
    }

    /// <summary>The session is over. Doesn't wait any longer if something changed.</summary>
    public static void Reset()
    {
        if (!float.IsPositiveInfinity(_writeAt))
        {
            WriteNow();
        }
    }

    /// <summary>The game is closing. Other threads may not get to finish any more, so this one writes.</summary>
    public static void SaveNow()
    {
        if (!float.IsPositiveInfinity(_writeAt))
        {
            _writeAt = float.PositiveInfinity;
            Save(FilePath, Mine.Write());
        }
    }

    private static void WriteNow()
    {
        _writeAt = float.PositiveInfinity;
        string text = Mine.Write(), path = FilePath;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                Save(path, text);
            }
            catch (Exception e)
            {
                _problem = e.Message;
            }
        });
    }

    internal static HomeMemory Load(string path)
    {
        try
        {
            return File.Exists(path) ? Read(File.ReadAllText(path)) : new HomeMemory();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("home-memory-read",
                $"Couldn't read what HundoBuddy remembers about your ship, so it starts afresh: {e.Message}");
            return new HomeMemory();
        }
    }

    /// <summary>Writes a second file first and then swaps them, so there is always a whole one.</summary>
    internal static void Save(string path, string text)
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
