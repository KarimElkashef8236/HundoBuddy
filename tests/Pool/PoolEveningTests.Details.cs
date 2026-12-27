using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

// What only one of the two decides or does, and what both have to see in the same way.
internal static partial class PoolEveningTests
{
    private static int Lowest(uint balls)
    {
        int ball = 1;
        while (!PoolBalls.Has(balls, ball))
        {
            ball++;
        }
        return ball;
    }

    private static bool Strike(EveningPc pc, V3 way, double speed, double side = 0, double friction = CueKinds.Fresh)
    {
        PoolStrike strike = PoolStrike.Round(way, speed, side, 0, CueKind.Usual, pc.Match.Rules.IsStrict, friction);
        return pc.Match.Strike(pc.Match.Me, strike, pc.Shown, PoolWire.Stamp(pc.Shown));
    }

    /// <summary>Two who take their cues at almost the same moment, over every kind of line: there are balls, and both may strike.</summary>
    private static void SameMoment()
    {
        string bad = "";
        int empty = 0, stuck = 0;
        double longest = 0;
        var random = new Random(77);
        for (int i = 0; i < 300; i++)
        {
            var pair = new EveningPair(1000 + i, isLowerFirst: i % 2 == 0);
            if (i % 3 != 0)
            {
                pair.Bad();
            }
            pair.Run(1);
            pair.A.Take();
            pair.Run(random.NextDouble() * random.NextDouble() * 3);
            pair.B.Take();
            double from = pair.Time;
            bool isReady = pair.Until(() => pair.IsSame && pair.A.Match.MayStrike && pair.B.Match.MayStrike, 30);
            longest = Math.Max(longest, pair.Time - from);
            bool isEmpty = PoolBalls.Count(pair.A.Match.Layout.On) < 2 || PoolBalls.Count(pair.B.Match.Layout.On) < 2;
            empty += isEmpty ? 1 : 0;
            stuck += isReady ? 0 : 1;
            bad += (isEmpty || !isReady) && bad.Length < 500 ? $"{i}: {pair} {string.Join("/", pair.A.Lines)} {string.Join("/", pair.B.Lines)} " : "";
            bad += pair.Wrong;
        }
        Check("two who take a cue in the same moment have balls and may strike", bad.Length == 0,
            $"300 times, after {longest:0.0} s at the most, {empty} empty tables, {stuck} times stuck {bad}");
    }

    /// <summary>His game crashes after I have joined him and before his balls have arrived: then I have some of my own.</summary>
    private static void GoneAtOnce()
    {
        string bad = "";
        int caught = 0;
        for (int i = 0; i < 40; i++)
        {
            var pair = new EveningPair(1400 + i, isLowerFirst: i % 2 == 0).Bad();
            pair.Run(1);
            pair.B.Take();
            pair.Run(6);
            pair.A.Take();
            if (!pair.Until(() => pair.A.Evening.IsShared && pair.A.Match.IsEmpty, 30))
            {
                continue; // The balls came in the same picture.
            }
            caught++;
            pair.B.IsOn = false;
            bool isReady = pair.Until(() => !pair.A.Evening.IsShared && pair.A.Match.MayStrike && PoolBalls.Count(pair.A.Match.Layout.On) > 1, 20);
            bad += isReady && !pair.A.Evening.HasKept ? "" : $"{i}: {pair} ";
            bad += pair.Wrong;
        }
        Check("a friend who is gone before his balls have come leaves nobody at an empty table", caught > 10 && bad.Length == 0, $"{caught} times {bad}");
    }

    /// <summary>1 cm behind another ball and straight through it: the tip meets the cue ball twice. Only the setting makes it a foul.</summary>
    private static void DoubleHits()
    {
        string bad = "";
        int called = 0, plain = 0;
        for (int i = 0, seed = 300; i < 8; i++, seed++)
        {
            bool isStrict = i % 2 == 0;
            var pair = new EveningPair(seed, isLowerFirst: i % 4 < 2);
            pair.A.Evening.Wants = new PoolWants { Length = MatchLength.Short, Cloth = ClothSpeed.Normal, IsStrict = isStrict };
            pair.Agree(PoolButton.NineBall);
            pair.Bad();
            pair.Until(() => pair.IsSame && (pair.A.Match.Version >> 8 >= 2 && pair.A.Match.Now.Phase == PoolPhase.Shot || pair.A.Match.Now.Phase == PoolPhase.Match), 200);
            if (pair.A.Match.Now.Phase == PoolPhase.Match)
            {
                i--; // The 9 fell with the break: another evening.
                continue;
            }
            pair.A.Plays = pair.B.Plays = false;
            pair.Until(() => pair.IsSame, 30);
            // A shot that touches nothing, so that the other one may put the cue ball where he likes.
            EveningPc one = pair.A.Match.Now.Turn == pair.A.Match.Me ? pair.A : pair.B, other = one.Friend;
            one.Match.Do(one.Match.Me, PoolWish.PushOut);
            int shot = one.Match.Version >> 8;
            V3 away = new(one.Match.Layout.XOf(0) > 0 ? 1 : -1, 0, 0);
            Strike(one, away, 0.05);
            pair.Until(() => pair.IsSame && one.Match.Version >> 8 != shot, 30);
            if (other.Match.Now.Hand != CueBallHand.Anywhere)
            {
                Strike(one.Match.Now.Turn == one.Match.Me ? one : other, away, 0.05); // It was a push out, or he had to play on.
                pair.Until(() => pair.IsSame && one.Match.Version >> 8 == shot + 2, 30);
            }
            EveningPc plays = one.Match.Now.Turn == one.Match.Me ? one : other;
            PoolMatch match = plays.Match;
            int ball = Lowest(match.Now.On);
            double radius = TablePlan.Of(match.Rules.Table).Radius;
            V3 way = default;
            bool isPut = false;
            for (int k = 0; k < 48 && !isPut; k++)
            {
                way = new V3(Math.Cos(k * Math.PI / 24), Math.Sin(k * Math.PI / 24), 0);
                isPut = match.Put(match.Me, 0, match.Layout.XOf(ball) - way.x * (2 * radius + 0.01), match.Layout.YOf(ball) - way.y * (2 * radius + 0.01));
            }
            if (!isPut)
            {
                bad += $"{i}: no ball in hand: {pair} ";
                continue;
            }
            shot = match.Version >> 8;
            Strike(plays, way, 2);
            pair.Until(() => pair.IsSame && match.Version >> 8 != shot, 40);
            bool isFoul = pair.A.Match.Judge.Say.Contains(PoolCodes.DoubleHit), isTold = pair.B.Match.Judge.Say.Contains(PoolCodes.DoubleHit);
            called += isStrict && isFoul && isTold ? 1 : 0;
            plain += !isStrict && !isFoul && !isTold ? 1 : 0;
            bad += pair.IsSame ? pair.Wrong : $"{i}: {pair} ";
        }
        Check("a double hit is a foul on both PCs when the setting wants it, and else on none", called == 4 && plain == 4 && bad.Length == 0,
            $"{called} of 4 called, {plain} of 4 not {bad}");
    }

    /// <summary>His chalk is gone and mine isn't: what his bare tip does is seen in the same way by both.</summary>
    private static void BareTip()
    {
        string bad = "";
        int slipped = 0, held = 0;
        for (int i = 0; i < 6; i++)
        {
            var pair = new EveningPair(320 + i, isLowerFirst: i % 4 < 2).Bad();
            pair.A.Take();
            pair.B.Take();
            EveningPc plays = i % 2 == 0 ? pair.A : pair.B;
            pair.Until(() => pair.IsSame && plays.Match.MayStrike, 30);
            var chalk = new CueChalk { Counts = true };
            for (int k = 0; k < 8 && i < 3; k++)
            {
                chalk.Used();
            }
            // Between the two borders: a fresh tip still holds here.
            TablePlan table = TablePlan.Of(plays.Match.Rules.Table);
            double side = (table.Radius + table.TipRadius) * 0.5 * (CueChalk.Slips(CueChalk.Bare) + CueChalk.Slips(CueKinds.Fresh));
            int shot = plays.Match.Version >> 8;
            bool isStruck = Strike(plays, new V3(1, 0.2, 0), 3, side, chalk.Friction);
            pair.Until(() => pair.A.Match.Moment == PoolMoment.Shot && pair.B.Match.Moment == PoolMoment.Shot && pair.A.Match.Run.Known > 0.2 && pair.B.Match.Run.Known > 0.2, 10);
            bool isMine = pair.A.Match.Run.IsMiscue, isHis = pair.B.Match.Run.IsMiscue;
            slipped += i < 3 && isMine && isHis ? 1 : 0;
            held += i >= 3 && !isMine && !isHis ? 1 : 0;
            bad += isStruck && pair.Until(() => pair.IsSame && plays.Match.Version >> 8 != shot, 40) ? pair.Wrong : $"{i}: {pair} ";
        }
        Check("a tip without chalk slips on both PCs, a fresh one on none", slipped == 3 && held == 3 && bad.Length == 0, $"{slipped} and {held} of 3 {bad}");
    }

    /// <summary>
    /// Each of the two changes what stands around him whenever he likes, in the middle of shots as well. It is his alone: the
    /// friend hears nothing of it, and the balls don't care.
    /// </summary>
    private static void Rooms()
    {
        string bad = "";
        var random = new Random(9);
        var pairs = new List<EveningPair>();
        for (int i = 0; i < 2; i++)
        {
            EveningPair pair = Playing(330, PoolButton.EightBall);
            pairs.Add(pair);
            var rooms = new Dictionary<EveningPc, (RoomSteps Steps, HallFade Dark, int Chosen)>
            {
                [pair.A] = (new RoomSteps(), new HallFade(), 0), [pair.B] = (new RoomSteps(), new HallFade(), 0),
            };
            int changes = 0, inShots = 0;
            var seen = new HashSet<int>();
            for (double end = pair.Time + 60; pair.Time < end;)
            {
                pair.Step();
                foreach (EveningPc pc in new[] { pair.A, pair.B }.Where(_ => i == 1))
                {
                    (RoomSteps steps, HallFade dark, int chosen) = rooms[pc];
                    if (random.NextDouble() < pair.Dt)
                    {
                        chosen = (chosen + 1) % 3;
                        rooms[pc] = (steps, dark, chosen);
                        changes++;
                        inShots += pc.Match.Moment == PoolMoment.Shot ? 1 : 0;
                    }
                    dark.Step((float)pair.Dt);
                    steps.Step(true, (Surroundings)chosen, true, dark.IsFull, dark.Share > 0f, true, true, (float)pair.Dt);
                    PoolPage page = pc.Evening.Page(new PoolAround { HasSeenDanger = true, HasRoomBelow = true, Room = (byte)chosen }, out PoolPageFacts facts);
                    PanelButton[] buttons = PoolPages.Buttons(page, facts);
                    seen.Add(chosen);
                    bad += buttons.Length > 0 ? "" : $"no buttons on {page} ";
                }
            }
            bad += i == 0 || (changes > 60 && inShots > 10 && seen.Count == 3) ? "" : $"only {changes} changes, {inShots} in shots ";
            bad += pair.Until(() => pair.IsSame, 60) ? "" : $"{pair} ";
            bad += pair.Wrong;
        }
        bool isEqual = pairs[0].A.Match.Kept == pairs[1].A.Match.Kept && pairs[0].A.Match.Version == pairs[1].A.Match.Version;
        Check("two who change their surroundings all the time play the same match as two who don't", bad.Length == 0 && isEqual,
            $"{pairs[0].A} and {pairs[1].A} {bad}");
    }
}
