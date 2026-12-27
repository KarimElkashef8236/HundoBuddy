using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>The rules: every case of data/cases.json that belongs to a game of the pool table, and thousands of matches by chance.</summary>
internal static class PoolRefereeTests
{
    public static void Run()
    {
        Cases();
        Breaks();
        Hints();
        WhoSaysYes();
        NewFourteen();
        Nonsense();
        Letters();
        FactsAsBits();
        SpeedFouls();
        RandomMatches();
        Words();
        Costs();
    }

    private static Side Other(Side side) => side == Side.A ? Side.B : side == Side.B ? Side.A : Side.None;

    // ---------- The cases ----------

    private static void Cases()
    {
        var skipped = new Dictionary<string, int>();
        int count = 0, wrong = 0, unlike = 0;
        foreach (Dictionary<string, object> file in PoolCases.All())
        {
            string id = (string)file["id"], name = (string)file["game"];
            if (!PoolCases.TryGame(name, out PoolGame game))
            {
                skipped[name] = skipped.TryGetValue(name, out int before) ? before + 1 : 1;
                continue;
            }
            count++;
            PoolRules rules = PoolCases.RulesOf(game, file.Part("rules")), turned = Swap(rules);
            PoolReferee match = PoolCases.MatchOf(game, rules, file.Part("state")), mirror = new(in turned, Side.A);
            mirror.Standing = Swap(match.Standing);
            foreach (Dictionary<string, object> step in ((List<object>)file["do"]).Cast<Dictionary<string, object>>())
            {
                PoolAct act = PoolCases.ActOf(step);
                match.Step(in act);
                act.Who = Other(act.Who);
                mirror.Step(in act);
                unlike += AreMirrored(match, mirror) ? 0 : 1;
            }
            foreach (KeyValuePair<string, object> expected in file.Part("expect"))
            {
                string want = PoolCases.Show(expected.Value), got = PoolCases.Show(match, expected.Key);
                if (want != got)
                {
                    wrong++;
                    Program.Check($"pool rules: {id} {file["name"]}", false, $"{expected.Key} is {got}, expected {want}. Said {PoolCases.Show(match, "say")}");
                }
            }
        }
        Program.Check("pool rules: all cases of our games", wrong == 0 && count == 290, $"{count} cases, {wrong} differences");
        Program.Check("pool rules: each case comes out the same with A and B in each other's place", unlike == 0, unlike + " steps differ");
        string left = string.Join(", ", skipped.OrderBy(pair => pair.Key).Select(pair => pair.Value + " " + pair.Key));
        Program.Check("pool rules: the cases that are looked at elsewhere, or belong to no game of ours", left == "23 carom, 17 geometry, 8 lag, 12 practice", left);
    }

    private static PoolRules Swap(PoolRules r)
    {
        (r.RaceA, r.RaceB) = (r.RaceB, r.RaceA);
        (r.StartA, r.StartB) = (r.StartB, r.StartA);
        (r.TargetA, r.TargetB) = (r.TargetB, r.TargetA);
        (r.LivesA, r.LivesB) = (r.LivesB, r.LivesA);
        return r;
    }

    private static PoolReferee.Stand Swap(PoolReferee.Stand s)
    {
        static PoolReferee.Pair Turned(PoolReferee.Pair pair) => new(pair.B, pair.A);
        s.Turn = Other(s.Turn);
        s.Breaker = Other(s.Breaker);
        s.Winner = Other(s.Winner);
        s.OldTurn = Other(s.OldTurn);
        s.Group = s.Group == BallGroup.Low ? BallGroup.High : s.Group == BallGroup.High ? BallGroup.Low : BallGroup.None;
        s.Points = Turned(s.Points);
        s.Racks = Turned(s.Racks);
        s.Fouls = Turned(s.Fouls);
        s.Lives = Turned(s.Lives);
        s.Times = Turned(s.Times);
        s.Penalties = Turned(s.Penalties);
        (s.Hinted.A, s.Hinted.B) = (s.Hinted.B, s.Hinted.A);
        return s;
    }

    private static bool AreMirrored(PoolReferee one, PoolReferee other)
    {
        PoolRules rules = other.Rules;
        var probe = new PoolReferee(in rules, Side.A);
        probe.Standing = Swap(one.Standing);
        return probe.Check() == other.Check() && one.Say.SequenceEqual(other.Say) && one.Rack == other.Rack && one.Worth == other.Worth
            && one.Spots.Select(s => (s.Ball, s.Spot)).SequenceEqual(other.Spots.Select(s => (s.Ball, s.Spot)));
    }

    // ---------- Single things ----------

    private static void Play(PoolReferee match, params string[] events)
    {
        var act = new PoolAct { Kind = PoolActKind.Shot, Facts = PoolCases.FactsOf(events) };
        match.Step(in act);
    }

    /// <summary>The highest breaks there are, which everybody who plays snooker knows.</summary>
    private static void Breaks()
    {
        foreach ((int reds, bool isFree, int most) in new[] { (15, false, 147), (10, false, 107), (6, false, 75), (15, true, 155) })
        {
            PoolRules rules = PoolRules.Usual(PoolGame.Snooker);
            rules.Reds = (byte)reds;
            var match = new PoolReferee(in rules, Side.A);
            match.Standing.IsFree = isFree;
            if (isFree)
            {
                Play(match, "hit 16", "pot 16 1");
                Play(match, "hit 21", "pot 21 1");
            }
            for (int red = 1; red <= reds; red++)
            {
                Play(match, "hit " + red, $"pot {red} 1");
                Play(match, "hit 21", "pot 21 1");
            }
            for (int ball = PoolBalls.Yellow; ball <= PoolBalls.Black; ball++)
            {
                Play(match, "hit " + ball, $"pot {ball} 1");
            }
            PoolSituation now = match.Now;
            Program.Check($"pool rules: the highest break with {reds} reds{(isFree ? " and a free ball" : "")} is {most}",
                now.PointsA == most && now.Run == most && now.PointsB == 0 && now.Winner == Side.A, $"{now.PointsA}:{now.PointsB}, run {now.Run}, {now.Phase}");
        }
    }

    private static void Hints()
    {
        PoolRules rules = PoolRules.Usual(PoolGame.EightBall);
        var match = new PoolReferee(in rules, Side.A);
        Play(match, "hit 1", "rail 1", "rail 2", "rail 3", "rail 4");
        Play(match, "hit 3", "push", "rail 3");
        bool isTold = match.Say.Contains(PoolCodes.PushHint) && !match.Say.Exists(PoolCodes.IsFoul) && match.Now.Turn == Side.A;
        Play(match, "hit 3", "double", "rail 3");
        bool isOtherTold = match.Say.Contains(PoolCodes.DoubleHint);
        Play(match, "hit 3", "push", "rail 3");
        Program.Check("pool rules: a push is no foul unless both want it, and each is told so once",
            isTold && isOtherTold && match.Say.Count == 1, $"{isTold} {isOtherTold} {PoolCases.Show(match, "say")}");
        rules.IsStrict = true;
        match = new PoolReferee(in rules, Side.A);
        Play(match, "hit 1", "rail 1", "rail 2", "rail 3", "rail 4");
        Play(match, "hit 3", "push", "rail 3");
        Program.Check("pool rules: with Double hits it is one", match.Say.SequenceEqual(new[] { PoolCodes.Push }) && match.Worth == 0, PoolCases.Show(match, "say"));
    }

    /// <summary>What makes no sense changes nothing and says so.</summary>
    /// <summary>
    /// Straight pool: where the last ball and the cue ball go when the next balls come. The whole table of the rule, for
    /// each place of the last ball the three places of the cue ball: free, in the rack, on the head spot.
    /// </summary>
    private static void NewFourteen()
    {
        (NearRack Ball, string Want)[] rows =
        {
            (NearRack.Potted, "15 | 15 line | 15"),
            (NearRack.InTheRack, "14 9=Head | 15 line | 14 9=Centre"),
            (NearRack.BehindTheLine, "14 | 14 0=Head | 14"),
            (NearRack.OnHeadSpot, "14 | 14 0=Centre | 14"),
            (NearRack.Free, "14 | 14 line | 14"),
        };
        var wrong = new List<string>();
        foreach ((NearRack ball, string want) in rows)
        {
            var got = new List<string>();
            foreach (NearRack cue in new[] { NearRack.Free, NearRack.InTheRack, NearRack.OnHeadSpot })
            {
                PoolRules rules = PoolRules.Usual(PoolGame.Straight);
                var match = new PoolReferee(in rules, Side.A);
                match.Standing.Phase = PoolPhase.Shot;
                match.Standing.Hand = CueBallHand.No;
                match.Standing.Left = ball == NearRack.Potted ? 0x10u : 0x210;
                PoolFacts facts = PoolCases.FactsOf(new[] { "hit 4", "pot 4 1" });
                facts.LastBallAt = ball;
                facts.CueBallAt = cue;
                var act = new PoolAct { Kind = PoolActKind.Shot, Facts = facts };
                match.Step(in act);
                got.Add((match.Rack == PoolRackWish.Full ? "15" : match.Rack == PoolRackWish.Fourteen ? "14" : "none")
                    + string.Concat(match.Spots.Select(spot => $" {spot.Ball}={spot.Spot}")) + (match.Now.Hand == CueBallHand.Line ? " line" : ""));
            }
            if (string.Join(" | ", got) != want)
            {
                wrong.Add($"{ball}: {string.Join(" | ", got)}, expected {want}");
            }
        }
        Program.Check("pool rules: the last ball and the cue ball make room for fourteen new ones", wrong.Count == 0, string.Join("; ", wrong));
    }

    /// <summary>"Wrong call?" about a foul, a miss and a pot, from both: whoever gives something away needs no yes.</summary>
    private static void WhoSaysYes()
    {
        const byte Yes = PoolCodes.Corrected, Ask = PoolCodes.NeedsYes, Same = PoolCodes.NothingToChange;
        PoolFix[] fixes = { PoolFix.WasFoul, PoolFix.PlayAgain, PoolFix.WasGood };
        (string Name, string[] Shot, byte[] Shooter, byte[] Friend)[] calls =
        {
            ("a foul", new[] { "hit 9", "rail 9" }, new[] { Same, Ask, Ask }, new[] { Same, Yes, Yes }),
            ("a miss", new[] { "hit 1", "rail 1" }, new[] { Yes, Ask, Same }, new[] { Ask, Yes, Same }),
            ("a pot", new[] { "hit 1", "pot 1 2" }, new[] { Yes, Yes, Same }, new[] { Ask, Ask, Same }),
        };
        var wrong = new List<string>();
        foreach ((string name, string[] shot, byte[] shooter, byte[] friend) in calls)
        {
            for (int i = 0; i < 6; i++)
            {
                PoolRules rules = PoolRules.Usual(PoolGame.EightBall);
                var match = new PoolReferee(in rules, Side.A);
                match.Standing.Phase = PoolPhase.Shot;
                match.Standing.Hand = CueBallHand.No;
                match.Standing.Group = BallGroup.Low;
                Play(match, shot);
                int before = match.Check();
                byte want = (i < 3 ? shooter : friend)[i % 3];
                var act = new PoolAct { Kind = PoolActKind.Fix, Fix = fixes[i % 3], Who = i < 3 ? Side.A : Side.B };
                match.Step(in act);
                bool isAsStood = match.Check() == before;
                if (!match.Say.SequenceEqual(new[] { want }) || isAsStood != (want != Yes))
                {
                    wrong.Add($"{name}, {act.Who} says {act.Fix}: {PoolCases.Show(match, "say")}, expected {PoolCases.Word(want)}");
                }
                act.IsAgreed = true;
                match.Step(in act);
                if (want == Ask && !match.Say.SequenceEqual(new[] { Yes }))
                {
                    wrong.Add($"{name}, {act.Who} says {act.Fix} and the friend agrees: {PoolCases.Show(match, "say")}");
                }
            }
        }
        Program.Check("pool rules: whoever gives something away needs no yes, and nothing changes without one", wrong.Count == 0, string.Join(" | ", wrong));
    }

    private static void Nonsense()
    {
        PoolRules rules = PoolRules.Usual(PoolGame.NineBall);
        var match = new PoolReferee(in rules, Side.None);
        bool isGood = match.Now.Phase == PoolPhase.Lot && match.Rack == PoolRackWish.Full;
        var bad = new List<string>();
        void Try(string name, PoolAct act, bool isWelcome)
        {
            int before = match.Check();
            match.Step(in act);
            bool isRefused = match.Say.SequenceEqual(new[] { PoolCodes.NotNow }) && match.Check() == before && match.Spots.Count == 0 && match.Rack == PoolRackWish.None;
            if (isRefused == isWelcome)
            {
                bad.Add(name + " in " + match.Now.Phase);
            }
        }
        var shot = new PoolAct { Kind = PoolActKind.Shot, Facts = PoolCases.FactsOf(new[] { "hit 1", "rail 1", "rail 2", "rail 3", "rail 4" }) };
        Try("shot", shot, false);
        Try("next", new PoolAct { Kind = PoolActKind.Next }, false);
        Try("give up", new PoolAct { Kind = PoolActKind.GiveUp }, false);
        Try("stalemate", new PoolAct { Kind = PoolActKind.Stalemate }, false);
        Try("coin without a side", new PoolAct { Kind = PoolActKind.Lot }, false);
        Try("fix before the first shot", new PoolAct { Kind = PoolActKind.Fix, Who = Side.A }, false);
        Try("an act of the future", new PoolAct { Kind = (PoolActKind)77 }, false);
        Try("coin", new PoolAct { Kind = PoolActKind.Lot, Who = Side.B }, true);
        isGood &= match.Now.Turn == Side.B && match.Now.Phase == PoolPhase.Break;
        Try("second coin", new PoolAct { Kind = PoolActKind.Lot, Who = Side.A }, false);
        Try("choice", new PoolAct { Kind = PoolActKind.Choose, Choice = PoolChoice.Play }, false);
        Try("shot", shot, true);
        shot.Facts = PoolCases.FactsOf(new[] { "rail 0" });
        shot.Facts.IsPushOut = true;
        Try("push out", shot, true);
        Try("choice that isn't there", new PoolAct { Kind = PoolActKind.Choose, Choice = PoolChoice.Back }, false);
        Try("two choices at once", new PoolAct { Kind = PoolActKind.Choose, Choice = PoolChoice.Play | PoolChoice.Again }, false);
        Try("no choice", new PoolAct { Kind = PoolActKind.Choose }, false);
        Try("next", new PoolAct { Kind = PoolActKind.Next }, false);
        Try("fix by nobody", new PoolAct { Kind = PoolActKind.Fix, Fix = PoolFix.PlayAgain }, false);
        Try("give up", new PoolAct { Kind = PoolActKind.GiveUp, Who = Side.A }, true);
        Try("fix after giving up", new PoolAct { Kind = PoolActKind.Fix, Who = Side.A, IsAgreed = true }, false);
        Try("give up twice", new PoolAct { Kind = PoolActKind.GiveUp, Who = Side.A }, false);
        Try("stalemate", new PoolAct { Kind = PoolActKind.Stalemate }, false);
        Try("shot", shot, false);
        Program.Check("pool rules: what can't be done now changes nothing and says so", isGood && bad.Count == 0, string.Join(", ", bad));
    }

    /// <summary>What a friend gets who comes back: a changed bit or a cut end must never make a match that can't be.</summary>
    private static void Letters()
    {
        PoolRules rules = PoolRules.Usual(PoolGame.Snooker);
        var match = new PoolReferee(in rules, Side.A);
        Play(match, "hit 1", "pot 1 1");
        Play(match, "hit 21", "pot 21 1");
        Play(match, "rail 0");
        var book = new BitBook();
        match.Write(book);
        int length = book.Length;
        var bits = new bool[length];
        book.TryFrom(book.ToText());
        for (int i = 0; i < length; i++)
        {
            bits[i] = book.TakeFlag();
        }
        int stopped = 0, standing = 0, before = match.Check(), readable = 0;
        var other = new PoolReferee(in rules, Side.B);
        bool isSame = Read(bits, other, -1, length) && other.Check() == before;
        for (int cut = 0; cut < length; cut++)
        {
            other = new PoolReferee(in rules, Side.B);
            int was = other.Check();
            stopped += !Read(bits, other, -1, cut) && other.Check() == was ? 1 : 0;
        }
        for (int bit = 0; bit < length; bit++)
        {
            other = new PoolReferee(in rules, Side.B);
            int was = other.Check();
            if (!Read(bits, other, bit, length))
            {
                standing += other.Check() == was ? 1 : 0;
                continue;
            }
            readable++;
            try
            {
                Play(other, "hit 1", "pot 1 1");
                Play(other, "rail 0");
                var fix = new PoolAct { Kind = PoolActKind.Fix, Fix = PoolFix.WasGood, Who = Side.A, IsAgreed = true };
                other.Step(in fix);
                standing++;
            }
            catch (Exception e)
            {
                Program.Check("pool rules: a match with bit " + bit + " wrong can be played on", false, e.Message);
            }
        }
        Program.Check("pool rules: the whole match as bits, and back", isSame && length <= 8 * 110, length + " bits");
        Program.Check("pool rules: a match that is cut off is thrown away", stopped == length, $"{stopped} of {length}");
        Program.Check("pool rules: a wrong bit is refused or does no harm", standing == length && readable < length, $"{standing} of {length}, {readable} could be read");
    }

    /// <summary>Reads a book again, with one bit turned over or its end missing.</summary>
    private static bool Read(bool[] from, PoolReferee to, int wrongBit, int length)
    {
        var copy = new BitBook();
        for (int i = 0; i < length; i++)
        {
            copy.Put(from[i] ^ i == wrongBit);
        }
        var read = new BitBook();
        return read.TryFrom(copy.ToText()) && to.TryRead(read);
    }

    private static void Words()
    {
        var known = new HashSet<string>();
        string[] parts = PoolCases.Codes.Split(' ');
        bool isGood = PoolCodes.Words(0) == "" && PoolCodes.Words(200) == "";
        for (int i = 1; i < parts.Length; i += 2)
        {
            string words = PoolCodes.Words(byte.Parse(parts[i]));
            isGood &= words.Length > 3 && words.Length <= 34 && known.Add(words);
        }
        isGood &= PoolCodes.Words(PoolCodes.Solids, PoolGame.Blackball) == "Reds" && PoolCodes.Words(PoolCodes.Solids, PoolGame.EightBall) == "Solids";
        Program.Check("pool rules: words for everything that can be said, each other ones", isGood && known.Count == parts.Length / 2,
            known.Count + " of " + parts.Length / 2);
    }

    // ---------- Matches by chance ----------

    private static readonly List<(PoolGame, PoolRules)> Settings = MakeSettings();

    private static List<(PoolGame, PoolRules)> MakeSettings()
    {
        var list = new List<(PoolGame, PoolRules)>();
        void Add(PoolGame game, Func<PoolRules, PoolRules> change)
        {
            PoolRules rules = PoolCases.RulesOf(game, new Dictionary<string, object>());
            list.Add((game, change(rules)));
        }
        Add(PoolGame.EightBall, r => r);
        Add(PoolGame.EightBall, r => { r.Calls = CallRule.Off; r.IsStrict = false; return r; });
        Add(PoolGame.EightBall, r => { r.IsLineAfterFoul = true; r.Order = BreakOrder.Winner; return r; });
        Add(PoolGame.Blackball, r => r);
        Add(PoolGame.NineBall, r => r);
        Add(PoolGame.NineBall, r => { r.HasThreeBall = true; r.Order = BreakOrder.Loser; return r; });
        Add(PoolGame.TenBall, r => r);
        Add(PoolGame.TenBall, r => { r.Calls = CallRule.Off; r.HasThreeFouls = false; return r; });
        Add(PoolGame.Straight, r => { r.RaceA = r.RaceB = 1; r.TargetA = 15; r.TargetB = 10; return r; });
        Add(PoolGame.Straight, r => { r.RaceA = r.RaceB = 1; r.TargetA = r.TargetB = 20; r.HasThreeFouls = false; return r; });
        Add(PoolGame.Snooker, r => { r.RaceA = r.RaceB = 1; return r; });
        Add(PoolGame.Snooker, r => { r.Reds = 6; r.Miss = MissRule.Full; return r; });
        Add(PoolGame.Snooker, r => { r.Reds = 10; r.Miss = MissRule.Off; r.StartB = 20; r.IsStrict = false; return r; });
        Add(PoolGame.Snooker, r => { r.Reds = 10; r.Miss = MissRule.Full; r.RaceA = r.RaceB = 1; return r; });
        Add(PoolGame.Snooker, r => { r.Reds = 6; r.RaceA = r.RaceB = 1; return r; });
        Add(PoolGame.Killer, r => r);
        Add(PoolGame.Killer, r => { r.LivesA = 2; r.LivesB = 6; r.HasExtraLife = false; return r; });
        Add(PoolGame.Speed, r => r);
        return list;
    }

    private static T Pick<T>(Random chance, IReadOnlyList<T> from) => from[chance.Next(from.Count)];

    private static List<int> BallsOf(uint balls) => Enumerable.Range(1, 21).Where(ball => PoolBalls.Has(balls, ball)).ToList();

    /// <summary>A made-up shot of somebody who isn't bad, with everything in it that can go wrong.</summary>
    private static PoolAct RandomShot(Random chance, PoolReferee match)
    {
        PoolSituation now = match.Now;
        List<int> left = BallsOf(now.Left), on = BallsOf(now.On);
        var events = new List<string>();
        int target = chance.NextDouble() < 0.2 ? Pick(chance, left) : Pick(chance, on), other = Pick(chance, left);
        double x = chance.NextDouble();
        if (x < 0.05)
        {
            events.Add("rail 0");
        }
        else if (x < 0.08 && other != target)
        {
            events.Add($"both {target} {other}");
        }
        else if (x < 0.97)
        {
            events.Add("hit " + target + (now.Hand == CueBallHand.Line && chance.NextDouble() < 0.1 ? " line" : ""));
        }
        if (chance.NextDouble() < 0.5)
        {
            events.Add("rail 0");
        }
        if (chance.NextDouble() < 0.2 && other != target)
        {
            events.Add($"hit {target} {other}");
        }
        if (now.Phase == PoolPhase.Break)
        {
            for (int i = chance.Next(2, 7); i > 0; i--)
            {
                events.Add("rail " + Pick(chance, left));
            }
            for (int i = chance.Next(0, 5); i > 0; i--)
            {
                events.Add("over " + Pick(chance, left));
            }
        }
        var down = new HashSet<int>();
        if (chance.NextDouble() < 0.55)
        {
            down.Add(target);
        }
        if (chance.NextDouble() < 0.06)
        {
            down.Add(Pick(chance, left));
        }
        events.AddRange(down.Select(ball => chance.NextDouble() < 0.97 ? $"pot {ball} {chance.Next(1, 7)}" : "off " + ball));
        if (chance.NextDouble() < 0.06)
        {
            events.Add(chance.Next(3) == 0 ? "off 0" : "pot 0 1");
        }
        if (chance.NextDouble() < 0.02)
        {
            events.Add(Pick(chance, new[] { "double", "push", "time", "touch " + Pick(chance, left), "jump " + Pick(chance, left), "moved " + target }));
        }
        PoolFacts f = PoolCases.FactsOf(events);
        f.SightBefore = Pick(chance, new byte[] { 0, 1, 2, 3, 3, 3 });
        f.SightAfter = Pick(chance, new byte[] { 0, 1, 2, 3, 3, 3 });
        f.HiddenBy = (byte)(chance.Next(3) == 0 ? 0 : Pick(chance, left));
        f.Clock = (ushort)(10 * chance.Next(60, 90));
        f.TouchingAfter = chance.Next(20) == 0 ? 1u << Pick(chance, left) : 0;
        f.LastBallAt = (NearRack)chance.Next(5);
        f.CueBallAt = (NearRack)chance.Next(4);
        if (now.Game == PoolGame.Snooker)
        {
            f.TakenSpots = (byte)(chance.Next(64) & ~(now.Left == 1u << PoolBalls.Black ? 32 : 0));
            f.Aim = (byte)Pick(chance, left);
            f.TouchingBefore = chance.NextDouble() < 0.1 ? 1u << Pick(chance, left) : 0;
            f.CalledBall = (byte)(now.MayNameColour && chance.NextDouble() < 0.1 ? chance.Next(16, 22) : 0);
        }
        f.IsPushOut = now.MayPushOut && chance.NextDouble() < 0.3;
        if (now.NeedsCall && chance.NextDouble() < 0.1)
        {
            f.IsSafety = now.Game != PoolGame.TenBall && chance.Next(2) == 0;
            f.CalledPocket = (byte)(f.IsSafety ? 7 : chance.Next(6));
            f.CalledBall = (byte)(f.IsSafety || chance.Next(2) == 0 ? 0 : target);
        }
        return new PoolAct { Kind = PoolActKind.Shot, Facts = f };
    }

    private static PoolAct RandomAct(Random chance, PoolReferee match)
    {
        PoolSituation now = match.Now;
        Side Any() => chance.Next(2) == 0 ? Side.A : Side.B;
        double x = chance.NextDouble();
        if (now.Phase == PoolPhase.Over)
        {
            return new PoolAct { Kind = PoolActKind.Next };
        }
        if (now.Phase == PoolPhase.Lot)
        {
            return new PoolAct { Kind = PoolActKind.Lot, Who = Any() };
        }
        if (now.Phase == PoolPhase.Choice && x < 0.7)
        {
            var open = Enumerable.Range(0, 6).Select(i => (PoolChoice)(1 << i)).Where(choice => (now.Choices & choice) != 0).ToList();
            return new PoolAct { Kind = PoolActKind.Choose, Choice = x < 0.5 && open.Contains(PoolChoice.Back) ? PoolChoice.Back : Pick(chance, open) };
        }
        return x < 0.003 ? new PoolAct { Kind = PoolActKind.GiveUp, Who = Any() }
            : x < 0.006 ? new PoolAct { Kind = PoolActKind.Stalemate }
            : x < 0.03 ? new PoolAct { Kind = PoolActKind.Fix, Fix = (PoolFix)chance.Next(3), Who = Any(), IsAgreed = chance.Next(2) == 0 }
            : RandomShot(chance, match);
    }

    /// <summary>What has to be true after every act of every match. Null: all of it is.</summary>
    private static string Fault(PoolReferee match, in PoolSituation before, in PoolAct act)
    {
        PoolSituation now = match.Now;
        bool isPlayed = now.Phase < PoolPhase.Over, isShot = act.Kind == PoolActKind.Shot;
        PoolRules rules = match.Rules;
        if (now.Turn == Side.None || (now.Choices != PoolChoice.None) != (now.Phase == PoolPhase.Choice))
        {
            return "nobody can go on";
        }
        if (match.Say.Exists(code => PoolCases.Word(code)[0] == '?'))
        {
            return "says something without words";
        }
        if (isPlayed && (now.Winner != Side.None || now.Left == 0 || now.On == 0 || (now.On & ~now.Left) != 0))
        {
            return "nothing to play at";
        }
        int last = now.Game switch
        {
            PoolGame.EightBall or PoolGame.Blackball => 8, PoolGame.NineBall => 9, PoolGame.TenBall => 10, PoolGame.Snooker => PoolBalls.Black, _ => 0,
        };
        if (isPlayed && last > 0 && !PoolBalls.Has(now.Left, last))
        {
            return "the last ball is lost";
        }
        if (now.RacksA < before.RacksA || now.RacksB < before.RacksB)
        {
            if (act.Kind != PoolActKind.Fix)
            {
                return "a rack is lost";
            }
        }
        else if (now.RacksA + now.RacksB - before.RacksA - before.RacksB != (now.Winner != Side.None && before.Winner == Side.None ? 1 : 0))
        {
            return $"racks {before.RacksA}:{before.RacksB} became {now.RacksA}:{now.RacksB} with winner {now.Winner}";
        }
        if ((now.Phase == PoolPhase.Match) != (now.RacksA >= rules.RaceA || now.RacksB >= rules.RaceB))
        {
            return "the match doesn't end when it should";
        }
        if (!isShot || match.Say.Contains(PoolCodes.NotNow))
        {
            return null;
        }
        int a = now.PointsA - before.PointsA, b = now.PointsB - before.PointsB;
        if (now.Game == PoolGame.Snooker && (a < 0 || b < 0 || (a > 0 && b > 0) || a + b > (before.Left & before.On & PoolBalls.Reds) switch { 0 => 7, _ => 15 }))
        {
            return $"points {a} and {b} in one shot";
        }
        if (now.Game == PoolGame.Snooker && match.Say.Exists(PoolCodes.IsFoul) && (before.Turn == Side.A ? b : a) is < 4 or > 7)
        {
            return $"a foul for {a} and {b}";
        }
        PoolFacts f = act.Facts;
        bool isOne = f.First != 0 && (f.First & (f.First - 1)) == 0, isNamed = f.CalledBall != 0;
        bool isWrong = match.Say.Contains(PoolCodes.WrongBall) || match.Say.Contains(PoolCodes.RedTwice);
        if (isOne && f.TouchingBefore == 0 && !isNamed && !f.IsPushOut && !match.Say.Contains(PoolCodes.BlackOnBreak) && isWrong != ((f.First & before.On) == 0))
        {
            return $"ball {f.First:X} was hit, {before.On:X} was on, wrong {isWrong}";
        }
        return null;
    }

    /// <summary>Each fact by itself, full of ones, comes back and is the only one that isn't zero.</summary>
    private static void FactsAsBits()
    {
        var wrong = new List<string>();
        var fields = typeof(PoolFacts).GetFields();
        foreach (System.Reflection.FieldInfo field in fields)
        {
            object facts = default(PoolFacts);
            field.SetValue(facts, Full(field));
            var book = new BitBook();
            var from = (PoolFacts)facts;
            FactsBook.Write(book, in from);
            var again = new BitBook();
            again.TryFrom(book.ToText());
            object back = FactsBook.Read(again);
            wrong.AddRange(fields.Where(one => !one.GetValue(facts).Equals(one.GetValue(back))).Select(one => $"{field.Name}: {one.Name} is {one.GetValue(back)}"));
        }
        PoolFacts potted = PoolCases.FactsOf(Enumerable.Range(0, PoolBalls.Most).Select(ball => $"pot {ball} {ball % 6 + 1}"));
        var pots = new BitBook();
        FactsBook.Write(pots, in potted);
        var readPots = new BitBook();
        readPots.TryFrom(pots.ToText());
        wrong.AddRange(FactsBook.Read(readPots).Pockets == potted.Pockets ? new string[0] : new[] { "pockets" });
        Program.Check("pool rules: every fact of a shot as bits, and back", wrong.Count == 0 && fields.Length > 30,
            wrong.Count == 0 ? fields.Length + " facts" : string.Join("; ", wrong));
    }

    private static object Full(System.Reflection.FieldInfo field)
    {
        switch (field.Name)
        {
            case nameof(PoolFacts.Pockets): return 0ul; // Only of balls that are potted, see above.
            case nameof(PoolFacts.CalledPocket): return (byte)7;
            case nameof(PoolFacts.TakenSpots): return (byte)63;
            case nameof(PoolFacts.CueRailsAfter): return (byte)255;
            case nameof(PoolFacts.SightBefore):
            case nameof(PoolFacts.SightAfter): return (byte)3;
            case nameof(PoolFacts.Clock): return ushort.MaxValue;
        }
        return field.FieldType == typeof(uint) ? (1u << PoolBalls.Most) - 1 : field.FieldType == typeof(bool) ? true
            : field.FieldType == typeof(NearRack) ? NearRack.Potted : (object)(byte)(PoolBalls.Most - 1);
    }

    /// <summary>Speed pool: every foul adds ten seconds, not only the last one.</summary>
    private static void SpeedFouls()
    {
        PoolRules rules = PoolRules.Usual(PoolGame.Speed);
        var match = new PoolReferee(in rules, Side.A);
        Play(match, "hit 1", "pot 0 1");
        Play(match, "hit 1", "pot 1 1", "pot 0 1");
        Play(match, "hit 2", "rail 2");
        PoolFacts last = PoolCases.FactsOf(new[] { "hit 2" }.Concat(Enumerable.Range(2, 14).Select(ball => $"pot {ball} 1")));
        last.Clock = 600;
        var act = new PoolAct { Kind = PoolActKind.Shot, Facts = last };
        match.Step(in act);
        Program.Check("pool rules: two fouls at speed pool cost twenty seconds", match.Now.TimeA == 800 && match.Now.Turn == Side.B, $"{match.Now.TimeA} tenths");
    }

    private static void RandomMatches()
    {
        const int Matches = 2000;
        int shots = 0, unlike = 0, lost = 0, worst = 0, longest = 0;
        var seen = new HashSet<byte>();
        var perGame = new Dictionary<PoolGame, int>();
        string fault = null;
        var book = new BitBook();
        var clock = Stopwatch.StartNew();
        for (int seed = 0; seed < Matches && fault == null; seed++)
        {
            (PoolGame game, PoolRules rules) = Settings[seed % Settings.Count];
            var chance = new Random(9000 + seed);
            PoolRules turned = Swap(rules);
            Side first = (Side)chance.Next(3);
            PoolReferee match = new(in rules, first), mirror = new(in turned, Other(first)), guest = new(in rules, first);
            if (first == Side.None)
            {
                mirror.Standing = Swap(match.Standing); // Until the coin has fallen it says A.
            }
            int steps = 0;
            for (; match.Now.Phase != PoolPhase.Match && fault == null; steps++)
            {
                PoolSituation before = match.Now;
                PoolAct act = RandomAct(chance, match);
                if (steps % 5 == 0) // The friend was away and gets it all.
                {
                    book.Clear();
                    match.Write(book);
                    worst = Math.Max(worst, book.Length);
                    guest = new PoolReferee(in rules, Side.B);
                    lost += book.TryFrom(book.ToText()) && guest.TryRead(book) ? 0 : 1;
                }
                match.Step(in act);
                guest.Step(in act);
                fault = Fault(match, in before, in act);
                fault = fault == null && steps > 20000 ? "never ends" : fault;
                lost += guest.Check() == match.Check() && guest.Say.SequenceEqual(match.Say) && guest.Rack == match.Rack ? 0 : 1;
                act.Who = Other(act.Who);
                mirror.Step(in act);
                unlike += AreMirrored(match, mirror) ? 0 : 1;
                seen.UnionWith(match.Say);
                if (fault != null)
                {
                    fault = $"{game}, match {seed}, step {steps}, {act.Kind}: {fault}. Said {PoolCases.Show(match, "say")}";
                }
            }
            PoolSituation end = match.Now;
            if (fault == null && (end.Winner == Side.None || (end.Winner == Side.A ? end.RacksA < rules.RaceA : end.RacksB < rules.RaceB)))
            {
                fault = $"{game}, match {seed}: won by {end.Winner} with {end.RacksA}:{end.RacksB}";
            }
            shots += steps;
            longest = Math.Max(longest, steps);
            perGame[game] = perGame.TryGetValue(game, out int many) ? many + 1 : 1;
        }
        string games = string.Join(", ", perGame.OrderBy(pair => pair.Key).Select(pair => pair.Value + " " + pair.Key));
        Program.Check($"pool rules: {Matches} matches by chance, none stuck, each with a winner, points that add up", fault == null,
            fault ?? $"{games}; {shots} acts, {longest} in the longest, {clock.ElapsedMilliseconds} ms");
        Program.Check("pool rules: they come out the same with A and B in each other's place", unlike == 0, unlike + " steps differ");
        Program.Check("pool rules: a friend who gets the match as bits every five acts has the same one", lost == 0 && worst <= 8 * 110,
            $"{lost} differ, at most {worst} bits");
        string silent = string.Join(" ", PoolCases.Codes.Split(' ').Where((word, i) => i % 2 == 1
            && !seen.Contains(byte.Parse(word))).Select(number => PoolCases.Word(byte.Parse(number))));
        // After "Wrong call?" the board only says that it was corrected.
        Program.Check("pool rules: everything else that can be said was said in them", silent == "agreed-foul", "never said: " + silent);
    }

    /// <summary>The board and the hands ask every picture how it stands.</summary>
    private static void Costs()
    {
        PoolRules rules = PoolRules.Usual(PoolGame.Snooker);
        var match = new PoolReferee(in rules, Side.A);
        var act = new PoolAct { Kind = PoolActKind.Shot, Facts = PoolCases.FactsOf(new[] { "hit 1", "rail 0" }) };
        int points = 0;
        void Work()
        {
            for (int i = 0; i < 20000; i++)
            {
                match.Step(in act);
                points += match.Now.PointsA + match.Check();
            }
        }
        Program.Check("pool rules: no garbage", Garbage(Work) == 0, Garbage(Work) + " bytes");
        GC.KeepAlive(points);
    }

    /// <summary>Bytes that were asked for, after a first run in which everything is made.</summary>
    internal static long Garbage(Action work)
    {
        AppDomain.MonitoringIsEnabled = true;
        work();
        long least = long.MaxValue;
        for (int i = 0; i < 3 && least > 0; i++) // Every thread counts, so now and then something of the runtime's own is in it.
        {
            long before = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            work();
            least = Math.Min(least, AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - before);
        }
        return least;
    }
}
