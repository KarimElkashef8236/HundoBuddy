using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace HundoBuddy.Tube;

/// <summary>What the page says about YouTube's player, a few times a second.</summary>
internal struct TubeReport
{
    /// <summary>YouTube's own numbers: -1 not begun, 0 ended, 1 plays, 2 paused, 3 loads, 5 ready to play.</summary>
    internal const int NotBegun = -1, Ended = 0, Plays = 1, Paused = 2, Buffers = 3, Cued = 5;

    public int State;
    public double Into, Length;
    public bool IsLive, IsSeen;
    public string Video; // Null when there is none.

    /// <summary>Which of our loads it belongs to, so that nothing old is taken for something new.</summary>
    public int Turn;

    public int Width, Height;
}

/// <summary>
/// The words that go to the page and back: a name and what belongs to it, with tabs in between. Whatever goes there is
/// made here, of ids that were checked and of numbers. Pure code, for testing.
/// </summary>
internal static class TubeWords
{
    private const double Longest = 360000; // Seconds. A live stream can be open for days.

    public const string Play = "play", Pause = "pause", Bye = "bye";

    /// <summary>Null for an id that isn't one.</summary>
    /// <param name="startsIn">Seconds until it may begin.</param>
    /// <param name="turn">Comes back in every report about it.</param>
    public static string Load(string video, double at, double startsIn, int turn) =>
        TubeLink.IsVideo(video) ? "load\t" + turn.ToString(CultureInfo.InvariantCulture) + "\t" + video + "\t" + Number(at) + "\t" + Number(startsIn) : null;

    /// <summary>Asks what is in a playlist. Null for an id that isn't one.</summary>
    public static string List(string list, int turn) =>
        TubeLink.IsList(list) ? "list\t" + turn.ToString(CultureInfo.InvariantCulture) + "\t" + list : null;

    public static string Seek(double to) => "seek\t" + Number(to);

    /// <summary>A pause that ends by itself.</summary>
    public static string Hold(double seconds) => "hold\t" + Number(seconds);

    public static string Volume(int percent) => "vol\t" + Math.Min(Math.Max(percent, 0), 100).ToString(CultureInfo.InvariantCulture);

    private static string Number(double value) =>
        (value > 0 ? Math.Min(value, Longest) : 0).ToString("0.###", CultureInfo.InvariantCulture); // Also for what is no number.

    /// <summary>"now", and the size in "wait".</summary>
    public static bool ReadReport(string[] words, out TubeReport report)
    {
        report = default;
        if (words.Length == 4 && words[0] == "wait")
        {
            report.State = TubeReport.NotBegun;
            return ReadSize(words, 1, ref report);
        }
        if (words.Length != 10 || words[0] != "now" || !Whole(words[1], int.MaxValue, out report.Turn)
            || !int.TryParse(words[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out report.State)
            || !Fraction(words[3], out report.Into) || !Fraction(words[4], out report.Length))
        {
            return false;
        }
        report.IsLive = words[5] == "1";
        report.Video = TubeLink.IsVideo(words[6]) ? words[6] : null;
        return ReadSize(words, 7, ref report);
    }

    private static bool ReadSize(string[] words, int from, ref TubeReport report)
    {
        report.IsSeen = words[from + 2] == "1";
        return Whole(words[from], 16384, out report.Width) && Whole(words[from + 1], 16384, out report.Height);
    }

    /// <summary>The ids in "ids". Empty when the list can't be read. Null when the words are something else.</summary>
    public static string[] ReadList(string[] words, string list) =>
        words.Length != 3 || words[0] != "ids" || words[1] != list ? null
        : Array.FindAll(words[2].Split(','), TubeLink.IsVideo);

    internal static bool Whole(string text, int most, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value <= most;

    private static bool Fraction(string text, out double value) =>
        double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && value < 1e9;
}

/// <summary>Everything about YouTube on the radio that can be decided without Unity and without a browser.</summary>
internal static class TubeRules
{
    // ---------- The browser ----------

    /// <summary>Edge, or else Chrome, or null.</summary>
    /// <param name="programs">The two folders for programs, then the player's own.</param>
    public static string BrowserIn(Func<string, bool> isThere, params string[] programs)
    {
        foreach (string browser in new[] { @"Microsoft\Edge\Application\msedge.exe", @"Google\Chrome\Application\chrome.exe" })
        {
            foreach (string folder in programs)
            {
                if (!string.IsNullOrEmpty(folder) && isThere(Path.Combine(folder, browser)))
                {
                    return Path.Combine(folder, browser);
                }
            }
        }
        return null;
    }

    /// <summary>
    /// The browser's command line. Only our own address and folder are in it, never anything from a link or a friend. If
    /// one of the two isn't what it has to be, there is no command line.
    /// </summary>
    public static string Arguments(string address, string profile, int width, int height, bool isMute)
    {
        if (!IsOurs(address) || profile.IndexOf('"') >= 0 || !Path.IsPathRooted(profile))
        {
            throw new ArgumentException("Not an address and a folder of ours.");
        }
        return $"--app=\"{address}\" --user-data-dir=\"{profile.TrimEnd('\\', '/')}\""
            // Nothing that asks something, signs in, or runs on without a window.
            + " --no-first-run --no-default-browser-check --hide-crash-restore-bubble --disable-sync --disable-extensions"
            + " --disable-background-mode --disable-component-update"
            // Edge signs in by itself with the account of Windows, even in a new folder, and writes name and mail into it.
            + " --allow-browser-signin=false"
            // The radio's key was pressed, but the browser didn't see that.
            + " --autoplay-policy=no-user-gesture-required"
            // The window lies behind the game. It must go on drawing, or there is no picture to copy. And the keys for
            // music on a keyboard, and the radio's place for the music of this PC, are for the player's own programs.
            + " --disable-features=CalculateNativeWinOcclusion,HardwareMediaKeyHandling,msEdgeSidebarV2,Translate,msImplicitSignin,msForceBrowserSignIn"
            + " --disable-backgrounding-occluded-windows --disable-renderer-backgrounding"
            + " --force-device-scale-factor=1 --disk-cache-size=104857600"
            + $" --window-size={width + 16},{height + 39} --window-position=40,40"
            + (isMute ? " --mute-audio" : "");
    }

    internal static bool IsOurs(string address)
    {
        const string Start = "http://localhost:";
        string[] parts = address.StartsWith(Start, StringComparison.Ordinal) ? address.Substring(Start.Length).Split('/') : Array.Empty<string>();
        return parts.Length == 3 && TubeWords.Whole(parts[0], 65535, out int port) && port > 0 && parts[1].Length == 32
            && Array.TrueForAll(parts[1].ToCharArray(), c => c is >= '0' and <= '9' or >= 'a' and <= 'f') && parts[2].Length == 0;
    }

    /// <summary>The browser's folder. A second game on this PC, or a browser that was left over, has the first one.</summary>
    public static string Profile(string folder, int which) => Path.Combine(folder, which == 0 ? "youtube" : "youtube-" + (which + 1));

    // ---------- The picture ----------

    /// <summary>Where the page is in the picture of the whole window. False while the two don't fit each other yet.</summary>
    /// <param name="left">Pixels to leave out on the left. Above, whatever is higher than the page is the browser's title bar.</param>
    public static bool Cut(int width, int height, int pageWidth, int pageHeight, int widestFrame, int longestTitle, out int left)
    {
        left = (width - pageWidth) / 2;
        return pageWidth >= 16 && pageHeight >= 16 && width >= pageWidth && height >= pageHeight && width - pageWidth <= widestFrame
            && height - pageHeight <= longestTitle;
    }

    /// <summary>How many pixels a picture has together with its smaller copies, each half as big, down to a single one.</summary>
    public static int PixelsWithCopies(int width, int height)
    {
        int all = width * height;
        while (width > 1 || height > 1)
        {
            width = Math.Max(1, width / 2);
            height = Math.Max(1, height / 2);
            all += width * height;
        }
        return all;
    }

    /// <summary>Makes the smaller copies behind the picture. Each pixel is the middle of four.</summary>
    public static void MakeCopies(int[] pixels, int width, int height)
    {
        int from = 0;
        while (width > 1 || height > 1)
        {
            int to = from + width * height, w = Math.Max(1, width / 2), h = Math.Max(1, height / 2);
            int right = width > 1 ? 1 : 0, down = height > 1 ? width : 0;
            for (int y = 0; y < h; y++)
            {
                int at = from + y * 2 * width, into = to + y * w;
                for (int x = 0; x < w; x++, at += 2)
                {
                    pixels[into + x] = Middle(Middle(pixels[at], pixels[at + right]), Middle(pixels[at + down], pixels[at + down + right]));
                }
            }
            from = to;
            width = w;
            height = h;
        }
    }

    /// <summary>Of all four parts of the two colours at once.</summary>
    private static int Middle(int a, int b) => (a & b) + (int)(((uint)(a ^ b) & 0xFEFEFEFE) >> 1);

    // Not constants, so they can be tried out while the game runs. Metres, and pictures a second.
    internal static float Near = 6f;
    internal static int Often = 30, Seldom = 5;

    /// <summary>Milliseconds between two copies of the picture. 0: none, the last one stays.</summary>
    /// <param name="moves">It plays or loads, for somebody who is aboard.</param>
    /// <param name="looks">A screen with it is in view.</param>
    /// <param name="metres">To the nearest one.</param>
    public static int PictureEvery(bool moves, bool looks, float metres) => !moves ? 0 : 1000 / (looks && metres <= Near ? Often : Seldom);

    // ---------- What goes wrong ----------

    /// <summary>What YouTube's number for an error means.</summary>
    /// <param name="hasTitle">
    /// It has said what the video is called. The number for a video that its owner only allows on YouTube also comes for
    /// one that doesn't exist, but then there is no title.
    /// </param>
    public static TubeTrouble TroubleOf(int code, bool hasTitle)
    {
        switch (code)
        {
            case 100: return TubeTrouble.Gone;
            case 101:
            case 150: return hasTitle ? TubeTrouble.OnlyOnYouTube : TubeTrouble.Gone;
            case 152:
            case 153: return TubeTrouble.NotKnown;
            default: return TubeTrouble.Unplayable;
        }
    }

    /// <summary>Only this video is the matter, so another one may do.</summary>
    public static bool IsOnlyThisOne(TubeTrouble trouble) => trouble is TubeTrouble.OnlyOnYouTube or TubeTrouble.Gone or TubeTrouble.Unplayable;

    /// <summary>What fits into the line under the title, in letters. What it is about stands above it.</summary>
    internal const int LongestLine = 38;

    /// <summary>One plain line for the set, or null.</summary>
    public static string Say(TubeTrouble trouble)
    {
        switch (trouble)
        {
            case TubeTrouble.None: return null;
            case TubeTrouble.NoBrowser: return "YouTube needs Edge or Chrome";
            case TubeTrouble.InUse: return "YouTube is still open from before";
            case TubeTrouble.NotStarted: return "YouTube's window didn't open";
            case TubeTrouble.ClosedByHand: return "You closed YouTube's window";
            case TubeTrouble.Crashed: return "YouTube's window has stopped";
            case TubeTrouble.Offline: return "No answer from YouTube";
            case TubeTrouble.NotKnown: return "YouTube doesn't accept this player";
            case TubeTrouble.Blocked: return "The browser doesn't let it play";
            case TubeTrouble.OnlyOnYouTube: return "Its owner allows it only on YouTube";
            case TubeTrouble.Gone: return "This video is gone";
            default: return "This video can't be played here";
        }
    }

    // ---------- What is heard ----------

    /// <summary>For YouTube's own volume, 0 to 100. As long as it can be heard at all, it isn't quite 0.</summary>
    public static int Volume(float loud) => loud > 0f ? Math.Max(1, (int)Math.Round(Math.Min(loud, 1f) * 100f)) : 0; // Also for NaN.

    // ---------- What is read ----------

    private const int LongestTitle = 80;

    /// <summary>
    /// A title from outside, for the game's text fields: one line, not too long, and nothing in it that they take for
    /// formatting or that turns the writing around. Letters that need two places, such as most emoji, aren't in the
    /// game's fonts anyway.
    /// </summary>
    public static string Plain(string text)
    {
        var plain = new StringBuilder();
        bool hasGap = false;
        foreach (char c in text ?? "")
        {
            UnicodeCategory kind = char.GetUnicodeCategory(c);
            if (char.IsWhiteSpace(c) || kind == UnicodeCategory.Control)
            {
                hasGap = plain.Length > 0;
                continue;
            }
            if (kind is UnicodeCategory.Format or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned
                || c is >= '\uFE00' and <= '\uFE0F')
            {
                continue;
            }
            if (hasGap)
            {
                plain.Append(' ');
                hasGap = false;
            }
            plain.Append(c == '<' ? '(' : c == '>' ? ')' : c);
            if (plain.Length >= LongestTitle)
            {
                return plain.ToString(0, LongestTitle - 3).TrimEnd() + "...";
            }
        }
        return plain.ToString();
    }

    /// <summary>"1:05", or "1:02:05" when it takes hours.</summary>
    public static string Clock(double seconds)
    {
        int all = seconds > 0 && seconds < 1e9 ? (int)seconds : 0;
        return all < 3600 ? $"{all / 60}:{all % 60:00}" : $"{all / 3600}:{all / 60 % 60:00}:{all % 60:00}";
    }

    /// <summary>So many places further in a list, round and round. From below 0, which is none of them, to the first or the last.</summary>
    public static int Further(int at, int by, int count) =>
        count <= 0 ? -1 : (((at < 0 && by > 0 ? -1 : at < 0 ? 0 : at) + by) % count + count) % count;
}
