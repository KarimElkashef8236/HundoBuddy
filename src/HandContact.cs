using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Decides when one of your hands and one of a friend's really meet: they come together quickly, then have to part
/// before it counts again. Hands that drift together, rest on each other or work side by side don't count.
///
/// Each player sees the other's hand a moment late (see HandTrail), so the two games notice at different times, or only
/// one does. The first to notice tells the other. That one waits for its own picture of the hand to arrive, or a short
/// time, and doesn't count the same meeting twice.
///
/// Pure code with no Unity calls, so it can be tested on its own.
/// </summary>
internal sealed class HandContact
{
    public enum Result
    {
        None,
        /// <summary>This game noticed it: feel it, and tell the other player.</summary>
        Met,
        /// <summary>The other player's game noticed it: feel it.</summary>
        Told,
    }

    public const float Touching = 0.18f;  // Metres between the middles of the palms.
    public const float Apart = 0.32f;
    public const float MinSpeed = 0.5f;   // Metres per second towards each other.
    public const float Quiet = 1f;        // Seconds after a meeting in which nothing counts.
    public const float ToldDelay = 0.12f; // About how far the drawn hand trails behind the message.

    private const float MaxSpeed = 15f;       // Faster than an arm: the hand was moved, not swung.
    private const float SpeedTime = 0.05f;
    private const float Forget = 0.25f;       // A longer gap than this starts over.
    private const float ToldWithin = 1f;      // Someone else's hands meeting, or a stale message.

    private bool _tracking, _armed, _told;
    private float _at, _distance, _speed, _toldAt;
    private float _countedAt = float.NegativeInfinity;

    /// <summary>What kind of meeting the other player's game told us about.</summary>
    public bool ToldFist { get; private set; }

    /// <summary>Once per frame while both hands are being followed.</summary>
    public Result Step(float now, float distance)
    {
        float dt = now - _at;
        if (!_tracking || dt > Forget)
        {
            _tracking = true;
            _armed = false; // Hands that show up already touching haven't met.
            _told = false;
            _speed = 0f;
        }
        else if (dt > 0f)
        {
            float speed = (_distance - distance) / dt;
            if (Math.Abs(speed) > MaxSpeed)
            {
                _armed = false;
                _speed = 0f;
            }
            else
            {
                _speed += (speed - _speed) * (1f - (float)Math.Exp(-dt / SpeedTime));
            }
        }
        _at = now;
        _distance = distance;

        if (distance > Apart)
        {
            _armed = true;
        }
        bool touching = distance < Touching;
        bool met = touching && _armed && _speed > MinSpeed;
        if (touching)
        {
            _armed = false;
        }
        if (_told)
        {
            if (!touching && now < _toldAt)
            {
                return Result.None;
            }
            return Count(now, Result.Told);
        }
        return met && now - _countedAt > Quiet ? Count(now, Result.Met) : Result.None;
    }

    /// <summary>The other player's game says these two hands met.</summary>
    public void Tell(float now, bool fist)
    {
        if (_tracking && now - _at <= Forget && _distance < ToldWithin && now - _countedAt > Quiet && !_told)
        {
            _told = true;
            _toldAt = now + ToldDelay;
            ToldFist = fist;
        }
    }

    private Result Count(float now, Result result)
    {
        _told = false;
        _armed = false;
        _countedAt = now;
        return result;
    }
}

/// <summary>
/// The path one of your palms took in the last moments.
///
/// A friend's hand is drawn about 0.2 s late: the time it takes to get here, plus the smoothing. When you both swing,
/// your hand is already on its way back by the time theirs is drawn where the two met, so on your screen they never
/// touch. Measured against the path instead, theirs arrives where yours just was.
/// </summary>
internal sealed class HandTrail
{
    public const float Length = 0.3f; // Seconds.
    private const float Forget = 0.25f;

    private readonly Vector3[] _places = new Vector3[64];
    private readonly float[] _times = new float[64];
    private int _next, _count;

    public void Add(float now, Vector3 place)
    {
        if (_count > 0 && now - _times[(_next + _places.Length - 1) % _places.Length] > Forget)
        {
            _count = 0;
        }
        _places[_next] = place;
        _times[_next] = now;
        _next = (_next + 1) % _places.Length;
        _count = Math.Min(_count + 1, _places.Length);
    }

    /// <summary>How close the path comes to a point.</summary>
    public float Distance(float now, Vector3 point)
    {
        float nearest = float.MaxValue;
        for (int i = 1; i <= _count; i++)
        {
            int at = (_next + _places.Length - i) % _places.Length;
            if (now - _times[at] > Length)
            {
                break;
            }
            nearest = Math.Min(nearest, (_places[at] - point).sqrMagnitude);
        }
        return (float)Math.Sqrt(nearest);
    }
}
