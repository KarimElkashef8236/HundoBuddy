using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What a friend's PDA shows, in the few numbers that travel. Names, pictures and recipes are looked up in your own game,
/// so nothing has to be sent that a player typed. Two that are the same are equal, which is how a change is noticed.
/// </summary>
internal struct PdaNote : IEquatable<PdaNote>
{
    /// <summary>What a PdaCard message says. Never change a number: older versions know them.</summary>
    internal enum Shows : byte
    {
        Nothing = 0, // The PDA is closed.
        Tab = 1,
        Item = 2,
        Recipe = 3,
        Entry = 4,   // Of the databank.
    }

    private const int CountBits = 5, PerNumber = 4, MostOf = (1 << CountBits) - 1;
    /// <summary>How many ingredients there is room for.</summary>
    internal const int MostParts = PerNumber * 4;

    public Shows What;
    public int Tab;
    public uint Thing;         // The item, or the databank entry's name as a number.
    public Quaternion Counts;  // For a recipe: how many of each ingredient they have. See Has.

    public bool Equals(PdaNote other) =>
        What == other.What && Tab == other.Tab && Thing == other.Thing && Counts.x == other.Counts.x && Counts.y == other.Counts.y
        && Counts.z == other.Counts.z && Counts.w == other.Counts.w;

    // A float keeps whole numbers up to 24 bits exactly, so the thing goes in two of them.
    public Vector3 Pack() => new(Tab, Thing & 0xFFFFFF, Thing >> 24);

    public static bool Unpack(byte data, Vector3 position, Quaternion counts, out PdaNote note)
    {
        note = default;
        if (data > (byte)Shows.Entry || position.x is < -1f or > 1000f || position.y is < 0f or > 0xFFFFFF || position.z is < 0f or > 255f)
        {
            return false;
        }
        note = new PdaNote { What = (Shows)data, Tab = (int)position.x, Thing = (uint)position.y | ((uint)position.z << 24), Counts = counts };
        return true;
    }

    /// <summary>Notes how many of an ingredient they have. More than 31 count as 31.</summary>
    public void SetCount(int part, int count)
    {
        if (part < MostParts)
        {
            Counts[part / PerNumber] += Mathf.Clamp(count, 0, MostOf) << (part % PerNumber * CountBits);
        }
    }

    /// <summary>How many of an ingredient they have.</summary>
    public int Count(int part) =>
        part < MostParts ? ((int)Mathf.Clamp(Counts[part / PerNumber], 0f, 0xFFFFFF) >> (part % PerNumber * CountBits)) & MostOf : 0;
}

/// <summary>The words and sums of the card, without the game around them so that they can be tested.</summary>
internal static class PdaCardRules
{
    // Not constants, so they can be tried out while the game runs.
    internal static float SeenWithin = 5f;                      // Metres.
    internal static float FullSizeAt = 1.1f, Smallest = 0.8f, Biggest = 1.7f;

    /// <summary>How large the card is drawn: a little larger from further away, so that it stays readable.</summary>
    internal static float Size(float distance) => Mathf.Clamp(distance / FullSizeAt, Smallest, Biggest);

    /// <summary>A databank entry's name as a number (FNV-1a). Big and small letters are the same, as in the game.</summary>
    internal static uint NumberOf(string key)
    {
        uint number = 2166136261;
        foreach (char letter in key)
        {
            number = (number ^ char.ToLowerInvariant(letter)) * 16777619;
        }
        return number;
    }

    /// <summary>"Titanium 1/4", green when there is enough.</summary>
    internal static string Part(string name, int has, int needs) =>
        $"<color={(has >= needs ? "#94DE00" : "#FF9A5A")}>{name} {Math.Min(has, needs)}/{needs}</color>";

    private const int MostLetters = 320;

    /// <summary>The start of a databank text, which can be pages long. More than this doesn't fit on the card anyway.</summary>
    internal static string Start(string text)
    {
        if (text.Length <= MostLetters)
        {
            return text;
        }
        int end = text.LastIndexOf(' ', MostLetters);
        return text.Substring(0, end > 0 ? end : MostLetters) + "...";
    }

    /// <summary>"scanned Seamoth Fragment: 2 of 3."</summary>
    internal static string Scanned(string name, int found, int pieces, bool complete) =>
        pieces <= 1 ? $"scanned {name}."
        : complete ? $"scanned {name}: {pieces} of {pieces}, that was the last one."
        : $"scanned {name}: {found} of {pieces}.";
}
