using System;
using System.Collections.Generic;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// My two hands at the table, all the way: from the places of trembling controllers to a match that goes on. Somebody plays
/// whole games against the computer with them, and nothing but his hands and the panel is used.
/// </summary>
internal static class MyCueTests
{
    public static void Run()
    {
        Points();
        Colours();
        Games();
        Chalk();
        Practice();
        HeldStill();
        Stopped();
    }

    private static void Check(string name, bool isRight, string detail = "") => Program.Check("pool, my cue: " + name, isRight, detail);

    /// <summary>A pocket is called by pointing at it, from everywhere at the table, and never by accident.</summary>
    private static void Points()
    {
        int right = 0, all = 0, none = 0;
        foreach (TableSize size in new[] { TableSize.Pool8, TableSize.Pool9, TableSize.English7, TableSize.Snooker12 })
        {
            TablePlan table = TablePlan.Of(size);
            var tip = new V3(-0.3, 0.1, 0.4);
            for (int i = 0; i < table.Pockets.Length; i++)
            {
                V3 to = new V3(table.Pockets[i].MouthX, table.Pockets[i].MouthY, 0) - tip;
                all++;
                right += PoolPointing.Pocket(table, tip, to * (1 / to.Len)) == i ? 1 : 0;
                right += PoolPointing.Pocket(table, new V3(table.Pockets[i].MouthX, table.Pockets[i].MouthY + 0.02, 0.05), new V3(0, 0, 1)) == i ? 1 : 0;
            }
            none += PoolPointing.Pocket(table, tip, new V3(0, 0, 1)) == 7 ? 1 : 0;
            none += PoolPointing.Pocket(table, tip, new V3(0.35, -0.6, -0.7)) == 7 ? 1 : 0;
        }
        Check("a pocket is called by pointing at it or touching it", right == 2 * all && none == 8, $"{right} of {2 * all}, {none} of 8 point at nothing");
    }

    private static void Colours()
    {
        TablePlan table = TablePlan.Of(TableSize.Snooker12);
        var layout = new PoolLayout();
        PoolPlaces.Rack(PoolGame.Snooker, table, 15, 3, layout);
        int right = 0;
        var tip = new V3(-0.9, 0.8, 0.5);
        for (int i = PoolBalls.FirstColour; i < PoolBalls.Most; i++)
        {
            V3 to = new V3(layout.XOf(i), layout.YOf(i), table.Radius) - tip;
            right += PoolPointing.Colour(table, layout, tip, to * (1 / to.Len)) == i ? 1 : 0;
        }
        Check("so is a colour", right == 6 && PoolPointing.Colour(table, layout, tip, new V3(0, 0, 1)) == 0, $"{right} of 6");
    }

    /// <summary>Somebody with two hands. Where he aims he has from a computer player of his own.</summary>
    private sealed class Person
    {
        private const double Lead = 0.02;
        private readonly PoolRobot _head;
        private int _version = -1;
        private double _until, _strikesAt, _liesAt;
        private bool _hasCarried, _hasCalled, _isCarrying;
        private V3 _to, _from;

        public Person(int seed, PoolWants wants, bool isOneHanded = false)
        {
            Hands = new MadeUpHands(seed) { PlantAt = double.PositiveInfinity, Disturb = Step, Now = 200 + seed };
            Hands.Scene.MayStrike = false; // The hands have a stroke of their own, for other tests.
            Evening = new PoolEvening(seed, () => null, _ => "Friend") { Wants = wants };
            _head = new PoolRobot(PoolLevel.Hard, seed + 1);
            Habits = new CueHabits { Line = LineHelp.Path, MayJump = true, HasSecondTouch = true, IsOneHanded = isOneHanded };
            Evening.Take(Hands.Now);
        }

        public readonly MadeUpHands Hands;
        public readonly MyCue Cue = new();
        public readonly PoolEvening Evening;
        public CueHabits Habits;
        public bool MayPlay = true, Plays = true;
        /// <summary>Why the last bridge didn't come.</summary>
        public string Refused = "";
        public HandWishes Wishes;
        public int Mine, Theirs, Calls, Carried, Miscues, Lines, Both;
        public double WorstWay, WorstHold, WorstTip;
        private V3 _heldAt;
        private bool _wasHeld;
        private readonly BallView[] _views = new BallView[PoolBalls.Most];

        public PoolMatch Match => Evening.Match;

        public void Press(params PoolButton[] buttons)
        {
            foreach (PoolButton button in buttons)
            {
                Evening.Page(new PoolAround { HasSeenDanger = true, HasRoomBelow = true, HasLowerButtons = true }, out _);
                Evening.Press((PanelButton)button, Hands.Now);
            }
        }

        public bool Until(Func<bool> isSo, double seconds)
        {
            for (double end = Hands.Now + seconds; Hands.Now < end && !isSo();)
            {
                Hands.Picture();
            }
            return isSo();
        }

        private void Step(double time, ref CueInput input)
        {
            Evening.TryStep(time - Lead, out _);
            Wishes = default;
            if (Plays)
            {
                Think(time);
            }
            CueInput given = input;
            if (_isCarrying)
            {
                double part = Math.Max(0, Math.Min(1, (time - _liesAt) / 0.8));
                given.Bridge = V3.Add(V3.Add(_from, _to - _from, part), new V3(0, 0, 0.05), 1);
                given.IsPlantHeld = time > _liesAt && part < 1;
                _isCarrying = time < _liesAt + 1.0;
            }
            PoolMatch match = Match;
            Cue.Step(given, Wishes, match, Habits, MayPlay);
            match.Hold(Cue.Held, Cue.HeldAt);
            Lines += Cue.Aim.IsThere ? 1 : 0;
            Carried += Cue.HasPutDown ? 1 : 0;
            Both += Cue.Held >= 0 && Cue.IsPlanted ? 1 : 0;
            if (Cue.HasStruck)
            {
                Mine++;
                Miscues += Cue.IsMiscue ? 1 : 0;
                match.LastStrike.Level(out double x, out double y); // The butt may be lifted over a rail. Over the cloth it is the same way.
                WorstWay = Math.Max(WorstWay, (new V3(x, y, 0) - Hands.Way).Len);
            }
            Refused = (Cue.Feel & CueFeel.Refused) != 0 ? $"{Cue.Refused}: {Cue.Numbers()}" : Refused;
            Evening.Play(time, !MayPlay);
            for (int i = 0; i < 30 && !Evening.Work(3000); i++)
            {
            }
            See(match, time);
        }

        /// <summary>What is drawn: the ball in the hand never jumps, and the computer's tip is at the ball when it strikes.</summary>
        private void See(PoolMatch match, double time)
        {
            match.Balls(time, _views);
            V3 ball = _views[0].Place;
            if (_wasHeld || Cue.Held == 0)
            {
                WorstHold = Math.Max(WorstHold, (ball - _heldAt).Len);
            }
            _wasHeld = Cue.Held == 0;
            _heldAt = ball;
            while (Evening.TryNews(out PoolNews news))
            {
                if (news.Kind != PoolNewsKind.Struck || news.Who == match.Me || !Evening.TryRobot(news.At, out CueView robot))
                {
                    continue;
                }
                Theirs++;
                V3 at = match.Run.CueBall(0);
                double away = Math.Abs((robot.Tip - at).Len - TablePlan.Of(match.Rules.Table).Radius);
                WorstTip = Math.Max(WorstTip, away);
            }
        }

        /// <summary>One thing after the other, as a player does it: look, put the ball down, call, strike.</summary>
        private void Think(double time)
        {
            PoolMatch match = Match;
            if (match.Now.Phase == PoolPhase.Over && match.Moment == PoolMoment.Rest)
            {
                match.Do(match.Me, PoolWish.NextRack);
                return;
            }
            if (!MayPlay || match.Moment != PoolMoment.Rest || match.Now.Turn != match.Me || match.Now.Phase is not (PoolPhase.Break or PoolPhase.Shot or PoolPhase.Choice))
            {
                Rest();
                return;
            }
            if (time < _until)
            {
                return;
            }
            if (match.Version >> 8 != _version >> 8 || !_hasCarried && match.Version != _version)
            {
                Rest();
                _version = match.Version;
                _hasCarried = _hasCalled = false;
                _head.Start(match.Judge, match.Layout);
                while (!_head.Work(5000))
                {
                }
            }
            RobotPlan plan = _head.Plan;
            if (plan.Choice != PoolChoice.None)
            {
                match.Do(match.Me, PoolWish.Choose, plan.Choice);
                _until = time + 0.3;
                return;
            }
            Hands.Scene.Table = TablePlan.Of(match.Rules.Table);
            if (plan.MovesCueBall && !_hasCarried)
            {
                _hasCarried = true;
                _isCarrying = true;
                _from = new V3(match.Layout.XOf(0), match.Layout.YOf(0), 0);
                _to = new V3(plan.CueX, plan.CueY, 0);
                _liesAt = time + 0.1;
                _until = time + 1.4;
                return;
            }
            _hasCarried = true;
            if (!_hasCalled)
            {
                _hasCalled = true;
                Point(match, plan);
                if (plan.IsSafety)
                {
                    match.Do(match.Me, PoolWish.Safety);
                }
                return;
            }
            if (Hands.PlantAt == double.PositiveInfinity || time > _strikesAt + 0.6)
            {
                Aim(match, plan, time);
            }
        }

        private void Point(PoolMatch match, in RobotPlan plan)
        {
            TablePlan table = TablePlan.Of(match.Rules.Table);
            bool isColour = plan.Aim != 0 && match.Now.MayNameColour && match.NamedColour != plan.Aim;
            bool isPocket = plan.CalledPocket < table.Pockets.Length && match.Now.NeedsCall && match.CalledPocket != plan.CalledPocket;
            if (!isColour && !isPocket)
            {
                return;
            }
            // He would turn round for it. Here the match is told what PoolPointing makes of it, see Points.
            Calls += match.Do(match.Me, isColour ? PoolWish.NameColour : PoolWish.CallPocket, ball: plan.Aim, pocket: plan.CalledPocket) ? 1 : 0;
        }

        private void Aim(PoolMatch match, in RobotPlan plan, double time)
        {
            V3 way = plan.Strike.Way;
            double level = Math.Sqrt(way.x * way.x + way.y * way.y);
            Hands.PutBall(match.Layout.XOf(0), match.Layout.YOf(0));
            Hands.Scene.Layout.CopyFrom(match.Layout);
            Hands.Way = new V3(way.x / level, way.y / level, 0);
            Hands.Side = plan.Strike.SideMetres;
            Hands.High = plan.Strike.HighMetres;
            Hands.Reach(0.25);
            Hands.PlantAt = time + 0.2;
            _strikesAt = Hands.Swing(Math.Max(0.4, plan.Strike.MetresPerSecond), MadeUpHands.Kind.Faster, time + 0.9);
        }

        private void Rest()
        {
            Hands.PlantAt = double.PositiveInfinity;
            Hands.Forward = _ => 0;
            _strikesAt = double.NegativeInfinity;
        }
    }

    /// <summary>With trembling hands against the computer, to the end of the match.</summary>
    private static void Games()
    {
        string bad = "";
        int mine = 0, theirs = 0, won = 0, carried = 0, calls = 0, lines = 0, miscues = 0;
        double way = 0, hold = 0, tip = 0;
        PoolButton[] games = { PoolButton.EightBall, PoolButton.NineBall, PoolButton.Snooker, PoolButton.EightBall, PoolButton.NineBall };
        for (int i = 0; i < games.Length; i++)
        {
            var person = new Person(20 + i, new PoolWants { Length = MatchLength.Short, Cloth = ClothSpeed.Normal, IsCalled = i % 2 == 0, IsStrict = i > 2 });
            person.Until(() => person.Match.MayStrike, 5);
            person.Press(PoolButton.OtherGame, games[i], PoolButton.Easy, PoolButton.Start);
            bool isOver = person.Until(() => person.Match.Now.Phase == PoolPhase.Match, 2400);
            bad += isOver ? "" : $"{games[i]}: {person.Match.Rules.Game} {person.Match.Now.Phase} {person.Match.Moment} turn {person.Match.Now.Turn}, {person.Mine} : {person.Theirs} shots {person.Refused} ";
            won += person.Match.Now.Winner == person.Match.Me ? 1 : 0;
            mine += person.Mine;
            theirs += person.Theirs;
            carried += person.Carried;
            calls += person.Calls;
            lines += person.Lines;
            miscues += person.Miscues;
            way = Math.Max(way, person.WorstWay);
            hold = Math.Max(hold, person.WorstHold);
            tip = Math.Max(tip, person.WorstTip);
        }
        Check("whole matches with two trembling hands against the computer", bad.Length == 0 && mine > 30 && theirs > 10,
            $"{mine} strikes of mine, {theirs} of the computer, {won} of {games.Length} won, {calls} calls, {miscues} miscues {bad}");
        Check("the ball goes where the hands aimed", way < 0.02, $"{way * 180 / Math.PI:0.00} degrees at the most");
        Check("a ball in the hand is drawn in the hand, and never jumps", carried > 3 && hold < 0.05, $"{carried} put down, {1000 * hold:0} mm in a picture at the most");
        Check("the line is there while the bridge stands", lines > 1000, $"{lines} pictures");
        Check("the computer's tip is at the ball when it strikes", tip < 0.008, $"{1000 * tip:0.0} mm away at the most");
    }

    /// <summary>The chalk wears off with my own strikes only, and the physics gets it with the strike.</summary>
    private static void Chalk()
    {
        var person = new Person(40, new PoolWants { Cloth = ClothSpeed.Normal });
        person.Habits.DoesChalkCount = true;
        person.Cue.Chalk.Counts = true;
        person.Press(PoolButton.OtherGame, PoolButton.EightBall, PoolButton.Easy, PoolButton.Start);
        person.Until(() => person.Mine >= 3, 600);
        double left = person.Cue.Chalk.Left, worn = person.Match.LastStrike.Friction;
        person.Cue.Chalk.Rub();
        Check("each strike takes some of the chalk, and touching the cube brings it back", Math.Abs(left - (1 - 3 / 8.0)) < 1e-9 && person.Cue.Chalk.Left == 1
            && worn < CueKinds.Fresh, $"{left} left, friction {worn:0.000}");
    }

    /// <summary>On the practice table the free hand moves every ball, and beyond the wood it is put away.</summary>
    private static void Practice()
    {
        var person = new Person(50, new PoolWants { Cloth = ClothSpeed.Normal }) { Plays = false };
        person.Until(() => person.Match.Moment == PoolMoment.Rest, 5);
        PoolMatch match = person.Match;
        TablePlan table = TablePlan.Of(match.Rules.Table);
        V3 from = new(match.Layout.XOf(8), match.Layout.YOf(8), 0);
        double began = person.Hands.Now;
        V3 to = default;
        MadeUpHands.Change usual = person.Hands.Disturb;
        person.Hands.Disturb = (double time, ref CueInput input) =>
        {
            double part = Math.Max(0, Math.Min(1, (time - began - 0.2) / 0.8));
            input.Bridge = V3.Add(from, to - from, part);
            input.Bridge.z = 0.05;
            input.IsPlantHeld = time > began + 0.1 && part < 1;
            usual(time, ref input);
        };
        to = new V3(-0.4, 0.3, 0);
        person.Until(() => person.Carried == 1, 3);
        bool isMoved = Math.Abs(match.Layout.XOf(8) + 0.4) < 0.03 && Math.Abs(match.Layout.YOf(8) - 0.3) < 0.03;
        person.Until(() => false, 0.5);
        from = to;
        to = new V3(0, table.OuterWidth / 2 + 0.2, 0);
        began = person.Hands.Now;
        person.Until(() => person.Carried == 2, 3);
        bool isAway = !PoolBalls.Has(match.Layout.On, 8);
        bool isBack = match.Do(match.Me, PoolWish.AskTakeBack) && PoolBalls.Has(match.Layout.On, 8);
        Check("in practice the free hand moves any ball, or puts it away, and that can be undone", isMoved && isAway && isBack, $"{isMoved} {isAway} {isBack}");
        Check("a hand that holds a ball is no bridge", person.Both == 0, $"{person.Both} pictures");
    }

    /// <summary>
    /// In practice the ball comes back from the cushion against the cue, which was taken back and lies still. What the hands
    /// touch after the strike has to reach the balls, or it would roll through the wood.
    /// </summary>
    private static void HeldStill()
    {
        var person = new Person(55, new PoolWants { Cloth = ClothSpeed.Normal }) { Plays = false };
        person.Until(() => person.Match.Moment == PoolMoment.Rest, 5);
        PoolMatch match = person.Match;
        bool isPut = match.Put(match.Me, PoolBalls.Cue, -0.9, 0.1);
        MadeUpHands hands = person.Hands;
        hands.Scene.Table = TablePlan.Of(match.Rules.Table);
        hands.Scene.Layout.CopyFrom(match.Layout);
        hands.PutBall(-0.9, 0.1);
        hands.Way = new V3(-1, 0, 0);
        hands.PlantAt = hands.Now + 0.2;
        double end = hands.Swing(0.6, MadeUpHands.Kind.Slower, hands.Now + 0.9) + 0.25;
        Func<double, double> swing = hands.Forward;
        double there = swing(end);
        hands.Forward = time => time < end ? swing(time) : there + (-0.02 - there) * 0.5 * (1 - Math.Cos(Math.PI * Math.Min(1, (time - end) / 0.3)));
        bool isStruck = person.Until(() => person.Mine == 1, 5);
        person.Until(() => match.Moment == PoolMoment.Rest, 20);
        double tip = person.Cue.View.Tip.x;
        double ball = match.Layout.XOf(PoolBalls.Cue);
        Check("a ball that rolls back against the cue stays in front of it", isPut && isStruck && ball < tip, $"{isPut} {isStruck}, ball {ball:0.000}, tip {tip:0.000}");
    }

    /// <summary>An alarm or a menu in the middle of the stroke: the cue goes through the ball and nothing happens.</summary>
    private static void Stopped()
    {
        var person = new Person(60, new PoolWants { Cloth = ClothSpeed.Normal });
        person.Press(PoolButton.OtherGame, PoolButton.NineBall, PoolButton.Easy, PoolButton.Start);
        person.Until(() => person.Match.Now.Turn == person.Match.Me && person.Cue.IsPlanted, 300);
        person.MayPlay = false;
        int strikes = person.Mine;
        person.Until(() => false, 5);
        bool isStill = person.Mine == strikes && person.Match.Moment == PoolMoment.Rest && !person.Cue.Scene.MayStrike && !person.Cue.Aim.IsThere;
        person.MayPlay = true;
        Check("nobody strikes in an alarm, and afterwards it goes on", isStill && person.Until(() => person.Mine > strikes, 60), $"{isStill} {person.Mine}");
    }
}
