using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Short notes in the game's own message corner, where Nitrox also shows who joined. They wait until the
/// loading screen is gone, so they aren't missed, and are always written to the log as well. Chat lines use the
/// same corner (see VrChat), but are never logged. News about a friend in trouble goes before everything else.
/// </summary>
internal static class GameMessages
{
    private const float Spacing = 1.5f;
    private const int MaxWaiting = 20;

    private static readonly Queue<string> Waiting = new(), Urgent = new();
    private static string _last; // The newest one in the line.
    private static bool _leftOut;
    private static float _nextAt;

    /// <param name="logged">What to write in the log instead, for a message with a player's name in it.</param>
    public static void Show(string message, string logged = null)
    {
        if (Waiting.Count > 0 && _last == message)
        {
            return; // Once is enough, for example when someone keeps pressing a switch that is off.
        }
        Plugin.Log.LogWarning(logged ?? message);
        if (Plugin.ShowMessages.Value)
        {
            Add(message);
        }
    }

    /// <summary>A chat line. Never written to the log. When too many are waiting, new ones are left out, and it says so.</summary>
    public static void ShowChat(string line)
    {
        if (Waiting.Count < MaxWaiting)
        {
            Add(line);
        }
        else
        {
            _leftOut = true;
        }
    }

    /// <summary>A friend is in trouble: shown before anything that is waiting. Has their name in it, so it is never logged.</summary>
    public static void ShowUrgent(string message) => Urgent.Enqueue(message);

    // Only the newest one is compared above: "on", "off", "on" has to end with "on".
    private static void Add(string message)
    {
        Waiting.Enqueue(message);
        _last = message;
    }

    public static void Clear()
    {
        Waiting.Clear();
        Urgent.Clear();
        _leftOut = false;
    }

    /// <summary>The next line to show, or null.</summary>
    internal static string Next()
    {
        if (Urgent.Count > 0)
        {
            return Urgent.Dequeue();
        }
        if (Waiting.Count > 0)
        {
            return Waiting.Dequeue();
        }
        if (_leftOut)
        {
            _leftOut = false;
            return "Some chat lines were left out, there were too many at once.";
        }
        return null;
    }

    /// <summary>Called every frame by the plugin.</summary>
    public static void Tick()
    {
        if ((Waiting.Count == 0 && Urgent.Count == 0 && !_leftOut) || (Urgent.Count == 0 && Time.unscaledTime < _nextAt)
            || !Player.main || WaitScreen.IsWaiting)
        {
            return;
        }
        _nextAt = Time.unscaledTime + Spacing;
        ErrorMessage.AddMessage(Next());
    }
}
