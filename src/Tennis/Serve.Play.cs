using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// Playing with one's own ball before the serve, as everybody does: let it bounce on the table and close the hand round it,
/// lay it on the bat, balance it, bounce it on the bat, take it back. The referee hears nothing of all that. A serve only
/// begins with a ball that was thrown up from the palm, so a ball that comes up from the bat or the table never is one.
/// </summary>
internal sealed partial class Serve
{
    private const double ThrownFor = 0.1; // Seconds. A hand that closes sooner is still throwing, not catching.

    private const double FacesUp = 0.5;   // Upward part of the way out of the palm: up to 60 degrees askew.

    private double _stepBefore = double.NaN;
    private bool _wasGripping, _isCalled;                  // IsCalled: the trigger was pressed in this frame.
    private double _hasClosedAt = double.NegativeInfinity; // Shown time, of the trigger.
    private double _hasGrabbedAt = double.NegativeInfinity; // And of whichever was closed last.

    /// <summary>My bat, for a ball that lies on it. It wants to see every pose.</summary>
    public OnBat Bat { get; }

    /// <summary>The ball lies on my bat. State is InHand then, because that is what the friend is told.</summary>
    public bool IsOnBat => State == BallHand.InHand && Bat.HasBall;

    /// <summary>
    /// I only play with the ball. Whatever I strike it with is no serve. In the palm: no serve may come now, but I had the ball
    /// already, so it stays with me.
    /// </summary>
    public bool IsPlay { get; private set; }

    /// <summary>It was only let go, not thrown up. By easy rules one may serve like that.</summary>
    public bool IsDropped => State == BallHand.Tossed && !_isToss;

    /// <summary>By these rules a ball that was only dropped may be served, too.</summary>
    public bool IsEasy => _rules == ServeRules.Easy;

    /// <summary>The bat has struck it, and it goes on being my own.</summary>
    public void PlayOn(in Launch launch, double zero)
    {
        Start(launch, zero);
        _isToss = false;
        IsPlay = true;
    }

    /// <summary>It comes to lie on the bat.</summary>
    /// <param name="struck">How it would have hopped on.</param>
    public void Lay(in Contact contact, in Launch struck)
    {
        State = BallHand.InHand;
        IsPlay = true;
        _hasEnd = _wasJudged = false;
        Bat.Lay(contact, struck);
        Ball = Bat.Ball;
    }

    /// <summary>The hand closes round a ball that flies. In free play that may be any ball.</summary>
    /// <param name="ball">Where it is, and how fast.</param>
    public bool Grabs(double shown, V3 ball, V3 speed, in FreeHand hand) => IsGrabbed(shown, ball, speed, hand);

    /// <summary>It is in the hand now, wherever it was.</summary>
    public void TakeInHand(in FreeHand hand)
    {
        _mayServe = true;
        BackInHand();
        Ball = V3.Add(hand.Palm, hand.Up, TennisNumbers.PalmToBall);
    }

    private void SeeGrab(double shown, in FreeHand hand)
    {
        _hasClosedAt = hand.IsClosed && !_wasClosed ? shown : _hasClosedAt;
        _hasGrabbedAt = _hasClosedAt == shown || (hand.IsGripping && !_wasGripping) ? shown : _hasGrabbedAt;
        _wasGripping = hand.IsGripping;
    }

    private void KeepOnBat(double shown, in FreeHand hand)
    {
        if (_isCalled || Bat.IsGone || IsGrabbed(shown, Bat.Ball, Bat.Speed, hand))
        {
            BackInHand();
            return;
        }
        if (Bat.Step(out Launch free))
        {
            PlayOn(free, shown);
            Ball = free.P;
            return;
        }
        Ball = Bat.Ball;
    }

    // A ball in play comes back when the hand takes it, when the trigger calls it, or some time after it fell to the floor.
    private void CatchPlay(double shown, V3 ball, V3 speed, in FreeHand hand, in BatPose bat)
    {
        double time = shown - TossZero;
        if (_isCalled || IsGrabbed(shown, hand) || (speed.z < 0.0 && IsAtPalm(ball, hand) && IsBatAway(ball, bat))
            || time >= OnFloorAt() + TennisNumbers.BackAfter)
        {
            BackInHand();
        }
    }

    private double OnFloorAt()
    {
        for (int i = 0; i < Toss.EventCount; i++)
        {
            FlightEvent touch = Toss.Event(i);
            if (touch.What == Mark.Floor)
            {
                return touch.Time;
            }
        }
        return Toss.End;
    }

    private bool IsGrabbed(double shown, in FreeHand hand)
    {
        Toss.At(shown - TossZero, out V3 ball, out V3 speed, out _);
        return IsGrabbed(shown, ball, speed, hand);
    }

    // The hand has just closed, and the ball came near it since the last picture. A hand that closes a moment too early still
    // has it.
    private bool IsGrabbed(double shown, V3 ball, V3 speed, in FreeHand hand)
    {
        if (!hand.IsTracked || !(hand.IsClosed || hand.IsGripping) || shown - _hasGrabbedAt > TennisNumbers.GrabWithin)
        {
            return false;
        }
        double since = Math.Max(0.0, Math.Min(LongPause, shown - _stepBefore));
        V3 middle = V3.Add(hand.Palm, hand.Up, TennisNumbers.PalmToBall), off = ball - middle, way = (speed - hand.Speed) * -since;
        double length = V3.Dot(way, way), part = length > 1e-12 ? Math.Max(0.0, Math.Min(1.0, -V3.Dot(off, way) / length)) : 0.0;
        return V3.Add(off, way, part).Len <= TennisNumbers.GrabNear;
    }
}
