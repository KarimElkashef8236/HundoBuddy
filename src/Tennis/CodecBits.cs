using System;

namespace HundoBuddy.Tennis;

/// <summary>Seven floats, each a whole number from 0 to 2^24 - 1.</summary>
internal struct Seven
{
    public float A, B, C, D, E, F, G;
}

/// <summary>
/// 168 bits, written and read one field after the other, the lowest bit first. A float holds whole numbers up to 2^24
/// exactly, and seven of them travel unchanged in one event or one entry of a movement packet, 24 bits in each.
///
/// Whoever sends a number has to go on with the unpacked one, as the other PC does. The way back is the same sum on both.
/// </summary>
internal struct Bits
{
    /// <summary>How many there are.</summary>
    public const int Room = 168;

    private const int PerFloat = 24;
    private const float Limit = 1 << PerFloat;
    /// <summary>The three smaller parts of a rotation are never larger than half the root of 2.</summary>
    private const double LargestPart = 0.7072;

    public ulong Low, Middle, High;
    /// <summary>The next bit to write or read.</summary>
    public int At;

    public void Put(uint value, int bits)
    {
        ulong part = value & ((1UL << bits) - 1);
        int shift = At & 63;
        Add(At >> 6, part << shift);
        if (shift + bits > 64)
        {
            Add((At >> 6) + 1, part >> (64 - shift));
        }
        At += bits;
    }

    public uint Take(int bits)
    {
        int shift = At & 63;
        ulong part = Word(At >> 6) >> shift;
        if (shift + bits > 64)
        {
            part |= Word((At >> 6) + 1) << (64 - shift);
        }
        At += bits;
        return (uint)(part & ((1UL << bits) - 1));
    }

    public void Put(bool value) => Put(value ? 1u : 0u, 1);

    public bool TakeFlag() => Take(1) != 0;

    /// <summary>A number in even steps. What lies outside is cut off at the limit; what is no number at all counts as 0.</summary>
    public void PutNumber(double value, double lowest, double highest, int bits)
    {
        double most = (1UL << bits) - 1;
        double step = Math.Floor(((double.IsNaN(value) ? 0.0 : value) - lowest) / (highest - lowest) * most + 0.5);
        Put(step >= most ? (uint)most : step > 0.0 ? (uint)step : 0u, bits);
    }

    public double TakeNumber(double lowest, double highest, int bits)
    {
        double most = (1UL << bits) - 1;
        return lowest + (highest - lowest) * Take(bits) / most;
    }

    /// <summary>A place in the court: half a millimetre, upwards a quarter.</summary>
    public void PutPlace(V3 p)
    {
        PutNumber(p.x, -4.096, 4.096, 14);
        PutNumber(p.y, -4.096, 4.096, 14);
        PutNumber(p.z, -1.024, 3.072, 14);
    }

    public V3 TakePlace()
    {
        double x = TakeNumber(-4.096, 4.096, 14);
        double y = TakeNumber(-4.096, 4.096, 14);
        return new V3(x, y, TakeNumber(-1.024, 3.072, 14));
    }

    /// <summary>The speed of a ball, in steps of 2.5 mm/s.</summary>
    public void PutSpeed(V3 v) => PutThree(v, 40.96, 15);

    public V3 TakeSpeed() => TakeThree(40.96, 15);

    /// <summary>The spin of a ball, in steps of 0.13 rad/s.</summary>
    public void PutSpin(V3 w) => PutThree(w, 1100.0, 14);

    public V3 TakeSpin() => TakeThree(1100.0, 14);

    public void PutThree(V3 v, double most, int bits)
    {
        PutNumber(v.x, -most, most, bits);
        PutNumber(v.y, -most, most, bits);
        PutNumber(v.z, -most, most, bits);
    }

    public V3 TakeThree(double most, int bits)
    {
        double x = TakeNumber(-most, most, bits);
        double y = TakeNumber(-most, most, bits);
        return new V3(x, y, TakeNumber(-most, most, bits));
    }

    /// <summary>
    /// A rotation to 0.02 degrees: which of its four parts is the largest, and the other three. The largest follows from
    /// them. It is made positive first, because a rotation and its negative are the same.
    /// </summary>
    public void PutWay(Rot way)
    {
        double size = Math.Sqrt(way.x * way.x + way.y * way.y + way.z * way.z + way.w * way.w);
        if (!(size > 1e-9) || double.IsInfinity(size))
        {
            way = new Rot(0.0, 0.0, 0.0, 1.0);
            size = 1.0;
        }
        int largest = 0;
        for (int i = 1; i < 4; i++)
        {
            if (Math.Abs(Part(way, i)) > Math.Abs(Part(way, largest)))
            {
                largest = i;
            }
        }
        double scale = (Part(way, largest) < 0.0 ? -1.0 : 1.0) / size;
        Put((uint)largest, 2);
        for (int i = 0; i < 4; i++)
        {
            if (i != largest)
            {
                PutNumber(Part(way, i) * scale, -LargestPart, LargestPart, 12);
            }
        }
    }

    public Rot TakeWay()
    {
        int largest = (int)Take(2);
        double a = TakeNumber(-LargestPart, LargestPart, 12);
        double b = TakeNumber(-LargestPart, LargestPart, 12);
        double c = TakeNumber(-LargestPart, LargestPart, 12);
        double rest = 1.0 - a * a - b * b - c * c;
        double d = rest > 0.0 ? Math.Sqrt(rest) : 0.0;
        double scale = 1.0 / Math.Sqrt(a * a + b * b + c * c + d * d);
        a *= scale;
        b *= scale;
        c *= scale;
        d *= scale;
        return largest switch
        {
            0 => new Rot(d, a, b, c),
            1 => new Rot(a, d, b, c),
            2 => new Rot(a, b, d, c),
            _ => new Rot(a, b, c, d),
        };
    }

    public Seven ToFloats()
    {
        Bits from = this;
        from.At = 0;
        Seven floats;
        floats.A = from.Take(PerFloat);
        floats.B = from.Take(PerFloat);
        floats.C = from.Take(PerFloat);
        floats.D = from.Take(PerFloat);
        floats.E = from.Take(PerFloat);
        floats.F = from.Take(PerFloat);
        floats.G = from.Take(PerFloat);
        return floats;
    }

    /// <summary>False when one of them isn't a whole number from 0 to 2^24 - 1: then it isn't one of ours.</summary>
    public static bool TryFrom(in Seven floats, out Bits bits)
    {
        bits = default;
        bool fits = bits.PutFloat(floats.A) && bits.PutFloat(floats.B) && bits.PutFloat(floats.C) && bits.PutFloat(floats.D)
            && bits.PutFloat(floats.E) && bits.PutFloat(floats.F) && bits.PutFloat(floats.G);
        bits.At = 0;
        return fits;
    }

    private bool PutFloat(float number)
    {
        if (!(number >= 0f && number < Limit) || (uint)number != number)
        {
            return false;
        }
        Put((uint)number, PerFloat);
        return true;
    }

    private static double Part(Rot way, int index) => index switch
    {
        0 => way.x,
        1 => way.y,
        2 => way.z,
        _ => way.w,
    };

    private readonly ulong Word(int index) => index switch
    {
        0 => Low,
        1 => Middle,
        2 => High,
        _ => 0UL,
    };

    private void Add(int word, ulong part)
    {
        switch (word)
        {
            case 0:
                Low |= part;
                break;
            case 1:
                Middle |= part;
                break;
            case 2:
                High |= part;
                break;
        }
    }
}
