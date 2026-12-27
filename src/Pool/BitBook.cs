using System;

namespace HundoBuddy.Pool;

/// <summary>
/// As many bits as are needed, written and read one field after the other, and as text for <see cref="PeerMail"/>. The
/// first bits say which version wrote it, the last ones prove that nothing is missing.
/// </summary>
internal sealed class BitBook
{
    private const int Room = 1024; // Bytes. The longest is the whole match for a friend who comes back: 600 at the most.

    private readonly byte[] _bytes = new byte[Room];

    /// <summary>The next bit to write or read, and how many there are.</summary>
    public int At { get; private set; }
    public int Length { get; private set; }

    /// <summary>More was read than was written, so none of it can be trusted.</summary>
    public bool IsPastEnd { get; private set; }

    /// <summary>More was written than there is room for. Then it has no text.</summary>
    public bool IsFull { get; private set; }

    public void Clear()
    {
        Array.Clear(_bytes, 0, Room);
        At = Length = 0;
        IsPastEnd = IsFull = false;
    }

    public void Put(ulong value, int bits)
    {
        if (IsFull |= At + bits > Room * 8 - 16)
        {
            return; // An error here would come up in the middle of somebody's shot.
        }
        Write(value, bits);
    }

    private void Write(ulong value, int bits)
    {
        for (int i = 0; i < bits; i++, At++)
        {
            if ((value >> i & 1) != 0)
            {
                _bytes[At >> 3] |= (byte)(1 << (At & 7));
            }
        }
        Length = At;
    }

    public void Put(bool value) => Put(value ? 1u : 0u, 1);

    /// <summary>A number that may be below zero.</summary>
    public void PutSigned(int value, int bits) => Put((ulong)(value + (1 << (bits - 1))), bits);

    public ulong TakeLong(int bits)
    {
        ulong value = 0;
        for (int i = 0; i < bits; i++, At++)
        {
            if (At >= Length)
            {
                IsPastEnd = true;
                return 0;
            }
            value |= (ulong)(_bytes[At >> 3] >> (At & 7) & 1) << i;
        }
        return value;
    }

    public uint Take(int bits) => (uint)TakeLong(bits);

    public bool TakeFlag() => Take(1) != 0;

    /// <summary>Reads on from there, for what is read twice.</summary>
    public void GoTo(int at) => At = at;

    public int TakeSigned(int bits) => (int)Take(bits) - (1 << (bits - 1));

    /// <summary>All that was written, with a check number behind it. From here on it can't be written on. Null when it was too much.</summary>
    public string ToText()
    {
        if (IsFull)
        {
            return null;
        }
        Write(Sum(Length), 16);
        return Convert.ToBase64String(_bytes, 0, (Length + 7) >> 3);
    }

    /// <summary>False when the text isn't one of these or a letter of it is wrong. Reading begins at the start.</summary>
    public bool TryFrom(string text)
    {
        Clear();
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(text ?? "");
        }
        catch (FormatException)
        {
            return false;
        }
        if (bytes.Length < 3 || bytes.Length > Room)
        {
            return false;
        }
        Array.Copy(bytes, _bytes, bytes.Length);
        // Up to seven empty bits follow the check number, so it is looked for from the end.
        for (int length = bytes.Length * 8 - 16; length > bytes.Length * 8 - 24; length--)
        {
            At = length;
            Length = length + 16;
            uint said = Take(16);
            if (said == Sum(length))
            {
                Length = length;
                At = 0;
                return true;
            }
        }
        return false;
    }

    private uint Sum(int bits)
    {
        uint sum = 0xFFFF ^ (uint)bits;
        for (int i = 0; i < bits; i++)
        {
            uint bit = (uint)(_bytes[i >> 3] >> (i & 7) & 1);
            sum = ((sum >> 15 ^ bit) & 1) != 0 ? (sum << 1 ^ 0x1021) & 0xFFFF : sum << 1 & 0xFFFF;
        }
        return sum;
    }
}
