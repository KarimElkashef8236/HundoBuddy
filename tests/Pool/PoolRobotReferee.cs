using System;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// A small referee for the tests of the computer player only: enough of the rules to play racks and frames to their end.
/// The real one is another part with its own tests. This one looks at the contacts of the real shot by itself, so it would
/// notice when the computer player thinks wrongly of a rule.
/// </summary>
internal sealed class PoolRobotReferee : PoolJudge
{
    private const uint Eight = 1u << 8, AllPool = PoolBalls.Low | PoolBalls.High, AllReds = PoolBalls.Reds;

    private PoolSituation _now;
    private uint _on; // Snooker: reds, all colours, or one of them.

    /// <summary>The same, for whoever changes something about a situation.</summary>
    public uint On => _on;

    public PoolRobotReferee(in PoolRules rules, Side first) : base(rules) => NewRack(first);

    public override PoolSituation Now => _now;

    public int Shots, Fouls;
    public bool WasFoul;
    public string Why = "";

    /// <summary>Begins somewhere in the middle of a rack.</summary>
    /// <param name="on">Snooker only: the reds, all colours or one of them.</param>
    public void Place(in PoolSituation now, uint on)
    {
        _now = now;
        _on = on;
        SetOn();
    }

    public void NewRack(Side breaker)
    {
        PoolRules r = Rules;
        uint left = r.Game switch
        {
            PoolGame.NineBall => 0x3FE, PoolGame.TenBall => 0x7FE, PoolGame.Snooker => ((1u << (r.Reds + 1)) - 2) | PoolBalls.Colours,
            _ => 0xFFFE,
        };
        _now = new PoolSituation
        {
            Game = r.Game, Phase = PoolPhase.Break, Turn = breaker, Breaker = breaker, Hand = CueBallHand.Line, Left = left, TimeA = -1,
            TimeB = -1,
            PointsA = r.StartA, PointsB = r.StartB, LivesA = r.LivesA, LivesB = r.LivesB, RacksA = _now.RacksA, RacksB = _now.RacksB,
        };
        _on = AllReds;
        Rack = PoolRackWish.Full;
        SetOn();
    }

    private static Side Other(Side side) => side == Side.A ? Side.B : Side.A;

    private void SetOn()
    {
        uint left = _now.Left;
        uint own = _now.GroupOf(_now.Turn) switch { BallGroup.Low => PoolBalls.Low, BallGroup.High => PoolBalls.High, _ => 0u };
        _now.On = Rules.Game switch
        {
            PoolGame.NineBall or PoolGame.TenBall => left & (uint)-(int)left,
            PoolGame.Snooker => _now.IsFree ? left : left & _on,
            PoolGame.EightBall or PoolGame.Blackball => _now.Phase == PoolPhase.Break || _now.IsFree ? left
                : own != 0 ? (left & own) != 0 ? left & own : Eight
                : (left & PoolBalls.Low) == 0 || (left & PoolBalls.High) == 0 ? left : left & ~Eight,
            _ => left,
        };
    }

    private void Go(Side who, CueBallHand hand, PoolChoice choices = PoolChoice.None)
    {
        _now.Turn = who;
        _now.Hand = hand;
        _now.Choices = choices;
        _now.Phase = choices != PoolChoice.None ? PoolPhase.Choice : PoolPhase.Shot;
    }

    private void Win(Side who)
    {
        _now.Winner = who;
        _now.Phase = PoolPhase.Over;
        _now.RacksA += who == Side.A ? 1 : 0;
        _now.RacksB += who == Side.B ? 1 : 0;
    }

    public override void Step(in PoolAct act)
    {
        Spots.Clear();
        Rack = PoolRackWish.None;
        WasFoul = false;
        Why = "";
        if (act.Kind == PoolActKind.Choose)
        {
            Side me = _now.Turn;
            if (act.Choice == PoolChoice.RackForMe || act.Choice == PoolChoice.RackForYou)
            {
                NewRack(act.Choice == PoolChoice.RackForMe ? me : Other(me));
            }
            else if (act.Choice == PoolChoice.Again)
            {
                _now.IsFree = false;
                Go(Other(me), _now.Hand);
            }
            SetOn();
            return;
        }
        Shots++;
        PoolFacts f = act.Facts;
        switch (Rules.Game)
        {
            case PoolGame.EightBall: EightBall(f); break;
            case PoolGame.Blackball: Black(f); break;
            case PoolGame.NineBall:
            case PoolGame.TenBall: Rotation(f); break;
            case PoolGame.Snooker: Snooker(f); break;
            case PoolGame.Straight: Straight(f); break;
            case PoolGame.Killer: Killer(f); break;
            default: Speed(f); break;
        }
        Fouls += WasFoul ? 1 : 0;
        if (_now.Phase != PoolPhase.Over)
        {
            SetOn();
        }
    }

    private bool Foul(bool isIt, string why)
    {
        WasFoul |= isIt;
        Why += isIt ? why + " " : "";
        return isIt;
    }

    private void Usual(in PoolFacts f, uint on, bool needsRail, bool needsBall = true)
    {
        Foul(f.IsCueBallPotted, "scratch");
        Foul(f.IsCueBallOff, "cue-off");
        if (needsBall && !Foul(f.First == 0, "nothing-hit") && !Foul((f.First & on) == 0, "wrong-ball"))
        {
            Foul(needsRail && !f.HasRailAfter, "no-rail");
        }
        Foul(f.Off != 0, "ball-off");
        Foul(f.IsDouble && Rules.IsStrict, "double");
        Foul(f.IsBehindLine && _now.Hand == CueBallHand.Line, "behind-line");
    }

    private uint Called(in PoolFacts f)
    {
        uint good = 0;
        for (int ball = 1; ball < 16; ball++)
        {
            good |= PoolBalls.Has(f.Potted, ball) && !f.IsSafety && (f.CalledPocket > 5 ? PoolBalls.Has(f.Plain, ball)
                : f.PocketOf(ball) == f.CalledPocket)
                ? PoolBalls.Bit(ball) : 0;
        }
        return good;
    }

    private void EightBall(in PoolFacts f)
    {
        Side me = _now.Turn, you = Other(me);
        uint before = _now.Left, on = _now.On, gone = f.Potted | f.Off;
        _now.Left &= ~gone;
        bool isCueGone = f.IsCueBallPotted || f.IsCueBallOff;
        if (_now.Phase == PoolPhase.Break)
        {
            Usual(f, 0, false, false);
            bool isStrong = f.Potted != 0 || PoolBalls.Count(f.Driven) >= 4;
            if ((gone & Eight) != 0)
            {
                Back(8);
            }
            if (!isStrong)
            {
                Why += "weak ";
                Go(you, isCueGone ? CueBallHand.Line : WasFoul ? CueBallHand.Optional : CueBallHand.No,
                    PoolChoice.Play | PoolChoice.RackForMe | PoolChoice.RackForYou);
                return;
            }
            Go(f.Potted != 0 && !WasFoul ? me : you, isCueGone ? CueBallHand.Line : WasFoul ? CueBallHand.Optional : CueBallHand.No);
            return;
        }
        Usual(f, on, true);
        if ((gone & Eight) != 0)
        {
            bool isOn = on == Eight || (f.First == Eight && (on & Eight) != 0);
            Why += "eight ";
            Win(!WasFoul && isOn && (Called(f) & Eight) != 0 ? me : you);
            return;
        }
        if (WasFoul)
        {
            Go(you, Rules.IsLineAfterFoul ? CueBallHand.Line : CueBallHand.Anywhere);
            return;
        }
        uint own = _now.GroupOf(me) switch { BallGroup.Low => PoolBalls.Low, BallGroup.High => PoolBalls.High, _ => AllPool };
        uint good = Called(f) & own;
        Group(good, me);
        Go(good != 0 ? me : you, CueBallHand.No);
    }

    private void Group(uint good, Side me)
    {
        if (_now.Group == BallGroup.None && good != 0)
        {
            bool isLow = (good & PoolBalls.Low) != 0;
            _now.Group = isLow == (me == Side.A) ? BallGroup.Low : BallGroup.High;
        }
    }

    private void Back(int ball)
    {
        _now.Left |= PoolBalls.Bit(ball);
        Spots.Add(new PoolSpotting { Ball = (byte)ball, Spot = PoolSpot.Foot });
    }

    private void Black(PoolFacts f)
    {
        Side me = _now.Turn, you = Other(me);
        uint on = _now.On, touching = f.TouchingBefore & on;
        bool isBreak = _now.Phase == PoolPhase.Break, isFree = _now.IsFree;
        if (touching != 0 && !isBreak)
        {
            f.First = touching & (uint)-(int)touching; // Playing away from it counts as having hit it.
            f.HasRailAfter |= f.HasAnyRail;
        }
        f.IsBehindLine = false;
        _now.Left &= ~f.Potted;
        if (isBreak && (f.Potted & Eight) != 0)
        {
            NewRack(me);
            return;
        }
        Usual(f, on, !isBreak);
        Foul(isBreak && f.Potted == 0 && PoolBalls.Count(f.Over) < 2, "weak");
        Foul(f.Moved != 0, "moved");
        uint own = _now.GroupOf(me) switch { BallGroup.Low => PoolBalls.Low, BallGroup.High => PoolBalls.High, _ => 0u };
        Foul(own != 0 && !isFree && (f.Potted & AllPool & ~own) != 0 && (f.Potted & (own | (on == Eight ? Eight : 0))) == 0, "their-ball");
        for (int ball = 1; ball < 16; ball++)
        {
            if (PoolBalls.Has(f.Off, ball))
            {
                Back(ball);
            }
        }
        _now.IsFree = false;
        if ((f.Potted & Eight) != 0)
        {
            Win(!WasFoul && own != 0 && (_now.Left & own) == 0 ? me : you);
            return;
        }
        if (WasFoul)
        {
            _now.IsFree = true;
            Go(you, f.IsCueBallPotted || f.IsCueBallOff ? CueBallHand.Line : CueBallHand.Optional);
            return;
        }
        if (!isBreak && !isFree && ((f.Potted & PoolBalls.Low) == 0 || (f.Potted & PoolBalls.High) == 0))
        {
            Group(f.Potted, me);
        }
        Go(f.Potted != 0 ? me : you, CueBallHand.No);
    }

    private void Rotation(in PoolFacts f)
    {
        Side me = _now.Turn, you = Other(me);
        bool isBreak = _now.Phase == PoolPhase.Break, isTen = Rules.Game == PoolGame.TenBall;
        int money = isTen ? 10 : 9;
        uint on = _now.On, before = _now.Left;
        _now.Left &= ~(f.Potted | f.Off);
        Usual(f, on, !isBreak);
        Foul(isBreak && f.First != 0 && f.Potted == 0 && PoolBalls.Count(f.Driven) < 4, "weak");
        bool isMoneyGone = PoolBalls.Has(f.Potted | f.Off, money);
        if (WasFoul)
        {
            if (isMoneyGone)
            {
                Back(money);
            }
            int fouls = me == Side.A ? ++_now.FoulsA : ++_now.FoulsB;
            if (fouls >= 3)
            {
                Why += "three-fouls ";
                Win(you);
                return;
            }
            Go(you, CueBallHand.Anywhere);
            return;
        }
        (_now.FoulsA, _now.FoulsB) = me == Side.A ? (0, _now.FoulsB) : (_now.FoulsA, 0);
        if (isTen)
        {
            uint good = isBreak ? f.Potted : Called(f);
            if (!isBreak && PoolBalls.Has(good, 10) && before == 1u << 10)
            {
                Win(me);
                return;
            }
            if (isMoneyGone)
            {
                Back(10);
            }
            Go(good != 0 ? me : you, CueBallHand.No, good == 0 && f.Potted != 0 ? PoolChoice.Play | PoolChoice.Again : PoolChoice.None);
            return;
        }
        if (isMoneyGone)
        {
            Win(me);
            return;
        }
        Go(f.Potted != 0 ? me : you, CueBallHand.No);
        _now.MayPushOut = isBreak;
    }

    private void Straight(in PoolFacts f)
    {
        Side me = _now.Turn, you = Other(me);
        bool isBreak = _now.Phase == PoolPhase.Break;
        uint good = Called(f), gone = f.Potted | f.Off;
        Usual(f, _now.On, !isBreak);
        bool isWeak = isBreak && good == 0 && (f.CueRailsAfter == 0 || PoolBalls.Count(f.Driven) < 2);
        if (WasFoul || isWeak || good == 0)
        {
            for (int ball = 1; ball < 16; ball++)
            {
                if (PoolBalls.Has(gone, ball))
                {
                    Back(ball);
                }
            }
            Why += isWeak ? "weak " : "";
            Points(me, isWeak ? -2 : WasFoul ? -1 : 0);
            WasFoul |= isWeak;
            _now.Run = 0;
            Go(you, f.IsCueBallPotted || f.IsCueBallOff ? CueBallHand.Line : CueBallHand.No);
            return;
        }
        _now.Left &= ~f.Potted;
        Points(me, PoolBalls.Count(f.Potted));
        _now.Run += PoolBalls.Count(f.Potted);
        if ((me == Side.A ? _now.PointsA - Rules.TargetA : _now.PointsB - Rules.TargetB) >= 0)
        {
            Win(me);
            return;
        }
        Go(me, CueBallHand.No);
        if (PoolBalls.Count(_now.Left) <= 1)
        {
            _now.Left = AllPool | Eight;
            Rack = PoolRackWish.Fourteen;
        }
    }

    private void Points(Side who, int points)
    {
        _now.PointsA += who == Side.A ? points : 0;
        _now.PointsB += who == Side.B ? points : 0;
    }

    private void Killer(in PoolFacts f)
    {
        Side me = _now.Turn, you = Other(me);
        bool isBreak = _now.Phase == PoolPhase.Break;
        _now.Left &= ~(f.Potted | f.Off);
        Usual(f, _now.On, false, !isBreak);
        Foul(isBreak && f.Potted == 0 && PoolBalls.Count(f.Driven) < 4, "weak");
        if (isBreak && !WasFoul && f.Potted == 0)
        {
            Go(me, CueBallHand.No);
            return;
        }
        int lives = WasFoul || f.Potted == 0 ? -1 : (f.Potted & Eight) != 0 && Rules.HasExtraLife ? 1 : 0;
        _now.LivesA += me == Side.A ? lives : 0;
        _now.LivesB += me == Side.B ? lives : 0;
        if ((me == Side.A ? _now.LivesA : _now.LivesB) <= 0)
        {
            Win(you);
            return;
        }
        Go(you, f.IsCueBallPotted || f.IsCueBallOff ? CueBallHand.Line : CueBallHand.No);
        if (_now.Left == 0)
        {
            _now.Left = AllPool | Eight;
            Rack = PoolRackWish.Full;
            Go(you, CueBallHand.Line);
            _now.Phase = PoolPhase.Break;
        }
    }

    private void Speed(in PoolFacts f)
    {
        Usual(f, _now.On, false, false);
        _now.Left &= ~f.Potted;
        for (int ball = 1; ball < 16; ball++)
        {
            if (PoolBalls.Has(f.Off, ball))
            {
                Back(ball);
            }
        }
        if (_now.Left == 0)
        {
            Win(_now.Turn);
            return;
        }
        Go(_now.Turn, f.IsCueBallPotted || f.IsCueBallOff ? CueBallHand.Anywhere : CueBallHand.No);
    }

    // ---------- Snooker, without the balls that are put back after a miss ----------

    private void Snooker(in PoolFacts f)
    {
        Side me = _now.Turn, you = Other(me);
        uint before = _now.Left, on = before & _on;
        bool isColour = _on == PoolBalls.Colours, isFree = _now.IsFree;
        uint named = PoolBalls.Has(before & PoolBalls.Colours, f.CalledBall) ? PoolBalls.Bit(f.CalledBall) : 0;
        uint touching = f.TouchingBefore & before, seen = f.First & PoolBalls.Colours, held = touching & PoolBalls.Colours;
        uint legal = !isColour ? on : named != 0 ? named : seen != 0 ? seen : held & (uint)-(int)held, free = 0;
        if (isFree && !isColour)
        {
            uint guess = named != 0 ? named : f.First & ~legal;
            free = guess & PoolBalls.Colours & ~legal;
        }
        uint firstOk = free != 0 ? free : legal, first = f.First, pushed = touching & (legal | free);
        if (pushed != 0 && (first & firstOk) == 0)
        {
            first = pushed & (uint)-(int)pushed; // Playing away from a touching ball counts as having hit it.
            firstOk |= first;
        }
        int worth = isColour ? legal != 0 ? PoolBalls.Worth(PoolBalls.Lowest(legal)) : 7 : PoolBalls.Worth(PoolBalls.Lowest(on));
        int price = Math.Max(4, worth);
        if (!Foul(first == 0, "nothing-hit") && Foul((first & firstOk) == 0, "wrong-ball"))
        {
            price = Math.Max(price, PoolBalls.Worth(PoolBalls.Lowest(first)));
        }
        legal |= free;
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            bool isWrong = PoolBalls.Has((f.Potted & ~legal) | f.Off | f.Moved, ball);
            price = isWrong ? Math.Max(price, PoolBalls.Worth(ball)) : price;
            Foul(isWrong, PoolBalls.Has(f.Off, ball) ? "ball-off" : PoolBalls.Has(f.Moved, ball) ? "moved" : "wrong-pot");
        }
        Foul(f.IsCueBallPotted, "scratch");
        Foul(f.IsCueBallOff, "cue-off");
        bool isLastBlack = before == PoolBalls.Bit(PoolBalls.Black);
        uint gone = f.Potted | f.Off, scored = WasFoul ? 0 : f.Potted;
        bool staysDown = !isColour && (_on & AllReds) == 0 && scored == on;
        _now.IsFree = false;
        _now.Left &= ~gone;
        if (!staysDown)
        {
            for (int ball = PoolBalls.Black; ball >= PoolBalls.FirstColour; ball--)
            {
                if (PoolBalls.Has(gone, ball))
                {
                    _now.Left |= PoolBalls.Bit(ball);
                    Spots.Add(new PoolSpotting { Ball = (byte)ball,
                        Spot = (PoolSpot)((int)PoolSpot.Yellow + ball - PoolBalls.FirstColour) });
                }
            }
        }
        if (WasFoul)
        {
            Points(you, price);
        }
        else if (scored != 0)
        {
            int points = (on & AllReds) != 0 ? PoolBalls.Count(scored) : worth;
            Points(me, points);
            _now.Run += points;
        }
        bool isMine = scored != 0, wasRed = (on & AllReds) != 0;
        _now.Run = isMine ? _now.Run : 0;
        uint reds = _now.Left & AllReds, colours = _now.Left & PoolBalls.Colours;
        _on = isMine && wasRed ? PoolBalls.Colours : reds != 0 ? AllReds : colours & (uint)-(int)colours;
        if (_now.Left == 0 || (isLastBlack && WasFoul))
        {
            // Level: the coin would decide. Here the one who has struck last loses.
            Win(_now.PointsA > _now.PointsB ? Side.A : _now.PointsB > _now.PointsA ? Side.B : you);
            return;
        }
        CueBallHand hand = f.IsCueBallPotted || f.IsCueBallOff ? CueBallHand.Line : CueBallHand.No;
        Go(isMine ? me : you, hand, WasFoul ? PoolChoice.Play | PoolChoice.Again : PoolChoice.None);
        _now.IsFree = WasFoul && f.SightAfter < 3;
    }

    // ---------- Not needed here ----------

    public override void CopyFrom(PoolJudge other) => throw new NotSupportedException();

    public override int Check() => 0;

    public override void Write(BitBook to) => throw new NotSupportedException();

    public override bool TryRead(BitBook from) => throw new NotSupportedException();
}
