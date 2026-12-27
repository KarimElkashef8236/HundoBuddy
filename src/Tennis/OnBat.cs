using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// The ball while it lies on a bat: it rolls downhill, is left behind when the bat is pulled away sideways, comes to rest
/// after a while, and leaves the bat when the bat falls away below it, is turned over, or ends. It is always drawn on the
/// bat as that is drawn, only its place on the blade is worked out here.
///
/// On the PC of whoever holds the bat, so sines would be allowed. It works without a match, so the ball machine has one too.
/// </summary>
internal sealed class OnBat
{
    private const double RollsWith = 0.6;       // Of a push along the face. The rest makes a hollow ball turn.
    private const double Flat = 0.7;            // Upward part of the normal: a ball only comes to lie up to 45 degrees.
    private const double Steepest = 0.2;        // And lies up to 78.
    private const int FewestPoses = 7, FewestToLeave = 4;
    private const double LongGap = 0.1;         // Seconds between two poses. Nobody knows what the bat did in between.
    private const double Clear = 0.0005;        // Metres. A ball that leaves starts this far off the blade.

    private readonly HelpLevel _help;
    private readonly CalmWay _way = new();
    private BatPose _bat;                       // As it is drawn.
    private double _shown, _since;              // Since: seconds between the last two poses, or 0.

    // The bat with its trembling filtered out. This is what the ball feels.
    private V3 _place, _speed, _turning;
    private Rot _evened;
    private bool _isSure;

    private double _side;                       // 1: it lies on the red side. -1: on the black one.
    private V3 _on, _roll;                      // The ball's place and speed on the blade, in the blade's axes.
    private V3 _last;                           // Speed of the blade below the ball.
    private bool _hasLast;

    // Where and when the ball was drawn on the bat, and how fast it went from one picture to the next. Then how far the free
    // ball is from where one expects it, and since when.
    private V3 _drawn, _drawnSpeed, _gap, _gapSpeed;
    private double _drawnAt = double.NaN, _leftAt = double.NegativeInfinity;

    public OnBat(HelpLevel help) => _help = help;

    public bool HasBall { get; private set; }
    public V3 Ball { get; private set; }
    public V3 Speed { get; private set; }
    public V3 Spin { get; private set; }

    /// <summary>The bat's controller hasn't been seen for so long that the bat stands still. Nothing lies on it then.</summary>
    public bool IsGone { get; private set; }

    /// <summary>It rolled over the edge the last time that it left.</summary>
    public bool HasRolledOff { get; private set; }

    /// <summary>The next pose starts a new way. A ball that lies on the bat jumps with it.</summary>
    public void Restart()
    {
        _way.Restart();
        _isSure = _hasLast = false;
        _since = 0.0;
        _drawnAt = double.NaN;
    }

    /// <summary>Every frame, with or without a ball.</summary>
    /// <param name="isSure">False: the controller isn't seen, or the bat slides back to it. The ball then stays where it is.</param>
    /// <param name="isGone">The controller hasn't been seen for longer, so the bat stands still.</param>
    public void See(double shown, in BatPose bat, bool isSure, bool isGone = false)
    {
        IsGone = isGone;
        double since = shown - _shown;
        _shown = shown;
        _bat = bat;
        if (!isSure || !(since > 1e-4 && since < LongGap))
        {
            Restart();
        }
        if (!isSure)
        {
            return;
        }
        _way.Push(shown, bat.Place, bat.Way);
        if (!_isSure)
        {
            _isSure = true;
            _place = bat.Place;
            _evened = bat.Way;
            _speed = _turning = default;
            return;
        }
        _since = since;
        double keeps = Math.Exp(-since / TennisNumbers.TiltCalm), onPlace = 1.0 - keeps * keeps, onSpeed = (1.0 - keeps) * (1.0 - keeps) / since;
        V3 place = V3.Add(_place, _speed, since);
        Rot way = Rot.FromVector(_turning * since).After(_evened);
        V3 off = bat.Place - place, askew = bat.Way.After(way.Back()).ToVector();
        _place = V3.Add(place, off, onPlace);
        _speed = V3.Add(_speed, off, onSpeed);
        _evened = Rot.FromVector(askew * onPlace).After(way).Even();
        _turning = V3.Add(_turning, askew, onSpeed);
    }

    /// <summary>Whether a ball that was struck like this stays on the bat instead of hopping on.</summary>
    /// <param name="away">How fast it would get away from the blade, m/s.</param>
    /// <param name="isAgain">
    /// The bat has struck it a moment ago. It can't have hopped a millimetre then, whatever the trembling hand says. If it
    /// didn't stay it would be inside the blade, where nobody looks for it any more.
    /// </param>
    public static bool Stays(in Contact contact, double away, bool isAgain) =>
        contact.Normal.z > Flat && away < (isAgain ? 2.0 : 1.0) * TennisNumbers.LiesBelow && !contact.IsRim
        && Swing.IsWithin(contact.Across, contact.Along, 0.0);

    /// <summary>The ball comes to lie. Struck: how it would have flown on, which says how it rolls.</summary>
    public void Lay(in Contact contact, in Launch struck)
    {
        HasBall = true;
        _hasLast = false;
        _side = contact.IsRed ? 1.0 : -1.0;
        _on = new V3(_side * Swing.Reach, contact.Across, contact.Along);
        _roll = _bat.Way.Back().Turn(struck.V - contact.PointSpeed);
        _roll.x = 0.0;
        Draw();
    }

    /// <summary>The hand has it, or nobody.</summary>
    public void Take() => HasBall = false;

    /// <summary>Once a frame after See, while it has the ball.</summary>
    /// <param name="free">How the ball starts when it has left.</param>
    /// <returns>Whether it has left the bat.</returns>
    public bool Step(out Launch free)
    {
        free = default;
        if (!_isSure || !(_since > 0.0))
        {
            _hasLast = false;
            Draw();
            return false;
        }
        V3 normal = _evened.Turn(new V3(_side, 0, 0)), arm = _evened.Turn(_on), under = _speed + V3.Cross(_turning, arm);
        V3 pull = _hasLast ? (under - _last) * (1.0 / _since) : default;
        _last = under;
        _hasLast = true;
        V3 roll = _evened.Turn(_roll);
        HasRolledOff = !Swing.IsWithin(_on.y, _on.z, 0.0);
        if (HasRolledOff || _bat.Way.Turn(new V3(_side, 0, 0)).z < Steepest)
        {
            Draw();
            Leave(Ball, under + roll, out free);
            if (HasRolledOff)
            {
                Bridge(free); // Over the edge while the bat is swung up: its evened speed is behind what one sees.
            }
            return true;
        }
        if (_way.At(_shown, TennisNumbers.LeavesWithin, FewestPoses, _on, out CalmPose now)
            && V3.Dot(now.Pull, normal) + Tennis.Ball.G * normal.z < -TennisNumbers.LeavesBelow)
        {
            FindFlight(normal, roll, out V3 place, out V3 speed);
            Leave(place, speed, out free);
            Bridge(free);
            return true;
        }
        Roll(pull);
        Draw();
        return false;
    }

    /// <summary>
    /// By the time that it is sure that the ball has left, it has flown freely for a while already. It left when the bat began
    /// to slow down faster than a ball falls. A ball that had left sooner or later would be lower now. So of all the
    /// flights that begin on the last stretch of the bat's way, the highest one is the right one.
    /// </summary>
    private void FindFlight(V3 normal, V3 roll, out V3 place, out V3 speed)
    {
        place = Ball;
        speed = default;
        double highest = double.NegativeInfinity;
        var fall = new V3(0, 0, -Tennis.Ball.G);
        for (int i = 0; i < FewestPoses && _way.AtMiddle(i, TennisNumbers.LeftWithin, FewestToLeave, _on, out CalmPose then); i++)
        {
            double late = _shown - then.Time;
            V3 thrown = then.Speed + roll, now = V3.Add(V3.Add(then.Place, thrown, late), fall, 0.5 * late * late);
            double height = V3.Dot(now - _bat.Place, normal);
            if (height > highest)
            {
                highest = height;
                place = now;
                speed = V3.Add(thrown, fall, late);
            }
        }
    }

    private void Roll(V3 pull)
    {
        V3 push = _evened.Back().Turn(new V3(0, 0, -Tennis.Ball.G) - pull) * RollsWith;
        push.x = 0.0;
        double rubs = (_help == HelpLevel.ALot ? TennisNumbers.RollRubsALot : TennisNumbers.RollRubs) * Tennis.Ball.G * RollsWith;
        double fast = _roll.Len;
        if (fast < rubs * _since && push.Len <= rubs)
        {
            _roll = default;
            return;
        }
        V3 way = fast > 1e-6 ? _roll * (1.0 / fast) : push * (1.0 / Math.Max(1e-9, push.Len));
        _roll = V3.Add(_roll, push, _since);
        _roll = V3.Add(_roll, way, -Math.Min(rubs * _since, Math.Max(0.0, V3.Dot(_roll, way))));
        _on = V3.Add(_on, _roll, _since);
    }

    /// <summary>
    /// Where a ball that has left the bat is drawn. By the time that it is sure that it has left, the bat was braking for some
    /// pictures already, and the ball was drawn on it. The free ball is a centimetre further on, and it looked like a jump. So
    /// it goes on from where and as fast as it was seen last and glides onto its true way within a few pictures. Only the
    /// picture does: the bat meets the true ball, and the friend hears of that.
    /// </summary>
    public V3 Drawn(double shown, V3 ball)
    {
        double u = (shown - _leftAt) / TennisNumbers.LeaveBlend;
        return u < 1.0 ? V3.Add(V3.Add(ball, _gap, GapBlend.Fading(u)), _gapSpeed, (shown - _leftAt) * (1.0 - u) * (1.0 - u)) : ball;
    }

    private void Bridge(in Launch free)
    {
        bool isKnown = !double.IsNaN(_drawnAt);
        _gap = isKnown ? V3.Add(_drawn, _drawnSpeed, _shown - _drawnAt) - free.P : default;
        _gapSpeed = isKnown ? _drawnSpeed - free.V : default;
        if (_gap.Len > TennisNumbers.MostLeaveGap)
        {
            _gap = _gapSpeed = default;
        }
        _leftAt = _shown;
    }

    private void Draw()
    {
        V3 arm = _bat.Way.Turn(_on), normal = _bat.Way.Turn(new V3(_side, 0, 0)), roll = _bat.Way.Turn(_roll);
        Ball = _bat.Place + arm;
        double since = _shown - _drawnAt;
        if (!(since <= 0.0)) // Not when it only comes to lie: it was drawn elsewhere before.
        {
            _drawnSpeed = since < LongGap ? (Ball - _drawn) * (1.0 / since) : Speed;
        }
        _drawn = Ball;
        _drawnAt = _shown;
        Speed = _isSure ? _speed + V3.Cross(_turning, arm) + roll : default;
        Spin = V3.Cross(normal, roll) * (1.0 / Tennis.Ball.R);
    }

    // The blade as it is drawn may be a little further than the fit says. The ball never starts in it or behind it.
    private void Leave(V3 place, V3 speed, out Launch free)
    {
        HasBall = false;
        V3 seen = _bat.Way.Back().Turn(place - _bat.Place);
        if (_side * seen.x < Swing.Reach + Clear && Swing.IsWithin(seen.y, seen.z, Tennis.Ball.R))
        {
            seen.x = _side * (Swing.Reach + Clear);
            place = _bat.Place + _bat.Way.Turn(seen);
        }
        free = new Launch { P = place, V = speed, W = Spin, Kind = HitKind.Toss };
    }
}
