using System;

namespace HundoBuddy.Tennis;

/// <summary>Bat meets ball.</summary>
internal struct Contact
{
    /// <summary>Shown time of the contact.</summary>
    public double Shown;
    /// <summary>Of the ball that was struck.</summary>
    public double BallTime;
    public V3 Ball, BallSpeed, BallSpin;
    /// <summary>Out of the struck side.</summary>
    public V3 Normal;
    /// <summary>Arm: from the middle of the blade to where the ball touches it. BladeSpeed is that of the middle.</summary>
    public V3 BladeSpeed, Turning, Arm;
    /// <summary>Where on the blade the ball's middle was, in metres from the blade's: to the side, and towards the tip.</summary>
    public double Across, Along;
    /// <summary>How far the ball's middle was behind the place where it touches the face, when it came in over the rim.</summary>
    public double Deep;
    /// <summary>The ball's middle was beside the blade, or came in over its rim.</summary>
    public bool IsRim;
    public bool IsRed;
    /// <summary>Metres per second along the normal.</summary>
    public double Impact;

    /// <summary>
    /// How much the handle shakes, from 0.2 at the sweet spot, 19 mm above the middle, to 1 at the rim. The shape along the
    /// bat is measured (Kawazoe and Suzuki 2004), across it is a guess.
    /// </summary>
    public double Ring
    {
        get
        {
            double up = (Along - 0.019) / 0.038, aside = Across / 0.045;
            return 0.2 + 0.8 * Math.Min(1.0, Math.Sqrt(up * up + aside * aside));
        }
    }

    /// <summary>
    /// How much of the stroke goes across the rubber: 0 straight into the ball, 1 only brushed. Above a half the ball slides
    /// over the rubber faster than it hits it.
    ///
    /// Only as much of it counts as the blade itself moves along its face. A ball with much spin slides over a bat that is
    /// only held there, too, and a block hissed like a loop.
    /// </summary>
    public double Brush
    {
        get
        {
            V3 slip = BallSpeed - PointSpeed - V3.Cross(BallSpin, Normal * Tennis.Ball.R);
            double into = V3.Dot(slip, Normal), own = V3.Add(PointSpeed, Normal, -V3.Dot(PointSpeed, Normal)).Len;
            double across = Math.Min(V3.Add(slip, Normal, -into).Len, TennisNumbers.OwnBrush * own), all = across + Math.Abs(into);
            return all > 1e-9 ? across / all : 0.0;
        }
    }

    /// <summary>The ball's middle was clearly beside the blade.</summary>
    public bool IsBeside => !Swing.IsWithin(Across, Along, 0.002);

    /// <summary>How the blade moves, and how hard it meets the ball with that. Normal and Arm have to be there.</summary>
    public void SetBlade(V3 speed, V3 turning)
    {
        BladeSpeed = speed;
        Turning = turning;
        Impact = V3.Dot(PointSpeed - BallSpeed, Normal);
    }

    /// <summary>
    /// The blade's speed from a longer stretch of its way, whatever that way was like: for a ball that comes to lie. How it
    /// begins to roll is less than what the last three pictures tremble. All 0 when nobody has worked it out.
    /// </summary>
    public V3 CalmSpeed, CalmTurning;
    public bool HasCalm;

    /// <summary>The same contact of a bat that moves that calmly, if it is one then.</summary>
    public Contact Calmed()
    {
        Contact calm = this;
        if (HasCalm)
        {
            calm.SetBlade(CalmSpeed, CalmTurning);
        }
        return calm.Impact > 0.0 ? calm : this;
    }

    /// <summary>Of the blade, where the ball touches it.</summary>
    public V3 PointSpeed => BladeSpeed + V3.Cross(Turning, Arm);
}

/// <summary>
/// The way of one bat through its last three shown poses, and whether it met the ball on it.
///
/// Looking once per picture misses two balls of three: at 52 pictures a second ball and bat come 20 cm closer from one to
/// the next. So the bat's way between two pictures is followed in steps of a centimetre. That way is the parabola through
/// the last three places that were shown, and the speed of the stroke is the speed on that parabola. SteamVR's own speed
/// isn't used: some drivers carry the place of a controller ahead to the moment of the picture but not its speed, and then
/// the ball gets the speed of another moment than the one that is seen.
///
/// Three pictures are right for a fast stroke, but the speed of a bat that is only held or pushed a little drowns in the
/// trembling of the tracking. So a slow bat takes its speed from a longer stretch of its way.
/// </summary>
internal sealed class Swing
{
    // The blade: half of its width and length, and how far the ball's middle is from the blade's when they touch.
    internal const double HalfAcross = 0.075, HalfLong = 0.079, Reach = 0.027;

    private const double PerStep = 0.010; // Metres that ball and blade may come closer in one step.
    private const int FewestSteps = 2, MostSteps = 64;
    private const int FewestCalm = 3;     // Poses.

    private struct Shown
    {
        public double Time;
        public V3 Place;
        public Rot Way;
        public bool IsGuessed;
    }

    private Shown _before, _from, _to; // The path of this picture goes from _from to _to.
    private int _count;
    private V3 _turn;                  // From _from to _to.
    private V3 _speedFrom, _speedTo, _turningFrom, _turningTo;
    private V3 _pull, _pullTurn;       // Half of how much the speed changes in a second.
    private readonly CalmWay _calm = new();
    private readonly HeldJitter _jitter = new();

    /// <summary>How much the middle of the held bat trembles, in metres. 0 until it was held still for a moment.</summary>
    public double Jitter => _jitter.Size;

    /// <summary>Two poses since the last <see cref="Restart"/>.</summary>
    public bool HasPath => _count >= 2;

    /// <summary>One of the two ends of this picture's path is only guessed.</summary>
    public bool IsGuessed => _count > 0 && _to.IsGuessed || _count > 1 && _from.IsGuessed;

    /// <summary>The next pose starts a new path. Between the old one and the new one nothing is struck.</summary>
    public void Restart()
    {
        _count = 0;
        _calm.Restart();
        _jitter.Interrupt();
    }

    /// <summary>The pose that is shown now. Its Speed and Turning are filled in here.</summary>
    /// <param name="isGuessed">Tracking is missing, the bat only goes on.</param>
    public void Push(double shown, ref BatPose pose, bool isGuessed)
    {
        double length = shown - _to.Time;
        if (_count > 0 && !(length > 1e-4))
        {
            _count = 0; // The clock was set back, as when the picture rate changes.
        }
        _before = _from;
        _from = _to;
        _to = new Shown { Time = shown, Place = pose.Place, Way = pose.Way, IsGuessed = isGuessed };
        _count = Math.Min(3, _count + 1);
        _calm.Push(shown, pose.Place, pose.Way);
        _pull = _pullTurn = _turn = _speedFrom = _speedTo = _turningFrom = _turningTo = default;
        if (_count >= 2)
        {
            _turn = _to.Way.After(_from.Way.Back()).ToVector();
            V3 speed = (_to.Place - _from.Place) * (1.0 / length), turning = _turn * (1.0 / length);
            if (_count >= 3)
            {
                double earlier = _from.Time - _before.Time;
                V3 speedBefore = (_from.Place - _before.Place) * (1.0 / earlier);
                V3 turningBefore = _from.Way.After(_before.Way.Back()).ToVector() * (1.0 / earlier);
                _pull = (speed - speedBefore) * (1.0 / (length + earlier));
                _pullTurn = (turning - turningBefore) * (1.0 / (length + earlier));
            }
            _speedFrom = AtMost(V3.Add(speed, _pull, -length), TennisNumbers.MaxBatSpeed);
            _speedTo = AtMost(V3.Add(speed, _pull, length), TennisNumbers.MaxBatSpeed);
            _turningFrom = AtMost(V3.Add(turning, _pullTurn, -length), TennisNumbers.MaxTurning);
            _turningTo = AtMost(V3.Add(turning, _pullTurn, length), TennisNumbers.MaxTurning);
        }
        pose.Speed = _speedTo;
        pose.Turning = _turningTo;
        if (!isGuessed && _calm.IsSeen(TennisNumbers.CalmAfter, default, out double middle, out _)
            && _calm.IsSeen(TennisNumbers.CalmAfter, HeldJitter.Aside, out double aside, out _)
            && _calm.At(shown, TennisNumbers.CalmFor, FewestCalm, default, out CalmPose calm))
        {
            _jitter.See(length, calm.Speed.Len, middle, aside);
        }
        else
        {
            _jitter.Interrupt();
        }
    }

    private static V3 AtMost(V3 v, double most)
    {
        double size = v.Len;
        return size > most ? v * (most / size) : v;
    }

    /// <summary>The bat at a moment between the last two poses.</summary>
    public void At(double shown, out BatPose pose)
    {
        double earliest = HasPath ? _from.Time : _to.Time;
        PoseAt(shown < earliest ? earliest : shown > _to.Time ? _to.Time : shown, out pose);
    }

    // On the path, or after its end as if the arm went on in the same way.
    private void PoseAt(double shown, out BatPose pose)
    {
        double after = shown - _to.Time;
        if (!HasPath || after >= 0.0)
        {
            pose = new BatPose
            {
                Place = V3.Add(V3.Add(_to.Place, _speedTo, after), _pull, after * after),
                Way = after > 0.0 ? Rot.FromVector(V3.Add(_turningTo * after, _pullTurn, after * after)).After(_to.Way) : _to.Way,
                Speed = AtMost(V3.Add(_speedTo, _pull, 2.0 * after), TennisNumbers.MaxBatSpeed),
                Turning = AtMost(V3.Add(_turningTo, _pullTurn, 2.0 * after), TennisNumbers.MaxTurning),
            };
            return;
        }
        // The cubic with the places and speeds of both ends. With three poses it is the parabola through them.
        double h = _to.Time - _from.Time, u = (shown - _from.Time) / h, uu = u * u, uuu = uu * u;
        double onTo = 3.0 * uu - 2.0 * uuu, onSpeedFrom = (uuu - 2.0 * uu + u) * h, onSpeedTo = (uuu - uu) * h;
        double rate = (6.0 * u - 6.0 * uu) / h, rateFrom = 3.0 * uu - 4.0 * u + 1.0, rateTo = 3.0 * uu - 2.0 * u;
        V3 way = _to.Place - _from.Place;
        pose = new BatPose
        {
            Place = _from.Place + way * onTo + _speedFrom * onSpeedFrom + _speedTo * onSpeedTo,
            Way = Rot.FromVector(_turn * onTo + _turningFrom * onSpeedFrom + _turningTo * onSpeedTo).After(_from.Way),
            Speed = AtMost(way * rate + _speedFrom * rateFrom + _speedTo * rateTo, TennisNumbers.MaxBatSpeed),
            Turning = AtMost(_turn * rate + _turningFrom * rateFrom + _turningTo * rateTo, TennisNumbers.MaxTurning),
        };
    }

    // ---------- Meeting the ball ----------

    /// <summary>Whether bat and ball met since the last picture, and how.</summary>
    /// <param name="ballZero">Shown time of the flight's ball time 0.</param>
    /// <param name="rim">Metres around the blade that still count.</param>
    /// <param name="lean">How much a ball beside the blade is pushed outwards. 1: as by a real edge. 0: as if it were on it.</param>
    public bool Find(Flight ball, double ballZero, double rim, double lean, out Contact contact)
    {
        contact = default;
        if (!HasPath || ball == null)
        {
            return false;
        }
        double from = Math.Max(_from.Time, ballZero), length = _to.Time - from;
        if (!(length > 1e-6) || !IsNear(ball, ballZero, from, length, out int steps))
        {
            return false;
        }
        V3 last = Seen(ball, ballZero, from);
        for (int i = 1; i <= steps; i++)
        {
            double start = from + length * (i - 1) / steps;
            V3 now = Seen(ball, ballZero, from + length * i / steps);
            if (Touches(last, now, rim, out double part, out double side, out bool isOverRim)
                && Meet(ball, ballZero, start + part * length / steps, side, isOverRim, lean, out contact))
            {
                return true;
            }
            last = now;
        }
        return false;
    }

    /// <summary>
    /// The path carried on: whether it will meet the ball before a moment, at least so many metres within the blade. Only
    /// good enough for starting a sound in time.
    /// </summary>
    public bool Foresee(Flight ball, double ballZero, double until, double inside, out Contact contact)
    {
        contact = default;
        double from = Math.Max(_to.Time, ballZero), length = until - from;
        if (!HasPath || ball == null || !(length > 1e-6) || !IsNear(ball, ballZero, from, length, out int steps))
        {
            return false;
        }
        V3 last = Seen(ball, ballZero, from);
        for (int i = 1; i <= steps; i++)
        {
            double start = from + length * (i - 1) / steps;
            V3 now = Seen(ball, ballZero, from + length * i / steps);
            if (Touches(last, now, -inside, out double part, out double side, out bool isOverRim) && !isOverRim
                && Meet(ball, ballZero, start + part * length / steps, side, false, 0.0, out contact))
            {
                return true;
            }
            last = now;
        }
        return false;
    }

    // The ball's middle, seen from the blade.
    private V3 Seen(Flight ball, double ballZero, double shown)
    {
        ball.At(shown - ballZero, out V3 p, out _, out _);
        PoseAt(shown, out BatPose bat);
        return bat.Way.Back().Turn(p - bat.Place);
    }

    // Whether they can meet at all in this time, and in how many steps to look. The middle is looked at as well, because a
    // ball that bounces, or an arm that turns back, may end where it began.
    private bool IsNear(Flight ball, double ballZero, double from, double length, out int steps)
    {
        V3 last = default;
        double way = 0.0, closest = double.MaxValue;
        for (int i = 0; i <= 2; i++)
        {
            double at = from + 0.5 * i * length;
            ball.At(at - ballZero, out V3 p, out _, out _);
            PoseAt(at, out BatPose bat);
            V3 now = p - bat.Place;
            way += i > 0 ? (now - last).Len : 0.0;
            closest = Math.Min(closest, now.Len);
            last = now;
        }
        way += Math.Max(_turningFrom.Len, _turningTo.Len) * length * HalfLong;
        steps = Math.Max(FewestSteps, Math.Min(MostSteps, (int)Math.Ceiling(way / PerStep)));
        return closest < way + 0.3;
    }

    /// <summary>Whether a place on the blade, to the side and towards the tip, is within its outline.</summary>
    internal static bool IsWithin(double y, double z, double more)
    {
        double a = HalfAcross + more, b = HalfLong + more;
        return y * y / (a * a) + z * z / (b * b) <= 1.0;
    }

    private static bool IsInBlade(V3 p) => Math.Abs(p.x) < Reach && IsWithin(p.y, p.z, 0.0);

    /// <summary>Whether a ball that goes straight from one place to the next, both seen from the blade, touches it.</summary>
    /// <param name="part">Of the way, until the touch.</param>
    /// <param name="side">1: the red side. -1: the black one.</param>
    /// <param name="isOverRim">It came in from the side, between the two faces.</param>
    internal static bool Touches(V3 last, V3 now, double rim, out double part, out double side, out bool isOverRim)
    {
        double a = Math.Abs(last.x), b = Math.Abs(now.x);
        bool isThrough = last.x * now.x < 0.0;
        side = last.x < 0.0 ? -1.0 : 1.0;
        isOverRim = false;
        part = -1.0;
        if (a > Reach && (isThrough || b <= Reach))
        {
            part = (a - Reach) / (isThrough ? a + b : a - b);
        }
        else if (a <= Reach && isThrough)
        {
            part = a / (a + b); // It was beside the blade already, between its faces.
            isOverRim = true;
        }
        if (part >= 0.0)
        {
            V3 at = V3.Add(last, now - last, part);
            if (IsWithin(at.y, at.z, rim))
            {
                return true;
            }
            isOverRim = false;
        }
        if (rim < 0.0 || !IsInBlade(now) || IsInBlade(last))
        {
            return false;
        }
        double outside = 0.0, within = 1.0;
        for (int i = 0; i < 10; i++)
        {
            double middle = 0.5 * (outside + within);
            if (IsInBlade(V3.Add(last, now - last, middle)))
            {
                within = middle;
            }
            else
            {
                outside = middle;
            }
        }
        part = within;
        side = V3.Add(last, now - last, part).x < 0.0 ? -1.0 : 1.0;
        isOverRim = true;
        return true;
    }

    // Everything at the moment of the touch, once more from the curves. False when the two move apart there.
    private bool Meet(Flight ball, double ballZero, double shown, double side, bool isOverRim, double lean, out Contact contact)
    {
        ball.At(shown - ballZero, out V3 p, out V3 v, out V3 w);
        PoseAt(shown, out BatPose bat);
        V3 seen = bat.Way.Back().Turn(p - bat.Place);
        contact = new Contact
        {
            Shown = shown, BallTime = shown - ballZero, Ball = p, BallSpeed = v, BallSpin = w, Across = seen.y, Along = seen.z,
            IsRim = isOverRim || !IsWithin(seen.y, seen.z, 0.0),
        };
        Strike(ref contact, bat, seen, side, lean);
        if (!(contact.Impact > 0.0) && isOverRim)
        {
            // It came in over the rim behind the face that moves towards it. The rim takes it along with that face.
            Strike(ref contact, bat, seen, -side, lean);
        }
        if (!(contact.Impact > 0.0))
        {
            return false;
        }
        GiveSpeed(ref contact);
        return true;
    }

    /// <summary>
    /// The blade's speed at the contact: that of the last three poses for a fast bat, the calm one for a slow bat, and a
    /// mixture in between. But the calm one comes from a longer stretch, and a hand that jabs or gives way changes its speed
    /// within that. So it only counts while the bat has moved as steadily as its own trembling lets one see.
    /// It never undoes a contact: when the two would only move apart with the calm speed, the other stays.
    /// </summary>
    public void GiveSpeed(ref Contact contact)
    {
        At(contact.Shown, out BatPose bat);
        contact.SetBlade(bat.Speed, bat.Turning);
        contact.HasCalm = _calm.At(contact.Shown, TennisNumbers.CalmFor, FewestCalm, default, out CalmPose calm);
        contact.CalmSpeed = calm.Speed;
        contact.CalmTurning = calm.Turning;
        var touched = new V3(0.0, contact.Across, contact.Along);
        if (!contact.HasCalm || !_calm.IsSeen(TennisNumbers.CalmAfter, touched, out _, out double off))
        {
            return;
        }
        Contact mixed = contact;
        mixed.SetBlade(calm.Speed, calm.Turning);
        double trembles = _jitter.At(touched.Len);
        double part = Fading(Math.Max(contact.PointSpeed.Len, mixed.PointSpeed.Len), TennisNumbers.CalmBelow, TennisNumbers.QuickAbove)
            * Fading(off, TennisNumbers.CalmWithin * trembles, TennisNumbers.CalmNever * trembles);
        if (part > 0.0)
        {
            mixed.SetBlade(V3.Add(bat.Speed, calm.Speed - bat.Speed, part), V3.Add(bat.Turning, calm.Turning - bat.Turning, part));
            contact = mixed.Impact > 0.0 ? mixed : contact;
        }
    }

    // 1 up to the first number, 0 from the second one on.
    private static double Fading(double value, double all, double none) => value <= all ? 1.0 : value >= none ? 0.0 : (none - value) / (none - all);

    private static void Strike(ref Contact contact, in BatPose bat, V3 seen, double side, double lean)
    {
        contact.IsRed = side > 0.0;
        contact.Deep = contact.IsRim ? Math.Max(0.0, Reach - side * seen.x) : 0.0;
        if (lean > 0.0 && contact.IsRim && TryLean(seen, side, lean, out V3 normal))
        {
            contact.Normal = bat.Way.Turn(normal);
            contact.Arm = bat.Way.Turn(V3.Add(new V3(side * Reach, seen.y, seen.z), normal, -Ball.R));
        }
        else
        {
            contact.Normal = bat.Way.Turn(new V3(side, 0, 0));
            contact.Arm = bat.Way.Turn(new V3(side * (Reach - Ball.R), seen.y, seen.z));
        }
        contact.SetBlade(bat.Speed, bat.Turning);
    }

    // A ball whose middle is beside the blade touches the edge, and that pushes it outwards. Only the hitter works it out.
    private static bool TryLean(V3 seen, double side, double lean, out V3 normal)
    {
        double y = seen.y / HalfAcross, z = seen.z / HalfLong, outside = y * y + z * z;
        normal = default;
        if (!(outside > 1.0))
        {
            return false;
        }
        double beside = Math.Sqrt(seen.y * seen.y + seen.z * seen.z) * (1.0 - 1.0 / Math.Sqrt(outside));
        double angle = lean * Math.Asin(Math.Min(1.0, beside / Ball.R)), wayY = y / HalfAcross, wayZ = z / HalfLong;
        double size = Math.Sin(angle) / Math.Sqrt(wayY * wayY + wayZ * wayZ);
        normal = new V3(side * Math.Cos(angle), wayY * size, wayZ * size);
        return true;
    }
}
