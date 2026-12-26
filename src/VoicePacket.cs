using System;
using System.Runtime.InteropServices;

namespace HundoBuddy;

/// <summary>
/// How 20 milliseconds of a voice travel. Pure code, for testing.
///
/// The Nitrox server only passes on packets it knows, and just one kind of those suits a voice: vehicle movements, which
/// go out at once and are never sent again when they get lost. The hands travel in the same kind (see HandCodec). The
/// largest entry it knows is that of a Prawn Suit, with 13 numbers with a decimal point and two small ones, so four of
/// those carry one piece of sound. Every number with a decimal point holds three bytes and stays an ordinary one between
/// 1 and 2, or -1 and -2, so nothing on the way can stumble over it.
///
/// All four have the same id, made from the sender's number. The server doesn't know it and says so once in its log; a
/// game without HundoBuddy, or with an older one, doesn't know it either and does nothing.
/// </summary>
internal static class VoicePacket
{
    public const int Entries = 4;
    public const int FloatsEach = 13, SmallEach = 2;
    public const int Floats = Entries * FloatsEach, Small = Entries * SmallEach;

    /// <summary>The first piece after a silence.</summary>
    public const byte Start = 1;
    /// <summary>The last one before a silence.</summary>
    public const byte End = 2;
    /// <summary>The speaker has a hand on the ear, so it is meant for the radio.</summary>
    public const byte Radio = 4;

    private const byte Type = 0x0A; // Beside the types in HandCodec, which leaves this one alone.
    private const int InFloats = Floats * 3;
    private const double Most = 281474976710656.0; // 2^48

    [StructLayout(LayoutKind.Explicit)]
    private struct Bits
    {
        [FieldOffset(0)] public float Number;
        [FieldOffset(0)] public uint Raw;
    }

    /// <summary>The id that all pieces of one player's voice carry.</summary>
    public static byte[] Id(ushort sender)
    {
        var id = new byte[16];
        id[0] = HandCodec.Magic0;
        id[1] = HandCodec.Magic1;
        id[2] = HandCodec.Version;
        id[3] = Type;
        id[4] = (byte)sender;
        id[5] = (byte)(sender >> 8);
        return id;
    }

    public static bool IsId(byte[] id, out ushort sender)
    {
        sender = 0;
        if (!HandCodec.HasMagic(id) || id[2] != HandCodec.Version || id[3] != Type)
        {
            return false;
        }
        for (int i = 6; i < id.Length; i++)
        {
            if (id[i] != 0)
            {
                return false;
            }
        }
        sender = (ushort)(id[4] | (id[5] << 8));
        return true;
    }

    /// <summary>Puts a piece of sound into the numbers, and gives the packet's time, which holds all the rest.</summary>
    public static double Pack(ushort sender, ushort number, byte flags, byte[] sound, float[] floats, sbyte[] small)
    {
        for (int i = 0; i < Floats; i++)
        {
            uint three = sound[i * 3] | ((uint)sound[i * 3 + 1] << 8) | ((uint)sound[i * 3 + 2] << 16);
            // The top one of the 24 bits becomes the sign.
            floats[i] = new Bits { Raw = ((three & 0x800000) << 8) | 0x3F800000 | (three & 0x7FFFFF) }.Number;
        }
        for (int i = 0; i < Small; i++)
        {
            small[i] = InFloats + i < VoiceCodec.Bytes ? unchecked((sbyte)sound[InFloats + i]) : (sbyte)0;
        }
        // A whole number below 2^48, which a double holds exactly.
        return Check(sender, number, flags, sound) * 16777216.0 + flags * 65536.0 + number;
    }

    /// <summary>False when it isn't a whole piece of sound from this sender.</summary>
    public static bool Unpack(ushort sender, double time, float[] floats, sbyte[] small, byte[] sound, out ushort number, out byte flags)
    {
        number = 0;
        flags = 0;
        if (!(time >= 0) || time >= Most || Math.Floor(time) != time)
        {
            return false;
        }
        ulong all = (ulong)time;
        number = (ushort)all;
        flags = (byte)(all >> 16);
        for (int i = 0; i < Floats; i++)
        {
            uint raw = new Bits { Number = floats[i] }.Raw;
            if ((raw & 0x7F800000) != 0x3F800000)
            {
                return false;
            }
            sound[i * 3] = (byte)raw;
            sound[i * 3 + 1] = (byte)(raw >> 8);
            sound[i * 3 + 2] = (byte)(((raw >> 16) & 0x7F) | ((raw >> 24) & 0x80));
        }
        for (int i = InFloats; i < VoiceCodec.Bytes; i++)
        {
            sound[i] = unchecked((byte)small[i - InFloats]);
        }
        return Check(sender, number, flags, sound) == (uint)(all >> 24);
    }

    private static uint Check(ushort sender, ushort number, byte flags, byte[] sound)
    {
        uint hash = 2166136261;
        hash = (hash ^ sender) * 16777619;
        hash = (hash ^ number) * 16777619;
        hash = (hash ^ flags) * 16777619;
        for (int i = 0; i < VoiceCodec.Bytes; i++)
        {
            hash = (hash ^ sound[i]) * 16777619;
        }
        return (hash >> 24) ^ (hash & 0xFFFFFF);
    }
}
