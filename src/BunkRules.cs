using System;
using System.Globalization;

namespace HundoBuddy;

/// <summary>Whose bunk is whose, as it is remembered on this PC, and what happens when two players want the same one.</summary>
internal static class BunkRules
{
    internal readonly struct Claim
    {
        /// <summary>In seconds of the world's own time.</summary>
        public readonly float Since;

        /// <summary>Empty when it is yours.</summary>
        public readonly string Owner;

        public Claim(float since, string owner)
        {
            Since = since;
            Owner = owner;
        }

        public bool IsMine => Owner.Length == 0;
    }

    internal static string Write(float since, string owner) =>
        since.ToString("F0", CultureInfo.InvariantCulture) + (owner.Length > 0 ? " " + owner : "");

    internal static bool TryRead(string text, out Claim claim)
    {
        claim = default;
        if (text == null)
        {
            return false;
        }
        int space = text.IndexOf(' ');
        string number = space < 0 ? text : text.Substring(0, space);
        if (!float.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out float since) || float.IsNaN(since))
        {
            return false;
        }
        claim = new Claim(since, space < 0 ? "" : text.Substring(space + 1).Trim());
        return true;
    }

    /// <summary>
    /// Whether the first of two claims to one bunk counts. The later one does, because then nobody else was there to say
    /// no. When both are from the same second, the player with the lower number gets it, which is the same in every game.
    /// </summary>
    internal static bool Wins(float since, ushort who, float otherSince, ushort other)
    {
        double mine = Math.Round(since), theirs = Math.Round(otherSince); // As they are remembered.
        return mine != theirs ? mine > theirs : who < other;
    }

    /// <summary>
    /// Whether the reading lamp also throws light on the pillow. Its glass is lit over your own bunk all day, but light
    /// from it would only be seen, and cost something, while it is dark.
    /// </summary>
    internal static bool Shines(bool isMine, bool isDay) => isMine && !isDay;

    /// <summary>
    /// A wide bed has two bunks, but only one id. So the second bunk gets an id of its own that can be turned back into
    /// the bed's. Doing it twice gives the first one again.
    /// </summary>
    internal static Guid OtherSide(Guid bed)
    {
        byte[] bytes = bed.ToByteArray();
        bytes[15] ^= 0x5A;
        return new Guid(bytes);
    }

    internal static Guid Key(Guid bed, int side) => side == 0 ? bed : OtherSide(bed);

    /// <summary>What the plate says: whose it is, and below that what a press does.</summary>
    /// <param name="owner">Null when nobody has it. Empty when it is yours and your name isn't known.</param>
    /// <param name="asked">You pressed once, and it wants to be sure.</param>
    internal static string Plate(string owner, bool mine, bool ownerIsHere, bool asked)
    {
        string name = owner == null ? "Free bunk" : owner.Length == 0 ? "Your bunk" : $"{owner}'s bunk";
        string below = owner == null ? "Touch to make it yours"
            : mine ? asked ? "Touch again to give it up" : "You wake up here"
            : ownerIsHere ? "" : asked ? "Touch again to take it over" : "Not here now";
        return below.Length > 0 ? $"{name}\n<size=60%>{below}</size>" : name;
    }
}
