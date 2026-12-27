using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>What is drawn on the cloth. Off: nothing. Path shows where the balls go, from the real physics.</summary>
internal enum LineHelp : byte { Off, CueLine, Path }

/// <summary>The three big buttons.</summary>
internal enum HelpSet : byte { Off, Normal, Easy }

/// <summary>What to draw on the cloth for the player who aims.</summary>
internal struct AimPicture
{
    public bool IsThere;
    /// <summary>From the cue ball along the axis of the cue to where the cue ball will be at the first contact.</summary>
    public V3 From, To;
    /// <summary>The ball that is hit first, or -1 for a cushion.</summary>
    public int Ball;
    /// <summary>It isn't on. The ring is red then.</summary>
    public bool IsWrongBall;
    /// <summary>How many points of the two ways hold something. The cue ball's only with <see cref="LineHelp.Path"/>.</summary>
    public int BallPoints, CuePoints;
}

/// <summary>
/// The lines on the cloth. The cue line is plain geometry: the axis of the cue, the ball at its end, and straight on the
/// way of the ball that is hit. With side spin and speed all of that goes a little elsewhere. That is for the players to
/// learn, and only the path shows it. The path is worked out with a small physics of its own, a few steps a picture,
/// so it follows a turning cue about a tenth of a second late.
/// </summary>
internal sealed class PoolAids
{
    internal const int Points = 16;

    private static double _ballWay = 0.5, _cueWay = 0.3;       // Metres.
    private static int _steps = 40, _first = 60;               // Of the physics in a picture, and more in the one that begins.
    private static double _longest = 6.0;                      // Seconds of a shot. A soft one never gets there.
    private static double _turned = 0.0005, _moved = 0.0003, _faster = 0.03; // What makes it another shot: radians, metres, part of the speed.

    /// <summary>0.5 m of the ball that is hit, and 0.3 m of the cue ball after that.</summary>
    public readonly V3[] BallWay = new V3[Points], CueWay = new V3[Points];

    private readonly PoolBall[] _balls = new PoolBall[PoolBalls.Most];
    private readonly CueStick _stick = new(8);
    private readonly PoolLayout _layout = new();
    private readonly V3[] _nextBall = new V3[Points], _nextCue = new V3[Points];

    private TableBody _body;
    private PoolSim _sim;
    private bool _isWorking, _isKnown;
    private int _ballPoints, _cuePoints, _nextBalls, _nextCues, _hit, _heard;
    private double _ballGone, _cueGone;
    private V3 _ballAt, _cueAt;

    // The shot that is worked on, or that is drawn.
    private V3 _way;
    private double _side, _high, _speed, _friction;
    private CueKind _cue;

    public PoolAids()
    {
        for (int i = 0; i < _balls.Length; i++)
        {
            _balls[i] = new PoolBall { Id = i };
        }
    }

    /// <summary>Nothing from before is drawn any more: another table, or the balls have rolled.</summary>
    public void Restart()
    {
        _isWorking = _isKnown = false;
        _ballPoints = _cuePoints = 0;
    }

    /// <param name="on">Balls that may be hit first.</param>
    /// <param name="speed">m/s that the path is worked out for: of the last trial strokes, 2 at first.</param>
    public void Step(LineHelp help, in CueView cue, CueScene scene, ClothSpeed cloth, uint on, double speed, out AimPicture picture)
    {
        picture = new AimPicture { Ball = -1 };
        double radius = scene.Table.Radius;
        bool isAimed = (cue.State is CueState.Planted or CueState.OnRest) && cue.Side * cue.Side + cue.High * cue.High < radius * radius && scene.Rolls == null
            && PoolBalls.Has(scene.Layout.On, PoolBalls.Cue);
        double level = Math.Sqrt(cue.Way.x * cue.Way.x + cue.Way.y * cue.Way.y);
        if (help == LineHelp.Off || !isAimed || level < 1e-3)
        {
            Restart();
            return;
        }
        double x = cue.Way.x / level, y = cue.Way.y / level, fromX = scene.Layout.XOf(PoolBalls.Cue), fromY = scene.Layout.YOf(PoolBalls.Cue);
        double away = First(scene.Table, scene.Layout, fromX, fromY, x, y, out picture.Ball);
        picture.IsThere = true;
        picture.From = new V3(fromX, fromY, scene.Table.Radius);
        picture.To = new V3(fromX + away * x, fromY + away * y, scene.Table.Radius);
        picture.IsWrongBall = picture.Ball >= 0 && !PoolBalls.Has(on, picture.Ball);
        if (help != LineHelp.Path)
        {
            Restart();
            picture.BallPoints = StraightOn(scene, picture.Ball, picture.To);
            return;
        }
        Work(cue, scene, cloth, Math.Max(0.1, Math.Min(speed, PoolStrike.Fastest)));
        picture.BallPoints = _ballPoints;
        picture.CuePoints = _cuePoints;
    }

    /// <summary>How far the cue ball goes until it meets a ball or the nose of a cushion.</summary>
    /// <param name="ball">The nearest one on the way, or -1.</param>
    internal static double First(TablePlan table, PoolLayout layout, double fromX, double fromY, double x, double y, out int ball)
    {
        ball = -1;
        double radius = table.Radius, away = 100;
        for (int i = 1; i < PoolBalls.Most; i++)
        {
            double dx = layout.XOf(i) - fromX, dy = layout.YOf(i) - fromY, along = dx * x + dy * y, aside = dx * y - dy * x;
            double square = 4 * radius * radius - aside * aside;
            if (!PoolBalls.Has(layout.On, i) || along <= 0 || square <= 0)
            {
                continue;
            }
            double until = Math.Max(0, along - Math.Sqrt(square)); // Below 0 they touch already.
            if (until < away)
            {
                away = until;
                ball = i;
            }
        }
        double cushion = Math.Max(0, Math.Min(ToWall(fromX, x, 0.5 * table.Length - radius), ToWall(fromY, y, 0.5 * table.Width - radius)));
        if (cushion < away)
        {
            ball = -1;
            away = cushion;
        }
        return away;
    }

    /// <summary>The hit ball goes away from where the cue ball is at that moment, until something is in its way.</summary>
    private int StraightOn(CueScene scene, int ball, V3 from)
    {
        if (ball < 0)
        {
            return 0;
        }
        var at = new V3(scene.Layout.XOf(ball), scene.Layout.YOf(ball), scene.Table.Radius);
        V3 way = at - from;
        if (way.Len < 1e-6)
        {
            return 0;
        }
        way *= 1 / way.Len;
        double piece = _ballWay / (Points - 1), away = First(scene.Table, scene.Layout, at.x, at.y, way.x, way.y, out _);
        int points = 1 + (int)Math.Min(Points - 1, away / piece);
        for (int i = 0; i < points; i++)
        {
            BallWay[i] = V3.Add(at, way, i * piece);
        }
        return points;
    }

    private static double ToWall(double from, double way, double wall) => Math.Abs(way) < 1e-9 ? 100 : ((way > 0 ? wall : -wall) - from) / way;

    // ---------- The path ----------

    private void Work(in CueView cue, CueScene scene, ClothSpeed cloth, double speed)
    {
        TableBody body = TableBodies.Of(scene.Table.Kind, cloth);
        bool isOther = _body != body || !IsSame(scene.Layout);
        if (isOther)
        {
            Restart(); // The balls lie elsewhere, so the drawn ways are wrong and not only late.
        }
        // What is worked on is always worked out to its end, or a cue that turns all the time would never show anything.
        bool isNew = isOther || !_isKnown || (cue.Way - _way).Len > _turned || Math.Abs(cue.Side - _side) > _moved || Math.Abs(cue.High - _high) > _moved
            || Math.Abs(speed - _speed) > _faster * _speed || scene.Cue != _cue || scene.Friction != _friction;
        int steps = _steps;
        if (!_isWorking && isNew)
        {
            Begin(cue, scene, body, speed);
            steps = _first;
        }
        for (; steps > 0 && _isWorking; steps--)
        {
            bool goesOn = _sim.Step();
            Look();
            bool isLong = _hit < 0 ? _nextCues >= Points : _nextCues >= Points && _nextBalls >= Points;
            if (!goesOn || isLong || _sim.Tick * PoolSim.TickTime > _longest)
            {
                _isWorking = false;
                _isKnown = true;
                Array.Copy(_nextBall, BallWay, Points);
                Array.Copy(_nextCue, CueWay, Points);
                _ballPoints = _nextBalls;
                _cuePoints = _nextCues;
            }
        }
    }

    private bool IsSame(PoolLayout layout)
    {
        bool isSame = layout.On == _layout.On;
        for (int i = 0; i < PoolBalls.Most && isSame; i++)
        {
            isSame = !PoolBalls.Has(layout.On, i) || (layout.X[i] == _layout.X[i] && layout.Y[i] == _layout.Y[i]);
        }
        return isSame;
    }

    private void Begin(in CueView cue, CueScene scene, TableBody body, double speed)
    {
        if (_body != body)
        {
            _body = body;
            _sim = new PoolSim(body); // Only when the table has been changed.
        }
        _layout.CopyFrom(scene.Layout);
        (_way, _side, _high, _speed, _cue, _friction) = (cue.Way, cue.Side, cue.High, speed, scene.Cue, scene.Friction);
        for (int i = 0; i < _balls.Length; i++)
        {
            PoolBall ball = _balls[i];
            ball.x = _layout.XOf(i);
            ball.y = _layout.YOf(i);
            ball.z = body.R;
            ball.vx = ball.vy = ball.vz = ball.wx = ball.wy = ball.wz = ball.zb = 0;
            ball.Mode = PoolBalls.Has(_layout.On, i) ? BallMode.Rest : BallMode.Off;
            ball.Pocket = -1;
            ball.Still = ball.Hung = 0;
        }
        PoolSim.Loosen(body, _balls);
        PoolStrike.Round(cue.Way, speed, cue.Side, cue.High, scene.Cue, false, scene.Friction).ToStick(_stick, scene.Table.Kind, body, _balls[PoolBalls.Cue]);
        _sim.Start(_balls, _stick);
        _hit = -1;
        _nextBalls = _nextCues = _heard = 0;
        _isWorking = true;
        _isKnown = false;
    }

    /// <summary>Whether something has been met, and where the two balls are now.</summary>
    private void Look()
    {
        if (_sim.Stick != null && _stick.Touches > 0 && !_stick.Touch)
        {
            _sim.Stick = null; // The tip has let go of the ball.
        }
        PoolBall cue = _balls[PoolBalls.Cue];
        for (; _heard < _sim.NoteCount; _heard++)
        {
            ref ShotNote note = ref _sim.Notes[_heard];
            bool isBall = note.Kind == NoteKind.Ball && (note.A == PoolBalls.Cue || note.B == PoolBalls.Cue);
            if (isBall && _hit < 0)
            {
                _hit = note.A == PoolBalls.Cue ? note.B : note.A;
                Mark(_nextBall, ref _nextBalls, new V3(_layout.XOf(_hit), _layout.YOf(_hit), _body.R), ref _ballAt, ref _ballGone);
            }
            if (_nextCues == 0 && (isBall || (note.Kind == NoteKind.Cushion && note.A == PoolBalls.Cue)))
            {
                Mark(_nextCue, ref _nextCues, new V3(cue.x, cue.y, _body.R), ref _cueAt, ref _cueGone);
            }
        }
        if (_nextCues > 0 && cue.Mode < BallMode.Down)
        {
            Trace(_nextCue, ref _nextCues, new V3(cue.x, cue.y, _body.R), ref _cueAt, ref _cueGone, _cueWay / (Points - 1));
        }
        if (_hit >= 0 && _balls[_hit].Mode < BallMode.Down)
        {
            Trace(_nextBall, ref _nextBalls, new V3(_balls[_hit].x, _balls[_hit].y, _body.R), ref _ballAt, ref _ballGone, _ballWay / (Points - 1));
        }
    }

    private static void Mark(V3[] way, ref int points, V3 place, ref V3 at, ref double gone)
    {
        way[0] = at = place;
        points = 1;
        gone = 0;
    }

    /// <summary>A point for each piece of the way, wherever between two steps it was.</summary>
    private static void Trace(V3[] way, ref int points, V3 place, ref V3 at, ref double gone, double piece)
    {
        double step = (place - at).Len, done = 0;
        while (points < Points && gone + step - done >= piece)
        {
            done += piece - gone;
            gone = 0;
            way[points++] = V3.Add(at, place - at, done / step);
        }
        gone += step - done;
        at = place;
    }
}
