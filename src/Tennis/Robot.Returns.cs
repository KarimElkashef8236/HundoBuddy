using System;

namespace HundoBuddy.Tennis;

/// <summary>A ball comes: where to meet it, where to send it, and which stroke does that.</summary>
internal sealed partial class Robot
{
    private const double Look = 0.004;            // Seconds from one look along the ball's way to the next.
    private const double Soonest = 0.30;          // Seconds after the friend's stroke that it can strike at the earliest.
    private const double OverTable = 0.08;        // Metres behind the end line. Nearer than this the blade would go into the table.
    private const double LowAtTable = 0.15, LowBehind = 0.10, TooLow = -0.35, NearWall = 2.45;
    private const double SmashOver = -0.25, SmashBehind = 0.60; // Metres behind the end line, for a high ball.
    private const double Reaches = 0.15;          // Metres that an arm is longer than the way it runs.
    private const double FastestBat = 14.0;
    private const int Higher = 4, FreeTries = Higher + 4, SmashTries = 5;
    // In one frame. A try took 0.2 ms in the tests, and more in the game. Down to 35 frames a second all of them are done before
    // it moves. Below that it starts a frame late, which is better than one long frame just when you watch the ball.
    private const int TriesAtOnce = 2;

    private enum Plan : byte { None, Aims, Strikes, Leaves }

    private bool _hasBall;
    private Launch _ball;                         // How the ball that it plays now began.
    private double _ballZero;
    private Plan _plan;
    private int _tries;

    // Of the stroke: when, and the ball at that moment.
    private double _meetTime;
    private V3 _meetPlace, _meetSpeed, _meetSpin;
    private bool _isSmash, _isVolley;
    private double _goalX, _goalY, _upFirst, _upSecond, _top, _side;
    private V3 _face, _blade;                     // What it does, mistakes included.
    private double _faceUp, _faceSideways, _tooFast, _misread;

    private void SeeBall(in RobotView view, double shown)
    {
        if (view.Incoming == null || view.Incoming.Start.By == view.Me) // In free play its own ball may come back to it.
        {
            if (_hasBall && !_isAtRest && _strikeAt > shown + 0.04)
            {
                Rest(_shown); // The rally is over.
            }
            _hasBall = false;
            return;
        }
        if (!_hasBall || !IsSame(view.Incoming.Start, _ball) || Math.Abs(view.IncomingZero - _ballZero) > 0.5)
        {
            Expect(view);
        }
        bool isSeen = shown >= _ballZero + SeesAfter;
        for (int i = 0; i < TriesAtOnce && _plan == Plan.Aims; i++)
        {
            Try();
        }
        if (isSeen && _plan != Plan.None && _plan != Plan.Aims)
        {
            Go(Math.Max(_ballZero + SeesAfter, _shown));
            _plan = Plan.None;
        }
    }

    private static bool IsSame(in Launch a, in Launch b) =>
        a.P.x == b.P.x && a.P.y == b.P.y && a.V.x == b.V.x && a.V.y == b.V.y && a.V.z == b.V.z && a.W.y == b.W.y && a.By == b.By;

    /// <summary>A new ball. Everything that is left to chance is decided here, so the frames don't matter.</summary>
    private void Expect(in RobotView view)
    {
        Flight ball = view.Incoming;
        _hasBall = true;
        _ball = ball.Start;
        _ballZero = view.IncomingZero;
        _tries = 0;
        double behind = Between(_skill.Nearest, _skill.Farthest);
        _isVolley = _chance.NextDouble() < Volleys;
        double early = Between(0.03, 0.10);
        ChooseGoal(view);
        _upFirst = Between(_skill.LeastUp, _skill.MostUp);
        _upSecond = Between(_skill.LeastUp, _skill.MostUp);
        _top = Between(_skill.LeastTop, _skill.MostTop);
        _side = Between(-_skill.Side, _skill.Side);
        _faceUp = Normal() * _skill.Face * _errors;
        _faceSideways = Normal() * _skill.Face * _errors;
        _tooFast = Normal() * _skill.Speed * _errors;
        _misread = Normal() * _skill.Misread * Math.Min(1.0, _errors);

        bool isGood = !double.IsNaN(ball.Lands) && (ball.Card == 0 || (ball.Card == 1 && ball.Start.Kind != HitKind.Serve));
        if (isGood)
        {
            _meetTime = _isVolley ? ball.Lands - early : BestTime(ball, behind);
            ball.At(_meetTime, out _meetPlace, out _meetSpeed, out _meetSpin);
            _isSmash = _meetPlace.z > _skill.SmashFrom && _meetPlace.x * _end < Ball.HalfLength + SmashBehind;
            _plan = _meetPlace.z > TooLow ? Plan.Aims : Plan.Leaves;
        }
        else
        {
            // It runs for a ball that goes out, too, and leaves it. Otherwise it would seem to know the future.
            _plan = WhereItPasses(ball) ? Plan.Leaves : Plan.None;
        }
    }

    private void ChooseGoal(in RobotView view)
    {
        double deep = _chance.NextDouble(), wide = _chance.NextDouble(), other = _chance.NextDouble();
        double friend = view.HasFriendBat ? Math.Max(-0.25, Math.Min(0.25, view.FriendBat.y)) : 0.0;
        switch (_level)
        {
            case RobotLevel.KnockUp:
                _goalX = 0.80 + 0.25 * deep;
                _goalY = 0.30 * (wide - 0.5);
                break;
            case RobotLevel.Friendly: // To where the friend can reach it.
                _goalX = 0.75 + 0.35 * deep;
                _goalY = Math.Max(-0.25, Math.Min(0.25, 0.7 * friend + 0.24 * (wide - 0.5)));
                break;
            case RobotLevel.Club:
                _goalX = 0.55 + 0.62 * deep;
                _goalY = 1.12 * (wide - 0.5);
                break;
            default: // Mostly to where the friend isn't.
                bool isLeft = Math.Abs(friend) < 0.1 ? other < 0.5 : friend > 0.0 == other < 0.8;
                _goalX = 0.70 + 0.47 * deep;
                _goalY = (0.25 + 0.31 * wide) * (isLeft ? -1.0 : 1.0);
                break;
        }
        _goalX *= -_end;
    }

    /// <summary>
    /// When to meet a ball after its bounce: a bit behind the end line, or where a short one begins to fall. Not before
    /// anybody could, and not after its second bounce.
    /// </summary>
    private double BestTime(Flight ball, double behind)
    {
        double last = ball.End;
        for (int i = 0; i < ball.EventCount; i++)
        {
            FlightEvent touch = ball.Event(i);
            if (touch.Time > ball.Lands + 1e-6 && touch.What != Mark.Net)
            {
                last = touch.Time;
                break;
            }
        }
        last -= 0.03;
        double first = Math.Max(Soonest, ball.Lands + 0.05), top = 0.0, highest = _skill.SmashFrom;
        for (double time = first; time < last; time += Look)
        {
            ball.At(time, out V3 p, out _, out _);
            double x = p.x * _end - Ball.HalfLength;
            if (p.z > highest && p.z < _skill.Highest && x > SmashOver && x < SmashBehind)
            {
                highest = p.z;
                top = time;
            }
        }
        if (top > 0.0)
        {
            return top; // It waits for a high ball until it hangs in the air.
        }
        for (double time = first; time < last; time += Look)
        {
            ball.At(time, out V3 p, out V3 v, out _);
            double x = p.x * _end - Ball.HalfLength;
            bool isLow = v.z < 0.0 && p.z < (x < OverTable ? LowAtTable : LowBehind);
            if (isLow || x > behind && p.z < _skill.Highest || p.x * _end > NearWall)
            {
                return time;
            }
        }
        return Math.Max(last, ball.Lands + 0.01);
    }

    private bool WhereItPasses(Flight ball)
    {
        for (double time = 0.0; time < ball.End; time += 4.0 * Look)
        {
            ball.At(time, out _meetPlace, out _meetSpeed, out _meetSpin);
            if (_meetPlace.x * _end > Ball.HalfLength + 0.3)
            {
                _meetTime = time;
                return true;
            }
        }
        return false;
    }

    // ---------- Which stroke ----------

    /// <summary>One idea for a ball: does it land, and is there a stroke for it?</summary>
    private void Try()
    {
        int k = _tries++;
        double up, top = _top, side = _side, goalX = _goalX, goalY = _goalY;
        if (_isSmash && k < SmashTries)
        {
            up = -2.4 + 0.8 * k; // The hardest one first.
            top = 5.0 + 0.2 * _top;
            side = 0.0;
        }
        else
        {
            k -= _isSmash ? SmashTries : 0;
            if (k < 2)
            {
                up = k == 0 ? _upFirst : _upSecond;
            }
            else if (k < Higher + 2)
            {
                up = _skill.MostUp + 0.35 * (k - 2); // As flat as the net allows.
            }
            else
            {
                up = k == Higher + 2 ? 3.0 : 4.5;    // Just back over the net.
                top = 3.0;
                side = 0.0;
                goalX = -0.8 * _end;
                goalY = 0.3 * _goalY;
            }
            if (k >= FreeTries)
            {
                _plan = Plan.Leaves; // No stroke brings this one back.
                return;
            }
        }
        // A ball that is still over the table is pushed back. There is no room for a swing from below.
        if (!_isSmash && _meetPlace.x * _end < Ball.HalfLength + OverTable && _level >= RobotLevel.Club)
        {
            top = Math.Min(top, 0.4 * _top - 10.0);
        }
        V3 spin = new V3(0, -_end * top, side) * (2.0 * Math.PI);
        if (!Aim.Solve(_meetPlace, spin, up, goalX, goalY, out V3 wanted) || -_end * wanted.x < 2.0 || -_end * wanted.x > _skill.Fastest
            || Flight.CardOf(new Launch { P = _meetPlace, V = wanted, W = spin, By = _me }, false, out _) != 0
            || !Aim.BatFor(Stroke.BatOf(Bat), _meetSpeed, _meetSpin * (1.0 + _misread), wanted, spin.y, spin.z, out _face, out _blade)
            || _blade.Len > FastestBat)
        {
            return;
        }
        _face = Tilted(_face, _faceUp, _faceSideways);
        _blade *= (1.0 + _tooFast) / Stroke.Share(Bat, _help);
        _plan = Plan.Strikes;
    }

    /// <summary>A direction turned up and to the side, in degrees.</summary>
    private static V3 Tilted(V3 n, double up, double sideways)
    {
        const double radians = Math.PI / 180.0;
        double height = Math.Atan2(n.z, Math.Sqrt(n.x * n.x + n.y * n.y)) + up * radians, along = Math.Atan2(n.y, n.x) + sideways * radians;
        return new V3(Math.Cos(height) * Math.Cos(along), Math.Cos(height) * Math.Sin(along), Math.Sin(height));
    }

    // ---------- The movement ----------

    private void Go(double start)
    {
        double at = _ballZero + _meetTime, time = at - start;
        _isAtRest = false;
        _strikeAt = at;
        _arm.At(start, out V3 from, out _);
        if (_plan == Plan.Strikes && time > 0.05)
        {
            double run = _isVolley ? 9.0 : _skill.Runs * RobotArm.TimeToGo(time) + Reaches * Math.Min(1.0, time / 0.3);
            V3 place = Within(from, V3.Add(_meetPlace, _face, -Swing.Reach), run);
            _arm.Strike(start, place, _blade, Hold(_face, _meetPlace.y), at);
            return;
        }
        // Beside the ball's way, so that it doesn't touch it.
        double aside = _meetPlace.y > 0.0 ? -0.35 : 0.35;
        var beside = new V3(_meetPlace.x + 0.1 * _end, _meetPlace.y + aside, Math.Max(-0.3, Math.Min(0.9, _meetPlace.z)));
        double most = _skill.Runs * Math.Max(0.35, time);
        _arm.MoveTo(start, Within(from, beside, most), Hold(new V3(-_end, 0, 0), beside.y), start + Math.Max(0.35, time));
    }

    private static V3 Within(V3 from, V3 to, double most)
    {
        V3 way = to - from;
        double length = way.Len;
        return length > most ? V3.Add(from, way, most / length) : to;
    }

    /// <summary>The bat as an arm holds it: forehand on its right, with the red side, and backhand on its left.</summary>
    private Rot Hold(V3 face, double y)
    {
        bool isForehand = y * Right.y > -0.1;
        V3 tip = Right * (isForehand ? 1.0 : -1.0) + new V3(0, 0, 0.35);
        return RobotArm.Facing(face, tip, isForehand);
    }
}
