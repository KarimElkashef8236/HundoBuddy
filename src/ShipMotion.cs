using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Notices from where the ship is on this screen when it sets off, stops hard or scrapes along something.
///
/// The ship's own speed can't be used: in a passenger's game it is always zero, because Nitrox only puts the ship where
/// it belongs. So the speed is worked out from its place, ten times a second. What the ship can do by itself is never
/// taken for a bump: it brakes with at most 5.5 m/s in a second, and with 11 in full reverse. Neither are the jumps you
/// see when the connection hangs for a moment or a parked ship is put back in place.
/// </summary>
internal sealed class ShipMotion
{
    public enum Touch { None, SetOff, Stop, Scrape }

    private const float Step = 0.1f, Hitch = 0.3f, TooFast = 25f;
    private const float Still = 0.25f, Moving = 0.9f, StillFor = 5f, SlowFor = 6f;
    private const float HardStop = 3f, HardSide = 1.2f, WhileMoving = 1.5f;
    private const float Cooldown = 2f;

    private readonly Vector3[] _speeds = new Vector3[4]; // In the ship's axes, the newest first.
    private int _known;
    private bool _placed;
    private float _at, _still, _slow, _quietUntil = float.NegativeInfinity;
    private Vector3 _place;

    /// <summary>In metres a second.</summary>
    public float Speed => Velocity.magnitude;

    /// <summary>The same, in the ship's axes: right, up and forward as they were given to Tick.</summary>
    public Vector3 Velocity => _known > 0 ? _speeds[0] : Vector3.zero;

    /// <summary>How hard the last stop or scrape was. 1 is the least that counts.</summary>
    public float Strength { get; private set; }

    public void Clear()
    {
        _known = 0;
        _placed = false;
        _still = 0f;
        _slow = 0f;
    }

    /// <summary>Called every frame with the ship's place and its axes in the world.</summary>
    public Touch Tick(float time, Vector3 place, Vector3 right, Vector3 up, Vector3 forward)
    {
        float passed = time - _at;
        if (_placed && passed < Step)
        {
            return Touch.None;
        }
        Vector3 moved = place - _place;
        bool usable = _placed && passed < Hitch && moved.sqrMagnitude < TooFast * TooFast * passed * passed;
        _placed = true;
        _at = time;
        _place = place;
        if (!usable)
        {
            _known = 0;
            return Touch.None;
        }
        Vector3 speed = moved / passed;
        for (int i = _speeds.Length - 1; i > 0; i--)
        {
            _speeds[i] = _speeds[i - 1];
        }
        _speeds[0] = new Vector3(Vector3.Dot(speed, right), Vector3.Dot(speed, up), Vector3.Dot(speed, forward));
        _known = Mathf.Min(_known + 1, _speeds.Length);

        bool setOff = SetsOff(passed);
        if (time < _quietUntil)
        {
            return Touch.None;
        }
        Touch touch = setOff ? Touch.SetOff : _known == _speeds.Length ? Bump() : Touch.None;
        if (touch != Touch.None)
        {
            _quietUntil = time + Cooldown;
        }
        return touch;
    }

    private bool SetsOff(float passed)
    {
        float speed = Speed;
        if (speed < Still)
        {
            _still += passed;
            _slow = 0f;
            return false;
        }
        _slow += passed;
        bool sustained = _known > 1 && _speeds[1].magnitude > Still;
        if (speed > Moving && sustained)
        {
            bool rested = _still >= StillFor;
            _still = 0f;
            return rested;
        }
        if (_slow > SlowFor)
        {
            _still = 0f; // It has been drifting for a while. That isn't standing still.
        }
        return false;
    }

    private Touch Bump()
    {
        float stop = Mathf.Max(Lost(_speeds[0].z, _speeds[2].z, _speeds[3].z), Lost(_speeds[0].y, _speeds[2].y, _speeds[3].y)) / HardStop;
        if (stop >= 1f)
        {
            Strength = stop;
            return Touch.Stop;
        }
        // Pushed aside, and still going that way a moment later. The push can begin in the middle of a step, so the
        // earlier of the two only has to show half of it.
        float before = (_speeds[2].x + _speeds[3].x) / 2f, now = _speeds[0].x - before, first = _speeds[1].x - before;
        bool evenBefore = Mathf.Abs(_speeds[2].x - _speeds[3].x) < HardSide / 2f;
        if (Mathf.Abs(now) >= HardSide && first * Mathf.Sign(now) >= HardSide / 2f && evenBefore && _speeds[2].magnitude > WhileMoving)
        {
            Strength = Mathf.Abs(now) / HardSide;
            return Touch.Scrape;
        }
        return Touch.None;
    }

    /// <summary>How much speed along one axis is gone. Only what the ship really had: twice in a row, the same way.</summary>
    private static float Lost(float now, float before, float earlier)
    {
        if (before * earlier <= 0f)
        {
            return 0f;
        }
        float had = Mathf.Min(Mathf.Abs(before), Mathf.Abs(earlier));
        return had - Mathf.Max(now * Mathf.Sign(before), 0f);
    }
}

/// <summary>
/// A hum that fades: full for 4 seconds, gone after 12, and only back once you have been away from it for a minute.
/// Nobody wants a controller that hums all evening, and it would drain the battery.
/// </summary>
internal sealed class FadingHum
{
    private const float Full = 4f, Gone = 12f, BackAfter = 60f;

    private float _felt, _away = BackAfter;

    /// <summary>How strong it is now, 0 to 1.</summary>
    public float Tick(bool here, float seconds)
    {
        if (!here)
        {
            _away += seconds;
            return 0f;
        }
        if (_away >= BackAfter)
        {
            _felt = 0f;
        }
        _away = 0f;
        _felt += seconds;
        return Mathf.Clamp01((Gone - _felt) / (Gone - Full));
    }
}
