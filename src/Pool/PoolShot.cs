using System;

namespace HundoBuddy.Pool;

/// <summary>
/// One shot, step by step: where the balls lay, the strike, and every further touch of the tip at its own millisecond.
/// Nothing else has a say in how it goes, so whoever has the same numbers gets the same shot, bit for bit.
///
/// It can keep its state on the way and go back to it, because a touch is only known when it has been seen, and the shot
/// has been worked out far beyond it by then.
/// </summary>
internal sealed class PoolShot
{
    private const int Count = PoolBalls.Most, Numbers = 10, Wholes = 4;
    private const int Between = 10;                             // Ticks from one kept state to the next.
    private const int Slots = PoolTouch.Latest / Between + 2;   // Enough for the latest touch that can be sent.

    public readonly PoolBall[] Balls = new PoolBall[Count];

    private readonly CueStick _stick = new(8);

    // What is kept: for each slot the tick, the notes, the touches and the pictures of the film until then, and for each
    // ball what it does.
    private readonly int[] _ticks, _notes, _touches, _pictures, _wholes;
    private readonly double[] _numbers;
    private int _kept;

    private TableSize _table;
    private TableBody _body;
    private PoolStrike _strike;
    private bool _isStrike; // The stick is still that of the strike and not of a later touch.
    private int _next;

    /// <param name="keeps">It will be asked to go back.</param>
    public PoolShot(bool keeps)
    {
        for (int i = 0; i < Count; i++)
        {
            Balls[i] = new PoolBall { Id = i };
        }
        int slots = keeps ? Slots : 0;
        _ticks = new int[slots];
        _notes = new int[slots];
        _touches = new int[slots];
        _pictures = new int[slots];
        _wholes = new int[slots * Count * Wholes];
        _numbers = new double[slots * Count * Numbers];
    }

    public PoolSim Sim { get; private set; }

    /// <summary>Seconds since the start.</summary>
    public double Time => Sim == null ? 0 : Sim.Tick * PoolSim.TickTime;

    /// <summary>How often the tip has met the cue ball until now.</summary>
    public int Touches => _stick.Touches;

    /// <summary>The tip has slipped off the ball at the strike.</summary>
    public bool IsMiscue { get; private set; }

    public void Start(TableSize table, TableBody body, PoolLayout from, in PoolStrike strike)
    {
        if (_body != body)
        {
            _body = body;
            Sim = new PoolSim(body); // Only when the table has been changed.
        }
        _table = table;
        _strike = strike;
        for (int i = 0; i < Count; i++)
        {
            PoolBall ball = Balls[i];
            ball.x = from.XOf(i);
            ball.y = from.YOf(i);
            ball.z = body.R;
            ball.vx = ball.vy = ball.vz = ball.wx = ball.wy = ball.wz = ball.zb = 0;
            ball.Mode = PoolBalls.Has(from.On, i) ? BallMode.Rest : BallMode.Off;
            ball.Pocket = -1;
            ball.Still = ball.Hung = 0;
        }
        PoolSim.Loosen(body, Balls);
        strike.ToStick(_stick, table, body, Balls[PoolBalls.Cue]);
        Sim.Start(Balls, _stick);
        _isStrike = true;
        IsMiscue = false;
        _next = _kept = 0;
    }

    /// <summary>One step. False when all balls lie still and no touch is to come.</summary>
    /// <param name="touches">In the order of <see cref="PoolTouch.CompareTo"/>.</param>
    public bool Step(PoolTouch[] touches, int count)
    {
        int most = PoolSim.MaxStep;
        for (; _next < count; _next++)
        {
            int wait = touches[_next].Time - Sim.Tick;
            if (wait > 0)
            {
                most = Math.Min(most, wait);
                break;
            }
            Lay(in touches[_next]);
        }
        LetGo();
        if (Sim.Step(most))
        {
            return true;
        }
        // Everything lies still. A hand that goes on very slowly comes after the ball has stopped, and pushes it again.
        while (_next < count && (touches[_next].Speed == 0 || Balls[PoolBalls.Cue].Mode >= BallMode.Down))
        {
            _next++;
        }
        if (_next < count)
        {
            Sim.Tick = touches[_next].Time;
        }
        return _next < count;
    }

    private void Lay(in PoolTouch touch)
    {
        PoolBall ball = Balls[PoolBalls.Cue];
        int before = _stick.Touches;
        // The strike comes first, and a touch that isn't over yet can't begin again.
        if (before == 0 || ball.Mode >= BallMode.Down || (Sim.Stick != null && _stick.Touch))
        {
            return;
        }
        LetGoOfStrike();
        _strike.ToStick(_stick, _table, _body, ball, in touch);
        _stick.Touches = before;
        _isStrike = false;
        Sim.Stick = _stick;
    }

    /// <summary>
    /// Once the tip has let go of the ball, the stick goes through everything, or it would be hit a second time by a
    /// stroke that only goes on. With <see cref="PoolStrike.HasSecondTouch"/> that of the strike stays solid to its end.
    /// </summary>
    private void LetGo()
    {
        bool hasMet = _stick.First >= 0 && !_stick.Touch, isOver = Time >= _stick.End;
        if (Sim.Stick != null && (isOver || (hasMet && !(_isStrike && _strike.HasSecondTouch))))
        {
            LetGoOfStrike();
            Sim.Stick = null;
        }
    }

    private void LetGoOfStrike()
    {
        if (_isStrike)
        {
            IsMiscue = _stick.Miscue;
        }
    }

    // ---------- Going back ----------

    /// <summary>It is time to keep the state, and it can be kept: nothing is in the middle of a contact.</summary>
    public bool WantsToKeep => _kept < _ticks.Length && Sim.Stick == null && Sim.IsCalm && Sim.Tick <= PoolTouch.Latest
        && (_kept == 0 || Sim.Tick >= _ticks[_kept - 1] + Between);

    /// <param name="pictures">Of the film until now. Given back by <see cref="GoBack"/>.</param>
    public void Keep(int pictures)
    {
        _ticks[_kept] = Sim.Tick;
        _notes[_kept] = Sim.NoteCount;
        _touches[_kept] = _stick.Touches;
        _pictures[_kept] = pictures;
        for (int i = 0, n = _kept * Count * Numbers, w = _kept * Count * Wholes; i < Count; i++, n += Numbers, w += Wholes)
        {
            PoolBall ball = Balls[i];
            _numbers[n] = ball.x;
            _numbers[n + 1] = ball.y;
            _numbers[n + 2] = ball.z;
            _numbers[n + 3] = ball.vx;
            _numbers[n + 4] = ball.vy;
            _numbers[n + 5] = ball.vz;
            _numbers[n + 6] = ball.wx;
            _numbers[n + 7] = ball.wy;
            _numbers[n + 8] = ball.wz;
            _numbers[n + 9] = ball.zb;
            _wholes[w] = (int)ball.Mode;
            _wholes[w + 1] = ball.Pocket;
            _wholes[w + 2] = ball.Still;
            _wholes[w + 3] = ball.Hung;
        }
        _kept++;
    }

    /// <summary>
    /// Back to the last kept state that is not later than this touch. The touches before it are in that state already.
    /// </summary>
    /// <param name="pictures">Of the film until then.</param>
    /// <returns>False when it has to begin again: no state is as old as that.</returns>
    public bool GoBack(int tick, PoolTouch[] touches, int count, out int pictures)
    {
        while (_kept > 0 && _ticks[_kept - 1] > tick)
        {
            _kept--;
        }
        pictures = _kept > 0 ? _pictures[_kept - 1] : 0;
        if (_kept == 0)
        {
            return false;
        }
        int slot = _kept - 1;
        for (int i = 0, n = slot * Count * Numbers, w = slot * Count * Wholes; i < Count; i++, n += Numbers, w += Wholes)
        {
            PoolBall ball = Balls[i];
            ball.x = _numbers[n];
            ball.y = _numbers[n + 1];
            ball.z = _numbers[n + 2];
            ball.vx = _numbers[n + 3];
            ball.vy = _numbers[n + 4];
            ball.vz = _numbers[n + 5];
            ball.wx = _numbers[n + 6];
            ball.wy = _numbers[n + 7];
            ball.wz = _numbers[n + 8];
            ball.zb = _numbers[n + 9];
            ball.Mode = (BallMode)_wholes[w];
            ball.Pocket = _wholes[w + 1];
            ball.Still = _wholes[w + 2];
            ball.Hung = _wholes[w + 3];
        }
        Sim.GoTo(_ticks[slot], _notes[slot]);
        Sim.Stick = null;
        _stick.Clear();
        _stick.Touches = _touches[slot];
        _isStrike = false;
        _next = 0;
        while (_next < count && touches[_next].Time < Sim.Tick)
        {
            _next++;
        }
        return true;
    }
}
