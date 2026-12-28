using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The path of a hand in the last moments, and how fast it swung.
///
/// A finger opens a little before or after the arm is at its fastest. So a throw counts the fastest stretch just before
/// the release, not the speed at that very moment. A stretch covers several frames, because the place of a controller
/// trembles a little from one frame to the next.
///
/// Pure code with no Unity calls, so it can be tested on its own.
/// </summary>
internal sealed class SwingTrail
{
    private const int Size = 64;
    private const float Window = 0.16f;  // Seconds before the release that count, unless somebody asks for others.
    private const float Stretch = 0.04f; // Seconds one measurement covers.
    private const float Broken = 0.1f;   // A stretch longer than this had a hitch in it.
    private const int Lately = 8;        // Pictures.
    private const float TooFast = 15f;   // Metres per second. Faster than an arm: the headset lost the controller.

    private readonly Vector3[] _places = new Vector3[Size];
    private readonly float[] _times = new float[Size];
    private int _count; // How many were added. The newest one is at (_count - 1) % Size.

    public void Clear() => _count = 0;

    public void Add(float now, Vector3 place)
    {
        _places[_count % Size] = place;
        _times[_count % Size] = now;
        _count++;
        if (_count >= 2 * Size)
        {
            _count -= Size;
        }
    }

    /// <summary>Seconds from one picture to the next, over the last few. Zero as long as nothing is known about it.</summary>
    public float Picture
    {
        get
        {
            int pictures = Mathf.Min(_count - 1, Lately);
            return pictures > 0 ? (_times[(_count - 1) % Size] - _times[(_count - 1 - pictures) % Size]) / pictures : 0f;
        }
    }

    /// <summary>Speed and direction of the fastest stretch, in metres per second. Zero when there is none.</summary>
    public Vector3 Fastest(float now, float within = Window)
    {
        Vector3 best = Vector3.zero;
        int oldest = Mathf.Max(0, _count - Size);
        for (int end = _count - 1; end > oldest && now - _times[end % Size] <= within; end--)
        {
            for (int start = end - 1; start >= oldest; start--)
            {
                float time = _times[end % Size] - _times[start % Size];
                if (time < Stretch)
                {
                    continue;
                }
                Vector3 speed = (_places[end % Size] - _places[start % Size]) / time;
                if (time <= Broken && speed.sqrMagnitude > best.sqrMagnitude && speed.sqrMagnitude < TooFast * TooFast)
                {
                    best = speed;
                }
                break;
            }
        }
        return best;
    }
}
