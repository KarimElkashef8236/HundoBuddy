using System;

namespace HundoBuddy;

/// <summary>A HundoBuddy version as it travels in the handshake: three bytes.</summary>
internal readonly struct ModVersion : IEquatable<ModVersion>, IComparable<ModVersion>
{
    public readonly byte Major, Minor, Patch;

    public ModVersion(byte major, byte minor, byte patch)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
    }

    /// <summary>0.1.3 was the only release with a handshake that didn't say its version.</summary>
    public static readonly ModVersion Unstated = new(0, 1, 3);

    public static readonly ModVersion Mine = Parse(Plugin.Version);

    public static ModVersion Parse(string text)
    {
        string[] parts = text.Split('.');
        return new ModVersion(byte.Parse(parts[0]), byte.Parse(parts[1]), byte.Parse(parts[2]));
    }

    public int CompareTo(ModVersion other) =>
        ((Major << 16) | (Minor << 8) | Patch).CompareTo((other.Major << 16) | (other.Minor << 8) | other.Patch);

    public bool Equals(ModVersion other) => CompareTo(other) == 0;

    public override bool Equals(object obj) => obj is ModVersion other && Equals(other);

    public override int GetHashCode() => (Major << 16) | (Minor << 8) | Patch;

    public override string ToString() => $"{Major}.{Minor}.{Patch}";
}

/// <summary>What to tell the player when someone else's HundoBuddy doesn't match theirs. Pure text, for testing.</summary>
internal static class PeerNotices
{
    private const string HowToUpdate = " To update, close everything and use your Nitrox desktop shortcut.";

    /// <summary>Null when the versions match and there is nothing to say.</summary>
    public static string VersionMismatch(string name, ModVersion mine, ModVersion theirs, bool canShareHands, bool canShareFingers)
    {
        int order = theirs.CompareTo(mine);
        if (order == 0 && canShareHands)
        {
            return null;
        }
        string who = order < 0 ? $"{name} has an older HundoBuddy ({theirs}, you have {mine})."
            : order > 0 ? $"{name} has a newer HundoBuddy ({theirs}, you have {mine})."
            : $"{name}'s HundoBuddy doesn't match yours.";
        string effect = !canShareHands ? " You won't see each other's hands until both match."
            : !canShareFingers ? " Hands work, but not fingers."
            : "";
        return who + effect + (order > 0 ? HowToUpdate : order < 0 ? " They need to update." : "");
    }

    public static string NoAnswer(string name) =>
        $"{name}'s game doesn't answer HundoBuddy, so you won't see each other's hands. Is it installed there?";
}
