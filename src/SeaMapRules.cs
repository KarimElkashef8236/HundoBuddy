using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The sums behind the sea map. Plain numbers, so they can be tested.
///
/// Everything on the map hangs on one scale. The game draws the red ball with a radius of 75 cm at full noise, and at
/// full noise creatures hear the ship at 150 metres. So at 1:200 the ball is exactly as big as the ship is loud.
/// </summary>
internal static class SeaMapRules
{
    // ---------- Scale ----------

    internal const float TrueScale = 0.005f;   // Metres on the map for one metre of sea.
    internal const float Reach = 160f;         // Metres. A bit more than the furthest any creature hears the ship.
    internal const float ChunkSize = 128f;     // Metres of sea along one side of a piece of ground.
    internal const float MetresPerUnit = 4f;   // In the pieces' own measure.
    private const float ShipLength = 54f, SmallShipLength = 0.425f;

    /// <summary>What the game calls the scan size of a blip: how many metres of sea fit in its display size.</summary>
    internal static float ScanSize(float displaySize, float scale) => displaySize / Mathf.Max(scale, 0.0001f);

    /// <summary>How much smaller the little Cyclops in the middle has to be to fit the rest.</summary>
    internal static float ShipSize(float scale) => scale * ShipLength / SmallShipLength;

    /// <summary>Whether a blip is so far off that it goes, with some room so it doesn't come and go at the edge.</summary>
    internal static bool TooFar(float squaredDistance) => squaredDistance > Reach * 1.05f * (Reach * 1.05f);

    // ---------- Pieces of ground ----------

    /// <summary>
    /// How far a piece of ground is from a point, along the sea and up or down. Both 0 when the point is over it or in it.
    /// </summary>
    internal static void Gap(Vector3 point, Int3 chunk, out float along, out float upDown)
    {
        float x = Gap(point.x, chunk.x), z = Gap(point.z, chunk.z);
        along = Mathf.Sqrt(x * x + z * z);
        upDown = Gap(point.y, chunk.y);
    }

    private static float Gap(float at, int chunk)
    {
        float start = chunk * ChunkSize;
        return at < start ? start - at : Mathf.Max(0f, at - start - ChunkSize);
    }

    /// <summary>
    /// Whether any of a piece can be seen. The glowing look fades out at a distance from its middle, and up and down it
    /// already does so at half of that.
    /// </summary>
    /// <param name="sight">Metres of sea from the middle to where it has faded out.</param>
    /// <param name="margin">Extra metres, so that a piece is there before it is needed.</param>
    internal static bool InSight(Vector3 middle, Int3 chunk, float sight, float margin)
    {
        Gap(middle, chunk, out float along, out float upDown);
        return along <= sight + margin && upDown <= sight * 0.5f + margin;
    }

    internal static int ChunkAt(float at) => Mathf.FloorToInt(at / ChunkSize);

    // ---------- Names ----------

    internal const int MostNames = 6, MostUnasked = 4;
    internal const float RedFor = 15f;   // Seconds a blip stays red at least. The game's own number.
    private const float WarnAgain = 30f; // Seconds, for the same creature.
    private const float Forgotten = 3f;  // Seconds. The other game sends its news twice a second.

    /// <summary>
    /// Whether a creature gets a name. From the helm you only see those that matter now, so that the driver isn't
    /// surrounded by text. The list is sorted by the order below.
    /// </summary>
    /// <param name="special">Marked, pointed at, or hunting the ship.</param>
    internal static bool GetsName(int place, bool special, bool steering) =>
        place < MostNames && (special || (!steering && place < MostUnasked));

    /// <summary>The lower, the sooner it gets a name.</summary>
    internal static float Order(bool special, float distance) => special ? distance - 100000f : distance;

    /// <summary>Metres for a text, in steps of ten so that it doesn't flicker.</summary>
    internal static int Rounded(float metres) => Math.Max(10, (int)Math.Round(metres / 10f) * 10);

    /// <summary>The same, but what is shown stays until it is clearly wrong. Right between two steps it would flicker.</summary>
    internal static int Rounded(float metres, int shown) =>
        shown > 0 && Math.Abs(metres - shown) < 7f ? shown : Rounded(metres);

    /// <summary>Whether two names of this size don't overlap. All in metres, and measured between their middles.</summary>
    internal static bool IsClear(float side, float up, float width, float height) =>
        Mathf.Abs(side) >= width || Mathf.Abs(up) >= height * 0.99f;

    internal static bool MayWarn(float now, float last) => now - last >= WarnAgain;

    /// <summary>
    /// Whether a creature that another game moves still counts as angry here although that game has gone quiet about it.
    /// </summary>
    internal static bool IsStale(float anger, float now, float lastNews) => anger > 0f && now - lastNews > Forgotten;

    // ---------- Pointing and touching ----------

    internal const float PointWithin = 2f;     // Metres from your eyes to the map, and from the pointer to a blip.
    private const float SteadyEnough = 0.9976f; // The cosine of 4 degrees.

    /// <summary>How well a pointer is on something: 1 is dead on. 0 when it is too far beside it or away.</summary>
    internal static float Aim(Vector3 from, Vector3 direction, Vector3 at)
    {
        Vector3 to = at - from;
        float distance = to.magnitude;
        if (distance < 0.01f || distance > PointWithin)
        {
            return 0f;
        }
        float straight = Vector3.Dot(direction, to) / (distance * Mathf.Max(0.0001f, direction.magnitude));
        return straight >= SteadyEnough ? straight : 0f;
    }

    /// <summary>
    /// Whether a blip is nearer than what the game found to use. When nothing is right under the pointer, the game pushes
    /// a ball along it to find what is beside it. The ball starts its own radius ahead and may touch with its far side, so
    /// what it finds can be further away than the game says, by up to the whole width of the ball.
    /// </summary>
    /// <param name="blip">Metres from the pointer to the blip.</param>
    /// <param name="found">Metres to the other thing, as the game says.</param>
    /// <param name="ball">The radius of the ball that found it. Below 0 when it is right under the pointer.</param>
    internal static bool IsNearer(float blip, float found, float ball) => blip < found + 2f * Mathf.Max(0f, ball);

    private const float BesideAngle = 7f, BesideMetres = 6f; // The bodies are large, and their middle may be far from the head.

    /// <summary>
    /// How far a creature is from the middle of a camera's picture, in degrees. Infinite when it isn't meant: outside a
    /// narrow cone, which close by is as wide as a large creature.
    /// </summary>
    internal static float Beside(Vector3 from, Vector3 direction, Vector3 at)
    {
        Vector3 to = at - from;
        float distance = to.magnitude, angle = Vector3.Angle(direction, to);
        if (distance < 0.01f || angle >= 90f)
        {
            return float.PositiveInfinity;
        }
        return angle <= BesideAngle || distance * Mathf.Sin(angle * Mathf.Deg2Rad) <= BesideMetres ? angle : float.PositiveInfinity;
    }

    // ---------- Telling the driver ----------

    /// <summary>
    /// Where something is, the way a crew says it: "2 o'clock, 80 m, below". The bow is 12 o'clock.
    /// </summary>
    /// <param name="aboard">Its place in the ship's axes: the bow is at negative z, starboard at negative x.</param>
    internal static string Direction(Vector3 aboard)
    {
        float level = Mathf.Sqrt(aboard.x * aboard.x + aboard.z * aboard.z);
        string metres = $"{Rounded(aboard.magnitude)} m", height = aboard.y > 0f ? "above" : "below";
        if (level < Mathf.Abs(aboard.y) * 0.25f)
        {
            return $"right {height}, {metres}"; // An hour would mean nothing.
        }
        return $"{Hour(aboard)} o'clock, {metres}" + (Mathf.Abs(aboard.y) > level * 0.5f ? ", " + height : "");
    }

    internal static int Hour(Vector3 aboard)
    {
        int hour = (int)Math.Round(Math.Atan2(-aboard.x, -aboard.z) / (Math.PI / 6.0));
        return hour <= 0 ? hour + 12 : hour;
    }
}

/// <summary>
/// Decides when a fingertip touches a blip: it has to come from well outside, so that a hand that rests over the map or
/// moves about inside it does nothing. And it has to come by itself: the blips move too, when the ship turns or a creature
/// swims by, and one that drifts into a resting hand isn't touched.
/// </summary>
internal sealed class BlipTouch
{
    internal const float Touching = 0.03f, Outside = 0.07f; // Metres from the fingertip to the nearest blip.
    internal const float Closer = 0.02f;                    // Metres that the finger has to come closer by its own movement.
    internal const float Pause = 0.5f;                      // Seconds.

    private bool _armed;
    private Vector3 _from; // Where the fingertip was when it was last clear of every blip.
    private float _quietUntil;

    /// <summary>No finger to follow right now.</summary>
    public void Lost() => _armed = false;

    /// <param name="tip">The fingertip, in the ship's axes.</param>
    /// <param name="blip">The blip nearest to it, also in the ship's axes. Null when there is none.</param>
    /// <returns>True in the one frame in which it touches.</returns>
    public bool Step(float now, Vector3 tip, Vector3? blip)
    {
        float nearest = blip.HasValue ? Vector3.Distance(tip, blip.Value) : float.PositiveInfinity;
        if (nearest > Outside)
        {
            _armed = true;
            _from = tip;
            return false;
        }
        // How far the blip would be now if the finger had stayed where it was tells how much of the way was the finger's.
        if (nearest > Touching || !_armed || now < _quietUntil || Vector3.Distance(_from, blip.Value) - nearest < Closer)
        {
            return false;
        }
        _armed = false;
        _quietUntil = now + Pause;
        return true;
    }
}
