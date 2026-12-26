using System;

namespace HundoBuddy.Tennis;

internal enum TennisNote : byte { BatHard, BatHardToo, BatSoft, BatSoftToo, Table, TableToo, TableThree, Net, Cord, Floor, Tone }

/// <summary>
/// The sounds at the table, worked out in code: a few tones that die away quickly, and a little noise. Loudness and pitch
/// change with each hit, so a handful of them is enough. Plain numbers, one ear, 16 bits.
/// </summary>
internal static class TennisNotes
{
    internal const int Rate = 48000;
    internal const int Count = (int)TennisNote.Tone + 1;

    /// <summary>One tone of a sound: how high, how loud, and after how many seconds a third of it is left.</summary>
    private readonly struct Part
    {
        public readonly double Hertz, Loud, Fades;

        public Part(double hertz, double loud, double fades)
        {
            Hertz = hertz;
            Loud = loud;
            Fades = fades;
        }
    }

    public static byte[][] MakeAll()
    {
        var all = new byte[Count][];
        for (int i = 0; i < Count; i++)
        {
            all[i] = Make((TennisNote)i);
        }
        return all;
    }

    public static byte[] Make(TennisNote note) => note switch
    {
        // The click is the ball's shell on the rubber, the tones are the wood below it.
        TennisNote.BatHard => Knock(0.045, 0.55, 0.0030, 11, new Part(1210, 1.0, 0.0080), new Part(2310, 0.55, 0.0045), new Part(420, 0.30, 0.0075)),
        TennisNote.BatHardToo => Knock(0.045, 0.55, 0.0030, 12, new Part(1285, 1.0, 0.0074), new Part(2260, 0.50, 0.0048), new Part(450, 0.28, 0.0075)),
        TennisNote.BatSoft => Knock(0.045, 0.22, 0.0030, 13, new Part(925, 1.0, 0.0090), new Part(2300, 0.16, 0.0035), new Part(360, 0.40, 0.0085)),
        TennisNote.BatSoftToo => Knock(0.045, 0.22, 0.0030, 14, new Part(985, 1.0, 0.0086), new Part(2280, 0.15, 0.0035), new Part(380, 0.38, 0.0085)),
        TennisNote.Table => Knock(0.025, 0.30, 0.0015, 15, new Part(1500, 1.0, 0.0046), new Part(3150, 0.22, 0.0022), new Part(640, 0.30, 0.0050)),
        TennisNote.TableToo => Knock(0.025, 0.30, 0.0015, 16, new Part(1465, 1.0, 0.0048), new Part(3060, 0.20, 0.0022), new Part(610, 0.32, 0.0050)),
        TennisNote.TableThree => Knock(0.025, 0.30, 0.0015, 17, new Part(1540, 1.0, 0.0044), new Part(3260, 0.24, 0.0021), new Part(660, 0.28, 0.0050)),
        TennisNote.Net => Rustle(0.080, 18),
        TennisNote.Cord => Knock(0.020, 0.25, 0.0010, 19, new Part(2500, 1.0, 0.0032), new Part(3900, 0.25, 0.0018)),
        TennisNote.Floor => Knock(0.040, 0.14, 0.0025, 20, new Part(500, 1.0, 0.0085), new Part(1120, 0.20, 0.0040)),
        _ => Bell(0.42),
    };

    /// <summary>Tones that die away, with a click of noise at the start.</summary>
    private static byte[] Knock(double seconds, double click, double clickSeconds, uint seed, params Part[] parts)
    {
        var samples = new double[(int)Math.Round(seconds * Rate)];
        double before = 0, dull = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            double time = (double)i / Rate, value = 0;
            foreach (Part part in parts)
            {
                value += part.Loud * Math.Exp(-time / part.Fades) * Math.Sin(2.0 * Math.PI * part.Hertz * time);
            }
            // Only the bright half of the noise: what is left after a dull copy of it is taken away.
            double noise = Noise(ref seed);
            dull += (noise - dull) * 0.25;
            if (time < clickSeconds)
            {
                value += click * (noise - dull) * (1.0 - time / clickSeconds);
            }
            before += (value - before) * 0.75; // Takes off the hiss at the very top.
            samples[i] = before * Math.Min(1.0, time / 0.0003) * End(time, seconds, 0.006);
        }
        return Packed(samples, 0.80);
    }

    /// <summary>The ball in the net: soft dull noise.</summary>
    private static byte[] Rustle(double seconds, uint seed)
    {
        var samples = new double[(int)Math.Round(seconds * Rate)];
        double first = 0, second = 0, third = 0, deep = 0;
        const double Share = 0.052; // Of each new sample. Three times in a row, so that little is left above 500 Hz.
        for (int i = 0; i < samples.Length; i++)
        {
            double time = (double)i / Rate;
            first += (Noise(ref seed) - first) * Share;
            second += (first - second) * Share;
            third += (second - third) * Share;
            deep += (third - deep) * 0.014; // Nobody hears the lowest part, it would only use up the loudness.
            samples[i] = (third - deep) * Math.Min(1.0, time / 0.004) * Math.Exp(-time / 0.028) * End(time, seconds, 0.015);
        }
        return Packed(samples, 0.70);
    }

    /// <summary>A soft note, 523 Hz. The others are played from it, higher or lower.</summary>
    private static byte[] Bell(double seconds)
    {
        var samples = new double[(int)Math.Round(seconds * Rate)];
        for (int i = 0; i < samples.Length; i++)
        {
            double time = (double)i / Rate, turn = 2.0 * Math.PI * 523.25 * time;
            double swell = Math.Min(1.0, time / 0.010);
            samples[i] = swell * swell * (3.0 - 2.0 * swell) * End(time, seconds, 0.08)
                * (Math.Exp(-time / 0.13) * Math.Sin(turn) + 0.18 * Math.Exp(-time / 0.07) * Math.Sin(2.0 * turn)
                    + 0.05 * Math.Exp(-time / 0.04) * Math.Sin(3.0 * turn));
        }
        return Packed(samples, 0.60);
    }

    // Down to 0 in the last part, or it would end with a click.
    private static double End(double time, double seconds, double part) => Math.Min(1.0, Math.Max(0.0, (seconds - time) / part));

    private static double Noise(ref uint seed)
    {
        seed ^= seed << 13;
        seed ^= seed >> 17;
        seed ^= seed << 5;
        return seed * (2.0 / uint.MaxValue) - 1.0;
    }

    private static byte[] Packed(double[] samples, double loudest)
    {
        double most = 1e-9;
        foreach (double sample in samples)
        {
            most = Math.Max(most, Math.Abs(sample));
        }
        var packed = new byte[2 * samples.Length];
        for (int i = 0; i < samples.Length; i++)
        {
            var value = (short)Math.Round(short.MaxValue * loudest * samples[i] / most);
            packed[2 * i] = (byte)value;
            packed[2 * i + 1] = (byte)(value >> 8);
        }
        return packed;
    }

    // ---------- How loud, and which one ----------

    // Not constants, so they can be tried out while the game runs. Metres a second.
    private static double _hardFrom = 4.5, _loudest = 14.0, _softest = 0.16;

    /// <summary>0 to 1. A ball that only drops on the bat is still heard.</summary>
    internal static float Loud(double strength)
    {
        double share = strength > 0.0 ? Math.Min(1.0, strength / _loudest) : 0.0; // 0 too for what isn't a number.
        return (float)(_softest + (1.0 - _softest) * Math.Pow(share, 0.8));
    }

    /// <summary>A brushed ball hardly sounds: much spin from little impact is soft, and a little lower.</summary>
    /// <param name="chance">0 to 1.</param>
    internal static TennisNote OfBat(double strength, double turns, double chance, out float pitch)
    {
        bool isBrushed = turns > 25.0 && strength < 7.0, isHard = strength >= _hardFrom && !isBrushed, isOther = chance >= 0.5;
        pitch = isBrushed ? 0.85f : 1f;
        return isHard ? (isOther ? TennisNote.BatHardToo : TennisNote.BatHard) : isOther ? TennisNote.BatSoftToo : TennisNote.BatSoft;
    }

    /// <summary>How much faster a note has to be played to be this many half tones higher.</summary>
    internal static float Higher(double halfTones) => (float)Math.Pow(2.0, halfTones / 12.0);
}
