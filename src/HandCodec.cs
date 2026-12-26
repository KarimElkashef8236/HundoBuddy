using System;
using System.Runtime.InteropServices;

namespace HundoBuddy;

/// <summary>
/// One sample of both VR hands, relative to the sender's body origin, in the sender's body yaw frame. The flags say
/// which hands are really there, and what the player is doing with them.
/// </summary>
internal struct HandPose
{
    public float Lx, Ly, Lz, Lqx, Lqy, Lqz, Lqw;
    public float Rx, Ry, Rz, Rqx, Rqy, Rqz, Rqw;
    public byte Flags;
}

/// <summary>
/// Wire format for HundoBuddy's hand data. Pure code with no Unity or Nitrox dependencies, so it can be
/// tested on its own.
///
/// The unmodified Nitrox server can only relay packet types it already knows:
///   - Pose stream: a VehicleMovements packet with two entries, one per hand. It is unreliable and
///     sequenced on the movement channel, like PlayerMovement. The server relays it to the other players
///     and otherwise ignores ids it doesn't know. A Nitrox client without HundoBuddy silently ignores
///     ids it doesn't know, so this never causes errors for anyone, even while they are still loading in.
///     The ids stay constant per player and hand, because the server logs one warning per unknown id.
///     Sequence, flags and checksum ride in the packet's RealTime value.
///     A third entry carries finger curls for players who asked for them (see FingerCodec).
///   - Handshake: an ItemPosition, which is reliable and never sent by Nitrox itself. Its layout is frozen,
///     so that versions which can't share hands with each other can still say who they are.
/// Every HundoBuddy id starts with the bytes 'H','B', and keeps byte 7's high nibble at zero (a random
/// Guid has a 4 there). Packets are only treated as HundoBuddy's when the checksum also matches.
/// </summary>
internal static class HandCodec
{
    public const byte Magic0 = 0x48; // 'H'
    public const byte Magic1 = 0x42; // 'B'
    // 2: VehicleMovements pose carrier and the wants-hands flag. An early, never-released build used 1 with a
    // different carrier; bumping keeps the two from ever pairing up.
    public const byte Version = 2;
    public const byte TypePoseLeft = 0x02;
    public const byte TypePoseRight = 0x03;
    public const byte TypeFingers = 0x04; // Since 0.2.0. 0.1.3 leaves it for Nitrox, which ignores it.
    // 0x0A belongs to voices, since 0.7.0. See VoicePacket.
    public const byte TypeHello = 0x10;
    public const byte TypeHelloReply = 0x11;
    public const byte TypeMail = 0x40; // Since 0.5.0, in another kind of packet. See MailCodec.
    public const byte FlagLeft = 1;
    public const byte FlagRight = 2;
    public const byte FlagPda = 4;         // Reading the PDA. Since 0.3.0; older versions ignore it.
    public const byte FlagToolEffect = 8;  // The held tool makes sparks or a beam. Since 0.3.0; older versions ignore it.
    public const byte ControlWantsPoses = 1;
    public const byte ControlWantsFingers = 2; // Since 0.2.0.
    public const byte ControlReadsMail = 4;    // Since 0.5.0; older versions ignore it.

    /// <summary>Largest hand offset from the body origin that is accepted, in metres.</summary>
    public const float MaxOffset = 2.5f;

    private const double Span = 65536.0; // seq and flags take the low 16 bits of RealTime

    public static bool HasMagic(byte[] id) =>
        id != null && id.Length == 16 && id[0] == Magic0 && id[1] == Magic1 && (id[7] & 0xF0) == 0;

    // ---------- Pose stream ----------

    /// <summary>The constant id for one hand, or the fingers, of one player.</summary>
    public static byte[] PoseId(byte type, ushort sender)
    {
        var id = new byte[16];
        id[0] = Magic0;
        id[1] = Magic1;
        id[2] = Version;
        id[3] = type;
        id[4] = (byte)(sender & 0xFF);
        id[5] = (byte)(sender >> 8);
        return id;
    }

    /// <summary>True for an id made by <see cref="PoseId"/>, of the current version.</summary>
    public static bool IsPoseId(byte[] id, out byte type, out ushort sender)
    {
        type = 0;
        sender = 0;
        if (!HasMagic(id) || id[2] != Version || (id[3] != TypePoseLeft && id[3] != TypePoseRight && id[3] != TypeFingers))
        {
            return false;
        }
        for (int i = 6; i < 16; i++)
        {
            if (id[i] != 0)
            {
                return false;
            }
        }
        type = id[3];
        sender = (ushort)(id[4] | (id[5] << 8));
        return true;
    }

    /// <summary>Fills 14 floats (left pos, left rot, right pos, right rot) and returns the RealTime value.</summary>
    public static double EncodePose(ushort sender, byte seq, HandPose p, float[] f)
    {
        f[0] = p.Lx; f[1] = p.Ly; f[2] = p.Lz;
        f[3] = p.Lqx; f[4] = p.Lqy; f[5] = p.Lqz; f[6] = p.Lqw;
        f[7] = p.Rx; f[8] = p.Ry; f[9] = p.Rz;
        f[10] = p.Rqx; f[11] = p.Rqy; f[12] = p.Rqz; f[13] = p.Rqw;
        uint check = Checksum(sender, seq, p.Flags, f);
        // An exact integer below 2^48, so it survives as a double and stays finite.
        return check * Span + p.Flags * 256.0 + seq;
    }

    public static bool TryDecodePose(ushort sender, double realTime, float[] f, out byte seq, out HandPose p)
    {
        seq = 0;
        p = default;
        if (f == null || f.Length != 14 || double.IsNaN(realTime) || realTime < 0 || realTime >= 4294967296.0 * Span
            || Math.Floor(realTime) != realTime)
        {
            return false;
        }
        ulong bits = (ulong)realTime;
        seq = (byte)(bits & 0xFF);
        byte flags = (byte)((bits >> 8) & 0xFF);
        uint check = (uint)(bits >> 16);
        if (Checksum(sender, seq, flags, f) != check)
        {
            return false;
        }
        for (int i = 0; i < 14; i++)
        {
            if (float.IsNaN(f[i]) || float.IsInfinity(f[i]))
            {
                return false;
            }
        }

        p.Flags = (byte)(flags & (FlagLeft | FlagRight | FlagPda | FlagToolEffect));
        p.Lx = f[0]; p.Ly = f[1]; p.Lz = f[2];
        p.Rx = f[7]; p.Ry = f[8]; p.Rz = f[9];
        if (!Normalize(ref f[3], ref f[4], ref f[5], ref f[6]) || Length(p.Lx, p.Ly, p.Lz) > MaxOffset)
        {
            p.Flags &= unchecked((byte)~FlagLeft);
        }
        if (!Normalize(ref f[10], ref f[11], ref f[12], ref f[13]) || Length(p.Rx, p.Ry, p.Rz) > MaxOffset)
        {
            p.Flags &= unchecked((byte)~FlagRight);
        }
        p.Lqx = f[3]; p.Lqy = f[4]; p.Lqz = f[5]; p.Lqw = f[6];
        p.Rqx = f[10]; p.Rqy = f[11]; p.Rqz = f[12]; p.Rqw = f[13];
        return true;
    }

    // ---------- Handshake ----------

    public static byte[] EncodeControl(byte type, ushort sender, byte flags, ModVersion mod)
    {
        var id = new byte[16];
        id[0] = Magic0;
        id[1] = Magic1;
        id[2] = Version;
        id[3] = type;
        id[4] = (byte)(sender & 0xFF);
        id[5] = (byte)(sender >> 8);
        id[6] = flags;
        id[8] = mod.Major; // Byte 7 stays zero; see HasMagic.
        id[9] = mod.Minor;
        id[10] = mod.Patch;
        ushort check = (ushort)IdChecksum(id, 14);
        id[14] = (byte)(check & 0xFF);
        id[15] = (byte)(check >> 8);
        return id;
    }

    /// <summary>
    /// Reads a handshake of any protocol version. Only one with <paramref name="protocol"/> equal to
    /// <see cref="Version"/> can share hands with this version.
    /// </summary>
    public static bool TryDecodeControl(byte[] id, out byte protocol, out byte type, out ushort sender, out byte flags, out ModVersion mod)
    {
        protocol = 0;
        type = 0;
        sender = 0;
        flags = 0;
        mod = default;
        if (!HasMagic(id) || (id[3] != TypeHello && id[3] != TypeHelloReply))
        {
            return false;
        }
        ushort check = (ushort)IdChecksum(id, 14);
        if (id[14] != (byte)(check & 0xFF) || id[15] != (byte)(check >> 8))
        {
            return false;
        }
        protocol = id[2];
        type = id[3];
        sender = (ushort)(id[4] | (id[5] << 8));
        flags = id[6];
        mod = new ModVersion(id[8], id[9], id[10]);
        if (mod.Equals(default))
        {
            mod = ModVersion.Unstated;
        }
        return true;
    }

    // ---------- Events (see PeerEvents) ----------

    // Older versions leave the types they don't know to Nitrox, which ignores them.
    public const byte FirstEvent = 0x20, LastEvent = 0x3F;         // Since 0.3.0.
    public const byte FirstLateEvent = 0x50, LastLateEvent = 0x9F; // Since 0.7.0.
    private static byte _eventCount;

    public static byte[] EncodeEvent(byte type, ushort sender, byte data)
    {
        byte[] id = EncodeControl(type, sender, data, default);
        id[11] = _eventCount++; // Two equal events in a row still differ.
        ushort check = (ushort)IdChecksum(id, 14);
        id[14] = (byte)(check & 0xFF);
        id[15] = (byte)(check >> 8);
        return id;
    }

    internal static bool IsEvent(byte type) =>
        type is >= FirstEvent and <= LastEvent or >= FirstLateEvent and <= LastLateEvent;

    public static bool TryDecodeEvent(byte[] id, out byte type, out ushort sender, out byte data)
    {
        type = 0;
        sender = 0;
        data = 0;
        if (!HasMagic(id) || id[2] != Version || !IsEvent(id[3]))
        {
            return false;
        }
        ushort check = (ushort)IdChecksum(id, 14);
        if (id[14] != (byte)(check & 0xFF) || id[15] != (byte)(check >> 8))
        {
            return false;
        }
        type = id[3];
        sender = (ushort)(id[4] | (id[5] << 8));
        data = id[6];
        return true;
    }

    // ---------- Helpers ----------

    [StructLayout(LayoutKind.Explicit)]
    private struct FloatBits
    {
        [FieldOffset(0)] public float F;
        [FieldOffset(0)] public uint U;
    }

    internal static uint Mix(uint h, uint value)
    {
        for (int b = 0; b < 4; b++)
        {
            h = (h ^ ((value >> (8 * b)) & 0xFF)) * 16777619;
        }
        return h;
    }

    /// <summary>FNV-1a over the header values and every float's bit pattern.</summary>
    public static uint Checksum(ushort sender, byte seq, byte flags, float[] f)
    {
        uint h = 2166136261;
        h = Mix(h, 0x4842u | ((uint)Version << 16));
        h = Mix(h, sender | ((uint)seq << 16) | ((uint)flags << 24));
        foreach (float value in f)
        {
            h = Mix(h, new FloatBits { F = value }.U);
        }
        return h;
    }

    internal static uint IdChecksum(byte[] id, int count)
    {
        uint h = 2166136261;
        for (int i = 0; i < count; i++)
        {
            h = (h ^ id[i]) * 16777619;
        }
        return h;
    }

    private static float Length(float x, float y, float z) => (float)Math.Sqrt(x * x + y * y + z * z);

    private static bool Normalize(ref float x, ref float y, ref float z, ref float w)
    {
        float n = (float)Math.Sqrt(x * x + y * y + z * z + w * w);
        if (n < 0.5f || n > 1.5f)
        {
            x = 0; y = 0; z = 0; w = 1;
            return false;
        }
        x /= n; y /= n; z /= n; w /= n;
        return true;
    }
}
