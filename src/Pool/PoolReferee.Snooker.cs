using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>Snooker with 15, 10 or 6 reds: free ball, foul and a miss, touching ball, colours back on their spots.</summary>
internal sealed partial class PoolReferee
{
    /// <summary>Which ball is on, when it isn't one of the last colours with its own number.</summary>
    private const byte OnRed = 0, OnColour = 1;

    private const uint Black = 1u << PoolBalls.Black;

    /// <summary>The setting "Fair": so often in a row the balls may be put back.</summary>
    private static int _fairBacks = 3;

    /// <summary>Six reds: with the fifth miss in a row the cue ball may be put anywhere instead.</summary>
    private const int MissesUntilAnywhere = 5;

    private bool IsSixReds => Rules.Reds == 6;

    private static uint LegalAtSnooker(byte on) => on == OnRed ? PoolBalls.Reds : on == OnColour ? PoolBalls.Colours : PoolBalls.Bit(on);

    /// <summary>What comes after a miss, a foul or a colour: a red while there is one, then the lowest colour.</summary>
    private static byte NextOn(uint left) => (left & PoolBalls.Reds) != 0 ? OnRed : (byte)Math.Max(0, PoolBalls.Lowest(left & PoolBalls.Colours));

    private static int PointsLeft(uint left, byte on)
    {
        int points = 8 * PoolBalls.Count(left & PoolBalls.Reds) + (on == OnColour ? 7 : 0);
        for (int ball = PoolBalls.Yellow; ball <= PoolBalls.Black; ball++)
        {
            points += Has(left, ball) ? PoolBalls.Worth(ball) : 0;
        }
        return points;
    }

    /// <summary>One of them has more points ahead than there are on the table.</summary>
    private static bool NeedsFouls(uint left, byte on, in Pair points) => Math.Abs(points.A - points.B) > PointsLeft(left, on);

    /// <summary>The price of the most expensive one. 0 when there is none.</summary>
    private static int MostWorth(uint balls)
    {
        for (int ball = PoolBalls.Black; ball > 0; ball--)
        {
            if (Has(balls, ball))
            {
                return PoolBalls.Worth(ball);
            }
        }
        return 0;
    }

    private static bool IsOne(uint balls) => balls != 0 && (balls & (balls - 1)) == 0;

    private void Snooker(in PoolFacts f)
    {
        Side me = _now.Turn, you = Other(me);
        uint before = _now.Left, down = f.Potted | f.Off, touching = f.TouchingBefore & before;
        byte on = _now.On;
        bool wasFree = _now.IsFree;
        CueBallHand hand = _now.Hand;
        uint named = Has(before & PoolBalls.Colours, f.CalledBall) ? PoolBalls.Bit(f.CalledBall) : 0;

        // What was on, and what that costs at least.
        uint legal = on == OnColour ? MeantColour(in f, named, touching) : before & LegalAtSnooker(on);
        int worth = on == OnColour ? (legal != 0 ? MostWorth(legal) : 7) : on == OnRed ? 1 : PoolBalls.Worth(on);
        uint free = 0;
        if (wasFree && on != OnColour)
        {
            // The first ball that is hit and isn't on is the free ball, unless another one was named.
            uint guess = named != 0 ? named : f.First & ~legal;
            free = IsOne(guess) && (guess & PoolBalls.Colours & ~legal) != 0 ? guess : 0;
        }
        uint firstOk = free != 0 ? free : legal, first = f.First, pushedOff = touching & (legal | free);
        if (pushedOff != 0 && !(IsOne(first) && (first & firstOk) != 0))
        {
            first = PoolBalls.Bit(PoolBalls.Lowest(pushedOff)); // Playing away from a touching ball counts as having hit it.
            firstOk |= first;
        }

        uint fouls = SnookerFouls(in f, first, firstOk, legal, free, on, out bool isMissed, out int price);
        price = Math.Max(price, Math.Max(4, worth));
        uint scored = f.Potted & (legal | free);
        if (fouls == 0 && scored == 0 && f.SightAfter < 3 && f.HiddenBy != 0)
        {
            uint hider = PoolBalls.Bit(f.HiddenBy);
            fouls |= hider == free && !(PoolBalls.Count(before) == 2 && (before & Black) != 0) ? Bit(PoolCodes.BehindFreeBall) : 0;
            fouls |= on == OnColour && IsSixReds && (hider & legal) != 0 ? Bit(PoolCodes.BehindColour) : 0;
        }
        bool wasClean = fouls == 0;
        fouls = Ruled(fouls);
        SayFouls(fouls);
        _now.IsFree = false;
        uint left = before & ~down, back = down & PoolBalls.Colours;

        if (fouls != 0)
        {
            // Where a clean pot is called a foul, other balls are on than those that were looked at. In doubt no free ball.
            bool isHidden = f.SightAfter < 3 && !(wasClean && scored != 0);
            SnookerFoul(in f, before, left | back, back, isMissed, isHidden, price);
            if (_now.Phase == PoolPhase.Choice && _now.Misses > 0)
            {
                _now.HasOld = true;
                _now.OldLeft = before;
                _now.OldOn = on;
                _now.OldTurn = me;
                _now.OldHand = hand;
                _now.WasFree = wasFree;
            }
            return;
        }

        EndMisses();
        if (scored == 0)
        {
            _now.Left = left | back; // Something is down without a foul only after "it was good".
            _now.Run = 0;
            _now.On = NextOn(_now.Left);
            ColoursBack(back, f.TakenSpots);
            Say.Add(PoolCodes.Missed);
            if (_now.Left == Black && _now.Points[me] - _now.Points[you] > 7)
            {
                EndFrame(); // Whoever comes to the table can't win any more. Being ahead he may still play the black.
                return;
            }
            SayTouching(in f);
            Go(you);
            return;
        }
        int points = on == OnRed ? PoolBalls.Count(scored) : worth; // A free ball is worth what the ball on is worth.
        AddPoints(me, points);
        _now.Run = Math.Min(MostRun, _now.Run + points);
        Say.Add(PoolCodes.Potted);
        if (on > OnColour)
        {
            back &= ~(scored & PoolBalls.Bit(on)); // The last colours stay down.
        }
        _now.Left = left | back;
        ColoursBack(back, f.TakenSpots);
        _now.On = on == OnRed ? OnColour : NextOn(_now.Left);
        if (_now.Left == 0 || (_now.Left == Black && _now.Points[you] - _now.Points[me] > 7))
        {
            EndFrame();
            return;
        }
        SayTouching(in f);
        Go(me);
    }

    /// <summary>The colour that he played for: the named one, else the first that was hit, a touching one, or the one the cue pointed at.</summary>
    private uint MeantColour(in PoolFacts f, uint named, uint touching)
    {
        uint colours = _now.Left & PoolBalls.Colours;
        if (named != 0)
        {
            return named;
        }
        if (IsOne(f.First) && (f.First & colours) != 0)
        {
            return f.First;
        }
        if ((touching & colours) != 0)
        {
            return PoolBalls.Bit(PoolBalls.Lowest(touching & colours));
        }
        return PoolBalls.Bit(f.Aim) & colours;
    }

    private uint SnookerFouls(in PoolFacts f, uint first, uint firstOk, uint legal, uint free, byte on, out bool isMissed, out int price)
    {
        uint fouls = 0;
        isMissed = false;
        price = 0;
        if (first == 0)
        {
            fouls |= Bit(PoolCodes.NothingHit);
            isMissed = true;
        }
        else if (!IsOne(first))
        {
            bool areReds = on == OnRed && (first & ~legal) == 0, isFreeAndOn = (first & free) != 0 && (first & legal) != 0;
            if (!areReds && !isFreeAndOn)
            {
                fouls |= Bit(PoolCodes.TwoBalls);
                price = MostWorth(first);
                isMissed = (first & firstOk) == 0;
            }
        }
        else if ((first & firstOk) == 0)
        {
            bool isRedAgain = on == OnColour && (first & PoolBalls.Reds) != 0 && f.Aim != 0 && f.Aim < PoolBalls.FirstColour;
            fouls |= Bit(isRedAgain ? PoolCodes.RedTwice : PoolCodes.WrongBall);
            price = isRedAgain ? 7 : MostWorth(first);
            isMissed = true;
        }
        uint wrong = f.Potted & ~legal & ~free;
        fouls |= (wrong != 0 ? Bit(PoolCodes.WrongPot) : 0) | (f.IsCueBallPotted ? Bit(PoolCodes.Scratch) : 0)
            | (f.IsCueBallOff ? Bit(PoolCodes.CueBallOff) : 0) | (f.Off != 0 ? Bit(PoolCodes.BallOff) : 0)
            | (f.JumpedEarly != 0 ? Bit(PoolCodes.Jumped) : 0) | (f.Moved != 0 ? Bit(PoolCodes.Moved) : 0) | HandFouls(in f);
        uint dear = wrong | f.Off | f.Moved | (Rules.IsStrict ? f.Touched | (f.IsPush ? f.First : 0) : 0);
        price = Math.Max(price, MostWorth(dear));
        return fouls;
    }

    private void SnookerFoul(in PoolFacts f, uint before, uint left, uint back, bool isMissed, bool isHidden, int price)
    {
        Side me = _now.Turn, you = Other(me);
        Pair stood = _now.Points;
        byte on = _now.On;
        AddPoints(you, price);
        _now.Left = left;
        _now.Run = 0;
        ColoursBack(back, f.TakenSpots);
        if (before == Black)
        {
            EndFrame(); // The first foul on the last black ends it.
            return;
        }
        _now.On = NextOn(left);
        bool isFull = Rules.Miss == MissRule.Full, isLost = NeedsFouls(before, on, in stood) || NeedsFouls(left, _now.On, in _now.Points);
        bool isMiss = isMissed && Rules.Miss != MissRule.Off && (f.SightBefore >= 1 || isFull) && !isLost;
        isMiss |= isMissed && isFull && f.SightBefore >= 2 && _now.Misses >= 1;
        PoolChoice choices = PoolChoice.Play | PoolChoice.Again;
        if (isMiss)
        {
            Say.Add(PoolCodes.FoulAndMiss);
            _now.Misses = Math.Min(15, _now.Misses + 1);
            if (isFull && _now.IsWarned && f.SightBefore >= 2 && !IsSixReds)
            {
                WinRack(you, PoolCodes.ThreeMisses);
                return;
            }
            if (IsSixReds && _now.Misses >= MissesUntilAnywhere)
            {
                choices |= isLost ? PoolChoice.None : PoolChoice.Anywhere;
            }
            else if (isFull || IsSixReds || _now.Misses <= _fairBacks)
            {
                choices |= PoolChoice.Back;
            }
        }
        else
        {
            EndMisses();
        }
        if (isHidden)
        {
            _now.IsFree = true;
            Say.Add(PoolCodes.FreeBall);
        }
        Go(you, IsCueBallGone(in f) ? CueBallHand.Line : CueBallHand.No, choices);
    }

    /// <summary>The balls go back to where they were, and whoever missed plays the same shot once more. The points stay.</summary>
    private void BallsBack()
    {
        _now.Left = _now.OldLeft;
        _now.On = _now.OldOn;
        _now.IsFree = _now.WasFree;
        _now.Run = 0;
        _now.HasOld = false;
        Go(_now.OldTurn, _now.OldHand);
        Rack = PoolRackWish.BallsBack;
        if (Rules.Miss == MissRule.Full && !IsSixReds && _now.Misses >= 2)
        {
            _now.IsWarned = true;
            Say.Add(PoolCodes.Warning);
        }
        else if (IsSixReds && _now.Misses >= MissesUntilAnywhere - 1)
        {
            Say.Add(PoolCodes.WarningAnywhere); // It costs the place of the cue ball there, not the frame.
        }
    }

    /// <summary>Each colour on its own spot if that is free, the others on the highest free one, the highest colour first.</summary>
    private void ColoursBack(uint colours, byte taken)
    {
        uint full = (uint)taken << PoolBalls.FirstColour, own = colours & ~full;
        full |= own;
        for (int ball = PoolBalls.Black; ball >= PoolBalls.Yellow; ball--)
        {
            if (!Has(colours, ball))
            {
                continue;
            }
            int spot = ball;
            if (!Has(own, ball))
            {
                spot = PoolBalls.Black;
                while (spot >= PoolBalls.Yellow && Has(full, spot))
                {
                    spot--;
                }
                full |= spot >= PoolBalls.Yellow ? PoolBalls.Bit(spot) : 0;
            }
            Put(ball, spot >= PoolBalls.Yellow ? (PoolSpot)((int)PoolSpot.Yellow + spot - PoolBalls.Yellow) : PoolSpot.NearOwn);
        }
    }

    private void SayTouching(in PoolFacts f)
    {
        if (f.TouchingAfter != 0)
        {
            Say.Add(PoolCodes.TouchingBall);
        }
    }

    private void EndFrame()
    {
        if (_now.Points.A != _now.Points.B)
        {
            WinRack(_now.Points.A > _now.Points.B ? Side.A : Side.B);
            return;
        }
        Say.Add(PoolCodes.BlackAgain);
        BlackAgain();
    }

    /// <summary>Level at the end: the black alone decides, and the coin says who may choose who begins.</summary>
    private void BlackAgain()
    {
        EndMisses();
        _now.IsTie = true;
        _now.IsFree = false;
        _now.Left = Black;
        _now.On = PoolBalls.Black;
        _now.Choices = PoolChoice.None;
        _now.Hand = CueBallHand.Line;
        _now.Phase = PoolPhase.Lot;
        Spots.Clear();
        Put(PoolBalls.Black, PoolSpot.Black);
    }
}
