using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Makes a cuddlefish swim to a place you want it at: in front of you when you call it, or to the fish in your hand.
///
/// A creature decides several times a second what to do next, and one that follows you is content with being five
/// metres away. So while it is on its way its own ideas are switched off, in the way the game does it inside a tank,
/// and it gets told where to swim. That goes through the game's own swimming, which Nitrox shares. When nobody asks for
/// it any more, it gets its own mind back.
///
/// The game stops steering a creature a whole metre before the place it swims to. From there it only drifts, which is
/// too far off for a hand or a mouth. So that distance is a small one for as long as the fish is on its way.
/// </summary>
internal static class PetSteer
{
    private const float AgainEvery = 0.35f, GivesUpAfter = 1f, There = 0.35f;

    private static CuteFish _fish;
    private static SwimBehaviour _swim;
    private static SplineFollowing _path;
    private static float _stopsAt;
    private static float _askedAt, _next;

    /// <summary>Call this for as long as the fish should go there. Only one fish at a time.</summary>
    /// <param name="look">Which way it should face when it is there.</param>
    /// <param name="near">How near is near enough, in metres.</param>
    public static void To(CuteFish fish, Vector3 place, Vector3 look, float speed, float near = There)
    {
        float now = Time.unscaledTime;
        if (!ReferenceEquals(fish, _fish))
        {
            Leave();
            if (!fish.TryGetComponent(out _swim))
            {
                return;
            }
            _fish = fish;
            _next = 0f;
            fish.enabled = false;
            if (fish.TryGetComponent(out _path))
            {
                _stopsAt = _path.targetRange;
            }
        }
        _askedAt = now;
        if (now < _next)
        {
            return;
        }
        _next = now + AgainEvery;
        if (_path)
        {
            _path.targetRange = Mathf.Min(near, _stopsAt);
        }
        Vector3 way = place - fish.transform.position;
        if (way.sqrMagnitude > near * near)
        {
            _swim.SwimTo(place, way.sqrMagnitude > 4f ? way.normalized : look, Speed(way.magnitude, speed));
        }
        else
        {
            _swim.Idle();
        }
    }

    /// <summary>It slows down in time, or it would swim into you.</summary>
    internal static float Speed(float distance, float most) => Mathf.Clamp(distance * 1.4f, 0.6f, most);

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (_fish is object && (!_fish || Time.unscaledTime - _askedAt > GivesUpAfter))
        {
            Leave();
        }
    }

    /// <summary>It gets its own mind back.</summary>
    public static void Leave()
    {
        CuteFish fish = _fish;
        _fish = null;
        if (_path)
        {
            _path.targetRange = _stopsAt;
        }
        _path = null;
        if (fish && fish.liveMixin && fish.liveMixin.IsAlive() && !fish.waterParkCreature.IsInsideWaterPark())
        {
            fish.enabled = true;
        }
    }

    /// <summary>The ship takes over: see PetEscort.</summary>
    public static void LeaveIf(CuteFish fish)
    {
        if (ReferenceEquals(fish, _fish))
        {
            Leave();
        }
    }
}
