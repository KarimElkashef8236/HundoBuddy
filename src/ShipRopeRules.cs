using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// How a rope from the Cyclops pulls a Prawn Suit. Sums only, no game objects, so it can be tested on its own.
///
/// The game's own hook pulls with full strength from the first moment and always, until the suit hits what it holds. This
/// one is slack until the ship has gone far enough. Then it pulls more the more it is stretched, and that takes a moment
/// to build up, so a ship that sets off, or is already under way, doesn't tear at you.
/// </summary>
internal static class ShipRopeRules
{
    // Not constants, so they can be tried out while the game runs. Metres and seconds.
    internal static float Stiff = 4f, Damp = 4f; // Together, it comes to rest without bouncing.
    internal static float Sideways = 0.35f;      // How much of a swing from side to side is gone after a second.
    internal static float Hardest = 26f, Grows = 14f, Fades = 40f;
    internal static float Shortest = 9f, Longest = 45f;
    internal static float Reel = 4f, ReelGrows = 8f;
    internal static float Slips = 15f;           // Stretched further, something holds the suit back.
    internal static float LightBump = 6f;        // Slower, bumping into the ship does no damage.

    private const float Deadzone = 0.5f;

    /// <summary>How hard it pulls along the rope after this step.</summary>
    /// <param name="stretch">How much longer than its length. Below zero, it is slack.</param>
    /// <param name="opening">How fast that grows.</param>
    /// <param name="water">What the water costs along the rope, which has to be pulled as well.</param>
    /// <param name="before">How hard it pulled in the last step.</param>
    public static float Pull(float stretch, float opening, float water, float before, float time)
    {
        float wanted = stretch > 0f ? Mathf.Clamp(Stiff * stretch + Damp * opening + Mathf.Max(0f, water), 0f, Hardest) : 0f;
        return Mathf.MoveTowards(before, wanted, (wanted > before ? Grows : Fades) * time);
    }

    /// <summary>What the rope does to the suit in this step, as an acceleration.</summary>
    /// <param name="rope">From the suit to the hook.</param>
    /// <param name="mine">The speed of the suit.</param>
    /// <param name="hook">The speed of the hook.</param>
    public static Vector3 Force(Vector3 rope, Vector3 mine, Vector3 hook, float length, float drag, ref float pull, float time)
    {
        float distance = rope.magnitude;
        if (distance < 0.1f)
        {
            pull = 0f;
            return Vector3.zero;
        }
        Vector3 along = rope / distance;
        Vector3 past = hook - mine;
        float opening = Vector3.Dot(past, along);
        pull = Pull(distance - length, opening, drag * Vector3.Dot(mine, along), pull, time);
        Vector3 aside = past - along * opening;
        return along * pull + aside * (Sideways * Mathf.Clamp01(pull / 3f));
    }

    /// <summary>How fast the rope gets longer. It starts and stops softly.</summary>
    /// <param name="stick">1 forward, which shortens it, and -1 back.</param>
    public static float ReelSpeed(float stick, float before, float time)
    {
        float wanted = Mathf.Abs(stick) < Deadzone ? 0f : -Mathf.Sign(stick) * Reel;
        return Mathf.MoveTowards(before, wanted, ReelGrows * time);
    }

    /// <summary>
    /// The length after this step. A rope that is pulled in while it is slack is first pulled tight, so that you feel it
    /// at once.
    /// </summary>
    public static float NewLength(float length, float distance, float speed, float time)
    {
        if (speed < 0f)
        {
            length = Mathf.Min(length, Mathf.Max(distance, Shortest));
        }
        return Mathf.Clamp(length + speed * time, Shortest, Longest);
    }
}
