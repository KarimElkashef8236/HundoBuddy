using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using HundoBuddy.Tube;

namespace HundoBuddyTests;

/// <summary>YouTube on the ship's radio, without YouTube, a browser or the internet. The real thing is TubeLive.</summary>
internal static class TubeTests
{
    private const string A = "dQw4w9WgXcQ", B = "jNQXAC9IVRw", C = "4xDzrJKXOOY", L = "PLFgquLnL59alCl_2TQvOiD5Vgm1hCaGSI";
    private const string Secret = "0123456789abcdef0123456789abcdef", Host = "localhost:5123";

    public static void Run()
    {
        Links();
        LinksFromHell();
        Tunes();
        Words();
        CommandLine();
        Pictures();
        Titles();
        Texts();
        Songs();
        Requests();
        Server();
        Attack();
        WordsFromHell();
        FriendsFromHell();
        Page();
        Times();
        Steps();
        Player();
        Together();
        Consent();
        Trouble();
        Lists();
        LaterWishes();
        TubeSourceTests.Run();
        Evenings();
    }

    private static void Check(string what, bool ok, string more = "") => Program.Check("youtube: " + what, ok, more);

    // ---------- Links ----------

    private static void Links()
    {
        string wrong = "";
        void Is(string text, string video, string list = null, int from = 0)
        {
            TubeLinkIs what = TubeLink.Find(text, out TubeLink link);
            if (what != TubeLinkIs.Good || link.Video != video || link.List != list || link.From != from)
            {
                wrong += $"{text}: {what} {link.Video} {link.List} {link.From}; ";
            }
        }
        void Not(string text, TubeLinkIs why)
        {
            TubeLinkIs what = TubeLink.Find(text, out TubeLink link);
            if (what != why || !link.IsNone)
            {
                wrong += $"{text}: {what}; ";
            }
        }
        Is("https://www.youtube.com/watch?v=" + A, A);
        Is("  https://youtu.be/" + A + "?si=AbC_123&t=90 \r\n", A, null, 90);
        Is("http://youtube.com/watch?app=desktop&v=" + A + "&t=1m30s", A, null, 90);
        Is("youtube.com/watch?v=" + A + "#t=5", A);
        Is("https://m.youtube.com/watch?v=" + A + "&feature=share", A);
        Is("https://music.youtube.com/watch?v=" + A + "&list=" + L, A, L);
        Is("https://www.youtube.com/shorts/" + A + "?feature=share", A);
        Is("https://www.youtube.com/live/" + C + "?si=x", C);
        Is("https://www.youtube.com/embed/" + A + "?start=12", A, null, 12);
        Is("https://www.youtube-nocookie.com/embed/" + A, A);
        Is("https://www.youtube.com/playlist?list=" + L, null, L);
        Is("https://music.youtube.com/playlist?list=OLAK5uy_kqAbCdEfGhIjKlMnOpQrStUvWxYz01234", null, "OLAK5uy_kqAbCdEfGhIjKlMnOpQrStUvWxYz01234");
        Is("https://www.youtube.com/watch?v=" + A + "&amp;list=" + L + "&amp;index=3", A, L);
        Is("HTTPS://WWW.YouTube.COM/watch?v=" + A, A);
        Is("Listen to this: https://youtu.be/" + A + ", it's good", A);
        Is("\"https://youtu.be/" + A + "\"", A);
        Is("https://example.com/ https://youtu.be/" + A, A);
        Is("https://www.youtube.com/watch?v=" + A + "&list=WL", A);
        Is("https://www.youtube.com/watch?v=" + A + "&list=RD" + A + "&start_radio=1", A);
        Is("https://www.youtube.com/playlist?list=RD" + A, A);
        Is("https://music.youtube.com/playlist?list=RDCLAK5uy_kmPRjHDECIcuVwnKsx", null, "RDCLAK5uy_kmPRjHDECIcuVwnKsx");
        Is("https://youtu.be/" + A + "?t=1h2m3s", A, null, 3723);
        Is("https://youtu.be/" + A + "?t=99999999999999999999", A, null, TubeLink.LatestStart);
        Is("https://youtu.be/" + A + "?t=-5", A);
        Check("every kind of link that YouTube gives out is read", wrong == "", wrong);

        wrong = "";
        Not("", TubeLinkIs.Nothing);
        Not(null, TubeLinkIs.Nothing);
        Not("just some words", TubeLinkIs.Nothing);
        Not(A, TubeLinkIs.Nothing);
        Not("https://open.spotify.com/track/4cOdK2wGLETKBW3PvgPWqT", TubeLinkIs.Elsewhere);
        Not("https://www.youtube.com.evil.example/watch?v=" + A, TubeLinkIs.Elsewhere);
        Not("https://evilyoutube.com/watch?v=" + A, TubeLinkIs.Elsewhere);
        Not("https://youtube.com@evil.example/watch?v=" + A, TubeLinkIs.Elsewhere);
        Not("https://evil.example/https://youtu.be/" + A, TubeLinkIs.Elsewhere);
        Not("https://youtube.com:8080/watch?v=" + A, TubeLinkIs.Elsewhere);
        Not("https://evil.example\\@youtube.com/watch?v=" + A, TubeLinkIs.Elsewhere);
        Not("javascript://youtube.com/watch?v=" + A, TubeLinkIs.Elsewhere);
        Not("file://youtu.be/" + A, TubeLinkIs.Elsewhere);
        Not("https://www.youtube.com/@somebody/live", TubeLinkIs.Channel);
        Not("https://www.youtube.com/channel/UCabcdefghijklmnopqrstuv", TubeLinkIs.Channel);
        Not("https://www.youtube.com/playlist?list=WL", TubeLinkIs.Private);
        Not("https://www.youtube.com/playlist?list=LL", TubeLinkIs.Private);
        Not("https://www.youtube.com/", TubeLinkIs.NoVideo);
        Not("https://www.youtube.com/watch?v=short", TubeLinkIs.NoVideo);
        Not("https://www.youtube.com/watch?v=" + A + "x", TubeLinkIs.NoVideo);
        Not("https://www.youtube.com/watch?v=dQw4w9WgX%22", TubeLinkIs.NoVideo);
        Not("https://youtu.be/dQw4w9Wg\u0440cQ", TubeLinkIs.NoVideo); // One of the letters is Russian.
        Not("https://www.youtube.com/feed/subscriptions", TubeLinkIs.NoVideo);
        Not(new string('a', 100000), TubeLinkIs.Nothing);
        Check("anything else is refused, and for the right reason", wrong == "", wrong);
        TubeLinkIs[] whys = Enum.GetValues(typeof(TubeLinkIs)).Cast<TubeLinkIs>().ToArray();
        Check("each reason has its own line", TubeLink.WhyNot(TubeLinkIs.Good) == null && whys.Select(TubeLink.WhyNot).Distinct().Count() == whys.Length);
        TubeLink.Find("https://www.youtube.com/watch?v=" + A + "&list=" + L, out TubeLink both);
        TubeLink.Find("https://www.youtube.com/playlist?list=" + L, out TubeLink list);
        bool same = true;
        foreach (TubeLink one in new[] { both, list, new TubeLink { Video = A }, new TubeLink { Video = A, From = 75 } })
        {
            same &= TubeLink.Find(one.Address, out TubeLink again) == TubeLinkIs.Good && again.Equals(one) && again.From == one.From;
        }
        Check("a link that was kept leads to the same", same);
    }

    /// <summary>Whatever is on a clipboard: nothing but ids of plain letters may come out, and never an error.</summary>
    private static void LinksFromHell()
    {
        var random = new Random(11);
        string[] parts =
        {
            "https://", "http://", "://", "youtu.be/", "www.youtube.com", "/watch?v=", "&list=", "?list=", "&t=", "/shorts/", "/embed/", A, L, "PL", "RD", "\"", "'", "<script>",
            "\t", "\n", " ", "&", "=", "?", "#", "/", "\\", "%00", "\0", "--proxy-server=evil", "\u202E", "\uD83C", "..", "@", ":80", ";", "|", "&amp;",
        };
        Regex video = new("^[A-Za-z0-9_-]{11}$"), list = new("^[A-Za-z0-9_-]{2,64}$");
        string wrong = "";
        int good = 0;
        for (int i = 0; i < 200000 && wrong == ""; i++)
        {
            string text = (i % 4 == 0 ? "https://www.youtube.com/watch?v=" + A : i % 4 == 1 ? "https://youtu.be/" : "")
                + string.Concat(Enumerable.Range(0, random.Next(1, 9)).Select(_ => parts[random.Next(parts.Length)]));
            try
            {
                if (TubeLink.Find(text, out TubeLink link) != TubeLinkIs.Good)
                {
                    wrong += link.IsNone ? "" : "not good, but something came out of " + text;
                    continue;
                }
                good++;
                if ((link.Video != null && !video.IsMatch(link.Video)) || (link.List != null && !list.IsMatch(link.List)) || link.IsNone
                    || !Regex.IsMatch(link.Address, @"^https://[\w./?=&-]+$"))
                {
                    wrong += text;
                }
            }
            catch (Exception e)
            {
                wrong += text + ": " + e.GetType().Name;
            }
        }
        Check("200,000 made-up links: only clean ids come out", wrong == "" && good > 1000, $"{good} were good {wrong}");
    }

    private static void Tunes()
    {
        var random = new Random(3);
        bool same = true;
        for (int i = 0; i < 2000; i++)
        {
            var tune = new TubeTune { Video = random.Next(2) == 0 ? A : C, List = random.Next(2) == 0 ? L : null, Place = random.Next(10000), Mark = random.Next(0x1000000), From = random.Next(-20000, 86400001) };
            same &= TubeTune.Unpack(tune.Pack(), out TubeTune got) && got.Equals(tune) && tune.Pack().Length <= 120;
        }
        Check("what plays is read as it was written", same);
        string[] bad =
        {
            null, "", "||||", A, A + "||0|1", A + "||0|1|2|3", A + "||-1|1|0", A + "|| 1|1|0", A + "||1||0", "x||0|1|0", A + "|<b>|0|1|0", A + "\"|" + L + "|0|1|0", A + "||0|99999999|0",
            A + "||10000|1|0", A + "|" + new string('a', 65) + "|0|1|0", A + "||0|1|0" + new string(' ', 200), A.Replace('d', '\u0501') + "||0|1|0", A + "||0|1|", A + "||0|1|-",
            A + "||0|1|--5", A + "||0|1|-20001", A + "||0|1|86400001", A + "||0|1|1.5", A + "||0|1|1e3", A + "||0|1|99999999999",
        };
        string read = string.Join(" ", bad.Where(one => TubeTune.Unpack(one, out _)));
        Check("and nothing else is taken for it", read == "", read);
        Check("the second it begins at", TubeTune.Milliseconds(-2.9) == -2900 && TubeTune.Milliseconds(90) == 90000 && TubeTune.Milliseconds(-100) == -20000
            && TubeTune.Milliseconds(1e9) == 86400000);
    }

    private static void Words()
    {
        Check("the page is told ids and numbers", TubeWords.Load(A, 12.3456, 0.5, 7) == "load\t7\t" + A + "\t12.346\t0.5" && TubeWords.Seek(3) == "seek\t3"
            && TubeWords.List(L, 8) == "list\t8\t" + L && TubeWords.Volume(300) == "vol\t100" && TubeWords.Volume(-3) == "vol\t0");
        Check("never an id that isn't one", TubeWords.Load("a\tpause", 0, 0, 1) == null && TubeWords.Load(A + "\n", 0, 0, 1) == null && TubeWords.Load(null, 0, 0, 1) == null
            && TubeWords.List("x\"y", 1) == null && TubeWords.List("", 1) == null);
        Check("nor a number that isn't one", TubeWords.Seek(double.NaN) == "seek\t0" && TubeWords.Seek(double.PositiveInfinity) == "seek\t360000" && TubeWords.Seek(-4) == "seek\t0"
            && TubeWords.Hold(1e-9) == "hold\t0" && !TubeWords.Seek(1e5).Contains("E"));
        bool Reads(string words, out TubeReport report) => TubeWords.ReadReport(words.Split(' '), out report);
        Check("a report is read", Reads("now 3 1 12.5 200.021 0 " + A + " 854 480 1", out TubeReport one) && one.Turn == 3 && one.State == 1 && one.Into == 12.5
            && one.Length == 200.021 && !one.IsLive && one.Video == A && one.Width == 854 && one.Height == 480 && one.IsSeen);
        Check("also before there is a video, and before the player is there", Reads("now 0 -1 0.000 0.000 0 - 854 480 0", out one) && one.Video == null && one.State == -1 && !one.IsSeen
            && Reads("wait 800 600 1", out one) && one.Width == 800 && one.State == TubeReport.NotBegun);
        string[] bad = { "", "now", "now 1 1 1 1 0 x 1 1", "now 1 1 NaN 1 0 x 1 1 1", "now 1 1 -3 1 0 x 1 1 1", "now 1 1 1 1 0 x 99999999 1 1", "now 1 a 1 1 0 x 1 1 1", "wait 1 1", "wait -1 1 1", "now 1 1 1e5 1 0 x 1 1 1" };
        Check("nonsense isn't", !bad.Any(words => Reads(words, out _)), string.Join(";", bad.Where(words => Reads(words, out _))));
        Check("a playlist is read, and only ids stay", TubeWords.ReadList(new[] { "ids", L, A + ",<b>," + B }, L).SequenceEqual(new[] { A, B })
            && TubeWords.ReadList(new[] { "ids", L, "" }, L).Length == 0 && TubeWords.ReadList(new[] { "ids", "other", A }, L) == null);
    }

    // ---------- The browser ----------

    private static void CommandLine()
    {
        string address = "http://" + Host + "/" + Secret + "/", folder = @"C:\Users\Some Body\AppData\Local\HundoBuddy\youtube";
        string line = TubeRules.Arguments(address, folder + "\\", 854, 480, false);
        Check("the browser gets our address and our folder", line.StartsWith($"--app=\"{address}\" --user-data-dir=\"{folder}\" --no-first-run "), line);
        Check("it is only silent for a test", !line.Contains("mute") && TubeRules.Arguments(address, folder, 854, 480, true).EndsWith(" --mute-audio") && !TubeBrowser.Mute
            && TubeBrowser.TestArguments == "");
        string off = Regex.Match(line, " --disable-features=([^ ]*)").Groups[1].Value;
        Check("the browser doesn't sign itself in with the account of Windows", line.Contains(" --allow-browser-signin=false ") && Regex.Matches(line, "--disable-features").Count == 1
            && new[] { "msImplicitSignin", "msForceBrowserSignIn" }.All(name => Array.IndexOf(off.Split(','), name) >= 0), line);
        // Everything that could loosen a browser has no place in it.
        string[] never = { "no-sandbox", "disable-web-security", "remote-debugging", "remote-allow-origins", "allow-running-insecure", "ignore-certificate", "load-extension", "headless", "proxy" };
        Check("and nothing that makes it less safe", !never.Any(line.Contains), string.Join(" ", never.Where(line.Contains)));
        string[] bad =
        {
            "", "https://youtu.be/" + A, "http://localhost:5123/", "http://localhost:5123/" + Secret, "http://localhost:0/" + Secret + "/", "http://localhost:99999/" + Secret + "/",
            "http://127.0.0.1:5123/" + Secret + "/", "http://localhost:5123/" + Secret + "/\" --no-sandbox \"", "http://localhost:5123/" + Secret.ToUpperInvariant() + "/",
            "http://localhost:5123/" + Secret + "/x", "http://localhost:5123@evil.example/" + Secret + "/",
        };
        bool Refuses(string where, string into)
        {
            try
            {
                TubeRules.Arguments(where, into, 1, 1, false);
                return false;
            }
            catch (ArgumentException)
            {
                return true;
            }
        }
        Check("no other address and no odd folder gets onto it", bad.All(one => Refuses(one, folder)) && Refuses(address, "C:\\a\" --no-sandbox \"") && Refuses(address, "youtube"),
            string.Join(" ", bad.Where(one => !Refuses(one, folder))));

        string[] programs = { @"C:\Program Files (x86)", @"C:\Program Files", @"C:\Users\x\AppData\Local" };
        string In(params string[] there) => TubeRules.BrowserIn(path => there.Any(path.EndsWith), programs);
        Check("Edge first, then Chrome, then nothing", In("msedge.exe", "chrome.exe") == programs[0] + @"\Microsoft\Edge\Application\msedge.exe"
            && In(@"AppData\Local\Google\Chrome\Application\chrome.exe") == programs[2] + @"\Google\Chrome\Application\chrome.exe" && In() == null
            && TubeRules.BrowserIn(_ => true, null, "", programs[1]) == programs[1] + @"\Microsoft\Edge\Application\msedge.exe");
        Check("each game has a folder of its own", Enumerable.Range(0, 4).Select(which => TubeRules.Profile(@"C:\x", which)).Distinct().Count() == 4
            && TubeRules.Profile(@"C:\x", 0) == @"C:\x\youtube");
    }

    private static void Pictures()
    {
        Check("only the title bar is cut off", TubeRules.Cut(854, 511, 854, 480, 40, 120, out int left) && left == 0 && TubeRules.Cut(870, 520, 854, 480, 40, 120, out left) && left == 8);
        Check("a page that doesn't fit its window yet has no picture", !TubeRules.Cut(800, 511, 854, 480, 40, 120, out _) && !TubeRules.Cut(854, 470, 854, 480, 40, 120, out _)
            && !TubeRules.Cut(1920, 1080, 854, 480, 40, 120, out _) && !TubeRules.Cut(854, 511, 0, 0, 40, 120, out _));
        Check("a texture of this size has that many pixels with its smaller copies", TubeRules.PixelsWithCopies(1, 1) == 1 && TubeRules.PixelsWithCopies(4, 2) == 8 + 2 + 1
            && TubeRules.PixelsWithCopies(854, 480) == 854 * 480 + 427 * 240 + 213 * 120 + 106 * 60 + 53 * 30 + 26 * 15 + 13 * 7 + 6 * 3 + 3 * 1 + 1);

        const int Width = 854, Height = 480;
        var random = new Random(2);
        var pixels = new int[TubeRules.PixelsWithCopies(Width, Height)];
        for (int i = 0; i < Width * Height; i++)
        {
            pixels[i] = random.Next(int.MinValue, int.MaxValue);
        }
        TubeRules.MakeCopies(pixels, Width, Height);
        int worst = 0;
        for (int y = 0; y < 240; y++)
        {
            for (int x = 0; x < 427; x++)
            {
                for (int part = 0; part < 32; part += 8)
                {
                    int Of(int dx, int dy) => (pixels[(y * 2 + dy) * Width + x * 2 + dx] >> part) & 255;
                    int is_ = (pixels[Width * Height + y * 427 + x] >> part) & 255;
                    worst = Math.Max(worst, Math.Abs((Of(0, 0) + Of(1, 0) + Of(0, 1) + Of(1, 1)) / 4 - is_));
                }
            }
        }
        Check("each smaller pixel is the middle of four", worst <= 1, worst.ToString());
        for (int i = 0; i < Width * Height; i++)
        {
            pixels[i] = unchecked((int)0xFF804020);
        }
        TubeRules.MakeCopies(pixels, Width, Height);
        Check("one colour stays that colour down to the last pixel", pixels.All(pixel => pixel == unchecked((int)0xFF804020)));

        Check("often when somebody looks from near, seldom when not, never when nothing moves", TubeRules.PictureEvery(true, true, 2f) == 33 && TubeRules.PictureEvery(true, true, 6.1f) == 200
            && TubeRules.PictureEvery(true, false, 1f) == 200 && TubeRules.PictureEvery(false, true, 1f) == 0);
        Check("the volume", TubeRules.Volume(0f) == 0 && TubeRules.Volume(0.001f) == 1 && TubeRules.Volume(0.5f) == 50 && TubeRules.Volume(7f) == 100 && TubeRules.Volume(-1f) == 0
            && TubeRules.Volume(float.NaN) == 0);
    }

    // ---------- What is read ----------

    private static void Titles()
    {
        Check("a title is shown without anything the game takes for formatting", TubeRules.Plain("<size=500><b>Hi</b>") == "(size=500)(b)Hi(/b)"
            && TubeRules.Plain("I <3 you") == "I (3 you");
        Check("on one line, without marks that turn the writing around, and without halves of emoji", TubeRules.Plain(" a\r\n\tb\u202E\u200B c \uD83C\uDF0C\uD83D ") == "a b c"
            && TubeRules.Plain("\0") == "" && TubeRules.Plain(null) == "");
        Check("other writing stays", TubeRules.Plain("Bj\u00F6rk \u2013 J\u00F3ga \u6D77") == "Bj\u00F6rk \u2013 J\u00F3ga \u6D77");
        string cut = TubeRules.Plain(new string('x', 5000));
        Check("and it isn't too long", cut.Length == 80 && cut.EndsWith("..."));
        Check("the time", TubeRules.Clock(0) == "0:00" && TubeRules.Clock(65.9) == "1:05" && TubeRules.Clock(3725) == "1:02:05" && TubeRules.Clock(double.NaN) == "0:00" && TubeRules.Clock(-3) == "0:00");
    }

    private static void Texts()
    {
        TubeTrouble[] all = Enum.GetValues(typeof(TubeTrouble)).Cast<TubeTrouble>().ToArray();
        string[] lines = all.Select(TubeRules.Say).ToArray();
        Check("every trouble has one short plain line of its own", lines[0] == null && lines.Distinct().Count() == lines.Length
            && lines.Skip(1).All(line => line.Length > 10 && line.Length <= TubeRules.LongestLine && line.All(c => c is >= ' ' and < (char)127)), string.Join(" | ", lines.Where(line => line?.Length > TubeRules.LongestLine)));
        string[] whyNot = Enum.GetValues(typeof(TubeLinkIs)).Cast<TubeLinkIs>().Select(TubeLink.WhyNot).ToArray();
        Check("and so has every link that can't be used", whyNot.Count(line => line == null) == 1 && whyNot.Distinct().Count() == whyNot.Length
            && whyNot.All(line => line == null || line.Length <= TubeRules.LongestLine), string.Join(" | ", whyNot));
        Check("what YouTube's numbers mean", TubeRules.TroubleOf(150, true) == TubeTrouble.OnlyOnYouTube && TubeRules.TroubleOf(101, true) == TubeTrouble.OnlyOnYouTube
            && TubeRules.TroubleOf(150, false) == TubeTrouble.Gone && TubeRules.TroubleOf(100, true) == TubeTrouble.Gone && TubeRules.TroubleOf(153, true) == TubeTrouble.NotKnown
            && TubeRules.TroubleOf(5, true) == TubeTrouble.Unplayable && TubeRules.TroubleOf(2, false) == TubeTrouble.Unplayable);
        Check("only what is wrong with one video is a reason to try the next", all.Where(TubeRules.IsOnlyThisOne)
            .SequenceEqual(new[] { TubeTrouble.OnlyOnYouTube, TubeTrouble.Gone, TubeTrouble.Unplayable }));
        string asks = string.Join(" ", TubeTexts.Question(null)), friends = TubeTexts.Question("Ann")[0];
        Check("the question names both terms and what is sent and kept", asks.Contains("youtube.com/t/terms") && asks.Contains("policies.google.com/privacy") && asks.Contains("link")
            && asks.Contains("keeps") && friends.StartsWith("Ann "));
        using Stream stream = typeof(TubeTests).Assembly.GetManifestResourceStream("Tennis.GUIDE.md");
        string guide = new StreamReader(stream).ReadToEnd();
        Check("and the guide says it in full", guide.Contains("https://www.youtube.com/t/terms") && guide.Contains("https://policies.google.com/privacy") && guide.Contains("YouTube API Services")
            && guide.Contains(TubeSongs.FileName) && guide.Contains(TubeSongs.PastedName) && guide.Contains(@"%LOCALAPPDATA%\HundoBuddy"));
    }

    private static void Songs()
    {
        List<TubeSong> read = TubeSongs.Lines("\uFEFF# a comment\r\n\r\nhttps://youtu.be/" + A + "  My <b>song\r\n" + "https://www.youtube.com/playlist?list=" + L + "\r\nnonsense here\r\n"
            + "https://youtu.be/" + A + " again\n  youtube.com/watch?v=" + B, 200, out int unread);
        Check("your file: one link on a line, and its name", read.Count == 3 && read[0].Link.Video == A && read[0].Name == "My (b)song" && read[1].Link.List == L && read[1].Name == null
            && read[2].Link.Video == B && unread == 1, $"{read.Count} {unread}");
        Check("the lines that explain it are none", TubeSongs.Lines(TubeSongs.Help, 200, out unread).Count == 0 && unread == 0 && TubeSongs.Help.All(c => c < 127));
        string many = string.Concat(Enumerable.Range(0, 500).Select(i => $"https://youtu.be/{i:00000000000}\n"));
        Check("not more than there is room for", TubeSongs.Lines(many, 200, out _).Count == 200);

        string folder = Path.Combine(Path.GetTempPath(), "HundoBuddyTests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var songs = new TubeSongs(folder);
            songs.ReadNow();
            string yours = Path.Combine(folder, TubeSongs.FileName), pasted = Path.Combine(folder, TubeSongs.PastedName);
            Check("your file is made once, with a few lines that say how it works", File.ReadAllText(yours) == TubeSongs.Help && !File.Exists(pasted) && songs.Trouble == null);
            File.WriteAllText(yours, "https://youtu.be/" + A + " Mine\n");
            File.SetLastWriteTimeUtc(yours, DateTime.UtcNow.AddMinutes(-5));
            songs.ReadNow();
            Check("and read again when you have changed it", songs.All.Length == 1 + TubeSongs.Ours.Length && songs.All[0].Name == "Mine" && File.ReadAllText(yours).EndsWith(" Mine\n"));
            for (int i = 0; i < 15; i++)
            {
                songs.Paste(new TubeLink { Video = i.ToString("00000000000") });
            }
            songs.Call("00000000014", "The newest");
            songs.Paste(new TubeLink { Video = "00000000009" });
            Soon(() => !songs.IsWriting);
            bool isKept = songs.All.Take(TubeSongs.MostPasted + 1).Select(song => song.Text)
                .SequenceEqual(new[] { "Video 00000000009", "The newest" }.Concat(new[] { 13, 12, 11, 10, 8, 7, 6, 5, 4, 3 }.Select(i => $"Video {i:00000000000}")).Concat(new[] { "Mine" }));
            Check("the last 12 that were pasted are on top, the newest first, each once", isKept, string.Join(", ", songs.All.Select(song => song.Text)));
            var later = new TubeSongs(folder);
            later.Paste(new TubeLink { Video = C }); // Before anybody has read the file.
            Soon(() => !later.IsWriting);
            var last = new TubeSongs(folder);
            last.ReadNow();
            Check("another evening they are still there, with their names", last.All.Length == 12 + TubeSongs.Ours.Length && last.All[0].Link.Video == C && last.All[2].Name == "The newest"
                && last.All[0].Name == TubeSongs.Ours.First(song => song.Link.Video == C).Name
                && last.All.Take(12).All(song => song.IsPasted), string.Join(", ", last.All.Select(song => song.Text)));
            string names = File.ReadAllText(pasted);
            File.WriteAllText(pasted, "https://youtu.be/" + B + " My own name\r\n" + names);
            DateTime day = DateTime.UtcNow.Date;
            TubeSongs After(int days)
            {
                var then = new TubeSongs(folder, null, () => day.AddDays(days));
                then.ReadNow();
                Soon(() => !then.IsWriting);
                return then;
            }
            bool isThere = After(29).NameOf("00000000014") == "The newest" && File.ReadAllText(pasted).Contains(" The newest\r\n");
            TubeSongs month = After(30);
            string without = File.ReadAllText(pasted);
            Check("what YouTube calls a video is forgotten after 30 days, also in the file, and its link stays", isThere && month.NameOf("00000000014") == null && !without.Contains(" The newest\r\n")
                && without.Contains("00000000014") && month.All.Take(12).All(song => song.IsPasted), without);
            Check("a name that you wrote there yourself stays", After(400).NameOf(B) == "My own name");
            month.Call("00000000014", "Another name");
            Soon(() => !month.IsWriting);
            Check("when it plays again its name is back, for 30 more days", After(59).NameOf("00000000014") == "Another name" && After(60).NameOf("00000000014") == null);
            File.WriteAllText(pasted, names);
            Check("a video's name is known by its id", last.NameOf("00000000014") == "The newest" && last.NameOf(A) == "Mine" && last.NameOf(B) == null);
            Check("and your own file wasn't touched", File.ReadAllText(yours) == "https://youtu.be/" + A + " Mine\n");
            Check("nothing is left lying about", Directory.GetFiles(folder).Length == 2, string.Join(" ", Directory.GetFiles(folder).Select(Path.GetFileName)));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
        Check("ours are the fifteen that were checked, and the ones that never end come last", TubeSongs.Ours.Length == 15
            && TubeSongs.Ours.Skip(12).Select(song => song.Link.Video).SequenceEqual(new[] { C, "5yx6BWlEVcY", "eQ_foBERmzA" })
            && TubeSongs.Ours.Count(song => song.Link.Video == null) == 3 && TubeSongs.Ours[0].Name == "Jellyfish and lofi");
        Check("ours are links that can be used, with names", TubeSongs.Ours.All(song => TubeLink.Find(song.Link.Address, out _) == TubeLinkIs.Good && song.Name == TubeRules.Plain(song.Name)
            && song.Name.Length > 3) && TubeSongs.Ours.Select(song => song.Link.Address).Distinct().Count() == TubeSongs.Ours.Length);
        Check("a playlist isn't taken for the video it begins with", TubeSongs.Find(new[] { new TubeSong { Link = new TubeLink { Video = A, List = L } }, new TubeSong { Link = new TubeLink { Video = A } } }, A, null) == 1);
    }

    // ---------- The server ----------

    private static string Ask(string path, string more = "", string host = Host, string how = "GET", string version = "HTTP/1.1") => $"{how} {path} {version}\r\nHost: {host}\r\n{more}\r\n";

    private static readonly string Upgrade = "Upgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n";

    private static void Requests()
    {
        TubeRequest.Want Wants(string head) => TubeRequest.Read(head, Host, Secret).Wants;
        string origin = "Origin: http://" + Host + "\r\n";
        Check("our browser gets the page and the line", Wants(Ask("/" + Secret + "/")) == TubeRequest.Want.Page && Wants(Ask("/" + Secret + "/line", Upgrade + origin)) == TubeRequest.Want.Line);
        Check("somebody without the secret gets nothing", Wants(Ask("/")) == TubeRequest.Want.Other && Wants(Ask("/line", Upgrade + origin)) == TubeRequest.Want.Other
            && Wants(Ask("/" + Secret.Replace('0', '1') + "/")) == TubeRequest.Want.Other && Wants(Ask("/" + Secret)) == TubeRequest.Want.Other
            && Wants(Ask("/" + Secret + "/../")) == TubeRequest.Want.Other);
        Check("another web page can't open the line, even if it knew the secret", new[] { "", "Origin: https://evil.example\r\n", "Origin: null\r\n", "Origin: http://localhost\r\n",
            "Origin: http://localhost:51234\r\n", "Origin: https://localhost:5123\r\n", "Origin: http://127.0.0.1:5123\r\n", origin + "Origin: https://evil.example\r\n" }
            .All(from => Wants(Ask("/" + Secret + "/line", Upgrade + from)) == TubeRequest.Want.Other));
        Check("another name for this address gets no answer at all", new[] { "evil.example:5123", "127.0.0.1:5123", "localhost", "localhost:5124", "LOCALHOST:5123.evil.example", "" }
            .All(host => Wants(Ask("/" + Secret + "/", "", host)) == TubeRequest.Want.Nothing) && Wants(Ask("/" + Secret + "/", "Host: evil.example\r\n")) == TubeRequest.Want.Nothing);
        Check("only plain questions are answered", Wants(Ask("/" + Secret + "/", "", Host, "POST")) == TubeRequest.Want.Other && Wants(Ask("/" + Secret + "/", "", Host, "GET", "HTTP/1.0")) == TubeRequest.Want.Other
            && Wants(null) == TubeRequest.Want.Nothing && Wants("") == TubeRequest.Want.Nothing && Wants(Ask("/" + Secret + "/line", origin)) == TubeRequest.Want.Other);
        Check("the greeting of the line is right (the example of RFC 6455)", TubePage.AcceptFor("dGhlIHNhbXBsZSBub25jZQ==") == "s3pPLMBiTxaQ9kYGzzhZRbK+xOo=");
    }

    private static byte[] Masked(string text, byte first = 0x81)
    {
        byte[] body = Encoding.UTF8.GetBytes(text), mask = { 1, 200, 3, 77 };
        var frame = new List<byte> { first };
        frame.AddRange(body.Length < 126 ? new[] { (byte)(0x80 | body.Length) } : new[] { (byte)(0x80 | 126), (byte)(body.Length >> 8), (byte)body.Length });
        frame.AddRange(mask);
        frame.AddRange(body.Select((one, i) => (byte)(one ^ mask[i & 3])));
        return frame.ToArray();
    }

    private static string ReadSome(Stream stream, Func<string, bool> until)
    {
        var text = new StringBuilder();
        try
        {
            while (!until(text.ToString()))
            {
                int one = stream.ReadByte();
                if (one < 0)
                {
                    break;
                }
                text.Append((char)one);
            }
        }
        catch (IOException)
        {
            text.Append("[cut]");
        }
        return text.ToString();
    }

    private static bool Soon(Func<bool> what)
    {
        for (int i = 0; i < 400; i++)
        {
            if (what())
            {
                return true;
            }
            Thread.Sleep(10);
        }
        return false;
    }

    /// <summary>The real server on this PC, with a client that isn't a browser.</summary>
    private static void Server()
    {
        using var page = new TubePage("<p>NONCE</p>");
        string host = page.Address.Split('/')[2], secret = page.Address.Split('/')[3];
        int port = int.Parse(host.Split(':')[1]);
        TcpClient Call(string head, out NetworkStream stream)
        {
            var client = new TcpClient("127.0.0.1", port) { ReceiveTimeout = 4000 };
            stream = client.GetStream();
            byte[] bytes = Encoding.ASCII.GetBytes(head);
            stream.Write(bytes, 0, bytes.Length);
            return client;
        }
        string Answer(string head)
        {
            using TcpClient client = Call(head, out NetworkStream stream);
            return ReadSome(stream, _ => false);
        }
        string got = Answer(Ask("/" + secret + "/", "", host));
        string nonce = Regex.Match(got, "'nonce-([0-9a-f]{32})'").Groups[1].Value;
        Check("the server gives out the page, and lets nothing in but YouTube's player", got.StartsWith("HTTP/1.1 200 OK\r\n") && got.EndsWith("<p>" + nonce + "</p>") && nonce.Length == 32
            && got.Contains("default-src 'none'") && got.Contains("frame-ancestors 'none'") && !got.Contains("unsafe") && nonce != secret);
        Check("it doesn't tell YouTube the whole address", got.Contains("Referrer-Policy: strict-origin-when-cross-origin"));
        Check("a wrong address gets an empty no", Answer(Ask("/x/", "", host)) is string no && no.StartsWith("HTTP/1.1 404") && no.EndsWith("\r\n\r\n") && !no.Contains(secret));
        Check("another name gets nothing", Answer(Ask("/" + secret + "/", "", "evil.example:" + port)) is "" or "[cut]");

        string origin = $"Origin: http://{host}\r\n", greeting = Ask("/" + secret + "/line", Upgrade + origin, host);
        Check("nobody is connected yet", !page.IsConnected && !page.Say("x"));
        using TcpClient first = Call(greeting, out NetworkStream one);
        bool isIn = ReadSome(one, text => text.EndsWith("\r\n\r\n")).StartsWith("HTTP/1.1 101 ") && Soon(() => page.IsConnected);
        byte[] some = Masked("now\t1").Concat(Masked(new string('y', 1000))).ToArray();
        one.Write(some, 0, some.Length);
        double before = TubeClock.Now;
        string heard = null;
        double at = 0;
        bool hears = Soon(() => page.Hear(out heard, out at)) && heard == "now\t1" && Math.Abs(at - before) < 1 && Soon(() => page.Hear(out heard, out _)) && heard.Length == 1000;
        page.Say("pause");
        string said = ReadSome(one, text => text.Length >= 7);
        Check("the line carries words both ways, and says when they came", isIn && hears && said == "\u0081\u0005pause", $"{isIn} {hears} {said}");

        using TcpClient second = Call(greeting, out NetworkStream two);
        ReadSome(two, text => text.EndsWith("\r\n\r\n"));
        bool firstEnds = ReadSome(one, _ => false).Length == 0;
        page.Say("play");
        Check("the newest page counts, and the old one is let go", firstEnds && ReadSome(two, text => text.Length >= 6) == "\u0081\u0004play" && page.IsConnected);

        two.Write(new byte[] { 0x81, 0x02, 65, 66 }, 0, 4); // Not masked, as no browser does it.
        Check("whoever doesn't talk like a browser is hung up on", ReadSome(two, _ => false) is "" or "[cut]" && Soon(() => !page.IsConnected) && !page.Say("x"));

        var crowd = Enumerable.Range(0, 40).Select(_ => new TcpClient("127.0.0.1", port) ).ToList();
        Thread.Sleep(300);
        int left = crowd.Count(client => client.Client.Poll(0, SelectMode.SelectRead)); // Hung up on.
        Check("of a crowd that says nothing only a few are let in", left >= 24, left.ToString());
        crowd.ForEach(client => client.Close());
        Check("a crowd at the door doesn't keep our own page out", Soon(() => Answer(Ask("/" + secret + "/", "", host)).StartsWith("HTTP/1.1 200")));

        double usual = TubePage.HeadIn;
        TubePage.HeadIn = 0.5;
        using (TcpClient slow = Call("GET /", out NetworkStream drips))
        {
            double since = TubeClock.Now;
            bool isOut = false;
            while (!isOut && TubeClock.Now - since < 3)
            {
                Thread.Sleep(50);
                try
                {
                    drips.WriteByte((byte)'x');
                    isOut = slow.Client.Poll(0, SelectMode.SelectRead);
                }
                catch (IOException)
                {
                    isOut = true;
                }
            }
            Check("nor somebody who says one letter now and then, to hold the place", isOut, $"{TubeClock.Now - since:0.0} s");
        }
        TubePage.HeadIn = usual;

        // A browser asks at ::1 first. Whoever sits there would be told the secret.
        TcpListener taken = null;
        int firstPort = 0;
        using (var other = new TubePage("", at =>
        {
            if (firstPort == 0)
            {
                firstPort = at;
                taken = new TcpListener(System.Net.IPAddress.IPv6Loopback, at);
                taken.Start();
            }
        }))
        {
            Check("when another program has the same port at ::1, it takes another one", firstPort > 0 && !other.Address.StartsWith($"http://localhost:{firstPort}/"), other.Address.Split('/')[2]);
        }
        taken.Stop();

        int arrived = 0;
        for (int i = 0; i < 20; i++) // Closed as soon as it is connected, which is when two threads can get in each other's way.
        {
            using var shut = new TubePage("");
            host = shut.Address.Split('/')[2];
            port = int.Parse(host.Split(':')[1]);
            using TcpClient third = Call(Ask("/" + shut.Address.Split('/')[3] + "/line", Upgrade + $"Origin: http://{host}\r\n", host), out NetworkStream three);
            ReadSome(three, text => text.EndsWith("\r\n\r\n"));
            Soon(() => shut.IsConnected);
            shut.Say(TubeWords.Bye);
            shut.Dispose();
            arrived += ReadSome(three, _ => false) == "\u0081\u0003bye" ? 1 : 0;
        }
        Check("the last words still arrive when it closes", arrived == 20, arrived + " of 20 times");
    }

    /// <summary>Somebody on this PC who wants the page, the secret or the line, and knows how all of this works.</summary>
    private static void Attack()
    {
        using var page = new TubePage("<p>NONCE</p>");
        string host = page.Address.Split('/')[2], secret = page.Address.Split('/')[3], origin = $"Origin: http://{host}\r\n", greeting = Ask("/" + secret + "/line", Upgrade + origin, host);
        int port = int.Parse(host.Split(':')[1]);
        TcpClient Call(byte[] bytes, out NetworkStream stream, string at = "127.0.0.1")
        {
            var client = new TcpClient(at, port) { ReceiveTimeout = 4000 };
            stream = client.GetStream();
            try
            {
                stream.Write(bytes, 0, bytes.Length);
            }
            catch (IOException)
            {
                // Hung up on already.
            }
            return client;
        }
        string Answer(string head, string at = "127.0.0.1")
        {
            using TcpClient client = Call(Encoding.GetEncoding(28591).GetBytes(head), out NetworkStream stream, at);
            return ReadSome(stream, _ => false);
        }
        bool IsNo(string answer) => answer is "" or "[cut]" || (answer.StartsWith("HTTP/1.1 404 ") && answer.EndsWith("\r\n\r\n") && !answer.Contains(secret));
        string own = "/" + secret + "/", good = $"GET {own} HTTP/1.1\r\nHost: {host}\r\n\r\n";
        Check("it answers at both addresses of this PC", Answer(good).StartsWith("HTTP/1.1 200 ") && Answer(good, "::1").StartsWith("HTTP/1.1 200 "));
        string[] heads =
        {
            "\r\n\r\n", "\n\r\n", "GET\r\n\r\n", "GET / HTTP/1.1\r\n\r\n", $"GET {own} HTTP/1.1\r\n\r\n", $"GET http://{host}{own} HTTP/1.1\r\nHost: {host}\r\n\r\n",
            $"GET {own} HTTP/1.1\r\nHost : {host}\r\n\r\n", $"GET {own} HTTP/1.1\r\nHost: {host}\r\nhost: {host}\r\n\r\n", $"GET {own} HTTP/1.1\r\nHost: evil.example\r\n {host}\r\n\r\n",
            Ask(own, "", host + "1"), Ask(own, "", "evil." + host), Ask(own, "", host + ".evil.example"), Ask(own + "line", Upgrade + $"Origin: http://{host}1\r\n", host),
            $"GET {own} HTTP/1.1\r\nX: y\nHost: {host}\r\n\r\n", $"GET {own}? HTTP/1.1\r\nHost: {host}\r\n\r\n", $"GET /{own} HTTP/1.1\r\nHost: {host}\r\n\r\n", $"GET {own}\0 HTTP/1.1\r\nHost: {host}\r\n\r\n",
            $"GET /%{(int)secret[0]:x2}{secret.Substring(1)}/ HTTP/1.1\r\nHost: {host}\r\n\r\n", $"GET  {own} HTTP/1.1\r\nHost: {host}\r\n\r\n", $"get {own} HTTP/1.1\r\nHost: {host}\r\n\r\n",
            $"OPTIONS * HTTP/1.1\r\nHost: {host}\r\n\r\n", $"HEAD {own} HTTP/1.1\r\nHost: {host}\r\n\r\n", $"PRI * HTTP/2.0\r\nHost: {host}\r\n\r\n", $"GET {own} HTTP/1.1\r\nHost: {host}\r\nA: " + new string('a', 40000) + "\r\n\r\n",
            $"GET /{new string('0', 32)}/ HTTP/1.1\r\nHost: {host}\r\n\r\n", $"GET /{secret.Substring(0, 31)}/ HTTP/1.1\r\nHost: {host}\r\n\r\n", $"GET {own}line HTTP/1.1\r\nHost: {host}\r\n\r\n",
            Ask(own + "line", Upgrade.Replace("websocket", "h2c") + origin, host), Ask(own + "line", Upgrade + "Origin : http://" + host + "\r\n", host), Ask("/line", Upgrade + origin, host),
            Ask(own + "line", Upgrade + "Origin: http://evil.example\r\nReferer: http://" + host + own + "\r\n", host), "\u0016\u0003\u0001\u0002\0\u0001\0\u0001\u00FC\u0003\u0003" + new string('\u00FF', 600) + "\r\n\r\n",
        };
        string wrong = string.Join(" | ", heads.Where(head => !IsNo(Answer(head))).Select(head => head.Substring(0, Math.Min(90, head.Length))));
        Check("nobody gets the page with a crooked question", wrong == "" && !page.IsConnected, wrong.Replace("\r\n", " "));
        string twice = Answer(good + good);
        Check("two questions at once get one answer", Regex.Matches(twice, "HTTP/1.1").Count <= 1, twice.Length.ToString());

        var random = new Random(12);
        int got = 0;
        wrong = "";
        for (int i = 0; i < 400; i++) // One letter of a good question is another one.
        {
            char[] letters = (i % 2 == 0 ? good : greeting).ToCharArray();
            int at = random.Next(letters.Length - 4);
            char was = letters[at];
            letters[at] = (char)random.Next(1, 256);
            string head = new(letters);
            string answer = i % 2 == 0 ? Answer(head) : "";
            if (i % 2 == 1)
            {
                using TcpClient client = Call(Encoding.GetEncoding(28591).GetBytes(head), out NetworkStream stream);
                answer = ReadSome(stream, text => text.EndsWith("\r\n\r\n"));
            }
            bool isIn = answer.StartsWith("HTTP/1.1 200 ") || answer.StartsWith("HTTP/1.1 101 ");
            got += isIn ? 1 : 0;
            // Only where a letter means nothing: in another line than the first, and not in the values that count.
            bool mayBe = letters[at] == was || (char.ToLowerInvariant(was) == char.ToLowerInvariant(letters[at]) && at > head.IndexOf('\n'))
                || (i % 2 == 1 && (at >= greeting.IndexOf("Connection:") && at < greeting.IndexOf("Origin:"))) || char.IsWhiteSpace(was);
            wrong += isIn && !mayBe ? $"{at} {(int)was}->{(int)letters[at]}; " : isIn || IsNo(answer) ? "" : answer.Substring(0, 20) + "; ";
        }
        Check("nor with one that is wrong in one letter that counts", wrong == "", $"{got} in {wrong}");
        Check("and after all that our own page gets in", Soon(() => Answer(good).StartsWith("HTTP/1.1 200 ")));

        // Whoever has the secret and lies about where they are from, as a program can, still speaks only words.
        byte[][] frames =
        {
            new byte[] { 0x81, 0xFF, 0x7F, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 1, 2, 3, 4 }, // As long as can be.
            new byte[] { 0x01, 0x81, 1, 2, 3, 4, 5 }, new byte[] { 0xF1, 0x81, 1, 2, 3, 4, 5 }, new byte[] { 0x80, 0x80, 1, 2, 3, 4, 0x80 }, new byte[] { 0x88, 0x80, 1, 2, 3, 4 }, new byte[] { 0x81 },
            new byte[] { 0x81, 0xFE, 0xFF, 0xFF, 1, 2, 3, 4, 9 }, Enumerable.Repeat((byte)0xFF, 5000).ToArray(),
        };
        int ended = 0;
        foreach (byte[] frame in frames)
        {
            using TcpClient client = Call(Encoding.ASCII.GetBytes(greeting), out NetworkStream stream);
            ReadSome(stream, text => text.EndsWith("\r\n\r\n"));
            Soon(() => page.IsConnected);
            stream.Write(frame, 0, frame.Length);
            client.Client.Shutdown(SocketShutdown.Send);
            ended += ReadSome(stream, _ => false).Length <= 5 && Soon(() => !page.IsConnected) ? 1 : 0;
        }
        Check("odd frames end the line, and nothing else", ended == frames.Length && !page.Hear(out _, out _), $"{ended} of {frames.Length}");
        using (TcpClient loud = Call(Encoding.ASCII.GetBytes(greeting), out NetworkStream stream))
        {
            ReadSome(stream, text => text.EndsWith("\r\n\r\n"));
            byte[] many = Enumerable.Repeat(Masked(new string('z', 60000)), 40).SelectMany(one => one).ToArray();
            for (int i = 0; i < 20; i++)
            {
                stream.Write(many, 0, many.Length);
            }
            byte[] last = Masked("end");
            stream.Write(last, 0, last.Length);
            Thread.Sleep(300);
            int waits = 0;
            while (page.Hear(out _, out _))
            {
                waits++;
            }
            Check("whoever shouts is heard only so far", waits is > 0 and <= 256 && page.IsConnected, waits.ToString());
        }
    }

    /// <summary>A line whose page says whatever it likes.</summary>
    private sealed class MadLine : ITubeLine
    {
        public readonly Queue<string> Says = new();
        public readonly List<string> Told = new();
        public string Address => "http://localhost:1/" + Secret + "/";
        public bool IsConnected => true;

        public bool Say(string words)
        {
            Told.Add(words);
            return true;
        }

        public bool Hear(out string words, out double at)
        {
            words = Says.Count > 0 ? Says.Dequeue() : null;
            at = 1;
            return words != null;
        }

        public void Dispose()
        {
        }
    }

    private static readonly Regex CleanWords = new(@"^(play|pause|bye|vol\t\d{1,3}|seek\t[\d.]+|hold\t[\d.]+|load\t\d+\t[\w-]{11}\t[\d.]+\t[\d.]+|list\t\d+\t[\w-]{2,64})$");

    /// <summary>The page is ours, but YouTube's script runs in it, and titles and lists come from strangers.</summary>
    private static void WordsFromHell()
    {
        var random = new Random(5);
        string[] parts = { "now", "title", "ids", "ready", "offline", "error", "blocked", "wait", A, B, L, "-", "1", "0", "-1", "3", "854", "480", "99999999999", "NaN", "Infinity", "1e308", "0.5", "", " ",
            "<size=999>", "\u202E", "\uD83D", "\0", "\n", "|", ",", A + "," + B, new string('9', 400), new string('<', 3000), "2147483647", "-2147483648", "16384", "16385" };
        var line = new MadLine();
        double now = 0;
        string wrong = "";
        using var player = new TubePlayer(@"C:\nowhere", () => line, _ => new MadeUpTube(new MadeUpTube.World()), () => now);
        for (int i = 0; i < 60000 && wrong == ""; i++)
        {
            now += 0.01;
            string said = string.Join("\t", Enumerable.Range(0, random.Next(1, 12)).Select(at => parts[random.Next(at == 0 ? 8 : parts.Length)]));
            line.Says.Enqueue(said);
            try
            {
                player.Open();
                if (i % 50 == 0)
                {
                    player.Load(random.Next(2) == 0 ? A : B, 0);
                }
                if (i % 70 == 0)
                {
                    player.LoadList(L);
                }
                player.Tick();
                string title = player.Title ?? "";
                bool isPlain = title.Length <= 80 && !title.Any(c => c < ' ' || c is '<' or '>' or '\u202E' || char.IsSurrogate(c));
                bool isList = player.ListVideos == null || player.ListVideos.All(id => id == A || id == B);
                wrong = isPlain && isList && player.Into is >= 0 and < 2e9 && player.Length is >= 0 and < 1e9 ? "" : $"{said}: {title} {player.Into} {player.Length}";
            }
            catch (Exception e)
            {
                wrong = said + ": " + e;
            }
        }
        Check("whatever the page says, nothing breaks and only plain words come out", wrong == "" && line.Told.All(CleanWords.IsMatch), wrong);
    }

    /// <summary>A friend's game that sends whatever it likes, all the way to what our page is told.</summary>
    private static void FriendsFromHell()
    {
        var random = new Random(6);
        string[] parts = { "1", "2", "|", "||", A, L, "0", "ffffffffffff", "1000000000000", "-1", "+5", " 1", "0x1", "\0", "=", "\t", "\n", "\"", "pause", "<b>", "9999", "10000", "16777215", "16777216", "86400000", "NaN", "\u0661" };
        string wrong = "";
        int through = 0, played = 0;
        for (int i = 0; i < 300000 && wrong == ""; i++)
        {
            string inner = i % 3 == 0 ? new TubeTune { Video = A, List = L, Place = 3, Mark = 9, From = -20 }.Pack() : string.Concat(Enumerable.Range(0, random.Next(1, 10)).Select(_ => parts[random.Next(parts.Length)]));
            string mail = i % 2 == 0 ? $"1|2|{random.Next(1, 99):x}|{random.Next():x}|{HundoBuddy.MailCodec.Pack(inner)}"
                : string.Concat(Enumerable.Range(0, random.Next(1, 12)).Select(_ => parts[random.Next(parts.Length)]));
            if (i % 5 == 0)
            {
                char[] letters = mail.ToCharArray();
                letters[random.Next(letters.Length)] = (char)random.Next(0, 300);
                mail = new string(letters);
            }
            try
            {
                if (!HundoBuddy.RadioTune.Unpack(mail, out HundoBuddy.RadioTune radio))
                {
                    continue;
                }
                through++;
                wrong = radio.Ship > 0 && radio.Ship < 1L << 48 && radio.Start >= 0 && radio.Start < 1L << 48 && radio.Text.Length <= 1000 ? "" : "numbers: " + mail;
                if (TubeTune.Unpack(radio.Text, out TubeTune tune))
                {
                    played++;
                    string load = TubeWords.Load(tune.Video, radio.Start, tune.From, 1), list = tune.List == null ? "play" : TubeWords.List(tune.List, 1);
                    wrong += load != null && CleanWords.IsMatch(load) && list != null && CleanWords.IsMatch(list) && tune.Place is >= 0 and < 10000 ? "" : "tune: " + mail;
                }
            }
            catch (Exception e)
            {
                wrong = mail + ": " + e;
            }
        }
        Check("300,000 messages of a mad friend: only clean ids and sane numbers come through", wrong == "" && through > 1000 && played > 1000, $"{through} {played} {wrong}");
    }

    /// <summary>What is in the page can't be tried here, but some things must never be in it.</summary>
    private static void Page()
    {
        string page = TubePage.Own();
        Check("the page comes with the plugin", page.StartsWith("<!doctype html>") && Regex.Matches(page, "nonce=\"NONCE\"").Count == 2 && Regex.Matches(page, "NONCE").Count == 2);
        string[] never = { "innerHTML", "outerHTML", "insertAdjacent", "document.write", "eval(", "new Function", "setTimeout('", "setTimeout(\"", "localStorage", "fetch(" };
        Check("it never makes code or a page out of words", !never.Any(page.Contains), string.Join(" ", never.Where(page.Contains)));
        Check("and loads one thing: YouTube's player", Regex.Matches(page, "https?://[^'\" ]+").Cast<Match>().Select(one => one.Value).Distinct().SequenceEqual(new[] { "https://www.youtube.com/iframe_api" }));
        // Its script puts the page's whole address into the one of the player ("forigin"), and that goes to YouTube.
        Check("while YouTube's player is made, the secret isn't in the page's address", Regex.IsMatch(page,
            @"const home = location\.href;[\s\S]*history\.replaceState\(null, '', '/'\);\s+player = new YT\.Player\([\s\S]*?\n  \}\);\s+history\.replaceState\(null, '', home\);"));
        Check("a playlist is asked for only after what was in the player went out", Regex.Matches(page, "cuePlaylist").Count == 1
            && Regex.IsMatch(page, @"player\.stopVideo\(\);\s+player\.cuePlaylist\(") && !page.Contains("loadPlaylist"));
        Check("when it calls again after the line was cut, it says that it is ready", Regex.IsMatch(page, @"line\.onopen = \(\) => \{[^}]*if \(isReady\) say\('ready'\);[^}]*tell\(\);"));
        string[] said = { "load", "list", "play", "pause", "seek", "hold", "vol", "bye" };
        Check("it knows every word that the game says", said.All(word => page.Contains($"words[0] === '{word}'")));
    }

    // ---------- Staying in step ----------

    private static void Times()
    {
        var time = new TubeTime();
        for (int i = 0; i <= 8; i++)
        {
            time.Add(100 + i * 0.25, 10 + i * 0.25, 1);
        }
        Check("a video that plays runs, and is a little further by now", time.Runs(102.1) && Math.Abs(time.Into(102.1) - 12.1) < 1e-9);
        Check("when nothing is heard for long, it says no more", !time.Runs(104) && time.Into(110) < 13.6);
        time.Clear();
        for (int i = 0; i <= 8; i++)
        {
            time.Add(100 + i * 0.25, 10 + i % 2 * 0.2, 1);
        }
        Check("while an advert plays the time stands, whatever YouTube says", !time.Runs(102));
        time.Clear();
        time.Add(100, 10, 1);
        time.Add(100.5, 10.5, 1);
        Check("half a second isn't enough to say so", !time.Runs(100.5));
        time.Add(101, 10.5, 3);
        time.Add(101.2, 10.5, 1);
        Check("and it starts anew after a break", !time.Runs(101.6) && Math.Abs(time.Into(101.3) - 10.6) < 1e-9);
    }

    private static void Steps()
    {
        TubeMove Late(TubeStep step, double late, double seconds, double length = 300, bool runs = true)
        {
            for (double t = 0; t < seconds; t += 0.05)
            {
                TubeMove move = step.Look(1000 + t, 50 + late, 50, runs, length);
                if (move.What != TubeMove.Kind.None)
                {
                    return move;
                }
            }
            return default;
        }
        Check("0.29 s off is left alone", Late(new TubeStep(), 0.29, 60).What == TubeMove.Kind.None && Late(new TubeStep(), -0.29, 60).What == TubeMove.Kind.None);
        Check("0.35 s behind for a moment too", Late(new TubeStep(), 0.35, 0.4).What == TubeMove.Kind.None);
        TubeMove jump = Late(new TubeStep(), 12, 2);
        Check("behind: it jumps, a little further because that takes a moment", jump.What == TubeMove.Kind.Seek && Math.Abs(jump.Seconds - 62.3) < 1e-9, $"{jump.What} {jump.Seconds}");
        TubeMove hold = Late(new TubeStep(), -1.5, 2);
        Check("a little ahead: it waits", hold.What == TubeMove.Kind.Hold && Math.Abs(hold.Seconds - 1.5) < 1e-9);
        Check("far ahead: it jumps back", Late(new TubeStep(), -20, 2) is { What: TubeMove.Kind.Seek } back && back.Seconds < 31);
        Check("never while its time stands still", Late(new TubeStep(), 20, 60, 300, false).What == TubeMove.Kind.None);
        Check("nor past the end", Late(new TubeStep(), 12, 60, 62).What == TubeMove.Kind.None);

        var stuck = new TubeStep();
        int moves = 0;
        for (int i = 0; i < 12000; i++)
        {
            moves += stuck.Look(i * 0.05, 52, 50, true, 300).What != TubeMove.Kind.None ? 1 : 0;
        }
        Check("when it doesn't help, it leaves it at that", moves == TubeStep.MostInARow, moves.ToString());
        for (int i = 0; i < 100; i++)
        {
            moves += stuck.Look(700 + i * 0.05, 72, 50, true, 300).What != TubeMove.Kind.None ? 1 : 0;
        }
        Check("but tries again after the next advert, and not for ever", moves > TubeStep.MostInARow && moves <= TubeStep.MostInAll, moves.ToString());
        for (int i = 0; i < 100000; i++)
        {
            moves += stuck.Look(800 + i * 0.05, 50 + i % 97, 50, true, 0).What != TubeMove.Kind.None ? 1 : 0;
        }
        Check("whatever happens, a video is moved a dozen times at most", moves == TubeStep.MostInAll, moves.ToString());
    }

    // ---------- The player ----------

    private static void Player()
    {
        var world = new MadeUpTube.World();
        world.Videos[A] = new MadeUpTube.Video { Length = 20, Title = "Never <b>" };
        world.Videos[C] = new MadeUpTube.Video { Length = 90000, IsLive = true };
        world.Videos[B] = new MadeUpTube.Video { Error = 150 };
        var tubes = new List<MadeUpTube>();
        var folders = 0;
        using var player = new TubePlayer(@"C:\nowhere", () =>
        {
            tubes.Add(new MadeUpTube(world));
            return tubes[tubes.Count - 1];
        }, _ =>
        {
            folders++;
            return tubes[tubes.Count - 1];
        }, () => world.Now);
        void Go(double seconds)
        {
            for (double end = world.Now + seconds; world.Now < end;)
            {
                world.Now += 0.01;
                tubes[tubes.Count - 1].Tick();
                player.Tick();
            }
        }
        player.Open();
        player.Open();
        bool early = player.Load(A, 0);
        Go(0.5);
        TubeState opens = player.State;
        Go(1);
        Check("player: it opens once, and is ready by itself", !early && opens == TubeState.Opening && player.IsReady && player.State == TubeState.Idle && tubes.Count == 1);
        player.Volume = 0.4f;
        bool isIn = player.Load(A, 0);
        Go(0.3);
        TubeState loads = player.State;
        Go(2);
        Check("player: it loads and plays", isIn && loads == TubeState.Loading && player.State == TubeState.Playing && player.Runs && player.Title == "Never (b)" && player.Length == 20
            && Math.Abs(player.Into - tubes[0].Into) < 0.05 && tubes[0].Volume == 40, $"{player.State} {player.Into} {tubes[0].Into}");
        int told = tubes[0].Told.Count;
        for (int i = 0; i < 100; i++)
        {
            player.Volume = i / 100f;
            Go(0.01);
        }
        player.Volume = 0.99f;
        Go(0.1);
        Check("player: a turning knob doesn't flood the page", tubes[0].Told.Count - told is > 8 and < 15 && tubes[0].Volume is 98 or 99, $"{tubes[0].Told.Count - told}");
        player.Pause();
        Go(0.5);
        TubeState paused = player.State;
        player.Play();
        Go(1);
        player.Hold(1);
        Go(0.5);
        TubeState held = player.State;
        Go(1.2);
        Check("player: a pause is a pause, and one that ends by itself isn't", paused == TubeState.Paused && held == TubeState.Waiting && player.State == TubeState.Playing);
        player.Seek(19);
        Go(3);
        Check("player: it says when it is over", player.State == TubeState.Ended);
        player.Load(A, 0);
        Go(0.02);
        Check("player: the same video once more isn't over at once", player.State == TubeState.Loading);
        Go(3);
        double takes = player.LoadTakes;
        player.Load(A, 0);
        Go(0.03);
        Check("player: and what is still on its way from before doesn't count", player.State == TubeState.Loading && player.LoadTakes == takes && player.Length == 0,
            $"{player.State} {player.LoadTakes} {takes}");
        player.Load(B, 0);
        Go(1);
        Check("player: a video that isn't allowed here", player.State == TubeState.Failed && player.Trouble == TubeTrouble.OnlyOnYouTube);
        player.Load(C, 0);
        Go(2);
        Check("player: a live stream", player.IsLive && player.Length == 0 && player.State == TubeState.Playing && player.Trouble == TubeTrouble.None);
        tubes[0].StandsUntil = world.Now + 5;
        Go(4);
        TubeState stands = player.State;
        Go(3);
        Check("player: an advert is a break", stands == TubeState.Waiting && player.State == TubeState.Playing);

        tubes[0].Is = TubeWindowIs.ClosedByHand;
        Go(0.1);
        Check("player: a window that was closed stays closed", player.State == TubeState.Closed && player.Trouble == TubeTrouble.ClosedByHand && !player.IsOpen && tubes[0].IsClosed);
        player.Open();
        tubes[1].Is = TubeWindowIs.InUse;
        Go(0.02);
        tubes[2].Is = TubeWindowIs.InUse;
        Go(3);
        Check("player: when its folder is in use, it takes the next one", folders == 4 && player.IsReady && tubes[1].IsClosed && tubes[2].IsClosed && player.Trouble == TubeTrouble.None);
        player.Close();
        player.Open();
        for (int i = 0; i < 10; i++)
        {
            tubes[tubes.Count - 1].Is = TubeWindowIs.InUse;
            Go(0.02);
        }
        Check("player: but not for ever", folders == 8 && player.Trouble == TubeTrouble.InUse && !player.IsOpen, folders.ToString());
    }

    // ---------- Evenings ----------

    private static MadeUpEvening Evening(out MadeUpEvening.Someone a, out MadeUpEvening.Someone b)
    {
        var evening = new MadeUpEvening();
        evening.World.Videos[A] = new MadeUpTube.Video { Length = 200, Title = "One" };
        evening.World.Videos[B] = new MadeUpTube.Video { Length = 60, Title = "Two" };
        evening.World.Videos[C] = new MadeUpTube.Video { Length = 100000, IsLive = true, Title = "Live" };
        a = evening.Add("a");
        b = evening.Add("b", 0.02);
        b.LoadIn = 1.0;
        return evening;
    }

    private static readonly TubeLink One = new() { Video = A }, Two = new() { Video = B }, Live = new() { Video = C };

    private static void Together()
    {
        MadeUpEvening evening = Evening(out var a, out var b);
        a.Set.Choose(One);
        evening.Run(10);
        Check("together: both windows open, and both play the same second", a.Tube.Plays && b.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3, $"{MadeUpEvening.Apart(a, b):0.000}");
        a.Set.Choose(Two);
        double starts = double.NaN, first = 0;
        evening.Run(6, 1 / 72.0, () => starts = double.IsNaN(starts) && a.Tube.Id == B && a.Tube.Plays && a.Tube.Into > 0.1 ? first = a.Tube.Into : starts);
        Check("together: the next song begins at its beginning for both, without a jump", first < 0.2 && a.Set.Step.Moves == 0 && b.Set.Step.Moves == 0 && MadeUpEvening.Apart(a, b) < 0.1,
            $"{first:0.00} {a.Set.Step.Moves} {b.Set.Step.Moves} {MadeUpEvening.Apart(a, b):0.000}");
        Check("together: what the set shows", a.Set.Title == "Two" && Regex.IsMatch(a.Set.Line, "^0:0[3-5] of 1:00$") && a.Set.Sounds && a.Set.Moves, a.Set.Title + " " + a.Set.Line);

        evening = Evening(out a, out b);
        b.IsHere = false;
        a.Set.Choose(One);
        evening.Run(12);
        evening.Join(b, a);
        evening.Run(8);
        Check("together: who comes 12 s later is in the middle of it", b.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3 && b.Set.Step.Moves <= 2 && a.Set.Step.Moves == 0,
            $"{MadeUpEvening.Apart(a, b):0.000} s apart after {b.Set.Step.Moves} moves");
        b.Tube.StandsUntil = evening.World.Now + 20;
        evening.Run(19);
        double during = MadeUpEvening.Apart(a, b);
        int moved = b.Set.Step.Moves, others = a.Set.Step.Moves;
        evening.Run(6);
        Check("together: an advert of 20 s is left to run, and then it is in step again", during > 18 && b.Set.Step.Moves - moved is 1 or 2 && a.Set.Step.Moves == others
            && MadeUpEvening.Apart(a, b) < 0.3, $"{during:0.0} s apart, then {b.Set.Step.Moves - moved} moves and {MadeUpEvening.Apart(a, b):0.000}");

        b.IsAboard = false;
        evening.Run(30);
        bool isQuiet = b.Tube.State == 2 && !b.Set.Sounds && !b.Set.Moves;
        b.IsAboard = true;
        evening.Run(5);
        Check("together: outside it waits, and it is in step again when you come back", isQuiet && b.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3, $"{MadeUpEvening.Apart(a, b):0.000}");
        b.IsAboard = false;
        evening.Run(TubeSet.CloseUnheardAfter - 100);
        bool stillOpen = !b.Tube.IsClosed;
        evening.Run(110);
        Check("together: after minutes outside its window closes", stillOpen && b.Tube.IsClosed);
        b.IsAboard = true;
        evening.Run(8);
        Check("together: and opens again when you are back", b.Tube.Plays && !b.Tube.IsClosed && MadeUpEvening.Apart(a, b) < 0.3);

        a.Set.Choose(Two);
        evening.Run(0.4);
        a.Tune = b.Tune = null; // Stop, while it still loads.
        int before = a.Tube.Told.Count;
        evening.Run(0.05);
        bool isSaid = a.Tube.Told.Skip(before).SequenceEqual(new[] { TubeWords.Pause });
        evening.Run(2);
        int pauses = a.Tube.Told.Skip(before).Count(words => words == TubeWords.Pause);
        Check("together: stopped while it loads, the page is told at once, and not in every frame", isSaid && pauses < 9 && a.Tube.State == 2 && a.Set.Player.State == TubeState.Paused,
            $"{isSaid} {pauses} {a.Set.Player.State}");
        a.Set.Choose(One);
        evening.Run(6);

        a.Tune = b.Tune = null; // Stop.
        evening.Run(1);
        bool stops = a.Tube.State == 2 && b.Tube.State == 2 && a.Set.Title == null && !a.Tube.IsClosed;
        evening.Run(TubeSet.CloseAfter + 1);
        Check("together: Stop stops it, and a minute later the windows are gone", stops && a.Tube.IsClosed && b.Tube.IsClosed);
        a.Set.Play();
        evening.Run(8);
        Check("together: Play brings back what was on", a.Set.Title != null && a.Tube.Plays && b.Tube.Plays && a.Tube.Id == b.Tube.Id);

        evening = Evening(out a, out b);
        a.Set.Choose(Two); // It lasts a minute.
        evening.Run(20);
        double until = a.Tube.Into;
        a.Tune = b.Tune = null;
        evening.Run(30);
        b.Set.Play(); // Not the one who chose it.
        evening.Run(5);
        bool goesOn = a.Tube.Id == B && a.Tube.Into > until && a.Tube.Into < until + 5 && MadeUpEvening.Apart(a, b) < 0.3;
        double at = a.Tube.Into;
        a.Set.Play(); // It plays already, so it begins again.
        evening.Run(5);
        Check("stop: Play goes on where it stopped, for both, and pressed while it plays it begins again", goesOn && a.Tube.Into < 5, $"{until:0.0} {at:0.0} {a.Tube.Into:0.0}");
        a.Tune = b.Tune = null;
        evening.Run(3);
        a.Set.Choose(Two);
        evening.Run(5);
        Check("stop: chosen in the list, it begins at its beginning", a.Tube.Id == B && a.Tube.Into < 5, $"{a.Tube.Into:0.0}");
        evening.Run(45);
        until = a.Tube.Into;
        a.Tune = b.Tune = null;
        evening.Run(3);
        a.Set.Play();
        evening.Run(5);
        Check("stop: what was nearly over begins again", until > 45 && a.Tube.Id == B && a.Tube.Into < 5, $"{until:0.0} {a.Tube.Into:0.0}");
        a.Tune = b.Tune = null;
        evening.Run(3);
        a.Set.Next();
        evening.Run(5);
        Check("stop: Next begins at a beginning, not where the last one stopped", a.Tube.Plays && a.Tube.Into < 5, $"{a.Tube.Id} {a.Tube.Into:0.0}");

        evening = Evening(out a, out b);
        a.Set.Choose(Live);
        evening.Run(100);
        int tellings = b.Tube.Told.Count(words => words.StartsWith("seek") || words.StartsWith("hold"));
        b.IsAboard = false;
        evening.Run(20);
        b.IsAboard = true;
        evening.Run(5);
        Check("together: a live stream is never moved, only loaded again after a break", tellings == 0 && a.Set.Line == "Live" && b.Tube.Told.Count(words => words.StartsWith("load")) == 2
            && b.Tube.Plays && !b.Tube.Told.Any(words => words.StartsWith("seek")));
        var c = evening.Add("c");
        evening.Join(c, a);
        evening.Run(8);
        string[] loads = c.Tube.Told.Where(words => words.StartsWith("load")).ToArray();
        Check("together: who comes later to a live stream is where it is now, not hours ago", loads.Length == 2 && loads[1].Split('\t')[3] == "0" && c.Tube.Into > 49999, string.Join("; ", loads));

        evening = Evening(out a, out b);
        a.Set.Choose(new TubeLink { Video = A, From = 90 });
        evening.Run(6);
        Check("together: a link that begins in the middle does so for both", a.Tube.Into is > 90 and < 97 && MadeUpEvening.Apart(a, b) < 0.3, $"{a.Tube.Into:0.0}");
    }

    private static void Consent()
    {
        MadeUpEvening evening = Evening(out var a, out var b);
        a.HasAgreed = b.HasAgreed = false;
        a.Set.Choose(One);
        evening.Run(5);
        Check("consent: before a yes nothing is opened and nobody is told", a.Windows == 0 && evening.Shares == 0 && a.Set.Asks && a.Set.Question(null)[0] == "Play YouTube on this radio?");
        a.Set.Answer(false);
        evening.Run(5);
        Check("consent: after a no neither, and it doesn't ask again", a.Windows == 0 && evening.Shares == 0 && !a.Set.Asks && a.Set.Question(null) == null);
        a.Set.Choose(One);
        evening.Run(1);
        a.HasAgreed = true;
        a.Set.Answer(true);
        evening.Run(8);
        Check("consent: after a yes it plays what was asked for", a.Tube.Plays && a.Tube.Id == A);
        Check("consent: the friend's game opens nothing, says who plays and asks", b.Windows == 0 && b.Set.Asks && b.Set.Question("Ann <b>")[0].StartsWith("Ann (b) plays YouTube")
            && b.Set.Title == "A video on YouTube", b.Set.Title);
        b.Set.Answer(false);
        evening.Run(3);
        a.Set.Choose(Two);
        evening.Run(3);
        Check("consent: a friend's no counts for what comes next too", b.Windows == 0 && !b.Set.Asks && b.Set.Line == "You said No to YouTube", b.Set.Line);
        b.Set.Play();
        evening.Run(0.5);
        bool asks = b.Set.Asks;
        b.HasAgreed = true;
        b.Set.Answer(true);
        evening.Run(8);
        Check("consent: until they press Play", asks && b.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3);
        b.HasAgreed = false; // Switched off in the options.
        evening.Run(0.1);
        Check("consent: taken back, the window closes at once", b.Tube.IsClosed);
        evening = Evening(out a, out b);
        a.HasAgreed = false;
        b.IsAboard = false;
        b.HasAgreed = false;
        a.Set.Paste("https://youtu.be/" + A);
        a.HasAgreed = true;
        a.Set.Answer(true);
        evening.Run(5);
        Check("consent: who isn't aboard isn't asked", !b.Set.Asks && b.Windows == 0 && a.Tube.Plays);
    }

    private static void Trouble()
    {
        MadeUpEvening evening = Evening(out var a, out var b);
        TubeSong[] ours = { new() { Link = One }, new() { Link = new TubeLink { Video = "bbbbbbbbbbb" } }, new() { Link = Two } };
        foreach (var one in evening.All)
        {
            foreach (TubeSong song in ours.Reverse())
            {
                one.Set.Songs.Paste(song.Link);
            }
        }
        evening.World.Videos["bbbbbbbbbbb"] = new MadeUpTube.Video { Error = 150, Title = "Forbidden" };
        a.Set.Choose(One);
        evening.Run(6);
        a.Set.Next();
        evening.Run(3.5);
        string says = a.Set.Line;
        evening.Run(3);
        Check("trouble: and the next one doesn't stand under that line", a.Tube.Plays && Regex.IsMatch(a.Set.Line, "^0:0[0-3] of "), a.Set.Line);
        evening.Run(5);
        Check("trouble: a video that isn't allowed here is said and stepped over, for both", says == "Its owner allows it only on YouTube" && a.Tube.Id == B && b.Tube.Id == B
            && a.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3, says + " " + a.Tube.Id);
        evening.Run(56);
        Check("trouble: after the last song comes the first", a.Tube.Id == A && b.Tube.Id == A && a.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3, a.Tube.Id);
        a.Set.Back();
        evening.Run(4);
        Check("trouble: Back goes back", a.Tube.Id == B);

        // What was wrong when a window closed by itself is no reason to leave it closed.
        a.Set.Choose(new TubeLink { Video = "bbbbbbbbbbb" });
        evening.Run(2.5);
        bool hasFailed = b.Set.Player.State == TubeState.Failed;
        b.IsAboard = false;
        evening.Run(TubeSet.CloseUnheardAfter + 5);
        bool isGone = b.Tube.IsClosed;
        b.IsAboard = true;
        evening.Run(8);
        Check("trouble: who went outside while a video wasn't allowed hears the next one when they are back", hasFailed && isGone && b.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3,
            $"{hasFailed} {isGone} {b.Set.Line}");
        a.Set.Choose(new TubeLink { Video = "bbbbbbbbbbb" });
        evening.Run(2.5);
        hasFailed = b.Set.Player.State == TubeState.Failed;
        b.IsHere = false;
        b.Set.Reset();
        evening.Run(8);
        evening.Join(b, a);
        evening.Run(8);
        Check("trouble: and so does who left the session then and came back", hasFailed && b.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3, $"{hasFailed} {b.Set.Line}");
        b.Tube.Is = TubeWindowIs.ClosedByHand;
        evening.Run(1);
        bool isShut = b.Set.Line == "You closed YouTube's window";
        b.IsHere = false;
        b.Set.Reset();
        evening.Join(b, a);
        evening.Run(8);
        Check("trouble: another session opens a window that was closed by hand in the last one", isShut && b.Tube.Plays, b.Set.Line);

        evening = Evening(out a, out b);
        foreach (int i in Enumerable.Range(0, 9))
        {
            a.Set.Songs.Paste(new TubeLink { Video = $"xxxxxxxxxx{i}" });
        }
        a.Set.Play();
        evening.Run(120);
        int shares = evening.Shares;
        evening.Run(60);
        Check("trouble: when nothing can be played it gives up", evening.Shares == shares && shares <= 6 && a.Set.Line.StartsWith("None of these"), $"{shares} {a.Set.Line}");
        a.Set.Choose(One);
        evening.Run(5);
        Check("trouble: until somebody chooses another", a.Tube.Plays && b.Tube.Plays);

        a.Tube.Is = TubeWindowIs.ClosedByHand;
        evening.Run(10);
        Check("trouble: a window that you closed stays closed, and the friend hears on", a.Windows == 1 && a.Set.Line == "You closed YouTube's window" && b.Tube.Plays, a.Windows + a.Set.Line);
        evening.Run(210);
        Check("trouble: and somebody else says what is next then", b.Tube.Plays && b.Tube.Id != null && b.From == b && a.Windows == 1);
        a.Set.Choose(One);
        evening.Run(8);
        Check("trouble: pressing something opens it again", a.Windows == 2 && a.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3);
        a.Tube.Is = TubeWindowIs.Crashed;
        evening.Run(6);
        bool isBack = a.Windows == 3 && a.Tube.Plays;
        a.Tube.Is = TubeWindowIs.Crashed;
        evening.Run(6);
        Check("trouble: one that fell over comes back once, not again and again", isBack && a.Windows == 3 && a.Set.Line == "YouTube's window has stopped", a.Set.Line);

        evening = Evening(out a, out b);
        a.Set.Choose(One);
        evening.Run(10);
        a.IsHere = false; // Left the session.
        evening.Run(200);
        Check("trouble: when who started it has left, the friend's game goes on alone", b.Tube.Plays && evening.Shares == 2, $"{evening.Shares} {b.Tube.Id}");

        // The same song once more has to be noticed as something new, whoever says so.
        evening = Evening(out a, out b);
        int unnoticed = 0;
        for (int i = 0; i < 200; i++)
        {
            string before = a.Tune;
            (i % 2 == 0 ? a : b).Set.Choose(One);
            evening.Run(0.3, 1 / 30.0);
            unnoticed += a.Tune == before || a.Tune != b.Tune ? 1 : 0;
        }
        Check("trouble: the same song again is always something new", unnoticed == 0, unnoticed.ToString());

        evening = Evening(out a, out b);
        a.Set.Choose(Two);
        evening.Run(10);
        a.IsAboard = false; // Swims about while the friend listens.
        evening.Run(58);
        Check("trouble: who is outside still says what is next when it is over", evening.Shares == 2 && b.Tube.Plays, evening.Shares.ToString());

        evening = Evening(out a, out b);
        a.HasInternet = false;
        a.Set.Choose(One);
        evening.Run(10);
        evening.Run(80);
        Check("trouble: without the internet the window stays, however long it takes", a.Windows == 1 && !a.Tube.IsClosed);
        Check("trouble: no internet is one plain line, and the friend hears it", a.Set.Line == "No answer from YouTube" && b.Tube.Plays && a.Windows == 1);
        a.HasInternet = a.Tube.HasInternet = true;
        evening.Run(8);
        Check("trouble: and when it is back, so is the music", a.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3);
        evening = Evening(out a, out b);
        a.HasInternet = false;
        b.Set.Choose(Live);
        evening.Run(40);
        a.IsAboard = false;
        evening.Run(TubeSet.CloseUnheardAfter + 5);
        isGone = a.Tube.IsClosed;
        a.HasInternet = a.IsAboard = true;
        evening.Run(8);
        Check("trouble: also when the window had closed meanwhile", isGone && a.Tube.Plays, a.Set.Line);

        evening = Evening(out a, out b);
        a.Set.Choose(One);
        evening.Run(8);

        a.Tube.Cut(0.3);
        evening.Run(6);
        Check("trouble: when the line to the page was cut, it goes on in the same window", a.Windows == 1 && a.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3, $"{a.Windows} {a.Set.Line}");

        a.Tube.HasHung = true;
        evening.Run(30);
        bool waits = a.Windows == 1;
        evening.Run(25);
        Check("trouble: a page that has crashed in its window gets a new window", waits && a.Windows == 2 && a.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3, $"{a.Windows}");

        a.Tube.Say(TubeWords.Pause); // By hand, in the window.
        evening.Run(3);
        bool resumes = a.Tube.Plays;
        a.Tube.Say(TubeWords.Pause);
        evening.Run(20);
        Check("trouble: paused in the window, it tries once and then leaves it to you", resumes && a.Tube.State == 2 && a.Set.Line == "Paused", a.Set.Line);

        evening = Evening(out a, out b);
        foreach (string text in new[] { "", "hello", "https://www.youtube.com/@x" })
        {
            Check($"trouble: pasting \"{text}\" says why not", !a.Set.Paste(text) && a.Set.Line.Length > 20 && evening.Shares == 0, a.Set.Line);
        }
        int windows = 0;
        a.WindowIs = TubeWindowIs.NoBrowser;
        evening.Run(1);
        a.Set.Paste("https://www.youtube.com/playlist?list=" + L);
        evening.Run(3);
        windows = a.Windows;
        Check("trouble: without a browser a playlist is tried once, and it says why", windows == 1 && a.Set.Line == TubeRules.Say(TubeTrouble.NoBrowser) && evening.Shares == 0,
            $"{windows} {a.Set.Line}");
        a.WindowIs = TubeWindowIs.Open;
        a.Windows = 0;
        a.Tune = "<script>|x|y|z";
        a.From = b;
        evening.Run(5);
        Check("trouble: nonsense from a friend opens nothing", a.Windows == 0 && a.Set.Title == null);
        a.Set.Reset();
        b.Set.Reset();
    }

    private static void Lists()
    {
        MadeUpEvening evening = Evening(out var a, out var b);
        evening.World.Lists[L] = new[] { B, "bbbbbbbbbbb", A };
        evening.World.Videos["bbbbbbbbbbb"] = new MadeUpTube.Video { Error = 101, Title = "Forbidden" };
        evening.World.Videos[B].Length = 15;
        evening.World.Videos[A].Length = 25;
        a.Set.Paste("https://www.youtube.com/playlist?list=" + L);
        evening.Run(8);
        Check("playlist: it begins with its first video, for both", a.Tube.Id == B && b.Tube.Id == B && a.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3);
        Check("playlist: only one of the two has to read it", !b.Tube.Told.Any(words => words.StartsWith("list")) && a.Tube.Told.Count(words => words.StartsWith("list")) == 1);
        evening.Run(22);
        Check("playlist: it steps over what isn't allowed, and goes on", a.Tube.Id == A && b.Tube.Id == A && MadeUpEvening.Apart(a, b) < 0.3, a.Tube.Id);
        evening.Run(22);
        Check("playlist: round and round", a.Tube.Id == B && b.Tube.Id == B);
        b.Set.Next();
        evening.Run(3);
        Check("playlist: the friend can press Next, and then has read it too", evening.All.All(one => one.Tune.Split('|')[2] == "1") && b.Tube.Told.Count(words => words.StartsWith("list")) == 1, a.Tune);
        a.IsHere = false;
        evening.Run(20);
        Check("playlist: it goes on without who started it", b.Tube.Id == A && b.Tube.Plays, b.Tube.Id);

        evening = Evening(out a, out b);
        a.Set.Paste("https://www.youtube.com/playlist?list=PLgone");
        evening.Run(4);
        Check("playlist: one that can't be read is said", evening.Shares == 0 && a.Set.Line == "Can't read that list. Is it public?", a.Set.Line);
        a.Set.Paste("https://www.youtube.com/watch?v=" + A + "&list=PLgone");
        evening.Run(6);
        Check("playlist: but its video is played all the same", a.Tube.Id == A && b.Tube.Id == A && a.Tube.Plays);
        evening.World.Lists[L] = new[] { B, C, A };
        a.Set.Paste("https://www.youtube.com/watch?v=" + A + "&list=" + L);
        evening.Run(6);
        Check("playlist: a video in its list begins there", a.Tune.Split('|')[2] == "2" && a.Tube.Id == A, a.Tune);
    }

    /// <summary>Whoever presses something else, or wants to join in after all.</summary>
    private static void LaterWishes()
    {
        MadeUpEvening evening = Evening(out var a, out var b);
        evening.World.Lists[L] = new[] { B, A };
        a.Set.Choose(new TubeLink { List = L });
        evening.Run(0.4); // The window isn't open yet.
        bool isAboutTo = a.Set.IsAboutTo && a.Set.Line == "Opening YouTube";
        a.HasListOpen = false; // A piece of the game's.
        evening.Run(20);
        Check("wishes: what you choose after it is what plays, however long the list takes", isAboutTo && evening.Shares == 0 && !a.Set.IsAboutTo);
        a.HasListOpen = true;
        a.Tube.ListIn = 1; // Its window is still open.
        a.Set.Choose(new TubeLink { List = L });
        evening.Run(0.4);
        a.Set.Play();
        evening.Run(8);
        Check("wishes: an impatient Play doesn't forget the list", a.Tune.Contains(L) && evening.Shares == 1 && a.Tube.Plays && b.Tube.Plays, $"{a.Tune} {evening.Shares}");
        a.Tube.ListIn = 3;
        evening.World.Lists["PLother"] = new[] { A };
        a.Set.Choose(new TubeLink { List = "PLother" });
        evening.Run(1);
        bool reads = a.Set.Line == "Reading the playlist";
        a.Tune = b.Tune = null; // Stop.
        evening.Run(10);
        Check("wishes: Stop also stops what was still being read", reads && a.Tune == null && evening.Shares == 1 && a.Tube.State != 1, $"{reads} {evening.Shares}");

        evening = Evening(out a, out b);
        evening.World.Now = 5000; // The PC wasn't switched on this moment.
        evening.World.Lists[L] = new[] { B, A };
        a.IsAboard = false; // The last one through the hatch had pressed something.
        a.Set.Choose(new TubeLink { List = L });
        evening.Run(10);
        Check("wishes: a window that opened for a list stays for a while, also where nobody hears it", a.Windows == 1 && !a.Tube.IsClosed && evening.Shares == 1);

        evening = Evening(out a, out b);
        b.HasAgreed = false;
        a.Set.Choose(One);
        evening.Run(5);
        bool mayFirst = b.Set.MayJoin != null;
        b.Set.Answer(false);
        evening.Run(1);
        string may = b.Set.MayJoin;
        a.Tune = b.Tune = null;
        evening.Run(10);
        a.Set.Choose(One);
        evening.Run(10);
        Check("join: after a no it isn't asked again by itself, all evening", !mayFirst && may == "Listen too" && !b.Set.Asks && b.Set.MayJoin == may && b.Windows == 0 && a.Set.MayJoin == null);
        b.Set.Join();
        evening.Run(1);
        bool asks = b.Set.Asks && b.Windows == 0 && b.Set.MayJoin == null;
        b.HasAgreed = true;
        b.Set.Answer(true);
        evening.Run(8);
        Check("join: but when you want to. Then you are in the middle of it, and the friend hears no difference", asks && b.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3
            && evening.Shares == 2 && b.Set.MayJoin == null && a.Set.Step.Moves == 0);
        b.Tube.Is = TubeWindowIs.ClosedByHand;
        evening.Run(3);
        may = b.Set.MayJoin;
        a.Set.Choose(Two);
        evening.Run(5);
        Check("join: a window that you closed stays closed when the friend plays the next one", may == "Open YouTube again" && b.Windows == 1 && b.Set.MayJoin == may && a.Tube.Plays);
        b.Set.Join();
        evening.Run(8);
        Check("join: until you open it, and only for you", b.Windows == 2 && b.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3 && evening.Shares == 3 && b.Set.MayJoin == null);
        b.Tube.Say(TubeWords.Pause);
        evening.Run(3);
        b.Tube.Say(TubeWords.Pause);
        evening.Run(5);
        may = b.Set.MayJoin;
        b.Set.Join();
        evening.Run(8);
        Check("join: and what you paused in the window goes on", may == "Play on" && b.Tube.Plays && MadeUpEvening.Apart(a, b) < 0.3 && evening.Shares == 3, may);
        Check("join: what plays is known by its link", a.Set.Plays.Equals(Two) && new TubeSet(new TubePlayer(@"C:\nowhere"), new TubeSongs(null), () => false, _ => { }).Plays.IsNone);
    }

    /// <summary>Many evenings with adverts, slow PCs, slow mail, clocks that differ, and people who come and go.</summary>
    private static void Evenings()
    {
        var random = new Random(20);
        double worst = 0;
        int most = 0, late = 0, looks = 0;
        for (int n = 0; n < 60; n++)
        {
            MadeUpEvening evening = Evening(out var a, out var b);
            evening.World.Videos[A].Length = 400;
            a.LoadIn = 0.2 + random.NextDouble() * 2.5;
            b.LoadIn = 0.2 + random.NextDouble() * 2.5;
            a.MailTakes = random.NextDouble() * 0.4;
            b.ClockOff = (random.NextDouble() - 0.5) * 0.1;
            a.Set.Choose(One);
            evening.Run(6 + random.NextDouble() * 4, 1 / 30.0);
            for (int i = 0; i < 5; i++)
            {
                MadeUpEvening.Someone who = random.Next(2) == 0 ? a : b;
                switch (random.Next(4))
                {
                    case 2:
                        // The next song, and one of the two gets an advert before it.
                        who.Set.Choose(One);
                        evening.Run(1, 1 / 30.0);
                        who.Tube.StandsUntil = evening.World.Now + random.NextDouble() * 25;
                        break;
                    case 0:
                        who.Tube.StandsUntil = evening.World.Now + random.NextDouble() * 25;
                        break;
                    case 1:
                        who.IsAboard = false;
                        evening.Run(random.NextDouble() * 20, 1 / 30.0);
                        who.IsAboard = true;
                        break;
                    default:
                        who.Tube.JumpIn = random.NextDouble() * 1.5;
                        break;
                }
                evening.Run(40, 1 / 30.0);
                double apart = MadeUpEvening.Apart(a, b);
                looks++;
                worst = Math.Max(worst, apart);
                late += apart > 0.4 + Math.Abs(b.ClockOff) || !a.Tube.Plays || !b.Tube.Plays ? 1 : 0;
                most = Math.Max(most, Math.Max(a.Set.Step.Moves, b.Set.Step.Moves));
            }
        }
        // Each may be a third of a second off, so the two can be twice that apart.
        Check("60 evenings with adverts, slow PCs and somebody who comes and goes: always in step again", late == 0 && worst < 0.65 && most <= TubeStep.MostInAll,
            $"worst {worst:0.00} s, {late} of {looks} too far, {most} moves at most");
    }
}
