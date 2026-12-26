using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What an egg in the ship's aquarium does, as plain sums that can be tried without the game.</summary>
internal static class EggRules
{
    /// <summary>What is known about one egg in a tank.</summary>
    internal struct Clock
    {
        /// <summary>The game time at which it would have been laid, going by how far it is. Below zero is fine.</summary>
        public double Start;

        /// <summary>From 0 to 1. Never goes back.</summary>
        public float Progress;
    }

    /// <summary>What to say about an egg.</summary>
    internal enum State
    {
        Grows,
        Ready,
        NoRoom,
        NotWanted,
    }

    private const int MostLines = 3;

    /// <summary>The creatures that attack you, blow up or gas you in the wild.</summary>
    private static readonly HashSet<TechType> Dangerous = new()
    {
        TechType.BoneShark, TechType.Crabsnake, TechType.CrabSquid, TechType.Crash, TechType.Gasopod, TechType.LavaLizard,
        TechType.Mesmer, TechType.Sandshark, TechType.Shocker, TechType.Stalker,
    };

    public static bool IsDangerous(TechType creature) => Dangerous.Contains(creature);

    /// <summary>An egg that is seen for the first time goes on from where it is.</summary>
    /// <param name="length">How many game seconds this kind takes from start to end.</param>
    public static Clock Begin(double now, float progress, float length) =>
        new() { Start = now - (double)length * Mathf.Clamp01(progress), Progress = Mathf.Clamp01(progress) };

    /// <summary>
    /// How far it is now. A game that was further, and said so, is believed. When the clock is set back, the egg
    /// doesn't grow backwards.
    /// </summary>
    /// <param name="told">What the egg itself says, which Nitrox changes when another game sends its number.</param>
    public static Clock Grow(Clock clock, double now, float told, float length)
    {
        float own = length > 0f ? Mathf.Clamp01((float)((now - clock.Start) / length)) : 1f;
        float most = Mathf.Max(clock.Progress, Mathf.Clamp01(told));
        return own >= most ? new Clock { Start = clock.Start, Progress = own } : Begin(now, most, length);
    }

    /// <summary>The game seconds until it hatches.</summary>
    public static double Left(float progress, float length) => Math.Max(0.0, (1.0 - progress) * length);

    /// <summary>
    /// Whether the server should hear how far it is. Every two hundredths, and at least once in half a minute, so
    /// that hardly anything is lost when the game closes, and never twice in a few seconds.
    /// </summary>
    public static bool ShouldTell(float progress, float told, float since) =>
        progress > told && since >= 5f && (progress - told >= 0.02f || since >= 30f || progress >= 1f);

    /// <summary>
    /// How an egg rocks when it is nearly time: still at first, then in bursts that get longer. In degrees.
    /// </summary>
    public static float Rock(float progress, double time, int which)
    {
        float close = Mathf.InverseLerp(0.88f, 1f, progress);
        if (close <= 0f)
        {
            return 0f;
        }
        float at = (float)((time + which * 1.7) % 6.0) / 6.0f;
        float burst = Mathf.Lerp(0.12f, 0.75f, close);
        return at >= burst ? 0f : Mathf.Sin(at / burst * Mathf.PI) * Mathf.Sin(at * 6f * 11f) * Mathf.Lerp(3f, 9f, close);
    }

    /// <summary>"Stalker Egg: hatches in 12 min", one line per egg and at most three.</summary>
    public static string Describe(List<KeyValuePair<string, KeyValuePair<State, double>>> eggs)
    {
        var text = new StringBuilder();
        for (int i = 0; i < eggs.Count && i < MostLines; i++)
        {
            text.Append(i == 0 ? "" : "\n").Append(eggs[i].Key).Append(": ").Append(eggs[i].Value.Key switch
            {
                State.Ready => "about to hatch",
                State.NoRoom => "ready, but needs more room in here",
                State.NotWanted => "doesn't hatch here, because dangerous creatures are switched off",
                _ => $"hatches in {MachineRules.Minutes(eggs[i].Value.Value)}",
            });
        }
        return eggs.Count > MostLines ? text.Append("\nand ").Append(eggs.Count - MostLines).Append(" more").ToString() : text.ToString();
    }

    // ---------- What the others hear ----------

    /// <summary>Which egg became which creature, and whether nobody knew that kind before.</summary>
    public static long Pack(TechType egg, TechType creature, bool isNew) =>
        (long)((int)egg & 0xFFFF) | (long)((int)creature & 0xFFFF) << 16 | (isNew ? 1L << 32 : 0L);

    public static void Unpack(long extra, out TechType egg, out TechType creature, out bool isNew)
    {
        egg = (TechType)(int)(extra & 0xFFFF);
        creature = (TechType)(int)(extra >> 16 & 0xFFFF);
        isNew = (extra >> 32 & 1) != 0;
    }
}
