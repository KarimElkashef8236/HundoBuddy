using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Vibrates the VR controllers, through SubmersedVR.
///
/// SubmersedVR's own vibrations are off unless the player turns them on. This calls the method underneath that
/// setting, so HundoBuddy has a switch of its own (Together.Vibration). Later pulses of a pattern wait here instead of
/// using SteamVR's start delay, which SubmersedVR never uses either.
/// </summary>
internal static class Haptics
{
    /// <summary>In the order of SubmersedVR's own list.</summary>
    public enum Hand { Left, Right, Both }

    private struct Pulse
    {
        public float At, Seconds, Hertz, Strength;
        public Hand Hand;
    }

    private const int MaxWaiting = 16;

    private static readonly List<Pulse> Waiting = new(MaxWaiting);
    private static readonly object[] Hands = new object[3]; // The same three, as SubmersedVR's type.
    private static bool _resolved;
    private static MethodInfo _play;

    /// <summary>Whether this SubmersedVR version has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (_resolved)
        {
            return _play != null;
        }
        _resolved = true;
        MethodInfo play = Hooks.FindType(Hooks.Submersed, "SubmersedVR.HapticsVR")?.GetMethod("PlayHapticsNew",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        ParameterInfo[] args = play?.GetParameters();
        if (args?.Length == 5 && args[0].ParameterType.IsEnum
            && Array.TrueForAll(args, a => a.Position == 0 || a.ParameterType == typeof(float)))
        {
            foreach (Hand hand in new[] { Hand.Left, Hand.Right, Hand.Both })
            {
                Hands[(int)hand] = Enum.Parse(args[0].ParameterType, hand.ToString());
            }
            _play = play;
            return true;
        }
        Plugin.Log.LogWarning("This SubmersedVR version can't vibrate the controllers the way HundoBuddy expects, so high fives and warnings aren't felt.");
        return false;
    }

    /// <summary>One pulse, now or a little later. Does nothing without VR.</summary>
    /// <param name="strength">0 to 1.</param>
    public static void Buzz(Hand hand, float seconds, float hertz, float strength, float delay = 0f)
    {
        if (!Hooks.SubmersedVr || !Plugin.Vibration.Value || Waiting.Count >= MaxWaiting)
        {
            return;
        }
        Waiting.Add(new Pulse { At = Time.unscaledTime + delay, Hand = hand, Seconds = seconds, Hertz = hertz, Strength = strength });
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        for (int i = Waiting.Count - 1; i >= 0; i--)
        {
            Pulse pulse = Waiting[i];
            if (Time.unscaledTime < pulse.At)
            {
                continue;
            }
            Waiting.RemoveAt(i); // First, so a pulse that fails isn't tried again.
            if (Resolve())
            {
                _play.Invoke(null, new[] { Hands[(int)pulse.Hand], 0f, pulse.Seconds, pulse.Hertz, pulse.Strength });
            }
        }
    }

    public static void Reset() => Waiting.Clear();
}
