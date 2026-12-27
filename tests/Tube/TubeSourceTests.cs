using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using HundoBuddy;
using HundoBuddy.Tube;

namespace HundoBuddyTests;

/// <summary>YouTube as one of the radio's places: its lines, its question, what it says to whoever isn't at the set, and the dial.</summary>
internal static class TubeSourceTests
{
    private const string Song = "GluZA66XSFM", Other = "dQw4w9WgXcQ";
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "HundoBuddyDialTest" + Guid.NewGuid().ToString("N"));

    /// <summary>One player with a radio, and the rest of the game as far as YouTube knows of it.</summary>
    private sealed class Ship
    {
        public readonly MadeUpTube.World World = new();
        public readonly List<string> Said = new(), Logged = new();
        public readonly TubeSource Source;
        public readonly TubeSet Set;
        public MadeUpTube Tube;
        public int Windows, Shares;
        public bool HasAgreed = true, HasScreens = true, CanBeSeen = true, IsAtSet = true, IsChosen = true, IsAboard = true, IsNearHull, IsMine = true;
        public string Tune, Friend;
        public double Start;
        public TubeWindowIs WindowIs = TubeWindowIs.Open;

        public Ship(TubeSongs songs = null)
        {
            foreach (string id in new[] { Song, Other })
            {
                World.Videos[id] = new MadeUpTube.Video { Length = 200, Title = "Title of " + id };
            }
            var player = new TubePlayer(@"C:\nowhere", () => Tube = new MadeUpTube(World) { Is = WindowIs }, _ =>
            {
                Windows++;
                return Tube;
            }, () => World.Now);
            Set = new TubeSet(player, songs ?? new TubeSongs(Folder), () => HasAgreed, Share, () => World.Now);
            Source = new TubeSource(Set)
            {
                HasScreens = () => HasScreens, CanBeSeen = () => CanBeSeen, IsAtSet = () => IsAtSet, Friend = () => Friend, Agree = isYes => HasAgreed = isYes, Show = _ => { },
                Nearest = (out bool looks) =>
                {
                    looks = true;
                    return 2f;
                },
                Tell = (message, logged) =>
                {
                    Said.Add(message);
                    Logged.Add(logged);
                },
            };
        }

        private void Share(string tune)
        {
            Shares++;
            Tune = tune;
            Start = World.Now + MadeUpEvening.RadiosLead;
            IsMine = true;
            Friend = null;
        }

        public void FriendPlays(string video, string name)
        {
            Tune = new TubeTune { Video = video, Mark = World.Chance.Next(1, 1000) }.Pack();
            Start = World.Now + MadeUpEvening.RadiosLead;
            IsMine = false;
            Friend = name;
        }

        public void Run(double seconds)
        {
            for (double end = World.Now + seconds; World.Now < end;)
            {
                World.Now += 1 / 72.0;
                Tube?.Tick();
                Source.Tick(new RadioHeard
                {
                    Now = (float)World.Now, IsChosen = IsChosen, IsHeard = IsChosen && Tune != null && (IsAboard || IsNearHull), IsAboard = IsAboard,
                    Loud = 0.8f, Knob = 0.5f, Tune = IsChosen ? Tune : null,
                    Into = World.Now - Start, IsYours = IsMine,
                });
            }
        }

        public string[] Lines => Enumerable.Range(0, Source.Rows).Select(row => Source.RowAt(row).Text).ToArray();

        public void Press(string line) => Source.RowAt(Array.IndexOf(Lines, line)).Pressed();

        public string Lit => string.Join(", ", Enumerable.Range(0, Source.Rows).Select(Source.RowAt).Where(row => row.IsChosen).Select(row => row.Text));
    }

    public static void Run()
    {
        try
        {
            List();
            Question();
            Trouble();
            Screens();
            Dial();
        }
        finally
        {
            Thread.Sleep(200); // The last one may still be reading its file.
            Directory.Delete(Folder, true);
        }
    }

    private static void Check(string what, bool ok, string more = "") => Program.Check("youtube on the dial: " + what, ok, more);

    private static void List()
    {
        var ship = new Ship();
        ship.Source.Open();
        ship.Run(3);
        Check("choosing it only shows its list", ship.Shares == 0 && ship.Windows == 0 && ship.Source.State == TubeSource.Idle && ship.Source.Title == "YouTube"
            && ship.Source.Question == null && !ship.Source.Sounds, ship.Source.State);
        string[] lines = ship.Lines;
        Check("a line for a link, and then the fifteen songs: four whole pages", lines.Length == 16 && lines[0] == TubeSource.PasteKey && lines[1] == "Jellyfish and lofi"
            && lines.Distinct().Count() == 16 && lines.All(line => line.Length is > 0 and <= 26), string.Join(", ", lines));
        Check("nothing beyond its ends", ship.Source.RowAt(-1) == null && ship.Source.RowAt(16) == null);
        ship.Source.Play();
        ship.Run(8);
        Check("Play begins with the first, and it says what and how far", ship.Shares == 1 && ship.Tube.Id == Song && ship.Source.Sounds && ship.Source.Title == "Title of " + Song
            && System.Text.RegularExpressions.Regex.IsMatch(ship.Source.State, "^0:0[4-9] of 3:20$") && ship.Lit == "Jellyfish and lofi", ship.Source.State + " " + ship.Lit);
        Check("the knob and the way to the set are both in its loudness", ship.Tube.Volume == 40, ship.Tube.Volume.ToString());
        ship.Press("Deep water ambient");
        ship.Run(0.1);
        Check("a line plays its song, and is lit", ship.Shares == 2 && ship.Lit == "Deep water ambient", ship.Lit);
        ship.World.Lists["PLeOgNl_bi7EXJXweUNXnRBhAjBdgWqsWR"] = new[] { Other, Song };
        ship.Press("Green Onions album");
        ship.Run(4);
        Check("of a playlist its own line is lit, also when one of its videos has one", ship.Tune.StartsWith(Other) && ship.Lit == "Green Onions album");
        ship.Source.Next();
        ship.Run(4);
        Check("Next is the next one in it", ship.Tune.StartsWith(Song) && ship.Lit == "Green Onions album", ship.Tune + " " + ship.Lit);
        ship.Tune = null;
        ship.Run(3);
        Check("after Stop it is silent, and there is something to choose from", !ship.Source.Sounds && ship.Source.State == TubeSource.Idle && ship.Lit == "" && ship.Tube.State != 1);
        ship.Source.Play();
        ship.Run(3);
        Check("and Play goes on with that one", ship.Tune.StartsWith(Song) && ship.Lit == "Green Onions album", ship.Tune);
        ship.Tune = null;
        ship.World.Lists["PLhRCbIq7GN_v7bIWNMRs-tAymIUUj2MyR"] = new[] { Other };
        ship.Tube.ListIn = 2;
        ship.Press("Timecop1983 Night Drive");
        ship.Run(0.5);
        bool isAboutTo = ship.Source.IsAboutTo;
        ship.Source.Play();
        ship.Run(4);
        Check("pressing Play while a playlist is still being read doesn't go back to the last song", isAboutTo && ship.Tune?.StartsWith(Other) == true && ship.Lit == "Timecop1983 Night Drive", ship.Tune);
        ship.IsChosen = false;
        ship.Run(3);
        Check("somewhere else on the dial it is silent at once", !ship.Source.Sounds && ship.Tube.State != 1 && !ship.Source.IsAboutTo);
        var songs = new TubeSongs("<|>");
        songs.ReadNow();
        Check("a file that can't be read is said, and the rest of the list is there", new Ship(songs).Source.State == "Your file of songs can't be read" && new Ship(songs).Lines.Length == 16);
        ship.Source.Reset();
        ship.Run(0.1);
        Check("the end of the session closes its window", ship.Tube.IsClosed && ship.Source.Title == "YouTube");
    }

    private static void Question()
    {
        var ship = new Ship { HasAgreed = false, IsAtSet = false };
        ship.FriendPlays(Other, "Ann");
        ship.Run(2);
        Check("a friend plays something: it asks, with their name, and opens nothing", ship.Source.Question?[0].StartsWith("Ann ") == true && ship.Windows == 0 && ship.Said.Count == 0);
        ship.Run(60);
        Check("somebody who isn't at the set is told once, and the log has no name", ship.Said.Count == 1 && ship.Said[0].StartsWith("Ann plays YouTube") && !ship.Logged[0].Contains("Ann"),
            string.Join(" | ", ship.Said));
        ship.IsAtSet = true;
        ship.Source.Answer(false);
        ship.Run(1);
        string[] lines = ship.Lines;
        Check("after No it is quiet, and one more line is there to change your mind", ship.Source.Question == null && !ship.HasAgreed && ship.Windows == 0 && lines.Length == 17
            && lines[0] == "Listen too" && lines[1] == TubeSource.PasteKey && ship.Source.State == "You said No to YouTube", lines[0] + " " + ship.Source.State);
        ship.Press("Listen too");
        ship.Run(0.5);
        Check("then it asks again", ship.Source.Question != null && ship.Lines.Length == 16);
        ship.Source.Answer(true);
        ship.Run(8);
        Check("OK is kept, and you are in the middle of it, without a word to the others", ship.HasAgreed && ship.Source.Sounds && ship.Tube.Into > 60 && ship.Shares == 0
            && ship.Source.Question == null, ship.Tube?.Into.ToString("0.0"));
        ship.HasAgreed = false;
        ship.Run(0.1);
        Check("taken back in the settings, the window is gone at once", ship.Tube.IsClosed && ship.Source.Question != null);

        ship = new Ship { HasAgreed = false };
        ship.Press("Kavinsky Nightcall");
        ship.Run(30);
        Check("a song of yours waits for the answer, however long you read", ship.Source.IsAboutTo && ship.Source.Question?[0] == "Play YouTube on this radio?" && ship.Shares == 0 && ship.Said.Count == 0);
        ship.Source.Answer(true);
        ship.Run(1);
        Check("and then it plays", ship.Shares == 1 && ship.Tune.StartsWith("MV_3Dpw-BRY") && !ship.Source.IsAboutTo);
        ship = new Ship { HasAgreed = false };
        ship.Source.Play();
        ship.Source.Answer(false);
        ship.Run(5);
        Check("or not", ship.Shares == 0 && !ship.Source.IsAboutTo && ship.Windows == 0 && ship.Source.State.Contains("Play") && ship.Lines.Length == 16);

        ship = new Ship { HasAgreed = false, IsAtSet = false };
        ship.FriendPlays(Other, null);
        ship.Run(5);
        Check("also when the friend has gone since", ship.Source.Question[0].StartsWith("A friend ") && ship.Said.Single().StartsWith("A friend plays"));
        ship.Source.Reset();
        ship.FriendPlays(Song, "Ann");
        ship.Run(5);
        Check("another evening tells it again", ship.Said.Count == 2);
    }

    private static void Trouble()
    {
        var ship = new Ship { IsAtSet = false };
        ship.FriendPlays(Other, "Ann");
        ship.Run(8);
        Check("while all is well it says nothing", ship.Said.Count == 0 && ship.Source.Sounds);
        ship.Tube.StandsUntil = ship.World.Now + 30; // An advert.
        ship.Run(20);
        Check("an advert is heard as well, so the game's own music stays down", ship.Set.Player.State == TubeState.Waiting && ship.Source.Sounds);
        ship.Tube.StandsUntil = ship.World.Now + 200;
        ship.Run(80);
        Check("but when nothing comes for long, it comes back", ship.Set.Player.State == TubeState.Waiting && !ship.Source.Sounds && ship.Said.Count == 0, ship.Source.State);
        ship.Tube.StandsUntil = 0;
        ship.Run(5);
        ship.Tube.Is = TubeWindowIs.ClosedByHand;
        ship.Run(20);
        Check("a window that was closed is explained once, with the line that opens it", ship.Said.Count == 1 && ship.Said[0].Contains("You closed YouTube's window. Press \"" + ship.Lines[0] + "\""),
            string.Join(" | ", ship.Said));
        ship.Press(ship.Lines[0]);
        ship.Run(8);
        Check("which it does", ship.Windows == 2 && ship.Source.Sounds && ship.Said.Count == 1 && ship.Lines[0] == TubeSource.PasteKey);
        ship.World.Videos[Song] = new MadeUpTube.Video { Error = 150, Title = "Not here" };
        ship.FriendPlays(Song, "Ann");
        ship.Run(20);
        Check("what is wrong with one video is only said on the set", ship.Said.Count == 1 && ship.Source.State == "Its owner allows it only on YouTube", ship.Source.State);
        ship = new Ship { WindowIs = TubeWindowIs.NoBrowser };
        ship.FriendPlays(Other, "Ann");
        ship.Run(10);
        Check("without a browser it says what is missing", ship.Said.Count == 1 && ship.Said[0].Contains("YouTube needs Edge or Chrome.") && ship.Said[0] == ship.Logged[0], string.Join(" | ", ship.Said));
        ship.IsAboard = false;
        ship.Source.Reset();
        ship.Run(10);
        Check("nobody is told outside, where nothing is to be heard", ship.Said.Count == 1);
    }

    private static void Screens()
    {
        var ship = new Ship { HasScreens = false };
        ship.FriendPlays(Other, "Ann");
        ship.Run(5);
        ship.Source.Next();
        ship.Run(5);
        Check("without its screens nothing is opened, asked or changed for the others", ship.Windows == 0 && ship.Shares == 0 && !ship.Source.IsOffered && ship.Source.Question == null
            && ship.Source.Rows == 0 && ship.Source.State.Contains("screens") && ship.Said.Count == 0, ship.Source.State);
        ship.HasScreens = true;
        ship.Run(8);
        Check("switched on again it is there, in step", ship.Source.Sounds && ship.Tube.Into > 15);
        ship.HasScreens = false;
        ship.Run(0.1);
        Check("switched off it is silent at once", !ship.Source.Sounds && ship.Tube.State != 1);

        // YouTube's rules: its player has to be seen while it plays.
        ship = new Ship { CanBeSeen = false };
        ship.FriendPlays(Other, "Ann");
        ship.Run(8);
        Check("it waits while there are no screens yet", !ship.Source.Sounds && ship.Tube?.State != 1);
        ship.CanBeSeen = true;
        ship.Run(8);
        Check("and is in step as soon as they are there", ship.Source.Sounds && ship.Tube.Into > 15);
        (ship.IsAboard, ship.IsNearHull) = (false, true);
        ship.Run(0.1);
        Check("outside it is silent, also right at the hull, because nobody sees its screens there", !ship.Source.Sounds && ship.Tube.State != 1);
        ship.Run(20);
        ship.IsAboard = true;
        ship.Run(3);
        Check("back aboard it goes on, in step", ship.Source.Sounds && Math.Abs(ship.Tube.Into - (ship.World.Now - ship.Start)) < 0.3, ship.Tube.Into.ToString("0.0"));
    }

    private static void Dial()
    {
        RadioSource[] all = RadioSources.All;
        try
        {
            Check("it comes after your own music, and is for everybody", all.Length >= 2 && all[1] is TubeSource && all[1].Number == 2 && all[1].Name == "YouTube" && all[1].IsForAll);
            var ship = new Ship();
            RadioSources.All = new RadioSource[] { all[0], ship.Source };
            Check("it has a place", RadioSources.Dial.Length == 2 && RadioSources.Offers(ship.Source) && ReferenceEquals(RadioSources.Dial, RadioSources.All));
            ship.HasScreens = false;
            Check("but none without its screens. What a friend plays is still known", RadioSources.Dial.Length == 1 && RadioSources.Dial[0] == all[0] && !RadioSources.Offers(ship.Source)
                && RadioSources.Of(2) == ship.Source && !RadioSources.Offers(null));
        }
        finally
        {
            RadioSources.All = all;
        }
    }
}
