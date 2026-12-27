using System;
using System.Collections.Generic;
using System.Diagnostics;
using HundoBuddy;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>Two PCs with a bad line between them always end up with the same match.</summary>
internal static partial class PoolTwoPlayers
{
    private const double Still = 0.0002; // Metres. More than that is a jump.

    private static readonly PoolGame[] Games =
    {
        PoolGame.EightBall, PoolGame.NineBall, PoolGame.Snooker, PoolGame.TenBall, PoolGame.Blackball, PoolGame.Straight, PoolGame.Killer,
        PoolGame.Speed,
    };

    public static void Run()
    {
        GoodLine();
        OtherBits();
        ABitOnTheTable();
        LostKinds();
        LongCuts();
        LeavesAndComesBack();
        BothAsk();
        ManyMatches();
        Touches();
        Practice();
        BothStrike();
        WithTheReferee();
        ByHand();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("pool, two PCs: " + name, ok, detail);

    private static PoolRules Rules(PoolGame game, byte race = 2)
    {
        PoolRules rules = PoolRules.Usual(game, MatchLength.Short);
        rules.RaceA = rules.RaceB = race;
        return rules;
    }

    private static bool IsOver(PoolPair pair) => pair.IsSame && pair.A.Match.Now.Phase == PoolPhase.Match;

    private static void CheckJump(string name, params PoolPair[] pairs)
    {
        double worst = 0;
        string where = "";
        foreach (PoolPair pair in pairs)
        {
            foreach (PoolPc pc in new[] { pair.A, pair.B })
            {
                where = pc.Jump > worst ? pc.JumpAt : where;
                worst = Math.Max(worst, pc.Jump);
            }
        }
        Check(name, worst < Still, $"{1000 * worst:0.00} mm {where}");
    }

    private static void GoodLine()
    {
        var pair = new PoolPair(1);
        pair.Begin(Rules(PoolGame.EightBall));
        bool isOver = pair.Until(() => IsOver(pair), 900);
        (int same, int other) = pair.Compare();
        Check("a match over a good line", isOver && other == 0, $"{pair}, {same} the same, {other} not");
        int waits = pair.A.Waits + pair.B.Waits;
        Check("nobody waits for a result on a good line", waits == 0, $"{waits} times, {pair.A.Shots} shots");
        CheckJump("no ball jumps", pair);
    }

    /// <summary>The friend's PC computes another shot each time. He sees the right end of it, and no ball jumps there.</summary>
    private static void OtherBits()
    {
        var pairs = new List<PoolPair>();
        int bent = 0, same = 0, other = 0, corrected = 0;
        string bad = "";
        for (int i = 0; i < 6; i++)
        {
            var pair = new PoolPair(2 + i);
            pairs.Add(pair);
            pair.A.Out.Bend = pair.B.Out.Bend = strike =>
            {
                bent++;
                strike.Strike.Speed += 9;
                strike.Strike.Side ^= 1;
                return strike;
            };
            pair.Begin(Rules(Games[i % Games.Length]));
            bool isOver = pair.Until(() => IsOver(pair), 1200);
            (int s, int o) = pair.Compare();
            same += s;
            other += o;
            corrected += pair.CompareFilms().Other;
            bad += isOver && o == 0 ? "" : $"{i}: {pair} {pair.First} ";
        }
        Check("each computes other bits than his friend, and both have the same match", bad.Length == 0 && corrected > 20,
            $"{bent} strikes, {corrected} ended elsewhere, {same} states the same, {other} not {bad}");
        CheckJump("the balls are led to the truth without a jump", pairs.ToArray());
    }

    /// <summary>A ball lies elsewhere on one of them, for no reason that anybody knows.</summary>
    private static void ABitOnTheTable()
    {
        int healed = 0;
        double longest = 0;
        var pairs = new List<PoolPair>();
        for (int i = 0; i < 10; i++)
        {
            var pair = new PoolPair(20 + i);
            pairs.Add(pair);
            pair.Begin(Rules(PoolGame.EightBall), Side.A);
            pair.Until(() => pair.IsSame && pair.A.Shots > i / 2, 300);
            pair.A.Plays = pair.B.Plays = false;
            PoolPc wrong = i % 2 == 0 ? pair.A : pair.B;
            wrong.Do("another bit", () => wrong.Match.Layout.X[3] ^= 1);
            double began = pair.Time;
            healed += pair.Until(() => pair.IsSame, 8) ? 1 : 0;
            longest = Math.Max(longest, pair.Time - began);
        }
        Check("a ball that lies elsewhere on one PC is found out", healed == pairs.Count, $"{healed} of {pairs.Count}, {longest:0.0} s at most");
        CheckJump("and it is put right without a jump", pairs.ToArray());
    }

    /// <summary>Not a fifth of everything is lost, but all of one kind for a while.</summary>
    private static void LostKinds()
    {
        string bad = "";
        var pairs = new List<PoolPair>();
        for (int i = 0; i < 12; i++)
        {
            var pair = new PoolPair(40 + i);
            pairs.Add(pair);
            pair.Line(0, 0, 0.03, 0.2).Begin(Rules(Games[i % 3]));
            byte type = (byte)(i % 4 == 0 ? 0 : PeerEvents.PoolStrike + i % 4 - 1);
            pair.A.Out.Eats = pair.B.Out.Eats = parcel => parcel.Type == type && pair.Time % 40 < 20;
            bool isOver = pair.Until(() => IsOver(pair), 2000);
            bad += isOver && pair.Compare().Other == 0 ? "" : $"without {type:x2}: {pair} {pair.First}";
        }
        Check("all messages of one kind are lost for 20 s, again and again", bad.Length == 0, bad);
        CheckJump("without a jump", pairs.ToArray());
    }

    private static void LongCuts()
    {
        string bad = "";
        var pairs = new List<PoolPair>();
        for (int i = 0; i < 16; i++)
        {
            var pair = new PoolPair(60 + i) { Dt = 1 / 30.0 };
            pairs.Add(pair);
            pair.Bad().Begin(Rules(Games[i % Games.Length]));
            for (int cut = 0; cut < 2; cut++)
            {
                pair.Run(7 + 1.7 * i);
                pair.Cut(60);
                pair.Run(60);
            }
            bool isOver = pair.Until(() => IsOver(pair), 1500);
            bad += isOver && pair.Compare().Other == 0 ? "" : $"{i}: {pair} ";
        }
        Check("the line is dead for a minute, twice in each match", bad.Length == 0, $"{pairs.Count} matches {bad}");
        CheckJump("no ball jumps after that", pairs.ToArray());
    }

    /// <summary>
    /// He goes in the middle of a shot, mine or his. I play on alone for a while or don't. Then he comes back with the match
    /// as he left it, or with nothing at all because his game has started anew.
    /// </summary>
    private static void LeavesAndComesBack()
    {
        string bad = "";
        int late = 0, kept = 0;
        var pairs = new List<PoolPair>();
        for (int i = 0; i < 24; i++)
        {
            var pair = new PoolPair(80 + i);
            pairs.Add(pair);
            PoolRules rules = Rules(Games[i % Games.Length], 5);
            pair.Bad().Begin(rules);
            Side striker = i % 2 == 0 ? Side.A : Side.B;
            pair.Until(() => pair.A.Match.Moment == PoolMoment.Shot && pair.A.Match.Version >> 8 > i % 5 && pair.A.Match.Now.Turn == striker, 400);
            pair.Run(0.1 * (i % 7));
            PoolPc stays = i % 3 == 0 ? pair.B : pair.A, goes = i % 3 == 0 ? pair.A : pair.B;
            goes.IsOn = false;
            pair.Run(3);
            bool goesOnAlone = i % 4 < 2;
            if (goesOnAlone)
            {
                stays.Do("alone", () => stays.Match.GoOn(2, Side.None, null));
                stays.PlaysBoth = true;
            }
            pair.Run(i % 5 == 4 ? 300 : 40);
            int alone = stays.Match.Version >> 8;
            goes.IsOn = true;
            stays.PlaysBoth = false;
            pair.A.Out.Clear();
            pair.B.Out.Clear();
            pair.A.Was.Clear();
            pair.B.Was.Clear();
            stays.Do("together", () => stays.Match.GoOn(3, stays.Me, stays.Out));
            if (i % 4 is 1 or 2)
            {
                goes.Begin(new PoolMatch(3, goes.Me, goes.Me, rules, Side.None, i, goes.Out, goes.Kit));
                goes.Match.JoinLate();
                late++;
            }
            else
            {
                goes.Do("back", () => goes.Match.GoOn(3, goes.Me, goes.Out));
                kept++;
            }
            bool isSame = pair.Until(() => pair.IsSame && stays.Match.Version >> 8 >= alone, 60);
            pair.Run(30);
            bool isOver = isSame && pair.Until(() => pair.IsSame, 60);
            bad += isOver && pair.Compare().Other == 0 ? "" : $"{i} (same {isSame}): {pair} ";
        }
        Check("a friend goes in the middle of a shot and comes back", bad.Length == 0, $"{kept} with the match, {late} without {bad}");
        CheckJump("no ball jumps when he goes or comes", pairs.ToArray());
    }

    /// <summary>Both have it. On the PC that was first nobody may be asked for it any more.</summary>
    private static bool IsDone(PoolPair pair, int version, ref int ghosts)
    {
        foreach (PoolPc pc in new[] { pair.A, pair.B })
        {
            ghosts += pc.Match.Version != version && pc.Match.OpenWish != PoolWish.None ? 1 : 0;
        }
        return pair.IsSame && pair.A.Match.Version != version;
    }

    private static void BothAsk()
    {
        string bad = "";
        int agreed = 0, asked = 0, atOnce = 0, ghosts = 0;
        for (int i = 0; i < 60; i++)
        {
            var pair = new PoolPair(120 + i);
            pair.Line(i < 20 ? 0.1 : 0.4, 0.1, 0.03, 0.15).Begin(Rules(PoolGame.EightBall, 5), Side.A);
            pair.Until(() => pair.IsSame && pair.A.Match.MayFix && pair.B.Match.MayFix && pair.A.Match.Now.Phase == PoolPhase.Shot
                && pair.A.Match.OpenWish == PoolWish.None && pair.B.Match.OpenWish == PoolWish.None, 300);
            pair.A.Plays = pair.B.Plays = false;
            pair.Run(2);
            int version = pair.A.Match.Version;
            bool isSameWish = i % 2 == 0;
            pair.A.Do("ask", () => pair.A.Match.Do(Side.A, PoolWish.AskFix, fix: PoolFix.PlayAgain));
            pair.B.Do("ask", () => pair.B.Match.Do(Side.B, isSameWish ? PoolWish.AskFix : PoolWish.AskStalemate, fix: PoolFix.PlayAgain));
            if (isSameWish)
            {
                bool isDone = pair.Until(() => IsDone(pair, version, ref ghosts), 25);
                agreed += isDone ? 1 : 0;
                bad += isDone ? "" : $"{i}: {pair} ";
                continue;
            }
            pair.Until(() => IsDone(pair, version, ref ghosts), 10);
            if (pair.A.Match.Version != version)
            {
                // It was to A's own disadvantage, so nobody had to be asked. And B's question was about something else then.
                bool isGone = pair.IsSame && pair.B.Match.OpenWish == PoolWish.None;
                atOnce += isGone ? 1 : 0;
                bad += isGone ? "" : $"{i} at once: {pair} ";
                continue;
            }
            // That of A stands, and B is asked.
            bool isAsked = pair.B.Match.OpenWish == PoolWish.AskFix && pair.B.Match.OpenFix == PoolFix.PlayAgain
                && pair.B.Match.Asker == Side.A && pair.A.Match.Asker == Side.A;
            pair.B.Match.Do(Side.B, PoolWish.No);
            bool isAnswered = pair.Until(() => pair.A.Match.OpenWish == PoolWish.None, 15) && pair.A.Match.Version == version;
            asked += isAsked && isAnswered ? 1 : 0;
            bad += isAsked && isAnswered ? "" : $"{i} asked {isAsked}: {pair} ";
        }
        Check("what is done already is never asked again", ghosts == 0, $"{ghosts} pictures with such a question");
        Check("both ask in the same moment", bad.Length == 0, $"{agreed} times the same, {asked} times another thing, {atOnce} done at once {bad}");
    }

    private static void ManyMatches()
    {
        const int Matches = 200;
        int over = 0, same = 0, other = 0, shots = 0, racks = 0, waits = 0, films = 0, corrected = 0;
        double worst = 0, waited = 0, played = 0;
        string bad = "", where = "";
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < Matches; i++)
        {
            var pair = new PoolPair(100 + i) { Dt = 1 / 30.0 };
            pair.Bad().Begin(Rules(Games[i % Games.Length], (byte)(1 + i % 2)));
            bool isOver = pair.Until(() => IsOver(pair), 1500);
            over += isOver ? 1 : 0;
            (int s, int o) = pair.Compare();
            same += s;
            other += o;
            (int f, int c) = pair.CompareFilms();
            films += f;
            corrected += c;
            bad = bad.Length == 0 && (!isOver || o > 0) ? $"match {i}: {pair}, first {pair.First}" : bad;
            foreach (PoolPc pc in new[] { pair.A, pair.B })
            {
                shots += pc.Shots;
                racks += pc.Racks;
                waits += pc.Waits;
                waited += pc.WaitsFor;
                where = pc.Jump > worst ? $"match {i}: {pc.JumpAt}" : where;
                worst = Math.Max(worst, pc.Jump);
            }
            played += pair.Time;
        }
        Check($"{Matches} matches of all games over a line that loses a fifth", over == Matches && other == 0,
            $"{over} ended the same, {same} states the same, {other} not, {shots / 2} shots, {racks / 2} racks {bad}");
        Check("each shot ends the same on both PCs by itself, and nothing has to be corrected", corrected == 0 && films > 1000,
            $"{films} the same, {corrected} not");
        Check("no ball jumps in any of them", worst < Still, $"{1000 * worst:0.00} mm {where}");
        Check("the friend's result is almost always there before the balls lie still", waited < 0.03 * played,
            $"{waits} waits, {waited:0} s of {2 * played:0} s, {clock.Elapsed.TotalSeconds:0.0} s to compute");
    }
}
