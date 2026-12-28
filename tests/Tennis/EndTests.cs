using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.

/// <summary>
/// What two players can do when their match is over, one step after the other and on a good line. Everything goes through
/// the buttons that their panels show.
/// </summary>
internal static class EndTests
{
    private static void Check(string name, bool ok, string detail = "") => Program.Check("tennis end: " + name, ok, detail);

    private const uint OldMatch = 4711;

    /// <summary>Ann and Ben, who have gone on with a match that was nearly over.</summary>
    private sealed class Table
    {
        public readonly StuckSeat Ann, Ben;
        private double _time = 100;

        public Table(int seed)
        {
            var line = new LineKind { Ping = 0.05, Jitter = 0.002 };
            Ann = new StuckSeat(1, "Ann", line, 0, 0, seed * 7);
            Ben = new StuckSeat(2, "Ben", line, 0, 5, seed * 7 + 3) { Friend = Ann };
            Ann.Friend = Ben;
            foreach (StuckSeat seat in new[] { Ann, Ben })
            {
                seat.Book.Keep("Ann", "Ben", KeeperTests.OldMatch(OldMatch, seed, isAnnAtA: true));
                Run(1);
                seat.TakeBat();
            }
            Until(() => Ann.Buttons.Page == PageKind.WarmUp && Ben.Buttons.Page == PageKind.WarmUp && !Ann.Buttons.IsDim);
            Press(Ann, PanelButton.GoOn);
            Press(Ben, PanelButton.Yes);
        }

        public bool IsOver => IsAt(Ann, PageKind.Over) && IsAt(Ben, PageKind.Over);

        public StuckSeat Winner => Ann.Game.Match.Truth.Score.Winner == Ann.Game.Me ? Ann : Ben;

        public bool PlayToTheEnd() => Until(() => IsOver, 400);

        public static bool IsAt(StuckSeat seat, PageKind page) => seat.IsAt && seat.Buttons.Page == page;

        public void Run(double seconds) => Until(() => false, seconds);

        public bool Until(Func<bool> isDone, double seconds = 30)
        {
            for (double until = _time + seconds; _time < until; _time += 1.0 / StuckSeat.Rate)
            {
                if (isDone())
                {
                    return true;
                }
                Ann.Step(_time);
                Ben.Step(_time);
            }
            return isDone();
        }

        /// <summary>As soon as the button is there.</summary>
        public bool Press(StuckSeat seat, PanelButton button) => Until(() => seat.Press(button), 10);

        public void CutLine(double seconds)
        {
            foreach (StuckSeat seat in new[] { Ann, Ben })
            {
                seat.Out.Time = seat.Out.CutFrom = _time;
                seat.Out.CutUntil = _time + seconds;
                seat.Out.Break();
            }
        }

        public override string ToString() => $"{Ann}; {Ben}";
    }

    private static int Tables => TableTennisTests.IsLong ? 4 : 2;

    public static void Run()
    {
        BackToWarmUp();
        AgainAndCorrected();
        CorrectedLate();
        PausedAtTheEnd();
        DiesInARally();
    }

    private static int Lines(StuckSeat seat) => seat.Log.TryGetValue(OldMatch, out List<string> lines) ? lines.Count : 0;

    private static bool IsWrittenOnce(StuckSeat seat, StuckSeat winner)
    {
        seat.Book.Standing(seat.Name, seat.Friend.Name, out int won, out int lost);
        return Lines(seat) == 1 && won == (seat == winner ? 1 : 0) && lost == 1 - won && seat.Book.Kept("Ann", "Ben") == null;
    }

    private static void BackToWarmUp()
    {
        string wrong = "";
        for (int seed = 0; seed < Tables; seed++)
        {
            var table = new Table(seed);
            bool isOver = table.PlayToTheEnd();
            StuckSeat winner = table.Winner, asks = seed % 2 == 0 ? table.Ann : table.Ben;
            bool isAsked = table.Press(asks, PanelButton.WarmUp) && table.Until(() => Table.IsAt(asks.Friend, PageKind.Asked), 1);
            table.Press(asks.Friend, PanelButton.NotYet);
            bool isRefused = table.Until(() => table.IsOver, 1);
            table.Press(asks, PanelButton.WarmUp);
            table.Press(asks.Friend, PanelButton.Yes);
            bool isBack = table.Until(() => Table.IsAt(table.Ann, PageKind.WarmUp) && Table.IsAt(table.Ben, PageKind.WarmUp), 1);
            bool isWritten = IsWrittenOnce(table.Ann, winner) && IsWrittenOnce(table.Ben, winner);
            bool isPlayed = table.Until(() => table.Ann.Game.Match.Truth.Strokes > 1 && table.Ben.Game.Match.Truth.Strokes > 1);
            wrong += isOver && isAsked && isRefused && isBack && isWritten && isPlayed ? ""
                : $" {seed}: {isOver} {isAsked} {isRefused} {isBack} {isWritten} {isPlayed}, {table}.";
        }
        Check("a button leads back to the warm-up, when the friend agrees", wrong == "", wrong);
    }

    /// <summary>One wants to play again, and the other one has seen the last point differently.</summary>
    private static void AgainAndCorrected()
    {
        string wrong = "";
        for (int seed = 0; seed < Tables; seed++)
        {
            var table = new Table(seed);
            table.PlayToTheEnd();
            StuckSeat winner = table.Winner, loser = winner.Friend;
            // His question is on its way when hers is asked, so for a moment both are open.
            loser.Press(PanelButton.WrongCall);
            table.Run(0.05);
            loser.Press(PanelButton.MyPoint);
            bool isAsked = winner.Press(PanelButton.Again);
            table.Press(winner, PanelButton.Yes);
            bool goesOn = table.Until(() => !winner.Game.Match.Truth.Score.IsOver && !loser.Game.Match.Truth.Score.IsOver, 2);
            table.Run(0.3);
            bool isGone = !winner.Talk.IsMyOfferOpen && !loser.Talk.DoesFriendOffer && Table.IsAt(winner, PageKind.Points) && Table.IsAt(loser, PageKind.Points);
            bool isPlayed = table.PlayToTheEnd() && winner.Game.Match.MatchId == OldMatch && loser.Game.Match.MatchId == OldMatch;
            wrong += isAsked && goesOn && isGone && isPlayed ? "" : $" {seed}: {isAsked} {goesOn} {isGone} {isPlayed}, {table}.";
        }
        Check("a match that goes on after Play again isn't ended by that question", wrong == "", wrong);

        // The one who took it back was cut off in that moment, so the friend still has the question.
        var game = new TennisGame(() => 5);
        var talk = new TennisTalk(1) { Me = 2 };
        var buttons = new TennisButtons(game, talk, _ => { });
        talk.Join(1);
        talk.Hear(1, new TableMessage { What = TableKind.Join, Version = TennisTalk.Version, Side = Side.B }, true, 1);
        MatchRules rules = ChainPlayer.Rules(PlayMode.Match, ServeRules.Normal, 1, Side.A);
        game.PlayFriend(new TennisMatch(9, 1, Side.A, rules, HelpLevel.Off, BatKind.AllRound, new DirectLink(() => null, () => 5)), GameKind.Points,
            HelpLevel.Off, BatKind.AllRound);
        talk.Hear(1, new TableMessage { What = TableKind.Offer, Version = TennisTalk.Version, Side = Side.B, Rules = rules, MatchId = 8 }, true, 5);
        buttons.See(new AroundPanel { HasSeenCard = true }, 5);
        Check("and nobody is asked for a new match in the middle of one", talk.DoesFriendOffer && buttons.Page == PageKind.Points, $"{talk.DoesFriendOffer} {buttons.Page}");

        // "Wrong call?" goes away with the next serve, so that one waits for a finger on its way there.
        var near = new AroundPanel { HasSeenCard = true, IsReached = true };
        bool before = game.IsReady;
        buttons.See(near, 5.1);
        bool isHeldBack = !game.IsReady;
        buttons.See(near, 7.9);
        isHeldBack &= !game.IsReady;
        buttons.See(near, 8.2);
        bool isOver = game.IsReady;
        buttons.See(new AroundPanel { HasSeenCard = true }, 8.3);
        bool after = game.IsReady;
        buttons.See(near, 8.4);
        Check("no serve while a finger is on its way to a button, but a hand that only hangs there stops nothing",
            before && isHeldBack && isOver && after && !game.IsReady, $"{before} {isHeldBack} {isOver} {after} {game.IsReady}");

        // Somebody who looks on wants to play. That can only be answered between two rallies.
        var asked = new AroundPanel { HasSeenCard = true, IsAsked = true };
        buttons.See(new AroundPanel { HasSeenCard = true }, 12);
        bool isFree = game.IsReady;
        buttons.See(asked, 12.1);
        bool waits = !game.IsReady;
        buttons.See(asked, 22);
        waits &= !game.IsReady;
        buttons.See(asked, 22.2);
        bool playsOn = game.IsReady;
        buttons.See(new AroundPanel { HasSeenCard = true }, 23);
        buttons.See(asked, 24);
        Check("a question of somebody who looks on holds up the next serve, but only once and for ten seconds",
            game.IsBallDead && isFree && waits && playsOn && !game.IsReady, $"{game.IsBallDead} {isFree} {waits} {playsOn} {game.IsReady}");
    }

    /// <summary>The ship's log can't take anything back, so it must not hear of a match that can still go on.</summary>
    private static void CorrectedLate()
    {
        string wrong = "";
        for (int seed = 0; seed < Tables; seed++)
        {
            var table = new Table(seed);
            table.PlayToTheEnd();
            StuckSeat loser = table.Winner.Friend;
            table.Run(150);
            bool isQuiet = Lines(table.Ann) + Lines(table.Ben) == 0;
            bool isAsked = table.Press(loser, PanelButton.WrongCall) && table.Press(loser, PanelButton.MyPoint) && table.Press(loser.Friend, PanelButton.Yes);
            bool goesOn = table.Until(() => !table.Ann.Game.Match.Truth.Score.IsOver && !table.Ben.Game.Match.Truth.Score.IsOver, 2);
            bool isPlayed = table.PlayToTheEnd();
            StuckSeat winner = table.Winner;
            table.Press(seed % 2 == 0 ? winner : loser, PanelButton.Leave);
            table.Run(1);
            bool isWritten = IsWrittenOnce(table.Ann, winner) && IsWrittenOnce(table.Ben, winner)
                && table.Ann.Log[OldMatch][0] == table.Ben.Log[OldMatch][0];
            wrong += isQuiet && isAsked && goesOn && isPlayed && isWritten ? ""
                : $" {seed}: {isQuiet} {isAsked} {goesOn} {isPlayed}, {Lines(table.Ann)} and {Lines(table.Ben)} lines, {table}.";
        }
        Check("a last point that is corrected after minutes: one line in the ship's log, with the real result", wrong == "", wrong);
    }

    /// <summary>An alarm or a time-out right after the last point. There is nothing left that anybody has to be ready for.</summary>
    private static void PausedAtTheEnd()
    {
        string wrong = "";
        for (int seed = 0; seed < Tables; seed++)
        {
            var table = new Table(seed);
            bool isAlarm = seed % 2 == 0;
            StuckSeat ann = table.Ann, ben = table.Ben;
            bool isLast = table.Until(() => ann.Game.Match != null && ann.Game.Match.Truth.Score.IsOver && ann.Game.Phase == Phase.Called, 400);
            if (isAlarm)
            {
                ann.IsAlarm = ben.IsAlarm = true;
            }
            else
            {
                table.Press(ann, PanelButton.TimeOut);
            }
            bool isPaused = table.Until(() => ann.Game.Phase == Phase.Paused && ben.Game.Phase == Phase.Paused, 2);
            table.Run(4);
            ann.IsAlarm = ben.IsAlarm = false;
            if (!isAlarm)
            {
                table.Press(ann, PanelButton.Ready);
            }
            bool isOver = table.Until(() => table.IsOver, 5);
            wrong += isLast && isPaused && isOver ? "" : $" {seed}: {isLast} {isPaused} {isOver}, {table}.";
        }
        Check("a pause that begins with the last point ends by itself", wrong == "", wrong);
    }

    /// <summary>The panel is dark in a rally. But when the friend's line dies in one, that rally never ends.</summary>
    private static void DiesInARally()
    {
        var table = new Table(1);
        bool isPlaying = table.Until(() => table.Ann.Buttons.IsDim && table.Ben.Buttons.IsDim, 60);
        table.CutLine(60);
        bool isSeen = table.Until(() => Table.IsAt(table.Ann, PageKind.Cut) && Table.IsAt(table.Ben, PageKind.Cut), 12);
        bool isRally = TennisPages.IsRally(table.Ann.Game.Phase) || TennisPages.IsRally(table.Ben.Game.Phase);
        bool canLeave = table.Ann.Press(PanelButton.Leave) && table.Ben.Press(PanelButton.Leave);
        Check("a line that dies in a rally leaves a panel that works", isPlaying && isSeen && isRally && canLeave && !table.Ann.IsAt && !table.Ben.IsAt,
            $"{isPlaying} {isSeen} {isRally} {canLeave}, {table}");
    }
}
