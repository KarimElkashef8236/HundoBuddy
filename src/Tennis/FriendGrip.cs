using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// Where a friend's wrist is when they hold a bat, worked out backwards from the bat.
///
/// The bat is what must be right: you play against it. So the avatar's hand goes to the handle, instead of the bat going
/// to a hand that is drawn a moment too late and a few centimetres off.
/// </summary>
internal static class FriendGrip
{
    // In the axes of the bat as Unity has them: x across the blade, y to the tip, z out of the red side. For the right hand;
    // the left one is its mirror image. The palm looks the same way as the red side, and the thumb is on the blade's side.
    private static float _handle = 0.11f; // Metres from the middle of the blade down to the middle of the fist.
    private static float _toKnuckles = 0.07f, _behindHandle = 0.022f; // From the wrist to the handle: along the fingers, and out of the palm.

    // The hand's axes in those of the bat: forward along the fingers, up out of the palm.
    private static readonly Quaternion Right = new(0.5f, 0.5f, 0.5f, 0.5f), Left = new(0.5f, -0.5f, -0.5f, 0.5f);

    /// <param name="wrist">In the table's axes, as everything here.</param>
    /// <param name="way">Forward is where the fingers point, up is where the palm looks.</param>
    /// <param name="isPen">Held like a pen. Then the hand is where it would be with the bat in a fist, and the bat is turned in it.</param>
    public static void Wrist(in BatPose bat, bool isLeft, bool isPen, out Vector3 wrist, out Quaternion way)
    {
        Quaternion turned = TennisAxes.ToTable(bat.Way);
        Vector3 middle = TennisAxes.ToTable(bat.Place);
        if (isPen)
        {
            Vector3 blade = BatGrip.PenBlade(isLeft, out Quaternion pen);
            turned *= BatGrip.Back(pen);
            middle -= turned * blade;
        }
        wrist = middle + turned * new Vector3(isLeft ? _toKnuckles : -_toKnuckles, -_handle, -_behindHandle);
        way = turned * (isLeft ? Left : Right);
    }
}
