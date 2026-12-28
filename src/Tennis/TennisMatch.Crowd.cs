namespace HundoBuddy.Tennis;

/// <summary>What somebody who only looks on has to know of the ball in this picture. It changes nothing here.</summary>
internal sealed partial class TennisMatch
{
    /// <summary>What the ball in the picture does.</summary>
    /// <param name="flight">The way that it flies, or null while it is in a hand or on a bat.</param>
    /// <param name="time">How far it is on that way in my picture, which isn't always as far as the clock says (see OutgoingBall).</param>
    /// <param name="impact">Of the stroke that sent it there. 0: not known.</param>
    /// <param name="isOthers">It is the friend's or the computer's hand that has it.</param>
    public BallState SeeBall(out Flight flight, out double time, out double impact, out bool isOthers)
    {
        flight = null;
        time = impact = 0.0;
        isOthers = _drawn == Drawn.InHisHand;
        switch (_drawn)
        {
            case Drawn.Incoming:
                flight = _in;
                time = _shown - _inZero;
                break;
            case Drawn.Outgoing:
                flight = _out;
                time = _slide.BallTime(_shown);
                break;
            case Drawn.InMyHand:
                return _serve.State == BallHand.Tossed && !_serve.IsOnBat ? BallState.Tossed : BallState.Held;
            case Drawn.InHisHand:
                return _hisHand.State == BallHand.Tossed && !_hasCaught ? BallState.Tossed : BallState.Held;
            default:
                return BallState.None;
        }
        Launch last = _chain.LastHit.Launch;
        impact = last.By == flight.Start.By && (last.P - flight.Start.P).Len == 0.0 ? _chain.LastHit.Impact : 0.0;
        return BallState.Flying;
    }
}
