using System;
using static HundoBuddy.Art.SoundMaking;

namespace HundoBuddy.Tennis;

internal enum TennisNote : byte { Bat, Brush, Table, Net, Cord, Floor, Tone, Knock, Roll }

/// <summary>
/// The sounds at the table, worked out in code. Plain numbers, one ear, 16 bits.
///
/// What a hit is made of, measured on recorded games: seven or eight tones side by side, which die away within a few
/// hundredths of a second, none much louder than its neighbours. One tone alone sounds like a toy. Then the click of the
/// two touching, the ball's own tick between 9 and 13 kHz, a thousandth of a second long, and a little of the room.
///
/// Fast strokes are brighter, not only louder. The middle of the blade is dull and short, its edge bright and long: that
/// is how one hears where one has hit the ball. A brushed ball is mostly the rubber's hiss. So there is a small bank of
/// sounds, and each hit picks the nearest one. All are equally loud; how loud a hit is comes from <see cref="Loud"/>.
/// </summary>
internal static class TennisNotes
{
    internal const int Rate = HundoBuddy.Art.SoundMaking.Rate;

    /// <summary>What changes from one hit to the next.</summary>
    private struct Hit
    {
        public double Seconds, Pitch;
        public double Bright;             // dB for each octave above 1 kHz.
        public double Fades;              // Times as long.
        public double Click, Tick, Room;  // dB against the loudest tone.
        public double Rough;              // Seconds that the click lasts.
    }

    // ---------- What there is ----------

    // Metres a second, along the way into the rubber. Between two of them the nearest one is heard.
    private static readonly double[] BatSpeeds = { 1.5, 3.2, 5.5, 9.0, 14.0 }, BrushSpeeds = { 3.0, 6.5, 11.0 };
    private static readonly double[] TableSpeeds = { 1.5, 4.0, 8.0 }, FloorSpeeds = { 1.5, 5.0 };

    /// <summary>How much the blade shakes (News.Ring): the sweet spot, the middle, the edge.</summary>
    private static readonly double[] Places = { 0.2, 0.6, 1.0 };

    /// <summary>What a stroke counts as when nobody says where on the blade it was.</summary>
    internal const double Middle = 0.6;

    private static readonly int[] Versions = { 2, 3, 3, 2, 2, 2, 1, 2, 1 };
    private static readonly int[] First = FirstOfEach();

    internal static int Count => First[First.Length - 1];

    private static int[] FirstOfEach()
    {
        int[] steps = { BatSpeeds.Length * Places.Length, BrushSpeeds.Length, TableSpeeds.Length, 1, 1, FloorSpeeds.Length, 1, 1, 1 };
        var first = new int[steps.Length + 1];
        for (int i = 0; i < steps.Length; i++)
        {
            first[i + 1] = first[i] + steps[i] * Versions[i];
        }
        return first;
    }

    /// <summary>Which note the sound with this number is, and which step of it.</summary>
    internal static TennisNote Of(int sound, out int step, out int version)
    {
        int note = 0;
        while (sound >= First[note + 1])
        {
            note++;
        }
        step = (sound - First[note]) / Versions[note];
        version = (sound - First[note]) % Versions[note];
        return (TennisNote)note;
    }

    public static byte[][] MakeAll()
    {
        var all = new byte[Count][];
        for (int i = 0; i < Count; i++)
        {
            all[i] = Make(i);
        }
        return all;
    }

    public static byte[] Make(int sound)
    {
        TennisNote note = Of(sound, out int step, out int version);
        uint seed = 7879u * (uint)(sound + 11); // Tried out: with others one hit or another has a spike, and is quieter for it.
        return note switch
        {
            TennisNote.Bat => Bat(BatSpeeds[step / Places.Length], Places[step % Places.Length], seed),
            TennisNote.Brush => Brush(BrushSpeeds[step], seed),
            TennisNote.Table => Table(TableSpeeds[step], seed),
            TennisNote.Net => Rustle(0.080, seed),
            TennisNote.Cord => Cord(seed),
            TennisNote.Floor => Floor(FloorSpeeds[step], seed),
            TennisNote.Knock => Wood(seed),
            TennisNote.Roll => Rolling(0.6, seed),
            _ => Bell(0.42),
        };
    }

    // ---------- Hits ----------

    // The blade: wood between two layers of sponge. The lowest are the whole bat bending, the others the blade like a drum.
    private static readonly Tone[] BatTones =
    {
        new(445, -7, 0.0100), new(640, -4, 0.0095), new(850, -1.5, 0.0088), new(1060, 0, 0.0080), new(1330, -1, 0.0070), new(1720, -4, 0.0056),
        new(2230, -7, 0.0044), new(2950, -10, 0.0034),
    };

    // A board of 25 mm, and the shell of the ball, which rings between 1100 and 1700 Hz.
    private static readonly Tone[] TableTones =
    {
        new(560, -11, 0.0070), new(790, -5, 0.0062), new(1010, -3, 0.0056), new(1270, -1, 0.0050), new(1540, 0, 0.0046), new(1960, -3, 0.0036),
        new(2480, -6, 0.0028), new(3150, -11, 0.0022),
    };

    private static readonly Tone[] FloorTones =
    {
        new(290, -5, 0.0110), new(430, -1, 0.0100), new(610, 0, 0.0085), new(860, -3, 0.0070), new(1180, -5, 0.0050), new(1560, -8, 0.0040),
        new(2200, -14, 0.0028),
    };

    private static readonly Tone[] CordTones =
    {
        new(1450, -5, 0.0040), new(1980, -2, 0.0036), new(2500, 0, 0.0032), new(3180, -4, 0.0024), new(3900, -9, 0.0018),
    };

    // The rim of the blade against the board. Both are wood and no ball rings, so it is lower and has no tick.
    private static readonly Tone[] WoodTones =
    {
        new(310, -5, 0.0110), new(470, -1, 0.0100), new(690, 0, 0.0085), new(930, -2, 0.0070), new(1290, -6, 0.0050), new(1750, -11, 0.0036),
    };

    private static byte[] Bat(double speed, double ring, uint seed)
    {
        double hard = Share(speed, 1.5, 14.0), edge = (ring - 0.2) / 0.8;
        return Knock(BatTones, new Hit
        {
            Seconds = 0.26, Pitch = (0.97 + 0.11 * edge) * (0.985 + 0.03 * hard), Bright = -4.6 + 4.6 * hard + 2.8 * (edge - 0.5),
            Fades = 0.72 + 0.62 * edge, Click = -13 + 8 * hard + 3 * (edge - 0.5), Rough = 0.0030, Tick = -27 + 6 * hard + 7 * edge, Room = -13,
        }, seed);
    }

    private static byte[] Table(double speed, uint seed)
    {
        double hard = Share(speed, 1.5, 8.0);
        return Knock(TableTones, new Hit
        {
            Seconds = 0.26, Pitch = 0.99 + 0.02 * hard, Bright = -2.4 + 3.2 * hard, Fades = 1, Click = -12 + 4 * hard, Rough = 0.0015,
            Tick = -17 + 3 * hard, Room = -13,
        }, seed);
    }

    private static byte[] Floor(double speed, uint seed)
    {
        double hard = Share(speed, 1.5, 5.0);
        return Knock(FloorTones, new Hit
        {
            Seconds = 0.26, Pitch = 1, Bright = -2.5 + 2.5 * hard, Fades = 1, Click = -17 + 3 * hard, Rough = 0.0025, Tick = -18 + 2 * hard, Room = -12,
        }, seed);
    }

    private static byte[] Cord(uint seed) =>
        Knock(CordTones, new Hit { Seconds = 0.16, Pitch = 1, Fades = 1, Click = -14, Rough = 0.0010, Tick = -26, Room = -18 }, seed);

    private static byte[] Wood(uint seed) =>
        Knock(WoodTones, new Hit { Seconds = 0.20, Pitch = 1, Bright = -1, Fades = 1, Click = -18, Rough = 0.0020, Tick = -60, Room = -16 }, seed);

    /// <summary>0 to 1, in steps that seem equally large: each doubling of the speed is one.</summary>
    private static double Share(double speed, double from, double to) => Math.Log(speed / from) / Math.Log(to / from);

    private static byte[] Knock(Tone[] parts, Hit hit, uint seed)
    {
        var dry = new double[(int)(0.06 * hit.Pitch * Rate)];
        for (int k = 0; k < parts.Length; k++)
        {
            // No two hits are quite alike, and two sounds with the very same tones would give that away.
            double hertz = parts[k].Hertz * hit.Pitch * (1.0 + 0.022 * Noise(ref seed));
            double fades = parts[k].Fades * hit.Fades * (1.0 + 0.12 * Noise(ref seed));
            double loud = Times(parts[k].Loud + hit.Bright * Math.Log(hertz / 1000.0, 2.0) + 1.0 * Noise(ref seed));
            Ring(dry, hertz, loud, fades, Math.PI * Noise(ref seed));
        }
        // The ball's own ring, far above everything else.
        for (int k = 0; k < 3; k++)
        {
            Ring(dry, (9400 + 1500 * k) * (1.0 + 0.03 * Noise(ref seed)), Times(hit.Tick - 2 * k), 0.0011, Math.PI * Noise(ref seed));
        }
        double dull = 0, click = Times(hit.Click);
        for (int i = 0; i < dry.Length; i++)
        {
            // Only the bright half of the noise: what is left after a dull copy of it is taken away.
            double time = (double)i / Rate, noise = Noise(ref seed);
            dull += (noise - dull) * 0.25;
            dry[i] += time < hit.Rough ? 2.0 * click * (noise - dull) * (1.0 - time / hit.Rough) : 0.0;
            dry[i] *= Math.Min(1.0, time / 0.0003) * End(time, dry.Length / (double)Rate, 0.02);
        }
        return Finished(InRoom(dry, hit.Seconds, hit.Room, 0.34, seed));
    }

    /// <summary>
    /// The rubber takes the ball along: a hiss of a fiftieth of a second, and below it a soft, dull bat. The hiss swells
    /// and fades like the push of the rubber does.
    /// </summary>
    private static byte[] Brush(double speed, uint seed)
    {
        double hard = Share(speed, 3.0, 11.0);
        var dry = new double[(int)(0.06 * Rate)];
        foreach (Tone part in BatTones)
        {
            double hertz = part.Hertz * 0.90 * (1.0 + 0.022 * Noise(ref seed));
            double loud = Times(part.Loud - 4 + (-6.5 + 2.0 * hard) * Math.Log(hertz / 1000.0, 2.0));
            Ring(dry, hertz, loud, part.Fades * 0.8, Math.PI * Noise(ref seed));
        }
        double low = 0, lower = 0, high = 0, lasts = 0.020 - 0.006 * hard, top = 0.22 + 0.16 * hard;
        for (int i = 0; i < dry.Length; i++)
        {
            double time = (double)i / Rate, noise = Noise(ref seed);
            low += (noise - low) * top; // Little above 3 to 5 kHz.
            lower += (low - lower) * top;
            high += (lower - high) * 0.10; // And little below 800 Hz.
            double push = time < lasts ? Math.Sin(Math.PI * Math.Sqrt(time / lasts)) : 0.0;
            dry[i] = dry[i] * Math.Min(1.0, time / 0.0008) * End(time, dry.Length / (double)Rate, 0.02) + 2.6 * push * (lower - high);
        }
        return Finished(InRoom(dry, 0.26, -13, 0.34, seed));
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

    /// <summary>
    /// The ball rolls on the rubber: soft noise between 200 and 900 Hz without an end. The beginning fades in while what
    /// comes after the end fades out, so nobody hears where it starts again.
    /// </summary>
    private static byte[] Rolling(double seconds, uint seed)
    {
        int length = (int)(seconds * Rate), turns = length / 4;
        var noise = new double[length + turns + Rate / 10];
        for (int i = 0; i < noise.Length; i++)
        {
            noise[i] = Noise(ref seed);
        }
        CutAbove(noise, 700);
        CutAbove(noise, 900);
        CutBelow(noise, 200);
        var samples = new double[length];
        for (int i = 0; i < length; i++)
        {
            double part = Math.Min(1.0, (double)i / turns); // The first tenth of a second is left out: the filters begin there.
            int at = i + Rate / 10;
            samples[i] = i < turns ? Math.Sqrt(part) * noise[at] + Math.Sqrt(1.0 - part) * noise[at + length] : noise[at];
        }
        return Finished(samples);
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

    // ---------- Small sums ----------

    /// <summary>
    /// All hits equally loud. Only the very tip of a bright one may reach further up than the others.
    /// </summary>
    private static byte[] Finished(double[] samples)
    {
        double loud = Loudness(samples, out double tip);
        return Packed(samples, Math.Min(_level * tip / loud, 0.89));
    }

    private static double _level = 0.080;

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
    private static double _loudest = 14.0, _softest = 0.16;
    private static double _brushFrom = 0.5;   // From this much brushing on it hisses.
    private static double _brushTakes = 0.45; // So much quieter is a ball that is only brushed.

    /// <summary>0 to 1. A ball that only drops on the bat is still heard.</summary>
    internal static float Loud(double strength)
    {
        double share = strength > 0.0 ? Math.Min(1.0, strength / _loudest) : 0.0; // 0 too for what isn't a number.
        return (float)(_softest + (1.0 - _softest) * Math.Pow(share, 0.8));
    }

    // What the rubbers do to the sound of the usual one: how hard the stroke seems, how loud it is, and how high. Slow: soft
    // sponge and soft wood. Long pimples bend under the ball, and anti is a dead sponge: both are quiet and dull.
    private static double _slowFelt = 0.6, _pimplesFelt = 0.6, _antiFelt = 0.5;
    private static float _slowPitch = 0.93f, _pimplesPitch = 0.96f, _antiPitch = 0.94f, _pimplesLoud = 0.75f, _antiLoud = 0.7f;

    /// <summary>Hardly grips the ball, so it neither hisses nor drags.</summary>
    internal static bool IsSmooth(BatKind rubber) => rubber is BatKind.LongPimples or BatKind.Anti;

    /// <summary>
    /// How much of a stroke was brushed. When nobody says it, as with a friend's strokes, much spin from little impact
    /// counts as brushed.
    /// </summary>
    internal static double BrushOf(double strength, double turns, double ring, double brush) =>
        ring > 0.0 || brush > 0.0 ? Math.Min(1.0, Math.Max(0.0, brush)) : turns > 25.0 && strength < 7.0 ? 0.8 : 0.0;

    /// <summary>Which sound a stroke makes, and how it is played.</summary>
    /// <param name="ring">See News.Ring. 0: not known, which is taken as the middle of the blade.</param>
    /// <param name="brush">0 to 1, from BrushOf.</param>
    /// <param name="chance">0 to 1.</param>
    internal static int OfBat(double strength, double ring, double brush, bool isRim, BatKind bat, double chance,
        out float pitch, out float loud)
    {
        // The rim is wood, whatever the rubber is.
        BatKind heard = isRim && IsSmooth(bat) ? BatKind.AllRound : bat;
        double felt = strength * heard switch { BatKind.Slow => _slowFelt, BatKind.LongPimples => _pimplesFelt, BatKind.Anti => _antiFelt, _ => 1.0 };
        pitch = heard switch { BatKind.Slow => _slowPitch, BatKind.LongPimples => _pimplesPitch, BatKind.Anti => _antiPitch, _ => 1f } * (isRim ? 1.16f : 1f);
        loud = heard switch { BatKind.LongPimples => _pimplesLoud, BatKind.Anti => _antiLoud, _ => 1f };
        loud *= (float)(1.0 - _brushTakes * brush) * (isRim ? 0.8f : 1f);
        if (brush >= _brushFrom && !isRim && !IsSmooth(bat))
        {
            return Pick(TennisNote.Brush, Nearest(BrushSpeeds, felt), chance);
        }
        // Some brushing takes away the brightness first.
        int speed = Nearest(BatSpeeds, felt * (1.0 - 0.6 * brush));
        int place = isRim ? Places.Length - 1 : Nearest(Places, ring > 0.0 ? ring : Middle);
        return Pick(TennisNote.Bat, speed * Places.Length + place, chance);
    }

    internal static int OfTable(double strength, double chance) => Pick(TennisNote.Table, Nearest(TableSpeeds, strength), chance);

    internal static int OfFloor(double strength, double chance) => Pick(TennisNote.Floor, Nearest(FloorSpeeds, strength), chance);

    /// <summary>How a ball that rolls on the bat sounds. Slowly: hardly, and low.</summary>
    /// <param name="speed">m/s on the rubber.</param>
    /// <returns>0 to 1. 0: not at all.</returns>
    internal static float OfRoll(double speed, out float pitch)
    {
        double share = Math.Min(1.0, Math.Max(0.0, speed) / _rollsFast);
        pitch = (float)(0.75 + 0.6 * share);
        return (float)(TennisNumbers.RollIsLoud * Math.Pow(share, 0.8));
    }

    private static double _rollsFast = 0.5; // m/s. Faster than that it is soon off the bat.

    /// <summary>One of the versions of a sound.</summary>
    internal static int Pick(TennisNote note, int step, double chance)
    {
        int versions = Versions[(int)note];
        return First[(int)note] + step * versions + Math.Min(versions - 1, (int)(chance * versions));
    }

    private static int Nearest(double[] steps, double value)
    {
        int best = 0;
        for (int i = 1; i < steps.Length; i++)
        {
            // Twice as fast is as far as half as fast.
            best = value * value > steps[i] * steps[i - 1] ? i : best;
        }
        return best;
    }

    /// <summary>How much faster a note has to be played to be this many half tones higher.</summary>
    internal static float Higher(double halfTones) => (float)Math.Pow(2.0, halfTones / 12.0);
}
