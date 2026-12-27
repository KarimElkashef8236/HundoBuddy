using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What you can hang on to. The number travels in messages, so only add at the end.</summary>
internal enum HangKind : byte
{
    Seamoth,
    Prawn,
    Hull,
    Reefback,
}

/// <summary>One thing somebody hangs on to: a vehicle, the hull of a ship or a reefback, and how it moves.</summary>
internal sealed class HangThing
{
    // Default, Vehicle and SubRigidbodyExclude: everything a hull or a vehicle is made of that a swimmer bumps into.
    internal const int Solid = (1 << 0) | (1 << 17) | (1 << 23);

    private readonly Transform _root;
    private readonly Vehicle _vehicle;
    private readonly SubRoot _ship;
    private readonly LiveMixin _life;

    public readonly HangKind Kind;
    public readonly Rigidbody Body;
    public readonly Guid Id; // Zero when Nitrox doesn't share it. Then the others aren't told.
    public readonly HangMotion Motion = new();

    private HangThing(HangKind kind, Rigidbody body, Vehicle vehicle, SubRoot ship, Guid id)
    {
        Kind = kind;
        Body = body;
        Id = id;
        _root = body.transform;
        _vehicle = vehicle;
        _ship = ship;
        body.TryGetComponent(out _life);
    }

    /// <summary>Null when this isn't something to hang on to.</summary>
    public static HangThing Of(Rigidbody body)
    {
        if (!body)
        {
            return null;
        }
        HangKind kind;
        SubRoot ship = null;
        if (body.TryGetComponent(out Vehicle vehicle))
        {
            if (vehicle is not (SeaMoth or Exosuit))
            {
                return null;
            }
            kind = vehicle is SeaMoth ? HangKind.Seamoth : HangKind.Prawn;
        }
        else if (body.TryGetComponent(out ship))
        {
            if (!ShipHome.IsLivingShip(ship))
            {
                return null;
            }
            kind = HangKind.Hull;
        }
        else if (body.TryGetComponent(out Reefback _))
        {
            kind = HangKind.Reefback;
        }
        else
        {
            return null;
        }
        NitroxBridge.TryGetId(body.gameObject, out Guid id);
        return new HangThing(kind, body, vehicle, ship, id);
    }

    /// <summary>Whether it is still in the water and in one piece.</summary>
    public bool IsThere => _root && _root.gameObject.activeInHierarchy && !(_vehicle && _vehicle.docked) && !(_ship && _ship.subDestroyed)
        && (!_life || _life.IsAlive());

    /// <summary>Whether a friend drives this vehicle or is aboard this ship. Always true for a creature.</summary>
    public bool HasFriend(HangCrew crew) =>
        Kind == HangKind.Reefback || (Kind == HangKind.Hull ? crew.Ships.Contains(_ship) : crew.Vehicles.Contains(_vehicle));

    /// <summary>Whether you are the one who steers it.</summary>
    public bool IsMine(Player player) =>
        player && (_vehicle ? player.GetVehicle() == _vehicle : _ship && HelmControls.Steering() == _ship);

    /// <summary>Null for a ship or a creature.</summary>
    public Vehicle Vehicle => _vehicle;

    public SubRoot Ship => _ship;

    public Vector3 Position => _root.position;

    /// <summary>Its axes. A Prawn Suit counts as upright, because you ride on it and don't lean with it.</summary>
    public Quaternion Rotation => Kind == HangKind.Prawn ? PrawnSeats.Level(_root.rotation) : _root.rotation;

    /// <summary>A place in its axes, in the world. In metres, whatever size a creature has grown to.</summary>
    public Vector3 ToWorld(Vector3 place) => Position + Rotation * place;

    public Vector3 FromWorld(Vector3 place) => Quaternion.Inverse(Rotation) * (place - Position);

    /// <summary>
    /// How far it still has to move before it is drawn. While the scripts of a frame run, your hands are already where you
    /// will see them, but the ship may still be where it was a frame ago: 12 cm at full speed. Zero when it has moved.
    /// </summary>
    public Vector3 StillToGo => Motion.Sure ? Motion.At(Vector3.zero, Time.time) - Position : Vector3.zero;

    /// <summary>Called once per frame, when everything is where it will be drawn.</summary>
    public void Look() => Motion.See(Position, Rotation, Time.time);
}

/// <summary>Which vehicles and ships your friends are in. Asking Nitrox is slow, so that is done now and then.</summary>
internal sealed class HangCrew
{
    private readonly List<ushort> _ids = new();

    public readonly List<Vehicle> Vehicles = new();
    public readonly List<SubRoot> Ships = new();

    public void Ask()
    {
        Vehicles.Clear();
        Ships.Clear();
        NitroxBridge.RemotePlayerIds(_ids);
        foreach (ushort id in _ids)
        {
            object remote = NitroxBridge.FindRemote(id);
            Vehicle vehicle = NitroxBridge.Vehicles.Of(remote);
            SubRoot ship = NitroxBridge.SubRootOf(remote);
            if (vehicle)
            {
                Vehicles.Add(vehicle);
            }
            else if (ship && ship.isCyclops)
            {
                Ships.Add(ship);
            }
        }
    }
}

/// <summary>
/// Lets a swimmer through the parts of a thing they hang on to.
///
/// You hang closer to a hull than the game lets a swimmer come, and its boxes don't fit its looks. Bumping into it at
/// every step would push you off and count as being held up. So for you, and only close by, it isn't solid while you hold
/// on. Afterwards each part is solid again as soon as you are clear of it, or it would throw you out.
/// </summary>
internal sealed class LetThrough
{
    private const float Around = 3f;

    private static readonly Collider[] Found = new Collider[64];

    private readonly List<Collider> _open = new();
    private Collider _mine, _other;

    public bool Any => _open.Count > 0;

    /// <param name="mine">The swimmer.</param>
    /// <param name="other">The one the same player walks with.</param>
    public void Open(Collider mine, Collider other, Rigidbody thing, Vector3 at)
    {
        if (!ReferenceEquals(mine, _mine))
        {
            Close(now: true);
            _mine = mine;
            _other = other;
        }
        if (!_mine)
        {
            return;
        }
        foreach (Collider part in _open)
        {
            Renew(part);
        }
        int count = Physics.OverlapSphereNonAlloc(at, Around, Found, HangThing.Solid, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider part = Found[i];
            if (part.attachedRigidbody == thing && !_open.Contains(part))
            {
                _open.Add(part);
                Ignore(part, true);
            }
        }
    }

    /// <param name="now">Also the parts you are still in. For when you aren't swimming any more.</param>
    public void Close(bool now)
    {
        for (int i = _open.Count - 1; i >= 0; i--)
        {
            Collider part = _open[i];
            if (part && _mine && !now && Overlap(part))
            {
                Renew(part);
                continue;
            }
            _open.RemoveAt(i);
            if (part && _mine)
            {
                Ignore(part, false);
            }
        }
    }

    // Unity forgets it when a collider is turned off, and the game does that to the swimmer's own whenever you take out a
    // Seaglide or your head comes out of the water.
    private void Renew(Collider part)
    {
        if (part)
        {
            Ignore(part, true);
        }
    }

    private bool Overlap(Collider part)
    {
        Transform mine = _mine.transform, its = part.transform;
        return part.enabled && part.gameObject.activeInHierarchy
            && Physics.ComputePenetration(_mine, mine.position, mine.rotation, part, its.position, its.rotation, out _, out _);
    }

    private void Ignore(Collider part, bool ignore)
    {
        Physics.IgnoreCollision(_mine, part, ignore);
        if (_other)
        {
            Physics.IgnoreCollision(_other, part, ignore);
        }
    }
}
