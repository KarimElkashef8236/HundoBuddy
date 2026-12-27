using System;

namespace HundoBuddy.Pool;

/// <summary>
/// The way of the cue along itself, made smooth once, for the picture, the strike and the message alike.
///
/// The places of a controller tremble by up to a millimetre. From one picture to the next that is 0.1 m/s, a third of a
/// soft stroke. So a curve is laid through the last pictures: long for a slow hand, whose speed hardly changes in that
/// time, and short for a fast one. How much the curve may bend is held back as well: no more than an arm at this speed
/// does. A slow cue is also drawn a little later than the hand is there, a fiftieth of a second at most: then the
/// pictures after the touch help as well, and that takes away another third of the error.
///
/// SteamVR carries every place ahead to the moment of the picture as if the hand went on straight. A trial stroke that
/// stops short of the ball would be drawn millimetres too far, in the ball, and strike. So what an arm that slows down
/// doesn't go is taken off again.
/// </summary>
internal sealed class CuePath
{
    private const int Room = 64;
    private const double Tremble = 0.0008; // Metres. What a place is off, about.
    private const double Fewest = 0.08;    // m/s. Nobody holds a cue stiller than that for the choice of the bend.

    // By the speed of the hand in m/s: seconds that the curve looks back, and that the cue is drawn later than the hand.
    private static double[] _speeds = { 0.1, 0.3, 0.6, 1.0, 2.0, 4.0, 8.0 };
    private static double[] _back = { 0.18, 0.16, 0.12, 0.095, 0.07, 0.05, 0.035 };
    private static double[] _later = { 0.024, 0.024, 0.019, 0.012, 0.004, 0, 0 };
    // Radians a second. An arm swings to and fro about like a sine, the faster the quicker, and doesn't get faster for ever.
    // These are halfway between such a swing and a hand that goes on evenly.
    private static double[] _swing = { 2.2, 2.5, 3.5, 5.0, 8.0, 11.5, 15.0 };

    private static double _firstLook = 0.08;           // Seconds, to find out how fast the hand is.
    private static double _bend = 5.0;                 // m/s2 at 1 m/s that an arm is expected to change its speed with.
    private static double _oldest = 0.3;               // What the oldest picture still counts, against 1 for the newest.
    private static double _off = 0.003, _offBySpeed = 0.0012; // Metres that the pictures may be off the curve.
    // Of what SteamVR guesses too far, at most so many seconds are mended, less from the first of these speeds on and none
    // from the second on: nobody stops a hard stroke short of the ball.
    private static double _mostMended = 0.030, _mendsUntil = 2.0, _mendsNone = 4.0;

    // What is no jump of the tracking. From one picture to the next: what three places tremble, and an arm that gets faster by
    // so many m/s2, more when it is fast already, but only so many metres. Over a gap: metres off the curve, at rest and for
    // each m/s. After a jump nobody knows the way for a moment.
    private static double _trembles = 0.0032, _gains = 60, _gainsMore = 15, _most = 0.010, _mostMore = 0.006;
    private static double _longStep = 0.020, _overGap = 0.010, _overGapMore = 0.008, _afterJump = 0.05, _goesOn = 0.6;

    private struct Look
    {
        public double Time, Place, MeasuredAt, Measured;
    }

    private struct Curve
    {
        /// <summary>At the time of the last look, and how the speed changes.</summary>
        public double Place, Speed, Bend;
    }

    private readonly Look[] _looks = new Look[Room];
    private int _last = -1, _led;              // Where the newest look is, and how many of the newest have a measured place.
    private Curve _shown, _measured;
    private double _lead, _tooFar, _jumpAt, _jumpBefore;

    /// <summary>Looks since the path began, at most as many as are kept.</summary>
    public int Count { get; private set; }

    /// <summary>Where the cue is drawn, in metres along itself, and how fast the hand moves it there.</summary>
    public double Place { get; private set; }

    public double Speed { get; private set; }

    /// <summary>Seconds that it is drawn later than the hand is there.</summary>
    public double Later { get; private set; }

    /// <summary>False when the looks don't lie on one curve: tracking has jumped, and that isn't a stroke.</summary>
    public bool IsSmooth { get; private set; }

    /// <summary>True in the picture in which it is sure that the one before was a jump, and no arm.</summary>
    public bool HasJumped { get; private set; }

    public void Restart()
    {
        Count = _led = 0;
        _last = -1;
        Speed = Later = 0;
        IsSmooth = HasJumped = false;
        _jumpAt = _jumpBefore = double.NegativeInfinity;
    }

    /// <summary>One picture. The times have to go up.</summary>
    /// <param name="place">Metres along the cue, as it is for the moment of the picture.</param>
    /// <param name="lead">Seconds that the other one was measured before that. 0: there is no other one.</param>
    /// <param name="measured">As it was measured, not carried ahead.</param>
    public void Add(double time, double place, double lead, double measured)
    {
        if (Count > 2)
        {
            Doubt(time, place);
        }
        _last = (_last + 1) % Room;
        _looks[_last] = new Look { Time = time, Place = place, MeasuredAt = time - lead, Measured = measured };
        Count = Math.Min(Room, Count + 1);
        _led = lead > 0 ? Math.Min(Room, _led + 1) : 0;
        double back = _firstLook, pace = 1.0;
        for (int turn = 0; turn < 2; turn++)
        {
            Fit(false, ref back, pace, out _shown);
            // The fastest within that time: at the turn of a hard swing the hand stands still, and bends as hard as ever.
            pace = Math.Max(Math.Abs(_shown.Speed), Math.Abs(_shown.Speed - 0.5 * back * _shown.Bend));
            if (turn == 0)
            {
                back = Of(_back, pace);
            }
        }
        _measured = _shown;
        // Only when all looks in that time have one: SteamVR leaves it away now and then, and a mix of both is a jump.
        _lead = _led >= Count || (_led > 3 && time - _looks[(_last - _led + 1 + Room) % Room].Time >= back) ? lead : 0;
        if (_lead > 0)
        {
            double measuredBack = back;
            Fit(true, ref measuredBack, pace, out _measured);
        }
        IsSmooth = Count > 3 && time - _jumpAt > _afterJump && Off(back) <= _off + _offBySpeed * pace;
        Later = Count > 3 ? Of(_later, Math.Abs(_shown.Speed)) : 0;
        _tooFar = Count > 3 && _lead > 0 ? TooFar(Math.Min(_lead, _mostMended)) : 0;
        Place = PlaceAt(-Later);
        Speed = SpeedAt(-Later);
    }

    /// <summary>The bridge, from which the places are measured, has moved. The hand hasn't, so its speed stays.</summary>
    /// <param name="by">Metres that are added to each shown place, and to each measured one.</param>
    public void Shift(double by, double byMeasured)
    {
        for (int i = 0; i < Count; i++)
        {
            ref Look look = ref _looks[(_last - i + Room) % Room];
            look.Place += by;
            look.Measured += byMeasured;
        }
        _shown.Place += by;
        Place += by;
    }

    /// <summary>Where it will be drawn so many seconds after the last look if the hand goes on like this.</summary>
    public double After(double seconds) => PlaceAt(seconds - Later);

    /// <summary>How fast the hand was, or will be, when the cue was at a place near the one where it is drawn now.</summary>
    public double SpeedOver(double place)
    {
        double time = -Later;
        for (int turn = 0; turn < 4; turn++)
        {
            double speed = _shown.Speed + _shown.Bend * time;
            if (speed < 0.01)
            {
                break;
            }
            time = Math.Max(-0.06, Math.Min(0, time - (PlaceAt(time) - place) / speed));
        }
        return SpeedAt(time);
    }

    /// <summary>Seconds from now until the drawn cue is at a place in front of it. False when it stops before that.</summary>
    public bool TryWhen(double place, double within, out double seconds, out double speed)
    {
        double way = place - Place, now = _shown.Speed - _shown.Bend * Later, bend = _shown.Bend;
        double root = now * now + 2 * bend * way;
        seconds = speed = 0;
        if (Count < 4 || way < 0 || now <= 0 || root < 0)
        {
            return false;
        }
        seconds = 2 * way / (now + Math.Sqrt(root));
        speed = SpeedAt(seconds - Later);
        return seconds <= within;
    }

    private double PlaceAt(double time) => OnCurve(time) - _tooFar;

    private double OnCurve(double time) => _shown.Place + time * (_shown.Speed + 0.5 * time * _shown.Bend);

    /// <summary>Metres that a hand which goes on straight for so many seconds gets further than an arm that swings.</summary>
    private double TooFar(double lead)
    {
        double speed = _measured.Speed, swing = Of(_swing, Math.Abs(speed)), angle = swing * lead;
        double far = speed * (lead - Math.Sin(angle) / swing) - _measured.Bend * (1 - Math.Cos(angle)) / (swing * swing);
        return far * Math.Max(0, Math.Min(1, (_mendsNone - Math.Abs(speed)) / (_mendsNone - _mendsUntil)));
    }

    // SteamVR carries a place ahead to the moment of the picture as if the hand went on at the speed that it had. So the shown
    // way is too fast at every touch, and the measured one is late. Both are led to that moment along the swing of an arm.
    private double SpeedAt(double time)
    {
        double shown = _shown.Speed + _shown.Bend * time;
        if (!(_lead > 0))
        {
            return shown;
        }
        double measured = _measured.Speed + _measured.Bend * time, angle = Of(_swing, Math.Abs(shown)) * _lead;
        double keeps = Math.Cos(angle), gains = _lead * Math.Sin(angle) / angle;
        double real = keeps * measured + gains * _measured.Bend, tooFast = measured + _lead * _measured.Bend - real;
        return 0.5 * (real + shown - tooFast);
    }

    private void Doubt(double time, double place)
    {
        ref Look last = ref _looks[_last], before = ref _looks[(_last - 1 + Room) % Room];
        double speed = (place - last.Place) / Math.Max(1e-3, time - last.Time), speedBefore = (last.Place - before.Place) / (last.Time - before.Time);
        bool wasDoubtful = _jumpAt == last.Time, goesOn = speed * Math.Sign(speedBefore) > _goesOn * Math.Abs(speedBefore);
        if (wasDoubtful && goesOn)
        {
            _jumpAt = _jumpBefore; // It went on as fast as that. So it was an arm that struck out hard, and no jump.
        }
        HasJumped = wasDoubtful && !goesOn;
        if (IsJump(time, place))
        {
            _jumpBefore = _jumpAt;
            _jumpAt = time;
        }
    }

    private bool IsJump(double time, double place)
    {
        ref Look last = ref _looks[_last], before = ref _looks[(_last - 1 + Room) % Room];
        double step = time - last.Time, stepBefore = Math.Max(1e-3, last.Time - before.Time);
        double speed = (last.Place - before.Place) / stepBefore, share = step / stepBefore;
        if (step > _longStep)
        {
            return Math.Abs(place - OnCurve(step)) > _overGap + _overGapMore * Math.Abs(_shown.Speed);
        }
        double trembles = _trembles * Math.Sqrt(1 + (1 + share) * (1 + share) + share * share);
        double gains = 0.5 * (_gains + _gainsMore * Math.Abs(speed)) * step * (step + stepBefore);
        return Math.Abs(place - last.Place - speed * step) > trembles + Math.Min(gains, _most + _mostMore * Math.Abs(speed));
    }

    // ---------- The curve ----------

    /// <param name="back">Made longer when there are too few looks in that time.</param>
    private void Fit(bool isMeasured, ref double back, double pace, out Curve curve)
    {
        double now = isMeasured ? _looks[_last].MeasuredAt : _looks[_last].Time;
        int looks = isMeasured ? _led : Count, fewest = Math.Min(looks, pace > 3.0 ? 3 : 4);
        Look old = _looks[(_last - fewest + 1 + Room) % Room];
        back = Math.Max(back, now - (isMeasured ? old.MeasuredAt : old.Time) + 1e-6);
        double fade = (1 - _oldest) / (back * back);
        double n0 = 0, n1 = 0, n2 = 0, n3 = 0, n4 = 0, y0 = 0, y1 = 0, y2 = 0;
        double origin = isMeasured ? _looks[_last].Measured : _looks[_last].Place;
        for (int i = 0; i < looks; i++)
        {
            ref Look look = ref _looks[(_last - i + Room) % Room];
            double time = (isMeasured ? look.MeasuredAt : look.Time) - now;
            if (-time > back)
            {
                break;
            }
            double weight = 1 - fade * time * time, y = weight * ((isMeasured ? look.Measured : look.Place) - origin);
            n0 += weight;
            n1 += weight * time;
            n2 += weight * time * time;
            n3 += weight * time * time * time;
            n4 += weight * time * time * time * time;
            y0 += y;
            y1 += y * time;
            y2 += y * time * time;
        }
        curve = default;
        curve.Place = origin;
        double line = n0 * n2 - n1 * n1;
        if (looks < 2 || !(line > 1e-12))
        {
            return;
        }
        // Three equations for place, speed and half the bend. The bend is paid for: see the summary of the class.
        double most = _bend * Math.Max(Fewest, pace) * Math.Sqrt(Math.Max(Fewest, pace)), price = 2 * Tremble / most;
        double a = n3, b = n2, corner = n4 + price * price;
        double inPlace = (b * n2 - a * n1) / line, inSpeed = (a * n0 - b * n1) / line; // Of the third column in the first two.
        double half = looks < 3 ? 0 : (y2 - inPlace * y0 - inSpeed * y1) / (corner - inPlace * b - inSpeed * a);
        y0 -= half * b;
        y1 -= half * a;
        curve.Place += (y0 * n2 - y1 * n1) / line;
        curve.Speed = (y1 * n0 - y0 * n1) / line;
        curve.Bend = 2 * half;
    }

    /// <summary>How far the looks are off the shown curve, as a middle over that time.</summary>
    private double Off(double back)
    {
        double sum = 0, now = _looks[_last].Time;
        int looks = 0;
        for (; looks < Count; looks++)
        {
            ref Look look = ref _looks[(_last - looks + Room) % Room];
            if (now - look.Time > back)
            {
                break;
            }
            double off = look.Place - OnCurve(look.Time - now);
            sum += off * off;
        }
        return Math.Sqrt(sum / looks);
    }

    private static double Of(double[] row, double speed)
    {
        int i = 1;
        while (i < _speeds.Length - 1 && speed > _speeds[i])
        {
            i++;
        }
        double part = Math.Max(0, Math.Min(1, (speed - _speeds[i - 1]) / (_speeds[i] - _speeds[i - 1])));
        return row[i - 1] + (row[i] - row[i - 1]) * part;
    }
}
