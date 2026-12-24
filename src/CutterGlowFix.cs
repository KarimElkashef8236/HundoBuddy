using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Stops the laser cutter's glow from sweeping in from far away on the first cut of a sealed door.
///
/// A door remembers where its glow was and slides it to the next cutting point. It first notes that place as soon
/// as it is switched on, and Nitrox 1.8.1 switches a new object on at the centre of the map, before moving it to
/// where it belongs. So the first cut slides a bright streak from the centre of the map to the door, through
/// anyone in between.
///
/// Zero is the game's own "no place yet". With that put back, the first cut starts the glow right on the door.
/// </summary>
internal static class CutterGlowFix
{
    // Postfix on LaserCutObject.OnEnable().
    public static void OnEnable_Postfix(ref Vector3 ___matchingNodePos) => ___matchingNodePos = Vector3.zero;
}
