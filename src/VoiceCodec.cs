using System;

namespace HundoBuddy;

/// <summary>
/// Makes a voice small enough to send, and back again. Pure code, for testing.
///
/// Steam has a better one, but only for what comes straight from its own microphone, and it can't be tried out without
/// somebody talking. This is IMA ADPCM, which has been in telephones and games for thirty years: every sample becomes
/// four bits that say how far the sound goes up or down from the last one. A piece is 20 milliseconds long and starts
/// with where the sound is, so a lost piece never spoils the next one.
/// </summary>
internal static class VoiceCodec
{
    public const int Rate = 16000;    // Samples a second. All that a voice needs to be clear.
    public const int Samples = 320;   // In one piece.
    public const int Bytes = 3 + Samples / 2;
    public const float Seconds = (float)Samples / Rate;

    private static readonly int[] Turns = { -1, -1, -1, -1, 2, 4, 6, 8 };

    private static readonly int[] Steps =
    {
        7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107,
        118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963,
        1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894,
        6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794,
        32767,
    };

    /// <summary>What the coder remembers from one piece to the next.</summary>
    internal struct Memory
    {
        public int Value, Step;
    }

    public static void Encode(short[] sound, byte[] into, ref Memory memory)
    {
        into[0] = (byte)memory.Value;
        into[1] = (byte)(memory.Value >> 8);
        into[2] = (byte)memory.Step;
        for (int i = 0; i < Samples; i++)
        {
            int code = Code(sound[i] - memory.Value, Steps[memory.Step]);
            Follow(ref memory, code);
            int at = 3 + i / 2;
            into[at] = (byte)(i % 2 == 0 ? code : into[at] | (code << 4));
        }
    }

    /// <summary>False when these bytes can't be a piece of sound.</summary>
    public static bool Decode(byte[] from, short[] into)
    {
        var memory = new Memory { Value = (short)(from[0] | (from[1] << 8)), Step = from[2] };
        if (memory.Step >= Steps.Length)
        {
            return false;
        }
        for (int i = 0; i < Samples; i++)
        {
            int both = from[3 + i / 2];
            Follow(ref memory, i % 2 == 0 ? both & 15 : both >> 4);
            into[i] = (short)memory.Value;
        }
        return true;
    }

    private static int Code(int difference, int step)
    {
        int code = 0;
        if (difference < 0)
        {
            code = 8;
            difference = -difference;
        }
        for (int bit = 4; bit > 0; bit >>= 1)
        {
            if (difference >= step)
            {
                code |= bit;
                difference -= step;
            }
            step >>= 1;
        }
        return code;
    }

    // Both ends go through here, so they can't drift apart.
    private static void Follow(ref Memory memory, int code)
    {
        int step = Steps[memory.Step];
        int by = step >> 3;
        if ((code & 4) != 0) { by += step; }
        if ((code & 2) != 0) { by += step >> 1; }
        if ((code & 1) != 0) { by += step >> 2; }
        memory.Value = Math.Max(short.MinValue, Math.Min(short.MaxValue, memory.Value + ((code & 8) != 0 ? -by : by)));
        memory.Step = Math.Max(0, Math.Min(Steps.Length - 1, memory.Step + Turns[code & 7]));
    }
}
