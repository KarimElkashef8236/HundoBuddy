using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>Killer and Speed pool.</summary>
internal sealed partial class PoolReferee
{
    /// <summary>Tenths of a second that a foul costs at Speed pool: ten seconds, as in the real competitions.</summary>
    private static int _speedFoul = 100;

    /// <summary>In turns, one shot each. Whoever pots nothing loses a life.</summary>
    private void Killer(in PoolFacts f)
    {
        Side me = _now.Turn, you = Other(me);
        bool isBreak = _now.Phase == PoolPhase.Break, isWaved = _ruling == Ruling.Good;
        _now.Left &= ~(f.Potted | f.Off);
        uint fouls = Ruled(Fouls(in f, uint.MaxValue, needsRail: false, needsBall: !isBreak));
        SayFouls(fouls);
        bool isWeak = isBreak && fouls == 0 && f.Potted == 0 && PoolBalls.Count(f.Driven) < 4 && !isWaved, isFoul = fouls != 0 || isWeak;
        if (isWeak)
        {
            Say.Add(PoolCodes.WeakBreak);
        }
        if (isBreak && !isFoul && f.Potted == 0)
        {
            Say.Add(PoolCodes.Missed); // A good break without a ball: he may try once more and loses nothing.
            Go(me);
            return;
        }
        if (!isFoul && (f.Potted != 0 || isWaved))
        {
            Say.Add(PoolCodes.Potted);
            if (Rules.HasExtraLife && Has(f.Potted, PoolBalls.Eight))
            {
                _now.Lives[me] = Math.Min(MostLives, _now.Lives[me] + 1);
                Say.Add(PoolCodes.LifeWon);
            }
        }
        else
        {
            if (!isFoul)
            {
                Say.Add(PoolCodes.Missed);
            }
            Say.Add(PoolCodes.LifeLost);
            _now.Lives[me]--;
            if (_now.Lives[me] <= 0)
            {
                WinRack(you);
                return;
            }
        }
        if (_now.Left == 0)
        {
            Say.Add(PoolCodes.FifteenBalls);
            NewBalls(you);
            return;
        }
        Go(you, IsCueBallGone(in f) ? CueBallHand.Line : CueBallHand.No);
    }

    /// <summary>Each clears the table once, any ball in any order. The clock runs from the break to the last ball.</summary>
    private void Speed(in PoolFacts f)
    {
        Side me = _now.Turn, you = Other(me);
        _now.Left &= ~f.Potted;
        for (int ball = 1; ball <= 15; ball++)
        {
            if (Has(f.Off, ball))
            {
                Put(ball, PoolSpot.Foot);
            }
        }
        uint fouls = Ruled(Fouls(in f, uint.MaxValue, needsRail: false, needsBall: false));
        SayFouls(fouls);
        if (fouls != 0)
        {
            _now.Penalties[me] = Math.Min(MostTime - ushort.MaxValue, _now.Penalties[me] + _speedFoul);
        }
        if (_now.Left != 0)
        {
            if (fouls == 0)
            {
                Say.Add(f.Potted != 0 ? PoolCodes.Potted : PoolCodes.Missed);
            }
            Go(me, IsCueBallGone(in f) ? CueBallHand.Anywhere : CueBallHand.No);
            return;
        }
        _now.Times[me] = Math.Min(MostTime, f.Clock + _now.Penalties[me]);
        Say.Add(PoolCodes.TimeSet);
        if (_now.Times[you] < 0)
        {
            NewBalls(you);
        }
        else if (_now.Times.A != _now.Times.B)
        {
            WinRack(_now.Times.A < _now.Times.B ? Side.A : Side.B);
        }
        else
        {
            Say.Add(PoolCodes.Draw); // To the tenth of a second. The next rack decides.
            _now.Hand = CueBallHand.No;
            _now.Phase = PoolPhase.Over;
        }
    }

    /// <summary>The table is empty and the match goes on: a full rack, broken by the other one.</summary>
    private void NewBalls(Side breaker)
    {
        _now.Left = FullRack();
        Rack = PoolRackWish.Full;
        Go(breaker, CueBallHand.Line);
        _now.Phase = PoolPhase.Break;
    }
}
