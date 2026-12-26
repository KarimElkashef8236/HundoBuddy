using System;

namespace HundoBuddy.Tennis;

/// <summary>One smooth movement: from a place and speed to another, without a jerk at either end.</summary>
internal struct Glide
{
    private V3 _from, _speed, _third, _fourth, _fifth; // A curve of the fifth degree over the part of the time that is over.
    private double _start, _length;

    public Glide(double start, V3 from, V3 speed, double end, V3 to, V3 speedThen)
    {
        _start = start;
        _length = Math.Max(1e-3, end - start);
        _from = from;
        _speed = speed * _length;
        V3 way = to - from, then = speedThen * _length;
        _third = way * 10.0 - _speed * 6.0 - then * 4.0;
        _fourth = way * -15.0 + _speed * 8.0 + then * 7.0;
        _fifth = way * 6.0 - _speed * 3.0 - then * 3.0;
    }

    public double End => _start + _length;

    /// <summary>Before its start and after its end it stands where it begins and ends.</summary>
    public void At(double time, out V3 place, out V3 speed)
    {
        double u = (time - _start) / _length;
        bool isOver = u < 0.0 || u > 1.0;
        u = u > 0.0 ? (u < 1.0 ? u : 1.0) : 0.0;
        double uu = u * u;
        place = _from + _speed * u + (_third + _fourth * u + _fifth * uu) * (uu * u);
        speed = isOver || !(_length > 0.0) ? default : (_speed + (_third * 3.0 + _fourth * (4.0 * u) + _fifth * (5.0 * uu)) * uu) * (1.0 / _length);
    }
}

/// <summary>
/// The computer player's arm. It knows where the bat is at any moment, whatever the pictures come at, so the computer plays
/// the same at 36 and at 120 pictures a second.
///
/// A stroke has two movements on top of each other. The body goes to the ball and stands there. On top of that the arm goes
/// back, swings forward and through. A stroke that comes from too short a way would still get faster while it meets the
/// ball, and then the ball would get another speed at each rate of pictures. So the arm goes back just as far as it needs
/// for a swing that has become even when it meets the ball.
/// </summary>
internal sealed class RobotArm
{
    private const double EvenShare = 0.6;    // Of speed times time: this way back leaves no jerk at the ball.
    private const double LongestSwing = 0.22, LongestWayBack = 0.65, ThroughFor = 0.15;
    private const double BackFor = 0.30;     // It takes this long to go back, when there is time.
    private const double StandsBefore = 0.08, FaceStandsBefore = 0.09;

    // It goes round the table, so high above it. But not so close to a stroke (seconds) that the stroke gets bent.
    private const double Clear = 0.10, StraightBefore = 0.06, LiftsBefore = 0.08, StraightAfter = 0.03, LiftsAfter = 0.05;

    private Glide _body, _back, _forward, _through;
    private double _swingAt, _strikeAt = double.NegativeInfinity;
    private bool _swings;
    private Rot _wayFrom = Rot.None;
    private V3 _turn;                        // From _wayFrom to where it ends.
    private double _turnStart, _turnEnd;

    /// <summary>When the last movement is over.</summary>
    public double End => _swings ? _through.End : _body.End;

    public void Stand(double time, V3 place, Rot way)
    {
        _body = new Glide(time, place, default, time, place, default);
        _swings = false;
        _wayFrom = way;
        _turn = default;
        _turnStart = _turnEnd = time;
    }

    /// <summary>Goes somewhere and stops there.</summary>
    public void MoveTo(double start, V3 place, Rot way, double end)
    {
        V3 from = From(start, out V3 speed);
        TurnTo(start, way, start + 0.8 * (end - start));
        _body = new Glide(start, from, speed, end, place, default);
        _swings = false;
    }

    /// <summary>How much of the time before a stroke is left for getting to the ball.</summary>
    public static double TimeToGo(double whole) => whole - Math.Min(StandsBefore, 0.25 * whole);

    /// <summary>A stroke: at one moment the middle of the blade is at a place, has a speed and faces some way.</summary>
    public void Strike(double start, V3 place, V3 speed, Rot way, double at)
    {
        V3 from = From(start, out V3 speedNow);
        double whole = Math.Max(0.02, at - start);
        double swing = Math.Min(0.6 * whole, Math.Min(LongestSwing, LongestWayBack / (EvenShare * Math.Max(0.1, speed.Len))));
        TurnTo(start, way, at - Math.Min(FaceStandsBefore, 0.3 * whole));
        _body = new Glide(start, from, speedNow, start + TimeToGo(whole), place, default);
        _swings = true;
        _strikeAt = at;
        _swingAt = at - swing;
        V3 back = speed * (-EvenShare * swing);
        _back = new Glide(Math.Max(start, _swingAt - BackFor), default, default, _swingAt, back, default);
        _forward = new Glide(_swingAt, back, default, at, default, speed);
        // A stroke that goes down has less room.
        double through = speed.z < 0.0 ? Math.Max(0.06, Math.Min(ThroughFor, (place.z - Clear) / (-EvenShare * speed.z))) : ThroughFor;
        _through = new Glide(at, default, speed, at + through, speed * (EvenShare * through), default);
    }

    public void At(double time, out V3 place, out Rot way)
    {
        double fromStroke = time - _strikeAt;
        place = RoundTable(PathAt(time), fromStroke < 0.0 ? (-fromStroke - StraightBefore) / LiftsBefore : (fromStroke - StraightAfter) / LiftsAfter);
        double u = _turnEnd > _turnStart ? (time - _turnStart) / (_turnEnd - _turnStart) : 1.0;
        u = u > 0.0 ? (u < 1.0 ? u : 1.0) : 0.0;
        way = Rot.FromVector(_turn * (u * u * (3.0 - 2.0 * u))).After(_wayFrom).Even();
    }

    private V3 PathAt(double time)
    {
        _body.At(time, out V3 place, out _);
        if (_swings)
        {
            V3 offset;
            if (time < _swingAt)
            {
                _back.At(time, out offset, out _);
            }
            else if (time < _strikeAt)
            {
                _forward.At(time, out offset, out _);
            }
            else
            {
                _through.At(time, out offset, out _);
            }
            place += offset;
        }
        else if (time > _body.End)
        {
            place += Sway(time, time - _body.End);
        }
        return place;
    }

    // Higher where it would go through the table: over it or close to it. share: 0 at a stroke, 1 and more away from it.
    private static V3 RoundTable(V3 p, double share)
    {
        double u = Math.Max(0.0, Math.Min(1.0, share));
        double beside = Math.Max(0.0, Math.Max(Math.Abs(p.x) - Ball.HalfLength, Math.Abs(p.y) - Ball.HalfWidth) - 0.05);
        double least = Clear - 6.0 * beside * beside, over = p.z - least;
        double larger = least + 0.5 * (over + Math.Sqrt(over * over + 0.004)); // Of the two, without a corner.
        p.z += u * u * (3.0 - 2.0 * u) * (larger - p.z);
        return p;
    }

    // Where the bat is when a new movement begins, and how fast.
    private V3 From(double time, out V3 speed)
    {
        const double Half = 0.0005;
        speed = (PathAt(time + Half) - PathAt(time - Half)) * (0.5 / Half);
        return PathAt(time);
    }

    // Nobody who waits stands like a statue.
    private static V3 Sway(double time, double waited)
    {
        double u = Math.Min(1.0, waited), size = 0.012 * u * u * (3.0 - 2.0 * u);
        return new V3(size * Math.Sin(2.3 * time), size * Math.Sin(3.1 * time + 1.0), size * Math.Sin(4.3 * time + 2.0));
    }

    private void TurnTo(double start, Rot way, double end)
    {
        At(start, out _, out Rot now);
        _wayFrom = now;
        _turn = way.After(now.Back()).ToVector();
        _turnStart = start;
        _turnEnd = Math.Max(start, end);
    }

    /// <summary>A blade that faces one way with its red or its black side, and whose tip points about another way.</summary>
    /// <param name="face">Out of the side that strikes. Length 1.</param>
    /// <param name="tip">Any length. Not along the face.</param>
    public static Rot Facing(V3 face, V3 tip, bool isRed)
    {
        V3 x = face * (isRed ? 1.0 : -1.0), z = V3.Add(tip, x, -V3.Dot(tip, x));
        double length = z.Len;
        z = length > 1e-6 ? z * (1.0 / length) : Math.Abs(x.z) < 0.9 ? Facing(face, new V3(0, 0, 1), isRed).Turn(new V3(0, 0, 1)) : new V3(1, 0, 0);
        V3 y = V3.Cross(z, x);
        return FromAxes(x, y, z);
    }

    // The turning that brings the three axes to these three directions.
    private static Rot FromAxes(V3 x, V3 y, V3 z)
    {
        double w = 1.0 + x.x + y.y + z.z, a = 1.0 + x.x - y.y - z.z, b = 1.0 - x.x + y.y - z.z, c = 1.0 - x.x - y.y + z.z;
        // The largest of the four has the least error.
        Rot way = w >= a && w >= b && w >= c ? new Rot(y.z - z.y, z.x - x.z, x.y - y.x, w)
            : a >= b && a >= c ? new Rot(a, x.y + y.x, z.x + x.z, y.z - z.y)
            : b >= c ? new Rot(x.y + y.x, b, y.z + z.y, z.x - x.z)
            : new Rot(z.x + x.z, y.z + z.y, c, x.y - y.x);
        return way.Even();
    }
}
