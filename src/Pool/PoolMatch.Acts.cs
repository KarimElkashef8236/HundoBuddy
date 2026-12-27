using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// What changes the match between two shots. Each of these is made on the PC that has the word and then once more, from
/// the same message, on the other one. So <see cref="Carry"/> uses nothing but the message and how the match stands.
/// </summary>
internal sealed partial class PoolMatch
{
    /// <summary>The cue ball is put down, or any ball on the practice table. It has to be a place that the rules allow.</summary>
    public bool Put(Side who, int ball, double x, double y)
    {
        if (!Owns(who) || Moment != PoolMoment.Rest || IsLost || ball < 0 || ball >= MostHere)
        {
            return false;
        }
        CueBallHand hand = _isPractice ? CueBallHand.Anywhere : ball == PoolBalls.Cue && MayBeStruckBy(who) ? Now.Hand : CueBallHand.No;
        if (!PoolPlaces.MayLie(_table, Layout, ball, hand, x, y))
        {
            return false;
        }
        _work.Put(ball, x, y);
        return Make(new ActMessage { Wish = PoolWish.PutBall, Who = who, Ball = (byte)ball, X = _work.X[ball], Y = _work.Y[ball] });
    }

    /// <summary>One more than the highest number of a ball that belongs to this table.</summary>
    private int MostHere => _table.Balls == BallSet.Snooker ? PoolBalls.Most : _table.Balls == BallSet.Carom ? 3 : PoolBalls.FirstColour;

    /// <summary>Everything else: choices, calls, questions and answers. False when it makes no sense now.</summary>
    public bool Do(Side who, PoolWish wish, PoolChoice choice = PoolChoice.None, PoolFix fix = PoolFix.WasGood, byte ball = 0, byte pocket = 7,
        PoolGame rack = PoolGame.EightBall)
    {
        bool isCalm = Moment is PoolMoment.Rest or PoolMoment.Settle && !IsLost;
        if (!Owns(who) || !isCalm)
        {
            return false;
        }
        var act = new ActMessage { Wish = wish, Who = who, Choice = choice, Fix = fix, Ball = ball, Pocket = pocket, Rack = rack };
        switch (wish)
        {
            case PoolWish.Yes:
            case PoolWish.No:
            case PoolWish.Withdraw:
                return Answer(who, wish);
            case PoolWish.AskFix:
            case PoolWish.AskStalemate:
            case PoolWish.AskTakeBack:
            case PoolWish.AskSameAgain:
                return Ask(act);
            case PoolWish.NextRack:
            case PoolWish.GiveUp:
                return HasWord ? Make(act) : Request(act);
            case PoolWish.None:
            case PoolWish.PutBall: // That is Put, which knows whether the place is allowed.
            case PoolWish.Coin:
            case PoolWish.WantSheet:
                return false;
            default:
                return (HasWord || _isPractice) && Make(act); // In practice everybody may do everything.
        }
    }

    /// <summary>A change that is made on this PC, and then sent.</summary>
    private bool Make(ActMessage act)
    {
        if (act.Wish != PoolWish.PutBall)
        {
            act.Seed = _chance.Next();
        }
        if (!Carry(act, isMine: true))
        {
            return false;
        }
        act.Game = Number;
        act.Shot = _shot;
        act.Number = _number;
        if (_line != null)
        {
            _line.Act(act);
            _act = act;
            Sent(Said.Act, _shot, _number, _shot, (byte)(_number - 1));
        }
        return true;
    }

    /// <summary>Makes a change. False when it can't be made: then nothing is different from before.</summary>
    private bool Carry(in ActMessage act, bool isMine)
    {
        bool isMyWish = IsMyQuestion && IsSameWish(_question, act);
        bool isDone = act.Wish switch
        {
            PoolWish.Choose => Decide(new PoolAct { Kind = PoolActKind.Choose, Who = act.Who, Choice = act.Choice }, act.Seed),
            PoolWish.NextRack => Decide(new PoolAct { Kind = PoolActKind.Next, Who = act.Who }, act.Seed),
            PoolWish.GiveUp => Decide(new PoolAct { Kind = PoolActKind.GiveUp, Who = act.Who }, act.Seed),
            PoolWish.Coin => Decide(new PoolAct { Kind = PoolActKind.Lot, Who = act.Who }, act.Seed),
            PoolWish.AskStalemate => Decide(new PoolAct { Kind = PoolActKind.Stalemate, Who = act.Who, IsAgreed = true }, act.Seed),
            PoolWish.AskFix => Decide(Fixing(act, isAgreed: true), act.Seed),
            PoolWish.AskTakeBack or PoolWish.AskSameAgain => Decide(Fixing(act, isAgreed: true), act.Seed),
            PoolWish.CallPocket or PoolWish.NameColour or PoolWish.Safety or PoolWish.PushOut => Call(act),
            PoolWish.PutBall or PoolWish.TakeBall => Lay(act),
            PoolWish.Rack or PoolWish.Undo or PoolWish.Redo or PoolWish.SameShot => Practise(act),
            _ => false,
        };
        if (isDone)
        {
            _number++;
            _author = isMine ? Me : Sides.Other(Me);
            _isBeatDue = true;
            if (isMyWish)
            {
                Say(PoolNewsKind.Answered, Friend, _shown, act.Wish, isYes: true);
            }
        }
        return isDone;
    }

    /// <summary>Taking a shot back and playing it again are the same: how it stood before it, and the same player.</summary>
    private PoolAct Fixing(in ActMessage act, bool isAgreed) => new()
    {
        Kind = PoolActKind.Fix, Who = act.Who, Fix = act.Wish == PoolWish.AskFix ? act.Fix : PoolFix.PlayAgain, IsAgreed = isAgreed, Facts = _facts,
    };

    /// <summary>The referee decides, and the balls follow.</summary>
    private bool Decide(in PoolAct act, int seed)
    {
        if (_isPractice)
        {
            return false;
        }
        _next.CopyFrom(_judge);
        _next.Step(act);
        if (IsRefused(_next.Say))
        {
            return false;
        }
        bool isFix = act.Kind == PoolActKind.Fix;
        // Another call begins again with the balls as they lay at the end of the shot, before any was put back.
        _work.CopyFrom(isFix ? _end : Layout);
        foreach (PoolSpotting spotting in _next.Spots)
        {
            PoolPlaces.PutBack(_table, _work, spotting);
        }
        Racked(_next, _next.Rack, seed, _work);
        Keep();
        (_judge, _next) = (_next, _judge);
        bool isMoved = !IsSame(_work, Layout), isRacked = _judge.Rack == PoolRackWish.Full;
        Layout.CopyFrom(_work);
        if (act.Kind != PoolActKind.Choose || isMoved)
        {
            ForgetCalls();
        }
        if (isMoved || act.Kind == PoolActKind.Lot)
        {
            Moment = PoolMoment.Settle;
            _settledAt = _shown + (isRacked || act.Kind == PoolActKind.Lot ? _settleRack : _settle);
        }
        if (act.Kind == PoolActKind.Lot)
        {
            Say(PoolNewsKind.Coin, act.Who, _shown);
        }
        else if (_judge.Say.Count > 0)
        {
            Say(PoolNewsKind.Called, act.Who, _shown);
        }
        DropQuestion();
        Changed(isMoved);
        return true;
    }

    private static bool IsRefused(List<byte> say)
    {
        foreach (byte code in say)
        {
            if (code is PoolCodes.NotNow or PoolCodes.NeedsYes or PoolCodes.NothingToChange)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>After the balls were put where they belong: a new rack, and a cue ball for whoever has it in the hand.</summary>
    private void Racked(PoolJudge judge, PoolRackWish rack, int seed, PoolLayout layout)
    {
        PoolSituation now = judge.Now;
        bool isCueThere = PoolBalls.Has(layout.On, PoolBalls.Cue);
        int cueX = layout.X[PoolBalls.Cue], cueY = layout.Y[PoolBalls.Cue];
        switch (rack)
        {
            case PoolRackWish.Full:
                PoolPlaces.Rack(Rules.Game, _table, Rules.Reds, seed, layout);
                if (isCueThere && now.Hand == CueBallHand.No)
                {
                    layout.X[PoolBalls.Cue] = cueX; // Straight pool goes on with fifteen new balls, and he plays from where he is.
                    layout.Y[PoolBalls.Cue] = cueY;
                }
                break;
            case PoolRackWish.Fourteen:
                PoolRacks.SetFourteen(_table, now.Left & ~layout.On, new Random(seed), layout);
                break;
            case PoolRackWish.BallsBack:
                layout.CopyFrom(_before);
                return;
        }
        if (now.Phase >= PoolPhase.Over)
        {
            return; // It is gone until the next rack.
        }
        bool isCueLost = !PoolBalls.Has(layout.On, PoolBalls.Cue) || (now.Hand == CueBallHand.Line
            && !PoolPlaces.MayLie(_table, layout, PoolBalls.Cue, now.Hand, layout.XOf(PoolBalls.Cue), layout.YOf(PoolBalls.Cue)));
        if (isCueLost)
        {
            PoolPlaces.PutCue(_table, layout, now.Hand);
        }
    }

    /// <summary>What is said before a shot. The same once more takes it back.</summary>
    private bool Call(in ActMessage act)
    {
        PoolSituation now = Now;
        if (_isPractice || act.Who != now.Turn || now.Phase is PoolPhase.Lot or PoolPhase.Over or PoolPhase.Match)
        {
            return false;
        }
        switch (act.Wish)
        {
            case PoolWish.CallPocket when act.Pocket < _table.Pockets.Length:
                _calledPocket = _calledPocket == act.Pocket ? NoPocket : act.Pocket;
                Say(PoolNewsKind.PocketCalled, act.Who, _shown);
                return true;
            case PoolWish.NameColour when now.MayNameColour && act.Ball >= PoolBalls.FirstColour:
                _calledBall = _calledBall == act.Ball ? (byte)0 : act.Ball;
                return true;
            case PoolWish.Safety:
                _isSafety = !_isSafety;
                return true;
            case PoolWish.PushOut when now.MayPushOut:
                _isPushOut = !_isPushOut;
                return true;
            default:
                return false;
        }
    }

    /// <summary>One ball is put down or taken away. Nobody has to wait for that.</summary>
    private bool Lay(in ActMessage act)
    {
        bool isTaken = act.Wish == PoolWish.TakeBall;
        if (act.Ball >= MostHere || (isTaken && (act.Ball == PoolBalls.Cue || !PoolBalls.Has(Layout.On, act.Ball)))
            || (!_isPractice && (isTaken || act.Ball != PoolBalls.Cue)))
        {
            return false;
        }
        Keep();
        _book?.Keep(Layout);
        if (isTaken)
        {
            Layout.Take(act.Ball);
        }
        else
        {
            Layout.X[act.Ball] = act.X;
            Layout.Y[act.Ball] = act.Y;
            Layout.On |= PoolBalls.Bit(act.Ball);
        }
        LieOnPractice();
        bool isByHand = act.Ball == _inHand && !_isLaid;
        _isLaid |= isByHand;
        Fade(isByHand ? _quick : _carry, isCarried: !isByHand); // The computer has no hand, so the ball goes there through the air.
        return true;
    }

    /// <summary>The whole practice table at once.</summary>
    private bool Practise(in ActMessage act)
    {
        if (!_isPractice)
        {
            return false;
        }
        _work.Clear();
        switch (act.Wish)
        {
            case PoolWish.Rack when _table.Balls == BallSet.Carom || (act.Rack != PoolGame.Practice && TablePlan.Fits(act.Rack, _table.Kind)):
                _book.Keep(Layout);
                PoolPlaces.Rack(act.Rack, _table, Rules.Reds, act.Seed, _work);
                break;
            case PoolWish.Undo when _book.TryUndo(Layout, _work):
            case PoolWish.Redo when _book.TryRedo(Layout, _work):
            case PoolWish.SameShot when _book.TrySame(Layout, _work):
                break;
            default:
                return false;
        }
        Keep();
        Layout.CopyFrom(_work);
        LieOnPractice();
        Moment = PoolMoment.Settle;
        _settledAt = _shown + (act.Wish == PoolWish.Rack ? _settleRack : _settle);
        Changed(isMoved: true);
        return true;
    }

    /// <summary>After every change of the match. <see cref="Keep"/> was called before it.</summary>
    private void Changed(bool isMoved)
    {
        if (isMoved)
        {
            Say(PoolNewsKind.Placed, Now.Turn, _shown);
        }
        Fade(isMoved ? _carry : _glide, isCarried: isMoved);
        _isTurnNew = true;
        _restSince = _shown;
        MayFix = _isPractice ? _book.CanUndo : IsPossible(new PoolAct { Kind = PoolActKind.Fix, Who = Me, Fix = PoolFix.PlayAgain, IsAgreed = true });
        PoolSituation now = Now;
        if (now.Phase is PoolPhase.Over or PoolPhase.Match)
        {
            Say(now.Phase == PoolPhase.Over ? PoolNewsKind.RackOver : PoolNewsKind.MatchOver, now.Winner, _shown);
        }
    }

    /// <summary>Tries it out and changes nothing.</summary>
    private bool IsPossible(in PoolAct act)
    {
        _try.CopyFrom(_judge);
        _try.Step(act);
        return !IsRefused(_try.Say);
    }

    private static bool IsSame(PoolLayout one, PoolLayout other)
    {
        bool isSame = one.On == other.On;
        for (int ball = 0; ball < PoolBalls.Most && isSame; ball++)
        {
            isSame = !PoolBalls.Has(one.On, ball) || (one.X[ball] == other.X[ball] && one.Y[ball] == other.Y[ball]);
        }
        return isSame;
    }
}
