using System;
using System.Collections.Generic;
using HundoBuddy.Halls;

namespace HundoBuddy.Tennis;

/// <summary>
/// The words on the boards and on the panel's buttons. Everything on a board follows from the referee's state, so both
/// players read the same without anything being sent for it.
/// </summary>
internal static class TennisWords
{
    /// <summary>From here on a rally is worth counting aloud.</summary>
    internal const int LongRally = 10;

    private const byte FirstPause = 40, LastPause = 45;

    /// <summary>What a board says: one line that you read at a glance, and a small one below it.</summary>
    internal struct Lines
    {
        public string Main, Small;
    }

    private static readonly string[] Numbers = new string[100];

    /// <summary>Numbers that are shown again and again, made once.</summary>
    public static string Number(int number)
    {
        if (number < 0 || number >= Numbers.Length)
        {
            return number.ToString();
        }
        return Numbers[number] ??= number.ToString();
    }

    /// <param name="reason">The referee's words for the last call.</param>
    /// <param name="extra">What the match has to say besides: how fast the last ball was, a record, "Edge!". Or null.</param>
    public static Lines Say(IReferee referee, string nameA, string nameB, string reason, string extra)
    {
        MatchRules rules = referee.Rules;
        if (rules.Mode != PlayMode.Match)
        {
            return new Lines { Main = Free(referee, rules.Mode), Small = extra };
        }
        ScoreNow score = referee.Score;
        Call call = referee.LastCall;
        string pressure = Pressure(score, rules.BestOf, nameA, nameB);
        switch (referee.Phase)
        {
            case Phase.Over:
                bool isA = score.Winner == Side.A;
                return new Lines
                {
                    Main = $"{(isA ? nameA : nameB)} wins {(isA ? score.GamesA : score.GamesB)}:{(isA ? score.GamesB : score.GamesA)}",
                    Small = extra ?? Games(referee),
                };
            case Phase.Interval:
                return new Lines { Main = GameWon(referee, nameA, nameB) ?? "Short break", Small = extra ?? "Press Ready to go on" };
            case Phase.Ends:
                return new Lines { Main = "Change of ends", Small = extra ?? "Press Ready to go on" };
            case Phase.Paused:
                return new Lines { Main = call.Why is >= FirstPause and <= LastPause ? reason : "Pause", Small = extra };
            case Phase.Called when call.Verdict is Verdict.Point or Verdict.Fixed && call.For != Side.None && GameWon(referee, nameA, nameB) is string game:
                return new Lines { Main = game, Small = extra ?? Called(referee, call, reason) };
            case Phase.Called:
                return new Lines { Main = Called(referee, call, reason), Small = extra ?? pressure };
            case Phase.Hold:
                return Before(referee, call, reason, pressure, extra);
            default:
                bool isLong = referee.Strokes >= LongRally;
                return new Lines { Main = isLong ? $"{Number(referee.Strokes)} strokes" : pressure, Small = isLong ? pressure : extra };
        }
    }

    // Before a serve: what is at stake, and why the last point ended as it did.
    private static Lines Before(IReferee referee, Call call, string reason, string pressure, string extra)
    {
        string last = call.Verdict == Verdict.None ? null : Called(referee, call, reason);
        string main = referee.IsSecondServe ? "Second serve" : call.Verdict is Verdict.Warning or Verdict.Again ? last : pressure;
        return main == null || main == last
            ? new Lines { Main = last, Small = extra ?? pressure }
            : new Lines { Main = main, Small = extra ?? last };
    }

    private static string Called(IReferee referee, Call call, string reason) => call.Verdict switch
    {
        Verdict.Point when referee.Strokes == 1 && referee.LastHitter == call.For => "Ace!",
        Verdict.Warning => $"Warning: {LowerFirst(reason)}",
        _ => reason,
    };

    private static string LowerFirst(string text) => string.IsNullOrEmpty(text) ? text : char.ToLowerInvariant(text[0]) + text.Substring(1);

    private static string Free(IReferee referee, PlayMode mode) =>
        referee.Strokes > 1 ? "strokes in a row" : mode == PlayMode.Machine ? "Ball machine" : "Warm-up";

    /// <summary>What the next point would decide, or null.</summary>
    internal static string Pressure(in ScoreNow score, int bestOf, string nameA, string nameB)
    {
        if (score.IsOver)
        {
            return null;
        }
        if (score.A >= 10 && score.A == score.B)
        {
            return $"{Number(score.A)}:{Number(score.B)}, one serve each";
        }
        bool isA = score.A > score.B;
        if ((isA ? score.A : score.B) < 10)
        {
            return null;
        }
        bool isMatch = 2 * ((isA ? score.GamesA : score.GamesB) + 1) > bestOf;
        return $"{(isMatch ? "Match" : "Game")} point for {(isA ? nameA : nameB)}";
    }

    /// <summary>
    /// "Ann wins the game 11:8", or null when no game has just ended. The points are back at 0:0 with the last one of a
    /// game already, so nothing else on the board would say how it ended.
    /// </summary>
    private static string GameWon(IReferee referee, string nameA, string nameB)
    {
        ScoreNow score = referee.Score;
        IReadOnlyList<string> games = referee.Games;
        if (score.A + score.B > 0 || games == null || games.Count == 0)
        {
            return null;
        }
        string last = games[games.Count - 1];
        Split(last, out string a, out string b);
        bool isA = int.Parse(a) > int.Parse(b);
        return $"{(isA ? nameA : nameB)} wins the game {(isA ? last : $"{b}:{a}")}";
    }

    /// <summary>How all games of a match ended, with the winner's points first, as in "Ben wins 2:1".</summary>
    public static string Games(IReferee referee)
    {
        if (referee.Games == null)
        {
            return null;
        }
        var games = new List<string>(referee.Games);
        for (int i = 0; referee.Score.Winner == Side.B && i < games.Count; i++)
        {
            Split(games[i], out string a, out string b);
            games[i] = $"{b}:{a}";
        }
        return string.Join("   ", games);
    }

    /// <summary>The referee writes them with A's points first.</summary>
    private static void Split(string game, out string a, out string b)
    {
        int colon = game.IndexOf(':');
        a = game.Substring(0, colon);
        b = game.Substring(colon + 1);
    }

    /// <summary>How much the game helps somebody, after "plays with" or in a list.</summary>
    public static string Help(HelpLevel help) => help == HelpLevel.Off ? "no help" : help == HelpLevel.ALittle ? "a little help" : "a lot of help";

    /// <summary>What is on somebody's bat, after "Ben's bat:".</summary>
    public static string Bat(in Rubbers bat) => bat.Red == bat.Black ? Rubber(bat.Red) : $"red {Rubber(bat.Red)}, black {Rubber(bat.Black)}";

    private static string Rubber(BatKind kind) => kind switch
    {
        BatKind.Spinny => "spinny",
        BatKind.Slow => "slow",
        BatKind.LongPimples => "long pimples",
        BatKind.Anti => "anti",
        _ => "all-round",
    };

    // ---------- The panel ----------

    /// <summary>What is written on a button, when it depends on the others beside it.</summary>
    public static string Button(PanelButton button, PanelButton[] besides) =>
        button == PanelButton.Machine && Array.IndexOf(besides, PanelButton.Again) >= 0 ? "Change drill" : Button(button);

    /// <summary>What is written on a button. Short enough for two lines, and nothing that has to be learned first.</summary>
    public static string Button(PanelButton button) => button switch
    {
        PanelButton.Friendly => "Computer: easy",
        PanelButton.Club => "Computer: medium",
        PanelButton.Strong => "Computer: hard",
        PanelButton.Machine => "Ball machine",
        PanelButton.PlayForPoints => "Play for points",
        PanelButton.Yes => "Yes",
        PanelButton.NotYet => "No",
        PanelButton.SitsWrong => "Adjust the bat",
        PanelButton.Lower => "Table lower",
        PanelButton.Higher => "Table higher",
        PanelButton.StandHere => "Recenter me",
        PanelButton.TimeOut => "Time-out",
        PanelButton.WrongCall => "Wrong call?",
        PanelButton.PlayAgain => "Replay the point",
        PanelButton.MyPoint => "My point",
        PanelButton.FriendsPoint => "Friend's point",
        PanelButton.Back => "Back",
        PanelButton.Ready => "Ready",
        PanelButton.Again => "Play again",
        PanelButton.WarmUp => "Warm-up",
        PanelButton.GoOn => "Continue match",
        PanelButton.AllFree => "Room is clear",
        PanelButton.Leave => "Leave",
        PanelButton.GameMenu => "Game menu",
        PanelButton.Keep => "Save",
        PanelButton.Undo => "Undo",
        PanelButton.Reset => "Reset",
        PanelButton.NextPage => "More",
        PanelButton.BuzzEarlier => "Buzz earlier",
        PanelButton.BuzzLater => "Buzz later",
        PanelButton.SoundEarlier => "Sound earlier",
        PanelButton.SoundLater => "Sound later",
        PanelButton.BatLess => "Bat ahead: less",
        PanelButton.BatMore => "Bat ahead: more",
        PanelButton.PenGrip => "Pen grip",
        PanelButton.FistGrip => "Normal grip",
        PanelButton.IServe => "I serve",
        PanelButton.IReceive => "I receive",
        PanelButton.OtherEnd => "Other end",
        PanelButton.Surroundings => HallRoom.Word,
        PanelButton.Pool => "Play pool",
        PanelButton.LeftHand => "Bat to left hand",
        PanelButton.RightHand => "Bat to right hand",
        PanelButton.Sitting => "I'm sitting",
        PanelButton.Standing => "I'm standing",
        _ => "",
    };
}
