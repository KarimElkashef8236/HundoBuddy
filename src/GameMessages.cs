using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Short notes in the game's own message corner, where Nitrox also shows who joined. They wait until the
/// loading screen is gone, so they aren't missed, and are always written to the log as well. Chat lines use the
/// same corner (see VrChat), but are never logged.
/// </summary>
internal static class GameMessages
{
    private const float Spacing = 1.5f;
    private const int MaxWaiting = 20;

    private static readonly Queue<string> Waiting = new();
    private static float _nextAt;

    public static void Show(string message)
    {
        Plugin.Log.LogWarning(message);
        if (Plugin.ShowMessages.Value)
        {
            Waiting.Enqueue(message);
        }
    }

    /// <summary>A chat line. Never written to the log. When too many are waiting, new ones are dropped.</summary>
    public static void ShowChat(string line)
    {
        if (Waiting.Count < MaxWaiting)
        {
            Waiting.Enqueue(line);
        }
    }

    /// <summary>For news about another player, which has their name in it: shown, but never written to the log.</summary>
    public static void ShowUnlogged(string message) => Waiting.Enqueue(message);

    public static void Clear() => Waiting.Clear();

    /// <summary>Called every frame by the plugin.</summary>
    public static void Tick()
    {
        if (Waiting.Count == 0 || Time.unscaledTime < _nextAt || !Player.main || WaitScreen.IsWaiting)
        {
            return;
        }
        _nextAt = Time.unscaledTime + Spacing;
        ErrorMessage.AddMessage(Waiting.Dequeue());
    }
}
