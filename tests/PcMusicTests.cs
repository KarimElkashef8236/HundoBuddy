using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx.Logging;
using HundoBuddy;

namespace HundoBuddyTests;

/// <summary>
/// "Music on this PC" at the ship's radio: which program, when which key is pressed, and above all that a program always gets
/// its own loudness back, whatever goes wrong and whenever the game is killed.
/// </summary>
internal static class PcMusicTests
{
    public static void Run()
    {
        Names();
        Choice();
        HowLoud();
        Notes();
        Loudness();
        Killed();
        Deck();
        Garbage();
        AnyOrder();
        Words();
        Messages();
        Sources();
    }

    private static void Check(string what, bool ok, string more = "") => Program.Check("music on this PC: " + what, ok, more);

    // ---------- Programs ----------

    private const string Device = "{0.0.0.00000000}.{11111111-2222-3333-4444-555555555555}|";

    private static string IdOf(string path) => Device + path + "%b{00000000-0000-0000-0000-000000000000}";

    private static void Names()
    {
        var names = new Dictionary<string, string>
        {
            ["Spotify.exe"] = "Spotify", ["SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify"] = "Spotify", ["Chrome"] = "Chrome", ["MSEdge"] = "Edge",
            ["Chrome.UserData.Profile1"] = "Chrome", ["308046B0AF4A39CB"] = "Firefox", ["firefox.exe"] = "Firefox", ["vlc.exe"] = "VLC",
            ["Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic"] = "Media Player", ["AppleInc.AppleMusicWin_nzyj5cx40ttqa!App"] = "Apple Music",
            ["com.squirrel.TIDAL.TIDAL"] = "TIDAL", ["foobar2000.exe"] = "Foobar2000", ["Maker.Some_abc!App"] = "Some", ["!"] = "Another program",
            [@"C:\Programs\winamp.exe"] = "Winamp", [""] = "", ["..."] = "Another program", ["opera.exe"] = "Opera",
        };
        string wrong = string.Join(", ", names.Where(one => PcPrograms.NameOf(one.Key) != one.Value).Select(one => one.Key + ": " + PcPrograms.NameOf(one.Key)));
        Check("programs have the names that players know", wrong == "", wrong);

        (string App, string Path, bool Is)[] pairs =
        {
            ("Spotify.exe", @"\Device\HarddiskVolume3\Users\x\AppData\Roaming\Spotify\Spotify.exe", true),
            ("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify",
                @"\Device\HarddiskVolume3\Program Files\WindowsApps\SpotifyAB.SpotifyMusic_1.2.3.0_x64__zpdnekdrzrea0\Spotify.exe", true),
            ("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", @"\Device\HarddiskVolume3\Program Files\WindowsApps\Else.Thing_1.0.0.0_x64__abc\Spotify.exe", false),
            ("MSEdge", @"\Device\HarddiskVolume3\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", true),
            ("MSEdge", @"\Device\HarddiskVolume3\Program Files (x86)\Microsoft\EdgeWebView\Application\1.2\msedgewebview2.exe", false),
            ("Chrome", @"\Device\HarddiskVolume3\Program Files\Google\Chrome\Application\chrome.exe", true),
            ("308046B0AF4A39CB", @"\Device\HarddiskVolume3\Program Files\Mozilla Firefox\firefox.exe", true),
            ("com.squirrel.TIDAL.TIDAL", @"\Device\HarddiskVolume3\Users\x\AppData\Local\TIDAL\app-2.3\TIDAL.exe", true),
            ("Spotify.exe", @"\Device\HarddiskVolume3\Games\Subnautica\Subnautica.exe", false),
            ("Chrome", @"\Device\HarddiskVolume3\Users\Chrome\Discord\Discord.exe", false),
            ("com.squirrel.TIDAL.TIDAL", @"\Device\HarddiskVolume3\Users\x\com.exe", false),
        };
        wrong = string.Join(", ", pairs.Where(one => PcPrograms.IsSoundOf(IdOf(one.Path), one.App) != one.Is).Select(one => one.App + " and " + one.Path));
        Check("finds a program's sound, and never another one's", wrong == "", wrong);
        Check("a sound without a program is nobody's", !PcPrograms.IsSoundOf(null, "Spotify.exe") && !PcPrograms.IsSoundOf("", "Spotify.exe")
            && !PcPrograms.IsSoundOf(Device + "#%b", "Spotify.exe") && !PcPrograms.IsSoundOf(IdOf(@"\a\Spotify.exe"), null)
            && !PcPrograms.IsSoundOf(IdOf(@"\a\Spotify.exe"), "") && !PcPrograms.IsSoundOf(IdOf(@"\a\.exe"), "a.b"));
    }

    private static PcPlayer One(string app, bool plays) => new() { App = app, Plays = plays };

    private static void Choice()
    {
        PcPlayer spotify = One("Spotify.exe", false), edge = One("MSEdge", true), chrome = One("Chrome", false);
        PcPlayer[] all = { chrome, edge, spotify };
        Check("Spotify before a browser", PcPrograms.Pick(all, null, null) == spotify);
        Check("what you chose before Spotify", PcPrograms.Pick(all, "Chrome", null) == chrome && PcPrograms.Pick(all, "Gone.exe", null) == spotify);
        Check("stays at the one it had", PcPrograms.Pick(all, null, "Chrome") == chrome && PcPrograms.Pick(all, "MSEdge", "Chrome") == edge);
        Check("without Spotify the one that plays", PcPrograms.Pick(new[] { chrome, edge }, null, null) == edge
            && PcPrograms.Pick(new[] { chrome }, null, null) == chrome && PcPrograms.Pick(new PcPlayer[0], "Chrome", "Chrome") == null);
        PcPlayer shop = One("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", true);
        Check("both kinds of Spotify are Spotify", PcPrograms.Pick(new[] { chrome, shop }, "Spotify.exe", null) == shop);
    }

    private static void HowLoud()
    {
        float least = 1f, most = 0f, last = -1f;
        bool grows = true;
        for (int i = 0; i <= 20; i++)
        {
            float here = i / 20f;
            last = -1f;
            for (int knob = 1; knob <= 10; knob++)
            {
                float loud = PcPrograms.Loudness(here, knob * 0.1f);
                least = Math.Min(least, loud);
                most = Math.Max(most, loud);
                grows &= loud >= last;
                last = loud;
            }
        }
        Check("never below a quarter, never louder than by itself", least == 0.25f && most == 1f, $"{least} {most}");
        bool isEven = true;
        for (int knob = 1; knob < 10; knob++)
        {
            double step = 20 * Math.Log10(PcPrograms.Loudness(1f, (knob + 1) * 0.1f) / PcPrograms.Loudness(1f, knob * 0.1f));
            isEven &= Math.Abs(step - 12.04 / 9) < 0.02;
        }
        Check("each notch of the knob is the same step", grows && isEven);
        float calm = PcPrograms.Loudness(1f, 1f), talk = PcPrograms.Loudness(RadioRules.InTalk, 1f), alarm = PcPrograms.Loudness(RadioRules.InAlarm, 1f);
        Check("steps back for a voice, and more for an alarm", calm == 1f && talk < 0.7f && alarm < 0.45f && alarm < talk, $"{talk} {alarm}");
        Check("a broken number isn't loud", PcPrograms.Loudness(float.NaN, 0.5f) <= 1f && PcPrograms.Loudness(1f, float.NaN) <= 1f);
    }

    // ---------- What is owed ----------

    private static string NewFolder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "hundobuddy-loudness-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static bool Same(float[] a, float[] b) => a != null && b != null && a.SequenceEqual(b);

    private static void Notes()
    {
        string folder = NewFolder();
        try
        {
            float[] odd = { 0.1f, 1f / 3f, 0.9999999f, 1e-7f }, whole = { 1f, 1f };
            string spotify = IdOf("\\K\u00e4se \u97f3\u697d\\Spotify.exe"), edge = IdOf(@"\e\msedge.exe");
            var first = new LoudnessNotes(folder, 1, 1);
            first.Add(spotify, odd);
            first.Add(edge, whole);
            Dictionary<string, float[]> read = LoudnessNotes.Read(File.ReadAllText(Directory.GetFiles(folder).Single()));
            Check("a note has every number to the last bit", read.Count == 2 && Same(read[spotify], odd) && Same(read[edge], whole));
            first.Paid(edge);
            read = LoudnessNotes.Read(File.ReadAllText(Directory.GetFiles(folder).Single()));
            Check("what was given back isn't owed any more", read.Count == 1 && Same(read[spotify], odd));

            // Killed while the last line was being written: at every place in it.
            string whole1 = LoudnessNotes.Line(spotify, odd), half = LoudnessNotes.Line(edge, whole);
            bool isSafe = true;
            for (int i = 0; i < half.Length; i++)
            {
                read = LoudnessNotes.Read(whole1 + half.Substring(0, i));
                isSafe &= read.Count == 1 && Same(read[spotify], odd);
            }
            Check("a line that was cut off counts as not there", isSafe && LoudnessNotes.Read(whole1 + half).Count == 2);
            Check("nonsense in the file is no trouble", LoudnessNotes.Read("\n\t\n1 2 3\tabc\n-1\tx\nNaN\ty\n1 1").Count == 0
                && LoudnessNotes.Read(new string('1', 5000) + "\tx\n").Count == 0 && LoudnessNotes.Read(string.Join(" ", Enumerable.Repeat("1", 65)) + "\tx\n").Count == 0);

            var second = new LoudnessNotes(folder, 2, 1);
            bool others = second.TakeOver();
            Check("the next game takes over what is owed", !others && second.Owed.Count == 1 && Same(second.Owed[spotify], odd) && Directory.GetFiles(folder).Length == 1);
            second.Paid(spotify);
            Check("and leaves no file when nothing is", Directory.GetFiles(folder).Length == 0 && !LoudnessNotes.AnyIn(folder));

            // The disk was full in the middle of a line.
            var full = new LoudnessNotes(folder, 5, 1);
            full.Add(spotify, odd);
            string file5 = Directory.GetFiles(folder).Single();
            bool wasTold = false;
            using (File.Open(file5, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                try
                {
                    full.Add(edge, whole);
                }
                catch (IOException)
                {
                    wasTold = !full.Owed.ContainsKey(edge);
                }
            }
            File.AppendAllText(file5, half.Substring(0, half.Length / 2));
            full.Add(edge, whole);
            read = LoudnessNotes.Read(File.ReadAllText(Directory.GetFiles(folder).Single()));
            Check("half a line doesn't spoil the next one", wasTold && read.Count == 2 && Same(read[spotify], odd) && Same(read[edge], whole));
            full.Paid(edge);
            full.Paid(spotify);

            // Another game that runs now: this test itself stands for it.
            LoudnessNotes alive = LoudnessNotes.OfThisGame(folder);
            alive.Add(edge, whole);
            var third = new LoudnessNotes(folder, 3, 1);
            Check("the file of a game that still runs is left alone", third.TakeOver() && third.Owed.Count == 0 && Directory.GetFiles(folder).Length == 1);
            using (File.Open(Directory.GetFiles(folder)[0], FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Check("a file that is locked is for later", new LoudnessNotes(folder, 4, 1).TakeOver());
            }
            Check("names of files", LoudnessNotes.TryName(LoudnessNotes.NameOf(77, 0x123456789), out int id, out long since) && id == 77 && since == 0x123456789
                && !LoudnessNotes.TryName("HundoBuddy-Loudness-.txt", out _, out _) && !LoudnessNotes.TryName("HundoBuddy-home.json", out _, out _)
                && !LoudnessNotes.TryName("HundoBuddy-Loudness-1-2-3.txt", out _, out _) && !LoudnessNotes.TryName("HundoBuddy-Loudness.txt", out _, out _));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    // ---------- A Windows of our own ----------

    /// <summary>Windows' mixer: it remembers for every program how loud its channels were, also when that is closed.</summary>
    private sealed class FakeWindows
    {
        public readonly Dictionary<string, float[]> Remembers = new();
        public readonly List<FakeSound> Open = new();
        public int Calls, Freed, Given, KillAt = int.MaxValue, FailAt = int.MaxValue;
        public Action Killed;
        public bool IsDead;
        public string Fault = "";
        private int _runs;

        public FakeSound Start(string path)
        {
            string id = IdOf(path);
            if (!Remembers.ContainsKey(id))
            {
                Remembers[id] = new[] { 1f, 1f };
            }
            var sound = new FakeSound { Windows = this, Id = id, Instance = id + "|1%b" + ++_runs };
            Open.Add(sound);
            return sound;
        }

        /// <summary>From here on nothing that the game does arrives any more.</summary>
        public bool Lives()
        {
            Calls++;
            if (Calls == FailAt)
            {
                throw new InvalidOperationException("Windows said no");
            }
            if (Calls >= KillAt && !IsDead)
            {
                IsDead = true;
                Killed?.Invoke();
            }
            return !IsDead;
        }

        public List<ISoundSession> Find()
        {
            Lives();
            Given += Open.Count;
            return Open.Select(one => (ISoundSession)new Seen { Of = one }).ToList();
        }
    }

    private sealed class FakeSound
    {
        public FakeWindows Windows;
        public string Id, Instance;
        public int Channels = 2;
        public bool IsOver, IsGone; // Closed by the program, and its device is unplugged.
        public float[] Loud => Windows.Remembers[Id];
    }

    private sealed class Seen : ISoundSession
    {
        public FakeSound Of;
        private bool _isFree;

        public string Id => Of.Id;
        public string Instance => Of.Instance;
        public int Channels => Of.Channels;
        public bool IsOver => Of.IsOver;
        public float Get(int channel) => Of.Windows.Lives() && !Of.IsGone ? Of.Loud[channel] : -1f;

        public bool Set(int channel, float loud)
        {
            Of.Windows.Fault += _isFree ? "used after it was freed; " : "";
            if (!Of.Windows.Lives() || Of.IsGone)
            {
                return false;
            }
            Of.Loud[channel] = loud;
            return true;
        }

        public void Free()
        {
            Of.Windows.Fault += _isFree ? "freed twice; " : "";
            _isFree = true;
            Of.Windows.Freed++;
        }
    }

    private const string Spotify = @"\s\Spotify.exe", Game = @"\g\Subnautica.exe", Browser = @"\e\msedge.exe";

    private static void Loudness()
    {
        string folder = NewFolder();
        try
        {
            double now = 0;
            var windows = new FakeWindows();
            FakeSound spotify = windows.Start(Spotify), game = windows.Start(Game), browser = windows.Start(Browser);
            windows.Remembers[spotify.Id] = new[] { 0.8f, 0.6f };
            var loudness = new PlayerLoudness(windows.Find, () => new LoudnessNotes(folder, 1, 1), () => now);
            float jump = 0f, most = 0f;
            void Run(double seconds, string app, float loud)
            {
                for (double until = now + seconds; now < until; now += 0.01)
                {
                    float before = spotify.Loud[0];
                    if (app != "hang")
                    {
                        loudness.Hold(app, loud);
                    }
                    loudness.Step(now);
                    jump = Math.Max(jump, Math.Abs(spotify.Loud[0] - before) / 0.8f);
                    most = Math.Max(most, spotify.Loud[0]);
                }
            }
            Run(1, null, 1f);
            Check("does nothing before it is asked", windows.Calls == 0 && Directory.GetFiles(folder).Length == 0);
            Run(4, "Spotify.exe", 0.5f);
            Check("turns the program, both sides alike", Math.Abs(spotify.Loud[0] - 0.4f) < 0.001f && Math.Abs(spotify.Loud[1] - 0.3f) < 0.001f && loudness.IsFound,
                $"{spotify.Loud[0]} {spotify.Loud[1]}");
            Check("and no other one", Same(game.Loud, new[] { 1f, 1f }) && Same(browser.Loud, new[] { 1f, 1f }));
            Check("goes there without a jump", jump < 0.04f, jump.ToString("0.000"));
            Run(4, "Spotify.exe", 0f);
            Check("never below a quarter of its own", Math.Abs(spotify.Loud[0] - 0.2f) < 0.001f && Math.Abs(spotify.Loud[1] - 0.15f) < 0.001f, spotify.Loud[0].ToString());
            Run(0.1, null, 1f);
            Check("gives back exactly what it was", Same(spotify.Loud, new[] { 0.8f, 0.6f }) && Directory.GetFiles(folder).Length == 0);

            Run(3, "Spotify.exe", 0.3f);
            Run(11, "hang", 0f);
            Check("when the game hangs, it is given back", Same(spotify.Loud, new[] { 0.8f, 0.6f }) && Directory.GetFiles(folder).Length == 0);
            Run(3, "Spotify.exe", 0.3f);
            Check("and turned again when the game is back", Math.Abs(spotify.Loud[0] - 0.24f) < 0.001f, spotify.Loud[0].ToString());

            // You close the program while the radio has it.
            spotify.IsOver = true;
            Run(2.5, "Spotify.exe", 0.3f);
            Check("a program that was closed opens with its own loudness", Same(spotify.Loud, new[] { 0.8f, 0.6f }) && Directory.GetFiles(folder).Length == 0);
            windows.Open.Remove(spotify);
            spotify = windows.Start(Spotify);
            Run(3, "Spotify.exe", 0.3f);
            Check("and is found again", Math.Abs(spotify.Loud[0] - 0.24f) < 0.001f);

            // It can't be reached in the very moment when the radio stops.
            spotify.IsGone = true;
            Run(0.1, null, 1f);
            Check("what wasn't given back is still written down", Directory.GetFiles(folder).Length == 1);
            spotify.IsGone = false;
            Run(16, null, 1f);
            Check("and is tried again", Same(spotify.Loud, new[] { 0.8f, 0.6f }) && Directory.GetFiles(folder).Length == 0);
            Run(3, "Spotify.exe", 0.3f);

            // Its device is unplugged, with the radio stopped before that is back.
            spotify.IsGone = true;
            windows.Open.Remove(spotify);
            Run(3, "Spotify.exe", 1f);
            Run(3, null, 1f);
            Check("what can't be reached stays owed", Directory.GetFiles(folder).Length == 1);
            spotify = windows.Start(Spotify);
            Run(16, null, 1f);
            Check("and is given back when it can", Same(spotify.Loud, new[] { 0.8f, 0.6f }) && Directory.GetFiles(folder).Length == 0);
            Run(3, "MSEdge", 0.5f);
            Run(0.1, "Spotify.exe", 0.5f);
            Check("another program: the first one gets its own back", Same(browser.Loud, new[] { 1f, 1f }));
            Run(1, null, 1f);

            // Killed, and the device has more speakers when the next game starts.
            using (File.Create(Path.Combine(folder, LoudnessNotes.NameOf(9, 1))))
            {
            }
            File.WriteAllText(Path.Combine(folder, LoudnessNotes.NameOf(9, 1)), LoudnessNotes.Line(spotify.Id, new[] { 1f, 1f }));
            windows.Remembers[spotify.Id] = new[] { PlayerLoudness.Mark(0.3f), PlayerLoudness.Mark(0.3f), 0f };
            spotify.Channels = 3;
            loudness = new PlayerLoudness(windows.Find, () => new LoudnessNotes(folder, 10, 1), () => now);
            Run(1, null, 1f);
            Check("also when the device was set up anew", Same(spotify.Loud, new[] { 1f, 1f, 1f }) && Directory.GetFiles(folder).Length == 0, string.Join(" ", spotify.Loud));
            spotify.Channels = 2;

            // The notes were lost, for example with the whole folder. The number says that it was us.
            windows.Remembers[spotify.Id] = new[] { PlayerLoudness.Mark(0.3f), PlayerLoudness.Mark(0.3f) };
            Run(3, "Spotify.exe", 0.5f);
            Run(1, null, 1f);
            Check("without the note it still doesn't stay quiet", Same(spotify.Loud, new[] { 1f, 1f }), spotify.Loud[0].ToString());
            Check("a loudness that somebody chose isn't taken for ours", new[] { 1f, 0.5f, 0.25f, 0.8f, 0.1f, 0.3f, 0.9f, 0.7f, 0.6f, 0.4f, 0.2f, 0.75f, 0f }
                .All(one => !PlayerLoudness.HasMark(one)) && Enumerable.Range(0, 101).All(one => !PlayerLoudness.HasMark(one / 100f)));
            float off = Enumerable.Range(1, 1000).Max(one => Math.Abs(PlayerLoudness.Mark(one / 1000f) / (one / 1000f) - 1f));
            Check("nobody hears the mark", off < 0.0002f && PlayerLoudness.Mark(0f) == 0f && Enumerable.Range(1, 1000).All(one => PlayerLoudness.HasMark(PlayerLoudness.Mark(one / 1000f))),
                off.ToString());

            // The disk is full, or the folder can't be written.
            var locked = new PlayerLoudness(windows.Find, () => new LoudnessNotes(Path.Combine(folder, "not there"), 1, 1), () => now);
            float[] was = (float[])spotify.Loud.Clone();
            for (int i = 0; i < 1000; i++, now += 0.01)
            {
                locked.Hold("Spotify.exe", 0.3f);
                locked.Step(now);
            }
            Check("without a note on the disk nothing is turned", Same(spotify.Loud, was) && locked.Trouble != null, locked.Trouble);
            Check("every object is given back to Windows once", windows.Fault == "" && windows.Freed == windows.Given, $"{windows.Fault} {windows.Freed} of {windows.Given}");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>
    /// The game is killed at every single moment in turn: each call to Windows is once the last one. Then the next game starts.
    /// </summary>
    private static void Killed()
    {
        string wrong = "";
        int kills = 0, turned = 0;
        for (int killAt = 1; killAt < 2000 && wrong == ""; killAt += killAt < 60 ? 1 : 37)
        {
            string folder = NewFolder();
            try
            {
                double now = 0;
                var own = new[] { 0.7f, 0.9f };
                var windows = new FakeWindows { KillAt = killAt };
                FakeSound spotify = windows.Start(Spotify);
                windows.Start(Game);
                spotify.Loud[0] = own[0];
                spotify.Loud[1] = own[1];
                // What a killed game would still write isn't written.
                var disk = new Dictionary<string, byte[]>();
                windows.Killed = () => disk = Directory.GetFiles(folder).ToDictionary(file => file, File.ReadAllBytes);
                var game = new PlayerLoudness(windows.Find, () => new LoudnessNotes(folder, 1, 1), () => now);
                for (int i = 0; i < 1500 && !windows.IsDead; i++, now += 0.01)
                {
                    game.Hold(i % 700 < 500 ? "Spotify.exe" : null, i % 200 < 100 ? 0.3f : 0.9f);
                    game.Step(now);
                }
                if (!windows.IsDead)
                {
                    continue;
                }
                kills++;
                foreach (string file in Directory.GetFiles(folder))
                {
                    File.Delete(file);
                }
                foreach (KeyValuePair<string, byte[]> one in disk)
                {
                    File.WriteAllBytes(one.Key, one.Value);
                }
                bool isOff = !Same(spotify.Loud, own);
                turned += isOff ? 1 : 0;
                if (isOff && (disk.Count != 1 || !LoudnessNotes.Read(Encoding.UTF8.GetString(disk.Values.First())).TryGetValue(spotify.Id, out float[] noted) || !Same(noted, own)))
                {
                    wrong = $"killed at {killAt}: turned without a note";
                }
                windows.IsDead = false;
                windows.KillAt = int.MaxValue;
                var next = new PlayerLoudness(windows.Find, () => new LoudnessNotes(folder, 2, 1), () => now);
                for (int i = 0; i < 20; i++, now += 1)
                {
                    next.Hold(null, 1f);
                    next.Step(now);
                }
                if (!Same(spotify.Loud, own) || Directory.GetFiles(folder).Length != 0)
                {
                    wrong = $"killed at {killAt}: {spotify.Loud[0]} {spotify.Loud[1]}, {Directory.GetFiles(folder).Length} files";
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
        Check("whenever the game is killed, the next one gives everything back", wrong == "" && kills > 60 && turned > 40, $"{wrong} {kills} kills, {turned} while turned");

        // Killed over and over, also while it is still giving back, with the program closed and opened in between, and errors.
        var random = new Random(4711);
        wrong = "";
        for (int round = 0; round < 150 && wrong == ""; round++)
        {
            string folder = NewFolder();
            try
            {
                double now = 0;
                var windows = new FakeWindows();
                var own = new Dictionary<string, float[]>();
                foreach (string path in new[] { Spotify, Browser, Game })
                {
                    FakeSound sound = windows.Start(path);
                    own[sound.Id] = new[] { (float)random.NextDouble() * 0.5f + 0.5f, random.Next(3) == 0 ? 0f : 1f };
                    windows.Remembers[sound.Id] = (float[])own[sound.Id].Clone();
                }
                for (int life = 0; life < 6 && wrong == ""; life++)
                {
                    var disk = new Dictionary<string, byte[]>();
                    windows.IsDead = false;
                    windows.Calls = 0;
                    windows.KillAt = life == 5 ? int.MaxValue : random.Next(1, 900);
                    windows.FailAt = random.Next(4) == 0 ? random.Next(1, 600) : int.MaxValue;
                    windows.Killed = () => disk = Directory.GetFiles(folder).ToDictionary(file => file, File.ReadAllBytes);
                    int number = life + 1;
                    var game = new PlayerLoudness(windows.Find, () => new LoudnessNotes(folder, number, 1), () => now);
                    string app = null;
                    float loud = 1f;
                    for (int i = 0; i < 1200 && !windows.IsDead; i++, now += random.Next(5) == 0 ? 0.3 : 0.01)
                    {
                        if (random.Next(60) == 0)
                        {
                            app = new[] { null, "Spotify.exe", "MSEdge" }[random.Next(3)];
                        }
                        loud = random.Next(40) == 0 ? (float)random.NextDouble() : loud;
                        if (random.Next(150) == 0)
                        {
                            FakeSound sound = windows.Open[random.Next(windows.Open.Count)];
                            sound.IsOver = true;
                            windows.Open.Remove(sound);
                            windows.Start(sound.Id.Split('|')[1].Split('%')[0]);
                        }
                        game.Hold(app, loud);
                        game.Step(now);
                        foreach (KeyValuePair<string, float[]> one in own)
                        {
                            float share = windows.Remembers[one.Key][0] / one.Value[0];
                            if (share < 0.2499f || share > 1.0001f || (!Same(windows.Remembers[one.Key], one.Value) && one.Key.Contains("Subnautica")))
                            {
                                wrong = $"round {round}: {share} of its own loudness";
                            }
                        }
                    }
                    if (windows.IsDead)
                    {
                        foreach (string file in Directory.GetFiles(folder))
                        {
                            File.Delete(file);
                        }
                        foreach (KeyValuePair<string, byte[]> one in disk)
                        {
                            File.WriteAllBytes(one.Key, one.Value);
                        }
                    }
                    else
                    {
                        windows.FailAt = int.MaxValue;
                        for (int i = 0; i < 60; i++, now += 1)
                        {
                            game.Hold(null, 1f);
                            game.Step(now);
                        }
                    }
                }
                foreach (KeyValuePair<string, float[]> one in own.Where(one => !Same(windows.Remembers[one.Key], one.Value)))
                {
                    wrong += $"round {round}: {windows.Remembers[one.Key][0]} not {one.Value[0]}; ";
                }
                wrong += Directory.GetFiles(folder).Length != 0 ? $"round {round}: a file is left; " : "";
                wrong += windows.Fault;
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
        Check("also when it is killed again and again and everything goes wrong", wrong == "", wrong);
    }

    // ---------- Which key, and when ----------

    /// <summary>Another program that takes a moment for everything.</summary>
    private sealed class FakePlayer
    {
        public string App = "Spotify.exe";
        public bool Plays, Obeys = true, IsThere = true, IsMute;
        public int Keys;
        public double Lag = 0.3;
        private readonly List<(double At, Action What)> _soon = new();

        public void Press(PcKey key, double now)
        {
            Keys++;
            if (!Obeys)
            {
                return;
            }
            if (key is PcKey.Next or PcKey.Back)
            {
                bool played = Plays;
                _soon.Add((now + Lag, () => Plays = false));
                _soon.Add((now + Lag + 0.6, () => Plays = played));
                return;
            }
            _soon.Add((now + Lag, () =>
            {
                Plays = IsMute ? !Plays : key == PcKey.Play;
                IsMute = false;
            }));
        }

        public void Tick(double now)
        {
            foreach ((double at, Action what) in _soon.Where(one => one.At <= now).ToArray())
            {
                what();
            }
            _soon.RemoveAll(one => one.At <= now);
        }
    }

    /// <summary>The radio, a ship and some programs, ninety times a second. A look at the programs comes only every half second.</summary>
    private sealed class Stage
    {
        public readonly PcDeck Deck = new();
        public readonly List<FakePlayer> Players = new();
        public bool IsChosen = true, IsHeard = true, IsSeen = true;
        public double Now;
        public int Pauses, Plays;
        private PcLook _look = PcLook.Nothing;
        private double _lookAt;

        public Stage(params FakePlayer[] players) => Players.AddRange(players);

        public void Run(double seconds)
        {
            for (double until = Now + seconds; Now < until; Now += 1.0 / 90)
            {
                foreach (FakePlayer player in Players)
                {
                    player.Tick(Now);
                }
                if (Now >= _lookAt && IsSeen)
                {
                    _lookAt = Now + 0.5;
                    _look = new PcLook
                    {
                        IsDone = true, All = Players.Where(one => one.IsThere).Select(one => new PcPlayer { App = one.App, Plays = one.Plays && !one.IsMute, IsMute = one.IsMute }).ToArray(),
                    };
                }
                PcKey key = Deck.Step(_look, IsChosen, IsHeard, (float)Now);
                if (key != PcKey.None)
                {
                    Pauses += key == PcKey.Pause ? 1 : 0;
                    Plays += key == PcKey.Play ? 1 : 0;
                    Players.Find(one => one.IsThere && PcPrograms.IsSame(one.App, Deck.Player.App))?.Press(key, Now);
                }
            }
        }
    }

    private static void Deck()
    {
        var spotify = new FakePlayer();
        var stage = new Stage(spotify);
        stage.Deck.Play();
        stage.Run(2);
        Check("choosing it starts Spotify", spotify.Plays && stage.Deck.IsOn && stage.Deck.Sounds && stage.Deck.Holds == "Spotify.exe" && spotify.Keys == 1);
        stage.Run(600);
        Check("and then it is left alone", spotify.Keys == 1 && stage.Deck.Sounds);
        stage.Deck.Skip(PcKey.Next);
        stage.Run(10);
        Check("next: the short silence isn't the end", spotify.Plays && stage.Deck.IsOn && spotify.Keys == 2);

        spotify.Plays = false;
        stage.Run(5);
        Check("paused in Spotify itself: the radio follows", !stage.Deck.IsOn && stage.Deck.Holds == null && spotify.Keys == 2);
        spotify.Plays = true;
        stage.Run(3);
        Check("started in Spotify itself: also", stage.Deck.IsOn && stage.Deck.Holds == "Spotify.exe" && spotify.Keys == 2);

        stage.IsHeard = false;
        stage.Run(0.5);
        bool goesOn = spotify.Plays;
        stage.Run(3);
        Check("out of the ship: it fades, and then it is paused", goesOn && !spotify.Plays && stage.Deck.Holds == null && stage.Deck.IsOn);
        stage.IsHeard = true;
        stage.Run(3);
        Check("back in the ship: it goes on", spotify.Plays && stage.Deck.Holds == "Spotify.exe");
        stage.IsHeard = false;
        stage.Run(4);
        spotify.Plays = true;
        int keys = spotify.Keys;
        stage.Run(10);
        Check("what you start outside is yours, with its own loudness", spotify.Plays && spotify.Keys == keys && stage.Deck.Holds == null);
        spotify.Plays = false;
        stage.Run(3);
        stage.IsHeard = true;
        stage.Run(5);
        Check("and when you stopped it there, it stays stopped", !spotify.Plays && spotify.Keys == keys);

        stage.Deck.Play();
        stage.Run(2);
        stage.Deck.Stop();
        stage.Run(0.1);
        bool holdsStill = stage.Deck.Holds != null;
        stage.Run(3);
        Check("stop: quiet first, and only then its own loudness", holdsStill && !spotify.Plays && stage.Deck.Holds == null && !stage.Deck.IsOn && stage.Deck.IsDone);

        // Quick fingers.
        stage.Deck.Play();
        stage.Run(0.15);
        stage.Deck.Stop();
        stage.Run(8);
        Check("play and stop at once: it stops", !spotify.Plays && !stage.Deck.IsOn && stage.Deck.IsDone);
        stage.Deck.Play();
        stage.Run(3);
        stage.Deck.Stop();
        stage.Run(0.15);
        stage.Deck.Play();
        stage.Run(8);
        Check("stop and play at once: it plays", spotify.Plays && stage.Deck.IsOn);

        stage.IsChosen = false;
        stage.Run(3);
        Check("another place on the dial: it is stopped and let go", !spotify.Plays && stage.Deck.IsDone && stage.Deck.Holds == null);

        var edge = new FakePlayer { App = "MSEdge" };
        spotify = new FakePlayer { Plays = true };
        stage = new Stage(spotify, edge);
        stage.Deck.Play();
        stage.Run(2);
        Check("what plays already is taken over without a key", spotify.Keys == 0 && stage.Deck.Holds == "Spotify.exe");
        stage.Deck.Choose("MSEdge");
        bool both = false;
        for (int i = 0; i < 400; i++)
        {
            stage.Run(0.01);
            both |= spotify.Plays && edge.Plays;
        }
        Check("another program: never both at once", !both && !spotify.Plays && edge.Plays && stage.Deck.Holds == "MSEdge" && stage.Deck.IsOn);
        edge.IsThere = false;
        stage.Run(2);
        bool waits = stage.Deck.IsOn;
        edge.IsThere = true;
        stage.Run(2);
        Check("a browser between two videos is waited for", waits && stage.Deck.Sounds && !spotify.Plays);
        edge.IsThere = false;
        stage.Run(10);
        Check("when it is closed, Spotify doesn't start instead", !spotify.Plays && !stage.Deck.IsOn && stage.Deck.Holds == null && !stage.Deck.TakeNothing());

        stage = new Stage();
        stage.Deck.Play();
        stage.Run(0.1);
        Check("nothing there: it says so, once", stage.Deck.TakeNothing() && !stage.Deck.TakeNothing() && !stage.Deck.IsOn);
        stage.Players.Add(edge = new FakePlayer { App = "MSEdge", Plays = true });
        stage.Run(2);
        Check("and takes the first one that begins to play", stage.Deck.Sounds && edge.Keys == 0);

        var stubborn = new FakePlayer { Obeys = false };
        stage = new Stage(stubborn);
        stage.Deck.Play();
        stage.Run(20);
        Check("one that doesn't start is asked once", stubborn.Keys == 1 && stage.Deck.Trouble == PcTrouble.CantStart && !stage.Deck.IsOn && stage.Deck.IsDone);
        stubborn.Plays = true;
        stage.Run(2);
        Check("until you start it there", stage.Deck.Sounds && stage.Deck.Trouble == PcTrouble.None);
        stage.Deck.Stop();
        stage.Run(20);
        Check("one that doesn't stop is asked once, and gets its loudness back", stubborn.Keys == 2 && stage.Deck.Trouble == PcTrouble.CantStop
            && stage.Deck.Holds == null && !stage.Deck.IsOn && stage.Deck.IsDone);

        edge = new FakePlayer { App = "MSEdge" };
        stage = new Stage(edge);
        stage.Deck.Play();
        stage.Run(2);
        stage.Deck.Stop();
        stage.Run(2);
        stage.Deck.Prefer("Spotify.exe");
        stage.Run(5);
        bool isEdge = stage.Deck.Player.App == "MSEdge";
        stage.Players.Add(new FakePlayer { IsMute = true });
        stage.Run(1);
        bool isReady = PcPrograms.IsSpotify(stage.Deck.Player.App) && !stage.Deck.IsOn;
        stage.Deck.Play();
        stage.Run(3);
        Check("Spotify that you opened from the set is the next one", isEdge && isReady && stage.Players[1].Plays && !edge.Plays);

        var mute = new FakePlayer { IsMute = true, Lag = 4 };
        stage = new Stage(mute);
        stage.Deck.Play();
        stage.Run(12);
        Check("Spotify that hasn't played yet gets more time", mute.Plays && mute.Keys == 1 && stage.Deck.Sounds);
    }

    /// <summary>It is asked every frame, so it must not leave anything behind for the garbage collector.</summary>
    private static void Garbage()
    {
        var look = new PcLook
        {
            IsDone = true, All = new[] { One("MSEdge", false), new PcPlayer { App = "Chrome", Plays = true, Title = "a", Artist = "b" }, One("vlc.exe", true) },
        };
        var deck = new PcDeck();
        deck.Choose("Chrome");
        AppDomain.MonitoringIsEnabled = true;
        long before = 0;
        for (int i = 0; i < 300000; i++)
        {
            before = i == 1000 ? AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize : before;
            deck.Step(look, true, i % 50000 < 40000, i * 0.01f);
            PcPrograms.Beside(look.All, "Chrome");
            PcPrograms.Loudness(0.5f, 0.5f);
        }
        long made = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - before;
        Check("no garbage while it plays", made < 100000, made + " bytes in 299000 frames");
    }

    /// <summary>Every order of keys, answers, closing and opening. In the end it has to be as the last wish was.</summary>
    private static void AnyOrder()
    {
        string wrong = "";
        for (int seed = 0; seed < 3000 && wrong == ""; seed++)
        {
            var random = new Random(seed);
            var spotify = new FakePlayer { Plays = random.Next(2) == 0, Lag = random.NextDouble() * 1.5 };
            var edge = new FakePlayer { App = "MSEdge", Plays = random.Next(2) == 0, Lag = random.NextDouble() * 1.5 };
            var stage = new Stage(spotify, edge);
            PcDeck deck = stage.Deck;
            deck.Play();
            for (int i = random.Next(1, 14); i > 0; i--)
            {
                FakePlayer any = random.Next(2) == 0 ? spotify : edge;
                switch (random.Next(11))
                {
                    case 0: deck.Play(); break;
                    case 1: deck.Stop(); break;
                    case 2: deck.Skip(random.Next(2) == 0 ? PcKey.Next : PcKey.Back); break;
                    case 3: deck.Choose(any.App); break;
                    case 4: stage.IsHeard = !stage.IsHeard; break;
                    case 5: any.Plays = !any.Plays; break;
                    case 6: any.IsThere = !any.IsThere; break;
                    case 7: stage.IsSeen = !stage.IsSeen; break;
                    case 8: any.Obeys = random.Next(4) != 0; break;
                    default: break;
                }
                stage.Run(random.NextDouble() * (random.Next(3) == 0 ? 6 : 0.8));
            }
            // From here on nobody does anything any more, and everything works.
            stage.IsSeen = spotify.IsThere = edge.IsThere = spotify.Obeys = edge.Obeys = true;
            stage.Run(12);
            int keys = spotify.Keys + edge.Keys;
            stage.Run(20);
            string Now() => $"seed {seed}: on {deck.IsOn}, heard {stage.IsHeard}, holds {deck.Holds}, spotify {spotify.Plays}, edge {edge.Plays}, {deck.Trouble}";
            wrong = spotify.Keys + edge.Keys != keys ? "it never comes to rest, " + Now() : "";
            bool plays = (deck.Player?.App == "MSEdge" ? edge : spotify).Plays;
            wrong = wrong != "" ? wrong : stage.IsHeard && deck.IsOn != plays && deck.Trouble != PcTrouble.CantStop ? "the key is wrong, " + Now() : "";
            wrong = wrong != "" ? wrong : (deck.Holds != null) != (stage.IsHeard && plays && deck.IsOn) ? "the loudness is wrong, " + Now() : "";
            deck.Stop();
            stage.Run(8);
            FakePlayer last = deck.Player.App == "MSEdge" ? edge : spotify;
            wrong = wrong != "" ? wrong : stage.IsHeard && last.Plays ? "stop doesn't stop, " + Now() : "";
            stage.IsHeard = true;
            deck.Play();
            stage.Run(8);
            wrong = wrong != "" ? wrong : !last.Plays || deck.Holds == null || !deck.Sounds ? "play doesn't play, " + Now() : "";
            stage.IsChosen = false;
            stage.Run(8);
            wrong = wrong != "" ? wrong : last.Plays || !deck.IsDone || deck.Holds != null ? "it doesn't let go, " + Now() : "";
        }
        Check("in any order it ends as you wanted", wrong == "", wrong);
    }

    // ---------- Words and messages ----------

    private static void Words()
    {
        var stage = new Stage();
        PcLook none = new() { IsDone = true }, refused = new() { IsDone = true, IsRefused = true };
        DateTime now = new(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
        string Say(PcLook look, bool opens = false, bool isSilent = false) => PcMusic.TitleOf(look, stage.Deck) + " / " + PcMusic.StateOf(look, stage.Deck, opens, isSilent, now);
        Check("words while it looks", Say(PcLook.Nothing) == "Music on this PC / One moment.", Say(PcLook.Nothing));
        Check("words when there is nothing", Say(none) == "Nothing plays yet / Start Spotify or a browser first.", Say(none));
        Check("words while Spotify opens", Say(none, opens: true) == "Nothing plays yet / Spotify opens. One moment.", Say(none, true));
        Check("words when Windows refuses", Say(refused) == "Music on this PC / Windows doesn't let the radio in.", Say(refused));

        var one = new PcPlayer { App = "Spotify.exe", Plays = true, Title = "A\nSong", Artist = "Somebody", Length = 200, At = 60, SaidAt = now.AddSeconds(-5).ToFileTimeUtc() };
        var look = new PcLook { IsDone = true, All = new[] { one } };
        stage.Deck.Play();
        stage.Deck.Step(look, true, true, 1f);
        Check("title, time and artist", Say(look) == "A Song / 1:05 of 3:20  Somebody", Say(look));
        one.Plays = false;
        Check("words while the knob is at silent", Say(look, isSilent: true) == "A Song / Turn the left knob up.", Say(look, isSilent: true));
        one.Plays = true;
        one.Length = 0;
        Check("a stream has no time", Say(look) == "A Song / Somebody", Say(look));
        one.Title = one.Artist = "";
        Check("a program that says nothing", Say(look) == "Spotify / Plays.", Say(look));
        one.Length = 100;
        one.At = 90;
        one.SaidAt = now.AddHours(-3).ToFileTimeUtc();
        Check("the time stays within the song", one.Into(now) == 100 && new PcPlayer { Length = 10, At = -5 }.Into(now) == 0);
    }

    private static void Messages()
    {
        var note = new RadioNote { What = RadioNote.Says.Own, Ship = 0xABCDEF123456, Start = 123456789012, Which = 1 };
        Check("the note about your own music arrives", RadioNote.Unpack((byte)note.What, note.PackShip(), note.PackRest(), out RadioNote back) && back.Equals(note));
        Check("what only travels as a text isn't taken as a note", !RadioNote.Unpack((byte)RadioNote.Says.Source, note.PackShip(), note.PackRest(), out _));
        Check("older versions know neither", (byte)RadioNote.Says.Own == 5 && (byte)RadioNote.Says.NotHere == 4);

        var tune = new RadioTune { Ship = 0xABCDEF123456, Start = 123456789012, Source = 7, Text = "dQw4w9|K\u00e4se \u97f3\u697d {\"a\":1}\n" };
        string mail = tune.Pack();
        Check("what a source plays arrives", RadioTune.Unpack(mail, out RadioTune got) && got.Equals(tune) && mail.All(one => one is >= ' ' and <= '~'), mail);
        string[] nonsense = { "", "|", "1|7|0|0|", "2" + mail.Substring(1), mail + "|", mail.Replace("|7|", "|256|"), mail.Replace("|7|", "|-7|"),
            mail.Replace("abcdef123456", "fffffffffffffff"), mail.Replace("abcdef123456", "0"), "1|7|1|1|%%%", mail.Substring(0, mail.Length / 3) };
        Check("nonsense from another game is ignored", nonsense.All(one => !RadioTune.Unpack(one, out _)), string.Join(" ", nonsense.Where(one => RadioTune.Unpack(one, out _))));
        tune.Text = new string('x', RadioTune.LongestText + 1);
        Check("and what is too long", !RadioTune.Unpack(tune.Pack(), out _));
        tune.Text = new string('\u97f3', RadioTune.LongestText);
        Check("the longest text fits into a mail", tune.Pack().Length < PeerMail.LongestText && RadioTune.Unpack(tune.Pack(), out _), tune.Pack().Length.ToString());
        var older = new RadioNote { What = RadioNote.Says.Off, Ship = 1, Start = 5 };
        Check("the text wins over the note that went before it", new RadioNote { What = RadioNote.Says.Source, Ship = 1, Start = 5, Which = 7 }.IsNewerThan(older)
            && !older.IsNewerThan(new RadioNote { What = RadioNote.Says.Source, Ship = 1, Start = 5, Which = 7 }));
    }

    private sealed class FakeSource : RadioSource
    {
        public byte Id = 200;
        public bool Throws, FadesOut;
        public int Ends;
        public RadioHeard Last;

        public override byte Number => Id;
        public override string Name => "Test";
        public override bool IsForAll => true;
        public override bool Sounds => Last.IsHeard || FadesOut;
        public override string Title => Throws ? throw new InvalidOperationException() : "Title";
        public override string State => "State";

        public override void Play()
        {
        }

        public override void Next()
        {
        }

        public override void Back()
        {
        }

        public override void Quit() => Ends++;

        public override void Tick(in RadioHeard heard)
        {
            Last = heard;
            if (Throws)
            {
                throw new InvalidOperationException();
            }
        }
    }

    private static void Sources()
    {
        RadioSource[] all = RadioSources.All;
        Plugin.Log ??= new ManualLogSource("HundoBuddy");
        try
        {
            Check("every source has a number of its own", all.Select(one => one.Number).Distinct().Count() == all.Length && all.All(one => one.Number != 0));
            Check("it is the first place on the dial", all[0] is PcMusic && all[0].Name == "Music on this PC" && !all[0].IsForAll);
            FakeSource good = new(), bad = new() { Id = 201, Throws = true };
            RadioSources.All = new RadioSource[] { bad, good };
            var heard = new RadioHeard { Now = 5f, IsChosen = true, IsHeard = true, Loud = 0.5f, Tune = "a", Into = 3 };
            bool sounds = RadioSources.Tick(good, heard);
            Check("only the chosen one hears about it", sounds && good.Last.Tune == "a" && !bad.Last.IsChosen && bad.Last.Tune == null && bad.Last.Now == 5f);
            var fading = new FakeSource { Id = 202, FadesOut = true };
            RadioSources.All = new RadioSource[] { fading, bad, good };
            Check("one that still fades out doesn't hold down the game's own music", !RadioSources.Tick(null, new RadioHeard { Now = 5f }));
            string title = RadioSources.Ask(bad, one => one.Title, "otherwise");
            for (int i = 0; i < 10; i++)
            {
                RadioSources.Tick(good, heard);
            }
            Check("one that fails is taken off the dial, the others stay", title == "otherwise" && bad.Ends == 1 && !RadioSources.Has(bad) && RadioSources.Has(good)
                && RadioSources.Of(200) == good && RadioSources.Of(201) == null && RadioSources.Of(-1) == null);

            AppDomain.MonitoringIsEnabled = true;
            long before = 0;
            for (int i = 0; i < 30000; i++)
            {
                before = i == 1000 ? AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize : before;
                RadioSources.Of(200);
                RadioSources.Offers(good);
            }
            long made = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - before;
            Check("looking for the one that plays makes no garbage", made < 100000, made + " bytes in 29000 frames");

            RadioSources.TurnedOff();
            RadioSources.Quit();
            Check("when the radio itself has failed too often, each of them ends, once", good.Ends == 1 && RadioSources.All.Length == 0 && RadioSources.Of(200) == null);
            var parts = (Feature[])typeof(Playtime).GetField("Parts", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            var off = (Action)typeof(Feature).GetField("_turnedOff", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(parts.Single(one =>
                (string)typeof(Feature).GetField("_name", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(one) == "ShipRadio"));
            Check("and it is told so", off?.Method.Name == nameof(RadioSources.TurnedOff) && off.Method.DeclaringType == typeof(RadioSources));
        }
        finally
        {
            RadioSources.All = all;
        }
    }
}
