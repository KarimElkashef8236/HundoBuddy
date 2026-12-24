using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Nothing throws the Cyclops away any more.
///
/// Your friend's game says where a creature or a vehicle is, yours says where the ship is, and now and then those two
/// places overlap. The game then pushes both apart, without any limit to how fast. A reaper has thrown a ship 270 metres
/// like that, and cost it two thirds of its hull.
///
/// A collision can stop a ship of this weight or turn it aside, but it can't make it suddenly faster. So when the ship
/// gains more speed in one step of the physics than its engine and its fall could ever give it, the rest is taken away
/// again. Being rammed still moves it.
/// </summary>
internal static class ShipSteady
{
    /// <summary>
    /// Metres a second, and radians a second, that the ship may gain in one step of the physics. There are 50 a second,
    /// so this is one and a half times what falling gives it, and several times what the engine and the rudder do.
    /// </summary>
    internal const float MostGain = 0.3f, MostSpin = 0.03f;

    /// <summary>Called about once a second in a session.</summary>
    public static void Tick()
    {
        ShipKeeper.Tick();
        foreach (ShipKeeper.Ship ship in ShipKeeper.Ships)
        {
            if (ship.Root && !ship.Root.GetComponent<SteadyHull>())
            {
                ship.Root.gameObject.AddComponent<SteadyHull>();
            }
        }
    }

    public static void Reset()
    {
    }

    /// <summary>The ship was just given another speed on purpose.</summary>
    public static void Forget(GameObject ship)
    {
        if (ship.TryGetComponent(out SteadyHull hull))
        {
            hull.Forget();
        }
    }

    /// <summary>What of the new speed the ship keeps. Slower, or in another direction, is always fine.</summary>
    internal static Vector3 Keep(Vector3 was, Vector3 now, float most)
    {
        float fastest = was.magnitude + most, speed = now.magnitude;
        return speed > fastest ? now * (fastest / speed) : now;
    }
}

/// <summary>Sits on every Cyclops while you play together.</summary>
internal sealed class SteadyHull : MonoBehaviour
{
    private const float WorthALine = 3f; // Metres a second.
    private const float NextLine = 60f;

    private Rigidbody _body;
    private SubRoot _ship;
    private Vector3 _speed, _spin;
    private bool _known;
    private Collider _touched;
    private float _touchedAt = -100f, _lineAt;

    public void Forget() => _known = false;

    private void Awake()
    {
        _body = GetComponent<Rigidbody>();
        _ship = GetComponent<SubRoot>();
    }

    private void OnCollisionEnter(Collision hit)
    {
        _touched = hit.collider;
        _touchedAt = Time.unscaledTime;
    }

    // Before the scripts push the ship and the physics moves it. What it has gained since the last step came from there.
    private void FixedUpdate()
    {
        if (!_body || _body.isKinematic || !_ship || _ship.subDestroyed)
        {
            _known = false;
            return;
        }
        Vector3 speed = _body.velocity, spin = _body.angularVelocity;
        if (_known)
        {
            Vector3 kept = ShipSteady.Keep(_speed, speed, ShipSteady.MostGain), turn = ShipSteady.Keep(_spin, spin, ShipSteady.MostSpin);
            if (kept != speed)
            {
                Note(speed.magnitude - kept.magnitude);
                _body.velocity = speed = kept;
            }
            if (turn != spin)
            {
                _body.angularVelocity = spin = turn;
            }
        }
        _known = true;
        _speed = speed;
        _spin = spin;
    }

    private void Note(float taken)
    {
        float now = Time.unscaledTime;
        if (taken < WorthALine || now < _lineAt)
        {
            return;
        }
        _lineAt = now + NextLine;
        string by = now - _touchedAt < 1f && _touched
            ? (_touched.attachedRigidbody ? _touched.attachedRigidbody.name : _touched.name) : "something";
        Plugin.Log.LogInfo($"The Cyclops was about to be thrown away at {taken:0} m/s by {by}. It stays where it is.");
    }
}
