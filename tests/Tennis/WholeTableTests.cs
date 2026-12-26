using System;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.
using PlayMode = HundoBuddy.Tennis.PlayMode;

/// <summary>
/// QuestionTests once more with the real matches, in which the computer plays for both. There the ball has to come into
/// the server's hand again, or it isn't true that the match goes on.
/// </summary>
internal static class WholeTableTests
{
    private static void Check(string name, bool ok, string detail = "") => Program.Check("tennis table: " + name, ok, detail);

    /// <summary>One player with all that is his: his game, and what his panel shows.</summary>
    private sealed class Seat
    {
        public readonly TennisGame Game;
        public readonly TennisButtons Buttons;
        public int Refusals;
        public bool IsLeft;

        public Seat(Func<double> clock)
        {
            Game = new TennisGame(clock);
            Buttons = new TennisButtons(Game, new TennisTalk(1), _ => { });
        }

        public PageKind Page => Buttons.Page;

        public IReferee Truth => Game.Match.Truth;

        public void Step(double now)
        {
            Game.Poll(now);
            Refusals += Game.WrongCall.WasRefused ? 1 : 0;
            Buttons.See(new AroundPanel { HasSeenCard = true }, now);
            var input = new FrameInput { Now = now, Shown = now + 0.03, IsReady = true, Rate = 90, IsLeft = IsLeft };
            Game.Play(ref input, out _);
            while (Game.TryNews(out _) || Game.TryTold(out _))
            {
            }
        }
    }

    /// <summary>Two of them, and one clock.</summary>
    private sealed class Table
    {
        public readonly Seat A, B;
        public double Now = 100;

        public Table(byte bestOf = 1, string sheet = null)
        {
            A = new Seat(() => Now);
            B = new Seat(() => Now);
            MatchRules rules = ChainPlayer.Rules(PlayMode.Match, ServeRules.Normal, bestOf, Side.A);
            foreach (Seat seat in new[] { A, B })
            {
                Seat other = seat == A ? B : A;
                var match = new TennisMatch(77, 1, seat == A ? Side.A : Side.B, rules, HelpLevel.Off, BatKind.AllRound, new DirectLink(() => other.Game.Match, () => Now));
                if (sheet != null)
                {
                    match.GoOnFrom(sheet);
                }
                seat.Game.PlayFriend(match, GameKind.Points, HelpLevel.Off, BatKind.AllRound);
            }
            if (sheet != null)
            {
                A.Game.Match.OnSheet(sheet, Now);
                B.Game.Match.OnSheet(sheet, Now);
            }
        }

        public bool Run(double seconds, Func<bool> isDone = null)
        {
            for (double until = Now + seconds; Now < until; Now += 1 / 90.0)
            {
                if (isDone?.Invoke() == true)
                {
                    return true;
                }
                A.Step(Now);
                B.Step(Now);
                if (A.Page == PageKind.Break && B.Page == PageKind.Break && isDone != null) // They change ends, for example.
                {
                    A.Game.SayReady();
                    B.Game.SayReady();
                }
            }
            return false;
        }

        public Seat Winner => A.Truth.LastCall.For == Side.A ? A : B;

        public int Points => A.Truth.Score.A + A.Truth.Score.B;

        /// <summary>Until somebody has won a point.</summary>
        public bool PlayPoint()
        {
            int points = Points;
            return Run(120, () => Points > points && A.Truth.LastCall.Verdict == Verdict.Point && B.Truth.LastCall.Verdict == Verdict.Point);
        }

        public bool GoesOn => Run(30, () => TennisPages.IsRally(A.Truth.Phase) && TennisPages.IsRally(B.Truth.Phase));

        public override string ToString() => $"A {A.Truth.Phase} {A.Page}, B {B.Truth.Phase} {B.Page}, {A.Truth.Score.A}:{A.Truth.Score.B}";
    }

    public static void Run()
    {
        RobotLevel? before = TennisGame.AutoPlay;
        TennisGame.AutoPlay = RobotLevel.Club;
        try
        {
            Questions();
            Kept();
            LostFile();
            Alone();
        }
        finally
        {
            TennisGame.AutoPlay = before;
        }
    }

    private static void Questions()
    {
        string wrong = "";
        foreach (byte why in new byte[] { 0, TennisPause.Headset, TennisPause.Ship, TennisPause.TimeOut })
        {
            foreach (string answer in new[] { "yes", "no", "back" })
            {
                var table = new Table();
                bool isPlayed = table.PlayPoint();
                Seat asked = table.Winner, asks = asked == table.A ? table.B : table.A;
                bool isAsked = asks.Game.TryAskFix(asks == table.A ? FixTo.A : FixTo.B);
                table.Run(3);
                if (why != 0)
                {
                    asked.Game.Want(why, true);
                    table.Run(2);
                    asked.Game.Want(why, false);
                    table.Run(1);
                }
                bool isSeen = asked.Page == PageKind.FixAsked && asks.Page == PageKind.FixWaits && !TennisPages.IsRally(table.A.Truth.Phase);
                if (answer == "back")
                {
                    asks.Game.TakeFixBack();
                }
                else
                {
                    asked.Game.AnswerFix(answer == "yes");
                }
                table.Run(1);
                int points = asks == table.A ? table.A.Truth.Score.A : table.A.Truth.Score.B;
                bool isRight = points == (answer == "yes" ? 1 : 0) && asks.Refusals == (answer == "no" ? 1 : 0);
                wrong += isPlayed && isAsked && isSeen && isRight && table.GoesOn ? ""
                    : $" pause {why}, {answer}: played {isPlayed}, asked {isAsked}, seen {isSeen}, right {isRight}, {asks.Refusals} no, {table}.";
            }
        }
        Check("a question is seen and answered, also after a pause, and then the ball comes", wrong == "", wrong);
    }

    /// <summary>A match to its end, whose result was never written down.</summary>
    private static void Kept()
    {
        var table = new Table();
        bool isOver = table.Run(1500, () => table.A.Truth.Phase == Phase.Over && table.B.Truth.Phase == Phase.Over);
        IReferee truth = table.A.Truth;
        KeptMatch.TryRead(new KeptMatch { Id = 77, NameA = "Ann", NameB = "Ben", Rules = truth.Rules, IsOver = true, Sheet = table.A.Game.Match.ToSheet() }.ToString(),
            out KeptMatch kept);
        bool isRead = TennisResult.TryRead(kept.ResultLine(12, 3456), out TennisResult result);
        Check("a kept match that was over still gives its result", isOver && isRead && result.Score.Winner == truth.Score.Winner
            && result.Count == table.A.Game.Match.Count && result.LongestRally == truth.Facts.LongestRally, $"{isOver} {isRead}");
    }

    /// <summary>
    /// A match goes on another day, and the file is still there on one PC only. Without the wait for the friend's sheet one
    /// would stand at 0:0 and the other one at the old score.
    /// </summary>
    private static void LostFile()
    {
        string wrong = "";
        foreach (bool hasA in new[] { true, false })
        {
            var before = new Table(3);
            for (int i = 0; i < 5; i++)
            {
                before.PlayPoint();
            }
            string line = new KeptMatch { Id = 77, NameA = "Ann", NameB = "Ben", Rules = before.A.Truth.Rules, Sheet = before.A.Game.Match.ToSheet() }.ToString();
            var table = new Table(3);
            KeptMatch.GoOn(table.A.Game.Match, hasA ? line : null);
            KeptMatch.GoOn(table.B.Game.Match, hasA ? null : line);
            table.Run(3);
            ScoreNow was = before.A.Truth.Score, a = table.A.Truth.Score, b = table.B.Truth.Score;
            bool isSame = a.A == was.A && a.B == was.B && b.A == was.A && b.B == was.B && a.A + a.B == 5;
            wrong += isSame && table.GoesOn && table.PlayPoint() ? "" : $" file at {(hasA ? "A" : "B")}: {was.A}:{was.B}, then A {a.A}:{a.B}, B {b.A}:{b.B}, {table}.";
        }
        Check("a kept match goes on from its score, also when one of the two files is gone", wrong == "", wrong);

        int Decided(bool isKept)
        {
            var match = new TennisMatch(77, 1, Side.A, ChainPlayer.Rules(PlayMode.Match, ServeRules.Normal, 3, Side.A), HelpLevel.Off, BatKind.AllRound,
                new DirectLink(() => null, () => 0));
            if (isKept)
            {
                KeptMatch.GoOn(match, null);
            }
            for (int i = 0; i < 20; i++)
            {
                match.Poll(1 + i * 0.1);
                match.Ask(AskKind.Pause, TennisPause.TimeOut);
            }
            return match.Count;
        }
        int early = Decided(true), usual = Decided(false);
        Check("without a file nothing is decided before the friend's has come", early == 0 && usual > 0, $"{early} {usual}");
    }

    /// <summary>Everything that one can play alone, with the pages as they come up.</summary>
    private static void Alone()
    {
        double now = 100;
        var seat = new Seat(() => now);
        bool Run(double seconds, Func<bool> isDone)
        {
            for (double until = now + seconds; now < until; now += 1 / 90.0)
            {
                if (isDone())
                {
                    return true;
                }
                seat.Step(now);
                if (seat.Page == PageKind.Break)
                {
                    seat.Game.SayReady();
                }
            }
            return false;
        }

        string wrong = "";
        MatchRules free = new MatchRules { Mode = PlayMode.Free, BestOf = 1, First = Side.A }, rules = ChainPlayer.Rules(PlayMode.Match, ServeRules.Normal, 1, Side.B);
        foreach (RobotLevel level in new[] { RobotLevel.Friendly, RobotLevel.Club, RobotLevel.Strong })
        {
            seat.Game.PlayRobot(GameKind.Computer, level, Side.A, 1, rules, HelpLevel.ALittle, BatKind.Slow, 5, 0);
            bool isPoint = Run(120, () => seat.Truth.LastCall.Verdict == Verdict.Point);
            // The computer never argues, so a wrong call is corrected at once.
            ScoreNow was = seat.Truth.Score;
            bool isMine = seat.Truth.LastCall.For == Side.A;
            bool isAsked = seat.Game.TryAskFix(isMine ? FixTo.B : FixTo.A);
            Run(2, () => false);
            bool isFixed = seat.Truth.Score.A + seat.Truth.Score.B == was.A + was.B && seat.Truth.Score.A != was.A && !seat.Game.WrongCall.IsMine;
            // The bat sits wrong: the match waits while the ball machine feeds, and then it goes on.
            seat.Buttons.Open(PageKind.Sits);
            seat.Game.TryOut(true, 3);
            int points = seat.Truth.Score.A + seat.Truth.Score.B;
            bool hasBall = Run(8, () => seat.Game.Picture.HasBall && !seat.Game.Picture.IsBallHeld);
            Run(20, () => false);
            bool isStill = seat.Truth.Score.A + seat.Truth.Score.B <= points + 1 && !TennisPages.IsRally(seat.Truth.Phase);
            seat.Buttons.Open(PageKind.None);
            seat.Game.TryOut(false, 0);
            seat.Game.Want(TennisPause.TimeOut, true);
            bool isPaused = Run(20, () => seat.Truth.Phase == Phase.Paused);
            bool isOver = Run(1500, () => seat.Truth.Score.IsOver);
            wrong += isPoint && isAsked && isFixed && hasBall && isStill && isPaused && isOver ? "" : $" {level}: point {isPoint}, asked {isAsked}, fixed {isFixed}, "
                + $"ball to try {hasBall}, still {isStill}, paused {isPaused}, over {isOver}, {seat.Truth.Phase} {seat.Page} {seat.Truth.Score.A}:{seat.Truth.Score.B}.";
        }
        Check("against each computer: a point, a corrected call, the page for the bat, a time-out, and an end", wrong == "", wrong);

        seat.Game.PlayRobot(GameKind.KnockUp, RobotLevel.KnockUp, Side.B, 2, free, HelpLevel.ALittle, BatKind.AllRound, 6, 0);
        bool isLong = Run(120, () => seat.Truth.Strokes >= 8);
        Check("the knock-up keeps the ball going", isLong, $"{seat.Truth.Strokes} strokes, {seat.Truth.Phase} {seat.Page}");

        seat.Game.PlayMachine(MachineProgram.Mixed, Side.A, HelpLevel.ALittle, BatKind.AllRound, 7);
        bool isFed = Run(90, () => seat.Game.Machine.IsOver);
        Check("the ball machine throws its series and stops", isFed && seat.Game.Machine.Fed == Machine.Series && seat.Page == PageKind.Machine,
            $"{seat.Game.Machine.Fed}, {seat.Page}");

        var table = new Table();
        table.A.IsLeft = true;
        table.Run(3);
        Check("the friend sees which hand has the bat", table.B.Game.Picture.IsFriendLeft && !table.A.Game.Picture.IsFriendLeft);
    }
}
