using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Says it when the headset asks for more pictures than this PC can make, and which rate would be smoother.
///
/// A picture that isn't ready in time waits for the headset's next turn. So a PC that could make 100 a second gets only 60
/// out of a headset at 120 Hz, but 90 out of one at 90 Hz. Only the player can change that, in the headset's settings.
/// It is only said when the lower rate can really be held: otherwise he would get half of that.
/// </summary>
internal static class FrameRateHint
{
    private const float Half = 0.6f, Spare = 0.9f;
    private const int Minutes = 5, Evenings = 5;

    private static ConfigEntry<bool> _on;
    private static int _slow;

    /// <summary>Since the game was started. Once is enough, whoever says it: the tables have such a hint, too.</summary>
    internal static bool IsSaid { get; set; }

    public static void Bind(ConfigFile config) => _on = config.Bind("Performance", "RateHints", true,
        "Says once in an evening when your headset asks for more pictures than your PC can make, and which rate would be smoother.");

    /// <summary>A minute in the world is over.</summary>
    /// <param name="asked">Pictures a second that the headset wants.</param>
    /// <param name="gpu">What the graphics card needed for a picture, and</param>
    /// <param name="cpu">the game. Milliseconds.</param>
    /// <param name="spare">What share of that time would be left with the smallest picture.</param>
    public static void See(float rate, float asked, float gpu, float cpu, float spare)
    {
        _slow = rate < asked * Half ? _slow + 1 : 0;
        if (_slow < Minutes || IsSaid || !_on.Value)
        {
            return;
        }
        int better = Better(asked, gpu, cpu, spare);
        if (better == 0)
        {
            return; // The line about the frame rate has the numbers.
        }
        IsSaid = true;
        if (HandHint.Count("headset-rate", Evenings))
        {
            GameMessages.Show($"Set your headset to {better} Hz for a smoother picture.");
        }
    }

    public static void Clear() => _slow = 0;

    /// <summary>The highest usual rate that can be held, or 0 when none of the lower ones can.</summary>
    internal static int Better(float asked, float gpu, float cpu, float spare) =>
        gpu <= 0f ? 0
        : asked > 95f && Holds(90f, gpu, cpu) ? 90
        : asked > 77f && Holds(72f, gpu * Mathf.Min(1f, spare), cpu) ? 72 // The last one, so here the picture may get smaller for it.
        : 0;

    private static bool Holds(float rate, float gpu, float cpu) => Mathf.Max(gpu, cpu) <= 1000f / rate * Spare;
}
