using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// How a friend's Seaglide pulls you. You swim as fast as they do, plus or minus what closes the gap to your place just
/// behind them. A rope that only pulls won't do: in a simulated turn it flung you out by ten metres.
///
/// It only ever says how fast you should swim, so the game still stops you at walls. There is a limit to how quickly
/// that speed changes, so setting off and stopping are softer for you than for them.
///
/// Sums only, no game objects, so it can be tested on its own.
/// </summary>
internal static class GlideRope
{
    // Not constants, so they can be tried out while the game runs.
    internal static float Length = 0.8f;     // Metres from you to the spot above their shoulders.
    internal static float CatchUp = 0.3f;    // Seconds in which a small gap closes.
    internal static float Gentle = 16f;      // Metres per second, per second. The Seaglide itself pulls at up to 36.
    internal static float Hardest = 32f;     // Only when they turn round and shoot past you.

    private const float Brake = 12f;         // Closes a gap no faster than this could stop again, so you don't overshoot.
    private const float LongAt = 1.2f, LongestAt = 3f; // Metres. In between, the pull goes from gentle to hard.
    private const float Fastest = 18f;       // Metres per second.
    private const float Moving = 1f;         // Slower than this, a friend has no direction to be behind.
    private const float SwingTime = 1f;      // Seconds, at walking pace. At speed you are behind them in a quarter of it.

    /// <summary>Your speed after this physics step.</summary>
    /// <param name="toFriend">From you to the spot you hang on to.</param>
    /// <param name="ahead">Which way from you that spot should be. See Swing.</param>
    public static Vector3 Pull(Vector3 mine, Vector3 friend, Vector3 toFriend, Vector3 ahead, float time)
    {
        Vector3 gap = toFriend - ahead * Length;
        float size = gap.magnitude;
        Vector3 closing = size > 0.001f ? gap / size * Mathf.Min(size / CatchUp, Mathf.Sqrt(2f * Brake * size)) : Vector3.zero;
        Vector3 next = mine + Vector3.ClampMagnitude(friend + closing - mine, Strength(toFriend.magnitude) * time);
        return Vector3.ClampMagnitude(next, Fastest);
    }

    /// <summary>
    /// Which way from you they should be, after this step. While they wait, that is where they were when you took hold.
    /// Once they move, it turns towards where they are going, so you end up behind them, on the way they have taken.
    /// </summary>
    internal static Vector3 Swing(Vector3 ahead, Vector3 friend, float time)
    {
        float speed = friend.magnitude;
        if (speed < Moving)
        {
            return ahead;
        }
        Vector3 turned = Vector3.Lerp(ahead, friend / speed, 1f - Mathf.Exp(-time * Mathf.Min(speed, 4f) / SwingTime));
        return turned.sqrMagnitude > 0.01f ? turned.normalized : friend / speed;
    }

    /// <summary>How quickly your speed may change: more, the further you are stretched apart.</summary>
    internal static float Strength(float distance) => Mathf.Lerp(Gentle, Hardest, (distance - LongAt) / (LongestAt - LongAt));

    /// <summary>How much of an upward speed is left this close to the surface. The same sum as the game's own swimming.</summary>
    internal static float Rise(float height, float water)
    {
        const float From = -0.5f, To = 0.52f;
        return height < water + From ? 1f : Mathf.Pow(Mathf.Clamp01((water + To - height) / (To - From)), 0.3f);
    }
}
