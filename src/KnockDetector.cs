using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Tells a rap of the knuckles from everything else a hand does: a short, quick movement that stops short.
///
/// Reaching for something and waving slow down gently, and a big swing travels too far. After a movement like that the
/// hand has to come to rest or turn back first, or its last bit would count as a short one. The place has to be measured
/// in your room, not in the world, or a moving ship would count. Pure sums, so it can be tested on its own.
/// </summary>
internal sealed class KnockDetector
{
    internal const float MinSpeed = 0.9f;        // Metres per second at its quickest.
    private const float MaxSpeed = 8f;           // Faster than an arm: the view was recentred.
    private const float Begin = 0.35f;           // From this speed on it is a movement.
    private const float StillQuick = 0.8f, Stopped = 0.35f; // Shares of the quickest speed.
    private const float StopWithin = 0.07f;      // Seconds from quick to stopped. Reaching takes 0.1 or more.
    private const float Shortest = 0.04f, Longest = 0.4f;
    private const float MeasureOver = 0.025f;
    private const float Forget = 0.1f;           // A longer gap than this starts over.
    private const int Memory = 16;

    private readonly Vector3[] _places = new Vector3[Memory];
    private readonly float[] _times = new float[Memory];
    private int _count, _last;
    private bool _moving, _spent;
    private Vector3 _from;
    private float _peakAt;

    /// <summary>The quickest speed of the last movement, in metres per second, and which way it went.</summary>
    public float Speed { get; private set; }
    public Vector3 Direction { get; private set; }

    /// <summary>Once per frame. True in the frame in which a rap ends.</summary>
    public bool Step(float now, Vector3 place)
    {
        if (_count > 0 && (now <= _times[_last] || now - _times[_last] > Forget))
        {
            Clear();
        }
        bool known = Velocity(now, place, out Vector3 velocity);
        _last = (_last + 1) % Memory;
        _times[_last] = now;
        _places[_last] = place;
        _count = Math.Min(_count + 1, Memory);
        if (!known)
        {
            return false;
        }

        float speed = velocity.magnitude;
        if (speed > MaxSpeed)
        {
            Clear();
            return false;
        }
        float along = Vector3.Dot(velocity, Direction);
        _spent &= speed >= Begin && along > 0f;
        if (!_moving)
        {
            if (speed >= Begin && !_spent)
            {
                _moving = true;
                _from = place;
                Quickest(now, velocity, speed);
            }
            return false;
        }
        if (speed > Speed && along > 0f)
        {
            Quickest(now, velocity, speed);
            return false;
        }
        if (along >= StillQuick * Speed)
        {
            _peakAt = now;
            return false;
        }
        if (along > Stopped * Speed)
        {
            _spent = now - _peakAt > StopWithin;
            _moving = !_spent;
            return false;
        }
        _moving = false;
        float length = Vector3.Dot(place - _from, Direction);
        return Speed >= MinSpeed && now - _peakAt <= StopWithin && length >= Shortest && length <= Longest;
    }

    public void Clear()
    {
        _count = 0;
        _moving = _spent = false;
    }

    private void Quickest(float now, Vector3 velocity, float speed)
    {
        Speed = speed;
        Direction = velocity / speed;
        _peakAt = now;
    }

    /// <summary>Over a few frames, because a single one is mostly the trembling of the tracking.</summary>
    private bool Velocity(float now, Vector3 place, out Vector3 velocity)
    {
        for (int back = 0; back < _count; back++)
        {
            int i = (_last - back + Memory) % Memory;
            if (now - _times[i] >= MeasureOver)
            {
                velocity = (place - _places[i]) / (now - _times[i]);
                return true;
            }
        }
        velocity = default;
        return false;
    }
}
