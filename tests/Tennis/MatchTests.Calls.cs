using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.

/// <summary>Wrong calls, leaving, and a match that goes on another day.</summary>
internal static partial class MatchTests
{
    private static void RunCalls()
    {
        WrongCalls();
        LostAnswers();
        SomebodyLeaves();
        GoesOnLater();
    }

    // ---------- Wrong calls ----------

    private enum Says { LoserAndYes, LoserAndNo, Winner, Both }

    /// <summary>The last point of the match was called wrongly. So it isn't over after all, if both say so.</summary>
    private static (bool IsOver, bool GoesOn, int Questions, bool IsSame) CallWrongly(int seed, Says who)
    {
        var game = new TwoPcs(Clean(seed));
        game.Run(2000, () => game.IsOver);
        TwoPcs.Pc won = game.A.Match.Truth.Score.Winner == Side.A ? game.A : game.B, lost = game.Other(won);
        int questions = 0;
        game.OnFrame = (pc, _) =>
        {
            foreach (News news in pc.News)
            {
                if (news.Kind == NewsKind.FriendAsks)
                {
                    questions++;
                    pc.Match.AgreeToFriend(who != Says.LoserAndNo);
                }
            }
        };
        FixTo toLoser = lost.Me == Side.A ? FixTo.A : FixTo.B;
        if (who == Says.Both)
        {
            lost.Match.Ask(AskKind.Fix, 0, FixTo.Let);
            won.Match.Ask(AskKind.Fix, 0, FixTo.Let);
        }
        else
        {
            (who == Says.Winner ? won : lost).Match.Ask(AskKind.Fix, 0, toLoser);
        }
        game.Run(3);
        bool isOver = AreBoth(game, Phase.Over), goesOn = !isOver && (PlaysOn(game) || game.IsOver); // It may end again soon.
        game.Run(20, () => AreSame(game));
        return (isOver, goesOn, questions, AreSame(game));
    }

    private static void WrongCalls()
    {
        int seeds = TableTennisTests.IsLong ? 12 : 2;
        var games = All(4 * seeds, i => CallWrongly((i + 3) / 4, (Says)(i % 4)));
        var by = Enumerable.Range(0, 4).Select(who => games.Where((_, i) => (i + 1) % 4 == who).ToArray()).ToArray();
        Check("tennis match: who lost the last point asks the friend, once", by[(int)Says.LoserAndYes].Concat(by[(int)Says.LoserAndNo]).All(game => game.Questions == 1));
        Check("tennis match: with his yes the match goes on", by[(int)Says.LoserAndYes].All(game => game.GoesOn));
        Check("tennis match: with his no it stays over", by[(int)Says.LoserAndNo].All(game => game.IsOver));
        Check("tennis match: a point that one gives away needs no yes", by[(int)Says.Winner].All(game => game.GoesOn && game.Questions == 0));
        Check("tennis match: both say so at once, and it goes on", by[(int)Says.Both].All(game => game.GoesOn));
        Check("tennis match: and both have the same after all of that", games.All(game => game.IsSame));
    }

    /// <summary>
    /// The line dies while a "no" is on its way, or an "I take it back". While the question is open nobody is ready to serve,
    /// so the one who didn't hear the answer waited for ever, and the other one had nothing left that he could press.
    /// </summary>
    private static void LostAnswers()
    {
        var games = All(2 * Games, i =>
        {
            Setting setting = Clean(i, 3);
            setting.Line.ForgetsEvents = true;
            var game = new TwoPcs(setting);
            bool isTakenBack = i % 2 == 0, isAsked = false, isAnswered = false;
            game.OnFrame = (pc, _) =>
            {
                foreach (News news in pc.News)
                {
                    if (news.Kind == NewsKind.Call && news.Call.Verdict == Verdict.Point && news.Call.For != pc.Me && !isAsked && game.Time > AFewRallies)
                    {
                        isAsked = true;
                        pc.Match.Ask(AskKind.Fix, 0, pc.Me == Side.A ? FixTo.A : FixTo.B);
                    }
                    if (news.Kind == NewsKind.FriendAsks && !isAnswered)
                    {
                        isAnswered = true;
                        game.CutLine(0.5);
                        if (isTakenBack)
                        {
                            game.Other(pc).Match.Ask(AskKind.Withdraw);
                        }
                        else
                        {
                            pc.Match.AgreeToFriend(false);
                        }
                    }
                }
            };
            game.Run(60, () => isAnswered);
            return (IsAnswered: isAnswered, GoesOn: PlaysOn(game, 12)); // It is said again within 2 s.
        });
        Check("tennis match: a no that gets lost with the line doesn't stop the game", games.All(game => game.IsAnswered && game.GoesOn),
            $"{games.Count(game => game.GoesOn)} of {games.Length} go on");
    }

    // ---------- Leaving ----------

    private static void SomebodyLeaves()
    {
        var games = All(10 * Games, i =>
        {
            var game = new TwoPcs(Clean(i));
            game.Run(AFewRallies + 0.17 * i); // In each part of a rally, and between them.
            if (i % 10 == 9)
            {
                game.A.Match.Ask(AskKind.Pause, TimeOut);
                game.Run(20, () => AreBoth(game, Phase.Paused));
            }
            TwoPcs.Pc leaves = i % 2 == 0 ? game.A : game.B;
            Phase from = leaves.Match.Truth.Phase;
            double since = game.Time;
            leaves.Match.Ask(AskKind.Stop);
            if (i % 4 == 0)
            {
                game.Other(leaves).Match.Ask(AskKind.Stop); // Both at once.
            }
            game.Run(20, () => game.IsOver);
            double took = game.Time - since;
            game.Run(3);
            return (From: from, Took: took, IsFine: game.IsOver && AreSame(game));
        });
        var phases = new HashSet<Phase>(games.Select(game => game.From));
        Check("tennis match: whoever leaves, and whenever, ends it for both", games.All(game => game.IsFine && game.Took < 1) && phases.Count >= 4,
            $"from {string.Join(", ", phases)}, after {games.Max(game => game.Took):F1} s at the most");
    }

    // ---------- Another day ----------

    private static void GoesOnLater()
    {
        static int Points(ScoreNow score) => 100 * (score.GamesA + score.GamesB) + score.A + score.B;
        var games = All(4 * Games, i =>
        {
            bool hasA = i % 4 is 0 or 1, hasB = i % 4 is 0 or 2;
            var game = new TwoPcs(Clean(i, 5));
            game.Run(AFewRallies + 2.3 * i);
            if (i % 3 == 0)
            {
                game.B.Match.Ask(AskKind.Pause, HeadsetOff); // A reason that is in the kept match, and isn't so any more.
                game.Run(20, () => game.A.Match.Truth.Phase == Phase.Paused);
            }
            ScoreNow before = game.A.Match.Truth.Score;
            game.StartAnew(game.A, hasA ? game.A.Match.ToSheet() : null, hasB ? game.B.Match.ToSheet() : null);
            game.Run(1.5);
            ScoreNow after = game.B.Match.Truth.Score;
            // In a break the robots say that they are ready after 5 s. The last resort helps later than this.
            return (HasOne: hasA || hasB, IsKept: Points(after) >= Points(before), GoesOn: PlaysOn(game, 9));
        });
        Check("tennis match: a kept match goes on, whoever of the two still has it", games.All(game => !game.HasOne || (game.IsKept && game.GoesOn)));
        Check("tennis match: and if neither has it, they begin a new one instead of waiting for each other", games.All(game => game.HasOne || game.GoesOn));
    }
}
