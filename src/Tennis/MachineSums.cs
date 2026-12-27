using System;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// How the ball machine moves and shines. All of it follows from what the machine has thrown and will throw, so the look can
/// never change a ball. Its own axes: z towards the player, y up, zero where a ball starts.
/// </summary>
internal static class MachineSums
{
    /// <summary>Seconds. The lamp says "now" this long before a throw, and is green for this long after it.</summary>
    internal static float LampBefore = 0.50f, FlashFor = 0.45f;

    /// <summary>Seconds after a throw at which the head begins to turn to the next one, and how long it takes.</summary>
    internal static float TurnsAfter = 0.35f, TurnsFor = 0.80f;

    /// <summary>Turns a second of its two wheels, and the balls in one layer of the hopper.</summary>
    internal static float WheelSpeed = 2.5f;
    internal const int InLayer = 4;

    private static float _lampRises = 0.10f; // Seconds.
    private static Color _off = new(0.16f, 0.13f, 0.09f), _amber = new(1f, 0.62f, 0.12f), _green = new(0.25f, 1f, 0.45f);

    /// <summary>Which way the machine stands.</summary>
    public static Quaternion Stands(Side player) => Sides.Sign(player) > 0 ? new Quaternion(0f, 0f, 0f, 1f) : new Quaternion(0f, 1f, 0f, 0f);

    /// <summary>How the head has to be turned so that a ball leaves it straight: to the side and up, in radians.</summary>
    public static Vector2 AimOf(V3 speed, Side player)
    {
        double end = Sides.Sign(player), ahead = speed.x * end, right = speed.y * end;
        return new Vector2((float)Math.Atan2(right, ahead), (float)Math.Atan2(speed.z, Math.Sqrt(ahead * ahead + right * right)));
    }

    /// <summary>The fork's share of that, around y, and the head's, around x.</summary>
    public static Quaternion ToSide(float angle) => new(0f, (float)Math.Sin(angle / 2.0), 0f, (float)Math.Cos(angle / 2.0));

    public static Quaternion Up(float angle) => new((float)-Math.Sin(angle / 2.0), 0f, 0f, (float)Math.Cos(angle / 2.0));

    /// <summary>Both wheels push the ball ahead with the side that touches it, so they turn against each other.</summary>
    public static Quaternion Wheel(bool isTop, float turns) => Up((isTop ? 1f : -1f) * turns * 2f * Mathf.PI);

    /// <summary>How far the head has got on its way from the last throw to the next one, 0 to 1.</summary>
    public static float Turned(double sinceThrow)
    {
        double u = Math.Max(0.0, Math.Min(1.0, (sinceThrow - TurnsAfter) / TurnsFor));
        return (float)(u * u * (3.0 - 2.0 * u));
    }

    /// <summary>The lamp's colour. Its alpha is how brightly it shines: that is for the glow around it.</summary>
    /// <param name="toThrow">Seconds until the next throw, or infinity.</param>
    public static Color Lamp(double toThrow, double sinceThrow)
    {
        float amber = toThrow <= LampBefore ? Mathf.Clamp01((float)(LampBefore - toThrow) / _lampRises) : 0f;
        float green = sinceThrow >= 0.0 && sinceThrow < FlashFor ? 1f - (float)sinceThrow / FlashFor : 0f;
        Color seen = Color.Lerp(Color.Lerp(_off, _green, green), _amber, amber);
        seen.a = Mathf.Max(green, amber);
        return seen;
    }

    /// <summary>How many layers of balls still lie in the hopper.</summary>
    public static int Layers(int left) => (left + InLayer - 1) / InLayer;
}
