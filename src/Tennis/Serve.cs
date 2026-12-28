using System;

namespace HundoBuddy.Tennis;

internal enum BallHand : byte { None, InHand, Tossed }

/// <summary>The free hand, in court axes. In a robot's hand too.</summary>
internal struct FreeHand
{
    public V3 Palm;

    /// <summary>Out of the palm.</summary>
    public V3 Up;
    public V3 Speed;
    public bool IsTracked;

    /// <summary>The trigger is held.</summary>
    public bool IsClosed;

    /// <summary>The grip is held. It catches a ball, as the trigger does, but doesn't throw one.</summary>
    public bool IsGripping;
}

/// <summary>
/// The ball in the server's hand, on the server's own PC. The friend's PC only learns of the stroke.
///
/// The toss is the hardest movement in VR, so there are two ways that always work: an open hand that moves up and slows down
/// throws the ball like a real one, and a closed one throws when the trigger is let go. A toss that isn't struck costs nothing.
///
/// Until it is served, it is my own ball, and I may do with it what I like, see Serve.Play.cs.
///
/// The order within a frame is what makes it work: Step, then the bat, and Catch only when the bat struck nothing. A hand that
/// stays up after the toss is only a few centimetres below the ball's way. If it came first, it would take the ball away just
/// when the bat arrives.
///
/// One of these is enough for a whole match: it keeps room for a flight.
/// </summary>
internal sealed partial class Serve
{
    private const double LongPause = 0.25; // Seconds without Step. What is remembered of the hand is worth nothing then.

    private readonly ServeRules _rules;
    private readonly Side _server;
    private readonly HandMemory _hand = new();
    private double _lastStep = double.NaN, _handSeen;
    private bool _mayServe, _mayPlay, _wasClosed, _wasTrigger;

    // Of the toss that is in the air.
    private double _touches, _rise, _lean;
    private bool _wasAbovePalm, _hasTouched, _wasJudged, _isToss; // IsToss: it was thrown up, not only let go.

    private bool _hasEnd;
    private byte _end;

    /// <param name="server">The player on this PC. The net and the end line are where they are for that side.</param>
    public Serve(ServeRules rules, Side server, HelpLevel help)
    {
        _rules = rules;
        _server = server;
        Bat = new OnBat(help);
    }

    public BallHand State { get; private set; }

    /// <summary>The ball in the hand. While it is tossed, where it was at the last Step or Catch.</summary>
    public V3 Ball { get; private set; }

    /// <summary>The way of the tossed ball. Only means something while State is Tossed.</summary>
    public Flight Toss { get; } = new();

    /// <summary>The shown time of its ball time 0.</summary>
    public double TossZero { get; private set; }

    /// <summary>
    /// Off: the ball disappears from the hand. One that is in the air stays there, so that a friend who stops being ready in
    /// that moment doesn't take it away from a bat that is on its way. Nothing is said of how such a toss ends.
    /// </summary>
    /// <param name="mayPlay">
    /// The ball is mine, even when no serve may come now. What I play with stays there then, on the bat or in the air.
    /// </param>
    public void Allow(bool mayServe, bool mayPlay = false)
    {
        _mayServe = mayServe;
        _mayPlay = mayPlay;
        bool isPlay = State != BallHand.None && IsPlay;
        if (isPlay ? !mayServe && !mayPlay : !mayServe && (State == BallHand.InHand || _wasJudged))
        {
            Struck();
        }
    }

    /// <summary>The bat has the ball now. Off after Breach does the same.</summary>
    public void Struck()
    {
        State = BallHand.None;
        _wasJudged = IsPlay = false;
        Bat.Take();
    }

    /// <summary>The bat has gone to the other hand, so the ball is in the one that had the bat. Nothing that is remembered of a hand counts.</summary>
    public void OtherHand()
    {
        _lastStep = double.NaN;
        _hasClosedAt = _hasGrabbedAt = double.NegativeInfinity;
        if (IsOnBat)
        {
            BackInHand(); // It would fall off, and nobody has dropped it.
        }
    }

    /// <summary>Once a frame, before the hit test: holds and throws the ball. Never takes one back that is in the air.</summary>
    public void Step(double shown, in FreeHand hand, in BatPose bat, bool batTrigger)
    {
        if (!(Math.Abs(shown - _lastStep) <= LongPause))
        {
            bool isKnownGone = _lastStep - _handSeen > TennisNumbers.HandGoneFor;
            _handSeen = isKnownGone ? shown - 2 * TennisNumbers.HandGoneFor : shown;
            _wasClosed = hand.IsClosed;
            _wasTrigger = batTrigger;
            _wasGripping = hand.IsGripping;
            _hand.Clear();
        }
        _stepBefore = _lastStep;
        _lastStep = shown;
        bool isPressed = batTrigger && !_wasTrigger;
        _wasTrigger = batTrigger;
        bool isLetGo = false;
        if (hand.IsTracked)
        {
            _handSeen = shown;
            isLetGo = _wasClosed && !hand.IsClosed;
            SeeGrab(shown, hand);
            _wasClosed = hand.IsClosed;
        }
        else
        {
            _hand.Clear(); // Where it comes back says nothing about how fast it was.
        }
        bool isFloating = shown - _handSeen > TennisNumbers.HandGoneFor;
        _isCalled = isFloating ? isPressed : _hasClosedAt == shown;

        if (State == BallHand.Tossed)
        {
            Toss.At(shown - TossZero, out V3 ball, out _, out _);
            Ball = ball;
            return;
        }
        if (IsOnBat)
        {
            KeepOnBat(shown, hand);
            return;
        }
        if (!(_mayServe || IsPlay) || (State == BallHand.None && !hand.IsTracked && !isFloating))
        {
            State = BallHand.None;
            return;
        }
        IsPlay &= !_mayServe;
        if (State == BallHand.None)
        {
            State = BallHand.InHand;
            _hand.Clear();
            isLetGo = isPressed = false;
        }

        if (isFloating)
        {
            Ball = V3.Add(bat.Place, new V3(-Sides.Sign(_server), 0, 0), TennisNumbers.FloatAhead);
            if (isPressed)
            {
                Throw(shown, new V3(0, 0, TennisNumbers.FloatToss), true);
            }
        }
        else if (hand.IsTracked)
        {
            Ball = V3.Add(hand.Palm, hand.Up, TennisNumbers.PalmToBall);
            _hand.Add(shown, hand.Speed, hand.Palm.z);
            if (isLetGo)
            {
                V3 best = _hand.Fastest(shown, TennisNumbers.ReleaseWithin);
                bool isToss = best.z >= TennisNumbers.ReleaseSpeed, isDown = !isToss && hand.Speed.z < -TennisNumbers.ThrownDown;
                Throw(shown, isDown ? hand.Speed : Lifted(best, isToss), isToss);
                IsPlay |= isDown || (!isToss && _rules == ServeRules.Strict);
            }
            else if (!hand.IsClosed && _hand.HasTossed(out V3 fastest))
            {
                Throw(shown, Lifted(fastest, true), true);
            }
        }
    }

    /// <summary>
    /// Once a frame, after the hit test, only when nothing was struck: the hand takes a falling ball back, or it comes back
    /// from the floor.
    /// </summary>
    public void Catch(double shown, in FreeHand hand, in BatPose bat)
    {
        if (State != BallHand.Tossed)
        {
            return;
        }
        _wasJudged = false; // The bat let the ball through.
        double time = shown - TossZero;
        Toss.At(time, out V3 ball, out V3 speed, out _);
        Ball = ball;
        IsPlay |= !_isToss && time >= _touches; // It was only dropped. That was no serve.
        if (IsPlay)
        {
            CatchPlay(shown, ball, speed, hand, bat);
            return;
        }
        if (!_hasTouched && time >= _touches)
        {
            _hasTouched = true;
            const double RealToss = 0.05; // Metres. A ball that only rolls off the hand isn't in play yet.
            Ended(_rules == ServeRules.Strict && _rise >= RealToss ? ServeReason.Missed : ServeReason.TossAgain);
        }
        if ((speed.z < 0 && IsAtPalm(ball, hand) && IsBatAway(ball, bat)) || (time > ThrownFor && IsGrabbed(shown, hand)) || (_hasTouched && _isCalled))
        {
            if (!_hasTouched)
            {
                Ended(0);
            }
            BackInHand();
        }
        else if (time >= _touches + TennisNumbers.BackAfter)
        {
            BackInHand();
        }
    }

    /// <summary>
    /// What is wrong with a serve that strikes the ball now: 0 or 15 to 19. 20 for a ball that has touched something already.
    /// The bat still has to tell, with Struck or with Allow(false): it may also let this ball through.
    /// </summary>
    public byte Breach(in Contact strike)
    {
        _wasJudged = true;
        if (_hasTouched || strike.BallTime >= _touches)
        {
            return ServeReason.TossAgain;
        }
        double inside = Tennis.Ball.HalfLength - Sides.Sign(_server) * strike.Ball.x;
        return Judge(_rules, 100 * _rise, _lean, strike.BallSpeed.z, 100 * inside, -100 * strike.Ball.z);
    }

    /// <summary>The tossed ball came back or fell. Why: 20, 14 or 0 (caught).</summary>
    public bool TakeEnd(out byte why)
    {
        why = _end;
        bool hasEnd = _hasEnd;
        _hasEnd = false;
        return hasEnd;
    }

    /// <summary>What is wrong with a serve, by the three sets of rules. Only the first thing is named.</summary>
    /// <param name="riseCm">From where the ball left the hand to its highest point.</param>
    /// <param name="leanDegrees">How far that way is from upright.</param>
    /// <param name="upward">The ball's speed upwards when it is struck, m/s.</param>
    /// <param name="insideCm">How far it is over the end line then. Behind it: below 0.</param>
    /// <param name="belowCm">How far it is below the table top.</param>
    internal static byte Judge(ServeRules rules, double riseCm, double leanDegrees, double upward, double insideCm, double belowCm)
    {
        if (rules == ServeRules.Easy)
        {
            return 0;
        }
        bool isStrict = rules == ServeRules.Strict;
        return riseCm < (isStrict ? 15 : 10) ? ServeReason.TooLow
            : leanDegrees > (isStrict ? 20 : 45) ? ServeReason.NotUpright
            : upward > (isStrict ? 0 : 0.3) ? ServeReason.Rising
            : insideCm > (isStrict ? 0 : 10) ? ServeReason.InFront
            : belowCm > (isStrict ? 0 : 5) ? ServeReason.Below
            : (byte)0;
    }

    private static class ServeReason
    {
        public const byte Missed = 14, TooLow = 15, NotUpright = 16, Rising = 17, InFront = 18, Below = 19, TossAgain = 20;
    }

    // ---------- The toss ----------

    // At every level of help: nobody can feel the weight of this ball, so without it every toss ends up too low.
    private static V3 Lifted(V3 hand, bool isToss)
    {
        double up = isToss ? TennisNumbers.TossLift * hand.z : 0;
        return new V3(TennisNumbers.TossCalm * hand.x, TennisNumbers.TossCalm * hand.y, up);
    }

    private void Throw(double shown, V3 speed, bool isToss)
    {
        double most = TennisNumbers.MostToss, length = speed.Len;
        if (!(length <= most))
        {
            speed = length > most && !double.IsInfinity(length) ? speed * (most / length) : default;
        }
        _isToss = isToss;
        Start(new Launch { P = Ball, V = speed, Kind = HitKind.Toss }, shown);
        FindTop();
    }

    // The ball is in the air from now on, from the hand or from the bat.
    private void Start(Launch launch, double zero)
    {
        launch.By = _server;
        Toss.Compute(launch);
        TossZero = zero;
        State = BallHand.Tossed;
        Bat.Take();
        IsPlay = !_mayServe;
        _hasTouched = _wasJudged = _wasAbovePalm = _hasEnd = false;
        _hand.Clear();
        _touches = Toss.End;
        for (int i = 0; i < Toss.EventCount; i++)
        {
            FlightEvent touch = Toss.Event(i);
            if (touch.What != Mark.Past)
            {
                _touches = touch.Time;
                break;
            }
        }
    }

    /// <summary>How high the ball will rise, and how straight. From its real way, because that is what both players see.</summary>
    private void FindTop()
    {
        double time = 0;
        Toss.At(0, out V3 top, out V3 speed, out _);
        while (speed.z > 0 && time < _touches)
        {
            double before = speed.z;
            Toss.At(time + Flight.Step, out _, out speed, out _);
            time += speed.z > 0 ? Flight.Step : Flight.Step * before / (before - speed.z);
        }
        Toss.At(Math.Min(time, _touches), out top, out _, out _);
        V3 way = V3.Add(top, Toss.Start.P, -1);
        _rise = way.z;
        _lean = Math.Atan2(Math.Sqrt(way.x * way.x + way.y * way.y), way.z) * 180 / Math.PI;
    }

    // ---------- Back in the hand ----------

    private bool IsAtPalm(V3 ball, in FreeHand hand)
    {
        if (!hand.IsTracked || (!_isToss && hand.Up.z < FacesUp))
        {
            return false; // What a hand lets go doesn't stay in it, unless it lies on the palm.
        }
        V3 off = V3.Add(ball, hand.Palm, -1);
        bool isOverHand = off.x * off.x + off.y * off.y <= TennisNumbers.CatchSide * TennisNumbers.CatchSide;
        bool wasAbove = _wasAbovePalm;
        _wasAbovePalm = isOverHand && off.z > 0;
        // In one slow frame the ball can fall from above the palm to well below it. One that was let go under a hand falls.
        return isOverHand && off.z <= TennisNumbers.CatchHeight && (wasAbove || off.z > -Tennis.Ball.R);
    }

    private static bool IsBatAway(V3 ball, in BatPose bat) =>
        V3.Add(ball, bat.Place, -1).Len > TennisNumbers.CatchFree || bat.Speed.Len < TennisNumbers.CatchCalm;

    private void BackInHand()
    {
        State = _mayServe || (IsPlay && _mayPlay) ? BallHand.InHand : BallHand.None;
        IsPlay = State != BallHand.None && !_mayServe;
        Bat.Take();
        _hand.Clear();
    }

    private void Ended(byte why)
    {
        _hasEnd = _mayServe;
        _end = why;
    }
}
