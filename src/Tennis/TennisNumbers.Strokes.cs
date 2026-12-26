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

    // Metres around the blade that still count as the blade, usually and with a lot of help.
    public static double Rim = 0.012, RimALot = 0.025;

    // No arm is faster (m/s for the middle of the blade, rad/s for its turning).
    public static double MaxBatSpeed = 25.0, MaxTurning = 60.0;

    // The slow bat counts this share of the swing. A slower rubber alone hardly helps a beginner.
    public static double SlowShare = 0.70;

    // Help for returns: degrees it turns at most, share it slows down at most, and how far beside the table is a near miss.
    public static double LittleTurn = 3.0, LittleSlow = 0.07, LittleNear = 0.25;
    public static double ALotTurn = 7.0, ALotSlow = 0.15, ALotNear = 0.60;

    // Help for serves, a little and a lot: degrees and share of the speed. A serve has to hit two courts.
    public static double ServeTurn = 6.0, ServeTurnALot = 9.0, ServeChange = 0.15, ServeChangeALot = 0.25;
}
