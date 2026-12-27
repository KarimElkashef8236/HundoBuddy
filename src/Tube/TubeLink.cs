using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HundoBuddy.Tube;

/// <summary>What came of reading a link.</summary>
internal enum TubeLinkIs : byte
{
    Good,
    /// <summary>There is no link at all.</summary>
    Nothing,
    /// <summary>One of another site.</summary>
    Elsewhere,
    /// <summary>YouTube's, but it leads to a channel. What plays there can't be told from the link.</summary>
    Channel,
    /// <summary>A list that only its owner can open, such as Watch later.</summary>
    Private,
    /// <summary>YouTube's, but neither to a video nor to a playlist.</summary>
    NoVideo,
}

/// <summary>
/// A video or a playlist on YouTube, read from a link that somebody copied, wrote into a file or sent. Only the ids are
/// taken out of it, and only when they are nothing but the letters, digits, - and _ that YouTube makes them of. Nothing else
/// of a link ever goes anywhere. Pure code, for testing.
/// </summary>
internal struct TubeLink : IEquatable<TubeLink>
{
    internal const int IdLength = 11, LongestList = 64, LongestLink = 2000, LatestStart = 86400;

    private static readonly HashSet<string> Hosts = new()
    {
        "youtube.com", "www.youtube.com", "m.youtube.com", "music.youtube.com", "youtube-nocookie.com", "www.youtube-nocookie.com",
    };

    private static readonly char[] AroundLinks = { ' ', '\t', '\r', '\n', '\u00A0', '<', '>', '"', '\'', '(', ')', '[', ']', '|', ',' };

    /// <summary>The id of the video, or null when it is a playlist from its start.</summary>
    public string Video;

    /// <summary>The id of the playlist, or null.</summary>
    public string List;

    /// <summary>Seconds into the video at which it is to begin.</summary>
    public int From;

    public bool IsNone => Video == null && List == null;

    /// <summary>The shortest link to the same.</summary>
    public string Address => List == null ? "https://youtu.be/" + Video + (From > 0 ? "?t=" + From : "")
        : Video == null ? "https://www.youtube.com/playlist?list=" + List
        : "https://www.youtube.com/watch?v=" + Video + "&list=" + List;

    /// <summary>The same thing to play. Where it begins doesn't count.</summary>
    public bool Equals(TubeLink other) => Video == other.Video && List == other.List;

    public static bool IsVideo(string id) => id != null && id.Length == IdLength && IsPlain(id);

    public static bool IsList(string id) => id != null && id.Length is >= 2 and <= LongestList && IsPlain(id);

    private static bool IsPlain(string id)
    {
        foreach (char c in id)
        {
            if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_'))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Finds the first link that can be used in a text, which may have more around it.</summary>
    public static TubeLinkIs Find(string text, out TubeLink link)
    {
        link = default;
        var best = TubeLinkIs.Nothing;
        if (text == null || text.Length > LongestLink * 4)
        {
            return best;
        }
        foreach (string word in text.Split(AroundLinks, StringSplitOptions.RemoveEmptyEntries))
        {
            TubeLinkIs found = Read(word, out link);
            if (found == TubeLinkIs.Good)
            {
                return found;
            }
            best = best is TubeLinkIs.Nothing or TubeLinkIs.Elsewhere && found != TubeLinkIs.Nothing ? found : best;
        }
        return best;
    }

    /// <summary>Reads one word.</summary>
    internal static TubeLinkIs Read(string word, out TubeLink link)
    {
        link = default;
        if (word.Length > LongestLink)
        {
            return TubeLinkIs.Nothing;
        }
        int scheme = word.IndexOf("://", StringComparison.Ordinal);
        string rest = word;
        if (scheme >= 0)
        {
            string how = word.Substring(0, scheme);
            if (!how.Equals("https", StringComparison.OrdinalIgnoreCase) && !how.Equals("http", StringComparison.OrdinalIgnoreCase))
            {
                return TubeLinkIs.Elsewhere;
            }
            rest = word.Substring(scheme + 3);
        }
        int hash = rest.IndexOf('#');
        rest = hash < 0 ? rest : rest.Substring(0, hash);
        int end = rest.IndexOfAny(new[] { '/', '?', '\\' });
        // With a name, a password or a port in it, it isn't one that YouTube gives out.
        string host = (end < 0 ? rest : rest.Substring(0, end)).ToLowerInvariant();
        bool isShort = host is "youtu.be" or "www.youtu.be";
        if (!isShort && !Hosts.Contains(host))
        {
            return scheme >= 0 || host.StartsWith("www.", StringComparison.Ordinal) ? TubeLinkIs.Elsewhere : TubeLinkIs.Nothing;
        }
        string more = end < 0 ? "" : rest.Substring(end);
        int asks = more.IndexOf('?');
        string[] path = (asks < 0 ? more : more.Substring(0, asks)).Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
        Dictionary<string, string> said = Said(asks < 0 ? "" : more.Substring(asks + 1));

        string first = path.Length > 0 ? path[0].ToLowerInvariant() : "", second = path.Length > 1 ? path[1] : null;
        said.TryGetValue("v", out string video);
        said.TryGetValue("list", out string list);
        if (isShort)
        {
            video = path.Length > 0 ? path[0] : null;
        }
        else if (first is "shorts" or "live" or "embed" or "v" or "e")
        {
            video = second;
        }
        else if (first is "channel" or "c" or "user" || first.StartsWith("@", StringComparison.Ordinal))
        {
            return TubeLinkIs.Channel;
        }
        else if (first is not ("watch" or "playlist"))
        {
            return TubeLinkIs.NoVideo;
        }
        link.Video = IsVideo(video) ? video : null;
        bool isPrivate = false;
        link.List = IsList(list) ? Usable(list, ref link.Video, out isPrivate) : null;
        said.TryGetValue("t", out string from);
        if (from == null)
        {
            said.TryGetValue("start", out from);
        }
        link.From = link.Video == null ? 0 : Seconds(from);
        return !link.IsNone ? TubeLinkIs.Good : isPrivate ? TubeLinkIs.Private : TubeLinkIs.NoVideo;
    }

    /// <summary>
    /// Some lists are not the same for two people. "Watch later" and what you liked can only be opened by you, and a mix is
    /// made up anew for whoever opens it. Then only the video counts.
    /// </summary>
    private static string Usable(string list, ref string video, out bool isPrivate)
    {
        isPrivate = list is "WL" or "LL" or "LM" or "HL";
        bool isMix = list.StartsWith("RD", StringComparison.Ordinal) && !list.StartsWith("RDCLAK", StringComparison.Ordinal);
        if (isMix && video == null && list.Length == IdLength + 2)
        {
            video = list.Substring(2); // The one that the mix was made from.
        }
        isPrivate |= isMix && video == null;
        return isPrivate || isMix ? null : list;
    }

    private static Dictionary<string, string> Said(string query)
    {
        var said = new Dictionary<string, string>();
        foreach (string part in query.Replace("&amp;", "&").Split('&'))
        {
            int at = part.IndexOf('=');
            if (at > 0 && !said.ContainsKey(part.Substring(0, at)))
            {
                said.Add(part.Substring(0, at), part.Substring(at + 1));
            }
        }
        return said;
    }

    /// <summary>"90", "90s", "1m30s" or "1h2m3s". 0 for anything else.</summary>
    internal static int Seconds(string text)
    {
        long all = 0, number = 0;
        bool hasDigits = false;
        foreach (char c in text ?? "")
        {
            if (c is >= '0' and <= '9')
            {
                number = Math.Min(number * 10 + (c - '0'), LatestStart);
                hasDigits = true;
                continue;
            }
            int unit = c switch { 'h' => 3600, 'm' => 60, 's' => 1, _ => 0 };
            if (unit == 0 || !hasDigits)
            {
                return 0;
            }
            all += number * unit;
            number = 0;
            hasDigits = false;
        }
        return (int)Math.Min(all + number, LatestStart);
    }

    /// <summary>What to tell somebody whose link can't be used, or null. One short line, see TubeRules.LongestLine.</summary>
    public static string WhyNot(TubeLinkIs what)
    {
        switch (what)
        {
            case TubeLinkIs.Good: return null;
            case TubeLinkIs.Elsewhere: return "That link isn't from YouTube";
            case TubeLinkIs.Channel: return "That is a channel, not a video";
            case TubeLinkIs.Private: return "Nobody but you can open that list";
            case TubeLinkIs.NoVideo: return "There is no video in that link";
            default: return "Copy a link from YouTube first";
        }
    }
}

/// <summary>
/// What plays, as the text that the radio gives to every game. Where in it everybody has to be comes with it, from the
/// radio. It is written and read here and nowhere else, and what comes from a friend is checked like any link.
/// </summary>
internal struct TubeTune
{
    private const int MostPlace = 9999, EarliestStart = 20;

    public string Video, List; // List is null for a single video.
    public int Place;          // In the list, from 0.

    /// <summary>A number that is new each time something is started. The same video twice in a row is not the same tune.</summary>
    public int Mark;

    /// <summary>
    /// The second it is at when it is shared, in milliseconds: below 0 it begins that much later, so that both can load it
    /// first. The radio only knows when it was shared, and everybody adds this to it.
    /// </summary>
    public int From;

    public string Pack()
    {
        var text = new StringBuilder(Video);
        return text.Append('|').Append(List).Append('|').Append(Place).Append('|').Append(Mark & 0xFFFFFF).Append('|')
            .Append(From.ToString(CultureInfo.InvariantCulture)).ToString();
    }

    /// <summary>What goes into From.</summary>
    public static int Milliseconds(double seconds) => (int)Math.Round(Math.Max(-EarliestStart, Math.Min(seconds, TubeLink.LatestStart)) * 1000);

    public static bool Unpack(string text, out TubeTune tune)
    {
        tune = default;
        string[] parts = text == null || text.Length > 120 ? Array.Empty<string>() : text.Split('|');
        if (parts.Length != 5 || !TubeLink.IsVideo(parts[0]) || (parts[1].Length > 0 && !TubeLink.IsList(parts[1]))
            || !TubeWords.Whole(parts[2], MostPlace, out tune.Place) || !TubeWords.Whole(parts[3], 0xFFFFFF, out tune.Mark))
        {
            return false;
        }
        bool isLater = parts[4].StartsWith("-", StringComparison.Ordinal);
        if (!TubeWords.Whole(isLater ? parts[4].Substring(1) : parts[4], (isLater ? EarliestStart : TubeLink.LatestStart) * 1000, out tune.From))
        {
            return false;
        }
        tune.From = isLater ? -tune.From : tune.From;
        tune.Video = parts[0];
        tune.List = parts[1].Length > 0 ? parts[1] : null;
        return true;
    }
}
