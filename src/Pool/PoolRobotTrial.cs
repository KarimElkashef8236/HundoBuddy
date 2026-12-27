using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// A shot that the computer player only thinks of: the real physics on its own balls, without a film. It stops as soon as
/// the balls lie still and says what a player would want to know of it. The same one is used for every shot.
/// </summary>
internal sealed class PoolTrial
{
    // What a step costs, in steps with one or two balls that roll (0.15 millionths of a second in the tests). Balls that
    // press on one another, or on the tip, are worked out in 200 small parts for each millisecond.
    private const int CostOfHeap = 100, CostOfEdge = 2, CostOfTouch = 1;
    private const int Longest = 40000; // Ticks.
    private const double After = 0.006, AfterSecond = 0.016; // Seconds, as in PoolStrike.

    private readonly PoolBall[] _balls = new PoolBall[PoolBalls.Most];
    private readonly CueStick _stick = new(8);
    private PoolSim _sim;
    private TableBody _body, _cueOf;
    private CueKind _cue;
    private int _heard, _heaps, _edges, _touches, _moving, _railsToTarget = -1;
    private uint _there;
    private bool _hasSecondTouch;
    private double _targetX, _targetY, _closest, _line;

    public PoolTrial()
    {
        for (int i = 0; i < _balls.Length; i++)
        {
            _balls[i] = new PoolBall { Id = i };
        }
    }

    public bool IsDone { get; private set; } = true;

    /// <summary>
    /// Balls that may be hit first. When it is another one, the shot ends there: a foul, and nobody asks what comes after it.
    /// </summary>
    public uint Wanted { get; set; } = ~0u;

    /// <summary>Where the balls lie afterwards.</summary>
    public PoolLayout End { get; } = new();

    /// <summary>What the cue ball touched first, 0 for nothing.</summary>
    public uint First { get; private set; }

    /// <summary>One bit each: potted, off the table, and at a cushion or potted. Without the cue ball.</summary>
    public uint Potted { get; private set; }

    public uint Off { get; private set; }

    public uint Driven { get; private set; }

    /// <summary>A ball came to a cushion or fell after the first ball was hit.</summary>
    public bool HasRailAfter { get; private set; }

    /// <summary>The cue ball itself came to a cushion after that.</summary>
    public bool HasCueRailAfter { get; private set; }

    /// <summary>The cue ball came over the line of the break before it hit a ball, or lay behind it already.</summary>
    public bool HasCrossed { get; private set; }

    /// <summary>The cue ball is in a pocket or on the floor.</summary>
    public bool IsCueGone { get; private set; }

    /// <summary>Cushions that the cue ball touched before it hit a ball.</summary>
    public int RailsBefore { get; private set; }

    /// <summary>The tip came back to the ball.</summary>
    public bool IsDouble => _stick.Touches > 1;

    /// <summary>The way in which the ball that was hit first left, not of length one.</summary>
    public double HitX { get; private set; }

    public double HitY { get; private set; }

    /// <summary>
    /// How far the cue ball passed the target on its way after those cushions: to the left of it if above 0, seen along its way.
    /// </summary>
    public double PassedBy { get; private set; }

    public int PocketOf(int ball) => _balls[ball].Pocket;

    /// <summary>For somebody who wants to know how near the cue ball came to it after so many cushions.</summary>
    public void Watch(double x, double y, int rails)
    {
        _targetX = x;
        _targetY = y;
        _railsToTarget = rails;
    }

    public void Start(TableSize table, ClothSpeed cloth, PoolLayout from, in PoolStrike strike)
    {
        TableBody body = TableBodies.Of(table, cloth);
        if (_body != body)
        {
            _body = body;
            _sim = new PoolSim(body); // Only when the table has been changed.
        }
        _there = from.On;
        for (int i = 0; i < _balls.Length; i++)
        {
            PoolBall ball = _balls[i];
            ball.x = from.XOf(i);
            ball.y = from.YOf(i);
            ball.z = body.R;
            ball.vx = ball.vy = ball.vz = ball.wx = ball.wy = ball.wz = ball.zb = 0;
            ball.Mode = PoolBalls.Has(_there, i) ? BallMode.Rest : BallMode.Off;
            ball.Pocket = -1;
            ball.Still = ball.Hung = 0;
        }
        PoolSim.Loosen(body, _balls);
        Lay(in strike, table, _balls[PoolBalls.Cue]);
        _sim.Start(_balls, _stick);
        _hasSecondTouch = strike.HasSecondTouch;
        _line = TablePlan.Of(table).LineX;
        HasCrossed = _balls[PoolBalls.Cue].x >= _line;
        _heard = _heaps = _edges = _touches = _moving = 0;
        _closest = double.MaxValue;
        First = Potted = Off = Driven = 0;
        HasRailAfter = HasCueRailAfter = IsCueGone = IsDone = false;
        RailsBefore = 0;
        HitX = HitY = PassedBy = 0;
    }

    /// <summary>
    /// The same as <see cref="PoolStrike.ToStick"/>. That one works out the tip's leather anew for each strike, which takes
    /// longer than the whole shot: nothing for one strike, too much for a hundred in one turn.
    /// </summary>
    private void Lay(in PoolStrike strike, TableSize table, PoolBall ball)
    {
        if (_cueOf != _body || _cue != strike.Cue)
        {
            _cueOf = _body;
            _cue = strike.Cue;
            CueKinds.Set(_stick, CueKinds.Of(table, _cue), _body);
        }
        _stick.Clear();
        _stick.Ball = PoolBalls.Cue;
        strike.Level(out double x, out double y);
        V3 way = strike.Way;
        double level = Math.Sqrt(way.x * way.x + way.y * way.y), down = -way.z, side = strike.SideMetres, high = strike.HighMetres;
        double reach = _body.R + _stick.rt, from = _stick.rt - Math.Sqrt(Math.Max(0.0, reach * reach - side * side - high * high));
        double end = PoolStrike.TouchAt + (strike.HasSecondTouch ? AfterSecond : After);
        for (int i = 0; i < 4; i++)
        {
            double time = end * i / 3, along = from + strike.MetresPerSecond * (time - PoolStrike.TouchAt);
            _stick.Sample(time, ball.x + way.x * along + y * side + down * x * high, ball.y + way.y * along - x * side + down * y * high,
                ball.z + way.z * along + level * high, way.x, way.y, way.z);
        }
    }

    /// <summary>One step of the physics.</summary>
    /// <returns>What it cost, in steps of the usual kind.</returns>
    public int Step()
    {
        if (_sim.Stick != null && !_hasSecondTouch && _stick.Touches > 0 && !_stick.Touch)
        {
            _sim.Stick = null; // As in the film of a real shot: from here on the stick goes through everything.
        }
        bool goesOn = _sim.Tick < Longest && _sim.Step();
        HasCrossed |= First == 0 && _balls[PoolBalls.Cue].x >= _line;
        uint first = First;
        for (; _heard < _sim.NoteCount; _heard++)
        {
            Hear(in _sim.Notes[_heard]);
        }
        if (first == 0 && First != 0)
        {
            PoolBall hit = _balls[PoolBalls.Lowest(First)];
            HitX = hit.vx;
            HitY = hit.vy;
            goesOn &= (First & Wanted) != 0;
        }
        if (First == 0 && RailsBefore == _railsToTarget)
        {
            Pass(_balls[PoolBalls.Cue]);
        }
        if (!goesOn)
        {
            Finish();
        }
        return Cost();
    }

    private int Cost()
    {
        if (_sim.EventTicks != _touches || _sim.MicroTicks != _heaps)
        {
            _moving = 0;
            foreach (PoolBall ball in _balls)
            {
                _moving += ball.Mode is BallMode.Rest or BallMode.Down or BallMode.Off ? 0 : 1;
            }
        }
        int cost = 1 + _moving / 2 + CostOfTouch * (_sim.EventTicks - _touches) + CostOfEdge * (_sim.RimTicks - _edges)
            + (CostOfHeap + 5 * _moving) * (_sim.MicroTicks - _heaps);
        _heaps = _sim.MicroTicks;
        _edges = _sim.RimTicks;
        _touches = _sim.EventTicks;
        return cost;
    }

    private void Hear(in ShotNote note)
    {
        switch (note.Kind)
        {
            case NoteKind.Ball when First == 0 && (note.A == PoolBalls.Cue || note.B == PoolBalls.Cue):
                First = PoolBalls.Bit(note.A + note.B);
                break;
            case NoteKind.Cushion:
                HasRailAfter |= First != 0;
                if (note.A != PoolBalls.Cue)
                {
                    Driven |= PoolBalls.Bit(note.A);
                }
                else if (First == 0)
                {
                    RailsBefore++;
                }
                else
                {
                    HasCueRailAfter = true;
                }
                break;
            case NoteKind.Pocket when note.A != PoolBalls.Cue:
                Potted |= PoolBalls.Bit(note.A);
                Driven |= PoolBalls.Bit(note.A);
                HasRailAfter = true;
                break;
        }
    }

    private void Pass(PoolBall cue)
    {
        double speed = Math.Sqrt(cue.vx * cue.vx + cue.vy * cue.vy), dx = _targetX - cue.x, dy = _targetY - cue.y;
        double away = dx * dx + dy * dy;
        if (speed > 0.01 && away < _closest)
        {
            _closest = away;
            PassedBy = (cue.vy * dx - cue.vx * dy) / speed;
        }
    }

    private void Finish()
    {
        End.Clear();
        for (int i = 0; i < _balls.Length; i++)
        {
            PoolBall ball = _balls[i];
            if (!PoolBalls.Has(_there, i))
            {
                continue;
            }
            uint bit = PoolBalls.Bit(i);
            bool isDown = ball.Mode == BallMode.Down || (ball.Mode != BallMode.Off && ball.zb <= 0 && ball.z < 0.9 * _body.R);
            if (!isDown && ball.Mode != BallMode.Off && ball.zb <= 0)
            {
                End.Put(i, ball.x, ball.y);
            }
            else if (i == PoolBalls.Cue)
            {
                IsCueGone = true;
            }
            else if (isDown)
            {
                Potted |= bit;
            }
            else
            {
                Off |= bit;
            }
        }
        IsDone = true;
    }
}
