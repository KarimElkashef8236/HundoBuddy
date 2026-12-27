using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// The computer at the table: when it thinks, what it says before a shot, and when it strikes. It does all of it through
/// the match, as a player does. Whatever happens in between, such as a shot that is taken back, it just begins its turn
/// anew. Pure.
/// </summary>
internal sealed class RobotSeat
{
    // Seconds from the beginning of its turn: before it walks up, before it chooses something, and the longest thought.
    private static double _least = 1.0, _leastChoice = 1.5, _longest = 2.0;
    private static double _asks = 5.0, _asksQuickly = 1.5; // So long it waits for you to step aside, and when the clock runs.

    private readonly PoolRobot _robot;
    private readonly Side _side;
    private readonly TablePlan _table;
    private int _version = -1;           // Of the match, when it began to think.
    private double _since, _askedAt = double.NaN, _posesAt, _strikesAt = double.PositiveInfinity, _struckAt = double.NegativeInfinity, _leaves;
    private bool _isTurn, _stands, _isUp;

    /// <param name="before">The computer of the last match, or null.</param>
    public RobotSeat(PoolLevel level, Side side, TableSize table, int seed, RobotSeat before = null)
    {
        Level = level;
        _robot = new PoolRobot(level, seed);
        _side = side;
        _table = TablePlan.Of(table);
        _robot.Enter(_table, before?._robot);
    }

    public PoolLevel Level { get; }

    /// <summary>It would like to play from where you stand, and waits for a moment.</summary>
    public bool IsAsking => _isTurn && !_isUp && !double.IsNaN(_askedAt);

    /// <summary>It is on its way to its shot, and you don't let it by.</summary>
    public bool IsHeld => _isTurn && _isUp && _robot.IsHeld;

    /// <summary>It aims or strikes.</summary>
    public bool IsAtBall => _isTurn && _isUp;

    /// <summary>When it struck last.</summary>
    public double StruckAt => _struckAt;

    /// <summary>So often it was put somewhere else while you saw nothing.</summary>
    public int Jumps => _robot.Jumps;

    /// <summary>Where you are, so that it keeps out of your way. In each picture.</summary>
    public void See(in RobotRoom room) => _robot.See(room);

    /// <summary>One picture. Before the match goes on to it.</summary>
    /// <param name="isStopped">An alarm, a menu, or nobody is at the table. It waits, and thinks again afterwards.</param>
    public void Step(PoolMatch match, double shown, bool isStopped)
    {
        PoolSituation now = match.Now;
        bool isTurn = !isStopped && match.Moment == PoolMoment.Rest && now.Turn == _side
            && now.Phase is PoolPhase.Break or PoolPhase.Shot or PoolPhase.Choice
            && !IsLifting(shown); // After a soft shot the balls lie still sooner than its cue is off the table.
        if (!isTurn || !_isTurn || match.Version != _version)
        {
            _isTurn = isTurn;
            _stands = _isUp = false;
            _strikesAt = double.PositiveInfinity;
            if (!isTurn)
            {
                return;
            }
            _since = shown;
            _askedAt = double.NaN;
            _version = match.Version;
            _robot.Start(match.Judge, match.Layout);
        }
        if (!_stands && shown - _since > _longest)
        {
            _robot.Hurry();
            _stands = true;
        }
        if (!_stands || shown - _since < (_robot.Plan.Choice != PoolChoice.None ? _leastChoice : _least))
        {
            return;
        }
        if (!_isUp)
        {
            if (_robot.IsInWay && _robot.Plan.Choice == PoolChoice.None)
            {
                _askedAt = double.IsNaN(_askedAt) ? shown : _askedAt;
                if (shown - _askedAt < (match.Rules.Game == PoolGame.Speed ? _asksQuickly : _asks))
                {
                    return;
                }
                _robot.Crowd();
            }
            StepUp(match);
            _isUp = true;
            _posesAt = shown;
            _version = match.Version;
            if (!_isTurn)
            {
                return;
            }
            _robot.Pose(0, _table, match.Layout, out _, out double strikesAt);
            _strikesAt = shown + strikesAt;
        }
        if (shown >= _strikesAt)
        {
            _isTurn = false; // If the match should refuse it, it thinks again.
            if (match.Strike(_side, _robot.Plan.Strike, _strikesAt, 0))
            {
                _struckAt = _strikesAt;
                _leaves = _robot.Leaves;
            }
        }
    }

    /// <summary>What comes before the strike: its choice, the cue ball, and what a player has to say first.</summary>
    private void StepUp(PoolMatch match)
    {
        RobotPlan plan = _robot.Plan;
        if (plan.Choice != PoolChoice.None)
        {
            match.Do(_side, PoolWish.Choose, plan.Choice);
            _isTurn = false; // It looks at what has become of the table.
            return;
        }
        if (plan.MovesCueBall)
        {
            match.Put(_side, PoolBalls.Cue, plan.CueX, plan.CueY);
        }
        if (plan.Aim != 0 && match.Now.MayNameColour && match.NamedColour != plan.Aim)
        {
            match.Do(_side, PoolWish.NameColour, ball: plan.Aim);
        }
        if (plan.CalledPocket < _table.Pockets.Length && match.CalledPocket != plan.CalledPocket)
        {
            match.Do(_side, PoolWish.CallPocket, pocket: plan.CalledPocket);
        }
        if (plan.IsSafety && !match.IsSafety)
        {
            match.Do(_side, PoolWish.Safety);
        }
    }

    /// <summary>A little of its thinking.</summary>
    /// <returns>True when there is nothing to think about.</returns>
    public bool Work(int steps)
    {
        if (!_isTurn || _stands)
        {
            return true;
        }
        _stands = _robot.Work(steps);
        return _stands;
    }

    /// <summary>For the sound of its strike, which has to be ordered ahead.</summary>
    public bool WillStrike(double within, double shown, out double at, out double speed)
    {
        at = _strikesAt;
        speed = _robot.Plan.Strike.MetresPerSecond;
        return _isTurn && _isUp && at - shown <= within;
    }

    /// <summary>It has struck, and its cue goes through the ball and is lifted off.</summary>
    private bool IsLifting(double shown) => shown - _struckAt < _leaves;

    /// <summary>Its cue for the picture. It is there from the beginning, also when you break.</summary>
    public void Cue(double shown, PoolLayout layout, out CueView view)
    {
        if ((_isTurn && _isUp) || IsLifting(shown))
        {
            _robot.Pose(shown - _posesAt, _table, layout, out view, out double strikesAt);
            _strikesAt = _isTurn ? _posesAt + strikesAt : _strikesAt; // Later than it was, when you got in its way.
        }
        else
        {
            if (!_isTurn)
            {
                _robot.Rest();
            }
            _robot.Wait(shown, _table, out view);
        }
    }
}
