using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>8-ball, blackball, 9-ball, 10-ball and straight pool.</summary>
internal sealed partial class PoolReferee
{
    // ---------- 8-ball ----------

    private void EightBall(in PoolFacts f)
    {
        const uint Eight = 1u << PoolBalls.Eight;
        Side me = _now.Turn, you = Other(me);
        uint before = _now.Left, gone = f.Potted | f.Off;
        _now.Left = before & ~gone;
        if (_now.Phase == PoolPhase.Break)
        {
            EightBreak(in f, me, you);
            return;
        }
        uint mine = GroupOf(me), on;
        bool isOnEight;
        if (mine != 0)
        {
            isOnEight = (mine & before) == 0;
            on = isOnEight ? Eight : mine & before;
        }
        else
        {
            // One group can be gone while the table is open. Then the shooter may claim it and play the 8.
            bool isGone = IsGroupGone(before);
            on = isGone ? before : before & ~Eight;
            isOnEight = isGone && f.First == Eight;
        }
        uint fouls = Ruled(Fouls(in f, on, needsRail: true, needsBall: true));
        SayFouls(fouls);
        if ((f.Off & Eight) != 0)
        {
            WinRack(you, PoolCodes.EightOff);
            return;
        }
        if ((f.Potted & Eight) != 0)
        {
            byte wrong = fouls != 0 ? PoolCodes.EightWithFoul : !isOnEight ? PoolCodes.EightEarly
                : f.IsSafety || !IsCalled(in f, PoolBalls.Eight) ? PoolCodes.EightWrongPocket : (byte)0;
            WinRack(wrong != 0 ? you : me, wrong);
            return;
        }
        if (fouls != 0)
        {
            Go(you, Rules.IsLineAfterFoul ? CueBallHand.Line : CueBallHand.Anywhere);
            return;
        }
        if (f.IsSafety)
        {
            Say.Add(PoolCodes.Safety);
            Go(you);
            return;
        }
        uint allowed = mine != 0 ? mine : PoolBalls.Low | PoolBalls.High, good = Called(in f, allowed);
        if (good == 0)
        {
            Say.Add(f.Potted == 0 ? PoolCodes.Missed : (f.Potted & allowed) != 0 ? PoolCodes.NotCalled : PoolCodes.TheirPot);
            Go(you);
            return;
        }
        Say.Add(PoolCodes.Potted);
        if (mine == 0)
        {
            // One of each has fallen, which only happens when nothing has to be called: the ball that was hit first decides.
            uint kinds = IsGroupGone(good) ? good : f.First;
            mine = Take(me, (kinds & PoolBalls.Low) != 0 ? BallGroup.Low : BallGroup.High);
        }
        SayLast(mine);
        Go(me);
    }

    private void EightBreak(in PoolFacts f, Side me, Side you)
    {
        uint fouls = Ruled(Fouls(in f, uint.MaxValue, needsRail: false, needsBall: false));
        bool isStrong = f.Potted != 0 || PoolBalls.Count(f.Driven) >= 4;
        if (Has(f.Potted | f.Off, PoolBalls.Eight))
        {
            _now.Left |= PoolBalls.Bit(PoolBalls.Eight);
            Put(PoolBalls.Eight, PoolSpot.Foot);
        }
        SayFouls(fouls);
        if (Has(f.Potted, PoolBalls.Eight))
        {
            Say.Add(PoolCodes.EightOnBreak);
            Go(fouls != 0 ? you : me, fouls != 0 ? CueBallHand.Line : CueBallHand.No, PoolChoice.Play | PoolChoice.RackForMe);
            return;
        }
        CueBallHand hand = IsCueBallGone(in f) ? CueBallHand.Line : fouls != 0 ? CueBallHand.Optional : CueBallHand.No;
        if (!isStrong)
        {
            Say.Add(PoolCodes.WeakBreak);
            Go(you, hand, PoolChoice.Play | PoolChoice.RackForMe | PoolChoice.RackForYou);
            return;
        }
        if (fouls != 0)
        {
            Go(you, hand);
            return;
        }
        Say.Add(f.Potted != 0 ? PoolCodes.Potted : PoolCodes.Missed);
        Go(f.Potted != 0 ? me : you);
    }

    private static bool IsCueBallGone(in PoolFacts f) => f.IsCueBallPotted || f.IsCueBallOff;

    /// <summary>The table isn't open any more.</summary>
    private uint Take(Side who, BallGroup group)
    {
        _now.Group = who == Side.A ? group : group == BallGroup.Low ? BallGroup.High : BallGroup.Low;
        Say.Add(group == BallGroup.Low ? PoolCodes.Solids : PoolCodes.Stripes);
        return GroupOf(who);
    }

    private void SayLast(uint mine)
    {
        if (mine != 0 && (mine & _now.Left) == 0)
        {
            Say.Add(PoolCodes.OnLastBall);
        }
    }

    // ---------- Blackball ----------

    private void Blackball(in PoolFacts shot)
    {
        const uint Black = 1u << PoolBalls.Eight;
        PoolFacts f = shot;
        Side me = _now.Turn, you = Other(me);
        uint before = _now.Left, mine = GroupOf(me);
        bool isBreak = _now.Phase == PoolPhase.Break, isFree = _now.IsFree;
        _now.Left = before & ~(f.Potted | f.Off);
        if (isBreak && (f.Potted & Black) != 0)
        {
            NewRack(me);
            Say.Add(PoolCodes.BlackOnBreak);
            return;
        }
        uint on = isBreak ? before : mine == 0 ? before & ~Black : (mine & before) != 0 ? mine & before : Black;
        uint may = isFree ? before : on, touching = f.TouchingBefore & may;
        if (touching != 0 && !isBreak)
        {
            f.First = PoolBalls.Bit(PoolBalls.Lowest(touching)); // Playing away from it counts as having hit it.
            f.HasRailAfter |= f.HasAnyRail;
        }
        f.IsBehindLine = false; // The cue ball needn't leave baulk here.
        uint fouls = Fouls(in f, may, needsRail: f.SightBefore > 0, needsBall: !isBreak);
        fouls |= (f.Jumped != 0 ? Bit(PoolCodes.Jumped) : 0) | (f.Moved != 0 ? Bit(PoolCodes.Moved) : 0);
        // Also on a free shot: that only lifts "wrong ball first".
        uint theirs = mine == 0 ? 0 : (PoolBalls.Low | PoolBalls.High) & ~mine, own = on == Black ? mine | Black : mine;
        if ((f.Potted & theirs) != 0 && (f.Potted & own) == 0)
        {
            fouls |= Bit(PoolCodes.TheirBall);
        }
        bool isWeak = isBreak && f.Potted == 0 && PoolBalls.Count(f.Over) < 2 && _ruling != Ruling.Good;
        fouls = Ruled(fouls);
        SayFouls(isWeak ? fouls & ~Bit(PoolCodes.AgreedFoul) : fouls);
        if (isWeak)
        {
            Say.Add(PoolCodes.WeakBreak);
        }
        bool isFoul = fouls != 0 || isWeak;
        _now.IsFree = false;
        BackInOrder(f.Off, GroupOf(isFoul || f.Potted == 0 ? you : me));
        if ((f.Potted & Black) != 0)
        {
            byte wrong = isFoul ? PoolCodes.BlackWithFoul : mine == 0 || (mine & _now.Left) != 0 ? PoolCodes.BlackEarly : (byte)0;
            WinRack(wrong != 0 ? you : me, wrong);
            return;
        }
        if (isFoul)
        {
            _now.IsFree = true;
            Say.Add(PoolCodes.FreeShot);
            Go(you, IsCueBallGone(in f) ? CueBallHand.Line : CueBallHand.Optional);
            return;
        }
        if (f.Potted == 0)
        {
            Say.Add(PoolCodes.Missed);
            Go(you);
            return;
        }
        Say.Add(PoolCodes.Potted);
        if (mine == 0 && !isBreak && !isFree && IsGroupGone(f.Potted)) // Balls of one group only.
        {
            mine = Take(me, (f.Potted & PoolBalls.Low) != 0 ? BallGroup.Low : BallGroup.High);
        }
        SayLast(mine);
        Go(me);
    }

    /// <summary>Balls that left the table come back: the black first, then those of whoever is next, then the others.</summary>
    private void BackInOrder(uint balls, uint next)
    {
        _now.Left |= balls;
        next = next != 0 ? next : PoolBalls.Low;
        for (int turn = 0; turn < 3; turn++)
        {
            uint now = balls & (turn == 0 ? 1u << PoolBalls.Eight : turn == 1 ? next : (PoolBalls.Low | PoolBalls.High) & ~next);
            for (int ball = 1; now != 0 && ball <= 15; ball++)
            {
                if (Has(now, ball))
                {
                    Put(ball, PoolSpot.Foot);
                }
            }
        }
    }

    // ---------- 9-ball and 10-ball ----------

    private void Rotation(in PoolFacts f)
    {
        bool isTen = Rules.Game == PoolGame.TenBall, isBreak = _now.Phase == PoolPhase.Break, isPush = f.IsPushOut && _now.MayPush;
        int money = isTen ? 10 : 9;
        Side me = _now.Turn, you = Other(me);
        uint before = _now.Left;
        _now.Left = before & ~(f.Potted | f.Off);
        _now.MayPush = false;
        uint fouls = Fouls(in f, PoolBalls.Bit(PoolBalls.Lowest(before)), needsRail: !isBreak, needsBall: !isPush);
        bool isWeak = isBreak && f.Potted == 0 && PoolBalls.Count(f.Driven) < 4 && (fouls & Bit(PoolCodes.NothingHit)) == 0 && _ruling != Ruling.Good;
        fouls = Ruled(fouls);
        SayFouls(isWeak ? fouls & ~Bit(PoolCodes.AgreedFoul) : fouls);
        if (isWeak)
        {
            Say.Add(PoolCodes.WeakBreak);
        }
        if (fouls != 0 || isWeak)
        {
            MoneyBack(in f, money);
            _now.Fouls[me] = Math.Min(3, _now.Fouls[me] + 1);
            if (Rules.HasThreeFouls && _now.Fouls[me] == 3)
            {
                WinRack(you, PoolCodes.ThreeFouls);
                return;
            }
            if (Rules.HasThreeFouls && _now.Fouls[me] == 2)
            {
                Say.Add(PoolCodes.TwoFouls);
            }
            Go(you, CueBallHand.Anywhere);
            return;
        }
        _now.Fouls[me] = 0;
        if (isPush)
        {
            MoneyBack(in f, money);
            Say.Add(PoolCodes.PushOut);
            Go(you, CueBallHand.No, PoolChoice.Play | PoolChoice.Again);
            return;
        }
        if (isBreak && !isTen && Rules.HasThreeBall && PoolBalls.Count(f.Potted | f.Over) < 3)
        {
            MoneyBack(in f, money);
            Say.Add(PoolCodes.WeakBreak);
            _now.IsPushKept = true;
            Go(you, CueBallHand.No, PoolChoice.Play | PoolChoice.Again);
            return;
        }
        uint good = isTen && !isBreak ? Called(in f, f.Potted) : f.Potted;
        if (Has(good, money) && (!isTen || (!isBreak && before == PoolBalls.Bit(money))))
        {
            WinRack(me);
            return;
        }
        MoneyBack(in f, money);
        _now.MayPush = isBreak;
        if (good != 0)
        {
            Say.Add(PoolCodes.Potted);
            Go(me);
        }
        else if (f.Potted != 0)
        {
            Say.Add(PoolCodes.NotCalled); // Luck: the other one says who plays on.
            Go(you, CueBallHand.No, PoolChoice.Play | PoolChoice.Again);
        }
        else
        {
            Say.Add(PoolCodes.Missed);
            Go(you);
        }
    }

    /// <summary>The 9 or the 10 stays in the game until it wins.</summary>
    private void MoneyBack(in PoolFacts f, int money)
    {
        if (Has(f.Potted | f.Off, money))
        {
            _now.Left |= PoolBalls.Bit(money);
            Put(money, PoolSpot.Foot);
            Say.Add(PoolCodes.Spotted);
        }
    }

    // ---------- Straight pool ----------

    private void Straight(in PoolFacts f)
    {
        Side me = _now.Turn, you = Other(me);
        bool isBreak = _now.Phase == PoolPhase.Break;
        uint good = f.IsSafety ? 0 : Called(in f, f.Potted), gone = f.Potted | f.Off;
        bool isWeak = isBreak && good == 0 && !(f.CueRailsAfter > 0 && PoolBalls.Count(f.Driven) >= 2) && _ruling != Ruling.Good;
        uint fouls = Ruled(Fouls(in f, uint.MaxValue, needsRail: !isBreak, needsBall: true));
        if (fouls != 0 || isWeak)
        {
            _now.Run = 0;
            if (isWeak)
            {
                Say.Add(PoolCodes.WeakBreakMinusTwo);
                SayFouls(fouls & ~Bit(PoolCodes.AgreedFoul));
                AllBack(gone);
                AddPoints(me, -2); // This one isn't one of three in a row.
                Go(you, IsCueBallGone(in f) ? CueBallHand.Line : CueBallHand.No, PoolChoice.Play | PoolChoice.Again);
                return;
            }
            SayFouls(fouls);
            _now.Fouls[me] = Math.Min(3, _now.Fouls[me] + 1);
            AddPoints(me, -1);
            if (Rules.HasThreeFouls && _now.Fouls[me] == 3)
            {
                AddPoints(me, -15);
                _now.Fouls[me] = 0;
                _now.Left = FullRack();
                Rack = PoolRackWish.Full;
                Say.Add(PoolCodes.ThreeFouls);
                Say.Add(PoolCodes.FifteenBalls);
                Go(me, CueBallHand.Line);
                _now.Phase = PoolPhase.Break;
                return;
            }
            AllBack(gone);
            if (Rules.HasThreeFouls && _now.Fouls[me] == 2)
            {
                Say.Add(PoolCodes.TwoFouls);
            }
            Go(you, IsCueBallGone(in f) ? CueBallHand.Line : CueBallHand.No);
            return;
        }
        _now.Fouls[me] = 0;
        if (good == 0)
        {
            _now.Run = 0;
            Say.Add(f.IsSafety ? PoolCodes.Safety : f.Potted != 0 ? PoolCodes.NotCalled : PoolCodes.Missed);
            AllBack(gone);
            Go(you);
            return;
        }
        int points = PoolBalls.Count(f.Potted);
        _now.Left &= ~f.Potted;
        AddPoints(me, points);
        _now.Run = Math.Min(MostRun, _now.Run + points);
        Say.Add(PoolCodes.Potted);
        if (_now.Points[me] >= Math.Max(1, (int)(me == Side.A ? Rules.TargetA : Rules.TargetB)))
        {
            WinRack(me);
            return;
        }
        AllBack(f.Off); // Only after a wrong call: a ball on the floor is a foul otherwise.
        Go(me, IsCueBallGone(in f) ? CueBallHand.Line : CueBallHand.No);
        if (PoolBalls.Count(_now.Left) <= 1)
        {
            Fourteen(in f);
        }
    }

    /// <summary>Nothing leaves the table for good unless it counts.</summary>
    private void AllBack(uint balls)
    {
        for (int ball = 1; ball <= 15; ball++)
        {
            if (Has(balls, ball))
            {
                Put(ball, PoolSpot.Foot);
            }
        }
        if (balls != 0)
        {
            Say.Add(PoolCodes.Spotted);
        }
    }

    private void AddPoints(Side who, int points) => _now.Points[who] = Math.Max(-MostPoints, Math.Min(MostPoints, _now.Points[who] + points));

    /// <summary>
    /// Fourteen balls are down, so fourteen new ones come. The last one and the cue ball make room when they lie where the
    /// rack goes: the table of WPA 7.8.
    /// </summary>
    private void Fourteen(in PoolFacts f)
    {
        NearRack ball = _now.Left == 0 ? NearRack.Potted : f.LastBallAt, cue = IsCueBallGone(in f) ? NearRack.Free : f.CueBallAt;
        bool isFull = ball == NearRack.Potted || (ball == NearRack.InTheRack && cue == NearRack.InTheRack);
        if (ball == NearRack.InTheRack && !isFull)
        {
            Put(PoolBalls.Lowest(_now.Left), cue == NearRack.OnHeadSpot ? PoolSpot.Centre : PoolSpot.Head);
        }
        if (cue == NearRack.InTheRack)
        {
            if (!isFull && ball == NearRack.BehindTheLine)
            {
                Put(PoolBalls.Cue, PoolSpot.Head);
            }
            else if (!isFull && ball == NearRack.OnHeadSpot)
            {
                Put(PoolBalls.Cue, PoolSpot.Centre);
            }
            else
            {
                _now.Hand = CueBallHand.Line;
            }
        }
        Rack = isFull ? PoolRackWish.Full : PoolRackWish.Fourteen;
        Say.Add(isFull ? PoolCodes.FifteenBalls : PoolCodes.FourteenBalls);
        _now.Left = FullRack();
    }
}
