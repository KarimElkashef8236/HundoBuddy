using System;
using HundoBuddy.Art;
using HundoBuddy.Tennis;
using static HundoBuddy.Art.SoundMaking;

namespace HundoBuddy.Pool;

/// <summary>
/// The few sounds at the table that aren't in PoolBank: a hand on the cloth, a ball that is put down or that lands on wood
/// or on the floor, and the soft tone that says "your turn". Made in code, one ear, 16 bits. Pure.
/// </summary>
internal static class PoolKnocks
{
    internal const int Bridge = 0, BallDown = 1, Rail = 2, Floor = 3, Turn = 4, Count = 5;

    // A hand on slate: only low, and mostly the cloth that rustles below it.
    private static readonly Tone[] HandTones = { new(88, -2, 0.016), new(142, 0, 0.013), new(225, -7, 0.009) };

    // Two hundred kilos of slate below the cloth hardly ring. The rail and the floor do.
    private static readonly Tone[] SlateTones = { new(176, 0, 0.014), new(318, -4, 0.010), new(610, -11, 0.006), new(1420, -19, 0.003) };
    private static readonly Tone[] WoodTones = { new(236, -3, 0.022), new(421, 0, 0.017), new(764, -3, 0.012), new(1190, -7, 0.008),
        new(2050, -13, 0.004) };
    private static readonly Tone[] FloorTones = { new(154, -1, 0.026), new(292, 0, 0.020), new(533, -4, 0.013), new(1010, -9, 0.007),
        new(2700, -14, 0.003) };

    /// <summary>Which of them a tone is. -1: it isn't one of ours.</summary>
    public static int Of(PoolTone tone) => tone switch
    {
        PoolTone.Bridge => Bridge,
        PoolTone.BallDown => BallDown,
        PoolTone.Rail => Rail,
        PoolTone.Floor => Floor,
        PoolTone.Turn => Turn,
        _ => -1,
    };

    public static byte[][] MakeAll() => new[]
    {
        Knock(HandTones, 0.16, 0.0060, -8, 700, 11), Knock(SlateTones, 0.18, 0.0020, -14, 2600, 23), Knock(WoodTones, 0.28, 0.0012, -10, 5000, 37),
        Knock(FloorTones, 0.32, 0.0012, -9, 6000, 41), TennisNotes.Make(TennisNotes.Pick(TennisNote.Tone, 0, 0.0)),
    };

    /// <param name="rough">Seconds of noise at the touch, and how loud it is in dB.</param>
    /// <param name="cut">Nothing much above this.</param>
    private static byte[] Knock(Tone[] tones, double seconds, double rough, double noise, double cut, uint seed)
    {
        var dry = new double[(int)(0.12 * Rate)];
        foreach (Tone tone in tones)
        {
            Ring(dry, tone.Hertz, Times(tone.Loud), tone.Fades, Math.PI * Noise(ref seed));
        }
        for (int i = 0; i < dry.Length; i++)
        {
            double time = (double)i / Rate;
            dry[i] += Times(noise) * Noise(ref seed) * Math.Exp(-time / rough);
            dry[i] *= Math.Min(1.0, time / 0.0006) * End(time, 0.12, 0.03);
        }
        CutAbove(dry, cut);
        double[] all = InRoom(dry, seconds, -16, 0.34, seed);
        double most = 0;
        foreach (double one in all)
        {
            most = Math.Max(most, Math.Abs(one));
        }
        var made = new float[all.Length];
        for (int i = 0; i < made.Length; i++)
        {
            made[i] = (float)(0.8 * all[i] / most * Math.Min(1.0, i / 24.0) * End((double)i / Rate, seconds, 0.02));
        }
        return EffectsGroup.Packed(made);
    }
}
