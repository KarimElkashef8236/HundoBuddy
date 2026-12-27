using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// What the computer player knows of the rules: whether a shot that it has only thought of would be a foul, who would
/// play on, and at which balls. The referee decides, not this: a mistake here is only a bad idea.
/// </summary>
internal sealed partial class PoolRobot
{
    private enum Fate : byte { Foul, Lost, Miss, Good, Won }

    // What it wins and loses, in balls of pool. And how much air there is at most to a ball that counts as touching: the
    // same as PoolSight.Touching.
    private const double Rack = 4.0, Touch = 0.00006;

    private uint _own, _other;      // My group and yours. Both 0 while the table is open.
    private uint _touching;         // Balls that lie at the cue ball, where the rules say: play away from them.
    private uint _direct;           // Balls that may be hit without going over a cushion first.
    private double _foul, _yours;   // What a foul costs, and how much your next shot counts for me.

    private void ReadTable()
    {
        BallGroup group = _now.GroupOf(_now.Turn);
        _own = group == BallGroup.Low ? PoolBalls.Low : group == BallGroup.High ? PoolBalls.High : 0;
        _other = _own == 0 ? 0 : (PoolBalls.Low | PoolBalls.High) & ~_own;
        _now.Left &= _lie.On | PoolBalls.Bit(PoolBalls.Cue);
        _now.On &= _lie.On & ~PoolBalls.Bit(PoolBalls.Cue);
        if (_now.On == 0)
        {
            _now.On = _lie.On & ~PoolBalls.Bit(PoolBalls.Cue); // Never without a ball to play at, whatever has been said.
        }
        _foul = _rules.Game switch
        {
            PoolGame.Snooker => 1.6,
            PoolGame.Blackball => 1.2,
            PoolGame.Straight => 0.8,
            PoolGame.Speed => 0.9,
            PoolGame.Killer => 1.2,
            _ => _now.On == PoolBalls.Bit(PoolBalls.Eight) ? 2.0 : 1.6,
        };
        _touching = 0;
        bool mayTouch = _now.Hand == CueBallHand.No && _rules.Game is PoolGame.Snooker or PoolGame.Blackball;
        for (int ball = 1; ball < PoolBalls.Most && mayTouch; ball++)
        {
            double x = _lie.XOf(ball) - _lie.XOf(0), y = _lie.YOf(ball) - _lie.YOf(0), touches = 2 * _body.R + Touch;
            _touching |= PoolBalls.Has(_lie.On, ball) && x * x + y * y < touches * touches ? PoolBalls.Bit(ball) : 0;
        }
        _direct = _now.On & ~_touching;
        for (int ball = 1; ball < PoolBalls.Most && HasLineRule; ball++)
        {
            _direct &= _lie.XOf(ball) < _table.LineX ? ~PoolBalls.Bit(ball) : ~0u;
        }
        _yours = !_skill.LooksAhead ? 0 : _skill.PlaysSafe ? 0.7 : 0.35;
    }

    /// <summary>With the cue ball in the hand behind the line, no ball behind the line may be hit first straight away.</summary>
    private bool HasLineRule => _now.Hand == CueBallHand.Line && _rules.Game is not PoolGame.Snooker and not PoolGame.Blackball;

    /// <summary>All colours of snooker are on, and one of them has to be meant.</summary>
    private bool NeedsColour => _rules.Game == PoolGame.Snooker && !_now.IsFree && (_now.On & PoolBalls.Reds) == 0
        && PoolBalls.Count(_now.On) > 1;

    /// <summary>Balls that may fall, when one that is on is hit first.</summary>
    private uint MayFall => _rules.Game switch
    {
        PoolGame.NineBall or PoolGame.TenBall => _now.Left & ~1u,
        PoolGame.Snooker => _now.On & PoolBalls.Reds,
        _ => _now.On,
    };

    private bool NeedsRail => _rules.Game is not PoolGame.Snooker and not PoolGame.Killer and not PoolGame.Speed;

    /// <summary>What the referee would say to the shot that was just tried.</summary>
    /// <param name="pocket">The one that was called.</param>
    private Fate Judge(int pocket)
    {
        uint potted = _trial.Potted, first = _trial.First, away = _touching & _now.On, eight = PoolBalls.Bit(PoolBalls.Eight);
        bool isEight = _rules.Game is PoolGame.EightBall or PoolGame.Blackball && (potted & eight) != 0;
        bool isFoul = _trial.IsCueGone || _trial.Off != 0 || (_rules.IsStrict && _trial.IsDouble);
        isFoul |= (first & _touching) != 0;
        if (away != 0 && (_rules.Game == PoolGame.Blackball || (first & _now.On) == 0))
        {
            first = away & (uint)-(int)away; // Playing away from a ball that is on counts as hitting it.
        }
        if (_rules.Game != PoolGame.Speed)
        {
            bool hasRail = _trial.HasRailAfter || (away != 0 && _trial.RailsBefore > 0);
            uint on = NeedsColour || (_now.IsFree && _rules.Game == PoolGame.Snooker && _tried.Ball >= PoolBalls.FirstColour)
                ? PoolBalls.Bit(_tried.Ball) : _now.On;
            isFoul |= (first & on) == 0 || (NeedsRail && !hasRail) || (HasLineRule && !_trial.HasCrossed && (first & _direct) == 0);
        }
        switch (_rules.Game)
        {
            case PoolGame.EightBall:
            case PoolGame.Blackball:
                bool isOnEight = (_now.On & eight) != 0 && (_now.On == eight || first == eight);
                bool isCalled = _rules.Game == PoolGame.Blackball || _trial.PocketOf(PoolBalls.Eight) == pocket;
                uint mine = _own != 0 ? _own : PoolBalls.Low | PoolBalls.High;
                if (isEight)
                {
                    return !isFoul && isOnEight && isCalled ? Fate.Won : Fate.Lost;
                }
                if (_rules.Game == PoolGame.Blackball && !_now.IsFree && _own != 0 && (potted & _other) != 0 && (potted & _own) == 0)
                {
                    return Fate.Foul;
                }
                return isFoul ? Fate.Foul : FellRight(potted & mine, pocket) ? Fate.Good : Fate.Miss;
            case PoolGame.NineBall:
                return isFoul ? Fate.Foul : PoolBalls.Has(potted, 9) ? Fate.Won : potted != 0 ? Fate.Good : Fate.Miss;
            case PoolGame.TenBall:
                bool isLast = _now.Left == PoolBalls.Bit(10);
                return isFoul ? Fate.Foul : !FellRight(potted, pocket) ? Fate.Miss : isLast ? Fate.Won : Fate.Good;
            case PoolGame.Snooker:
                uint right = _now.IsFree ? first | (_now.On & PoolBalls.Reds) : (first & PoolBalls.Reds) != 0 ? PoolBalls.Reds : first;
                return isFoul || (potted & ~right) != 0 ? Fate.Foul : potted == 0 ? Fate.Miss
                    : _now.Left == PoolBalls.Bit(PoolBalls.Black) ? Fate.Won : Fate.Good;
            case PoolGame.Straight when _now.Phase == PoolPhase.Break:
                return isFoul || !_trial.HasCueRailAfter || PoolBalls.Count(_trial.Driven) < 2 ? Fate.Foul : Fate.Miss;
            default:
                return isFoul ? Fate.Foul : FellRight(potted, pocket) ? Fate.Good : Fate.Miss;
        }
    }

    private bool FellRight(uint potted, int pocket)
    {
        if (!NeedsPocket || pocket > 5 || _rules.Calls == CallRule.Off)
        {
            return potted != 0;
        }
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            if (PoolBalls.Has(potted, ball) && _trial.PocketOf(ball) == pocket)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Puts the balls where the next player finds them after the shot that was just tried, and says at what he plays.
    /// </summary>
    private uint Next(Fate fate, bool isMine)
    {
        _after.CopyFrom(_trial.End);
        uint potted = _trial.Potted;
        switch (_rules.Game)
        {
            case PoolGame.Snooker:
                return NextAtSnooker(fate, potted);
            case PoolGame.NineBall:
            case PoolGame.TenBall:
                int lowest = PoolBalls.Lowest(_after.On & ~1u);
                return lowest < 0 ? 0 : PoolBalls.Bit(lowest);
            case PoolGame.EightBall:
            case PoolGame.Blackball:
                uint own = _own, other = _other, all = PoolBalls.Low | PoolBalls.High;
                if (own == 0 && fate == Fate.Good)
                {
                    own = (potted & PoolBalls.Low) != 0 ? PoolBalls.Low : PoolBalls.High;
                    other = all & ~own;
                }
                uint group = isMine ? own : other, on = _after.On & (group == 0 ? all : group);
                return on != 0 ? on : _after.On & PoolBalls.Bit(PoolBalls.Eight);
            default:
                return _after.On & ~1u;
        }
    }

    private uint NextAtSnooker(Fate fate, uint potted)
    {
        uint reds = _after.On & PoolBalls.Reds, redsBefore = _now.Left & PoolBalls.Reds;
        bool wasLast = redsBefore == 0 && PoolBalls.Count(_now.On) == 1; // Then a colour that falls stays down.
        for (int ball = PoolBalls.Black; ball >= PoolBalls.FirstColour; ball--)
        {
            if (PoolBalls.Has(potted, ball) && !(wasLast && fate is Fate.Good or Fate.Won))
            {
                V3 spot = _table.ColourSpots[ball - PoolBalls.FirstColour];
                for (int i = _table.ColourSpots.Length - 1; i >= 0 && _after.Nearest(spot.x, spot.y, 0, out _) < 2 * _body.R; i--)
                {
                    spot = _table.ColourSpots[i];
                }
                _after.Put(ball, spot.x, spot.y);
            }
        }
        uint colours = _after.On & PoolBalls.Colours;
        bool wasRed = (_now.On & PoolBalls.Reds) != 0;
        if (fate == Fate.Good && wasRed)
        {
            return colours;
        }
        return reds != 0 ? reds : colours == 0 ? 0 : PoolBalls.Bit(PoolBalls.Lowest(colours));
    }

    /// <summary>What each ball is worth for whoever plays next.</summary>
    private void Price(uint on)
    {
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            _look.Worth[ball] = Worth(ball, on);
        }
    }

    private double Worth(int ball, uint on)
    {
        switch (_rules.Game)
        {
            case PoolGame.Snooker:
                // A red opens the way to a colour. Of the colours the high ones are worth more, but not so much more that a
                // hard one is taken.
                return ball < PoolBalls.FirstColour ? 1.3 : 0.6 + 0.16 * PoolBalls.Worth(ball);
            case PoolGame.EightBall:
            case PoolGame.Blackball:
                return ball == PoolBalls.Eight ? Rack : 1;
            case PoolGame.NineBall:
                return ball == 9 ? Rack : 1;
            case PoolGame.TenBall:
                return ball == 10 && on == PoolBalls.Bit(10) ? Rack : 1;
            case PoolGame.Killer:
                return ball == PoolBalls.Eight && _rules.HasExtraLife ? 1.4 : 1;
            default:
                return 1;
        }
    }

    /// <summary>Speed pool: nobody else plays before all balls are gone.</summary>
    private bool IsAlone => _rules.Game == PoolGame.Speed;

    /// <summary>A shot that was announced as a safety ends the turn, whatever falls.</summary>
    private bool IsCalledSafe => _rules.Game is PoolGame.EightBall or PoolGame.Straight;

    // In killer each player has one shot. A good leave for the next ball is a good leave for you.
    private bool GoesOn => _rules.Game != PoolGame.Killer;
}
