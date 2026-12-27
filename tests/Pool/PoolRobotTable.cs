using System;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// A table for two computer players: racks, shots with the film that players see, and balls that go back on their spots.
/// </summary>
internal sealed class PoolRobotTable
{
    private readonly PoolRun _run = new();
    private readonly PoolRobot[] _players = new PoolRobot[2];
    private readonly Random _chance;

    public readonly PoolLayout Layout = new();
    public readonly PoolRobotReferee Judge;
    public readonly TablePlan Table;
    public PoolFacts Facts;
    public RobotPlan Plan;
    public PoolRobot.Idea Aimed;
    public string Wrong = "";
    public int Pots;

    public PoolRobotTable(in PoolRules rules, PoolLevel a, PoolLevel b, int seed, Side first = Side.A)
    {
        _chance = new Random(seed);
        _players[0] = new PoolRobot(a, seed * 2 + 1);
        _players[1] = new PoolRobot(b, seed * 2 + 2);
        Table = TablePlan.Of(rules.Table);
        Judge = new PoolRobotReferee(rules, first);
        MakeRack();
    }

    public PoolRun Run => _run;

    public PoolRobot Player => _players[Judge.Now.Turn == Side.A ? 0 : 1];

    public void MakeRack()
    {
        if (Judge.Rack == PoolRackWish.Fourteen)
        {
            PoolRacks.SetFourteen(Table, 0xFFFE & ~Layout.On, _chance, Layout);
        }
        else
        {
            PoolRacks.Set(Judge.Rules.Game, Table, Judge.Rules.Reds, _chance, Layout);
        }
    }

    /// <summary>
    /// Any position somewhere in the middle of a game, with balls that touch one another, lie at a cushion or in the jaws,
    /// and the cue ball on the cloth or in the hand.
    /// </summary>
    public void Scatter()
    {
        PoolGame game = Judge.Rules.Game;
        var now = new PoolSituation
        {
            Game = game, Phase = PoolPhase.Shot, Turn = Side.A, TimeA = -1, TimeB = -1, LivesA = 3, LivesB = 3, PointsA = 10, PointsB = 10,
        };
        double share = 0.15 + 0.85 * _chance.NextDouble();
        uint left = 0, on = PoolBalls.Reds;
        int last = game == PoolGame.NineBall ? 9 : game == PoolGame.TenBall ? 10 : 15;
        if (game == PoolGame.Snooker)
        {
            int reds = _chance.Next(7), kind = _chance.Next(3), first = reds > 0 || kind == 0 ? 0 : _chance.Next(6);
            left = ((1u << (reds + 1)) - 2) | (PoolBalls.Colours & ~((1u << (PoolBalls.FirstColour + first)) - 1));
            on = kind == 0 ? PoolBalls.Colours : reds > 0 ? PoolBalls.Reds : 1u << (PoolBalls.FirstColour + first);
            now.IsFree = kind != 0 && _chance.Next(10) == 0;
        }
        else
        {
            for (int ball = 1; ball <= last; ball++)
            {
                left |= _chance.NextDouble() < share ? PoolBalls.Bit(ball) : 0;
            }
            left |= PoolBalls.Bit(game is PoolGame.EightBall or PoolGame.Blackball ? 8 : last);
            now.Group = game is PoolGame.EightBall or PoolGame.Blackball ? (BallGroup)_chance.Next(3) : BallGroup.None;
            now.IsFree = game == PoolGame.Blackball && _chance.Next(10) == 0;
        }
        now.Left = left;
        bool isLine = game is PoolGame.Snooker or PoolGame.Blackball or PoolGame.Killer or PoolGame.Straight;
        now.Hand = _chance.Next(10) switch
        {
            0 or 1 => isLine ? CueBallHand.Line : CueBallHand.Anywhere,
            2 when game == PoolGame.EightBall => CueBallHand.Line,
            2 when game is PoolGame.EightBall or PoolGame.Blackball => CueBallHand.Optional,
            _ => CueBallHand.No,
        };
        Layout.Clear();
        for (int ball = PoolBalls.Most - 1; ball >= 0; ball--)
        {
            if (ball == 0 || PoolBalls.Has(left, ball))
            {
                Drop(ball);
            }
        }
        Judge.Place(in now, on);
    }

    private void Drop(int ball)
    {
        double wide = Table.Length / 2 - Table.Radius, high = Table.Width / 2 - Table.Radius, touches = 2 * Table.Radius + 0.00002, x, y;
        int kind = _chance.Next(20);
        do
        {
            x = (2 * _chance.NextDouble() - 1) * wide;
            y = (2 * _chance.NextDouble() - 1) * high;
            if (kind < 2)
            {
                y = Math.Sign(y) * high; // At a cushion, or in its corner.
                x = Table.Kind == TableSize.Snooker12 || Math.Abs(x) > 0.1 ? x : 0.1;
            }
            else if (kind < (ball == 0 ? 3 : 5))
            {
                Layout.Nearest(x, y, 0, out int other);
                double turn = 2 * Math.PI * _chance.NextDouble();
                if (other >= 0 && other < PoolBalls.Most && PoolBalls.Has(Layout.On, other))
                {
                    x = Layout.XOf(other) + touches * Math.Cos(turn);
                    y = Layout.YOf(other) + touches * Math.Sin(turn);
                }
            }
        }
        while (Math.Abs(x) > wide || Math.Abs(y) > high || Layout.Nearest(x, y, 0, out _) < 2 * Table.Radius + 0.00001);
        Layout.Put(ball, x, y);
    }

    /// <summary>Lets whoever's turn it is think, in pieces as in the game.</summary>
    public void Think()
    {
        PoolRobot player = Player;
        player.Start(Judge, Layout);
        while (!player.Work(200))
        {
        }
        Plan = player.Plan;
        Aimed = player.Played;
    }

    /// <summary>One turn: think, put, strike, judge, and put the balls back.</summary>
    public void Play()
    {
        Think();
        if (Plan.Choice != PoolChoice.None)
        {
            Say((Judge.Now.Choices & Plan.Choice) == 0, $"chose {Plan.Choice} of {Judge.Now.Choices}");
            Judge.Step(new PoolAct { Kind = PoolActKind.Choose, Choice = Plan.Choice });
            if (Judge.Rack != PoolRackWish.None)
            {
                MakeRack();
            }
            return;
        }
        Put();
        Strike(Plan.Strike);
        Judge.Step(new PoolAct { Kind = PoolActKind.Shot, Facts = Facts });
        Pots += PoolBalls.Count(Facts.Potted);
        Layout.CopyFrom(_run.End);
        foreach (PoolSpotting one in Judge.Spots)
        {
            Spot(one);
        }
        if (Judge.Rack != PoolRackWish.None)
        {
            MakeRack();
        }
        if (!PoolBalls.Has(Layout.On, 0))
        {
            V3 place = Table.CueBallStart;
            for (int i = 0; Layout.Nearest(place.x, place.y, 1, out _) < 2.1 * Table.Radius; i++)
            {
                place.y = (i % 2 == 0 ? 1 : -1) * 0.02 * i; // It is in the hand: only that it lies somewhere.
            }
            Layout.Put(0, place.x, place.y);
        }
        Say(Judge.Now.Phase != PoolPhase.Over && (Layout.On & ~1u) != Judge.Now.Left, "other balls than the referee thinks");
    }

    /// <summary>The cue ball goes where the plan wants it, if the rules let it.</summary>
    public void Put()
    {
        CueBallHand hand = Judge.Now.Hand;
        Say(Plan.MovesCueBall && hand == CueBallHand.No, "moved the cue ball");
        if (!Plan.MovesCueBall)
        {
            Say(hand is CueBallHand.Line or CueBallHand.Anywhere, "didn't place the cue ball");
            return;
        }
        double x = Plan.CueX, y = Plan.CueY, far = x - Table.LineX;
        Say(Layout.Nearest(x, y, 1, out _) < 2 * Table.Radius + 0.0005, "put the cue ball on another ball");
        Say(Math.Abs(x) > Table.Length / 2 - Table.Radius || Math.Abs(y) > Table.Width / 2 - Table.Radius, "put the cue ball on a rail");
        bool isInD = Table.DRadius <= 0 || far * far + y * y <= Table.DRadius * Table.DRadius;
        Say(hand != CueBallHand.Anywhere && (x > Table.LineX || !isInD), "put it in front of the line");
        Layout.Put(0, x, y);
        Say(Layout.XOf(0) != x || Layout.YOf(0) != y, "the place wasn't rounded");
    }

    private void Say(bool isWrong, string what) => Wrong += isWrong ? $"{Judge.Rules.Game}: {what}; " : "";

    /// <summary>Plays a strike and writes down what the referee has to know.</summary>
    public void Strike(in PoolStrike strike)
    {
        PoolSituation now = Judge.Now;
        Facts = new PoolFacts
        {
            CalledBall = Plan.Aim, CalledPocket = Plan.CalledPocket, IsSafety = Plan.IsSafety, Aim = Plan.Aim,
            TouchingBefore = Touching(), SightBefore = 3,
        };
        _run.Start(Table.Kind, Judge.Rules.Cloth, Layout, in strike, null);
        double crossed = Layout.XOf(0) >= Table.LineX ? 0 : double.MaxValue;
        while (!_run.Work(1))
        {
            crossed = crossed == double.MaxValue && _run.Ball(0).x >= Table.LineX ? _run.Known : crossed;
        }
        double firstAt = -1;
        uint plain = 0;
        while (_run.TryNote(1e9, out ShotNote note))
        {
            bool isCue = note.A == 0 || (note.Kind == NoteKind.Ball && note.B == 0);
            if (note.Kind == NoteKind.Ball)
            {
                if (isCue && (Facts.First == 0 || note.Time - firstAt < 0.0001))
                {
                    plain = Facts.First == 0 && plain == 0 && firstAt < 0 ? PoolBalls.Bit(note.A + note.B) : 0;
                    Facts.IsBehindLine |= Facts.First == 0 && crossed > note.Time && Layout.XOf(note.A + note.B) < Table.LineX;
                    Facts.First |= PoolBalls.Bit(note.A + note.B);
                    firstAt = note.Time;
                }
                else if (((PoolBalls.Bit(note.A) | PoolBalls.Bit(note.B)) & plain) != 0)
                {
                    plain = 0;
                }
            }
            else if (note.Kind == NoteKind.Cushion)
            {
                Facts.HasAnyRail = true;
                Facts.HasRailAfter |= Facts.First != 0;
                Facts.Driven |= isCue ? 0 : PoolBalls.Bit(note.A);
                Facts.CueRailsAfter += (byte)(isCue && Facts.First != 0 && Facts.CueRailsAfter < 200 ? 1 : 0);
                firstAt = firstAt < 0 ? 0 : firstAt; // Over a cushion first: not plain.
            }
        }
        for (int ball = 0; ball < PoolBalls.Most; ball++)
        {
            int pocket = _run.PocketOf(ball);
            if (!PoolBalls.Has(Layout.On, ball) || PoolBalls.Has(_run.End.On, ball))
            {
                continue;
            }
            bool isOff = PoolBalls.Has(_run.Off, ball);
            if (ball == 0)
            {
                Facts.IsCueBallPotted = !isOff;
                Facts.IsCueBallOff = isOff;
                continue;
            }
            Facts.Off |= isOff ? PoolBalls.Bit(ball) : 0;
            Facts.Potted |= isOff ? 0 : PoolBalls.Bit(ball);
            Facts.Driven |= PoolBalls.Bit(ball);
            Facts.HasRailAfter = true;
            Facts.Pockets |= (ulong)Math.Max(0, pocket) << (3 * ball);
        }
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            Facts.Over |= PoolBalls.Has(_run.End.On, ball) && _run.End.XOf(ball) < 0 ? PoolBalls.Bit(ball) : 0;
        }
        Facts.Over |= Facts.Potted;
        Facts.Plain = plain & Facts.Potted;
        Facts.Moved = Facts.TouchingBefore & Facts.First & (now.Game is PoolGame.Snooker or PoolGame.Blackball ? ~0u : 0);
        if (Facts.TouchingBefore != 0 && now.Game == PoolGame.Blackball && Facts.First == 0)
        {
            Facts.First = Facts.TouchingBefore;
            Facts.HasRailAfter |= Facts.HasAnyRail;
        }
        Facts.SightAfter = (byte)(now.Game != PoolGame.Snooker || Facts.IsCueBallPotted || Facts.IsCueBallOff ? 3
            : Sight(_run.End, PoolBalls.Reds & _run.End.On));
    }

    private uint Touching()
    {
        uint touching = 0;
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            double x = Layout.XOf(ball) - Layout.XOf(0), y = Layout.YOf(ball) - Layout.YOf(0);
            touching |= PoolBalls.Has(Layout.On, ball) && Math.Sqrt(x * x + y * y) < 2 * Table.Radius + 0.00006 ? PoolBalls.Bit(ball) : 0;
        }
        return touching;
    }

    /// <summary>3: both edges of a ball that is on can be hit in a straight way. A rough one, for the free ball.</summary>
    public int Sight(PoolLayout at, uint on)
    {
        if (on == 0)
        {
            return 3;
        }
        double wide = 2 * Table.Radius;
        int best = 0;
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            if (!PoolBalls.Has(on, ball))
            {
                continue;
            }
            double dx = at.XOf(ball) - at.XOf(0), dy = at.YOf(ball) - at.YOf(0), far = Math.Sqrt(dx * dx + dy * dy),
                middle = Math.Atan2(dy, dx);
            int free = 0;
            foreach (double part in new[] { -0.999, 0, 0.999 })
            {
                double turn = middle + Math.Asin(Math.Min(1, part * wide / far)), x = Math.Cos(turn), y = Math.Sin(turn);
                bool isFree = true;
                for (int i = 1; i < PoolBalls.Most; i++)
                {
                    double ox = at.XOf(i) - at.XOf(0), oy = at.YOf(i) - at.YOf(0), along = ox * x + oy * y;
                    isFree &= i == ball || PoolBalls.Has(on, i) || !PoolBalls.Has(at.On, i) || along <= 0 || along > far
                        || Math.Abs(ox * y - oy * x) >= wide;
                }
                free += isFree ? 1 : 0;
            }
            best = Math.Max(best, free);
        }
        return best;
    }

    private void Spot(PoolSpotting one)
    {
        double x = Table.FootSpotX;
        if (one.Spot >= PoolSpot.Yellow)
        {
            int own = one.Spot - PoolSpot.Yellow, at = own;
            for (int i = Table.ColourSpots.Length - 1; i >= 0 && Taken(Table.ColourSpots[at]); i--)
            {
                at = i;
            }
            if (!Taken(Table.ColourSpots[at]))
            {
                Layout.Put(one.Ball, Table.ColourSpots[at].x, Table.ColourSpots[at].y);
                return;
            }
            x = Table.ColourSpots[own].x;
        }
        double end = Table.Length / 2 - Table.Radius, step = 0.0005;
        while (x < end && Layout.Nearest(x, 0, 0, out _) < 2 * Table.Radius + 0.0002)
        {
            x += step;
        }
        while (Layout.Nearest(x, 0, 0, out _) < 2 * Table.Radius + 0.0002)
        {
            x -= step;
        }
        Layout.Put(one.Ball, x, 0);
    }

    private bool Taken(V3 spot) => Layout.Nearest(spot.x, spot.y, 0, out _) < 2 * Table.Radius + 0.0002;
}
