using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The sums of foam, without the game around them so that they can be tested.
///
/// A place at the edge of your view is an angle around the middle and how far out it is: 1 is about where the picture
/// ends. Foam never comes nearer to the middle than where it landed. So it doesn't slide straight down, which from the top
/// would take it right across what you are looking at: it runs down along the rim, and outwards.
/// </summary>
internal static class FoamRules
{
    // Not constants, so they can be tried out while the game runs.
    internal static float Reach = 3.5f, AimAt = 0.45f; // Metres: how far the jet goes, and how near it must pass.
    internal static float Nearest = 0.78f, Spread = 0.2f;
    internal static float Distance = 0.6f;             // Metres from your eyes. Nearer is hard to look at in a headset.
    internal static float Smallest = 0.05f, Biggest = 0.08f;
    internal static float Shortest = 5f, Longest = 7f; // Seconds.
    internal static float VrEdge = 0.95f;              // How far a headset's picture goes to the side, per metre ahead.
    internal static float WaveSpeed = 0.7f, WaveNear = 0.6f, WipesWithin = 32f;
    internal static float FastestHand = 8f;            // Metres per second. What is faster is a controller that was found again.

    private const float Lands = 0.12f, Down = -Mathf.PI / 2f;

    // ---------- Hitting somebody ----------

    /// <summary>Whether a jet passes near this point, and close enough.</summary>
    internal static bool Hits(Vector3 nozzle, Vector3 way, Vector3 point)
    {
        float along = Vector3.Dot(point - nozzle, way);
        return along > 0.1f && along < Reach && (point - nozzle - way * along).sqrMagnitude < AimAt * AimAt;
    }

    /// <summary>Whether somebody can be foamed: never when they fight for their life.</summary>
    internal static bool MayBeFoamed(float air, float capacity, float health, bool trouble) =>
        air > TroubleWatch.LowAirBelow(capacity) && health > 0.35f && !trouble;

    // ---------- At the edge of your view ----------

    /// <summary>Which angle a new splash gets. It comes from the side the friend stands on.</summary>
    /// <param name="aside">How far to the right they stand: -1 left, 1 right, 0 in front of you or behind you.</param>
    /// <param name="luck">0 to 1.</param>
    internal static float Angle(float aside, float luck)
    {
        float half = Mathf.Lerp(Mathf.PI, Mathf.PI * 0.4f, Mathf.Abs(aside));
        return Turn((aside < 0f ? Mathf.PI : 0f) + (luck * 2f - 1f) * half);
    }

    /// <summary>One frame of running down along the rim.</summary>
    internal static void Slide(ref float angle, ref float far, float age, float dt)
    {
        float left = Turn(Down - angle);
        float step = Mathf.Min(0.12f * age, 0.45f) * dt;
        angle = Turn(angle + Mathf.Clamp(left, -step, step));
        far += (0.01f + 0.045f * age) * dt;
    }

    /// <summary>Which way from your eyes it is, with z ahead. Not of length 1.</summary>
    internal static Vector3 Way(float angle, float far, float edgeX, float edgeY) =>
        new(Mathf.Cos(angle) * far * edgeX, Mathf.Sin(angle) * far * edgeY, 1f);

    /// <summary>How much of its size a splash has: it bursts open when it lands.</summary>
    internal static float Size(float age) => Mathf.Lerp(0.35f, 1f, Mathf.Sqrt(Mathf.Clamp01(age / Lands)));

    /// <summary>How solid it is, 0 to 1. Zero when it is over.</summary>
    /// <param name="leaves">How long it takes to fade at the end.</param>
    internal static float Shown(float age, float lasts, float leaves) => Mathf.Clamp01(Mathf.Min(age / 0.05f, (lasts - age) / leaves));

    // ---------- Wiping it off ----------

    /// <summary>Whether a hand waves in front of your face.</summary>
    /// <param name="palm">From your eyes, with z ahead.</param>
    internal static bool Waves(Vector3 palm, float speed) =>
        speed > WaveSpeed && palm.z > 0.05f && palm.sqrMagnitude < WaveNear * WaveNear && Cos(palm, new Vector3(0f, 0f, 1f)) > 0.5f;

    /// <summary>Whether a hand that waves takes this splash with it.</summary>
    internal static bool Wipes(Vector3 palm, Vector3 splash) => Cos(palm, splash) > Mathf.Cos(WipesWithin * Mathf.Deg2Rad);

    // ---------- Looks ----------

    /// <summary>How bright white things are in the water: less at night and in the deep.</summary>
    internal static float LightInWater(float day, float depth) =>
        Mathf.Lerp(0.1f, 0.9f, day * Mathf.Exp(-Mathf.Max(0f, depth) / 90f));

    private static float Cos(Vector3 a, Vector3 b) => Vector3.Dot(a, b) / Mathf.Max(0.0001f, a.magnitude * b.magnitude);

    /// <summary>The same angle between -pi and pi.</summary>
    private static float Turn(float angle) => Mathf.Repeat(angle + Mathf.PI, Mathf.PI * 2f) - Mathf.PI;
}
