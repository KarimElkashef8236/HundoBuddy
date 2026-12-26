using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// Turns the friend's stamps into my shown time and his poses into one for this frame.
///
/// No clock is shared. His packets usually arrive the same time after their stamp, so the middle of the last ones tells
/// where his time lies in mine, however far the two clocks are apart. His bat is shown in that time, without a wait on
/// top: between two packets on a curve, past the newest one with its own speed for a moment.
/// </summary>
internal sealed class FriendTime
{
    private const int Poses = 8, Balls = 4;
    /// <summary>A stamp that is so much older than the last one: his clock started anew.</summary>
    private const double NewClock = 1.0;
    private const double LongAgo = 4.0;
    private const double FadesAfter = 0.5;
    /// <summary>Packets that are further apart than this say nothing about the way between them.</summary>
    private const double LongGap = 0.1;
    private const double PullFor = 0.080, MostPull = 0.15;
    /// <summary>The ball touches when its centre is this far from the middle of the blade, which is an ellipse.</summary>
    private const double Touch = 0.027, HalfAcross = 0.075, HalfLong = 0.079;
    /// <summary>What a hit usually takes on top, until enough of them were seen.</summary>
    private const double FirstUsual = 0.008;
    private const int FirstUsuals = 5;

    private struct Knot
    {
        public double Time; // his
        public BatPose Pose;
    }

    private struct BallStart
    {
        public byte N;
        public double Time; // his
    }

    private readonly Knot[] _knots = new Knot[Poses];
    private readonly BallStart[] _balls = new BallStart[Balls];
    private readonly Middle _offsets = new(32), _lateness = new(20);
    private int _count, _nextBall;
    private uint _stamp;
    private double _his, _heard; // his time of the last stamp, and when it came in mine
    private double _offset;
    private byte _lateOf;
    private double _late;
    private double _pulledAt = double.NegativeInfinity;
    private V3 _pull;

    public bool HasOffset => _count > 0;

    /// <summary>With every packet of the stream. One that comes twice or after a newer one is left out.</summary>
    public void Take(double shownNow, in StreamHead head, in BatMessage bat)
    {
        double since = _count == 0 ? 0.0 : Codec.Since(head.Stamp, _stamp);
        if (since <= -NewClock)
        {
            Clear();
            since = 0.0;
        }
        if (_count == 0)
        {
            Clear();
            _his = 0.0;
        }
        else if (since <= 0.0)
        {
            return;
        }
        _his += since;
        _stamp = head.Stamp;
        _heard = shownNow;
        _offsets.Add(shownNow - _his);
        _offset = _offsets.MiddleHalf;
        Push(bat);
        if (head.N != 0 && head.BallAge < LongAgo && !TryFindBall(head.N, out _))
        {
            _balls[_nextBall] = new BallStart { N = head.N, Time = _his - head.BallAge };
            _nextBall = (_nextBall + 1) % Balls;
        }
    }

    /// <summary>His stamp as my shown time. Without a packet yet: now.</summary>
    public double Mine(uint stamp, double shownNow) => HasOffset ? _his + Codec.Since(stamp, _stamp) + _offset : shownNow;

    /// <summary>How much later than usual a packet with this stamp is, in seconds. Below 0 when it is early.</summary>
    public double Lateness(uint stamp, double shownNow) => shownNow - Mine(stamp, shownNow);

    /// <summary>When ball n started in his picture, in my time. Known as soon as one packet has spoken of it.</summary>
    public bool TryBallStart(byte n, out double shownStart)
    {
        bool found = TryFindBall(n, out double time);
        shownStart = found ? time + _offset : 0.0;
        return found;
    }

    /// <summary>
    /// How much later than usual I first showed ball n, against when it started in his picture. False: not known yet.
    /// Asked again for the same ball, the answer stays.
    /// </summary>
    /// <param name="shownStart">When I showed it first. Always reckoned in the same way, for what is usual cancels out.</param>
    public bool TryHitLateness(byte n, double shownStart, out double late)
    {
        late = _late;
        if (n != 0 && n == _lateOf)
        {
            return true;
        }
        if (!TryBallStart(n, out double his))
        {
            late = 0.0;
            return false;
        }
        while (_lateness.Count < FirstUsuals)
        {
            _lateness.Add(FirstUsual);
        }
        _lateness.Add(shownStart - his);
        _lateOf = n;
        _late = late = shownStart - his - _lateness.Value;
        return true;
    }

    /// <param name="isFresh">False when nothing came for half a second.</param>
    public bool TryPose(double shown, out BatPose pose, out bool isFresh)
    {
        isFresh = _count > 0 && shown - _heard < FadesAfter;
        if (_count == 0)
        {
            pose = default;
            return false;
        }
        pose = PoseAt(shown - _offset);
        double u = (shown - _pulledAt) / PullFor;
        if (u < 1.0)
        {
            pose.Place = V3.Add(pose.Place, _pull, GapBlend.Fading(u));
        }
        return true;
    }

    /// <summary>His strike: the bat moves so that it touches the ball here, and slides back.</summary>
    public void PullTo(double shown, V3 ball)
    {
        _pulledAt = double.NegativeInfinity;
        if (!TryPose(shown, out BatPose pose, out _))
        {
            return;
        }
        // In the bat's axes: x out of the blade, y and z along it.
        V3 at = pose.Way.Back().Turn(V3.Add(ball, pose.Place, -1.0));
        double across = at.y / HalfAcross, along = at.z / HalfLong, outside = Math.Sqrt(across * across + along * along);
        double inside = outside > 1.0 ? 1.0 / outside : 1.0;
        V3 touching = new(at.x < 0.0 ? -Touch : Touch, at.y * inside, at.z * inside);
        _pull = pose.Way.Turn(V3.Add(at, touching, -1.0));
        double far = _pull.Len;
        if (far > MostPull)
        {
            _pull *= MostPull / far;
        }
        if (!double.IsNaN(far))
        {
            _pulledAt = shown;
        }
    }

    private void Clear()
    {
        _count = 0;
        _nextBall = 0;
        _lateOf = 0;
        _offsets.Clear();
        _lateness.Clear();
        Array.Clear(_balls, 0, Balls);
        _pulledAt = double.NegativeInfinity;
    }

    private bool TryFindBall(byte n, out double time)
    {
        for (int i = 0; i < Balls && n != 0; i++)
        {
            if (_balls[i].N == n)
            {
                time = _balls[i].Time;
                return true;
            }
        }
        time = 0.0;
        return false;
    }

    private void Push(in BatMessage bat)
    {
        if (_count == Poses)
        {
            Array.Copy(_knots, 1, _knots, 0, Poses - 1);
            _count--;
        }
        BatPose pose = bat.Pose;
        if (!bat.IsTracked)
        {
            pose.Speed = default;
            pose.Turning = default;
        }
        _knots[_count++] = new Knot { Time = _his, Pose = pose };
    }

    private BatPose PoseAt(double his)
    {
        int next = _count;
        while (next > 0 && _knots[next - 1].Time > his)
        {
            next--;
        }
        if (next == 0)
        {
            return _knots[0].Pose;
        }
        return next == _count ? Ahead(_knots[_count - 1], his) : Between(_knots[next - 1], _knots[next], his);
    }

    private static BatPose Ahead(in Knot newest, double his)
    {
        BatPose pose = newest.Pose;
        double since = his - newest.Time, ahead = Math.Min(since, TennisNumbers.ShowAhead);
        pose.Place = V3.Add(pose.Place, pose.Speed, ahead);
        pose.Way = Rot.FromVector(pose.Turning * ahead).After(pose.Way);
        if (since > TennisNumbers.ShowAhead)
        {
            pose.Speed = default;
            pose.Turning = default;
        }
        return pose;
    }

    /// <summary>A cubic through both places with both speeds, and the same for the turning, as a vector from the older one on.</summary>
    private static BatPose Between(in Knot older, in Knot newer, double his)
    {
        double whole = newer.Time - older.Time, u = (his - older.Time) / whole;
        V3 way = V3.Add(newer.Pose.Place, older.Pose.Place, -1.0);
        V3 turn = newer.Pose.Way.After(older.Pose.Way.Back()).ToVector();
        BatPose pose;
        if (whole > LongGap)
        {
            pose.Place = V3.Add(older.Pose.Place, way, u);
            pose.Way = Rot.FromVector(turn * u).After(older.Pose.Way);
            pose.Speed = way * (1.0 / whole);
            pose.Turning = turn * (1.0 / whole);
            return pose;
        }
        pose.Place = V3.Add(older.Pose.Place, Curve(way, older.Pose.Speed, newer.Pose.Speed, whole, u, out pose.Speed), 1.0);
        pose.Way = Rot.FromVector(Curve(turn, older.Pose.Turning, newer.Pose.Turning, whole, u, out pose.Turning)).After(older.Pose.Way);
        return pose;
    }

    private static V3 Curve(V3 way, V3 speedBefore, V3 speedAfter, double whole, double u, out V3 speed)
    {
        double v = 1.0 - u;
        speed = V3.Add(V3.Add(way * (6.0 * u * v / whole), speedBefore, v * (1.0 - 3.0 * u)), speedAfter, u * (3.0 * u - 2.0));
        return V3.Add(V3.Add(way * (u * u * (3.0 - 2.0 * u)), speedBefore, u * v * v * whole), speedAfter, -u * u * v * whole);
    }
}
