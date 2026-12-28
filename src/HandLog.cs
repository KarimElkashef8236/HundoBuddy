using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// One line in the log for something your hands tried and didn't get, or got and lost, with the numbers that say why.
/// Without it, an evening in which nothing could be grabbed leaves no trace. Never a name, and seldom enough that the
/// log stays readable.
/// </summary>
internal static class HandLog
{
    private const float Every = 5f; // Seconds between two lines of the same kind.

    private static readonly Dictionary<string, float> Next = new();

    /// <param name="kind">Which kind of thing this is about, for counting.</param>
    public static void Say(string kind, string text)
    {
        float now = Time.unscaledTime;
        if (Next.TryGetValue(kind, out float next) && now < next)
        {
            return;
        }
        Next[kind] = now + Every;
        Plugin.Log.LogInfo($"Hands: {kind}: {text}");
    }
}
