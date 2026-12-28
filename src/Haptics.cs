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
///
/// A new pulse can end the one that is still playing. So a hand that feels something strong, like a hit on the ship,
/// gets nothing weaker until that is over: turning the wheel would cut it off with its first tick.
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
    private static readonly float[] BusyUntil = new float[2], Playing = new float[2]; // Left and right.
    private static bool _resolved;
    private static MethodInfo _play;

    /// <summary>
    /// An open hand is where it can take hold of something. Strong enough to be felt through a loose grip on a Quest
    /// controller, whose motor needs a few hundredths of a second to get going.
    /// </summary>
    public static void InReach(int hand) => Buzz((Hand)hand, 0.04f, 150f, 0.45f);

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

    /// <summary>One pulse in this very moment, for something you hit. Buzz waits for the next frame.</summary>
    /// <param name="hand">Left or Right.</param>
    public static void Now(Hand hand, float seconds, float hertz, float strength)
    {
        if (!Hooks.SubmersedVr || !Plugin.Vibration.Value || !Resolve())
        {
            return;
        }
        BusyUntil[(int)hand] = Time.unscaledTime + seconds; // Whatever was playing: this one is felt.
        Playing[(int)hand] = strength;
        _play.Invoke(null, new[] { Hands[(int)hand], 0f, seconds, hertz, strength });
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
            if (Free(ref pulse.Hand, pulse.Strength, pulse.Seconds, Time.unscaledTime) && Resolve())
            {
                _play.Invoke(null, new[] { Hands[(int)pulse.Hand], 0f, pulse.Seconds, pulse.Hertz, pulse.Strength });
            }
        }
    }

    /// <summary>Whether a pulse gets through now, and in which hands. Remembers it if so.</summary>
    internal static bool Free(ref Hand hand, float strength, float seconds, float now)
    {
        bool left = hand != Hand.Right && !(now < BusyUntil[0] && strength < Playing[0]);
        bool right = hand != Hand.Left && !(now < BusyUntil[1] && strength < Playing[1]);
        if (!left && !right)
        {
            return false;
        }
        hand = left && right ? Hand.Both : left ? Hand.Left : Hand.Right;
        for (int i = 0; i < 2; i++)
        {
            if (i == 0 ? left : right)
            {
                BusyUntil[i] = now + seconds;
                Playing[i] = strength;
            }
        }
        return true;
    }

    public static void Reset()
    {
        Waiting.Clear();
        BusyUntil[0] = BusyUntil[1] = 0f;
    }
}
