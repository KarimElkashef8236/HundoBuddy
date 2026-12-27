using System;

namespace HundoBuddy.Art;

/// <summary>
/// What sounds that are worked out in code are made of: tones that die away, noise, the room. Pure, so it can run on any
/// thread and in the tests. The seeds make sure that everybody hears the same.
/// </summary>
internal static class SoundMaking
{
    internal const int Rate = 48000;

    /// <summary>One tone of a sound: how high, how loud in dB, and after how many seconds a third of it is left.</summary>
    internal readonly struct Tone
    {
        public readonly double Hertz, Loud, Fades;

        public Tone(double hertz, double loud, double fades)
        {
            Hertz = hertz;
            Loud = loud;
            Fades = fades;
        }
    }

    public static double Times(double decibels) => Math.Pow(10.0, decibels / 20.0);

    /// <summary>Down to 0 in the last part, or it would end with a click.</summary>
    public static double End(double time, double seconds, double part) => Math.Min(1.0, Math.Max(0.0, (seconds - time) / part));

    /// <summary>From -1 to 1. Changes the seed.</summary>
    public static double Noise(ref uint seed)
    {
        seed ^= seed << 13;
        seed ^= seed >> 17;
        seed ^= seed << 5;
        return seed * (2.0 / uint.MaxValue) - 1.0;
    }

    /// <summary>
    /// Adds a tone that dies away. Let each begin at another point of its swing: if all began at 0 they would add up to
    /// one spike in the first moment, and the rest would have to be quieter for it.
    /// </summary>
    /// <param name="begins">Radians.</param>
    public static void Ring(double[] to, double hertz, double loud, double fades, double begins)
    {
        double turn = 2.0 * Math.PI * hertz / Rate, less = Math.Exp(-1.0 / (fades * Rate));
        // Two numbers that turn round each other. A sine for each sample would take ten times as long.
        double sine = loud * Math.Sin(begins), cosine = loud * Math.Cos(begins);
        double across = less * Math.Sin(turn), along = less * Math.Cos(turn);
        for (int i = 0; i < to.Length; i++)
        {
            to[i] += sine;
            double next = sine * along + cosine * across;
            cosine = cosine * along - sine * across;
            sine = next;
        }
    }

    // The calm hall, 6 x 4 x 3 m with soft walls: seconds and dB of what comes back first.
    private static readonly double[] EchoAt = { 0.0049, 0.0083, 0.0127, 0.0171, 0.0238, 0.0316 }, EchoLoud = { -1, -3, -5, -6, -9, -11 };
    private const double RoomFades = 0.052; // Seconds after which a third is left: 60 dB less after 0.36 s.
    private const double EchoesEach = 0.001; // Seconds. With fewer of them one hears a rattle.

    /// <summary>
    /// Adds what comes back from the walls: a few single echoes, and then many small ones that get lost. Each is a dull
    /// copy of the sound.
    /// </summary>
    /// <param name="loud">dB of the first echo against the sound itself.</param>
    /// <param name="bright">Of each step, how much the echo follows: 0.34 leaves little above 3 kHz, 0.5 above 5 kHz.</param>
    public static double[] InRoom(double[] dry, double seconds, double loud, double bright, uint seed)
    {
        var all = new double[(int)(seconds * Rate)];
        var soft = new double[Math.Min(dry.Length, all.Length)];
        double first = 0, second = 0;
        for (int i = 0; i < soft.Length; i++)
        {
            first += (dry[i] - first) * bright;
            second += (first - second) * bright;
            soft[i] = second;
            all[i] = dry[i];
        }
        int late = (int)(seconds / EchoesEach);
        for (int k = 0; k < EchoAt.Length + late; k++)
        {
            double chance = Noise(ref seed), at, gain;
            if (k < EchoAt.Length)
            {
                at = EchoAt[k] * (1.0 + 0.04 * chance);
                gain = Times(loud + EchoLoud[k]);
            }
            else
            {
                at = 0.010 + (seconds - 0.010) * (k - EchoAt.Length + 0.5 + 0.5 * chance) / late;
                gain = Times(loud - 10.0) * Math.Exp(-at / RoomFades);
            }
            gain *= Noise(ref seed) < 0 ? -1.0 : 1.0;
            int from = (int)(at * Rate), length = Math.Min(soft.Length, all.Length - from);
            for (int i = 0; i < length; i++)
            {
                all[from + i] += gain * soft[i];
            }
        }
        for (int i = 0; i < all.Length; i++)
        {
            all[i] *= End((double)i / Rate, seconds, 0.05);
        }
        return all;
    }

    /// <summary>
    /// About how loud a short sound seems: its strongest twentieth of a second, with deep tones counting less, as they do
    /// for the ear.
    /// </summary>
    /// <param name="tip">The highest single sample.</param>
    public static double Loudness(double[] samples, out double tip)
    {
        const int Window = Rate / 20;
        double deep = 0, deeper = 0, sum = 0, most = 1e-12;
        tip = 1e-9;
        var heard = new double[samples.Length];
        for (int i = 0; i < samples.Length; i++)
        {
            deep += (samples[i] - deep) * 0.075; // About as deaf below 600 Hz as an ear is.
            deeper += (samples[i] - deep - deeper) * 0.014;
            double value = samples[i] - deep - deeper;
            heard[i] = value * value;
            sum += heard[i] - (i >= Window ? heard[i - Window] : 0.0);
            most = Math.Max(most, sum);
            tip = Math.Max(tip, Math.Abs(samples[i]));
        }
        return Math.Sqrt(most / Window);
    }

    /// <summary>Takes off what lies below: nobody hears it, and it only uses up loudness.</summary>
    public static void CutBelow(double[] samples, double hertz)
    {
        double low = 0, share = 1.0 - Math.Exp(-2.0 * Math.PI * hertz / Rate);
        for (int i = 0; i < samples.Length; i++)
        {
            low += (samples[i] - low) * share;
            samples[i] -= low;
        }
    }

    /// <summary>Makes it duller: 6 dB less for each octave above.</summary>
    public static void CutAbove(double[] samples, double hertz)
    {
        double low = 0, share = 1.0 - Math.Exp(-2.0 * Math.PI * hertz / Rate);
        for (int i = 0; i < samples.Length; i++)
        {
            low += (samples[i] - low) * share;
            samples[i] = low;
        }
    }

    /// <summary>Adds one sound to another. What doesn't fit is left out.</summary>
    public static void Add(double[] to, double[] what, double seconds, double loud)
    {
        int from = (int)(seconds * Rate), length = Math.Min(what.Length, to.Length - from);
        for (int i = 0; i < length; i++)
        {
            to[from + i] += loud * what[i];
        }
    }
}
