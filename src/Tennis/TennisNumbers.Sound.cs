namespace HundoBuddy.Tennis;

internal static partial class TennisNumbers
{
    // Seconds that all sounds come later than worked out, -0.040 to 0.060. Kept for each driver.
    public static double SoundDelay = 0.0;

    // Seconds from the moment a picture is asked for until it is seen in a headset with a streamed picture, about.
    public static double PictureTakes = 0.050;

    // A stroke is brushed at most so many times as fast as the blade itself moves along its face. 1e9: the spin of the ball
    // that comes counts all by itself, as in 0.7.0.
    public static double OwnBrush = 1.0;

    // m/s from which the blade is heard and felt when it knocks against the table. 1e9: never.
    public static double KnocksFrom = 0.15;

    // How loud a ball is that rolls on the bat, against a hard stroke. 0: silent.
    public static double RollIsLoud = 0.25;
}
