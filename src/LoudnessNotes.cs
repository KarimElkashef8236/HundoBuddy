using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace HundoBuddy;

/// <summary>
/// What is owed to other programs: how loud each of their channels was before the ship's radio touched it. On the disk,
/// because a game can be killed at any moment, and Windows remembers the loudness it had then for ever.
///
/// Each running game has a file of its own in BepInEx/config, and only while something is owed. A line is only ever added
/// at the end, before anything is turned, so there is no moment at which a line that counts could be lost. A line without
/// its end was being written when the game died, so nothing was turned yet for it. The next game takes over the files of
/// games that are gone.
/// </summary>
internal sealed class LoudnessNotes
{
    private const string Start = "HundoBuddy-Loudness-", End = ".txt";
    private const int MostChannels = 64, LongestLine = 4000;

    private readonly string _folder, _mine;
    private readonly Dictionary<string, float[]> _owed = new();
    private bool _isTorn; // Writing the last line went wrong, so there may be half of it.

    /// <param name="process">Of the game this runs in, and when that began: numbers of processes are used again.</param>
    public LoudnessNotes(string folder, int process, long since)
    {
        _folder = folder;
        _mine = Path.Combine(folder, NameOf(process, since));
    }

    public static LoudnessNotes OfThisGame(string folder)
    {
        using Process me = Process.GetCurrentProcess();
        return new LoudnessNotes(folder, me.Id, me.StartTime.ToUniversalTime().Ticks);
    }

    /// <summary>What is owed to whom, by the Id of its sound.</summary>
    public IReadOnlyDictionary<string, float[]> Owed => _owed;

    public static bool AnyIn(string folder) => Directory.GetFiles(folder, Start + "*" + End).Length > 0;

    /// <summary>Takes over what games that are gone left behind.</summary>
    /// <returns>Whether another game still runs that may leave something later.</returns>
    public bool TakeOver()
    {
        bool others = false;
        foreach (string file in Directory.GetFiles(_folder, Start + "*" + End))
        {
            if (string.Equals(file, _mine, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (IsAlive(Path.GetFileName(file)))
            {
                others = true;
                continue;
            }
            string text;
            try
            {
                text = File.ReadAllText(file);
            }
            catch (Exception)
            {
                others = true; // Something else has it open, such as a virus scanner. Later.
                continue;
            }
            foreach (KeyValuePair<string, float[]> one in Read(text))
            {
                if (!_owed.ContainsKey(one.Key))
                {
                    Add(one.Key, one.Value);
                }
            }
            others |= !TryDelete(file); // All of it is in mine now.
        }
        return others;
    }

    /// <summary>Writes down how loud it was. When this fails, nothing may be turned.</summary>
    public void Add(string id, float[] was)
    {
        Append(Line(id, was));
        _owed[id] = was;
    }

    /// <summary>It has it back.</summary>
    public void Paid(string id)
    {
        if (_owed.Remove(id))
        {
            if (_owed.Count == 0)
            {
                File.Delete(_mine);
            }
            else
            {
                Append(Line(id, null));
            }
        }
    }

    private static bool TryDelete(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void Append(string line)
    {
        if (_isTorn && File.Exists(_mine))
        {
            // All of it anew, beside the old one, which counts until this is whole.
            var all = new StringBuilder();
            foreach (KeyValuePair<string, float[]> one in _owed)
            {
                all.Append(Line(one.Key, one.Value));
            }
            string fresh = _mine + ".new";
            File.Delete(fresh);
            Write(fresh, all + line);
            File.Replace(fresh, _mine, null);
            _isTorn = false;
            return;
        }
        _isTorn = true;
        Write(_mine, line);
        _isTorn = false;
    }

    private static void Write(string path, string text)
    {
        using FileStream file = new(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        file.Write(bytes, 0, bytes.Length);
        file.Flush(true); // On the disk itself, also when the PC goes off now.
    }

    internal static string Line(string id, float[] was)
    {
        var line = new StringBuilder();
        for (int i = 0; was != null && i < was.Length; i++)
        {
            line.Append(i > 0 ? " " : "").Append(was[i].ToString("R", CultureInfo.InvariantCulture));
        }
        return line.Append('\t').Append(id).Append('\n').ToString();
    }

    internal static Dictionary<string, float[]> Read(string text)
    {
        var owed = new Dictionary<string, float[]>();
        for (int from = 0, to; (to = text.IndexOf('\n', from)) >= 0; from = to + 1)
        {
            string line = text.Substring(from, to - from);
            int tab = line.IndexOf('\t');
            if (tab == 0)
            {
                owed.Remove(line.Substring(1));
            }
            else if (tab > 0 && line.Length < LongestLine && Loudness(line.Substring(0, tab)) is float[] was)
            {
                owed[line.Substring(tab + 1)] = was;
            }
        }
        return owed;
    }

    private static float[] Loudness(string text)
    {
        string[] parts = text.Split(' ');
        var was = new float[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts.Length > MostChannels || !float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out was[i])
                || !(was[i] >= 0f && was[i] <= 1f))
            {
                return null;
            }
        }
        return was;
    }

    // ---------- Whose file it is ----------

    internal static string NameOf(int process, long since) => $"{Start}{process}-{since:x}{End}";

    internal static bool TryName(string file, out int process, out long since)
    {
        process = 0;
        since = 0;
        string[] parts = file.StartsWith(Start, StringComparison.OrdinalIgnoreCase) && file.EndsWith(End, StringComparison.OrdinalIgnoreCase)
            ? file.Substring(Start.Length, file.Length - Start.Length - End.Length).Split('-') : Array.Empty<string>();
        return parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out process)
            && long.TryParse(parts[1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out since);
    }

    /// <summary>Whether the game that wrote it still runs. Then it will see to it by itself.</summary>
    private static bool IsAlive(string file)
    {
        if (!TryName(file, out int id, out long since))
        {
            return false;
        }
        try
        {
            using Process process = Process.GetProcessById(id);
            // One that is gone is still found while another program, such as a launcher, keeps an eye on it.
            return !process.HasExited && Math.Abs(process.StartTime.ToUniversalTime().Ticks - since) < TimeSpan.TicksPerSecond * 2;
        }
        catch (Exception)
        {
            return false; // There is none with this number, or it is somebody else's now.
        }
    }
}
