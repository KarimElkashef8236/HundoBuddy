using System;

namespace HundoBuddyTests.Tennis;

/// <summary>
/// Python's random numbers. With them a test here plays the very same random matches as the model in Python did, and only
/// the results have to be kept in a file.
/// </summary>
internal sealed class PyRandom
{
    private readonly uint[] _state = new uint[624];
    private int _at = 624;

    /// <summary>random.Random(seed), for a whole number that isn't negative.</summary>
    public PyRandom(uint seed)
    {
        _state[0] = 19650218;
        for (int k = 1; k < 624; k++)
        {
            _state[k] = 1812433253 * (_state[k - 1] ^ _state[k - 1] >> 30) + (uint)k;
        }
        int i = 1;
        for (int k = 0; k < 624; k++)
        {
            _state[i] = (_state[i] ^ (_state[i - 1] ^ _state[i - 1] >> 30) * 1664525) + seed;
            i = Following(i);
        }
        for (int k = 0; k < 623; k++)
        {
            _state[i] = (_state[i] ^ (_state[i - 1] ^ _state[i - 1] >> 30) * 1566083941) - (uint)i;
            i = Following(i);
        }
        _state[0] = 0x80000000;
    }

    private int Following(int i)
    {
        if (i < 623)
        {
            return i + 1;
        }
        _state[0] = _state[623];
        return 1;
    }

    private uint Next()
    {
        if (_at == 624)
        {
            for (int k = 0; k < 624; k++)
            {
                uint y = _state[k] & 0x80000000 | _state[(k + 1) % 624] & 0x7FFFFFFF;
                _state[k] = _state[(k + 397) % 624] ^ y >> 1 ^ ((y & 1) != 0 ? 0x9908B0DF : 0);
            }
            _at = 0;
        }
        uint x = _state[_at++];
        x ^= x >> 11;
        x ^= x << 7 & 0x9D2C5680;
        x ^= x << 15 & 0xEFC60000;
        return x ^ x >> 18;
    }

    /// <summary>random()</summary>
    public double Double() => ((Next() >> 5) * 67108864.0 + (Next() >> 6)) / 9007199254740992.0;

    /// <summary>uniform(a, b)</summary>
    public double Between(double a, double b) => a + (b - a) * Double();

    /// <summary>randrange(count)</summary>
    public int Below(int count)
    {
        int bits = 0;
        while (count >> bits != 0)
        {
            bits++;
        }
        uint number;
        do
        {
            number = Next() >> 32 - bits;
        }
        while (number >= count);
        return (int)number;
    }

    /// <summary>choice(...)</summary>
    public T Of<T>(params T[] choices) => choices[Below(choices.Length)];
}
