using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What the radio of one ship plays, in the few numbers that travel: what it is and when it began. With the time that
/// Nitrox shares, every game works out for itself where in the piece it has to be, also one that comes later.
/// </summary>
internal struct RadioNote : IEquatable<RadioNote>
{
    /// <summary>What a Radio message says. Never change a number: older versions know them.</summary>
    internal enum Says : byte
    {
        Off = 0,
        Piece = 1,     // One of the game's own. Those that follow come by themselves.
        File = 2,      // A file of whoever sends it. They also choose what comes next.
        NextPlease = 3, // To whoever plays their own files.
        NotHere = 4,   // To the same one: I don't have this file.
        Own = 5,       // I listen to something of my own now, a source with the number Which, or not any more: 0. Changes nothing.
        Source = 6,    // A source plays for everybody. Never sent like this: there is a text with it, so it goes as a RadioTune.
    }

    private const long Low = 0xFFFFFF;

    public Says What;
    public long Ship;
    public long Start;  // In thousandths of a second of the shared time.
    public long Which;  // The place in the list of pieces, or a file's number. See RadioRules.NumberOf.
    public int To;      // For the last two: which player is meant.

    public bool Equals(RadioNote other) =>
        What == other.What && Ship == other.Ship && Start == other.Start && Which == other.Which && To == other.To;

    // A float keeps whole numbers up to 24 bits exactly, so the long ones go in two of them.
    public Vector3 PackShip() => ShipId.Pack(Ship, To);

    public Quaternion PackRest() => new(Start >> 24, Start & Low, Which >> 24, Which & Low);

    public static bool Unpack(byte data, Vector3 ship, Quaternion rest, out RadioNote note)
    {
        note = default;
        if (data > (byte)Says.Own || !ShipId.Unpack(ship, out long id, out int to)
            || !ShipId.Unpack(new Vector3(rest.x, rest.y, 0f), out _, out _) || !IsWhole(rest.z) || !IsWhole(rest.w))
        {
            return false;
        }
        note = new RadioNote
        {
            What = (Says)data, Ship = id, To = to,
            Start = ((long)rest.x << 24) | (long)rest.y, Which = ((long)rest.z << 24) | (long)rest.w,
        };
        return true;
    }

    private static bool IsWhole(float value) => value >= 0f && value <= Low && value == (int)value;

    /// <summary>Whether a message can carry it as Ship, Start or Which.</summary>
    internal static bool IsNumber(long value) => value >= 0 && value <= ((Low << 24) | Low);

    /// <summary>
    /// Whether this one counts and not the other. Both of you can press a button at the same moment. The later one wins, and
    /// when even that is the same, any rule will do as long as every game has the same one.
    /// </summary>
    public bool IsNewerThan(RadioNote other) =>
        Start != other.Start ? Start > other.Start : What != other.What ? What > other.What : Which > other.Which;
}

/// <summary>
/// The key for Play and Stop. When a friend has turned the radio on or off a moment ago, your finger was on its way already,
/// and you mean what the key said before that. Without this, two players who both press Stop would turn it on again.
/// </summary>
internal struct RadioKey
{
    internal const float TooFast = 0.5f; // Seconds. Nobody has read the key again by then.

    private float _until;
    private bool _saidStop;

    /// <summary>What a friend pressed has arrived.</summary>
    public void FriendTurned(bool wasOn, bool isOn, float now)
    {
        if (wasOn != isOn)
        {
            // Between two songs it is off for a moment. Nobody has read that either.
            _saidStop = now < _until ? _saidStop : wasOn;
            _until = now + TooFast;
        }
    }

    /// <summary>Whether you mean Stop when you press it now.</summary>
    public bool MeansStop(bool isOn, float now) => now < _until ? _saidStop : isOn;
}

/// <summary>One of the game's own pieces of music.</summary>
internal readonly struct RadioPiece
{
    public readonly string Title, Bank, Name; // The file of the game it is in, and what it is called in there.
    public readonly int Length;               // In thousandths of a second.

    public RadioPiece(string title, string bank, string name, int length)
    {
        Title = title;
        Bank = bank;
        Name = name;
        Length = length;
    }
}

/// <summary>The lists and sums of the ship's radio, without the game around them so that they can be tested.</summary>
internal static class RadioRules
{
    // Not constants, so they can be tried out while the game runs.
    internal static float Break = 1.5f;       // Seconds of silence between two pieces.
    internal static float HeardOutside = 12f; // Metres from the hull.
    internal static float InAlarm = 0.2f, InTalk = 0.45f;

    /// <summary>The highest frequency there is. A sound with this limit is as clear as can be.</summary>
    internal const float Clear = 22000f;

    /// <summary>
    /// In the order they are played. The place in this list is what travels, so only add at the end. The lengths are written
    /// down because both games must agree on when the next one begins, also when one of them can't read a file.
    /// </summary>
    internal static readonly RadioPiece[] Pieces =
    {
        new("Safe Shallows", "safe.bank", "safe_1", 128064),
        new("Kelp Forest", "music.bank", "kelp_1", 141401),
        new("Cyclops", "safe.bank", "cyclops2remixx2", 89739),
        new("Grassy Plateaus", "music.bank", "grassy_1", 158970),
        new("Main Menu", "MainMenu.bank", "menu", 109846),
        new("Sparse Reef", "music.bank", "SPARSEREEF", 100264),
        new("Mushroom Forest", "music.bank", "ship_for_mushrrom forest", 158904),
        new("Nice Light", "music.bank", "nice light", 90949),
        new("Underwater Islands", "music.bank", "underwaterislands better", 167474),
        new("Upbeat", "music.bank", "new upbeet", 57356),
        new("Grassy Plateaus 2", "music.bank", "grassy_2", 97245),
        new("Floating Island", "music.bank", "islands music EQ", 102119),
        new("Observatory", "Env.bank", "observ_zen", 82299),
        new("Water Melody", "music.bank", "water music melody6", 254981),
        new("Singing Bowls", "music.bank", "singingbowls for caves", 121182),
        new("Night Synth", "music.bank", "synth recording 666", 148285),
        new("Stillness", "music.bank", "stillness", 134671),
        new("Credits", "music.bank", "xbox hype music", 103714),
    };

    // ---------- What plays now ----------

    /// <summary>Which piece plays, so long after the first one began, and how far it is. Below its length unless it is over.</summary>
    internal static void Where(long first, double elapsed, out int piece, out double into)
    {
        double round = 0;
        foreach (RadioPiece one in Pieces)
        {
            round += one.Length * 0.001 + Break;
        }
        piece = (int)(first % Pieces.Length);
        into = Math.Max(0, elapsed) % round;
        while (into >= Pieces[piece].Length * 0.001 + Break)
        {
            into -= Pieces[piece].Length * 0.001 + Break;
            piece = (piece + 1) % Pieces.Length;
        }
    }

    /// <summary>Whether what you hear has to be moved to the right place. A little off can't be heard from two rooms.</summary>
    internal static bool IsOff(double wanted, double heard) => Math.Abs(wanted - heard) > 0.12;

    /// <summary>
    /// How much further ahead to aim the next time the music is moved. Finding a place in a file takes a moment, and the
    /// music goes on without you meanwhile. On a slow disk it would otherwise land too late every time, and be moved again
    /// every second: a stutter without an end.
    /// </summary>
    /// <param name="ahead">What it was the last time.</param>
    /// <param name="late">How far behind it is, although it was moved a moment ago. Seconds, below 0 when it is too early.</param>
    internal static double Ahead(double ahead, double late) => Math.Min(Math.Max(0, ahead + late), 1.5);

    // ---------- How it sounds from where you are ----------

    private static readonly float[] Along = { -24f, -16f, -14.5f, 0f, 2f, 13f }; // From the bow to the stern.
    private static readonly float[] LoudAt = { 1f, 0.8f, 0.6f, 0.42f, 0.24f, 0.16f };
    private static readonly float[] ClearAt = { Clear, 14000f, 7000f, 4000f, 1500f, 1000f };

    /// <summary>How loud and how clear it is aboard. It plays on the bridge, and there are bulkheads and a deck.</summary>
    /// <param name="ears">In the ship's axes, where the bow is at minus z.</param>
    internal static void Inside(Vector3 ears, out float loud, out float clear)
    {
        loud = At(LoudAt, ears.z);
        clear = At(ClearAt, ears.z);
        float below = Mathf.InverseLerp(-0.6f, -1.6f, ears.y); // Eyes on the lower deck. The ladders are in between.
        loud *= Mathf.Lerp(1f, 0.6f, below);
        clear = Mathf.Lerp(clear, Mathf.Min(clear, 2500f), below);
    }

    /// <summary>Through the hull there is only a dull hum, and soon nothing.</summary>
    /// <param name="distance">Metres from the hull.</param>
    internal static void Outside(float distance, out float loud, out float clear)
    {
        float near = Mathf.Clamp01(1f - distance / HeardOutside);
        loud = 0.35f * near * near;
        clear = 420f;
    }

    private static readonly Vector3 HullMiddle = new(0f, 0f, -2f), HullHalf = new(4f, 4f, 25f);

    /// <summary>How far a place is from the hull, about. In the ship's axes.</summary>
    internal static float FromHull(Vector3 place) => (place - OnHull(place)).magnitude;

    /// <summary>The point of the hull that is nearest to this place, about.</summary>
    internal static Vector3 OnHull(Vector3 place)
    {
        Vector3 off = place - HullMiddle;
        return HullMiddle + new Vector3(Mathf.Clamp(off.x, -HullHalf.x, HullHalf.x), Mathf.Clamp(off.y, -HullHalf.y, HullHalf.y),
            Mathf.Clamp(off.z, -HullHalf.z, HullHalf.z));
    }

    private static float At(float[] values, float along)
    {
        int i = 1;
        while (i < Along.Length - 1 && along > Along[i])
        {
            i++;
        }
        return Mathf.Lerp(values[i - 1], values[i], (along - Along[i - 1]) / (Along[i] - Along[i - 1]));
    }

    // ---------- Your own files ----------

    private static readonly string[] Kinds = { ".ogg", ".mp3", ".wav" };

    internal static bool IsMusic(string file) => Array.IndexOf(Kinds, Path.GetExtension(file).ToLowerInvariant()) >= 0;

    /// <summary>
    /// A file's name and size as a number of 48 bits (FNV-1a), so that two games can find out that they have the same file
    /// without telling each other what it is called. Never 0.
    /// </summary>
    internal static long NumberOf(string name, long size)
    {
        ulong number = 14695981039346656037;
        foreach (byte one in Encoding.UTF8.GetBytes(name.ToLowerInvariant() + "|" + size))
        {
            number = (number ^ one) * 1099511628211;
        }
        return Math.Max(1L, (long)((number ^ (number >> 48)) & 0xFFFFFFFFFFFF));
    }

    // ---------- The game's files ----------

    private const int HeadOfFile = 512 << 10; // The names are at the start, all within the first 250 KB. The rest is the music.

    /// <summary>
    /// Finds the sounds in one of the game's banks. A bank is a few tables and then a sound bank of FMOD's, "FSB5", which
    /// begins with the number of sounds, the sizes of its own tables, and the names. FMOD can play a sound out of it when it
    /// knows where the sound bank begins and the sound's place in it.
    /// </summary>
    /// <param name="offset">Where the sound bank begins in the file.</param>
    /// <returns>The names in their order, or null when the file isn't as expected.</returns>
    internal static List<string> NamesIn(Stream file, out uint offset)
    {
        offset = 0;
        var head = new byte[(int)Math.Min(file.Length, HeadOfFile)];
        for (int got = 0, more; got < head.Length; got += more)
        {
            more = file.Read(head, got, head.Length - got);
            if (more <= 0)
            {
                return null;
            }
        }
        int at = 0;
        while (at + 64 < head.Length && !(head[at] == 'F' && head[at + 1] == 'S' && head[at + 2] == 'B' && head[at + 3] == '5'))
        {
            at++;
        }
        if (at + 64 >= head.Length)
        {
            return null;
        }
        int version = BitConverter.ToInt32(head, at + 4), count = BitConverter.ToInt32(head, at + 8);
        int about = BitConverter.ToInt32(head, at + 12), names = BitConverter.ToInt32(head, at + 16);
        long table = at + (version == 0 ? 64L : 60L) + about;
        if (count <= 0 || about < 0 || names < count * 4L || table + names > head.Length)
        {
            return null;
        }
        var found = new List<string>(count);
        for (int i = 0; i < count; i++)
        {
            long start = table + BitConverter.ToUInt32(head, (int)table + i * 4);
            long end = start;
            while (end < table + names && head[end] != 0)
            {
                end++;
            }
            if (start >= table + names)
            {
                return null;
            }
            found.Add(Encoding.UTF8.GetString(head, (int)start, (int)(end - start)));
        }
        offset = (uint)at;
        return found;
    }

    /// <summary>"1:05".</summary>
    internal static string Clock(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";
}
