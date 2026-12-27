using UnityEngine;

namespace HundoBuddy;

/// <summary>Which way figures on maps and the "look here" pin turn. Pure sums.</summary>
internal static class MapRules
{
    private const float Overhead = 0.1f; // Nearer to straight up or down than this, there is no way ahead.

    /// <summary>The way something faces, seen from above. False while it points straight up or down: keep the last one then.</summary>
    /// <param name="forward">One long.</param>
    public static bool Heading(Vector3 forward, out Vector3 ahead)
    {
        float level = Mathf.Sqrt(forward.x * forward.x + forward.z * forward.z);
        ahead = level > Overhead ? new Vector3(forward.x / level, 0f, forward.z / level) : Vector3.forward;
        return level > Overhead;
    }

    /// <summary>
    /// The way the pin's face looks. It turns to your eyes, and leans back or forward when you are far above or below, but
    /// never so far that it lies down. Right above or below it keeps the way it had.
    /// </summary>
    /// <param name="toEyes">From the marker to your eyes.</param>
    /// <param name="last">The way it looks now.</param>
    public static Vector3 PinFaces(Vector3 toEyes, Vector3 last, float mostLean)
    {
        float far = toEyes.magnitude;
        if (far < 0.01f)
        {
            return last;
        }
        if (!Heading(toEyes / far, out Vector3 ahead) && !Heading(last, out ahead))
        {
            ahead = Vector3.forward;
        }
        float lean = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(toEyes.y / far, -1f, 1f)), -mostLean, mostLean);
        return ahead * Mathf.Cos(lean) + Vector3.up * Mathf.Sin(lean);
    }
}
