using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Keeps a vehicle on the hull and the ship from pushing and hurting each other.
///
/// Damage from bumping into things counts how fast each one goes by itself, not how fast they come together, so a
/// touch at the same speed would be a crash for both. And a vehicle that the clamps move would shove the ship aside.
/// </summary>
internal sealed class HullPeace
{
    private const float WellAway = 4f; // Metres. The longest vehicle reaches 2.5 m from its middle.

    private readonly Vehicle _vehicle;
    private readonly SubRoot _ship;
    private readonly DealDamageOnImpact _vehicleBumps, _shipBumps;
    private readonly List<Collider> _vehicleParts = new(), _shipParts = new();
    private bool _sparesMe;

    public HullPeace(Vehicle vehicle, SubRoot ship)
    {
        _vehicle = vehicle;
        _ship = ship;
        _vehicleBumps = vehicle.GetComponent<DealDamageOnImpact>();
        _shipBumps = ship.GetComponent<DealDamageOnImpact>();
        Solid(vehicle.gameObject, _vehicleParts);
        Solid(ship.gameObject, _shipParts);
        foreach (Collider part in _shipParts)
        {
            Pass(part, true);
        }
        Renew();
    }

    /// <summary>When neither may hurt the other any more. See HullParking.</summary>
    public float EndsAt { get; set; }

    /// <summary>All parts of a thing that others can bump into.</summary>
    internal static void Solid(GameObject thing, List<Collider> into)
    {
        thing.GetComponentsInChildren(into);
        into.RemoveAll(part => part.isTrigger || !part.enabled);
    }

    /// <summary>A launch from the bay ends its own peace, and would end this one with it.</summary>
    public void Renew()
    {
        if (_vehicleBumps && _ship)
        {
            _vehicleBumps.AddException(_ship.gameObject);
        }
        if (_shipBumps && _vehicle)
        {
            _shipBumps.AddException(_vehicle.gameObject);
        }
    }

    /// <summary>You have just got out next to it, and it is about to move. It must not push you through the water.</summary>
    public void SpareMe()
    {
        _sparesMe = true;
        PassMe(true);
    }

    /// <summary>Solid for you again, once you aren't in it any more.</summary>
    public void Look()
    {
        if (_sparesMe && _vehicle && Player.main
            && (_vehicle.transform.position - Player.main.transform.position).sqrMagnitude > WellAway * WellAway)
        {
            PassMe(false);
        }
    }

    /// <summary>It is well away from the hull, so it can't go through it from now on.</summary>
    public void TouchAgain()
    {
        foreach (Collider part in _shipParts)
        {
            Pass(part, false);
        }
        _shipParts.Clear();
        if (_sparesMe)
        {
            PassMe(false);
        }
    }

    public void End()
    {
        TouchAgain();
        if (_vehicleBumps && _ship)
        {
            _vehicleBumps.RemoveException(_ship.gameObject);
        }
        if (_shipBumps && _vehicle)
        {
            _shipBumps.RemoveException(_vehicle.gameObject);
        }
    }

    private void PassMe(bool pass)
    {
        _sparesMe = pass;
        foreach (Collider part in _vehicleParts)
        {
            if (part && Player.main)
            {
                Player.main.playerController.IgnoreCollisions(part, pass); // For swimming and for walking.
            }
        }
    }

    private void Pass(Collider other, bool pass)
    {
        if (!other)
        {
            return;
        }
        foreach (Collider part in _vehicleParts)
        {
            if (part)
            {
                Physics.IgnoreCollision(part, other, pass);
            }
        }
    }
}
