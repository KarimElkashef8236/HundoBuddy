using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Decides how often the picture of the outside screen may be drawn, and when it has to stop. Pure code, for testing.
///
/// A picture is one more look at the whole scene in a single frame. If that frame comes late, the headset stutters. So
/// the three frames after each picture are compared with three others halfway to the next one. A game that stutters by
/// itself stutters in both, and only what comes on top is blamed on the picture. By chance a few more follow a picture
/// now and then, so the more the game stutters, the more has to come on top. When every picture makes a late frame, it
/// takes six of them to draw less often, and another six to stop.
///
/// Many PCs can't keep up with a headset in this game even without a picture. There it is drawn only now and then, and
/// a frame is late when it takes longer than the others do.
///
/// It also stops when drawing usually takes a large share of a frame by itself, in case late frames can't be seen from
/// here. Single slow pictures say nothing: while the PC is busy with something else, one can take five times as long as
/// the next.
/// </summary>
internal sealed class PictureBudget
{
    private const float LateBy = 1.4f;               // The same rule as SpawnPace.
    private const int Seen = 3, Gap = 4;             // Frames that can show a picture's cost, and where the others begin.
    private const int LeastFrames = Gap + Seen + 1;  // From one picture to the next.
    private const float Allowed = 0.12f, TooLate = 5f; // One late frame in eight pictures is let pass.
    private const float Chance = 1.5f;               // And this much more, times how often the other frames are late.
    private const float Struggling = 8f;             // Pictures, more than there were without a late frame.
    private const float NowAndThen = 3f;             // Pictures a second on a PC that can't keep up anyway.
    private const float KeepsUp = 1.2f;              // It does again when frames usually take no longer than this.
    private const float LargeShare = 0.6f;
    private const int TooCostly = 20;                // More slow pictures than quick ones. Two to three seconds if all are.
    private const int Tries = 2;
    private const float Learn = 0.02f;
    private const float FastEnough = 1f / 90f;       // Nobody sees the difference between 200 and 120 on a monitor.
    private const int LongAgo = 1000;

    private readonly float _normal, _slower;
    private int _since = LongAgo, _costly, _stops;
    private float _waited = LongAgo, _usual = 1f / 60f, _blame, _struggle;
    private float _elseUsually; // How often the other frames are late, from 0 to 1. Kept for good, as that is the game itself.
    private bool _fair, _lateAfter, _lateElse, _slow, _weak;

    /// <param name="normal">Pictures a second.</param>
    /// <param name="slower">And when frames come late.</param>
    public PictureBudget(float normal = 8f, float slower = 5f)
    {
        _normal = normal;
        _slower = slower;
    }

    /// <summary>Why it stopped, for the log, or null while the picture may be drawn.</summary>
    public string Stopped { get; private set; }

    /// <summary>Pictures a second.</summary>
    public float Rate => _weak ? NowAndThen : _slow ? _slower : _normal;

    /// <summary>
    /// Starts afresh, for when you sit down at the helm again: it may have been the place. Not after it stopped twice.
    /// </summary>
    public void TryAgain()
    {
        if (_stops < Tries)
        {
            Stopped = null;
            _slow = false;
            _costly = 0;
            Forget();
        }
    }

    /// <summary>A frame without the picture on screen.</summary>
    public void Rest(float lastFrame)
    {
        _fair = false; // Something else is going on, so the last picture isn't judged.
        Count(lastFrame);
    }

    /// <summary>A frame with the picture on screen. True when it is time to draw the next one.</summary>
    /// <param name="lastFrame">How long the last frame took, in seconds.</param>
    /// <param name="shouldTake">How long a frame of this headset takes, or 0 when that isn't known, as on a monitor.</param>
    public bool Frame(float lastFrame, float shouldTake)
    {
        if (Stopped != null)
        {
            Rest(lastFrame);
            return false;
        }
        Count(lastFrame);
        if (_weak && _usual <= shouldTake * KeepsUp)
        {
            _weak = false;
            _struggle = 0f;
        }
        bool late = lastFrame > Normally(shouldTake) * LateBy;
        if (_since <= Seen)
        {
            _lateAfter |= late;
        }
        else if (_since > Gap && _since <= Gap + Seen)
        {
            _lateElse |= late;
        }
        if (_fair && _since == Gap + Seen)
        {
            Judge();
        }
        return Stopped == null && _since >= LeastFrames && _waited >= 1f / Rate;
    }

    /// <summary>The next picture was drawn in this frame.</summary>
    /// <param name="took">Seconds.</param>
    public void Drew(float took, float shouldTake)
    {
        _since = 0;
        _waited = 0f;
        _fair = true;
        _lateAfter = _lateElse = false;
        _costly = Mathf.Max(0, _costly + (took > Normally(shouldTake) * LargeShare ? 1 : -1));
        if (_costly >= TooCostly)
        {
            Stop("drawing it takes too long");
        }
    }

    private void Judge()
    {
        _elseUsually += ((_lateElse ? 1f : 0f) - _elseUsually) * Learn;
        _blame = Mathf.Max(0f, _blame + (_lateAfter ? 1f : 0f) - (_lateElse ? 1f : 0f) - Allowed - Chance * _elseUsually);
        _struggle = Mathf.Max(0f, _struggle + (_lateElse ? 1f : -1f));
        if (!_weak && _struggle >= Struggling)
        {
            Forget();
            _weak = true;
        }
        else if (_blame >= TooLate)
        {
            if (_slow)
            {
                Stop("frames came late because of it");
                return;
            }
            Forget();
            _slow = true;
        }
    }

    private void Stop(string why)
    {
        Stopped = why;
        _stops++;
    }

    private void Forget() => _blame = _struggle = 0f;

    private float Normally(float shouldTake) =>
        shouldTake <= 0f ? Mathf.Max(_usual, FastEnough) : _weak ? Mathf.Max(_usual, shouldTake) : shouldTake;

    private void Count(float lastFrame)
    {
        _since++;
        _waited += lastFrame;
        if (_since > Seen)
        {
            // Follows how long a frame usually takes. Slowly, so a single long one hardly counts.
            _usual += Mathf.Clamp(lastFrame - _usual, -Learn * _usual, Learn * _usual);
        }
    }
}
