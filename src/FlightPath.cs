using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The way of a thrown thing, in steps that are always the same length. So two games that start from the same numbers get the
/// same path, however fast each of them draws. It bounces off walls, loses speed in water and comes to rest on a floor.
///
/// All places are in the axes of whatever it flies in: the ship, or the world. Pure code; the walls are asked for from
/// outside, so it can be tested on its own.
/// </summary>
internal sealed class FlightPath
{
    /// <summary>Looks for the first wall between two places. The normal points away from the wall.</summary>
    internal delegate bool WallBetween(Vector3 from, Vector3 to, out Vector3 at, out Vector3 normal);

    internal const float Step = 1f / 60f; // Seconds.
    private const int MostSteps = 360;    // Then it lies where it is.

    private const float Bounce = 0.35f, Slide = 0.7f; // What is left of its speed after a wall: away from it and along it.
    private const float Off = 0.003f;                 // Metres that it is taken off a wall, or the next step starts inside.
    private const float Still = 0.4f, Upright = 0.6f; // Slower than this on a floor that is flatter than this, it lies.

    private readonly List<Vector3> _places = new(MostSteps + 1);
    private WallBetween _wall;
    private float _surface;
    private bool _sticks;

    /// <summary>It has come to its end: on a floor, or in the water at a wall.</summary>
    public bool Rests { get; private set; }

    /// <summary>Seconds from the throw to the first wall. Infinite while it has met none.</summary>
    public float HitAt { get; private set; }

    /// <summary>Metres per second that it started with.</summary>
    public Vector3 Begins { get; private set; }

    /// <summary>Metres per second at the end of what is known of the path.</summary>
    public Vector3 Speed { get; private set; }

    /// <summary>Seconds that are known so far.</summary>
    public float Length => (_places.Count - 1) * Step;

    public Vector3 End => _places[_places.Count - 1];

    /// <param name="surface">Below this height there is water. Minus infinity inside a ship.</param>
    /// <param name="wall">What it can hit. Null for nothing.</param>
    public void Begin(Vector3 place, Vector3 speed, float surface, WallBetween wall)
    {
        _places.Clear();
        _places.Add(place);
        _surface = surface;
        _wall = wall;
        _sticks = place.y < surface;
        Speed = Begins = speed;
        Rests = false;
        HitAt = float.PositiveInfinity;
    }

    /// <summary>It lies at this place from now on.</summary>
    public void Lie(Vector3 place)
    {
        _places.Clear();
        _places.Add(place);
        Speed = Vector3.zero;
        Rests = true;
    }

    /// <summary>Works out the path up to this many seconds after the throw.</summary>
    public void Know(float time)
    {
        while (!Rests && Length < time)
        {
            Go();
        }
    }

    /// <summary>Where it is this long after the throw.</summary>
    public Vector3 At(float time)
    {
        float step = Mathf.Clamp(time / Step, 0f, _places.Count - 1);
        int before = (int)step;
        return before + 1 < _places.Count ? Vector3.LerpUnclamped(_places[before], _places[before + 1], step - before) : _places[before];
    }

    /// <summary>How near the path came to a place between two moments.</summary>
    public float FromPath(Vector3 place, float since, float until)
    {
        float nearest = float.MaxValue;
        Vector3 from = At(since);
        for (int step = Mathf.Max(0, (int)(since / Step)) + 1; step * Step < until && step < _places.Count; step++)
        {
            nearest = Mathf.Min(nearest, ThrowRules.FromWay(place, from, _places[step]));
            from = _places[step];
        }
        return Mathf.Min(nearest, ThrowRules.FromWay(place, from, At(until)));
    }

    private void Go()
    {
        Vector3 from = End, speed = Speed, to;
        bool wet = from.y < _surface;
        if (wet)
        {
            float left = Mathf.Exp(-ThrowRules.Drag * Step);
            to = from + speed * ((1f - left) / ThrowRules.Drag);
            speed *= left;
        }
        else
        {
            to = from + speed * Step;
            to.y -= ThrowRules.Fall * Step * Step * 0.5f;
            speed.y -= ThrowRules.Fall * Step;
        }
        _sticks |= wet;
        if (_wall != null && _wall(from, to, out Vector3 at, out Vector3 normal))
        {
            HitAt = Mathf.Min(HitAt, Length);
            to = at + normal * Off;
            float into = Vector3.Dot(speed, normal);
            Vector3 along = speed - normal * into;
            speed = along * Slide - normal * (Mathf.Min(into, 0f) * Bounce);
            Rests = _sticks || (normal.y >= Upright && speed.sqrMagnitude < Still * Still);
        }
        _places.Add(to);
        Speed = Rests ? Vector3.zero : speed;
        Rests |= _places.Count > MostSteps;
    }
}
