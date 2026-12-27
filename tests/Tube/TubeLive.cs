using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using HundoBuddy;
using HundoBuddy.Tube;

namespace HundoBuddyTests;

/// <summary>
/// The real thing: YouTube's own player in a real window, always silent, steered by the same code as in the game. It needs
/// the internet, so it isn't among the tests. Best started on a desktop of its own, where its windows bother nobody.
///
///     HundoBuddyTests tube-live [log] [folder] [seconds] [step]...
///
/// The folder is the browser's own one. A step is a second, a colon, who (a or b) and what, such as "0:a choose
/// https://youtu.be/..." "12:b join" "30:b held 20" "50:a next" "55:a shot c:\x.png". There is one browser for both, with
/// a window each. The two share a clock, and one radio with its real messages (MadeUpRadio). "0:a line 0.1 1.5" lets each
/// message take between 0.1 and 1.5 s, so they overtake each other. "key" is the key for Play and Stop.
/// </summary>
internal static class TubeLive
{
    private sealed class Someone
    {
        public string Name;
        public TubeSet Set;
        public bool IsAboard = true, HasAgreed = true;
        public MadeUpRadio.Game Radio;
        public HeldLine Line;
        public ITubeWindow Window;
        public string Said = "";
        public float Loud = 0.3f;
    }

    /// <summary>The line to the page, which can be held up as by an advert: the video stands still, but YouTube says that it plays.</summary>
    private sealed class HeldLine : ITubeLine
    {
        private readonly TubePage _page = new(TubePage.Own());
        private double _until = double.NegativeInfinity;

        public string Address => _page.Address;
        public bool IsConnected => _page.IsConnected;

        public void Hold(double seconds)
        {
            _until = TubeClock.Now + seconds;
            _page.Say(TubeWords.Pause);
        }

        public void Pause() => _page.Say(TubeWords.Pause);

        /// <summary>Hangs up on the page, as the game does when the page hasn't read anything for long. The page calls again.</summary>
        public void Cut()
        {
            const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;
            lock (typeof(TubePage).GetField("_gate", Inside).GetValue(_page))
            {
                typeof(TubePage).GetMethod("Hang", Inside).Invoke(_page, null);
            }
        }

        public bool Say(string words)
        {
            Log("   to the page: " + words.Replace('\t', ' '), !words.StartsWith("vol"));
            return _page.Say(words);
        }

        public bool Hear(out string words, out double at)
        {
            if (_until > 0 && TubeClock.Now > _until)
            {
                _until = double.NegativeInfinity;
                _page.Say(TubeWords.Play);
            }
            bool isNew = _page.Hear(out words, out at);
            if (isNew && _until > 0 && words.StartsWith("now\t"))
            {
                string[] w = words.Split('\t');
                w[2] = w[2] == "2" ? "1" : w[2];
                words = string.Join("\t", w);
            }
            if (isNew && !words.StartsWith("now\t") && !words.StartsWith("wait\t"))
            {
                Log("   from the page: " + (words.Length > 150 ? words.Substring(0, 150) : words).Replace('\t', ' '));
            }
            return isNew;
        }

        public void Dispose() => _page.Dispose();
    }

    /// <summary>A second window in the browser that is open already, so that there is only one browser.</summary>
    private sealed class SecondWindow : ITubeWindow
    {
        public SecondWindow(string address, string folder)
        {
            string exe = TubeRules.BrowserIn(File.Exists, Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetEnvironmentVariable("ProgramFiles"));
            Process.Start(new ProcessStartInfo(exe, TubeRules.Arguments(address, folder, 854, 480, true)) { UseShellExecute = false });
        }

        public TubeWindowIs Is => TubeWindowIs.Open;
        public int PictureEvery { set { } }

        public void PageSize(int width, int height)
        {
        }

        public bool TakePicture(TubePictureUse use) => false;

        public void Dispose()
        {
        }
    }

    [DllImport("user32")]
    private static extern bool PostMessageW(IntPtr window, uint message, IntPtr a, IntPtr b);

    private static readonly double Began = TubeClock.Now;
    private static readonly MadeUpRadio Radio = new(() => TubeClock.Now, 7) { Fastest = 0.03, Slowest = 0.09 };
    private static StreamWriter _log;
    private static MediaSessions _sessions;

    private static void Log(string what, bool isWorthIt = true)
    {
        if (isWorthIt)
        {
            _log.WriteLine((TubeClock.Now - Began).ToString("00.00 ", CultureInfo.InvariantCulture) + what);
            _log.Flush();
        }
    }

    public static void Run(string[] args)
    {
        using (_log = new StreamWriter(args[0], false))
        {
            try
            {
                Go(args[1], double.Parse(args[2], CultureInfo.InvariantCulture), args.Skip(3).ToList());
            }
            catch (Exception e)
            {
                Log("FAILED " + e);
            }
            Log("end");
        }
    }

    private static void Go(string folder, double seconds, List<string> steps)
    {
        TubeBrowser.Mute = true;
        TubeBrowser.TestArguments = Environment.GetEnvironmentVariable("TUBE_ARGS") ?? "";
        var all = new Dictionary<string, Someone>();
        foreach (string name in new[] { "a", "b" })
        {
            var one = new Someone { Name = name, Radio = Radio.Add(name) };
            one.Radio.IsHere = name == "a";
            all[name] = one;
            TubePlayer player = null;
            int which = 0;
            player = new TubePlayer(folder, () => one.Line = new HeldLine(), address => one.Window = name == "a"
                ? new TubeBrowser(address, TubeRules.Profile(folder, which++)) : new SecondWindow(address, TubeRules.Profile(folder, 0)), () => TubeClock.Now);
            one.Set = new TubeSet(player, new TubeSongs(Path.Combine(folder, "songs-" + name)), () => one.HasAgreed, tune =>
            {
                Radio.Share(one.Radio, tune);
                Log($"{name} says to all: {tune}");
            });
        }
        double nextLine = 0;
        while (TubeClock.Now - Began < seconds)
        {
            Thread.Sleep(11);
            double now = TubeClock.Now;
            while (steps.Count > 0 && now - Began >= double.Parse(steps[0].Substring(0, steps[0].IndexOf(':')), CultureInfo.InvariantCulture))
            {
                string[] step = steps[0].Substring(steps[0].IndexOf(':') + 1).Split(' ');
                steps.RemoveAt(0);
                Log("> " + string.Join(" ", step));
                Do(all[step[0]], step);
            }
            Radio.Tick();
            foreach (Someone one in all.Values.Where(one => one.Radio.IsHere))
            {
                one.Set.Tick(Radio.Heard(one.Radio, one.IsAboard, one.Loud));
                string friend = one.Radio.Set is { Mine: false } set ? Radio.All.First(other => other.Id == set.From).Name : null;
                string says = $"{one.Name} {one.Set.Player.State} \"{one.Set.Title}\"{(one.Set.Asks ? " ASKS " + string.Join(" / ", one.Set.Question(friend)) : "")}";
                if (says != one.Said)
                {
                    Log(one.Said = says);
                }
            }
            if (now >= nextLine)
            {
                nextLine = now + 1;
                Someone a = all["a"], b = all["b"];
                string Of(Someone one) => one.Radio.Tune == null ? "-" : $"[{one.Set.Line}] late {one.Set.Into - one.Set.Player.Into:0.000} moves {one.Set.Step.Moves}";
                bool both = b.Radio.IsHere && a.Set.Player.Runs && b.Set.Player.Runs;
                Log($"a {Of(a)}   b {Of(b)}{(both ? $"   apart {a.Set.Player.Into - b.Set.Player.Into:0.000}" : "")}");
            }
        }
        if (all["a"].Window is TubeBrowser browser)
        {
            Log($"pictures {browser.Pictures}, {browser.PictureTime / Math.Max(1, browser.Pictures):0.0} ms each, slowest {browser.SlowestPicture:0.0}; {browser.Story}");
        }
        _sessions?.Close();
        foreach (Someone one in all.Values)
        {
            one.Set.Dispose();
        }
        Thread.Sleep(2500); // The game goes on, too, when only the window is closed.
    }

    private static void Do(Someone who, string[] step)
    {
        switch (step[1])
        {
            case "choose":
                who.Set.Paste(step[2]);
                break;
            case "join": Radio.Join(who.Radio); break;
            case "leave":
                Radio.Leave(who.Radio);
                who.Set.Reset();
                break;
            case "line":
                Radio.Fastest = double.Parse(step[2], CultureInfo.InvariantCulture);
                Radio.Slowest = double.Parse(step[3], CultureInfo.InvariantCulture);
                break;
            case "next": who.Set.Next(); break;
            case "back": who.Set.Back(); break;
            case "play": who.Set.Play(); break;
            case "listen": who.Set.Join(); break;
            case "key":
                if (Radio.PressKey(who.Radio))
                {
                    who.Set.Play();
                }
                break;
            case "held": who.Line.Hold(double.Parse(step[2], CultureInfo.InvariantCulture)); break;
            case "aboard": who.IsAboard = step[2] == "1"; break;
            case "agree":
                who.HasAgreed = step[2] == "1";
                who.Set.Answer(who.HasAgreed);
                break;
            case "loud": who.Loud = float.Parse(step[2], CultureInfo.InvariantCulture); break;
            case "pausebyhand": who.Line.Pause(); break;
            case "cut": who.Line.Cut(); break;
            case "pictures": who.Set.Player.PictureEvery = int.Parse(step[2]); break;
            case "closebyhand":
                // What the cross in the corner of the window does.
                var window = (IntPtr)typeof(TubeBrowser).GetField("_window", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(who.Window);
                PostMessageW(window, 0x112, new IntPtr(0xF060), IntPtr.Zero);
                break;
            case "minimize":
                PostMessageW((IntPtr)typeof(TubeBrowser).GetField("_window", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(who.Window), 0x112, new IntPtr(0xF020), IntPtr.Zero);
                break;
            case "maximize":
                PostMessageW((IntPtr)typeof(TubeBrowser).GetField("_window", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(who.Window), 0x112, new IntPtr(0xF030), IntPtr.Zero);
                break;
            case "sessions": // How many browsers Windows knows of that play something. Ours mustn't be one, or "Music on this PC" would find it.
                _sessions ??= new MediaSessions();
                Log("browsers that Windows would press Play for: " + _sessions.Now.All.Count(one => one.App.StartsWith("MSEdge") || one.App.StartsWith("Chrome"))
                    + (_sessions.Now.IsDone ? "" : " (it is still looking)"));
                break;
            case "shot":
                bool isThere = who.Set.Player.TakePicture((pixels, count, width, height) =>
                {
                    using var picture = new Bitmap(width, height, -width * 4, PixelFormat.Format32bppRgb, IntPtr.Add(pixels, (height - 1) * width * 4));
                    picture.Save(step[2]);
                });
                Log(isThere ? "picture taken" : "no new picture");
                break;
            default: Log("what?"); break;
        }
    }
}
