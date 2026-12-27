using System;
using System.Collections.Generic;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>One match on one PC, from the first rack to the last.</summary>
internal static class PoolMatchTests
{
    private const double Picture = 1 / 72.0;

    private static readonly MadeUpKit Kit = new();

    /// <summary>A match with a player who does only what the test says.</summary>
    private sealed class Table
    {
        public readonly PoolMatch Match;
        public readonly List<PoolNews> News = new();
        public double Now = 20;

        public Table(in PoolRules rules, Side first = Side.A, Side owned = Side.None, int seed = 1)
        {
            Match = new PoolMatch(1, Side.A, owned, rules, first, seed, null, Kit);
            Run(0.5);
        }

        public void Picture()
        {
            Now += PoolMatchTests.Picture;
            while (!Match.Work(4000))
            {
            }
            Match.Step(Now);
            while (Match.TryNews(out PoolNews news))
            {
                News.Add(news);
            }
        }

        public void Run(double seconds)
        {
            for (double end = Now + seconds; Now < end;)
            {
                Picture();
            }
        }

        public bool Until(Func<bool> isSo, double seconds = 60)
        {
            for (double end = Now + seconds; Now < end && !isSo();)
            {
                Picture();
            }
            return isSo();
        }

        public bool Strike(Side who, double speed = 1.5, double angle = 0.05) => Match.Strike(who,
            PoolStrike.Round(new V3(Math.Cos(angle), Math.Sin(angle), 0), speed, 0, 0, CueKind.Usual, false), Now, 0);

        /// <summary>Strikes until the match stands like this. The made-up referee goes through everything in a few shots.</summary>
        public bool PlayTo(Func<PoolSituation, bool> isSo)
        {
            for (int i = 0; i < 200; i++)
            {
                Until(() => Match.Moment == PoolMoment.Rest);
                PoolSituation now = Match.Now;
                if (isSo(now))
                {
                    return true;
                }
                if (now.Phase == PoolPhase.Over)
                {
                    Match.Do(Side.A, PoolWish.NextRack);
                }
                else if (!Strike(now.Turn, 0.7 + 0.2 * (i % 9), 0.13 * i))
                {
                    return false;
                }
            }
            return false;
        }

        public int Count(PoolNewsKind kind) => News.FindAll(news => news.Kind == kind).Count;
    }

    private static PoolRules Rules(PoolGame game = PoolGame.EightBall, byte race = 9)
    {
        PoolRules rules = PoolRules.Usual(game);
        rules.RaceA = rules.RaceB = race;
        return rules;
    }

    public static void Run()
    {
        Begins();
        Moments();
        WhoMayWhat();
        CueBall();
        Calls();
        WrongCall();
        Racks();
        Pictures();
        Truth();
        LateTouch();
        LateHand();
        LateClock();
        Missing();
        WholeSheet();
        JunkSheets();
        Practice();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("pool match: " + name, ok, detail);

    private static void Begins()
    {
        int right = 0, a = 0;
        for (int i = 0; i < 40; i++)
        {
            var table = new Table(Rules(), Side.None, seed: i);
            bool isThrown = table.Count(PoolNewsKind.Coin) == 1 && table.Match.Now.Phase == PoolPhase.Break
                && table.Match.Moment == PoolMoment.Settle;
            table.Run(1);
            right += isThrown && table.Match.Moment == PoolMoment.Rest && table.Count(PoolNewsKind.Turn) == 1 ? 1 : 0;
            a += table.Match.Now.Turn == Side.A ? 1 : 0;
        }
        Check("the coin says who breaks, once, and it is a fair one", right == 40 && a is > 8 and < 32, $"{a} of 40 for A");
        var given = new Table(Rules(), Side.B);
        Check("or it is known who breaks", given.Count(PoolNewsKind.Coin) == 0 && given.Match.Now.Turn == Side.B
            && given.Match.Moment == PoolMoment.Rest);
        int balls = 0;
        foreach (PoolGame game in new[] { PoolGame.EightBall, PoolGame.NineBall, PoolGame.TenBall, PoolGame.Snooker, PoolGame.Straight,
            PoolGame.Blackball })
        {
            PoolLayout lies = new Table(Rules(game)).Match.Layout;
            balls += PoolBalls.Count(lies.On) == game switch { PoolGame.NineBall => 10, PoolGame.TenBall => 11, PoolGame.Snooker => 13,
                _ => 16 } ? 1 : 0;
        }
        Check("each game has its balls on the table", balls == 6, $"{balls} of 6");
    }

    /// <summary>Nobody may read on the board how a shot ends before he sees it.</summary>
    private static void Moments()
    {
        var table = new Table(Rules());
        double struck = table.Now;
        table.Strike(Side.A, 3);
        bool isEarly = false;
        PoolSituation before = table.Match.Now;
        while (table.Match.Moment == PoolMoment.Shot)
        {
            table.Picture();
            bool isStill = table.Match.Run.IsDone && table.Now >= table.Match.RunBegan + table.Match.Run.Known;
            isEarly |= !isStill
                && (table.Count(PoolNewsKind.Called) > 0 || table.Match.Now.Turn != before.Turn || table.Match.Moment != PoolMoment.Shot);
        }
        double over = table.Match.RunBegan + table.Match.Run.Known, called = table.News.Find(news => news.Kind == PoolNewsKind.Called).At;
        Check("nothing is called before the balls lie still", !isEarly && called >= over && called - over < 2 * Picture,
            $"{1000 * (called - over):0} ms after it");
        Check("the shot began when the tip met the ball", Math.Abs(table.Match.RunBegan - (struck - PoolStrike.TouchAt)) < 1e-9
            && Math.Abs(table.News.Find(news => news.Kind == PoolNewsKind.Struck).At - struck) < 1e-9);
        double settled = table.Now;
        table.Until(() => table.Match.Moment == PoolMoment.Rest);
        Check("then it takes a moment before the next one can strike", table.Now - settled is > 0.55 and < 1.05, $"{table.Now - settled:0.00} s");
        table.Run(3);
        Check("how long he thinks is known", Math.Abs(table.Match.Thinking - 3) < 0.05, $"{table.Match.Thinking:0.00} s");
        var speed = new Table(Rules(PoolGame.Speed));
        speed.Run(5);
        double waiting = speed.Match.Clock;
        speed.Strike(Side.A, 2);
        speed.Until(() => speed.Match.Moment == PoolMoment.Rest);
        double shot = speed.Match.Clock;
        bool isShot = speed.PlayTo(now => now.Phase == PoolPhase.Shot);
        double from = speed.Match.Clock;
        speed.Run(2);
        double thought = speed.Match.Clock - from;
        speed.Strike(speed.Match.Now.Turn, 2);
        speed.Until(() => speed.Match.Moment == PoolMoment.Settle);
        double ran = speed.Match.Clock - from - thought;
        Check("speed pool: the clock runs from the break on, and stands while the balls run",
            isShot && waiting == 0 && shot < 0.05 && Math.Abs(thought - 2) < 0.1 && Math.Abs(ran) < 0.1,
            $"{waiting:0.0} s before the break, {thought:0.0} of 2 s while he thinks, {ran:0.0} s while they run");
    }

    private static void WhoMayWhat()
    {
        var table = new Table(Rules(), owned: Side.A);
        bool isOnlyMine = table.Match.MayStrike && !table.Strike(Side.B) && !table.Match.Do(Side.B, PoolWish.GiveUp);
        table.Strike(Side.A);
        bool isRefused = !table.Match.MayStrike && !table.Strike(Side.A) && !table.Match.Put(Side.A, 0, -0.9, 0) && !table.Match.Do(Side.A,
            PoolWish.NextRack);
        table.Until(() => table.Match.Moment == PoolMoment.Settle);
        bool isTooEarly = !table.Strike(Side.A) && !table.Strike(Side.B);
        Check("one can only play for himself", isOnlyMine);
        Check("while the balls run nobody can do anything, and right after it nobody strikes", isRefused && isTooEarly);
        var both = new Table(Rules());
        bool isTurn = !both.Strike(Side.B) && both.Strike(Side.A);
        Check("alone one plays for both, but in turn", isTurn && both.PlayTo(now => now.Turn == Side.B && now.Phase == PoolPhase.Shot)
            && both.Strike(Side.B));
        Check("nobody is waited for when nobody else is there", both.Match.Silence == 0 && both.Match.HasWord);
    }

    private static void CueBall()
    {
        var table = new Table(Rules());
        PoolMatch match = table.Match;
        TablePlan plan = TablePlan.Of(match.Rules.Table);
        bool isPut = match.Hand == CueBallHand.Line && match.Put(Side.A, 0, plan.LineX - 0.2, 0.15);
        bool isThere = Math.Abs(match.Layout.XOf(0) - plan.LineX + 0.2) < 1e-4 && Math.Abs(match.Layout.YOf(0) - 0.15) < 1e-4;
        bool isRefused = !match.Put(Side.A, 0, 0.3, 0) && !match.Put(Side.A, 0, plan.LineX - 0.2, 2) && !match.Put(Side.A, 3, -0.9, 0)
            && !match.Put(Side.B, 0, plan.LineX - 0.2, 0) && !match.Put(Side.A, 0, double.NaN, 0);
        Check("the cue ball goes behind the line for the break, and nowhere else", isPut && isThere && isRefused);
        Check("it can be put somewhere else right away", match.Moment == PoolMoment.Rest && match.Put(Side.A, 0, plan.LineX - 0.3, 0.1));
        bool isAnywhere = table.PlayTo(now => now.Hand == CueBallHand.Anywhere && now.Phase == PoolPhase.Shot);
        Side who = match.Now.Turn;
        bool isSeen = PoolBalls.Has(match.Layout.On, 0);
        double free = 0.2;
        while (match.Layout.Nearest(free, 0.3, 1, out _) < 0.06)
        {
            free += 0.02;
        }
        int ball = PoolBalls.Lowest(match.Layout.On & ~1u);
        bool isOnBall = match.Put(who, 0, match.Layout.XOf(ball) + 0.01, match.Layout.YOf(ball));
        Check("after a foul it lies there to be taken, and goes anywhere but on another ball",
            isAnywhere && isSeen && match.Put(who, 0, free, 0.3) && !isOnBall);
    }

    private static void Calls()
    {
        var table = new Table(Rules(PoolGame.NineBall));
        PoolMatch match = table.Match;
        bool isCalled = match.Do(Side.A, PoolWish.CallPocket, pocket: 3) && match.CalledPocket == 3;
        bool isTaken = match.Do(Side.A, PoolWish.CallPocket, pocket: 3) && match.CalledPocket == 7;
        match.Do(Side.A, PoolWish.CallPocket, pocket: 5);
        bool isSafe = match.Do(Side.A, PoolWish.Safety) && match.IsSafety;
        bool isRefused = !match.Do(Side.B, PoolWish.CallPocket, pocket: 1) && !match.Do(Side.A, PoolWish.CallPocket, pocket: 6)
            && !match.Do(Side.A, PoolWish.NameColour, ball: 17) && !match.Do(Side.A, PoolWish.PushOut);
        Check("a pocket is called, and called off again", isCalled && isTaken && match.CalledPocket == 5);
        Check("what can't be said now isn't", isSafe && isRefused);
        table.Strike(Side.A);
        bool isKept = match.CalledPocket == 5; // The board shows it while the balls run.
        table.Until(() => match.Moment == PoolMoment.Rest);
        Check("it counts for one shot", isKept && match.CalledPocket == 7 && !match.IsSafety);
        var snooker = new Table(Rules(PoolGame.Snooker));
        bool isColour = snooker.PlayTo(now => now.MayNameColour);
        match = snooker.Match;
        bool isNamed = match.Do(match.Now.Turn, PoolWish.NameColour, ball: 19) && match.NamedColour == 19 && !match.Do(match.Now.Turn,
            PoolWish.NameColour, ball: 3);
        bool isOther = match.Do(match.Now.Turn, PoolWish.NameColour, ball: 21) && match.NamedColour == 21;
        Check("snooker: a colour is named, and another one instead", isColour && isNamed && isOther);
    }

    private static void WrongCall()
    {
        var table = new Table(Rules());
        PoolMatch match = table.Match;
        match.Put(Side.A, 0, -0.9, 0.11);
        int before = match.Layout.Check();
        bool isNothing = !match.MayFix && !match.Do(Side.A, PoolWish.AskFix, fix: PoolFix.PlayAgain);
        table.Strike(Side.A, 5);
        table.Until(() => match.Moment == PoolMoment.Rest);
        bool isMoved = match.Layout.Check() != before && match.MayFix;
        bool isDone = match.Do(Side.A, PoolWish.AskFix, fix: PoolFix.PlayAgain);
        table.Until(() => match.Moment == PoolMoment.Rest);
        Check("alone a shot can be played again at once, from where the balls lay", isNothing && isMoved && isDone && match.Layout.Check() == before
            && match.Now.Turn == Side.A && !match.MayFix);
        table.Strike(Side.A, 5);
        table.Until(() => match.Moment == PoolMoment.Rest);
        Side turn = match.Now.Turn;
        CueBallHand hand = match.Now.Hand;
        bool wasFoul = hand != CueBallHand.No;
        int end = match.Layout.Check();
        bool isOther = match.Do(Side.A, PoolWish.AskFix, fix: wasFoul ? PoolFix.WasGood : PoolFix.WasFoul) && match.Now.Hand != hand;
        table.Run(2);
        bool isBack = match.Do(Side.B, PoolWish.AskFix, fix: wasFoul ? PoolFix.WasFoul : PoolFix.WasGood) && match.Now.Hand == hand
            && match.Now.Turn == turn;
        table.Run(2);
        Check("good can be made a foul, and a foul good again", isOther && isBack && match.Layout.Check() == end);
        table.Strike(match.Now.Turn);
        table.Until(() => match.Moment == PoolMoment.Settle);
        Check("each correction is news for the board", table.Count(PoolNewsKind.Called) >= 5);
    }

    private static void Racks()
    {
        var table = new Table(Rules(race: 2));
        PoolMatch match = table.Match;
        bool isOver = table.PlayTo(now => now.Phase == PoolPhase.Over);
        bool isSaid = table.Count(PoolNewsKind.RackOver) == 1 && !table.Strike(match.Now.Turn) && match.Now.Winner != Side.None;
        bool isNew = match.Do(Side.A, PoolWish.NextRack) && match.Moment == PoolMoment.Settle && PoolBalls.Count(match.Layout.On) == 16
            && match.Now.Phase == PoolPhase.Break;
        double began = table.Now;
        table.Until(() => match.Moment == PoolMoment.Rest);
        Check("a rack ends, and the next one is racked", isOver && isSaid && isNew && table.Now - began is > 0.9 and < 1.1,
            $"{table.Now - began:0.00} s");
        bool isGiven = match.Do(match.Now.Turn, PoolWish.GiveUp) && match.Now.Phase is PoolPhase.Over or PoolPhase.Match;
        Check("somebody gives a rack up", isGiven);
        match.Do(Side.A, PoolWish.NextRack);
        for (int i = 0; i < 5 && match.Now.Phase != PoolPhase.Match; i++)
        {
            table.Run(1.5);
            match.Do(match.Now.Turn, PoolWish.GiveUp);
            match.Do(Side.A, PoolWish.NextRack);
        }
        table.Run(1.5);
        Check("the match ends, and then there is no next rack in it",
            match.Now.Phase == PoolPhase.Match && table.Count(PoolNewsKind.MatchOver) == 1 && !match.Do(Side.A, PoolWish.NextRack)
                && !match.MayStrike);
        var straight = new Table(Rules(PoolGame.Straight));
        int most = 0;
        bool isFourteen = false;
        for (int i = 0; i < 12 && !isFourteen; i++)
        {
            straight = new Table(Rules(PoolGame.Straight), seed: i);
            straight.PlayTo(now =>
            {
                isFourteen |= straight.Match.Judge.Rack == PoolRackWish.Fourteen;
                return isFourteen || now.Phase == PoolPhase.Over;
            });
            most = Math.Max(most, 16 - PoolBalls.Count(straight.Match.Layout.On));
        }
        var known = new PoolLayout();
        known.CopyFrom(straight.Match.Layout);
        bool isApart = true;
        double radius = TablePlan.Of(straight.Match.Rules.Table).Radius;
        for (int ball = 0; ball < 16; ball++)
        {
            isApart &= !PoolBalls.Has(known.On, ball) || known.Nearest(known.XOf(ball), known.YOf(ball), PoolBalls.Bit(ball),
                out _) > 2 * radius - 0.0001;
        }
        Check("no two balls lie in each other, whatever was put back", isApart,
            isFourteen ? "with fourteen new ones" : $"at most {most} were gone");
    }

    // ---------- Pictures ----------

    private static void Pictures()
    {
        var table = new Table(Rules());
        PoolMatch match = table.Match;
        BallView[] views = new BallView[PoolBalls.Most], last = new BallView[PoolBalls.Most];
        double fastest = 0, highest = 0, deepest = 0;
        for (int i = 0; i < 25; i++)
        {
            PoolSituation now = match.Now;
            if (match.Moment == PoolMoment.Rest && !match.Do(now.Turn, PoolWish.NextRack))
            {
                match.Do(now.Turn, i % 3 == 0 ? PoolWish.AskFix : PoolWish.None, fix: PoolFix.PlayAgain);
                table.Until(() => match.Moment == PoolMoment.Rest);
                table.Strike(match.Now.Turn, 1 + i % 5, 0.2 * i);
            }
            match.Balls(table.Now, last);
            for (int picture = 0; picture < 200; picture++)
            {
                table.Picture();
                match.Balls(table.Now, views);
                double lowest = 0;
                for (int ball = 0; ball < PoolBalls.Most; ball++)
                {
                    if (views[ball].IsThere && last[ball].IsThere && last[ball].Place.z > 0) // Not out of a pocket, that isn't seen.
                    {
                        fastest = Math.Max(fastest, (views[ball].Place - last[ball].Place).Len / Picture);
                    }
                    if (views[ball].IsThere && match.Moment != PoolMoment.Shot)
                    {
                        highest = Math.Max(highest, views[ball].Place.z);
                        lowest = Math.Min(lowest, views[ball].Place.z - 0.028);
                    }
                    last[ball] = views[ball];
                }
                deepest = Math.Min(deepest, lowest);
            }
        }
        Check("balls that are put back are carried there, over the table and never through it", fastest < 14
            && highest is > 0.06 and < 0.2 && deepest > -0.002,
            $"{fastest:0.0} m/s at most, {100 * highest:0} cm high");
        table = new Table(Rules());
        match = table.Match;
        table.Strike(Side.A, 4);
        while (!match.Work(4000))
        {
        }
        double at = table.Now;
        double garbage = Tennis.FlightTests.Allocates(() =>
        {
            at += 0.0001;
            match.Step(at);
            match.Balls(at, views);
            match.Work(10);
        });
        table.Now = at;
        table.Until(() => match.Moment == PoolMoment.Rest);
        at = table.Now;
        while (match.TryNews(out _))
        {
        }
        double still = Tennis.FlightTests.Allocates(() =>
        {
            at += 0.0001;
            match.Step(at);
            match.Balls(at, views);
            match.TryNews(out _);
            _ = match.MayStrike && match.HasWord && match.MayFix;
        });
        // With a friend: his beats are compared with what lies here in every picture.
        var line = new Catch();
        var together = new PoolMatch(3, Side.A, Side.A, Rules(), Side.A, 1, line, Kit);
        together.Step(1);
        at = 5;
        together.Step(at);
        while (together.TryNews(out _))
        {
        }
        together.Hear(new PoolBeat { Game = 3, Lies = together.Layout.Check(), Judge = 1 }, at);
        double friend = Tennis.FlightTests.Allocates(() =>
        {
            at += 0.0001;
            together.Step(at);
            together.Balls(at, views);
        });
        Check("a picture makes no garbage", garbage == 0 && still == 0 && friend == 0,
            $"{garbage:0} bytes while they run, {still:0} while they lie, {friend:0} with a friend");
    }

    /// <summary>Keeps the last of what was sent.</summary>
    private sealed class Catch : IPoolLine
    {
        public StrikeMessage Struck;
        public TouchMessage Touched;
        public ActMessage Acted;
        public PoolBeat Beaten;
        public string Text;

        public void Strike(in StrikeMessage message) => Struck = message;

        public void Touches(in TouchMessage message) => Touched = message;

        public void Act(in ActMessage message) => Acted = message;

        public void Beat(in PoolBeat message) => Beaten = message;

        public void Sheet(string text) => Text = text;
    }

    /// <summary>
    /// The friend's PC has the ball 6 mm beside where it lies here. From picture to picture nobody may see how it gets there,
    /// whenever his result comes.
    /// </summary>
    private static void Truth()
    {
        const double Beside = 0.006;
        var other = new MadeUpKit(); // Each kit has a film of its own.
        double most = 0, atEnd = 0;
        int right = 0, count = 0;
        // Seconds before the end of the film at which the result comes. Below 0: after it, while everybody waits.
        foreach (double early in new[] { 3.0, 0.8, 0.45, 0.3, 0.15, 0.02, -0.3, -1.5 })
        {
            Catch his = new(), mine = new();
            PoolMatch friend = new(3, Side.A, Side.A, Rules(), Side.A, 1, his, Kit), match = new(3, Side.B, Side.B, Rules(), Side.A, 2, mine,
                other);
            friend.Step(10);
            match.Step(10);
            friend.Strike(Side.A, PoolStrike.Round(new V3(1, 0.02, 0), 1.6, 0, 0, CueKind.Usual, false), 10, 0);
            match.Hear(his.Struck, 10);
            while (!friend.Work(4000) | !match.Work(4000))
            {
            }
            friend.Step(11);
            PoolLayout end = new(), placed = new();
            var touches = new List<PoolTouch>();
            bool isRead = PoolSheet.TryReadShot(his.Text, out byte game, out byte shot, out Side who, out PoolFacts facts, end, placed,
                out int check, touches);
            int moved = Alone(end);
            end.Put(moved, end.XOf(moved) + Beside, end.YOf(moved));
            placed.Put(moved, placed.XOf(moved) + Beside, placed.YOf(moved));
            string text = PoolSheet.Shot(game, shot, who, facts, end, placed, check, touches);
            double over = match.RunBegan + match.Run.Known, last = 0;
            BallView[] film = new BallView[PoolBalls.Most], views = new BallView[PoolBalls.Most];
            bool isTold = false;
            for (double now = 10; now < over + 3; now += Picture)
            {
                if (!isTold && now >= over - early)
                {
                    isTold = true;
                    match.HearSheet(text);
                }
                match.Step(now);
                match.Balls(now, views);
                friend.Run.At(now - match.RunBegan, film); // Not his own beginning: my picture starts 4 ms after his.
                double off = views[moved].Place.x - film[moved].Place.x;
                most = Math.Max(most, Math.Abs(off - last));
                last = off;
                if (early >= 0.5 && Math.Abs(now - over) <= 0.5 * Picture)
                {
                    atEnd = Math.Max(atEnd, Math.Abs(off - Beside));
                }
            }
            count++;
            right += isRead && Math.Abs(last - Beside) < 0.0001 && match.Layout.Check() == placed.Check()
                && match.Moment == PoolMoment.Rest ? 1 : 0;
        }
        Check("a ball that lies elsewhere at the friend's is led there, and no picture shows it", right == count && most < 0.001,
            $"{right} of {count}, 6 mm in steps of {1000 * most:0.00} mm at most");
        Check("and it lies there when the film ends, if his result was early enough", atEnd < 0.0002, $"{1000 * atEnd:0.00} mm beside it");
    }

    /// <summary>
    /// The tip meets the ball again right before the end, and here the film is over already when I hear of it. The two
    /// find that out by their beats.
    /// </summary>
    private static void LateTouch()
    {
        Catch his = new(), mine = new();
        PoolMatch friend = new(3, Side.A, Side.A, Rules(), Side.A, 1, his, Kit);
        PoolMatch match = new(3, Side.B, Side.B, Rules(), Side.A, 2, mine, new MadeUpKit());
        friend.Step(10);
        match.Step(10);
        friend.Strike(Side.A, PoolStrike.Round(new V3(0, 1, 0), 0.6, 0, 0, CueKind.Usual, false), 10, 0);
        match.Hear(his.Struck, 10);
        while (!friend.Work(4000) | !match.Work(4000))
        {
        }
        friend.Step(11);
        match.HearSheet(his.Text);
        double over = match.RunBegan + match.Run.Known;
        friend.Step(over - 0.05);
        bool isTouched = friend.Touch(Side.A, PoolTouch.Round(over - 0.05 - friend.RunBegan, 0.5, 0, 0));
        match.Step(over + 0.02);
        bool isOver = match.Moment == PoolMoment.Settle;
        while (!friend.Work(4000))
        {
        }
        friend.Step(over + 0.1);
        mine.Acted = default;
        match.Hear(his.Touched);
        match.HearSheet(his.Text);
        match.Step(over + 0.15);
        double same = 0, still = 0;
        for (double now = over + 0.15; now < over + 20; now += Picture)
        {
            friend.Step(now);
            while (!match.Work(4000))
            {
            }
            match.Step(now);
            if (mine.Acted.Wish == PoolWish.WantSheet)
            {
                mine.Acted = default;
                match.HearSheet(PoolSheet.Whole(friend)); // While his balls run, it is older than what I have, and I ask again.
            }
            if (his.Beaten.Game != 0)
            {
                match.Hear(his.Beaten, now);
                his.Beaten = default;
            }
            still = still == 0 && friend.Moment != PoolMoment.Shot ? now : still;
            same = same == 0 && still > 0 && match.Kept == friend.Kept ? now : same;
        }
        Check("a touch that is heard of after the end is put right soon", isTouched && isOver && match.Kept == friend.Kept
            && same - still < 2.5, $"the same {same - still:0.0} s after his balls lie still");
    }

    /// <summary>
    /// The friend moves the cue ball and strikes it, and I hear of both in the same picture, as after a line that stood still.
    /// The ball gets to where he struck it through the air. Over the cloth it would look like a shot of its own.
    /// </summary>
    private static void LateHand()
    {
        Catch his = new(), mine = new();
        PoolMatch friend = new(3, Side.A, Side.A, Rules(), Side.A, 1, his, Kit), match = new(3, Side.B, Side.B, Rules(), Side.A, 2, mine, new MadeUpKit());
        friend.Step(10);
        match.Step(10);
        BallView[] film = new BallView[PoolBalls.Most], views = new BallView[PoolBalls.Most];
        match.Balls(10, views);
        V3 from = views[PoolBalls.Cue].Place;
        TablePlan table = TablePlan.Of(friend.Rules.Table);
        bool isPut = friend.Put(Side.A, PoolBalls.Cue, table.LineX - 0.1, 0.45);
        ActMessage put = his.Acted;
        friend.Step(11);
        friend.Strike(Side.A, PoolStrike.Round(new V3(1, -0.1, 0), 1, 0, 0, CueKind.Usual, false), 11, 0);
        match.Step(11 - Picture);
        match.Hear(put);
        match.Hear(his.Struck, 11);
        while (!match.Work(4000))
        {
        }
        int slides = 0, flies = 0;
        for (double now = 11; now < 12; now += Picture)
        {
            match.Step(now);
            match.Balls(now, views);
            match.Run.At(now - match.RunBegan, film);
            V3 at = views[PoolBalls.Cue].Place, lies = film[PoolBalls.Cue].Place;
            bool isOnWay = new V3(at.x - lies.x, at.y - lies.y, 0).Len > 0.1 && (at - from).Len > 0.05;
            flies += isOnWay && at.z > table.Radius + 0.015 ? 1 : 0;
            slides += isOnWay && at.z <= table.Radius + 0.015 ? 1 : 0;
        }
        bool isThere = (views[PoolBalls.Cue].Place - film[PoolBalls.Cue].Place).Len < 1e-9;
        Check("a ball that was put elsewhere right before the strike gets there through the air", isPut && match.Moment == PoolMoment.Shot && isThere
            && flies > 10 && slides == 0, $"{flies} pictures over the cloth, {slides} on it");
    }

    /// <summary>His strike is heard before my first picture, or at a time that can't be right. It is seen at once all the same.</summary>
    private static void LateClock()
    {
        string bad = "";
        for (int i = 0; i < 4; i++)
        {
            Catch his = new(), mine = new();
            PoolMatch friend = new(3, Side.A, Side.A, Rules(), Side.A, 1, his, Kit), match = new(3, Side.B, Side.B, Rules(), Side.A, 2, mine, new MadeUpKit());
            friend.Step(10);
            friend.Strike(Side.A, PoolStrike.Round(new V3(1, 0.02, 0), 1, 0, 0, CueKind.Usual, false), 10, 0);
            if (i % 2 == 1)
            {
                match.Step(7000);
            }
            match.Hear(his.Struck, i < 2 ? 7000 : 14000);
            match.Step(7000.1);
            double struck = 0;
            while (match.TryNews(out PoolNews news))
            {
                struck = news.Kind == PoolNewsKind.Struck ? news.At : struck;
            }
            bool isNow = match.Moment == PoolMoment.Shot && match.RunBegan is > 6999.9 and < 7001.2 && Math.Abs(struck - match.RunBegan - PoolStrike.TouchAt) < 1e-6;
            bad += isNow ? "" : $"{i}: {match.Moment} begins at {match.RunBegan:0.0} and is heard at {struck:0.0} ";
        }
        Check("a strike that comes before my first picture, or with a wrong time, begins now", bad.Length == 0, bad);
    }

    /// <summary>
    /// A change got lost, and I have asked for the whole match already. When the change itself comes first, that is enough:
    /// a whole match is long, and on a bad line it can take ten seconds.
    /// </summary>
    private static void Missing()
    {
        Catch his = new(), mine = new();
        PoolMatch friend = new(3, Side.A, Side.A, Rules(), Side.A, 1, his, Kit);
        PoolMatch match = new(3, Side.B, Side.B, Rules(), Side.A, 2, mine, new MadeUpKit());
        friend.Step(10);
        match.Step(10);
        bool isPut = friend.Put(Side.A, PoolBalls.Cue, TablePlan.Of(friend.Rules.Table).LineX - 0.2, 0.15);
        ActMessage lost = his.Acted;
        friend.Step(10.2);
        match.Hear(his.Beaten, 10.2);
        for (double now = 10.2; now < 11.5; now += Picture)
        {
            match.Step(now);
        }
        bool isAsked = mine.Acted.Wish == PoolWish.WantSheet && match.Kept != friend.Kept;
        match.Hear(lost);
        match.Step(11.6);
        mine.Acted = default;
        for (double now = 11.6; now < 15; now += Picture)
        {
            match.Step(now);
        }
        Check("a change that comes after all is enough, and I don't wait for the whole match", isPut && isAsked && match.Kept == friend.Kept
            && mine.Acted.Wish == PoolWish.None);
    }

    /// <summary>A ball with some room around it.</summary>
    private static int Alone(PoolLayout layout)
    {
        int best = 1;
        double most = 0;
        for (int ball = 1; ball < 16; ball++)
        {
            double room = PoolBalls.Has(layout.On, ball) && Math.Abs(layout.XOf(ball)) < 1 && Math.Abs(layout.YOf(ball)) < 0.5
                ? layout.Nearest(layout.XOf(ball), layout.YOf(ball), PoolBalls.Bit(ball), out _) : 0;
            (best, most) = room > most ? (ball, room) : (best, most);
        }
        return best;
    }

    // ---------- The whole match as a text ----------

    private static void WholeSheet()
    {
        int same = 0, count = 0, longest = 0;
        string bad = "";
        foreach (PoolGame game in new[] { PoolGame.EightBall, PoolGame.Snooker, PoolGame.Straight })
        {
            var table = new Table(Rules(game), Side.None, seed: 5);
            for (int i = 0; i < 30; i++)
            {
                table.Run(0.8);
                PoolSituation now = table.Match.Now;
                if (table.Match.Moment == PoolMoment.Rest)
                {
                    table.Match.Do(now.Turn, PoolWish.CallPocket, pocket: (byte)(i % 6));
                    _ = table.Match.Do(now.Turn, PoolWish.NextRack) || table.Strike(now.Turn, 1 + i % 3, 0.3 * i);
                }
                string text = PoolSheet.Whole(table.Match);
                longest = Math.Max(longest, text.Length);
                PoolMatch read = PoolSheet.ReadWhole(text, Side.B, Side.None, null, 3, new MadeUpKit());
                count++;
                bool isRunning = table.Match.Moment is PoolMoment.Shot or PoolMoment.Waits;
                bool isSame = read != null && read.Version == table.Match.Version && read.Kept == table.Match.Kept && read.Me == Side.B
                    && read.Rules.Equals(table.Match.Rules) && read.Moment == (isRunning ? PoolMoment.Shot : PoolMoment.Settle);
                if (isSame && isRunning)
                {
                    // The same shot ends in the same place, and is judged the same.
                    for (double at = 0; read.Moment == PoolMoment.Shot && at < 40; at += 0.05)
                    {
                        while (!read.Work(4000))
                        {
                        }
                        read.Step(at);
                    }
                    table.Until(() => table.Match.Moment != PoolMoment.Shot);
                    isSame = read.Kept == table.Match.Kept;
                }
                same += isSame ? 1 : 0;
                bad = isSame || bad.Length > 0 ? bad : $"{game} {i} running {isRunning}";
            }
        }
        Check("a whole match goes into a text and comes out the same, also in the middle of a shot", same == count,
            $"{same} of {count}, {longest} letters {bad}");
    }

    /// <summary>Sheets whose check number is right and whose content is nonsense. They come from another PC, so nothing may throw.</summary>
    private static void JunkSheets()
    {
        var chance = new Random(4);
        var table = new Table(Rules());
        table.Strike(Side.A);
        int taken = 0, thrown = 0;
        string first = "";
        var kit = new MadeUpKit();
        for (int i = 0; i < 1500; i++)
        {
            table.Picture();
            var whole = new BitBook();
            whole.TryFrom(PoolSheet.Whole(table.Match));
            var changed = new BitBook();
            int length = i % 4 == 0 ? chance.Next(whole.Length) : whole.Length, wrong = 80 + chance.Next(whole.Length - 80);
            for (int bit = 0; bit < length; bit++)
            {
                bool value = whole.TakeFlag();
                changed.Put(bit > wrong && bit < wrong + 40 ? chance.Next(2) == 0 : value);
            }
            try
            {
                PoolMatch read = PoolSheet.ReadWhole(changed.ToText(), Side.B, Side.B, null, 3, kit);
                taken += read != null ? 1 : 0;
                for (int step = 0; read != null && step < 3; step++)
                {
                    read.Work(20);
                    read.Step(step);
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                thrown++;
                first = first.Length > 0 ? first : e.ToString();
            }
        }
        Check("no sheet from another PC makes an error, whatever is in it", thrown == 0, $"1500 sheets, {taken} taken, {thrown} errors {first}");
    }

    // ---------- Practice ----------

    private static void Practice()
    {
        if (!PoolTwoPlayers.HasBook)
        {
            return;
        }
        var table = new Table(PoolRules.Usual(PoolGame.Practice), Side.A);
        PoolMatch match = table.Match;
        int first = match.Layout.Check();
        bool isPut = match.Put(Side.A, 4, 0.1, 0.4) && match.Put(Side.A, 0, 0.3, 0.2) && match.Do(Side.A, PoolWish.TakeBall, ball: 9);
        bool isGone = !PoolBalls.Has(match.Layout.On, 9) && PoolBalls.Has(match.Layout.On, 4);
        match.Do(Side.A, PoolWish.Undo);
        table.Run(1);
        bool isBack = PoolBalls.Has(match.Layout.On, 9);
        match.Do(Side.A, PoolWish.Undo);
        table.Run(1);
        match.Do(Side.A, PoolWish.Undo);
        table.Run(1);
        Check("practice: every ball can be put anywhere or taken away, and each step can be undone",
            isPut && isGone && isBack && match.Layout.Check() == first && !match.CanUndo && match.CanRedo);
        // Taken away and brought back between two pictures: nobody has seen that it was gone.
        BallView[] before = new BallView[PoolBalls.Most], after = new BallView[PoolBalls.Most];
        match.Balls(table.Now, before);
        match.Do(Side.A, PoolWish.TakeBall, ball: 5);
        match.Do(Side.A, PoolWish.Undo);
        match.Balls(table.Now, after);
        Check("practice: two changes between two pictures move no ball", after[5].IsThere && (after[5].Place - before[5].Place).Len < 1e-9,
            $"{1000 * (after[5].Place - before[5].Place).Len:0.0} mm");
        table.Run(1);
        table.Strike(Side.A, 5);
        table.Until(() => match.Moment == PoolMoment.Rest);
        bool isPlayed = match.Layout.Check() != first && match.HasShot;
        match.Do(Side.A, PoolWish.AskSameAgain);
        table.Run(1);
        Check("practice: the same shot once more", isPlayed && match.Layout.Check() == first && match.MayStrike);
        match.Do(Side.A, PoolWish.Rack, rack: PoolGame.NineBall);
        table.Run(1.5);
        Check("practice: another rack", PoolBalls.Count(match.Layout.On) == 10 && match.MayStrike);
        table.Strike(Side.A, 5);
        table.Until(() => match.Moment == PoolMoment.Rest);
        Check("practice: the turn never ends", match.MayStrike && table.Strike(Side.A));
    }
}
