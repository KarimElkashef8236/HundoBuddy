using System;

namespace HundoBuddy;

/// <summary>How fast the pictures come, and what they usually cost, over half a minute or a whole one. Plain numbers.</summary>
internal sealed class FrameRateMeter
{
    private readonly float[] _gpu, _cpu;
    private int _times, _frames;

    /// <param name="most">How many measured pictures it keeps. More than that are left out.</param>
    public FrameRateMeter(int most)
    {
        _gpu = new float[most];
        _cpu = new float[most];
    }

    /// <summary>What was measured so far. Seconds.</summary>
    public float Seconds { get; private set; }

    /// <summary>The longest time between two pictures. Seconds.</summary>
    public float Longest { get; private set; }

    /// <summary>Pictures a second.</summary>
    public float Rate => Seconds > 0f ? _frames / Seconds : 0f;

    /// <summary>What a picture usually cost. The middle one of all, because a single long one says nothing. Milliseconds.</summary>
    public float Gpu => Middle(_gpu, _times);
    public float Cpu => Middle(_cpu, _times);

    public void Frame(float seconds)
    {
        _frames++;
        Seconds += seconds;
        Longest = Math.Max(Longest, seconds);
    }

    public void Times(FrameTimes times)
    {
        if (_times < _gpu.Length)
        {
            _gpu[_times] = times.Gpu;
            _cpu[_times] = times.Cpu;
            _times++;
        }
    }

    public void Clear()
    {
        _times = _frames = 0;
        Seconds = Longest = 0f;
    }

    /// <summary>Puts them in order, and says which one is in the middle. 0 when there is none.</summary>
    internal static float Middle(float[] all, int count)
    {
        Array.Sort(all, 0, count);
        return count == 0 ? 0f : count % 2 == 1 ? all[count / 2] : (all[count / 2 - 1] + all[count / 2]) / 2f;
    }
}
