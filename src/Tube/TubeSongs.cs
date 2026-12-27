using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace HundoBuddy.Tube;

/// <summary>One line of the list: a video or a playlist, and what to call it.</summary>
internal sealed class TubeSong
{
    public TubeLink Link;
    public string Name; // Plain text. Null when nobody has said it yet.
    public bool IsPasted;

    /// <summary>The day when YouTube said the name. Null for a name of your own or of ours.</summary>
    public DateTime? NamedOn;

    /// <summary>What to show in a list.</summary>
    public string Text => Name ?? (Link.Video == null ? "Playlist " + Link.List : "Video " + Link.Video);
}

/// <summary>
/// What YouTube on the radio can play: the links that were pasted, the ones in your own file, and a few of ours. In this
/// order, so that the newest one you pasted is on top.
///
/// Your file is only ever read, except that it is made once, with a few lines that say how it works. The pasted ones have
/// a file of their own. Both lie on this PC and nowhere else. Reading and writing is done away from the game's own thread.
///
/// YouTube allows to keep what its videos are called for 30 days. So the day stands above each link, and a name that is
/// older is forgotten. It is there again as soon as the video plays.
/// </summary>
internal sealed class TubeSongs
{
    internal const string FileName = "HundoBuddy-youtube.txt", PastedName = "HundoBuddy-youtube-pasted.txt";
    internal const int MostPasted = 12, MostYours = 200;
    private const int LongestFile = 256 << 10, DaysKept = 30;
    private const string DayFormat = "yyyy-MM-dd";

    internal const string Help = "# Songs for YouTube on the Cyclops's radio (HundoBuddy).\r\n"
        + "# One link on each line, of a video or of a public playlist. A name for it may follow after a space.\r\n"
        + "# A line that begins with # doesn't count. The radio reads this again when you turn it to YouTube.\r\n"
        + "#\r\n"
        + "# https://youtu.be/XXXXXXXXXXX My favourite song\r\n";

    /// <summary>
    /// Each one was played in our own player, is by the artist or the label itself, and isn't made for children, which
    /// YouTube has special rules for.
    /// </summary>
    internal static readonly TubeSong[] Ours =
    {
        // For the wheel.
        Our("GluZA66XSFM", "Jellyfish and lofi"),
        Our("0eoo0shDkGU", "Deep water ambient"),
        Our("QNXZ15cTaXk", "Carbon Based Lifeforms"),
        Our("MV_3Dpw-BRY", "Kavinsky Nightcall"),
        Our("04mfKJWDSzI", "Gorillaz Melancholy Hill"),
        // For the games room.
        Our("JEcxLfG9rJM", "Organ trio live"),
        Our("0PsOJ_fRckg", "Khruangbin live"),
        Our("rv4wf7bzfFE", "Vulfpeck at the Garden"),
        Our("4fk2prKnYnI", "B.B. King Thrill Is Gone"),
        // Whole albums.
        OurList("OLAK5uy_mqFGgrpquYy3aMGgfjt-mhlZyvdyTed3g", "Subnautica Below Zero"),
        OurList("PLhRCbIq7GN_v7bIWNMRs-tAymIUUj2MyR", "Timecop1983 Night Drive"),
        OurList("PLeOgNl_bi7EXJXweUNXnRBhAjBdgWqsWR", "Green Onions album"),
        // Live, and last, because they never end: nothing comes after them by itself.
        Our("4xDzrJKXOOY", "Synthwave radio"),
        Our("5yx6BWlEVcY", "Chillhop radio"),
        Our("eQ_foBERmzA", "Live jellyfish camera"),
    };

    private static TubeSong Our(string video, string name) => new() { Link = new TubeLink { Video = video }, Name = name };

    private static TubeSong OurList(string list, string name) => new() { Link = new TubeLink { List = list }, Name = name };

    private readonly string _folder;
    private readonly TubeSong[] _ours;
    private readonly Func<DateTime> _today;
    private readonly object _gate = new(), _disk = new();
    private readonly Dictionary<string, string> _names = new(); // By video, for this evening.
    private List<TubeSong> _pasted = new(), _yours = new();
    private DateTime _readAt = DateTime.MinValue;
    private bool _hasPasted;
    private volatile TubeSong[] _all;
    private int _reads, _writes;

    /// <summary>For tests: a file is still being written.</summary>
    internal bool IsWriting => _writes > 0;

    /// <summary>All of them. A new list when something has changed, so keep the one you work with.</summary>
    public TubeSong[] All => _all;

    /// <summary>How many lines of your file have no link that can be used.</summary>
    public int Unread { get; private set; }

    /// <summary>What went wrong with a file, without its path, or null.</summary>
    public string Trouble { get; private set; }

    /// <param name="folder">BepInEx/config.</param>
    /// <param name="ours">For tests: other songs than Ours at the end of the list.</param>
    /// <param name="today">For tests: another day.</param>
    public TubeSongs(string folder, TubeSong[] ours = null, Func<DateTime> today = null)
    {
        _today = today ?? (() => DateTime.UtcNow.Date);
        _folder = folder;
        _ours = ours ?? Ours;
        Collect();
    }

    // ---------- For the game's thread ----------

    /// <summary>Reads both files, if there is something new in them. Call it when somebody turns to YouTube.</summary>
    public void Read()
    {
        if (Interlocked.Exchange(ref _reads, 1) == 0)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                ReadNow();
                Interlocked.Exchange(ref _reads, 0);
            });
        }
    }

    /// <summary>Puts a link on top of the pasted ones.</summary>
    public void Paste(TubeLink link)
    {
        lock (_gate)
        {
            TubeSong before = _pasted.Find(one => one.Link.Equals(link));
            _pasted = Put(_pasted, new TubeSong { Link = link, Name = before?.Name, NamedOn = before?.NamedOn, IsPasted = true });
            Collect();
        }
        WriteSoon();
    }

    private void WriteSoon()
    {
        Interlocked.Increment(ref _writes);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            WritePasted();
            Interlocked.Decrement(ref _writes);
        });
    }

    /// <summary>YouTube has said what a video is called.</summary>
    /// <param name="title">Plain, see TubeRules.Plain.</param>
    public void Call(string video, string title)
    {
        bool isNews = false;
        lock (_gate)
        {
            if (_names.TryGetValue(video, out string known) && known == title)
            {
                return;
            }
            _names[video] = title;
            foreach (TubeSong song in _pasted)
            {
                // A playlist isn't called like the video it begins with. And a name that you wrote there yourself stays.
                if ((song.Name == null || song.NamedOn != null) && song.Link.List == null && song.Link.Video == video)
                {
                    song.Name = title;
                    song.NamedOn = _today();
                    isNews = true;
                }
            }
            Collect();
        }
        if (isNews)
        {
            WriteSoon();
        }
    }

    /// <summary>What a video is called, or null.</summary>
    public string NameOf(string video)
    {
        TubeSong song = Array.Find(_all, one => one.Link.List == null && one.Link.Video == video);
        lock (_gate)
        {
            return song?.Name ?? (_names.TryGetValue(video, out string name) ? name : null);
        }
    }

    /// <summary>Which line of the list this is, or -1.</summary>
    public static int Find(TubeSong[] songs, string video, string list) =>
        Array.FindIndex(songs, one => list != null ? one.Link.List == list : one.Link.List == null && one.Link.Video == video);

    // ---------- Files ----------

    internal void ReadNow()
    {
        bool hasForgotten = false;
        lock (_disk)
        {
            try
            {
                Directory.CreateDirectory(_folder);
                string yours = Path.Combine(_folder, FileName), pasted = Path.Combine(_folder, PastedName);
                if (!File.Exists(yours))
                {
                    File.WriteAllText(yours, Help, Encoding.ASCII);
                }
                DateTime changed = File.GetLastWriteTimeUtc(yours);
                List<TubeSong> read = null, old = null;
                int unread = 0;
                if (changed != _readAt)
                {
                    read = Lines(TextOf(yours), MostYours, out unread);
                }
                if (!_hasPasted && File.Exists(pasted))
                {
                    old = Lines(TextOf(pasted), MostPasted, out _);
                    foreach (TubeSong one in old)
                    {
                        one.IsPasted = true;
                        if (one.NamedOn is DateTime day && Math.Abs((_today() - day).TotalDays) >= DaysKept)
                        {
                            one.Name = null;
                            one.NamedOn = null;
                            hasForgotten = true;
                        }
                    }
                }
                lock (_gate)
                {
                    if (read != null)
                    {
                        _yours = read;
                        _readAt = changed;
                        Unread = unread;
                    }
                    for (int i = 0; old != null && i < old.Count && _pasted.Count < MostPasted; i++)
                    {
                        TubeSong same = _pasted.Find(one => one.Link.Equals(old[i].Link));
                        if (same == null)
                        {
                            _pasted.Add(old[i]);
                        }
                        else if (same.Name == null)
                        {
                            same.Name = old[i].Name;
                            same.NamedOn = old[i].NamedOn;
                        }
                    }
                    _hasPasted = true;
                    Collect();
                }
                Trouble = null;
            }
            catch (Exception e)
            {
                Trouble = e.GetType().Name;
                return;
            }
        }
        if (hasForgotten)
        {
            WriteSoon(); // Out of the file too.
        }
    }

    internal void WritePasted()
    {
        ReadNow(); // What was pasted another evening isn't forgotten, also when nobody has read it yet.
        lock (_disk)
        {
            string text;
            lock (_gate)
            {
                if (!_hasPasted)
                {
                    return; // They couldn't be read, so they aren't written over either.
                }
                text = Write(_pasted);
            }
            try
            {
                HomeMemory.Save(Path.Combine(_folder, PastedName), text);
            }
            catch (Exception e)
            {
                Trouble = e.GetType().Name;
            }
        }
    }

    private static string TextOf(string file)
    {
        using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using StreamReader reader = new(stream, Encoding.UTF8);
        var text = new char[LongestFile];
        return new string(text, 0, reader.ReadBlock(text, 0, text.Length));
    }

    // ---------- Sums ----------

    /// <summary>One link on each line, and what follows is its name. A line above it can say on which day that was so.</summary>
    internal static List<TubeSong> Lines(string text, int most, out int unread)
    {
        var songs = new List<TubeSong>();
        DateTime? day = null;
        unread = 0;
        foreach (string whole in text.Split('\n'))
        {
            string line = whole.Trim().TrimStart('\uFEFF');
            if (line.Length == 0 || line[0] == '#')
            {
                day = DateTime.TryParseExact(line.TrimStart('#', ' '), DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime said) ? said : null;
                continue;
            }
            int end = 0;
            while (end < line.Length && !char.IsWhiteSpace(line[end]))
            {
                end++;
            }
            if (TubeLink.Read(line.Substring(0, end), out TubeLink link) != TubeLinkIs.Good)
            {
                unread++;
            }
            else if (songs.Count < most && !songs.Exists(one => one.Link.Equals(link)))
            {
                string name = TubeRules.Plain(line.Substring(end));
                songs.Add(new TubeSong { Link = link, Name = name.Length > 0 ? name : null, NamedOn = name.Length > 0 ? day : null });
            }
            day = null;
        }
        return songs;
    }

    internal static string Write(List<TubeSong> songs)
    {
        var text = new StringBuilder("# The links that were pasted on the radio. The newest ").Append(MostPasted).Append(" stay.\r\n");
        foreach (TubeSong song in songs)
        {
            if (song.NamedOn is DateTime day)
            {
                text.Append("# ").Append(day.ToString(DayFormat, CultureInfo.InvariantCulture)).Append("\r\n");
            }
            text.Append(song.Link.Address);
            if (song.Name != null)
            {
                text.Append(' ').Append(song.Name);
            }
            text.Append("\r\n");
        }
        return text.ToString();
    }

    /// <summary>A new list with this one on top, and without the oldest when there are too many.</summary>
    internal static List<TubeSong> Put(List<TubeSong> songs, TubeSong song)
    {
        var all = new List<TubeSong> { song };
        foreach (TubeSong one in songs)
        {
            if (all.Count < MostPasted && !one.Link.Equals(song.Link))
            {
                all.Add(one);
            }
        }
        return all;
    }

    /// <summary>Only while holding the gate, or before anybody else can.</summary>
    private void Collect()
    {
        var all = new List<TubeSong>(_pasted);
        foreach (IEnumerable<TubeSong> more in new IEnumerable<TubeSong>[] { _yours, _ours })
        {
            foreach (TubeSong song in more)
            {
                int at = all.FindIndex(one => one.Link.Equals(song.Link));
                if (at >= 0 && all[at].Name == null && song.Name != null)
                {
                    all[at] = new TubeSong { Link = song.Link, Name = song.Name, IsPasted = all[at].IsPasted };
                }
                else if (at < 0)
                {
                    string name = song.Name ?? (song.Link.List == null && _names.TryGetValue(song.Link.Video, out string known) ? known : null);
                    all.Add(new TubeSong { Link = song.Link, Name = name });
                }
            }
        }
        _all = all.ToArray();
    }
}
