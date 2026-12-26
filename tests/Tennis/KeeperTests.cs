using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.

/// <summary>What is written down of a match, and when. The ship's log can't take anything back.</summary>
internal static class KeeperTests
{
    private static void Check(string name, bool ok, string detail = "") => Program.Check("tennis keeper: " + name, ok, detail);

    private const double Frame = 1.0 / 60;

    /// <summary>Two robots on one PC, without any delay.</summary>
    private sealed class Robots
    {
        public readonly TennisMatch A, B;
        private readonly Robot _one, _two;
        private double _now = 100;

        public Robots(uint id, int seed)
        {
            MatchRules rules = ChainPlayer.Rules(PlayMode.Match, ServeRules.Normal, 1, Side.A);
            A = new TennisMatch(id, 1, Side.A, rules, HelpLevel.Off, BatKind.AllRound, new DirectLink(() => B, () => _now));
            B = new TennisMatch(id, 1, Side.B, rules, HelpLevel.Off, BatKind.AllRound, new DirectLink(() => A, () => _now));
            _one = new Robot(RobotLevel.Club, seed);
            _two = new Robot(RobotLevel.Club, seed + 50);
        }

        public void Until(Func<bool> isDone)
        {
            for (double end = _now + 3600; !isDone() && _now < end;)
            {
                _now += Frame;
                Play(A, _one);
                Play(B, _two);
            }
        }

        private void Play(TennisMatch match, Robot robot)
        {
            match.Poll(_now);
            robot.Play(match, _now, _now + 0.03, 60, out FrameInput input);
            match.Frame(input);
            while (match.TryNews(out _))
            {
            }
        }
    }

    private static readonly string[] Sheets = new string[4];

    /// <summary>A real match of two robots, one or two points before its end, as it is kept in the book.</summary>
    /// <param name="which">0 to 3.</param>
    internal static string OldMatch(uint id, int which, bool isAnnAtA)
    {
        if (Sheets[which] == null)
        {
            var robots = new Robots(77, which);
            robots.Until(() => Math.Max(robots.A.Truth.Score.A, robots.A.Truth.Score.B) >= 10 && robots.A.Truth.Phase == Phase.Hold);
            Sheets[which] = robots.A.ToSheet();
        }
        return new KeptMatch
        {
            Id = id, NameA = isAnnAtA ? "Ann" : "Ben", NameB = isAnnAtA ? "Ben" : "Ann", Sheet = Sheets[which].Replace("1|77|", $"1|{id}|"),
            Rules = ChainPlayer.Rules(PlayMode.Match, ServeRules.Normal, 1, Side.A), A = 10, B = 9,
        }.ToString();
    }

    public static void Run()
    {
        TennisRecords book = TennisRecords.Read("");
        var log = new List<string>();
        var keeper = new MatchKeeper(() => book, (names, score, _) => log.Add($"{names[0]} {score} {names[1]}"), (_, _) => { });

        var robots = new Robots(9, 0);
        book.Keep("Ann", "Ben", OldMatch(9, 0, isAnnAtA: true));
        bool isGone = keeper.Keep(robots.A, "Ann", "Ben") && book.Kept("Ann", "Ben") == null;
        Check("the first point taken back: there is nothing to go on with", isGone);
        book.Keep("Ann", "Ben", OldMatch(8, 0, isAnnAtA: true));
        bool isLeft = !keeper.Keep(robots.A, "Ann", "Ben") && book.Kept("Ann", "Ben") != null;
        Check("but a new match without a point doesn't push out an old one", isLeft);
        keeper.PutAway(robots.A, "Ann", "Ben", 1, 1);
        bool isOld = keeper.IsKept(robots.A, "Ann", "Ben");
        book.Keep("Ann", "Ben", null);
        keeper.PutAway(robots.A, "Ann", "Ben", 1, 1);
        Check("and nobody is told that a match without a point is kept", !isOld && !keeper.IsKept(robots.A, "Ann", "Ben"));

        robots.Until(() => robots.A.Truth.Score.A + robots.A.Truth.Score.B >= 3);
        keeper.PutAway(robots.A, "Ann", "Ben", 1, 1);
        bool isKept = KeptMatch.TryRead(book.Kept("Ann", "Ben"), out KeptMatch kept) && kept.Id == 9 && !kept.IsOver && keeper.IsKept(robots.A, "Ann", "Ben");
        Check("one that isn't finished is kept, and nobody hears of a result", isKept && log.Count == 0 && Standing(book) == 0, $"{isKept} {log.Count}");

        robots.Until(() => robots.A.Truth.Score.IsOver);
        keeper.Keep(robots.A, "Ann", "Ben");
        bool isWaiting = KeptMatch.TryRead(book.Kept("Ann", "Ben"), out kept) && kept.IsOver;
        Check("one that is over waits, because its last point can still be corrected", isWaiting && log.Count == 0 && Standing(book) == 0,
            $"{isWaiting} {log.Count}");
        string crashed = book.Kept("Ann", "Ben");
        keeper.PutAway(robots.A, "Ann", "Ben", 1, 1);
        keeper.PutAway(robots.A, "Ann", "Ben", 1, 2);
        Check("put away, it is written down once, however often that happens", log.Count == 1 && Standing(book) == 1 && book.Kept("Ann", "Ben") == null,
            string.Join("; ", log));
        Check("and one that is written down isn't kept", !keeper.IsKept(robots.A, "Ann", "Ben"));

        // The friend never heard how it ended, and both go on with what he has. The end is another one then.
        TennisMatch winner = robots.A.Truth.Score.Winner == Side.A ? robots.A : robots.B;
        winner.Ask(AskKind.Fix, 0, FixTo.Let); // To give a point away nobody needs a yes.
        robots.Until(() => !robots.A.Truth.Score.IsOver);
        bool isOn = !robots.A.Truth.Score.IsOver;
        robots.Until(() => robots.A.Truth.Score.IsOver);
        keeper.PutAway(robots.A, "Ann", "Ben", 1, 3);
        string line = keeper.LineOf(robots.A, "Ann", "Ben", 1, 3);
        Check("gone on with after that, it still is one match in the book and in the ship's log", isOn && log.Count == 1 && Standing(book) == 1
            && book.Write().Contains(line), $"{isOn} {string.Join("; ", log)}");

        book = TennisRecords.Read("");
        book.Keep("Ann", "Ben", crashed);
        KeptMatch.TryRead(crashed, out kept);
        keeper.PutAwayLate(kept, 1, 3);
        Check("after a crash the result still gets into the book, and the friend's log has it already",
            log.Count == 1 && Standing(book) == 1 && book.Kept("Ann", "Ben") == null);
    }

    private static int Standing(TennisRecords book)
    {
        book.Standing("Ann", "Ben", out int won, out int lost);
        return won + lost;
    }
}
