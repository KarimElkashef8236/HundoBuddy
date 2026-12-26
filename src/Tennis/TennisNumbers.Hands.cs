using UnityEngine;

namespace HundoBuddy.Tennis;

internal static partial class TennisNumbers
{
    // Seconds that SteamVR carries the bat ahead beyond its own two pictures, 0 to 0.040. Kept for each driver.
    public static double BatAhead = 0.0;

    // Seconds between the picture and the buzz, 0 to 0.080. A streamed picture arrives later than a vibration.
    public static double BuzzDelay = 0.025;

    // Seconds that Y or B have to be held for the game's menu.
    public static double MenuHold = 0.6;

    // The middle of a handle in the right fist, in metres from the controller (right, up, ahead), and how many degrees
    // the handle points up from straight ahead. The left hand has the mirror image.
    public static Vector3 HandlePlace = new Vector3(-0.007f, -0.002f, -0.102f);
    public static float HandleTilt = 20.6f;

    // Metres from the middle of the handle to the middle of the blade, and to the lower end of the handle that is drawn.
    public static float ToBlade = 0.11f, ToHandleEnd = 0.054f;

    // The free hand. The palm lies this far behind the middle of its fist; the fingertip is that far from the palm
    // (towards the thumb, out of the palm, along the fingers), as on the glove that points.
    public static float PalmBehind = 0.02f;
    public static Vector3 FingerTip = new Vector3(0.025f, 0.004f, 0.102f);

    // One line in the log for each stroke: how fast SteamVR says the bat was, and how fast it was shown.
    public static bool ShowNumbers = false;
}
