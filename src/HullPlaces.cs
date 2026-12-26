using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The four places on the outside of the Cyclops where a Seamoth or a Prawn Suit can be parked, and the ways in and out.
///
/// All of it is in the ship's own axes, in metres: the bow is -z, up is +y and the pilot's left is +x. They were measured
/// against the real shape of the hull. The front ones hang under the wide part of the wings, the back ones beside the
/// hull where the wings are narrow. A parked vehicle keeps half a metre from the hull, isn't in front of a window, a
/// camera, a light, the dive hatch, the propeller or a leak you have to weld, and its feet stay above the keel, so the
/// ship can still lie down on the sea floor.
///
/// They also keep clear of the ball around the bay doors (10.6 m around a point 9 m below the ship's middle). The ship
/// opens those doors and locks its hatches for as long as any vehicle is in there, so the middle of the ship is no place.
///
/// Plain sums without calls into Unity, so they can be tested without the game.
/// </summary>
internal static class HullPlaces
{
    public const int Count = 4;

    /// <summary>From a place straight out to the side, until the vehicle is well past the tip of the wing.</summary>
    public const float Out = 4.2f;

    /// <summary>How far to each side of the way in a vehicle may be to get parked.</summary>
    internal static float Reach = 2.5f;

    private const float Middle = -0.05f;  // The ship isn't quite in the middle of its own axes.
    private const float Before = 0.5f;    // Metres past the place, towards the hull.
    private const float Beyond = 2f;      // Metres past the end of the way out.
    private const float RoomToTurn = 1.6f; // Closer in than this, it makes a small bow outwards while it turns.

    private static readonly Vector3 FrontMoth = new(5.2f, -2.1f, -18.4f), FrontSuit = new(5.2f, -3.7f, -18.4f);
    private static readonly Vector3 BackMoth = new(5f, -1.8f, 6.5f), BackSuit = new(5f, -3.6f, 6.5f);
    private static readonly Vector3 FrontMount = new(5.2f, -0.05f, -18.4f), BackMount = new(3.5f, 0.2f, 6.5f);

    /// <summary>A parked vehicle faces the bow. Its own nose is +z.</summary>
    public static readonly Quaternion Facing = new(0f, 1f, 0f, 0f);

    public static string Name(int place) => (IsBack(place) ? "back " : "front ") + (Side(place) > 0f ? "left" : "right");

    public static bool IsBack(int place) => place >= 2;

    /// <summary>1 on the pilot's left, -1 on his right.</summary>
    public static float Side(int place) => (place & 1) == 0 ? 1f : -1f;

    /// <summary>Where the middle of a parked vehicle is.</summary>
    public static Vector3 At(int place, bool suit) =>
        Mirrored(IsBack(place) ? suit ? BackSuit : BackMoth : suit ? FrontSuit : FrontMoth, place);

    /// <summary>Where the clamps come out of the hull.</summary>
    public static Vector3 Mount(int place) => Mirrored(IsBack(place) ? BackMount : FrontMount, place);

    /// <summary>The end of the way out. From here on it is free.</summary>
    public static Vector3 Exit(int place, bool suit) => At(place, suit) + new Vector3(Side(place) * Out, 0f, 0f);

    private static Vector3 Mirrored(Vector3 left, int place) => new(Side(place) * left.x + Middle, left.y, left.z);

    /// <summary>
    /// How far a vehicle is from the way into a place. Up to Reach it can be parked. The way in goes a little further out
    /// than the way out, so it is found from the side.
    /// </summary>
    public static float Miss(Vector3 vehicle, int place, bool suit)
    {
        Vector3 from = vehicle - At(place, suit);
        float along = Side(place) * from.x;
        from.x = along - Mathf.Clamp(along, -Before, Out + Beyond);
        return from.magnitude;
    }

    /// <summary>How long the clamps take to pull it in, in seconds.</summary>
    public static float GlideTime(Vector3 from, int place, bool suit) => 1.6f + 0.15f * (At(place, suit) - from).magnitude;

    /// <summary>
    /// On the way in it first gets to the right height and turns, and only then moves in, or it would hit the wing.
    /// </summary>
    /// <param name="share">From 0 at the start to 1 at the end.</param>
    public static Vector3 GlideIn(Vector3 from, int place, bool suit, float share)
    {
        Vector3 to = At(place, suit);
        float side = Side(place), t = Mathf.Clamp01(share);
        float bow = Mathf.Max(0f, RoomToTurn - side * (from.x - to.x));
        float align = TurnShare(share), along = Smooth((t - 0.3f) / 0.7f);
        return new Vector3(
            from.x + (to.x - from.x) * along + side * bow * 4f * t * (1f - t),
            from.y + (to.y - from.y) * align,
            from.z + (to.z - from.z) * align);
    }

    /// <summary>How much of the turn towards the bow is done by then.</summary>
    public static float TurnShare(float share) => Smooth(share / 0.55f);

    /// <summary>From 0 to 1, starting and ending without a jerk.</summary>
    public static float Smooth(float share)
    {
        float t = Mathf.Clamp01(share);
        return t * t * (3f - 2f * t);
    }
}
