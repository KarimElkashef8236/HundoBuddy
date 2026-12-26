namespace HundoBuddy.Tennis;

internal static partial class TennisNumbers
{
    // Seconds from a call to the next ball: after a point, and after a let, a correction or a serve that is played again.
    public static double AfterPoint = 1.2, AfterLet = 0.8;

    // A friend's hit that came this much later than usual (seconds) is an excuse for a miss. For Late, only when less than
    // StillTime was left until the ball passed the end line.
    public static double VeryLate = 0.150, Late = 0.080, StillTime = 0.250;

    // So is a ball that started this far (metres) from where the picture had it, if the hit was at least this late, too.
    public static double LateGap = 0.6, GapLate = 0.040;

    // A bat that can't be seen while the ball is this close to it (metres) is an excuse as well.
    public static double NearBat = 0.30;

    // Seconds that a second bounce waits for a bat that comes at the same moment.
    public static double Grace = 0.015;

    // Metres a second of a bounce, which is a hop of 5 cm. In free play the ball is over when it hops no higher.
    public static double DeadBounce = 1.0;

    // Seconds that the friend's ball starts further along than it has to. Less delay, and less time to strike it.
    public static double HeadStart = 0.0;

    // Seconds that a bounce and one's own stroke are told ahead, because sounds take a while to begin.
    public static double BounceAhead = 0.120, StrokeAhead = 0.025;

    // Seconds after its time until a stroke that was told ahead counts as missed. A hand trembles, so it is met a moment
    // sooner or later. Taken back too soon and struck after all, the bat is heard twice.
    public static double NotStruck = 0.012;
}
