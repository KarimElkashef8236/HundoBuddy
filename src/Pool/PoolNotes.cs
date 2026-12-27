using System;
using static HundoBuddy.Art.SoundMaking;

namespace HundoBuddy.Pool;

/// <summary>
/// The sounds of a pool table, worked out from what happens there. One ear, from -1 to 1, 48000 samples a second. They
/// aren't equally loud: that and which one to take is up to <see cref="PoolBank"/>. Slow, so not on the game's thread.
///
/// A hard ball doesn't ring where one can hear it. What one hears is the jolt: a ball that is suddenly pushed shoves the
/// air away. Its size decides how high that is, 2.7 kHz for a pool ball, and the push lasts 0.28 ms at 1 m/s and a little
/// less when it is faster. The leather tip pushes for up to 2 ms and makes the wood of the cue sing. The cushion's rubber
/// takes 5 ms, so only the low tones of the rail are left. Compared with recorded ones in tones and fading.
/// </summary>
internal static class PoolNotes
{
    /// <summary>Metres. A snooker ball has 0.02625 and sounds higher by as much as it is smaller.</summary>
    internal const double PoolBall = 0.028575;

    private const double Sound = 343.0; // Metres a second.
    private const int Finer = 8;        // The push takes only 13 samples, so it is worked out at 8 times the rate.

    // ---------- Pushes ----------

    /// <summary>A push that swells and fades, at the finer rate. Its samples add up to 1.</summary>
    private static double[] Push(double seconds, double shape, double sooner = 1.0)
    {
        var made = new double[Math.Max(4, (int)Math.Round(seconds * Rate * Finer))];
        double sum = 0;
        for (int i = 0; i < made.Length; i++)
        {
            made[i] = Math.Pow(Math.Sin(Math.PI * Math.Pow((i + 0.5) / made.Length, sooner)), shape);
            sum += made[i];
        }
        for (int i = 0; i < made.Length; i++)
        {
            made[i] /= sum;
        }
        return made;
    }

    /// <summary>What the air makes of a ball that is pushed: s (s + 2 / s + 2), with s in turns of the sound round the ball.</summary>
    private static double[] Shoved(double[] push, double radius, double seconds)
    {
        double k = 2.0 * Rate * Finer * radius / Sound, all = k * k + 2 * k + 2;
        double into = k / all, last = (4 - 2 * k * k) / all, before = (k * k - 2 * k + 2) / all;
        var made = new double[(int)(seconds * Rate * Finer)];
        for (int i = 0; i < made.Length; i++)
        {
            double now = i < push.Length ? push[i] : 0, two = i >= 2 && i - 2 < push.Length ? push[i - 2] : 0;
            made[i] = into * (now - two) - (i >= 1 ? last * made[i - 1] : 0) - (i >= 2 ? before * made[i - 2] : 0);
        }
        return made;
    }

    private static readonly double[] Smooth = MakeSmooth();

    private static double[] MakeSmooth()
    {
        var made = new double[129];
        double sum = 0;
        for (int i = 0; i < made.Length; i++)
        {
            double at = (i - 64) * 0.9 / Finer;
            made[i] = (i == 64 ? 1.0 : Math.Sin(Math.PI * at) / (Math.PI * at)) * (0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / 128));
            sum += made[i];
        }
        for (int i = 0; i < made.Length; i++)
        {
            made[i] /= sum;
        }
        return made;
    }

    /// <summary>From the finer rate to 48000 a second, without what doesn't fit into that. Begins 8 samples later, in silence.</summary>
    private static double[] Coarser(double[] fine, double seconds)
    {
        var made = new double[(int)(seconds * Rate)];
        for (int i = 0; i < made.Length; i++)
        {
            int middle = (i - 8) * Finer;
            for (int k = 0; k < Smooth.Length; k++)
            {
                int at = middle + k - 64;
                made[i] += at >= 0 && at < fine.Length ? Smooth[k] * fine[at] : 0;
            }
        }
        return made;
    }

    /// <summary>Tones that a push sets off. A long push hardly moves the high ones.</summary>
    private static void Strike(double[] to, double[] push, Tone[] tones, double loud, ref uint seed)
    {
        foreach (Tone tone in tones)
        {
            double hertz = tone.Hertz * (1.0 + 0.015 * Noise(ref seed)), along = 0, across = 0, turn = 2.0 * Math.PI * hertz / (Rate * Finer);
            for (int i = 0; i < push.Length; i++)
            {
                along += push[i] * Math.Cos(turn * i);
                across += push[i] * Math.Sin(turn * i);
            }
            Ring(to, hertz, loud * Times(tone.Loud) * Math.Sqrt(along * along + across * across), tone.Fades, 0.0);
        }
    }

    private static double Highest(double[] samples)
    {
        double most = 1e-12;
        foreach (double sample in samples)
        {
            most = Math.Max(most, Math.Abs(sample));
        }
        return most;
    }

    /// <summary>As loud as asked at its highest, so that the parts of a sound can be weighed against each other.</summary>
    private static double[] Scaled(double[] samples, double to = 1.0)
    {
        double by = to / Highest(samples);
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] *= by;
        }
        return samples;
    }

    private static double Within(double value, double least, double most) => Math.Max(least, Math.Min(most, value));

    /// <summary>How loud the hall answers, in dB. Quieter than it would be, because in a ship everything answers.</summary>
    private const double Hall = -11;

    private static float[] InHall(double[] dry, double seconds, double bright, double cut, uint seed, double loud = Hall)
    {
        double[] all = InRoom(dry, seconds, loud, bright, seed);
        CutBelow(all, cut);
        var made = new float[all.Length];
        for (int i = 0; i < made.Length; i++)
        {
            made[i] = (float)(all[i] * Math.Min(1.0, i / 12.0) * End((double)i / Rate, seconds, 0.02)); // The cut has moved the ends off 0.
        }
        return made;
    }

    // ---------- Hits ----------

    private static readonly Tone[] TableTones = { new(337, -38, 0.013), new(677, -32, 0.0087), new(1040, -30, 0.0072) };

    /// <summary>Two balls meet.</summary>
    /// <param name="speed">Metres a second, along the line from one to the other.</param>
    public static float[] BallHit(double speed, uint seed = 1, double radius = PoolBall) => InHall(Click(speed, seed, radius), 0.30, 0.5, 60, seed + 77);

    private static double[] Click(double speed, uint seed, double radius)
    {
        double[] push = Push(0.00028 * Math.Pow(Within(speed, 0.05, 20.0), -0.2), 1.5), one = Shoved(push, radius, 0.0048);
        // The other ball is pushed the other way, and is a little farther from the ear, or nearer. Then cloth and slate send it back.
        double cosine = Math.Cos((35.0 + 14.0 * Noise(ref seed)) * Math.PI / 180.0);
        int later = (int)(2.0 * radius * cosine / Sound * Rate * Finer), below = (int)(2.0 * radius * 0.75 / Sound * Rate * Finer);
        var both = new double[one.Length];
        for (int i = 0; i < both.Length; i++)
        {
            both[i] = one[i] - (i >= later ? one[i - later] : 0);
        }
        for (int i = both.Length - 1; i >= below; i--)
        {
            both[i] += 0.55 * both[i - below];
        }
        double[] made = Scaled(Coarser(both, 0.06));
        Strike(made, push, TableTones, 1.0, ref seed);
        return made;
    }

    // Of a wooden cue.
    private static readonly Tone[] CueTones =
    {
        new(545, -7.5, 0.0080), new(768, -6, 0.0065), new(1046, -4.2, 0.0058), new(1266, -3.1, 0.0051), new(1531, -0.4, 0.0065), new(1951, 0.4, 0.0043),
        new(2244, 0, 0.0041), new(2634, -0.4, 0.0036), new(3062, -1.9, 0.0043), new(3700, -6.9, 0.0029), new(4590, -12, 0.0029),
    };

    /// <summary>The cue meets the white ball.</summary>
    /// <param name="speed">Of the cue, metres a second.</param>
    /// <param name="isMiscue">The tip has slipped off: a sharp crack, and a scratch across the ball.</param>
    public static float[] TipHit(double speed, bool isMiscue, uint seed = 2)
    {
        // The leather gives way slowly. The faster it comes, the harder it is.
        double hard = isMiscue ? 1.0 : Within(0.15 + 0.28 * Math.Log(Math.Max(0.1, speed), 2.0), 0.05, 1.0);
        double seconds = (0.0020 - 0.0013 * hard) * Math.Pow(Within(speed, 0.1, 20.0), -0.2) * (isMiscue ? 0.5 : 1.0);
        double[] slow = Push(seconds, 1.3, 0.6), first = Push(0.42 * seconds * (1.15 - 0.4 * hard), 1.5), dry = new double[(int)(0.06 * Rate)];
        Strike(dry, slow, CueTones, 0.5, ref seed);
        Strike(dry, first, CueTones, 1.0, ref seed);
        Scaled(dry);
        Add(dry, Scaled(Coarser(Shoved(first, PoolBall, 0.0045), 0.02)), 0, (isMiscue ? 0.75 : 0.25) + 0.3 * hard);
        double chalk = isMiscue ? 0.5 : 0.10 + 0.15 * hard, lasts = isMiscue ? 0.012 : 0.004, dull = 0, bright = isMiscue ? 0.8 : 0.3;
        for (int i = 0; i < lasts * Rate; i++)
        {
            double time = i / (lasts * Rate);
            dull += (Noise(ref seed) - dull) * bright;
            dry[i] += chalk * dull * Math.Cos(0.5 * Math.PI * time) * (isMiscue ? 0.6 + 0.4 * Math.Sin(60.0 * time) : 1.0); // It slips in jerks.
        }
        return InHall(dry, 0.30, 0.42, 150, seed + 77);
    }

    private static readonly Tone[] RailTones =
    {
        new(118, -20, 0.0174), new(196, -7.5, 0.0188), new(281, -1.9, 0.0232), new(337, 0, 0.0246), new(430, -6, 0.0145), new(540, -7.5, 0.0130),
        new(677, -6, 0.0145), new(820, -12, 0.0087), new(1078, -13, 0.0072), new(1664, -20, 0.0043),
    };

    /// <summary>A ball meets the cushion.</summary>
    /// <param name="speed">Straight into it, metres a second.</param>
    public static float[] Cushion(double speed, uint seed = 3)
    {
        double soft = Within(speed, 0.1, 20.0);
        var dry = new double[(int)(0.12 * Rate)];
        Strike(dry, Push(0.0055 * Math.Pow(soft, -0.2), 1.2), RailTones, 0.12, ref seed);
        Strike(dry, Push(0.0009 * Math.Pow(soft, -0.15), 1.5), RailTones, 1.0, ref seed); // The knock on the cloth, before the rubber gives way.
        Scaled(dry);
        Brushed(dry, 0, 0.008, 0.10, ref seed);
        return InHall(dry, 0.30, 0.12, 90, seed + 77);
    }

    /// <summary>Adds the soft hiss of cloth: noise that swells and fades.</summary>
    private static void Brushed(double[] to, double from, double seconds, double loud, ref uint seed)
    {
        double first = 0, second = 0;
        int start = (int)(from * Rate), count = (int)(seconds * Rate);
        for (int i = 0; i < count && start + i < to.Length; i++)
        {
            first += (Noise(ref seed) - first) * 0.25;
            second += (first - second) * 0.25;
            to[start + i] += 2.5 * loud * second * Math.Sin(Math.PI * i / count);
        }
    }

    // ---------- Pockets ----------

    private static readonly Tone[] PocketTones = { new(92, -4, 0.030), new(148, 0, 0.026), new(231, -2, 0.020), new(352, -7, 0.014), new(560, -13, 0.009) };

    /// <summary>A ball falls into a leather pocket.</summary>
    /// <param name="leather">A recorded slap on leather, or null for a thud alone.</param>
    public static float[] Pocket(double speed, float[] leather, uint seed = 4)
    {
        double hard = Within(speed / 4.0, 0.05, 1.5);
        var dry = new double[(int)(0.30 * Rate)];
        Strike(dry, Push(0.0030 * Math.Pow(Within(speed, 0.1, 20.0), -0.2), 1.3, 0.8), PocketTones, 1.0, ref seed);
        Scaled(dry);
        // Slow balls only drop into the net. Fast ones slap the leather, and knock on the one that lies there already.
        AddAt(dry, leather, 0.0, 1.1 * Math.Sqrt(hard) / Highest(leather), 1.0 + 0.08 * Noise(ref seed));
        AddAt(dry, leather, 0.055 + 0.015 * Noise(ref seed), 0.30 / Highest(leather), 0.80 + 0.05 * Noise(ref seed)); // And it falls back.
        return InHall(dry, 0.45, 0.34, 60, seed + 77, Hall - 3);
    }

    private static double Highest(float[] samples)
    {
        float most = 1e-9f;
        for (int i = 0; samples != null && i < samples.Length; i++)
        {
            most = Math.Max(most, Math.Abs(samples[i]));
        }
        return most;
    }

    /// <summary>Adds a recorded sound, played faster or slower.</summary>
    private static void AddAt(double[] to, float[] what, double seconds, double loud, double pitch)
    {
        int from = (int)(seconds * Rate);
        for (int i = 0; what != null && from + i < to.Length; i++)
        {
            double at = i * pitch;
            var left = (int)at;
            if (left + 1 >= what.Length)
            {
                return;
            }
            to[from + i] += loud * (what[left] + (at - left) * (what[left + 1] - what[left]));
        }
    }

    /// <summary>A ball falls into a pocket with a gully below, rolls down inside the table and meets those that lie there.</summary>
    /// <param name="seconds">From the pocket to the end of its way. The sound goes on for a moment.</param>
    /// <param name="tube">Recorded knocks on a plastic tube, or null.</param>
    public static float[] Gully(double seconds, float[][] tube, uint seed = 5)
    {
        double all = seconds + 0.35;
        var dry = new double[(int)(all * Rate)];
        // It rolls: noise through the two tones of the tube, a little stronger once in each turn of the ball.
        double low = 0, turn = 0, jolt = 0;
        var first = new Reson(325, 0.010);
        var second = new Reson(577, 0.007);
        var third = new Reson(1130, 0.004);
        for (int i = 0; i < seconds * Rate; i++)
        {
            double time = (double)i / Rate, speed = 0.7 + 0.6 * time / seconds;
            turn += speed / PoolBall / Rate;
            jolt += (Noise(ref seed) - jolt) * 0.002;
            low += (Noise(ref seed) - low) * 0.30;
            double rolls = low * (1.0 + 0.45 * Math.Sin(turn) + 9.0 * jolt) * speed * Math.Min(1.0, time / 0.06) * End(time, seconds, 0.03);
            dry[i] += 0.10 * (first.Next(rolls) + 0.7 * second.Next(rolls) + 0.35 * third.Next(rolls)) + 0.05 * rolls;
        }
        Scaled(dry, 0.30);
        int count = tube?.Length ?? 0;
        if (count > 0)
        {
            AddAt(dry, tube[0], 0.0, 0.9 / Highest(tube[0]), 0.92); // It falls in.
            for (double time = 0.16 + 0.05 * Noise(ref seed); time < seconds - 0.1; time += 0.30 + 0.12 * Noise(ref seed)) // Bends and joints.
            {
                float[] knock = tube[(int)((0.5 + 0.4999 * Noise(ref seed)) * count)];
                AddAt(dry, knock, time, (0.16 + 0.08 * Noise(ref seed)) / Highest(knock), 1.05 + 0.15 * Noise(ref seed));
            }
        }
        // And it meets the others. Wood lies between them and you.
        double[] knocks = Click(1.0, seed, PoolBall);
        CutAbove(knocks, 1500);
        Scaled(knocks);
        Add(dry, knocks, seconds, 0.8);
        Add(dry, knocks, seconds + 0.055, 0.25);
        Add(dry, knocks, seconds + 0.088, 0.10);
        return InHall(dry, all, 0.20, 90, seed + 77, Hall - 4);
    }

    /// <summary>Lets through what is near one tone.</summary>
    private struct Reson
    {
        private readonly double _along, _less, _into;
        private double _last, _before;

        public Reson(double hertz, double fades)
        {
            double less = Math.Exp(-1.0 / (fades * Rate));
            _along = 2.0 * less * Math.Cos(2.0 * Math.PI * hertz / Rate);
            _less = less * less;
            _into = (1.0 - less) * 2.0;
            _last = _before = 0;
        }

        public double Next(double value)
        {
            double now = _into * value + _along * _last - _less * _before;
            _before = _last;
            _last = now;
            return now;
        }
    }

    // ---------- Rolling, and the rest ----------

    /// <summary>
    /// A ball rolls on cloth and slate: a low murmur that goes round without a seam. How loud and how high it is played
    /// follows its speed, see PoolBank.Rolling. Nothing recorded was found for this.
    /// </summary>
    public static float[] Roll(uint seed = 6)
    {
        const double Seconds = 2.4, Blend = 0.30;
        int length = (int)(Seconds * Rate), blend = (int)(Blend * Rate);
        var dry = new double[length + blend];
        double first = 0, second = 0, hiss = 0, hissing = 0, sways = 0;
        for (int i = 0; i < dry.Length; i++)
        {
            first += (Noise(ref seed) - first) * 0.028; // Little above 220 Hz, and much less above 400.
            second += (first - second) * 0.028;
            hiss += (Noise(ref seed) - hiss) * 0.20;
            hissing += (hiss - hissing) * 0.20;
            sways += (Noise(ref seed) - sways) * 0.0006;
            dry[i] = (second + 0.012 * hissing) * (1.0 + 14.0 * sways);
        }
        CutBelow(dry, 70);
        CutBelow(dry, 70);
        var made = new float[length];
        for (int i = 0; i < length; i++)
        {
            // What comes after the end fades out over the beginning, and the beginning fades in.
            double share = Math.Min(1.0, (double)i / blend) * 0.5 * Math.PI;
            made[i] = (float)(i < blend ? dry[i] * Math.Sin(share) + dry[length + i] * Math.Cos(share) : dry[i]);
        }
        return made;
    }

    /// <summary>The balls are pushed together in the triangle: they knock on each other until they lie still, and the wood slides on the cloth.</summary>
    public static float[] Rack(uint seed = 7)
    {
        const double Seconds = 0.75;
        var dry = new double[(int)(Seconds * Rate)];
        Brushed(dry, 0.0, 0.50, 0.10, ref seed);
        for (int i = 0; i < 22; i++)
        {
            double part = i / 22.0, time = 0.03 + 0.50 * Math.Pow(part, 0.8) + 0.012 * Noise(ref seed);
            double loud = (0.55 + 0.45 * Noise(ref seed)) * (1.0 - 0.75 * part);
            Add(dry, Click(0.3 + 0.3 * loud, seed + (uint)i, PoolBall), Math.Max(0.0, time), loud);
        }
        var wood = new double[(int)(0.10 * Rate)];
        Strike(wood, Push(0.0015, 1.5), RailTones, 1.0, ref seed);
        Add(dry, Scaled(wood), 0.55, 0.30); // It is lifted off.
        return InHall(dry, Seconds + 0.15, 0.42, 90, seed + 77);
    }
}
