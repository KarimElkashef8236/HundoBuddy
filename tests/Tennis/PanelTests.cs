using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HundoBuddy;
using HundoBuddy.Tennis;
using UnityEngine;
using B = HundoBuddy.Tennis.PanelButton;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // The game has a Phase, too.

/// <summary>The panel's layout, and the words on it and on the boards.</summary>
internal static class PanelTests
{
    /// <summary>The sets of buttons that there are, with the longest titles, and one that is too much for one page.</summary>
    internal static readonly (string Title, B[] Buttons)[] Sets =
    {
        ("Swing your arm once all around. Is the room free? Wrist straps on. The table isn't real, don't lean on it.", new[] { B.AllFree, B.Leave }),
        ("Play alone", new[] { B.Friendly, B.Club, B.Strong, B.Machine, B.NextPage, B.Leave }),
        ("Play alone", new[] { B.SitsWrong, B.StandHere, B.GameMenu, B.NextPage }),
        ("Warm-up", new[] { B.PlayForPoints, B.SitsWrong, B.StandHere, B.NextPage, B.Leave }),
        ("Your last match, 1-0, 5:7", new[] { B.PlayForPoints, B.GoOn, B.SitsWrong, B.StandHere, B.NextPage, B.Leave }),
        ("Ben wants to play for points. Best of 3, normal serves, a little help.", new[] { B.Yes, B.NotYet }),
        ("Ben wants to play for points. Best of 3, normal serves, a little help. You won the lot.", new[] { B.IServe, B.IReceive, B.OtherEnd, B.NotYet }),
        ("You won the lot. If you take the other end, your friend serves first.", new[] { B.IServe, B.IReceive, B.OtherEnd, B.Back, B.Leave }),
        ("Match", new[] { B.TimeOut, B.WrongCall, B.SitsWrong, B.GameMenu, B.Leave }),
        ("Computer: medium", new[] { B.TimeOut, B.WrongCall, B.SitsWrong, B.Back, B.GameMenu, B.Leave }),
        ("Ball machine: Easy", new[] { B.Machine, B.Again, B.SitsWrong, B.Back, B.GameMenu, B.Leave }),
        ("What should it have been?", new[] { B.PlayAgain, B.MyPoint, B.FriendsPoint, B.Back }),
        ("Hold the grip of your free hand and move it. The bat follows.", new[] { B.Keep, B.Undo, B.Reset, B.PenGrip, B.NextPage, B.Leave }),
        ("Buzz 25, sound -10, bat ahead 15, in thousandths of a second", new[] { B.BuzzEarlier, B.BuzzLater, B.SoundEarlier, B.SoundLater, B.NextPage, B.Back }),
        ("Buzz 25, sound -10, bat ahead 15, in thousandths of a second", new[] { B.BatLess, B.BatMore, B.Back }),
        ("Next game", new[] { B.Ready, B.WrongCall, B.StandHere, B.GameMenu, B.Leave }),
        ("Turn the way you want to play and look straight ahead. Then pull the trigger of your free hand.", new[] { B.Back, B.GameMenu, B.Leave }),
        ("Waiting for your friend's answer", new[] { B.Back, B.Leave }),
        ("Game over", new[] { B.Again, B.WrongCall, B.Back, B.GameMenu, B.Leave }),
        ("Game over", new[] { B.Again, B.WrongCall, B.WarmUp, B.GameMenu, B.Leave }),
        ("Game over", new[] { B.Again, B.WarmUp, B.GameMenu, B.Leave }),
        ("One alone, then a pair", new[] { B.StandHere, B.Lower, B.Higher, B.Leave }),
        ("Too much for one page", new[] { B.Friendly, B.Club, B.Strong, B.Machine, B.SitsWrong, B.Lower, B.Higher, B.StandHere, B.GameMenu, B.Leave }),
    };

    public static void Run()
    {
        Nearer();
        DropsThrough();
        Layout();
        Standing();
        Buttons();
        Guide();
        Boards();
        Patience();
    }

    /// <summary>A question comes while a finger is on its way to a button, from anywhere in front of the panel and at any speed.</summary>
    private static void Patience()
    {
        int wrong = 0, late = 0, own = 0, all = 0;
        foreach (float speed in new[] { 0.3f, 0.6f, 1f, 1.6f })
        {
            for (float from = 0.01f; from < 0.3f; from += 0.01f)
            {
                foreach (float hz in new[] { 72f, 90f, 120f })
                {
                    all++;
                    var page = new PanelPatience();
                    page.Pressed(5f);
                    page.Changed(5.05f);
                    page.Changed(10f); // The question.
                    // Whoever reaches that long has seen it: nobody needs half a second for the last centimetres.
                    wrong += Reach(page, 10f, from, speed, hz) && from / speed < 0.45f ? 1 : 0;
                    late += Reach(page, 10.5f, from + 0.03f, speed, hz) ? 0 : 1;
                    page.Pressed(12f);
                    page.Changed(12.05f); // What I have called up myself.
                    own += Reach(page, 12.06f, from + 0.03f, speed, hz) ? 0 : 1;
                }
            }
        }
        Check("a page that comes by itself takes no touch that was meant for the one before", wrong == 0, $"{wrong} of {all}");
        Check("half a second later it does, and one that I call up does at once", late == 0 && own == 0, $"{late} and {own} of {all}");
        var seen = new PanelPatience();
        float before = seen.Clear(1f);
        seen.Changed(2f);
        Check("it is seen to come", before == 1f && seen.Clear(2f) == PanelPatience.FaintAt && seen.Clear(2.25f) is > 0.5f and < 0.9f && seen.Clear(2.5f) == 1f
            && seen.Clear(1.9f) == PanelPatience.FaintAt);
        seen.Pressed(3f);
        seen.Changed(3.1f);
        seen.Changed(3.2f); // Only the first change is mine. This one is my friend's.
        Check("only a title that asks something holds up a finger", PanelPatience.IsQuestion(new[] { PanelButton.Yes, PanelButton.NotYet })
            && PanelPatience.IsQuestion(new[] { PanelButton.MyPoint, PanelButton.FriendsPoint, PanelButton.Back })
            && !PanelPatience.IsQuestion(new[] { (PanelButton)HundoBuddy.Halls.HallWatcher.Button.PlayMe, (PanelButton)HundoBuddy.Halls.HallWatcher.Button.OtherSide, PanelButton.StandHere, PanelButton.Leave })
            && !PanelPatience.IsQuestion(new[] { PanelButton.Back, PanelButton.BatLess, PanelButton.BatMore }) && !PanelPatience.IsQuestion(new PanelButton[0]));
        Check("a question right after my own page waits as well", !seen.Takes(3.3f) && seen.Takes(3.71f));
    }

    /// <summary>A finger goes to the panel from so far in front of it. Does it press?</summary>
    private static bool Reach(PanelPatience page, float start, float from, float speed, float hz)
    {
        var finger = new FingerPress();
        finger.Step(start - 0.02f, -from - 0.02f * speed);
        for (float now = start; now < start + (from + 0.05f) / speed; now += 1f / hz)
        {
            if (!page.Takes(now))
            {
                finger.Lost();
            }
            else if (finger.Step(now, (now - start) * speed - from))
            {
                return true;
            }
        }
        return false;
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("tennis panel: " + name, ok, detail);

    /// <summary>With two hands up, the finger that is at a button in a corner counts, and not the hand before the middle.</summary>
    private static void Nearer()
    {
        float corner = TennisPanelLayout.Away(new Vector3(150f, -115f, -20f)), strip = TennisPanelLayout.Away(new Vector3(-150f, -164f, -20f));
        float hanging = TennisPanelLayout.Away(new Vector3(0f, 0f, -150f)), beside = TennisPanelLayout.Away(new Vector3(200f, 0f, 0f));
        Check("a finger at a corner is nearer than a hand before the middle", corner == 20f && strip == 20f && hanging == 150f && beside == 30f,
            $"{corner}, {strip}, {hanging}, {beside}");
    }

    /// <summary>The pictures come unevenly, by up to 12 ms. How fast is it when it is through the plane of the panel?</summary>
    private static void DropsThrough()
    {
        var random = new System.Random(11);
        int fingers = 0, arms = 0;
        for (int i = 0; i < 2000; i++)
        {
            bool isArm = i % 2 == 0;
            float speed = isArm ? 2.4f + 2f * (float)random.NextDouble() : 0.1f + 1.3f * (float)random.NextDouble(), pace = 0f, at = -0.3f;
            var its = new FingerPace();
            for (float t = 0f; at < 0f; t += 0.008f + 0.012f * (float)random.NextDouble())
            {
                at = -0.3f + (t + 0.012f * (float)random.NextDouble()) * speed;
                pace = its.Step(t, new Vector3(0f, -0.5f * at, at * 0.87f));
            }
            bool mayPress = pace <= RadioPlaces.FingerFastest;
            fingers += !isArm && !mayPress ? 1 : 0;
            arms += isArm && mayPress ? 1 : 0;
        }
        Check("an arm that drops through the panel presses nothing, and a finger always does", fingers == 0 && arms < 20, $"{fingers} fingers too fast, {arms} arms of 1000 slow enough");
    }

    private static void Layout()
    {
        string lost = "", broken = "", leaves = "", overlaps = "", missed = "";
        foreach ((string title, B[] buttons) in Sets)
        {
            var layout = new TennisPanelLayout();
            layout.Set(buttons);
            var found = new List<B>();
            for (int page = 0; page < layout.Pages; page++)
            {
                var spots = new List<(int Place, TennisBoardLayout.Spot At)> { (-1, layout.TitleSpot(page)) };
                for (int place = 0; place < TennisPanelLayout.Places; place++)
                {
                    B button = layout.At(page, place);
                    if (button == B.None)
                    {
                        continue;
                    }
                    found.Add(button);
                    spots.Add((place, layout.SpotOf(page, place)));
                    if (button is B.Higher or B.BuzzLater or B.SoundLater or B.BatMore && (place % 2 == 0 || layout.At(page, place - 1) != button - 1))
                    {
                        broken += $" {button} of {title}";
                    }
                    if (button == B.Leave && (page < layout.Pages - 1 || layout.Hit(page, 90f, -90f) != place || layout.Hit(page, -90f, -90f) == place))
                    {
                        leaves += $" {title}";
                    }
                }
                AddCorners(layout, spots);
                overlaps += Overlaps(spots) ? $" {title}" : "";
                missed += spots.Any(one => one.Place >= 0 && !IsHit(layout, page, one.Place, one.At)) ? $" {title}" : "";
                missed += spots[0].Place == -1 && layout.Hit(page, spots[0].At.X, spots[0].At.Y) != -1 ? $" the title {title}" : "";
            }
            bool isAll = found.OrderBy(b => b).SequenceEqual(buttons.Where(b => b is not (B.Back or B.NextPage)).OrderBy(b => b))
                && layout.HasBack == buttons.Contains(B.Back) && layout.HasMore == (buttons.Contains(B.NextPage) || layout.Pages > 1);
            lost += isAll ? "" : $" {title}";
        }
        Check("every button of every page is there once", lost == "", lost);
        Check("less and more are side by side", broken == "", broken);
        Check("Leave is always at the lower right", leaves == "", leaves);
        Check("nothing lies over anything else, or beside the panel", overlaps == "", overlaps);
        Check("a finger finds the button it is on", missed == "", missed);

        var one = new TennisPanelLayout();
        one.Set(new[] { B.Ready, B.Leave });
        Check("beside the panel there is nothing", one.Hit(0, 180f, -90f) == -1 && one.Hit(0, 90f, -140f) == -1 && one.Hit(0, 140f, 105f) == -1);
        Check("the buttons are bigger than 9 x 6 cm", TennisPanelLayout.ButtonWidth > 150f && TennisPanelLayout.ButtonHeight > 60f);
        one.Set(new[] { B.Ready, B.NextPage });
        Check("the caller's next page is the caller's", one.After(0) == -1);
        one.Set(Sets[Sets.Length - 1].Buttons);
        Check("its own pages go round", one.Pages == 2 && one.After(0) == 1 && one.After(1) == 0);
        one.Set(new B[0]);
        Check("no buttons are fine, too", one.Pages == 1 && !one.HasMore && !one.HasBack);
    }

    private static void AddCorners(TennisPanelLayout layout, List<(int Place, TennisBoardLayout.Spot At)> spots)
    {
        if (layout.HasBack)
        {
            spots.Add((TennisPanelLayout.Arrow, TennisPanelLayout.BackSpot));
        }
        if (layout.HasMore)
        {
            spots.Add((TennisPanelLayout.More, TennisPanelLayout.MoreSpot));
        }
    }

    private static bool Overlaps(List<(int Place, TennisBoardLayout.Spot At)> spots)
    {
        for (int i = 0; i < spots.Count; i++)
        {
            TennisBoardLayout.Spot a = spots[i].At;
            if (Math.Abs(a.X) + a.Width / 2f > TennisPanelLayout.Width / 2f - 7f || Math.Abs(a.Y) + a.Height / 2f > TennisPanelLayout.Height / 2f - 7f)
            {
                return true;
            }
            for (int k = 0; k < i; k++)
            {
                TennisBoardLayout.Spot b = spots[k].At;
                if (Math.Abs(a.X - b.X) < (a.Width + b.Width) / 2f + 7f && Math.Abs(a.Y - b.Y) < (a.Height + b.Height) / 2f + 7f)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static bool IsHit(TennisPanelLayout layout, int page, int place, TennisBoardLayout.Spot at)
    {
        float x = at.Width / 2f, y = at.Height / 2f;
        return layout.Hit(page, at.X - x, at.Y) == place && layout.Hit(page, at.X + x, at.Y) == place && layout.Hit(page, at.X, at.Y - y) == place
            && layout.Hit(page, at.X, at.Y + y) == place && layout.Hit(page, at.X, at.Y) == place;
    }

    private static Vector3 Turn(Vector3 at, float lean, float turn)
    {
        double a = lean * Math.PI / 180, b = turn * Math.PI / 180;
        var leaned = new Vector3(at.x, (float)(at.y * Math.Cos(a) - at.z * Math.Sin(a)), (float)(at.y * Math.Sin(a) + at.z * Math.Cos(a)));
        return new Vector3((float)(leaned.x * Math.Cos(b) + leaned.z * Math.Sin(b)), leaned.y, (float)(leaned.z * Math.Cos(b) - leaned.x * Math.Sin(b)));
    }

    /// <summary>The corners of the panel at all four places, in the axes of the table.</summary>
    internal static IEnumerable<Vector3> Corners()
    {
        foreach (Side end in new[] { Side.A, Side.B })
        {
            foreach (bool isLeft in new[] { true, false })
            {
                TennisPanelLayout.Stand(end, isLeft, out Vector3 place, out float lean, out float turn);
                foreach (int x in new[] { -1, 1 })
                {
                    foreach (int y in new[] { -1, 1 })
                    {
                        yield return place + Turn(new Vector3(x * TennisPanelLayout.Width, y * TennisPanelLayout.Height, 0f) * 0.0005f, lean, turn);
                    }
                }
            }
        }
    }

    private static void Standing()
    {
        TennisPanelLayout.Stand(Side.A, true, out Vector3 left, out _, out _);
        TennisPanelLayout.Stand(Side.B, true, out Vector3 other, out _, out _);
        // A looks along +z, so his left is -x. For B it is +x.
        Check("on the left of whoever stands there", left.x < -0.9f && left.z < -1.7f && other.x > 0.9f && other.z > 1.7f);
        bool faces = true, high = true;
        foreach (Side end in new[] { Side.A, Side.B })
        {
            foreach (bool isLeft in new[] { true, false })
            {
                TennisPanelLayout.Stand(end, isLeft, out Vector3 place, out float lean, out float turn);
                Vector3 eyes = new(0f, 0.85f, end == Side.A ? -2.12f : 2.12f), away = Turn(Vector3.forward, lean, turn);
                faces &= Vector3.Dot((place - eyes).normalized, away) > 0.985f;
                high &= Turn(Vector3.up, lean, turn).y > 0.7f && Math.Abs(Turn(Vector3.right, lean, turn).y) < 1e-4f;
            }
        }
        Check("it faces you", faces);
        Check("and stands upright", high);
        Check("clear of the table", Corners().All(at => Math.Abs(at.x) > TennisPaint.Wide / 2f + 0.02f || Math.Abs(at.z) > TennisPaint.Long / 2f + 0.02f));
    }

    /// <summary>What GUIDE.md puts in quotation marks has to be on a button, word for word, or nobody finds it. "Watch", "Play" and "Play me" are those of HallWatcher and WatchKey.</summary>
    private static void Guide()
    {
        string guide = TableTennisTests.Data("GUIDE.md");
        int start = guide.IndexOf("\n## Table tennis", StringComparison.Ordinal);
        string about = guide.Substring(start, guide.IndexOf("\n## ", start + 5, StringComparison.Ordinal) - start);
        var quoted = Regex.Matches(about, "\"([^\"]+)\"").Cast<Match>().Select(match => match.Groups[1].Value).Where(text => text is not ("Free hand" or "Watch" or "Play" or "Play me")).ToList();
        var words = Enum.GetValues(typeof(B)).Cast<B>().Select(TennisWords.Button).ToList();
        Check("the guide calls every button by its name", quoted.Count > 15 && quoted.All(words.Contains), string.Join(", ", quoted.Where(text => !words.Contains(text))));
        PageFacts none = default;
        bool isWhere = TennisPages.Next(PageKind.WarmUp) == PageKind.WarmUpMore && TennisPages.Buttons(PageKind.WarmUp, none).Contains(B.NextPage)
            && TennisPages.Buttons(PageKind.WarmUp, none).Contains(B.StandHere) && TennisPages.Buttons(PageKind.WarmUp, none).Contains(B.SitsWrong);
        Check("and they are where it says", isWhere);
    }

    private static void Buttons()
    {
        var words = Enum.GetValues(typeof(B)).Cast<B>().Where(b => b != B.None).Select(TennisWords.Button).ToList();
        Check("every button has words of its own", words.All(w => w.Length is > 1 and <= 17) && words.Distinct().Count() == words.Count,
            string.Join(", ", words.Where(w => w.Length is < 2 or > 17)));
        Check("in letters that every font has", words.All(w => w.All(c => c is >= ' ' and <= '~')));
        Check("and none that has to be broken", words.All(w => w.Split(' ').All(part => part.Length <= 9)), string.Join(", ", words.Where(w => w.Split(' ').Any(part => part.Length > 9))));
    }

    // ---------- The boards ----------

    private static string Lines(FakeReferee referee, string reason = "", string extra = null)
    {
        TennisWords.Lines lines = TennisWords.Say(referee, "Ann", "Ben", reason, extra);
        return $"{lines.Main ?? "-"} | {lines.Small ?? "-"}";
    }

    private static ScoreNow Score(int a, int b, int gamesA = 0, int gamesB = 0) => new() { A = a, B = b, GamesA = gamesA, GamesB = gamesB, Server = Side.A };

    private static Call Point(Side winner, byte why) => new() { Verdict = Verdict.Point, For = winner, Why = why };

    private static void Says(string what, FakeReferee referee, string wanted, string reason = "", string extra = null)
    {
        string said = Lines(referee, reason, extra);
        Check($"the board says {what}", said == wanted, said);
    }

    private static void Boards()
    {
        Says("nothing at the start", new FakeReferee(), "- | -");
        Says("why a point ended", new FakeReferee { Phase = Phase.Called, Score = Score(3, 2), Strokes = 4, LastCall = Point(Side.A, 3) }, "Out | 58 km/h", "Out", "58 km/h");
        Says("an ace", new FakeReferee { Phase = Phase.Called, Score = Score(3, 2), Strokes = 1, LastHitter = Side.A, LastCall = Point(Side.A, 1) }, "Ace! | -", "Double bounce");
        Says("no ace when the return failed", new FakeReferee { Phase = Phase.Called, Score = Score(3, 2), Strokes = 1, LastHitter = Side.B, LastCall = Point(Side.A, 4) },
            "Net | -", "Net");
        Says("why until the next serve", new FakeReferee { Phase = Phase.Hold, Score = Score(3, 2), LastCall = Point(Side.A, 3) }, "Out | -", "Out");
        Says("game point", new FakeReferee { Phase = Phase.Hold, Score = Score(10, 8), LastCall = Point(Side.A, 3) }, "Game point for Ann | Out", "Out");
        Says("match point", new FakeReferee { Phase = Phase.Hold, Score = Score(9, 10, 0, 1) }, "Match point for Ben | -");
        Says("ten all", new FakeReferee { Phase = Phase.Hold, Score = Score(10, 10, 1, 1) }, "10:10, one serve each | -");
        Says("a point ahead after that", new FakeReferee { Phase = Phase.Hold, Score = Score(12, 11, 1, 1) }, "Match point for Ann | -");
        Says("a second serve", new FakeReferee { Phase = Phase.Hold, Score = Score(1, 1), IsSecondServe = true, LastCall = new Call { Verdict = Verdict.Again, Why = 10 } },
            "Second serve | Serve into the net", "Serve into the net");
        Says("to toss again", new FakeReferee { Phase = Phase.Hold, Score = Score(10, 1), LastCall = new Call { Verdict = Verdict.Again, Why = 20 } },
            "Toss again | Game point for Ann", "Toss again");
        Says("a warning", new FakeReferee { Phase = Phase.Hold, Score = Score(1, 1), LastCall = new Call { Verdict = Verdict.Warning, Why = 15 } }, "Warning: toss it higher | -", "Toss it higher");
        Says("a long rally", new FakeReferee { Phase = Phase.Fly, Score = Score(10, 1), Strokes = 14 }, "14 strokes | Game point for Ann");
        Says("nothing in a short one", new FakeReferee { Phase = Phase.Fly, Score = Score(1, 1), Strokes = 9 }, "- | -");
        Says("a pause and its reason", new FakeReferee { Phase = Phase.Paused, Score = Score(1, 1), LastCall = new Call { Why = 40 } }, "Pause: headset off | -", "Pause: headset off");
        Says("a break", new FakeReferee { Phase = Phase.Interval, Score = Score(0, 0, 1) }, "Short break | Press Ready to go on");
        ScoreNow over = Score(5, 11, 1, 3);
        over.IsOver = true;
        over.Winner = Side.B;
        Says("who won", new FakeReferee { Phase = Phase.Over, Score = over, Games = new[] { "11:7", "4:11", "9:11", "5:11" } }, "Ben wins 3:1 | 7:11   11:4   11:9   11:5");
        Check("the games of a match read as its result does", TennisWords.Games(new FakeReferee { Score = over, Games = new[] { "11:7", "4:11" } }) == "7:11   11:4"
            && TennisWords.Games(new FakeReferee { Score = Score(0, 0, 2), Games = new[] { "11:7", "12:10" } }) == "11:7   12:10" && TennisWords.Games(new FakeReferee()) is null or "");
        var games = new[] { "7:11", "11:8" };
        Says("who has won the game, with its last point", new FakeReferee { Phase = Phase.Called, Score = Score(0, 0, 1, 1), LastCall = Point(Side.A, 3), Games = games },
            "Ann wins the game 11:8 | Out", "Out");
        Says("the same in the break after it", new FakeReferee { Phase = Phase.Interval, Score = Score(0, 0, 0, 1), Games = new[] { "7:11" } },
            "Ben wins the game 11:7 | Press Ready to go on");
        Says("nothing of it when the first rally of the next game is a let", new FakeReferee
            { Phase = Phase.Called, Score = Score(0, 0, 1, 1), LastCall = new Call { Verdict = Verdict.Let, Why = 30 }, Games = games }, "Net serve | -", "Net serve");
        Says("nor with a point in the next game", new FakeReferee { Phase = Phase.Called, Score = Score(1, 0, 1, 1), LastCall = Point(Side.A, 3), Games = games }, "Out | -", "Out");
        var warm = new MatchRules { Mode = PlayMode.Free };
        Says("the warm-up", new FakeReferee { Rules = warm }, "Warm-up | Record: 47", "", "Record: 47");
        Says("strokes in a row", new FakeReferee { Rules = warm, Strokes = 12 }, "strokes in a row | -");
        Check("numbers are made once", ReferenceEquals(TennisWords.Number(7), TennisWords.Number(7)) && TennisWords.Number(7) == "7" && TennisWords.Number(140) == "140"
            && TennisWords.Number(-1) == "-1");
    }
}
