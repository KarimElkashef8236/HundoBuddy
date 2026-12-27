using System;
using System.Collections.Generic;
using HundoBuddy;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// Somebody stands in the ship without a cue and looks on. He has to see the balls and cues of the one who plays, and for
/// whoever plays nothing may be different.
/// </summary>
internal static class PoolOnlookTests
{
    private static readonly PoolButton[] Games = { PoolButton.EightBall, PoolButton.NineBall, PoolButton.Snooker, PoolButton.TenBall, PoolButton.Straight,
        PoolButton.Blackball, PoolButton.Killer, PoolButton.Speed };

    private static readonly BallView[] One = new BallView[PoolBalls.Most], Other = new BallView[PoolBalls.Most];

    public static void Run()
    {
        AtTheComputer();
        AtPractice();
        AtTwo();
        InTheMiddle();
        Cues();
        Pockets();
        Touches();
        TakesACue();
        ItEnds();
        SameNumbers();
        AnotherOne();
        SameStrike();
        LostGoodbye();
        Lines();
        Unchanged();
        Chaos();
        NobodyLooks();
        Garbage();
    }

    private static void Check(string name, bool isRight, string detail = "") => Program.Check("pool, looking on: " + name, isRight, detail);

    /// <summary>What somebody who looks on sees, next to what is really there, picture by picture.</summary>
    private sealed class Watch
    {
        private readonly EveningPc _player, _onlooker;
        private double _lastSame, _strikeSince = -1;

        public Watch(EveningPc player, EveningPc onlooker)
        {
            _player = player;
            _onlooker = onlooker;
        }

        /// <summary>The longest time in which the balls lay still at the player's and otherwise at the onlooker's.</summary>
        public double Longest;
        /// <summary>How far a rolling ball was from where it is at the same moment of the player's film, and how often that was looked at.</summary>
        public double Off;
        public int Rolling, Resting;
        /// <summary>How long after the player's PC the balls start to roll here.</summary>
        public double Late;

        public void Look(double time)
        {
            PoolMatch real = _player.Match, seen = _onlooker.SeenMatch;
            if (real == null || !_onlooker.Looks)
            {
                _lastSame = time;
                return;
            }
            bool isStill = real.Moment == PoolMoment.Rest;
            if (!isStill || (seen != null && seen.Number == real.Number && seen.Kept == real.Kept && seen.CalledPocket == real.CalledPocket
                && seen.Moment == PoolMoment.Rest && _onlooker.Evening.Onlooker.LastGame == _player.Evening.LastGame))
            {
                _lastSame = time;
                Resting += isStill ? 1 : 0;
            }
            Longest = Math.Max(Longest, time - _lastSame);
            bool isRunning = real.Moment == PoolMoment.Shot && seen != null && seen.Moment == PoolMoment.Shot && seen.Number == real.Number
                && seen.Version >> 8 == real.Version >> 8;
            if (real.Moment == PoolMoment.Shot && _strikeSince < 0)
            {
                _strikeSince = time;
            }
            if (isRunning && _strikeSince >= 0)
            {
                Late = Math.Max(Late, _strikeSince < double.MaxValue ? time - _strikeSince : 0);
                _strikeSince = double.MaxValue;
            }
            _strikeSince = real.Moment == PoolMoment.Shot ? _strikeSince : -1;
            double at = isRunning ? _onlooker.Shown - seen.RunBegan : -1;
            if (at < 0 || at > Math.Min(real.Run.Known, seen.Run.Known))
            {
                return;
            }
            real.Run.At(at, One);
            seen.Run.At(at, Other);
            for (int i = 0; i < PoolBalls.Most; i++)
            {
                if (One[i].IsThere && Other[i].IsThere)
                {
                    Rolling++;
                    Off = Math.Max(Off, (One[i].Place - Other[i].Place).Len);
                }
            }
        }

        public void Run(EveningPair pair, double seconds)
        {
            _lastSame = pair.Time;
            for (double end = pair.Time + seconds; pair.Time < end;)
            {
                pair.Step();
                Look(pair.Time);
            }
        }

        public override string ToString() => $"{Longest:0.00} s other balls, {1000 * Off:0.00} mm off in {Rolling} looks, strikes {Late:0.00} s late";
    }

    /// <summary>A plays the computer at this game, by the buttons.</summary>
    private static EveningPair Computer(int seed, PoolButton game, bool isBad = false)
    {
        var pair = new EveningPair(seed, isLowerFirst: seed % 2 == 0);
        if (isBad)
        {
            pair.Bad();
        }
        pair.Run(2);
        pair.A.Evening.Wants = new PoolWants { Length = MatchLength.Normal, Cloth = ClothSpeed.Normal, IsCalled = seed % 3 != 0 };
        pair.A.Take();
        pair.Run(1);
        Begin(pair.A, game);
        return pair;
    }

    private static void Begin(EveningPc pc, PoolButton game)
    {
        pc.Press(PoolButton.OtherGame);
        if (game is not (PoolButton.EightBall or PoolButton.NineBall or PoolButton.Snooker))
        {
            pc.Press(PanelButton.NextPage);
        }
        pc.Press(game, PoolButton.Hard);
        if (game != PoolButton.Blackball)
        {
            pc.Press(PoolButton.Start);
        }
    }

    /// <summary>Every game against the computer: both sides' shots roll as they do at the player's, and everything lies as there.</summary>
    private static void AtTheComputer()
    {
        string bad = "";
        double good = 0, worst = 0, off = 0, late = 0;
        int shots = 0, seen = 0;
        for (int i = 0; i < 2 * Games.Length; i++)
        {
            bool isBad = i >= Games.Length;
            EveningPair pair = Computer(1400 + i, Games[i % Games.Length], isBad);
            pair.B.Looks = true;
            var watch = new Watch(pair.A, pair.B);
            watch.Run(pair, isBad ? 150 : 90);
            shots += pair.A.Shots;
            seen += pair.B.Seen;
            good = isBad ? good : Math.Max(good, watch.Longest);
            worst = isBad ? Math.Max(worst, watch.Longest) : worst;
            late = isBad ? late : Math.Max(late, watch.Late);
            off = Math.Max(off, watch.Off);
            bool isRight = watch.Longest < (isBad ? 6 : 1.5) && watch.Off < 0.001 && watch.Rolling > 1000 && pair.B.Seen > (isBad ? 0.5 : 0.95) * pair.A.Shots;
            bad += isRight ? "" : $"{Games[i % Games.Length]}{(isBad ? " on a bad line" : "")}: {watch}, {pair.B.Seen} of {pair.A.Shots} strikes, {pair} ";
            bad += pair.Wrong;
        }
        Check("every game against the computer, at rest and rolling, also over a bad line", bad.Length == 0,
            $"{seen} of {shots} strikes, at most {1000 * off:0.00} mm off and {late:0.00} s late, other balls for {good:0.0} s, on a bad line {worst:0.0} s {bad}");
    }

    /// <summary>Practice: balls are put anywhere, racks are set up, and the cue ball is struck.</summary>
    private static void AtPractice()
    {
        string bad = "";
        for (int i = 0; i < 8; i++)
        {
            var pair = new EveningPair(1440 + i, isLowerFirst: i % 2 == 0);
            if (i % 2 == 1)
            {
                pair.Bad();
            }
            pair.Run(2);
            pair.B.Looks = true;
            pair.A.Practises = 0.3;
            pair.A.Take();
            var watch = new Watch(pair.A, pair.B);
            for (int n = 0; n < 8; n++)
            {
                watch.Run(pair, 12);
                pair.Until(() => pair.A.Match.MayStrike, 60);
                pair.A.Match.Put(pair.A.Match.Me, 1 + n, -0.6 + 0.1 * n, 0.3);
            }
            pair.A.Practises = 0;
            watch.Run(pair, 30);
            bool isRight = watch.Longest < (i % 2 == 1 ? 6 : 1.5) && watch.Off < 0.001 && watch.Rolling > 500 && pair.B.SeenMatch.Rules.Game == PoolGame.Practice;
            Begin(pair.A, i % 4 < 2 ? PoolButton.Snooker : PoolButton.Killer); // Without hanging up his cue. For snooker it is another table.
            watch.Run(pair, 30);
            isRight &= watch.Longest < (i % 2 == 1 ? 6 : 1.5) && pair.B.SeenMatch.Rules.Equals(pair.A.Match.Rules) && pair.B.SeenMatch.Rules.Game != PoolGame.Practice;
            bad += (isRight ? "" : $"{i}: {watch} {pair} ") + pair.Wrong;
        }
        Check("practice, also over a bad line", bad.Length == 0, bad);
    }

    /// <summary>Two play, and a third one looks on. He gets the strikes of both from one of them.</summary>
    private static void AtTwo()
    {
        string bad = "";
        double longest = 0;
        int shots = 0, seen = 0;
        for (int i = 0; i < 2 * Games.Length; i++)
        {
            bool isBad = i >= Games.Length;
            EveningPair pair = new EveningPair(1460 + i, isLowerFirst: i % 2 == 0).WithThird(id: (ushort)(i % 3 == 0 ? 0x101 : 9));
            if (isBad)
            {
                pair.Bad();
            }
            pair.Agree(Games[i % Games.Length]);
            pair.C.Looks = true;
            pair.Run(3);
            var watch = new Watch(pair.C.Evening.Onlooker.Player == pair.A.Id ? pair.A : pair.B, pair.C);
            int before = pair.A.Shots, seenBefore = pair.C.Seen;
            watch.Run(pair, isBad ? 120 : 80);
            (int struck, int rolled) = (pair.A.Shots - before, pair.C.Seen - seenBefore);
            shots += struck;
            seen += rolled;
            longest = Math.Max(longest, watch.Longest);
            bool isRight = watch.Longest < (isBad ? 6 : 1.5) && watch.Off < 0.001 && watch.Rolling > 1000 && rolled > (isBad ? 0.5 : 0.95) * struck - 1;
            bad += isRight ? "" : $"{Games[i % Games.Length]}{(isBad ? " on a bad line" : "")}: {watch}, {rolled} of {struck} strikes, {pair} ";
            bad += pair.Until(() => pair.IsSame, 60) ? "" : $"the two have other balls: {pair} ";
            bad += pair.Wrong;
        }
        Check("a third one sees the match of two, also over a bad line", bad.Length == 0, $"{seen} of {shots} strikes, other balls for {longest:0.0} s at most {bad}");
    }

    /// <summary>He comes in the middle of a shot. He sees no balls until they lie still, and then the right ones.</summary>
    private static void InTheMiddle()
    {
        string bad = "";
        double longest = 0;
        for (int i = 0; i < 12; i++)
        {
            EveningPair pair = Computer(1500 + i, Games[i % Games.Length], isBad: i % 2 == 1);
            pair.Until(() => pair.A.Match.Moment == PoolMoment.Shot && pair.A.Match.Run.Known > 1 && pair.A.Shown - pair.A.Match.RunBegan > 0.4, 120);
            pair.B.Looks = true;
            bool isEmpty = true;
            while (pair.A.Match.Moment == PoolMoment.Shot)
            {
                isEmpty &= pair.B.SeenMatch == null;
                pair.Step();
            }
            double from = pair.Time;
            bool isThere = pair.Until(() => pair.B.SeenMatch != null, 10);
            longest = Math.Max(longest, pair.Time - from);
            var watch = new Watch(pair.A, pair.B);
            pair.Run(6);
            watch.Run(pair, 30);
            bad += isEmpty && isThere && watch.Longest < 6 && watch.Off < 0.001 ? "" : $"{i}: {isEmpty} {isThere} {watch} {pair} ";
            bad += pair.Wrong;
        }
        Check("who comes in the middle of a shot gets the balls when they lie still", bad.Length == 0, $"after {longest:0.0} s at most {bad}");
    }

    /// <summary>The player's cue, and the computer's or the friend's as he sees it. They move as they do there.</summary>
    private static void Cues()
    {
        string bad = "";
        double far = 0;
        int robots = 0, near = 0;
        EveningPair pair = Computer(1520, PoolButton.EightBall);
        pair.B.Looks = true;
        var robot = new List<(double Time, V3 Tip)>();
        pair.Run(5);
        for (int i = 0; i < 3000; i++)
        {
            pair.Step();
            if (pair.A.Evening.TryRobot(pair.A.Shown, out CueView view))
            {
                robot.Add((pair.Time, view.Tip));
            }
            if (!pair.B.Evening.Onlooker.CueOf(pair.A.Id).TryCue(pair.B.Shown, out CueMessage cue))
            {
                bad = "no cue ";
                continue;
            }
            far = Math.Max(far, (cue.Tip - EveningPc.CueAt(pair.A.Shown).Tip).Len);
            if (robot.Count > 30 && pair.B.Evening.Onlooker.OtherCueOf(pair.A.Id).TryCue(pair.B.Shown, out CueMessage second))
            {
                double nearest = 9;
                for (int n = robot.Count - 1; n > 0 && robot[n].Time > pair.Time - 0.4; n--)
                {
                    V3 from = robot[n - 1].Tip, way = robot[n].Tip - from;
                    double part = way.Len > 1e-6 ? Math.Max(0, Math.Min(1, V3.Dot(second.Tip - from, way) / V3.Dot(way, way))) : 0;
                    nearest = Math.Min(nearest, (V3.Add(from, way, part) - second.Tip).Len);
                }
                robots++;
                near += nearest < 0.03 ? 1 : 0;
            }
        }
        bool isAlone = pair.B.Evening.Onlooker.CueOf(99) == null;
        // The tip goes 1 m/s at most, and is seen a little more than a tenth of a second later. The computer's is much faster
        // when it strikes, and here it is only sent twenty times a second.
        Check("the player's cue and the computer's", bad.Length == 0 && far < 0.3 && robots > 500 && near > 0.95 * robots && isAlone,
            $"{1000 * far:0} mm behind, the computer's on its way in {near} of {robots} pictures {bad}");

        pair = new EveningPair(1521).WithThird();
        pair.Agree(PoolButton.NineBall);
        pair.C.Looks = true;
        pair.Run(5);
        PoolOnlooker onlooker = pair.C.Evening.Onlooker;
        EveningPc his = onlooker.Player == pair.A.Id ? pair.A : pair.B, other = his == pair.A ? pair.B : pair.A;
        double most = 0;
        bool isThere = true;
        for (int i = 0; i < 600; i++)
        {
            pair.Step();
            isThere &= onlooker.CueOf(his.Id).TryCue(pair.C.Shown, out CueMessage cue) & onlooker.OtherCueOf(his.Id).TryCue(pair.C.Shown, out CueMessage second);
            most = Math.Max(most, Math.Max((cue.Tip - EveningPc.CueAt(his.Shown).Tip).Len, (second.Tip - EveningPc.CueAt(other.Shown).Tip).Len));
        }
        Check("the cues of two who play", isThere && most < 0.5 && onlooker.CueOf(other.Id) == null, $"{1000 * most:0} mm behind");
    }

    /// <summary>A pocket that is called is lit up for the onlooker as well, before the strike.</summary>
    private static void Pockets()
    {
        string bad = "";
        int called = 0, lit = 0;
        for (int i = 0; i < 6; i++)
        {
            EveningPair pair = Computer(1531 + 3 * i, i % 2 == 0 ? PoolButton.EightBall : PoolButton.Straight);
            pair.B.Looks = true;
            byte last = 7;
            for (int n = 0; n < 4000; n++)
            {
                pair.Step();
                byte now = pair.A.Match.Moment == PoolMoment.Rest ? pair.A.Match.CalledPocket : (byte)7;
                if (now != last && now != 7)
                {
                    called++;
                    lit += pair.Until(() => pair.B.SeenMatch?.CalledPocket == now || pair.A.Match.Moment == PoolMoment.Shot, 1)
                        && pair.B.SeenMatch?.CalledPocket == now ? 1 : 0;
                }
                last = now;
            }
            bad += pair.Wrong;
        }
        Check("called pockets", bad.Length == 0 && called > 10 && lit >= 0.9 * called, $"{lit} of {called} {bad}");
    }

    /// <summary>
    /// The tip meets the ball again on its way, of the one whom he looks at and of the other one. No sheet comes until the
    /// balls lie still, so he can only have it from the touch itself.
    /// </summary>
    private static void Touches()
    {
        string bad = "";
        for (int i = 0; i < 8; i++)
        {
            EveningPair pair = new EveningPair(1545 + i, isLowerFirst: i % 4 < 2).WithThird();
            pair.C.Looks = true;
            pair.A.Take();
            pair.Run(1);
            pair.B.Take();
            pair.Until(() => pair.IsSame && pair.C.SeenMatch?.Moment == PoolMoment.Rest && pair.C.SeenMatch.Kept == pair.A.Match.Kept, 20);
            EveningPc one = i % 2 == 0 ? pair.A : pair.B, his = pair.C.Evening.Onlooker.Player == pair.A.Id ? pair.A : pair.B;
            var way = PoolStrike.Round(new V3(1, 0.02 * i, -0.05), 1, 0, 0, CueKind.Usual, one.Match.Rules.IsStrict);
            one.Match.Strike(one.Match.Me, way, one.Shown, PoolWire.Stamp(one.Shown));
            pair.Run(0.2);
            bool isTouched = one.Match.Touch(one.Match.Me, PoolTouch.Round(one.Shown - one.Match.RunBegan, 2.5, 0, 0));
            pair.Run(0.4);
            var watch = new Watch(his, pair.C);
            watch.Run(pair, 1);
            bad += isTouched && watch.Rolling > 100 && watch.Off < 0.001 ? "" : $"{i}: {isTouched} {watch} {pair} ";
            watch.Run(pair, 15);
            bad += (watch.Longest < 1.5 && watch.Resting > 30 ? "" : $"{i}, at rest: {watch} {pair} ") + pair.Wrong;
        }
        Check("the tip meets the ball again on its way", bad.Length == 0, bad);
    }

    /// <summary>The onlooker takes a cue himself, at any time. Then it goes on as it always has.</summary>
    private static void TakesACue()
    {
        string bad = "";
        for (int i = 0; i < 24; i++)
        {
            bool isPractice = i % 3 == 0;
            EveningPair pair;
            if (isPractice)
            {
                pair = new EveningPair(1560 + i, isLowerFirst: i % 2 == 0);
                pair.Run(2);
                pair.A.Take();
                pair.A.Practises = 0.5;
            }
            else
            {
                pair = Computer(1560 + i, Games[i % Games.Length], isBad: i % 4 == 1);
            }
            pair.A.Answers = pair.B.Answers = false;
            pair.B.Looks = true;
            pair.Run(20 + i);
            bad += pair.B.SeenMatch != null ? "" : $"{i}: he saw nothing {pair} ";
            pair.A.Practises = 0;
            pair.B.Take();
            bad += pair.B.Evening.Onlooker.IsLooking || pair.B.SeenMatch != null ? $"{i}: he still looks on " : "";
            if (isPractice)
            {
                bad += pair.Until(() => pair.IsSame && pair.A.Match.MayStrike && pair.B.Match.MayStrike, 30) ? "" : $"{i}: other balls {pair} ";
            }
            else
            {
                bool isAsked = pair.Until(() => Array.IndexOf(pair.A.Buttons, PanelButton.Yes) >= 0 || Array.IndexOf(pair.B.Buttons, PanelButton.Yes) >= 0, 30);
                bad += isAsked ? "" : $"{i}: nobody was asked {pair} ";
                pair.A.Answers = pair.B.Answers = true;
                bad += pair.Until(() => pair.IsSame, 40) ? "" : $"{i}: not together {pair} ";
            }
            pair.Run(12);
            int sent = pair.A.Out.ForCrowd;
            pair.Run(20);
            bad += pair.A.Out.ForCrowd == sent && !pair.A.Evening.HasCrowd ? "" : $"{i}: still sent to nobody ";
            bad += pair.Wrong;
        }
        Check("he takes a cue: practice is shared, and in a game the question comes", bad.Length == 0, bad);
    }

    /// <summary>The player hangs up his cue, his game crashes, he begins another game, or the onlooker walks away.</summary>
    private static void ItEnds()
    {
        string bad = "";
        for (int i = 0; i < 16; i++)
        {
            bool isMoving = i >= 8;
            EveningPair pair = Computer(1600 + i, Games[i % 3], isBad: i % 2 == 1);
            pair.B.Looks = true;
            pair.Run(20);
            pair.Until(() => pair.A.Match.Moment == PoolMoment.Shot == isMoving, 60);
            bad += pair.B.SeenMatch != null ? "" : $"{i}: he saw nothing {pair} ";
            switch (i / 2 % 4)
            {
                case 0:
                    pair.A.Evening.Leave();
                    bad += pair.Until(() => pair.B.SeenMatch == null, 15) ? "" : $"{i}: he left, and the balls are there {pair} ";
                    pair.A.Take();
                    break;
                case 1:
                    pair.A.IsOn = false;
                    bad += pair.Until(() => pair.B.SeenMatch == null, 1) ? "" : $"{i}: he crashed, and the balls are there {pair} ";
                    pair.A.Evening.Clear();
                    pair.A.IsOn = true;
                    pair.Run(2);
                    pair.A.Take();
                    break;
                case 2:
                    pair.A.Evening.Leave();
                    pair.A.Take();
                    pair.Run(0.5);
                    Begin(pair.A, i % 3 == 2 ? PoolButton.EightBall : PoolButton.Snooker);
                    break;
                default:
                    pair.B.Looks = false;
                    pair.Run(12);
                    int sent = pair.A.Out.ForCrowd;
                    pair.Run(20);
                    bad += pair.A.Out.ForCrowd == sent && pair.B.SeenMatch == null ? "" : $"{i}: it doesn't end when he goes away ";
                    pair.B.Looks = true;
                    break;
            }
            pair.Run(12);
            var watch = new Watch(pair.A, pair.B);
            watch.Run(pair, 25);
            bool isRight = watch.Longest < 6 && watch.Resting > 30 && pair.B.SeenMatch != null && pair.B.SeenMatch.Rules.Equals(pair.A.Match.Rules);
            bad += (isRight ? "" : $"{i}: afterwards {watch} {pair} ") + pair.Wrong;
        }
        Check("the player leaves, crashes or changes the table, or he walks away and comes back", bad.Length == 0, bad);
    }

    /// <summary>
    /// Two who practise together put a ball somewhere in the same moment, so there are two tables with the same numbers. One
    /// of them takes over the other one's then, and so does whoever looks on at him.
    /// </summary>
    private static void SameNumbers()
    {
        string bad = "";
        int taken = 0;
        for (int i = 0; i < 12; i++)
        {
            EveningPair pair = new EveningPair(1615 + i, isLowerFirst: i % 2 == 0).WithThird();
            pair.C.Looks = true;
            pair.Run(1);
            (EveningPc first, EveningPc second) = i % 4 < 2 ? (pair.A, pair.B) : (pair.B, pair.A);
            first.Take();
            pair.Run(3);
            second.Take();
            pair.Until(() => pair.IsSame, 20);
            pair.Run(3);
            if (i % 4 is 1 or 2)
            {
                first.Evening.Leave(); // Then he looks at the second one, and goes on with that when the first one is back.
                pair.Run(3);
                first.Take();
                pair.Until(() => pair.IsSame, 20);
                pair.Run(3);
            }
            EveningPc his = pair.C.Evening.Onlooker.Player == pair.A.Id ? pair.A : pair.B, other = his == pair.A ? pair.B : pair.A;
            his.Match.Put(his.Match.Me, 1, 0.2, 0.3);
            uint own = his.Match.Kept;
            if (i % 3 != 0)
            {
                pair.Run(0.04);
            }
            other.Match.Put(other.Match.Me, 2, -0.3, 0.2);
            pair.Run(0.7);
            taken += his.Match.Kept != own ? 1 : 0;
            var watch = new Watch(his, pair.C);
            watch.Run(pair, 8);
            bad += pair.IsSame && watch.Longest < 2 && watch.Resting > 100 ? "" : $"{i}: {watch} {pair} ";
            string right = PoolOnlooker.Write(his.Match, false, his.Evening.LastGame), whole = PoolSheet.Whole(his.Match);
            pair.C.Evening.Onlooker.HearSheet(other.Id, (char)(right[0] ^ 1) + right.Substring(1));
            foreach (string text in new[] { null, "", "a", "ab", "z", "abc", "abcd", whole, "a" + whole, "ia" + whole, "ai" + whole, "aZ" + whole })
            {
                pair.C.Evening.Onlooker.HearSheet(his.Id, text);
            }
            pair.Run(0.1);
            bad += pair.C.SeenMatch?.Kept == his.Match.Kept ? "" : $"{i}: he took something that wasn't for him ";
            bad += pair.Wrong;
        }
        Check("two change the balls in the same moment, and texts that make no sense", bad.Length == 0 && taken > 0, $"{taken} times {bad}");
    }

    /// <summary>One of two goes, and he sees the other one. And two who play by themselves aren't mixed up.</summary>
    private static void AnotherOne()
    {
        string bad = "";
        for (int i = 0; i < 6; i++)
        {
            EveningPair pair = new EveningPair(1620 + i, isLowerFirst: i % 2 == 0).WithThird();
            pair.A.Answers = pair.B.Answers = false;
            pair.C.Looks = true;
            pair.Run(1);
            pair.A.Take();
            pair.Run(3);
            Begin(pair.A, PoolButton.EightBall);
            pair.Run(3);
            pair.B.Take();
            pair.Run(3);
            foreach (EveningPc pc in new[] { pair.A, pair.B })
            {
                pc.ReadPanel();
                if (Array.IndexOf(pc.Buttons, PanelButton.NotYet) >= 0)
                {
                    pc.Press(PanelButton.NotYet);
                }
            }
            pair.Run(3);
            pair.B.Practises = 0.5;
            bool isApart = !pair.A.Evening.IsShared && pair.C.Evening.Onlooker.Player == pair.A.Id;
            var watch = new Watch(pair.A, pair.C);
            watch.Run(pair, 40);
            bad += isApart && watch.Longest < 1.5 && watch.Off < 0.001 && watch.Rolling > 100 ? "" : $"{i}: {isApart} {watch} {pair} ";
            pair.A.Evening.Leave();
            pair.Run(6);
            watch = new Watch(pair.B, pair.C);
            watch.Run(pair, 30);
            bad += pair.C.Evening.Onlooker.Player == pair.B.Id && watch.Longest < 1.5 && watch.Rolling > 100 ? "" : $"{i}, the other one: {watch} {pair} ";
            bad += pair.Wrong;
        }
        Check("two play by themselves: he sees the first one, and when he goes the second one", bad.Length == 0, bad);
    }

    /// <summary>
    /// Two who practise together strike in the same moment, and one of the strikes is taken back. The onlooker may have seen
    /// just that one. He sees the one that counts as soon as the player does.
    /// </summary>
    private static void SameStrike()
    {
        string bad = "";
        int changed = 0;
        double longest = 0;
        for (int i = 0; i < 24; i++)
        {
            EveningPair pair = new EveningPair(1720 + i, isLowerFirst: i % 2 == 0).WithThird();
            pair.C.Looks = true;
            pair.Run(1);
            (EveningPc first, EveningPc second) = i % 4 < 2 ? (pair.A, pair.B) : (pair.B, pair.A);
            first.Take();
            pair.Run(3);
            second.Take();
            pair.Until(() => pair.IsSame, 20);
            pair.Run(3);
            if (i % 3 != 0)
            {
                first.Evening.Leave(); // Then he looks at the second one, and goes on with that when the first one is back.
                pair.Run(3);
                first.Take();
                pair.Until(() => pair.IsSame, 20);
                pair.Run(3);
            }
            EveningPc his = pair.C.Evening.Onlooker.Player == pair.A.Id ? pair.A : pair.B, other = his == pair.A ? pair.B : pair.A;
            Strike(his, 1);
            PoolStrike own = his.Match.LastStrike;
            if (i % 2 == 0)
            {
                pair.Run(0.04);
            }
            Strike(other, -1);
            pair.Until(() => !his.Match.LastStrike.Equals(own), 0.5);
            changed += his.Match.LastStrike.Equals(own) ? 0 : 1;
            double from = pair.Time;
            bool isRight = pair.Until(() => pair.C.SeenMatch.LastStrike.Equals(his.Match.LastStrike) && pair.C.SeenMatch.Version == his.Match.Version, 5);
            longest = Math.Max(longest, pair.Time - from);
            bad += isRight && pair.Time - from < 0.3 ? "" : $"{i}: after {pair.Time - from:0.0} s {pair} ";
            var watch = new Watch(his, pair.C);
            watch.Run(pair, 15);
            bad += (pair.IsSame && watch.Longest < 1.5 && watch.Off < 0.001 && watch.Rolling > 100 ? "" : $"{i}: {watch} {pair} ") + pair.Wrong;
        }
        Check("two strike in the same moment, and he sees the strike that counts", bad.Length == 0 && changed > 6,
            $"{changed} times it was another one, seen after {longest:0.00} s {bad}");
    }

    /// <summary>Into the rack, from this side or that.</summary>
    private static void Strike(EveningPc pc, int side) => pc.Match.Strike(pc.Match.Me, PoolStrike.Round(new V3(1, 0.03 * side, -0.05), 3 + side, 0, 0,
        CueKind.Usual, pc.Match.Rules.IsStrict), pc.Shown, PoolWire.Stamp(pc.Shown));

    /// <summary>
    /// One of two hangs up his cue and stays to look on, and that word gets lost on its way to the third one, for whom his
    /// "I look on" went on counting as a word of somebody who plays.
    /// </summary>
    private static void LostGoodbye()
    {
        string bad = "";
        for (int i = 0; i < 16; i++)
        {
            EveningPair pair = new EveningPair(1750 + i, isLowerFirst: i % 2 == 0).WithThird((ushort)(i % 3 == 0 ? 0 : 9));
            pair.C.Looks = true;
            pair.Run(1);
            pair.A.Take();
            pair.Run(3);
            pair.B.Take();
            pair.Until(() => pair.IsSame, 20);
            pair.Run(i % 5);
            EveningPc his = pair.C.Evening.Onlooker.Player == pair.A.Id ? pair.A : pair.B, other = his == pair.A ? pair.B : pair.A;
            int lost = 0;
            his.Out.Also[0].Eats = parcel =>
            {
                bool isGoodbye = lost == 0 && parcel.Type == PeerEvents.PoolTable && PoolCodec.TryRead(parcel.Floats, out PoolTableMessage message)
                    && message.Word == PoolTableWord.Leave;
                lost += isGoodbye ? 1 : 0;
                return isGoodbye;
            };
            his.Looks = i % 4 != 3;
            his.Evening.Leave();
            other.Practises = 0.5;
            pair.Run(20);
            PoolTalk talk = pair.C.Evening.Talk;
            bool isRight = lost == 1 && talk.FreeEnd != Side.None && pair.C.Evening.Onlooker.Player == other.Id;
            var watch = new Watch(other, pair.C);
            watch.Run(pair, 15);
            other.Practises = 0;
            pair.C.Take();
            isRight &= pair.Until(() => pair.C.Evening.IsShared && other.Evening.IsShared && other.Evening.Talk.Opponent == pair.C.Id
                && pair.C.Match.Number == other.Match.Number && pair.C.Match.Kept == other.Match.Kept, 30);
            bad += (isRight && watch.Longest < 1.5 && watch.Rolling > 0 ? "" : $"{i}: lost {lost}, {watch} {pair} ") + pair.Wrong;
        }
        Check("a goodbye gets lost, and whoever said it looks on: the third one sees who plays, and can take the free cue", bad.Length == 0, bad);
    }

    /// <summary>In practice the lines on the cloth and the rack are of the game that the player has played last, not of the onlooker's.</summary>
    private static void Lines()
    {
        string bad = "";
        for (int i = 0; i < 4; i++)
        {
            var pair = new EveningPair(1780 + i, isLowerFirst: i % 2 == 0);
            pair.Run(1);
            pair.B.Take(); // He has played something else before.
            pair.Run(1);
            Begin(pair.B, PoolButton.NineBall);
            pair.Run(2);
            pair.B.Evening.Leave();
            pair.B.Looks = true;
            pair.A.Take();
            pair.Run(5);
            PoolOnlooker onlooker = pair.B.Evening.Onlooker;
            bool isRight = onlooker.Match?.Rules.Game == PoolGame.Practice && onlooker.LastGame == PoolGame.EightBall && pair.B.Evening.LastGame == PoolGame.NineBall;
            pair.A.Press(PoolButton.OtherGame);
            pair.A.Press(PanelButton.NextPage);
            pair.A.Press(PoolButton.Straight, PoolButton.Practice);
            pair.Run(3);
            isRight &= onlooker.Match?.Rules.Game == PoolGame.Practice && onlooker.LastGame == PoolGame.Straight;
            bad += (isRight ? "" : $"{i}: {onlooker.LastGame} {pair} ") + pair.Wrong;
        }
        // He only asks the friend for another game. The balls stay as they are, but the lines on his own table are new ones already.
        EveningPair asks = new EveningPair(1785).WithThird();
        asks.C.Looks = true;
        asks.Run(1);
        asks.A.Take();
        asks.Run(3);
        asks.B.Take();
        asks.Until(() => asks.IsSame, 20);
        asks.Run(3);
        asks.B.Answers = false;
        asks.A.Press(PoolButton.OtherGame);
        asks.A.Press(PanelButton.NextPage);
        asks.A.Press(PoolButton.Straight, PoolButton.WithFriend, PoolButton.Start);
        asks.Run(2);
        PoolEvening his = asks.A.Evening;
        bad += asks.C.Evening.Onlooker.Player == asks.A.Id && his.Match.Rules.Game == PoolGame.Practice && his.LastGame == PoolGame.Straight
            && asks.C.Evening.Onlooker.LastGame == PoolGame.Straight ? "" : $"asked: {his.LastGame} {asks.C.Evening.Onlooker.LastGame} {asks} ";
        bad += asks.Wrong;
        Check("in practice he sees the lines of the player's last game", bad.Length == 0, bad);
    }

    /// <summary>The same evenings with and without somebody who looks on: every state of the match comes at the same moment.</summary>
    private static void Unchanged()
    {
        string bad = "";
        int states = 0;
        for (int i = 0; i < 6; i++)
        {
            var lists = new[] { new List<string>(), new List<string>() };
            for (int looks = 0; looks < 2; looks++)
            {
                EveningPair pair = new EveningPair(1640 + i, isLowerFirst: i % 2 == 0).WithThird();
                if (i % 2 == 1)
                {
                    pair.Bad();
                }
                pair.C.Looks = looks == 1;
                pair.Agree(Games[i]);
                string last = "";
                for (int n = 0; n < 3000; n++)
                {
                    pair.Step();
                    string now = $"{pair.A} {pair.B} {pair.A.Page} {pair.B.Page} {pair.A.Out.Sheets} {pair.B.Out.Sheets}";
                    if (now != last)
                    {
                        lists[looks].Add($"{n} {now}");
                    }
                    last = now;
                }
                bad += looks == 1 && pair.C.Seen < 3 ? $"{i}: he saw {pair.C.Seen} strikes " : "";
            }
            states += lists[0].Count;
            int first = 0;
            while (first < lists[0].Count && first < lists[1].Count && lists[0][first] == lists[1][first])
            {
                first++;
            }
            bad += first == lists[0].Count && first == lists[1].Count ? "" : $"{i}: other at {first}: {lists[0][Math.Min(first, lists[0].Count - 1)]} ";
        }
        Check("nothing is different for the two who play", bad.Length == 0, $"{states} states {bad}");
    }

    /// <summary>
    /// Three who press every button, take cues and hang them up, walk to the table and away, while the line is bad and one of
    /// the games crashes. Afterwards one of them plays, and the other two see it.
    /// </summary>
    private static void Chaos()
    {
        string bad = "";
        int seen = 0, shots = 0;
        for (int i = 0; i < 8; i++)
        {
            EveningPair pair = new EveningPair(1700 + i, isLowerFirst: i % 2 == 0).WithThird(id: (ushort)(i % 3 == 0 ? 0 : 9)).Bad();
            var random = new Random(1700 + i);
            EveningPc[] all = { pair.A, pair.B, pair.C };
            for (int part = 0; part < 12; part++)
            {
                foreach (EveningPc pc in all)
                {
                    pc.Presses = 0.4;
                    pc.Practises = 0.3;
                    pc.Walks = 0.03;
                    pc.Looks = random.Next(4) != 0;
                    pc.IsStopped = random.Next(8) == 0;
                    pc.HasPictures = random.Next(12) != 0;
                    pc.IsAboard = random.Next(12) != 0;
                    pc.Answers = random.Next(3) != 0;
                    if (!pc.IsAboard)
                    {
                        pc.Evening.Leave();
                    }
                }
                pair.Run(25);
                if (random.Next(8) == 0)
                {
                    pair.B.IsOn = false;
                    pair.Run(3);
                    pair.RestartB();
                    all[1] = pair.B;
                }
            }
            foreach (EveningPc pc in all)
            {
                pc.Presses = pc.Walks = pc.Practises = 0;
                pc.IsStopped = false;
                pc.HasPictures = pc.IsAboard = pc.Answers = pc.Looks = true;
                pc.Evening.Leave();
                shots += pc.Shots;
                seen += pc.Seen;
            }
            string was = pair.ToString();
            pair.Good();
            pair.Run(10);
            EveningPc player = all[i % 3];
            player.Take();
            player.Practises = 0.5;
            pair.Run(5);
            foreach (EveningPc pc in all)
            {
                if (pc != player)
                {
                    var watch = new Watch(player, pc);
                    watch.Run(pair, 20);
                    bad += watch.Longest < 1.5 && watch.Rolling > 0 && pc.SeenMatch != null ? "" : $"{i}, {pc.Name}: {watch} {pair} after {was} ";
                }
            }
            bad += pair.Wrong;
        }
        Check("three who press, come, go and crash: afterwards one plays, and the others see it", bad.Length == 0 && seen > 60,
            $"{seen} strikes seen, {shots} struck {bad}");
    }

    /// <summary>Nobody is near the table, or nobody else is there: nothing is sent for him.</summary>
    private static void NobodyLooks()
    {
        string bad = "";
        for (int i = 0; i < 4; i++)
        {
            EveningPair pair = Computer(1660 + i, Games[i]);
            if (i % 2 == 0)
            {
                pair.B.IsAboard = false;
                pair.B.Looks = true;
            }
            pair.Run(120);
            bad += pair.A.Out.ForCrowd == 0 && !pair.A.Evening.HasCrowd && pair.B.SeenMatch == null && pair.A.Shots > 3 ? ""
                : $"{i}: {pair.A.Out.ForCrowd} messages for nobody {pair} ";
        }
        EveningPair watched = Computer(1665, PoolButton.EightBall);
        watched.B.Looks = true;
        watched.Run(5);
        (int before, int shots, double from) = (watched.A.Out.ForCrowd, watched.A.Shots, watched.Time);
        watched.Run(120);
        int sent = watched.A.Out.ForCrowd - before;
        bad += sent < 8 * (watched.A.Shots - shots) + 8 ? "" : $"{sent} messages for {watched.A.Shots - shots} shots ";
        Check("nothing is sent when nobody looks, and little when somebody does", bad.Length == 0,
            $"{sent} messages for {watched.A.Shots - shots} shots in {watched.Time - from:0} s {bad}");
    }

    /// <summary>A picture with somebody who looks on makes no garbage, on either of the PCs.</summary>
    private static void Garbage()
    {
        EveningPair pair = Computer(1670, PoolButton.EightBall);
        pair.B.Looks = true;
        pair.Run(20);
        pair.Until(() => pair.A.Match.Moment == PoolMoment.Rest && pair.B.SeenMatch?.Moment == PoolMoment.Rest && pair.B.SeenMatch.Kept == pair.A.Match.Kept, 30);
        PoolEvening player = pair.A.Evening, onlooker = pair.B.Evening;
        double playersNow = pair.A.Now, onlookersNow = pair.B.Now;
        onlooker.LookOn(onlookersNow, true); // What he says every three seconds is no matter of a picture.
        double garbage = Tennis.FlightTests.Allocates(() =>
        {
            playersNow += 0.0001;
            onlookersNow += 0.0001;
            player.TryStep(playersNow, out _);
            onlooker.LookOn(onlookersNow, true);
            onlooker.Work(4000);
            onlooker.Onlooker.Play(onlookersNow);
            onlooker.Onlooker.Match.Balls(onlookersNow, One);
        });
        Check("a picture makes no garbage", garbage == 0 && player.HasCrowd && onlooker.Onlooker.Match != null, $"{garbage:0} bytes");
    }
}
