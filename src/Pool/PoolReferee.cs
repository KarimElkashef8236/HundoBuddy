using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// The rules of 8-ball, 9-ball, 10-ball, straight pool, blackball, snooker, Killer and Speed pool. See
/// <see cref="PoolJudge"/> for how it is used. This file has what all games share: racks, choices, giving up and "Wrong
/// call?". The games are in the other files, one method for each.
/// </summary>
internal sealed partial class PoolReferee : PoolJudge
{
    /// <summary>What two friends have agreed on after a wrong call.</summary>
    private enum Ruling : byte { None, Good, Foul }

    private Stand _now, _before;
    private PoolFacts _last;
    private bool _canFix;
    private Ruling _ruling;

    /// <summary>A new match.</summary>
    /// <param name="first">Who breaks. None: the coin decides, which is the first act then.</param>
    public PoolReferee(in PoolRules rules, Side first) : base(rules)
    {
        NewRack(first == Side.None ? Side.A : first);
        if (first == Side.None)
        {
            _now.Phase = PoolPhase.Lot;
        }
    }

    public override PoolSituation Now
    {
        get
        {
            bool isOver = _now.Phase >= PoolPhase.Over, isStriking = _now.Phase is PoolPhase.Shot or PoolPhase.Choice;
            bool isCalled = Rules.Game is PoolGame.EightBall or PoolGame.TenBall ? isStriking
                : Rules.Game == PoolGame.Straight && (isStriking || _now.Phase == PoolPhase.Break);
            return new PoolSituation
            {
                Game = Rules.Game, Phase = _now.Phase, Turn = _now.Turn, Breaker = _now.Breaker, Winner = _now.Winner, Hand = _now.Hand,
                Left = _now.Left, On = isOver ? 0 : BallsOn(), Group = _now.Group, Choices = _now.Choices, MayPushOut = _now.MayPush,
                IsFree = _now.IsFree, NeedsCall = isCalled && Rules.Calls == CallRule.Obvious,
                MayNameColour = Rules.Game == PoolGame.Snooker && isStriking && (_now.On == OnColour || _now.IsFree),
                IsWarned = !isOver && (_now.IsWarned || (CountsFouls && _now.Fouls[_now.Turn] == 2)),
                PointsA = _now.Points.A, PointsB = _now.Points.B, RacksA = _now.Racks.A, RacksB = _now.Racks.B,
                FoulsA = _now.Fouls.A, FoulsB = _now.Fouls.B, LivesA = _now.Lives.A, LivesB = _now.Lives.B, Run = _now.Run,
                TimeA = _now.Times.A, TimeB = _now.Times.B,
            };
        }
    }

    /// <summary>A short word on what the last shot was worth: 0 foul, 1 miss, 2 again, 3 good. Whoever wants less gets it at once.</summary>
    public int Worth => _now.Worth;

    /// <summary>The last shot can still be called wrong.</summary>
    public bool MayFix => _canFix;

    private bool CountsFouls => Rules.HasThreeFouls && Rules.Game is PoolGame.NineBall or PoolGame.TenBall or PoolGame.Straight;

    private static Side Other(Side side) => side == Side.A ? Side.B : Side.A;

    private static bool Has(uint balls, int ball) => PoolBalls.Has(balls, ball);

    // ---------- The acts ----------

    public override void Step(in PoolAct act)
    {
        Quiet();
        bool isDone = act.Kind switch
        {
            PoolActKind.Shot => Shot(in act.Facts),
            PoolActKind.Choose => Choose(act.Choice),
            PoolActKind.Lot => Lot(act.Who),
            PoolActKind.Next => Next(),
            PoolActKind.GiveUp => GiveUp(act.Who),
            PoolActKind.Stalemate => Stalemate(),
            PoolActKind.Fix => Fix(in act),
            _ => false,
        };
        if (!isDone)
        {
            Quiet();
            Say.Add(PoolCodes.NotNow);
        }
    }

    private void Quiet()
    {
        Say.Clear();
        Spots.Clear();
        Rack = PoolRackWish.None;
    }

    private bool Shot(in PoolFacts facts)
    {
        if (_now.Phase == PoolPhase.Choice)
        {
            if (!Choose(PoolChoice.Play)) // Whoever just plays has chosen to play.
            {
                return false;
            }
            Quiet();
        }
        if (_now.Phase is not (PoolPhase.Break or PoolPhase.Shot))
        {
            return false;
        }
        Judge(in facts, Ruling.None);
        return true;
    }

    private void Judge(in PoolFacts facts, Ruling ruling)
    {
        Stand before = _now;
        PoolFacts f = facts;
        _ruling = ruling;
        switch (Rules.Game)
        {
            case PoolGame.EightBall:
                EightBall(in f);
                break;
            case PoolGame.Blackball:
                Blackball(in f);
                break;
            case PoolGame.NineBall:
            case PoolGame.TenBall:
                Rotation(in f);
                break;
            case PoolGame.Straight:
                Straight(in f);
                break;
            case PoolGame.Snooker:
                Snooker(in f);
                break;
            case PoolGame.Killer:
                Killer(in f);
                break;
            default:
                Speed(in f);
                break;
        }
        if ((f.IsPush || f.IsDouble) && !Rules.IsStrict && !before.Hinted[before.Turn])
        {
            _now.Hinted[before.Turn] = true; // Once is enough: it is no foul, and they may like to play like that.
            Say.Add(f.IsPush ? PoolCodes.PushHint : PoolCodes.DoubleHint);
        }
        bool isBad = false;
        foreach (byte code in Say)
        {
            isBad |= PoolCodes.IsFoul(code) || code is PoolCodes.WeakBreak or PoolCodes.WeakBreakMinusTwo or PoolCodes.LifeLost;
        }
        _now.Worth = _now.Winner != Side.None ? (_now.Winner == before.Turn ? 3 : 0) : isBad ? 0 : _now.Turn == before.Turn ? 3 : 1;
        _before = before;
        _last = f;
        _canFix = true;
    }

    private bool Lot(Side who)
    {
        if (_now.Phase != PoolPhase.Lot || who == Side.None)
        {
            return false;
        }
        if (_now.IsTie)
        {
            Go(who, CueBallHand.Line, PoolChoice.Play | PoolChoice.Again); // The coin only gives the choice who begins.
            return true;
        }
        _now.Breaker = who;
        Go(who, CueBallHand.Line);
        _now.Phase = PoolPhase.Break;
        return true;
    }

    private bool Next()
    {
        if (_now.Phase != PoolPhase.Over)
        {
            return false;
        }
        Side won = _now.Winner; // None after a draw.
        NewRack(won == Side.None || Rules.Order == BreakOrder.InTurn ? Other(_now.Breaker) : Rules.Order == BreakOrder.Winner ? won : Other(won));
        return true;
    }

    private bool GiveUp(Side who)
    {
        if (_now.Phase >= PoolPhase.Over || who == Side.None)
        {
            return false;
        }
        WinRack(Other(who), PoolCodes.GivenUp);
        _canFix = false;
        return true;
    }

    /// <summary>Both have agreed: the rack doesn't count, and the same player breaks again.</summary>
    private bool Stalemate()
    {
        if (_now.Phase >= PoolPhase.Over || (_now.Phase == PoolPhase.Lot && !_now.IsTie))
        {
            return false;
        }
        if (_now.IsTie)
        {
            Say.Add(PoolCodes.Stalemate); // Only the black again, not the whole frame.
            BlackAgain();
            _canFix = false;
            return true;
        }
        Pair points = _now.Points;
        NewRack(_now.Breaker);
        if (Rules.Game == PoolGame.Straight)
        {
            _now.Points = points;
            _now.Phase = PoolPhase.Lot;
        }
        Say.Add(PoolCodes.Stalemate);
        return true;
    }

    private bool Choose(PoolChoice choice)
    {
        if (_now.Phase != PoolPhase.Choice || (_now.Choices & choice) == 0 || (choice & (choice - 1)) != 0)
        {
            return false;
        }
        Side me = _now.Turn, you = Other(me);
        switch (choice)
        {
            case PoolChoice.Play:
                _now.Choices = PoolChoice.None;
                _now.Phase = PoolPhase.Shot;
                EndMisses();
                break;
            case PoolChoice.Again:
                _now.IsFree = false;
                EndMisses();
                Go(you, _now.Hand);
                _now.MayPush = _now.IsPushKept;
                _now.IsPushKept = false;
                if (Rules.Game == PoolGame.Straight) // The opening break once more.
                {
                    _now.Phase = PoolPhase.Break;
                    _now.Hand = CueBallHand.Line;
                    _now.Left = FullRack();
                    Rack = PoolRackWish.Full;
                }
                break;
            case PoolChoice.Back:
                BallsBack();
                break;
            case PoolChoice.Anywhere:
                _now.IsFree = false;
                EndMisses();
                Go(me, CueBallHand.Anywhere);
                break;
            default:
                NewRack(choice == PoolChoice.RackForMe ? me : you);
                break;
        }
        return true;
    }

    private void EndMisses()
    {
        _now.Misses = 0;
        _now.IsWarned = false;
        _now.HasOld = false;
    }

    // ---------- "Wrong call?" ----------

    /// <summary>
    /// Until the next strike. How a shot was called is worth something to whoever played it: foul 0, missed 1, once more 2,
    /// good 3. Whoever gives something away needs no yes from the friend.
    /// </summary>
    private bool Fix(in PoolAct act)
    {
        if (!_canFix || act.Who == Side.None)
        {
            return false;
        }
        int then = act.Fix == PoolFix.WasFoul ? 0 : act.Fix == PoolFix.PlayAgain ? 2 : 3;
        bool gains = act.Who == _before.Turn ? then > _now.Worth : then < _now.Worth;
        Stand stood = _now;
        if (act.Fix != PoolFix.PlayAgain)
        {
            _now = _before;
            Judge(in _last, act.Fix == PoolFix.WasGood ? Ruling.Good : Ruling.Foul);
            if (IsSame(_now, stood))
            {
                _now = stood;
                Quiet();
                Say.Add(PoolCodes.NothingToChange);
                return true;
            }
        }
        if (gains && !act.IsAgreed)
        {
            _now = stood;
            Quiet();
            Say.Add(PoolCodes.NeedsYes);
            return true;
        }
        if (act.Fix == PoolFix.PlayAgain)
        {
            _now = _before;
            _canFix = false;
            Quiet();
            Rack = PoolRackWish.BallsBack;
        }
        Say.Clear();
        Say.Add(PoolCodes.Corrected);
        return true;
    }

    /// <summary>What the two have agreed on wins over what the computer has seen. A cue ball that is gone stays gone.</summary>
    private uint Ruled(uint fouls)
    {
        if (_ruling == Ruling.Good)
        {
            return fouls & (Bit(PoolCodes.Scratch) | Bit(PoolCodes.CueBallOff));
        }
        return _ruling == Ruling.Foul && fouls == 0 ? Bit(PoolCodes.AgreedFoul) : fouls;
    }

    // ---------- What the games use ----------

    private static uint Bit(byte code) => 1u << code;

    private void SayFouls(uint fouls)
    {
        for (byte code = PoolCodes.Scratch; code <= PoolCodes.LastFoul; code++)
        {
            if ((fouls & Bit(code)) != 0)
            {
                Say.Add(code);
            }
        }
    }

    /// <summary>The fouls that all pool games know, one bit for the number of each.</summary>
    /// <param name="on">What may be hit first.</param>
    /// <param name="needsRail">After the hit a ball has to come to a cushion or fall.</param>
    private uint Fouls(in PoolFacts f, uint on, bool needsRail, bool needsBall)
    {
        uint fouls = 0;
        if (f.IsCueBallPotted)
        {
            fouls |= Bit(PoolCodes.Scratch);
        }
        if (f.IsCueBallOff)
        {
            fouls |= Bit(PoolCodes.CueBallOff);
        }
        if (needsBall)
        {
            // Two balls in the same moment: in doubt the right one was first.
            fouls |= f.First == 0 ? Bit(PoolCodes.NothingHit) : (f.First & on) == 0 ? Bit(PoolCodes.WrongBall)
                : needsRail && !f.HasRailAfter ? Bit(PoolCodes.NoRail) : 0;
        }
        if (f.Off != 0)
        {
            fouls |= Bit(PoolCodes.BallOff);
        }
        if (f.IsBehindLine && _now.Hand == CueBallHand.Line)
        {
            fouls |= Bit(PoolCodes.BehindLine); // Only when he had the ball in his hand there.
        }
        return fouls | HandFouls(in f);
    }

    /// <summary>What a hand or a cue has done wrong. The first three only when both have asked for the real rule.</summary>
    private uint HandFouls(in PoolFacts f)
    {
        uint fouls = f.IsLate ? Bit(PoolCodes.Late) : 0;
        if (Rules.IsStrict)
        {
            fouls |= (f.IsDouble ? Bit(PoolCodes.DoubleHit) : 0) | (f.IsPush ? Bit(PoolCodes.Push) : 0) | (f.Touched != 0 ? Bit(PoolCodes.Touched) : 0);
        }
        return fouls;
    }

    /// <summary>It was said, or it was so plain that nobody had to say it.</summary>
    private bool IsCalled(in PoolFacts f, int ball)
    {
        if (Rules.Calls == CallRule.Off || _ruling == Ruling.Good)
        {
            return true;
        }
        bool hasPocket = f.CalledPocket < 6;
        if (hasPocket || f.CalledBall != 0)
        {
            return (f.CalledBall == 0 || f.CalledBall == ball) && (!hasPocket || f.PocketOf(ball) == f.CalledPocket);
        }
        return Has(f.Plain, ball);
    }

    /// <summary>Those of the potted balls that count.</summary>
    private uint Called(in PoolFacts f, uint from)
    {
        uint called = 0;
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            called |= Has(f.Potted & from, ball) && IsCalled(in f, ball) ? PoolBalls.Bit(ball) : 0;
        }
        return called;
    }

    private void Go(Side who, CueBallHand hand = CueBallHand.No, PoolChoice choices = PoolChoice.None)
    {
        _now.Turn = who;
        _now.Hand = hand;
        _now.Choices = choices;
        _now.Phase = choices != PoolChoice.None ? PoolPhase.Choice : PoolPhase.Shot;
    }

    private void Put(int ball, PoolSpot spot) => Spots.Add(new PoolSpotting { Ball = (byte)ball, Spot = spot });

    private void WinRack(Side who, byte code = 0)
    {
        if (code != 0)
        {
            Say.Add(code);
        }
        Say.Add(PoolCodes.RackWon);
        _now.Winner = who;
        _now.Choices = PoolChoice.None;
        _now.Hand = CueBallHand.No;
        _now.MayPush = _now.IsFree = false;
        _now.Racks[who]++;
        _now.Phase = PoolPhase.Over;
        if (_now.Racks[who] >= Rules.Race(who))
        {
            _now.Phase = PoolPhase.Match;
            Say.Add(PoolCodes.MatchWon);
        }
    }

    private uint FullRack() => Rules.Game switch
    {
        PoolGame.NineBall => 0x3FE,
        PoolGame.TenBall => 0x7FE,
        PoolGame.Snooker => ((2u << Reds) - 2) | PoolBalls.Colours,
        _ => PoolBalls.Reds,
    };

    private int Reds => Rules.Reds is 6 or 10 ? Rules.Reds : 15;

    private void NewRack(Side breaker)
    {
        PoolGame game = Rules.Game;
        _now = new Stand
        {
            Phase = PoolPhase.Break, Turn = breaker, Breaker = breaker, Hand = CueBallHand.Line, Left = FullRack(),
            On = game == PoolGame.Snooker ? OnRed : (byte)0, Racks = _now.Racks, Hinted = _now.Hinted,
            Points = game is PoolGame.Snooker or PoolGame.Straight ? new Pair(Rules.StartA, Rules.StartB) : default,
            Lives = game == PoolGame.Killer ? new Pair(Lives(Rules.LivesA), Lives(Rules.LivesB)) : default,
            Times = new Pair(-1, -1),
        };
        _canFix = false;
        Rack = PoolRackWish.Full;
    }

    private static int Lives(int wanted) => wanted < 1 ? 1 : wanted > MostLives ? MostLives : wanted;

    /// <summary>What may be hit first now: for the board, "Line up", the lines on the cloth and the sight.</summary>
    private uint BallsOn()
    {
        uint left = _now.Left;
        switch (Rules.Game)
        {
            case PoolGame.NineBall:
            case PoolGame.TenBall:
                return PoolBalls.Bit(PoolBalls.Lowest(left));
            case PoolGame.Snooker:
                return _now.IsFree ? left : left & LegalAtSnooker(_now.On);
            case PoolGame.EightBall:
            case PoolGame.Blackball:
                if (_now.Phase == PoolPhase.Break || _now.IsFree)
                {
                    return left;
                }
                uint mine = GroupOf(_now.Turn);
                if (mine != 0)
                {
                    return (mine & left) != 0 ? mine & left : PoolBalls.Bit(PoolBalls.Eight);
                }
                return Rules.Game == PoolGame.EightBall && IsGroupGone(left) ? left : left & ~PoolBalls.Bit(PoolBalls.Eight);
            default:
                return left;
        }
    }

    /// <summary>The seven balls of a player. 0 while the table is open.</summary>
    private uint GroupOf(Side side) => _now.Group == BallGroup.None ? 0
        : (_now.Group == BallGroup.Low) == (side == Side.A) ? PoolBalls.Low : PoolBalls.High;

    private static bool IsGroupGone(uint left) => (left & PoolBalls.Low) == 0 || (left & PoolBalls.High) == 0;
}
