using System;
using System.Threading.Tasks;
using HundoBuddy.Art;

namespace HundoBuddy.Prayers;

/// <summary>
/// The sound when it is time to pray: two soft tones that swell and fade, like somebody humming. Nothing that is struck,
/// so it doesn't sound like a bell, and it isn't an adhan either: a call to prayer isn't a sound effect.
/// </summary>
internal static class PrayerCall
{
    private const string Name = "time to pray";
    private const double Length = 3.4;

    private static Task<byte[]> _making;

    /// <summary>Works it out on another thread, so that it is there when it is needed.</summary>
    public static void Prepare() => _making ??= Task.Run(() => EffectsGroup.Packed(Make()));

    /// <summary>Whether it can be heard, or never will be.</summary>
    public static bool IsReady => _making != null && _making.IsCompleted && (_making.Status != TaskStatus.RanToCompletion || SoundStock.Add(Name, _making.Result, 2f));

    /// <summary>Only you hear it.</summary>
    public static void Play()
    {
        if (IsReady && _making.Status == TaskStatus.RanToCompletion && MainCamera.camera)
        {
            UnityEngine.Transform eyes = MainCamera.camera.transform;
            SoundStock.Play(Name, eyes.position + eyes.forward);
        }
    }

    internal static float[] Make()
    {
        var all = new double[(int)(Length * SoundMaking.Rate)];
        Hum(all, 0.0, 293.66, 1.7);  // D, and
        Hum(all, 1.1, 440.0, 2.2);   // the A above it.
        double most = 1e-9;
        foreach (double sample in all)
        {
            most = Math.Max(most, Math.Abs(sample));
        }
        var ready = new float[all.Length];
        for (int i = 0; i < all.Length; i++)
        {
            ready[i] = (float)(all[i] / most * 0.35 * SoundMaking.End((double)i / SoundMaking.Rate, Length, 0.05));
        }
        return ready;
    }

    private static void Hum(double[] to, double from, double hertz, double lasts)
    {
        int start = (int)(from * SoundMaking.Rate), count = Math.Min((int)(lasts * SoundMaking.Rate), to.Length - start);
        for (int i = 0; i < count; i++)
        {
            double time = (double)i / SoundMaking.Rate, turn = 2.0 * Math.PI * hertz * time;
            double swell = Math.Sin(Math.PI * Math.Pow(time / lasts, 0.55)); // Rises in a third of it, and takes its time to go.
            to[start + i] += swell * swell * (Math.Sin(turn) + 0.22 * Math.Sin(2.0 * turn + 0.7) + 0.07 * Math.Sin(3.0 * turn + 1.9));
        }
    }
}
