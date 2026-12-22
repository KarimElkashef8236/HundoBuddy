using System;

namespace HundoBuddy;

/// <summary>How far each finger is curled, per hand: thumb, index, middle, ring, pinky. 0 is straight, 1 is closed.</summary>
internal sealed class FingerCurls
{
    public const int PerHand = 5;

    public readonly float[] Left = new float[PerHand];
    public readonly float[] Right = new float[PerHand];

    /// <summary>HandCodec.FlagLeft and FlagRight: which hands' fingers to show.</summary>
    public byte Flags;

    public void CopyFrom(FingerCurls other)
    {
        Array.Copy(other.Left, Left, PerHand);
        Array.Copy(other.Right, Right, PerHand);
        Flags = other.Flags;
    }
}

/// <summary>
/// Packs both hands' finger curls into one extra movement entry (7 floats), which rides in the same packet as
/// the hand poses. HundoBuddy 0.1.3 doesn't know this entry type, so it leaves it in the packet, and Nitrox
/// ignores ids it doesn't know. That way 0.1.3 keeps showing hands from newer versions.
///
/// The hand pose's own checksum can't cover the fingers without breaking 0.1.3, so this has its own. Every
/// float holds a whole number below 2^24, which a float stores exactly:
///   f0..f2  three curls each, 8 bits per curl
///   f3      the tenth curl, the flags, and the sequence number of the hand pose it belongs to
///   f4, f5  checksum, 16 bits each
///   f6      unused; ignored when reading, so a later version can use it
/// </summary>
internal static class FingerCodec
{
    public const int Floats = 7;
    private const float Steps = 255f;
    private const uint Limit = 1u << 24;

    public static void Encode(ushort sender, byte seq, FingerCurls curls, float[] f)
    {
        uint a = Step(curls.Left[0]) | (Step(curls.Left[1]) << 8) | (Step(curls.Left[2]) << 16);
        uint b = Step(curls.Left[3]) | (Step(curls.Left[4]) << 8) | (Step(curls.Right[0]) << 16);
        uint c = Step(curls.Right[1]) | (Step(curls.Right[2]) << 8) | (Step(curls.Right[3]) << 16);
        uint d = Step(curls.Right[4]) | ((uint)curls.Flags << 8) | ((uint)seq << 16);
        uint check = Checksum(sender, a, b, c, d);
        f[0] = a;
        f[1] = b;
        f[2] = c;
        f[3] = d;
        f[4] = check & 0xFFFF;
        f[5] = check >> 16;
        f[6] = 0f;
    }

    /// <summary>False unless this is an intact finger entry from this sender, made for the hand pose with this sequence number.</summary>
    public static bool TryDecode(ushort sender, byte seq, float[] f, FingerCurls into)
    {
        if (f == null || f.Length != Floats
            || !Whole(f[0], out uint a) || !Whole(f[1], out uint b) || !Whole(f[2], out uint c) || !Whole(f[3], out uint d)
            || !Whole(f[4], out uint low) || !Whole(f[5], out uint high)
            || low > 0xFFFF || high > 0xFFFF || (byte)(d >> 16) != seq || Checksum(sender, a, b, c, d) != (low | (high << 16)))
        {
            return false;
        }
        into.Left[0] = Curl(a); into.Left[1] = Curl(a >> 8); into.Left[2] = Curl(a >> 16);
        into.Left[3] = Curl(b); into.Left[4] = Curl(b >> 8);
        into.Right[0] = Curl(b >> 16);
        into.Right[1] = Curl(c); into.Right[2] = Curl(c >> 8); into.Right[3] = Curl(c >> 16);
        into.Right[4] = Curl(d);
        into.Flags = (byte)((d >> 8) & (HandCodec.FlagLeft | HandCodec.FlagRight));
        return true;
    }

    // Written so that NaN becomes 0.
    private static uint Step(float curl) => curl > 0f ? (uint)Math.Round(Math.Min(curl, 1f) * Steps) : 0u;

    private static float Curl(uint bits) => (bits & 0xFF) / Steps;

    private static bool Whole(float value, out uint whole)
    {
        whole = 0;
        if (!(value >= 0f && value < Limit)) // Also rejects NaN.
        {
            return false;
        }
        whole = (uint)value;
        return whole == value;
    }

    private static uint Checksum(ushort sender, uint a, uint b, uint c, uint d)
    {
        uint h = 2166136261;
        h = HandCodec.Mix(h, 0x4642u | ((uint)HandCodec.Version << 16)); // 'B','F': never the same as a hand pose's.
        h = HandCodec.Mix(h, sender);
        h = HandCodec.Mix(h, a);
        h = HandCodec.Mix(h, b);
        h = HandCodec.Mix(h, c);
        return HandCodec.Mix(h, d);
    }
}
