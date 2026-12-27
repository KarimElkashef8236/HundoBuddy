using System;

namespace HundoBuddy;

/// <summary>One program on this PC that can play music, as Windows says it. Never changed once it is there.</summary>
internal sealed class PcPlayer
{
    /// <summary>What Windows calls it: "Spotify.exe", "Chrome", "MSEdge" and the like.</summary>
    public string App;

    public bool Plays;

    /// <summary>It runs, but has told Windows nothing yet, so there is only a key to press for it. See SpotifyProgram.</summary>
    public bool IsMute;

    /// <summary>What it plays. Empty unless it was asked, which only happens for the one the radio stands at.</summary>
    public string Title = "", Artist = "";

    public double Length; // Seconds. 0 when it doesn't say.
    public double At;     // Seconds, when it last said so.
    public long SaidAt;   // And when that was, in 100 ns since 1601 (DateTime.ToFileTimeUtc).
    public double Speed = 1;

    /// <summary>How far it is. Programs only say so now and then.</summary>
    public double Into(DateTime now)
    {
        double passed = Plays && SaidAt > 0 ? Math.Max(0, now.ToFileTimeUtc() - SaidAt) * 1e-7 * Speed : 0;
        return Math.Max(0, Math.Min(At + passed, Length));
    }

    public bool IsSame(PcPlayer other) => other != null && App == other.App && Plays == other.Plays && IsMute == other.IsMute && Title == other.Title && Artist == other.Artist && Length == other.Length && At == other.At
        && SaidAt == other.SaidAt && Speed == other.Speed;
}

/// <summary>
/// The names of programs. Windows has two for each: one for what it plays, and the path of its file for its sound. Which
/// belong together is only a matter of how they are written. Pure code, for testing.
/// </summary>
internal static class PcPrograms
{
    internal const string Spotify = "Spotify.exe";

    /// <summary>For tests: the only program there is, so that they never press a key in one that somebody uses. Null in a real game.</summary>
    internal static string OnlyOne;

    private const int LongestName = 20;

    // Words in what Windows calls a program that are never the program: "com.squirrel.TIDAL.TIDAL".
    private static readonly string[] NoNames = { "com", "org", "net", "app", "www", "squirrel", "electron", "update", "music", "player" };

    public static bool IsSpotify(string app) => app != null && app.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>Whether two names are the same program. Spotify's own download and the one of Microsoft's shop have different ones.</summary>
    public static bool IsSame(string app, string other) => app == other || (IsSpotify(app) && IsSpotify(other));

    /// <summary>What it is called for a player.</summary>
    public static string NameOf(string app)
    {
        if (string.IsNullOrEmpty(app))
        {
            return "";
        }
        if (IsSpotify(app))
        {
            return "Spotify";
        }
        string exe = ExeOf(app) ?? app;
        switch (exe.ToLowerInvariant())
        {
            case "chrome.exe": return "Chrome";
            case "msedge.exe": return "Edge";
            case "firefox.exe": return "Firefox";
            case "opera.exe": return "Opera";
            case "vlc.exe": return "VLC";
        }
        if (app.IndexOf("ZuneMusic", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "Media Player";
        }
        if (app.IndexOf("AppleMusic", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "Apple Music";
        }
        // "TIDAL.exe", "com.squirrel.TIDAL.TIDAL" and "Maker.Program_hash!App": the last word before all that.
        string name = app.Split('!')[0];
        name = name.IndexOf('_') > 0 && app.IndexOf('!') > 0 ? name.Substring(0, name.IndexOf('_')) : name;
        name = name.Substring(name.LastIndexOf('\\') + 1);
        name = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name;
        name = name.Substring(name.TrimEnd('.').LastIndexOf('.') + 1).Trim('.', ' ');
        name = name.Length > LongestName ? name.Substring(0, LongestName) : name;
        return name.Length == 0 ? "Another program" : char.ToUpperInvariant(name[0]) + name.Substring(1);
    }

    /// <summary>Whether a sound in the mixer is this program's.</summary>
    /// <param name="id">The device, then the path of its file, then %b. See ISoundSession.</param>
    public static bool IsSoundOf(string id, string app)
    {
        int from = id?.IndexOf('|') ?? -1, to = from < 0 ? -1 : id.IndexOf("%b", from, StringComparison.Ordinal);
        if (to < 0 || string.IsNullOrEmpty(app))
        {
            return false;
        }
        string path = id.Substring(from + 1, to - from - 1), file = path.Substring(path.LastIndexOf('\\') + 1);
        int family = app.IndexOf('!');
        if (family > 0)
        {
            // From Microsoft's shop: "Maker.Program_hash!App" lies in "...\Maker.Program_1.2.3.0_x64__hash\Program.exe".
            string[] parts = app.Substring(0, family).Split('_');
            return parts.Length == 2 && Has(path, "\\" + parts[0] + "_") && Has(path, "__" + parts[1] + "\\");
        }
        if (ExeOf(app) is string exe)
        {
            return string.Equals(file, exe, StringComparison.OrdinalIgnoreCase);
        }
        string name = file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file.Substring(0, file.Length - 4) : file;
        return name.Length >= 3 && Array.IndexOf(NoNames, name.ToLowerInvariant()) < 0 && Array.Exists(app.Split('.', ' ', '-', '_'), part => string.Equals(part, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The name of its file, or null when its own name doesn't say.</summary>
    private static string ExeOf(string app)
    {
        if (app.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return app.Substring(app.LastIndexOf('\\') + 1);
        }
        if (IsNumber(app))
        {
            return "firefox.exe"; // It calls itself by a number made of its folder.
        }
        return IsOne(app, "MSEdge") ? "msedge.exe" : IsOne(app, "Chrome") ? "chrome.exe"
            : app.StartsWith("OperaSoftware", StringComparison.OrdinalIgnoreCase) ? "opera.exe" : null;
    }

    private static bool IsOne(string app, string name) =>
        app.StartsWith(name, StringComparison.OrdinalIgnoreCase) && (app.Length == name.Length || app[name.Length] == '.');

    private static bool IsNumber(string app) => app.Length is 15 or 16 && Array.TrueForAll(app.ToCharArray(), Uri.IsHexDigit);

    private static bool Has(string text, string part) => text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>
    /// Which one the radio takes: the one you chose, else the one it had the last time, else Spotify, else one that plays.
    /// </summary>
    /// <param name="chosen">What you chose from the list, or null.</param>
    /// <param name="has">What it played the last time, or null.</param>
    public static PcPlayer Pick(PcPlayer[] all, string chosen, string has) =>
        Find(all, chosen) ?? Find(all, has) ?? Find(all, Spotify) ?? Array.Find(all, one => one.Plays) ?? (all.Length > 0 ? all[0] : null);

    /// <summary>This program in what there is, or null. One that plays, if it is there twice. Asked every frame, so without garbage.</summary>
    public static PcPlayer Find(PcPlayer[] all, string app)
    {
        PcPlayer found = null;
        for (int i = 0; app != null && i < all.Length; i++)
        {
            if (IsSame(all[i].App, app) && (found == null || (all[i].Plays && !found.Plays)))
            {
                found = all[i];
            }
        }
        return found;
    }

    /// <summary>Another one that plays, or null.</summary>
    public static PcPlayer Beside(PcPlayer[] all, string app)
    {
        foreach (PcPlayer one in all)
        {
            if (one.Plays && !IsSame(one.App, app))
            {
                return one;
            }
        }
        return null;
    }

    /// <summary>
    /// How loud a program is to be, from PlayerLoudness.Least to 1. There are only 12 decibels between them, and the ship needs far
    /// more from the bridge to the stern. So the knob goes over all of them in equal steps, and what the ship does is made
    /// smaller, so that an alarm, a bulkhead and a voice can still be told apart.
    /// </summary>
    /// <param name="here">How much of it gets to you: the way to the set, bulkheads, alarms and voices. 0 to 1.</param>
    /// <param name="knob">Above 0, to 1.</param>
    public static float Loudness(float here, float knob)
    {
        double loud = Math.Pow(PlayerLoudness.Least, (1 - Math.Min(1, Math.Max(0.1, knob))) / 0.9) * Math.Pow(Math.Min(1, Math.Max(0, here)), _ship);
        return loud >= PlayerLoudness.Least ? (float)loud : PlayerLoudness.Least; // Also when one of them isn't a number.
    }

    private static double _ship = 0.6; // Not a constant, so it can be tried out while the game runs.
}
