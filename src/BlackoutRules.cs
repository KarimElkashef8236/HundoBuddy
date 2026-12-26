using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What somebody who has passed out and their friends say to each other: the one byte of the event.</summary>
internal enum BlackoutNews : byte
{
    Call = 1,  // I have no air left. Who could come?
    Here = 2,  // I could, and this is how fast.
    Out = 3,   // I have passed out. Sent every second for as long as it lasts.
    Awake = 4,
    Gone = 5,  // Nobody made it.
    Hold = 6,  // I have you. Sent every second as well.
    LetGo = 7,
}

/// <summary>
/// The sums and the words of passing out (see Blackout). No game objects, so they can be tested on their own.
/// </summary>
internal static class BlackoutRules
{
    // Not constants, so they can be tried out while the game runs.
    internal static float Longest = 40f;        // Seconds you are out at most.
    internal static float Between = 600f;       // Seconds from one time to the next.
    internal static float HoldToGiveUp = 1.5f;  // Seconds.
    internal static float AtLeastWhenHeld = 20f; // Whoever has you in hand gets this long to reach air.

    internal const float ArmLength = 1.5f;
    private const float Slowest = 1f;

    /// <summary>What a friend swims, sits in or stands in. It decides how fast they are and what the message says.</summary>
    internal const int Swimming = 0, WithSeaglide = 1, InVehicle = 2, Aboard = 3;

    /// <summary>Seconds a friend needs to get to you.</summary>
    /// <param name="delay">Seconds until they are in the water at all.</param>
    internal static float Needs(float distance, float speed, float delay) =>
        delay + Mathf.Max(0f, distance - ArmLength) / Mathf.Max(speed, Slowest);

    /// <summary>How fast somebody swims for long: the water holds them back more, the faster they are.</summary>
    internal static float Speed(float most, float push, float drag) => drag > 0f ? Mathf.Min(most, push / drag) : most;

    internal static bool IsTooSoon(float sinceLast) => sinceLast < Between;

    /// <summary>Whether a friend who needs this long can be there before it is over.</summary>
    internal static bool CanMakeIt(float needs) => needs <= Longest;

    /// <summary>The time that is left once a friend has hold of you.</summary>
    internal static float LeftWhenHeld(float left) => Mathf.Max(left, AtLeastWhenHeld);

    /// <summary>How far the button for giving up is pressed, from 0 to 1. It falls back quickly when you let go.</summary>
    internal static float GivingUp(float before, bool pressed, float time) =>
        Mathf.Clamp01(before + (pressed ? time / HoldToGiveUp : -4f * time / HoldToGiveUp));

    /// <summary>How dark it is, from 0 to 1: from black when you pass out to nearly dark, so you can see who comes.</summary>
    internal static float Darkness(float since) => Mathf.Lerp(1f, Blackout.Dark, since / 2.5f);

    /// <summary>Heartbeats per minute. Slower and slower, and calmer once somebody has you.</summary>
    internal static float Pulse(float left) => Mathf.Lerp(34f, 52f, left / Longest);

    // ---------- Words ----------

    /// <summary>Why nobody has to wait, in numbers.</summary>
    internal static string TooFar(string name, float distance, float needs, int with)
    {
        string how = with switch
        {
            WithSeaglide => "with the Seaglide",
            InVehicle => "by vehicle",
            Aboard => "from inside the ship",
            _ => "swimming",
        };
        return $"{name} was {Round(distance)} m away. That is {Round(needs)} seconds {how}, too far to pull you out.";
    }

    internal static string TooSoon(float sinceLast) =>
        $"Nobody can pull you out twice within {Round(Between / 60f)} minutes. The last time was {Minutes(sinceLast)} ago.";

    private static string Minutes(float seconds)
    {
        int minutes = (int)(seconds / 60f);
        return minutes < 1 ? "less than a minute" : minutes == 1 ? "a minute" : $"{minutes} minutes";
    }

    /// <summary>What you read while you are out.</summary>
    /// <param name="friend">Who is nearest, or who has you.</param>
    /// <param name="button">What the button for giving up is called.</param>
    internal static string ForYou(int left, string friend, float distance, float needs, bool held, string button)
    {
        string who = friend == null ? "Nobody can come right now."
            : held ? $"{friend} has you."
            : needs < 1.5f ? $"{friend} is {Round(distance)} m away."
            : $"{friend} is {Round(distance)} m away, about {Round(needs)} seconds.";
        return $"You passed out.\n<size=70%>{who}\n{left} seconds left.\n\nHold {button} to give up.</size>";
    }

    /// <summary>What the friend reads.</summary>
    /// <param name="hint">What to do right now, or "".</param>
    internal static string ForFriend(string name, int left, float distance, bool held, string hint)
    {
        string where = held ? $"You have {name}. {left} seconds left." : $"{name} passed out: {Round(distance)} m away, {left} seconds left.";
        return hint.Length > 0 ? $"{where}\n<size=75%>{hint}</size>" : where;
    }

    private static int Round(float number) => (int)Math.Round(number);

    // ---------- Which of your hands have somebody, one bit for each ----------

    internal static int WithHand(int hands, int hand) => hands | (1 << hand);

    internal static int WithoutHand(int hands, int hand) => hands & ~(1 << hand);

    internal static bool HasHand(int hands, int hand) => (hands & (1 << hand)) != 0;

    // ---------- Messages ----------

    /// <param name="able">Whether they can come at all.</param>
    /// <param name="gasps">They can't now, because they have no air themselves. They may have some in a moment.</param>
    internal static void PackHere(ushort to, float speed, float delay, bool able, bool gasps, int with,
        out Vector3 position, out Quaternion rotation)
    {
        position = new Vector3(to, speed, delay);
        rotation = new Quaternion(able ? 1f : 0f, with, gasps ? 1f : 0f, 1f);
    }

    /// <summary>False when it is for somebody else, or makes no sense.</summary>
    internal static bool UnpackHere(ushort me, Vector3 position, Quaternion rotation, out float speed, out float delay, out bool able,
        out bool gasps, out int with)
    {
        speed = Mathf.Clamp(position.y, 0f, 30f);
        delay = Mathf.Clamp(position.z, 0f, Longest);
        able = rotation.x > 0.5f;
        gasps = !able && rotation.z > 0.5f;
        with = Mathf.Clamp(Mathf.RoundToInt(rotation.y), Swimming, Aboard);
        return Mathf.RoundToInt(position.x) == me;
    }

    /// <summary>Somebody who has passed out: how long they have, and who holds them, if anyone.</summary>
    internal static Vector3 PackOut(float left, bool held, ushort by) => new(left, held ? 1f : 0f, by);

    internal static void UnpackOut(Vector3 position, out float left, out bool held, out ushort by)
    {
        left = Mathf.Clamp(position.x, 0f, Longest + AtLeastWhenHeld);
        held = position.y > 0.5f;
        by = (ushort)Mathf.Clamp(Mathf.RoundToInt(position.z), 0, ushort.MaxValue);
    }
}
