using System;

namespace HundoBuddy;

/// <summary>
/// Turns what a microphone gives, at whatever rate it runs, into the rate a voice is sent with. Pure code, for testing.
///
/// Just leaving out samples would fold every hiss above 8 kHz back into the voice as a whistle. So each new sample is
/// worked out from about thirty old ones around it.
/// </summary>
internal sealed class VoiceResampler
{
    private const int Phases = 128;

    private readonly double _step;      // Old samples for each new one.
    private readonly int _reach;        // How many old samples count on either side.
    private readonly float[] _weights;  // For each phase, one weight for each old sample.
    private readonly float[] _old;
    private int _have;
    private double _at;

    public VoiceResampler(int rate)
    {
        _step = (double)rate / VoiceCodec.Rate;
        double narrow = Math.Max(1.0, _step); // Below its own rate there is nothing to take away.
        _reach = (int)Math.Ceiling(6 * narrow);
        _old = new float[_reach * 2 + rate / 4];
        _have = _reach * 2; // It starts with silence behind it.
        _at = _reach;
        _weights = new float[(Phases + 1) * _reach * 2];
        for (int phase = 0; phase <= Phases; phase++)
        {
            double sum = 0;
            for (int i = 0; i < _reach * 2; i++)
            {
                sum += Weight(phase, i, narrow);
            }
            for (int i = 0; i < _reach * 2; i++)
            {
                _weights[phase * _reach * 2 + i] = (float)(Weight(phase, i, narrow) / sum);
            }
        }
    }

    /// <summary>The most old samples that can be given at once.</summary>
    public int Room => _old.Length - _reach * 2 - 1;

    /// <summary>Takes some old samples, and hands every new one on.</summary>
    public void Take(float[] sound, int from, int count, Action<float> give)
    {
        Array.Copy(sound, from, _old, _have, count);
        _have += count;
        while ((int)_at + _reach < _have)
        {
            int whole = (int)_at;
            int row = (int)((_at - whole) * Phases + 0.5) * _reach * 2;
            float sum = 0f;
            for (int i = 0; i < _reach * 2; i++)
            {
                sum += _old[whole - _reach + 1 + i] * _weights[row + i];
            }
            give(sum);
            _at += _step;
        }
        int done = (int)_at - _reach + 1;
        Array.Copy(_old, done, _old, 0, _have - done);
        _have -= done;
        _at -= done;
    }

    // A sinc, cut off a little below the new rate's limit, under a Hann window.
    private double Weight(int phase, int i, double narrow)
    {
        double x = i - _reach + 1 - (double)phase / Phases;
        double along = x / _reach;
        if (Math.Abs(along) >= 1)
        {
            return 0;
        }
        double turn = Math.PI * x * 0.92 / narrow;
        return (Math.Abs(turn) < 1e-9 ? 1 : Math.Sin(turn) / turn) * (0.5 + 0.5 * Math.Cos(Math.PI * along));
    }
}

/// <summary>What a radio does to a voice, and the click when somebody lets go of the button. Pure code, for testing.</summary>
internal static class VoiceSound
{
    // The narrow part of the sound is done by the sound engine (see VoiceSpeaker), after this.
    private static float Drive = 2.2f, Hiss = 260f, ClickHiss = 5200f;

    public static void Radio(short[] sound, ref uint noise)
    {
        for (int i = 0; i < sound.Length; i++)
        {
            float x = sound[i] / 32768f * Drive;
            // Bends the loud parts, like a small amplifier that is turned up too far.
            float bent = x / (1f + Math.Abs(x)) * 1.25f;
            sound[i] = Whole(bent * 32768f / 1.6f + Noise(ref noise) * Hiss);
        }
    }

    /// <summary>One of the pieces of the "kch" at the end of a radio message.</summary>
    /// <param name="piece">Counted from 0.</param>
    /// <param name="pieces">How many there are.</param>
    public static void Click(short[] into, int piece, int pieces, ref uint noise)
    {
        for (int i = 0; i < into.Length; i++)
        {
            float along = (piece + (float)i / into.Length) / pieces;
            // A burst that dies away, with a short gap after the knock of the switch.
            float loud = along < 0.06f ? 1.6f : along < 0.14f ? 0.1f : (1f - along) * (1f - along);
            into[i] = Whole(Noise(ref noise) * ClickHiss * loud);
        }
    }

    public static short Whole(float value) =>
        value >= short.MaxValue ? short.MaxValue : value <= short.MinValue ? short.MinValue : (short)value;

    /// <summary>From -1 to 1.</summary>
    private static float Noise(ref uint seed)
    {
        seed = seed * 1664525u + 1013904223u;
        return (int)seed / 2147483648f;
    }
}
