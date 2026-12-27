using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using HundoBuddy.Tube;

namespace HundoBuddyTests;

/// <summary>Two players at one radio: both press at the same moment, and what they press arrives late and in any order.</summary>
internal static class RadioLineTests
{
    private const double InStep = 0.65; // Seconds. Each may be 0.3 off, see TubeStep.
    private const int Many = 24; // 700 of them were tried once.
    private const string A = "aaaaaaaaaaa", B = "bbbbbbbbbbb", C = "ccccccccccc";

    public static void Run()
    {
        SameMoment();
        BothPress();
        Evenings();
    }

    private static void Check(string what, bool ok, string more = "") => Program.Check("radio line: " + what, ok, more);

    private static ShipRadio.Set Plays(long start, string text) =>
        new() { Note = new RadioNote { What = RadioNote.Says.Source, Ship = 1, Start = start, Which = 2 }, Text = text };

    private static void SameMoment()
    {
        ShipRadio.Set one = Plays(5000, "a"), other = Plays(5000, "b"), later = Plays(5001, "a");
        Check("two songs at the very same moment: every game takes the same one", one.CountsOver(other) != other.CountsOver(one));
        Check("the same one once more changes nothing", !one.CountsOver(one) && !one.CountsOver(Plays(5000, "a")));
        Check("the later one counts, whatever it is", later.CountsOver(other) && !other.CountsOver(later));
        var piece = new ShipRadio.Set { Note = new RadioNote { What = RadioNote.Says.Piece, Ship = 1, Start = 5000, Which = 3 } };
        Check("pieces of the game have no text, and that is no trouble", !piece.CountsOver(piece) && one.CountsOver(piece) && !piece.CountsOver(one));
    }

    private static void BothPress()
    {
        double now = 100;
        MadeUpRadio radio = null;
        MadeUpRadio.Game a = null, b = null;
        void Start(bool isOn)
        {
            radio = new MadeUpRadio(() => now, 1);
            a = radio.Add("a");
            b = radio.Add("b");
            if (isOn)
            {
                radio.Share(a, "song");
            }
            Wait(5);
        }
        void Wait(double seconds)
        {
            for (double end = now + seconds; now < end; now += 0.01)
            {
                radio.Tick();
            }
        }
        void Press(MadeUpRadio.Game who, string song)
        {
            if (radio.PressKey(who))
            {
                radio.Share(who, song);
            }
        }

        string wrong = "";
        for (double apart = 0; apart < 0.46; apart += 0.05)
        {
            Start(isOn: true);
            Press(a, "from a");
            Wait(apart);
            Press(b, "from b");
            Wait(3);
            wrong += a.IsOn || b.IsOn ? $"{apart:0.00} s apart: {a.Tune} {b.Tune}; " : "";
        }
        Check("both press Stop: it stops", wrong == "", wrong);
        wrong = "";
        for (double apart = 0; apart < 0.46; apart += 0.05)
        {
            Start(isOn: false);
            Press(a, "from a");
            Wait(apart);
            Press(b, "from b");
            Wait(3);
            wrong += !a.IsOn || a.Tune != b.Tune ? $"{apart:0.00} s apart: {a.Tune} {b.Tune}; " : "";
        }
        Check("both press Play: it plays, and the same for both", wrong == "", wrong);
        wrong = "";
        for (double apart = 0.02; apart < 0.46; apart += 0.05)
        {
            Start(isOn: true);
            radio.Share(a, "next");
            Wait(apart);
            Press(b, "from b");
            Wait(3);
            wrong += a.IsOn || b.IsOn ? $"{apart:0.00} s apart: {a.Tune} {b.Tune}; " : "";
        }
        Check("Stop while a friend's next song arrives stops it", wrong == "", wrong);
        Start(isOn: true);
        Press(a, "from a");
        Wait(1);
        Press(b, "from b");
        Wait(3);
        Check("a second later it is a press like any other", a.Tune == "from b" && b.Tune == "from b");
    }

    private sealed class Someone
    {
        public MadeUpRadio.Game Game;
        public TubeSet Set;
        public MadeUpTube Tube;
        public bool IsAboard = true;
    }

    /// <summary>
    /// Whole evenings at a set that plays YouTube, over a bad line: songs, Next, Play and Stop, also by both at once, going
    /// outside, leaving and coming back. There are adverts, the line to a page breaks, and somebody closes the window. A while
    /// after the last press both have to hear the same second of the same song.
    /// </summary>
    private static void Evenings()
    {
        string wrong = "";
        double worst = 0;
        int plays = 0, presses = 0;
        for (int seed = 0; seed < Many; seed++)
        {
            var random = new Random(seed);
            var world = new MadeUpTube.World();
            foreach (string id in new[] { A, B, C })
            {
                world.Videos[id] = new MadeUpTube.Video { Length = 40 + random.Next(300), Title = id };
            }
            world.Videos[C].Error = seed % 5 == 0 ? 150 : 0;
            var radio = new MadeUpRadio(() => world.Now, seed) { Fastest = 0.02, Slowest = seed % 3 == 0 ? 2 : 0.4 };
            var all = new List<Someone>();
            foreach (string name in new[] { "a", "b" })
            {
                var one = new Someone { Game = radio.Add(name, name == "b" ? random.NextDouble() * 0.1 - 0.05 : 0) };
                var player = new TubePlayer(@"C:\nowhere", () => one.Tube = new MadeUpTube(world), _ => one.Tube, () => world.Now);
                TubeSong[] songs = new[] { A, B, C }.Select(id => new TubeSong { Link = new TubeLink { Video = id }, Name = id }).ToArray();
                one.Set = new TubeSet(player, new TubeSongs(null, songs), () => true, tune => radio.Share(one.Game, tune), () => world.Now);
                all.Add(one);
            }
            void Run(double seconds)
            {
                for (double end = world.Now + seconds; world.Now < end;)
                {
                    world.Now += 1 / 45.0;
                    radio.Tick();
                    foreach (Someone one in all.Where(one => one.Game.IsHere))
                    {
                        one.Tube?.Tick();
                        one.Set.Tick(radio.Heard(one.Game, one.IsAboard));
                    }
                }
            }
            void Press(Someone who)
            {
                presses++;
                switch (random.Next(12))
                {
                    case 0:
                    case 1:
                    case 2:
                        who.Set.Paste("https://youtu.be/" + new[] { A, B, C }[random.Next(3)]);
                        break;
                    case 3:
                    case 4:
                        who.Set.Next();
                        break;
                    case 5:
                    case 6:
                        if (radio.PressKey(who.Game))
                        {
                            who.Set.Play();
                        }
                        break;
                    case 7:
                        who.IsAboard = !who.IsAboard;
                        break;
                    case 8:
                        who.Tube?.Cut(random.NextDouble() * 3);
                        break;
                    case 9 when who.Tube != null:
                        who.Tube.StandsUntil = world.Now + random.NextDouble() * 20; // An advert.
                        break;
                    case 10 when who.Tube != null && who.Set.Player.IsOpen:
                        who.Tube.Is = TubeWindowIs.ClosedByHand;
                        break;
                    default:
                        if (all.All(one => one.Game.IsHere))
                        {
                            radio.Leave(who.Game);
                            who.Set.Reset();
                        }
                        else
                        {
                            radio.Join(all.First(one => !one.Game.IsHere).Game);
                        }
                        break;
                }
            }
            for (int i = 0; i < 25; i++)
            {
                Run(random.Next(3) == 0 ? random.NextDouble() * 12 : random.NextDouble());
                foreach (Someone one in all.Where(one => one.Game.IsHere && random.Next(3) > 0).ToArray())
                {
                    if (one.Game.IsHere)
                    {
                        Press(one);
                        Run(random.NextDouble() * 0.3);
                    }
                }
            }
            foreach (Someone one in all)
            {
                one.IsAboard = true;
                if (!one.Game.IsHere)
                {
                    Run(3);
                    radio.Join(one.Game);
                }
            }
            Run(4);
            foreach (Someone one in all)
            {
                one.Set.Join(); // "Open YouTube again", for whoever has closed it.
            }
            Run(24);
            Someone a = all[0], b = all[1];
            double Apart() => a.Tube?.Plays == true && b.Tube?.Plays == true && a.Tube.Id == b.Tube.Id ? Math.Abs(a.Tube.Into - b.Tube.Into) : 999;
            // Not in the few seconds in which one song ends, the next begins and whoever heard of it late catches up.
            for (int i = 0; i < 20 && a.Game.IsOn && Apart() > InStep; i++)
            {
                Run(1);
            }
            bool isSame = a.Game.IsOn == b.Game.IsOn && a.Game.Tune == b.Game.Tune;
            if (!isSame)
            {
                wrong += $"{seed}: \"{a.Game.Tune}\" and \"{b.Game.Tune}\"; ";
            }
            else if (a.Game.IsOn && world.Videos.Values.Any(video => video.Error == 0))
            {
                plays++;
                double apart = Apart();
                worst = Math.Max(worst, apart);
                wrong += apart > InStep ? $"{seed}: {apart:0.00} s apart, \"{a.Set.Line}\" and \"{b.Set.Line}\"; " : "";
            }
            else if (all.Any(one => one.Set.Sounds || one.Set.Player.State == TubeState.Playing))
            {
                wrong += $"{seed}: it is off and somebody still hears it; ";
            }
        }
        Check($"{Many} evenings over a bad line, {plays} of them end with music: always the same for both", wrong == "" && plays > 15, $"{presses} presses, worst {worst:0.00} s. {wrong}");
    }
}
