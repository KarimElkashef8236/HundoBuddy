namespace HundoBuddy.Tennis;

internal static partial class TennisNumbers
{
    // The ball lies this far above the open palm (metres).
    public static double PalmToBall = 0.035;

    // The ball leaves with this share of the hand's speed upwards and sideways, whatever the help. Real hands toss lower than
    // they think.
    public static double TossLift = 1.25, TossCalm = 0.5;

    // An open hand throws once it was this fast (m/s) and has slowed down to this share, within this time (seconds).
    public static double TossSpeed = 0.7, TossSlowed = 0.9, TossWithin = 0.150;

    // And its fastest moment is this long ago, and it is this much higher (metres) than its lowest place within that time.
    public static double TossOver = 0.024, TossWay = 0.04;

    // Letting go of the trigger throws with the best speed of this time. Below this speed the ball just drops.
    public static double ReleaseWithin = 0.060, ReleaseSpeed = 0.5;

    // Nobody tosses faster. A controller that is found again can seem to.
    public static double MostToss = 5.0;

    // The hand takes the ball back when it is at most this high above the palm and this far beside it, and the bat is
    // further away than this or slower than this. Otherwise it would take away balls that the bat is about to strike.
    public static double CatchHeight = 0.04, CatchSide = 0.08, CatchFree = 0.40, CatchCalm = 0.7;

    // A hand that closes takes any ball within this many metres, also one that comes within so many seconds.
    public static double GrabNear = 0.10, GrabWithin = 0.10;

    // A hand that goes down faster than this (m/s) when it lets go throws the ball down.
    public static double ThrownDown = 0.3;

    // A ball that was only dropped is served when the bat goes towards the net this fast (m/s). Slower, it is only play, or by
    // the easy rules a serve if it is a good one.
    public static double RealSwing = 2.0;

    // The ball comes back this long after it touched the table or the floor.
    public static double BackAfter = 0.6;

    // With one controller: after this time without the free hand the ball floats this far in front of the bat, towards the
    // net, and the bat hand's trigger throws it up this fast.
    public static double HandGoneFor = 2.0, FloatAhead = 0.18, FloatToss = 1.9;
}
