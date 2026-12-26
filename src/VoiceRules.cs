using UnityEngine;

namespace HundoBuddy;

/// <summary>How a friend's voice sounds from where you are.</summary>
internal struct VoiceHeard
{
    /// <summary>From 0 to 1.</summary>
    public float Loud;
    /// <summary>From -1, all on the left, to 1.</summary>
    public float Side;
    /// <summary>What is above this pitch is taken away, in hertz.</summary>
    public float Highest;
    /// <summary>It comes out of the radio in your helmet instead of the friend's mouth.</summary>
    public bool Radio;
}

/// <summary>What is between you and a friend who talks.</summary>
internal struct VoiceBetween
{
    /// <summary>In metres.</summary>
    public float Distance;
    /// <summary>Where the friend is, seen from your head, one metre long: right, up and ahead.</summary>
    public Vector3 Direction;
    public bool YouUnderWater, FriendUnderWater;
    /// <summary>One of you is inside something, such as a ship, and the other isn't, or is inside something else.</summary>
    public bool Hull;
    /// <summary>One of you sits in a Seamoth or Prawn Suit.</summary>
    public bool Vehicle;
    /// <summary>How many closed doors there are.</summary>
    public int Doors;
    /// <summary>The friend has a hand on the ear.</summary>
    public bool AskedForRadio;
}

/// <summary>
/// Works out how a voice sounds: how loud, how dull, from which side, and when it comes over the radio instead. Pure
/// code, for testing.
/// </summary>
internal static class VoiceRules
{
    // Not constants, so they can be tried out while the game runs.
    internal static float Clear = 10000f, Behind = 6500f;         // In hertz. Behind you, your own ears are in the way.
    internal static float BothUnderWater = 2200f, OneUnderWater = 900f;
    internal static float ThroughHull = 700f, ThroughDoor = 1400f, ThroughDoors = 800f;
    internal static float DoorKeeps = 0.45f, HullKeeps = 0.5f;    // Of how loud it is.
    internal static float ArmsLength = 1.5f;                      // As loud as it gets.
    internal static float WaterCarries = 0.6f, HullCarries = 0.3f; // Of how far you hear it in air, before the radio takes over.
    internal static float RadioLoud = 0.65f, MostToTheSide = 0.8f;
    private const float Undecided = 0.12f; // So that it doesn't switch to and fro at the border.

    public const float RadioLowest = 350f, RadioHighest = 3000f, Lowest = 60f;

    /// <param name="reach">How far a voice goes in air, in metres.</param>
    /// <param name="wasRadio">Whether it came over the radio until now.</param>
    public static VoiceHeard Hear(VoiceBetween between, float reach, bool wasRadio)
    {
        if (OverRadio(between, reach, wasRadio))
        {
            return new VoiceHeard { Loud = RadioLoud, Side = 0f, Highest = RadioHighest, Radio = true };
        }
        float highest = between.Direction.z < 0f ? Mathf.Lerp(Clear, Behind, -between.Direction.z) : Clear;
        float loud = Fades(between.Distance, reach);
        if (between.YouUnderWater != between.FriendUnderWater)
        {
            highest = Mathf.Min(highest, OneUnderWater);
        }
        else if (between.YouUnderWater)
        {
            highest = Mathf.Min(highest, BothUnderWater);
        }
        if (between.Hull)
        {
            highest = Mathf.Min(highest, ThroughHull);
            loud *= HullKeeps;
        }
        if (between.Doors > 0)
        {
            highest = Mathf.Min(highest, between.Doors == 1 ? ThroughDoor : ThroughDoors);
            loud *= Mathf.Pow(DoorKeeps, Mathf.Min(between.Doors, 3));
        }
        return new VoiceHeard { Loud = loud, Side = Side(between), Highest = highest, Radio = false };
    }

    internal static bool OverRadio(VoiceBetween between, float reach, bool wasRadio)
    {
        if (between.Vehicle || between.AskedForRadio)
        {
            return true;
        }
        float carries = between.Hull ? HullCarries : between.YouUnderWater || between.FriendUnderWater ? WaterCarries : 1f;
        return between.Distance > reach * carries * (wasRadio ? 1f - Undecided : 1f + Undecided);
    }

    /// <summary>As loud as at arm's length, then half as loud at twice the distance and so on, and nothing at the end.</summary>
    internal static float Fades(float distance, float reach)
    {
        // Real voices fade faster than this. In a game you would only ask "what?" all the time.
        float loud = distance <= ArmsLength ? 1f : Mathf.Pow(ArmsLength / distance, 0.7f);
        float end = reach * (1f + Undecided);
        float rest = Mathf.Clamp01((end - distance) / (end * 0.3f));
        return loud * rest;
    }

    /// <summary>
    /// Whether a door is between two heads: one on each side of it, and the way from one to the other goes through it or
    /// close by. Two who stand on the same side of a closed door hear each other well, however near to it they are.
    /// </summary>
    /// <param name="across">The way through the door.</param>
    internal static bool IsBetween(Vector3 door, Vector3 across, Vector3 from, Vector3 to, float within)
    {
        float before = Vector3.Dot(from - door, across), behind = Vector3.Dot(to - door, across);
        if (before * behind >= 0f)
        {
            return false;
        }
        return (from + (to - from) * (before / (before - behind)) - door).sqrMagnitude < within * within;
    }

    /// <summary>Which way a door's box is thinnest. That is the way through the door.</summary>
    internal static Vector3 Thinnest(Vector3 size) =>
        size.x <= size.y && size.x <= size.z ? Vector3.right : size.y <= size.z ? Vector3.up : Vector3.forward;

    // Close to your head it isn't all on one side, or turning a little would throw it from ear to ear.
    private static float Side(VoiceBetween between) =>
        Mathf.Clamp(between.Direction.x, -1f, 1f) * MostToTheSide * Mathf.Clamp01(between.Distance / 0.6f);
}
