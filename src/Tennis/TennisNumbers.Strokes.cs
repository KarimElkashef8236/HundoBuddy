namespace HundoBuddy.Tennis;

/// <summary>
/// The numbers of the table tennis that are a matter of feel. They are read at every use, so that a test in the running
/// game can change them. Each part of the game keeps its own in a file of its own.
/// </summary>
internal static partial class TennisNumbers
{
    // A bat whose controller isn't seen: how long it goes on, how it slides back, and what is too far off for that.
    public static double GoOn = 0.120, SlideBack = 0.050, FarOff = 0.25;

    // How far beside the controller (metres, radians) the bat may be drawn while it slides back and still count as a sure one.
    public static double Aside = 0.02, Askew = 0.035;

    // Metres around the blade where the ball is still struck, and how much the edge pushes it outwards there (1: as a real one),
    // for each level of help. Only without any help the edge is a real one. With a lot it is as if the blade were larger.
    private static readonly double[] Rims = { 0.012, 0.012, 0.025 }, Leans = { 1.0, 0.0, 0.0 };
    public static double Rim(HelpLevel help) => Rims[(int)help];
    public static double Lean(HelpLevel help) => Leans[(int)help];

    // No arm is faster (m/s for the middle of the blade, rad/s for its turning).
    public static double MaxBatSpeed = 25.0, MaxTurning = 60.0;

    // The speed of a slow bat is taken from its way through the last so many seconds, that of a fast one from three pictures.
    // m/s where the ball touches it: up to here it is slow, from there on fast.
    public static double CalmFor = 0.057, CalmBelow = 1.5, QuickAbove = 3.0;

    // And only when the bat has moved steadily for CalmAfter seconds: off a straight way by no more than CalmWithin times what
    // the held bat trembles. From CalmNever times on, the three pictures count alone, or a short push and a soft catch would
    // be read wrong. More than MostJitter (metres) is never taken for trembling. With both at 0 it is as in 0.7.0.
    public static double CalmAfter = 0.100, CalmWithin = 1.0, CalmNever = 1.3, MostJitter = 0.003;

    // A ball that would leave a flat bat slower than this (m/s) lies down on it. Rolling friction: share of its weight.
    public static double LiesBelow = 0.30, RollRubs = 0.01, RollRubsALot = 0.02;

    // It leaves when the bat falls away from it by this much more (m/s2) than the ball can fall, over a stretch of so many
    // seconds. How it leaves then comes from shorter stretches.
    public static double LeavesBelow = 3.0, LeavesWithin = 0.080, LeftWithin = 0.035;

    // Seconds in which the ball that is drawn slides onto its free way when it leaves, and the largest step (metres) that is
    // bridged like that.
    public static double LeaveBlend = 0.060, MostLeaveGap = 0.05;

    // Seconds until the ball feels that the bat was tilted, or it would follow the trembling.
    public static double TiltCalm = 0.040;

    // The slow bat counts this share of the swing, but for whoever wants no help. A slower rubber alone hardly helps a beginner.
    public static double SlowShare = 0.70;

    // A bat gives way where it is struck beside its middle, so the ball gets slower there: the ball's mass against what the
    // bat weighs at 56 mm towards the tip and at 60 mm to the side.
    public static double GivesAtTip = 0.0067, GivesAside = 0.027;

    // Help for returns: degrees it turns at most, share it slows down at most, and how far beside the table is a near miss.
    public static double LittleTurn = 3.0, LittleSlow = 0.07, LittleNear = 0.25;
    public static double ALotTurn = 7.0, ALotSlow = 0.15, ALotNear = 0.60;

    // Help for serves, a little and a lot: degrees and share of the speed. A serve has to hit two courts.
    public static double ServeTurn = 6.0, ServeTurnALot = 9.0, ServeChange = 0.15, ServeChangeALot = 0.25;
}
