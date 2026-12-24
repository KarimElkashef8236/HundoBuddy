using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A door of the Cyclops by its handle, or a built-in locker by its door: take hold, pull or push a little, and it
/// swings by itself.
///
/// That is the door's own click. So a locked one still refuses (see RefusedPress), Nitrox shares the doors, and
/// ShipDoors the lockers. The door can't be dragged along with your hand: the game turns it, and Nitrox only knows open
/// and closed. A locker shows what is in it at once, and closes when you put that away, as always.
///
/// A door that swings towards you needs more room than your arm is long. The game stops it at your body, and lets it go
/// on by itself as soon as you step back, but says nothing. So this says it. Swinging it through you is no way out: it
/// is solid, and would push you.
///
/// What you can take hold of moves with the door, so its place is asked for anew each time.
/// </summary>
internal sealed class DoorSpot : HandSpot
{
    /// <summary>A handle, or a whole locker door: the box around its model.</summary>
    private readonly struct Handle
    {
        public readonly Transform Place;
        private readonly Vector3 _middle, _half;

        public Handle(MeshFilter model)
        {
            Place = model.transform;
            Bounds bounds = model.sharedMesh.bounds;
            _middle = bounds.center;
            _half = bounds.extents;
        }

        public float Distance(Vector3 palmInWorld)
        {
            Vector3 beyond = HandReach.Beyond(Place.InverseTransformPoint(palmInWorld) - _middle, _half);
            return Vector3.Scale(beyond, Place.lossyScale).magnitude;
        }
    }

    // Metres. Handles are bars of 57 cm. A locker's door is large, and people knock on it, so there you have to touch it.
    private const float HandleReach = 0.15f, LockerReach = 0.1f;
    private const float Pull = 0.12f, WalkedOff = 0.3f;
    private const float Size = 1.5f; // No part of any door is further than this from its hinge.

    private static readonly DoorSwing Swing = new();
    private static AccessTools.FieldRef<Openable, bool> _moving, _blocked;
    private static Openable _pulledDoor; // The one that Swing is about.

    private readonly HandTarget _door;
    private readonly Transform _ship;
    private readonly ConfigEntry<bool> _on;
    private readonly List<Handle> _handles;
    private readonly Vector3 _hinge;
    private readonly float _reach;
    private Vector3 _from;
    private bool _wasOpen;

    private DoorSpot(HandTarget door, List<Handle> handles, float reach, Transform ship, ConfigEntry<bool> on) : base(door)
    {
        _door = door;
        _handles = handles;
        _reach = reach;
        _ship = ship;
        _on = on;
        _hinge = ship.InverseTransformPoint(door.transform.position);
    }

    public static void Register()
    {
        try
        {
            _moving = AccessTools.FieldRefAccess<Openable, bool>("animating");
            _blocked = AccessTools.FieldRefAccess<Openable, bool>("blocked");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"A door of the Cyclops that has no room to swing won't say so in this version of the game: {e.Message}");
        }
    }

    public static void Add(SubRoot ship, List<HandSpot> spots, ConfigEntry<bool> on)
    {
        foreach (Openable door in ship.GetComponentsInChildren<Openable>(true))
        {
            var handles = new List<Handle>();
            foreach (MeshFilter model in door.GetComponentsInChildren<MeshFilter>(true))
            {
                if (IsHandle(model.name) && model.sharedMesh)
                {
                    handles.Add(new Handle(model));
                }
            }
            if (handles.Count > 0) // The door to the bridge has none. The laser opens it.
            {
                spots.Add(new DoorSpot(door, handles, HandleReach, ship.transform, on));
            }
        }
        foreach (CyclopsLocker locker in ship.GetComponentsInChildren<CyclopsLocker>(true))
        {
            MeshFilter model = locker.rotateTarget ? locker.rotateTarget.GetComponentInChildren<MeshFilter>(true) : null;
            if (model && model.sharedMesh && locker.TryGetComponent(out StorageContainer storage))
            {
                spots.Add(new DoorSpot(storage, new List<Handle> { new(model) }, LockerReach, ship.transform, on));
            }
        }
    }

    /// <summary>The doors have bars, and the hatch above the docking bay has a wheel on both sides.</summary>
    internal static bool IsHandle(string name) => name.Contains("doorhandle") || name.Contains("steering_wheel");

    // Walking through the ship would tick all the time.
    public override bool Ticks => false;

    public override float Distance(Vector3 palm)
    {
        if ((palm - _hinge).sqrMagnitude > Size * Size)
        {
            return float.MaxValue;
        }
        Vector3 inWorld = _ship.TransformPoint(palm);
        float nearest = float.MaxValue;
        foreach (Handle handle in _handles)
        {
            if (handle.Place)
            {
                nearest = Mathf.Min(nearest, HandReach.Within(handle.Distance(inWorld), _reach));
            }
        }
        return nearest;
    }

    public override bool Ready(int hand) => _on.Value && _door.isActiveAndEnabled;

    private bool IsOpen => _door is Openable door && door.isOpen;

    public override bool Take(int hand, Vector3 palm)
    {
        _from = Here(_ship);
        _wasOpen = IsOpen;
        return true;
    }

    public override bool Hold(int hand, Vector3 palm, Vector3 pulled)
    {
        // The grips are also for running, and an arm that swings while you run past isn't pulling at anything. And when
        // your friend was faster from the other side, your pull would only shut the door again.
        if (HandReach.AlongFloor(Here(_ship), _from) > WalkedOff || IsOpen != _wasOpen)
        {
            return false;
        }
        if (pulled.magnitude < Pull)
        {
            return true;
        }
        ((IHandTarget)_door).OnHandClick(Player.main.guiHand);
        _pulledDoor = _door as Openable;
        Swing.Pulled(Time.unscaledTime);
        return false;
    }

    /// <summary>Every frame, also when you have let go of the door.</summary>
    public static void Tick(float now)
    {
        if (_pulledDoor && _moving != null && _blocked != null && Swing.IsStuck(_moving(_pulledDoor), _blocked(_pulledDoor), now))
        {
            // It may also be your friend who is in the way.
            GameMessages.Show("The door needs more room to swing. Step back a little and it goes on by itself.");
            RefusedPress.Buzz();
        }
    }

    public static void Reset() => _pulledDoor = null;

    public override void LetGo(int hand, Vector3 palm, bool opened)
    {
    }
}

/// <summary>Whether a door that you pulled stopped because somebody is in its way. It says so once for each pull.</summary>
internal sealed class DoorSwing
{
    private const float Patience = 0.3f; // Seconds. Whoever steps back while pulling only holds it up for a moment.

    private bool _watching;
    private float _movedAt;

    public void Pulled(float now)
    {
        _watching = true;
        _movedAt = now;
    }

    /// <summary>Once per frame. True when it is time to say it.</summary>
    /// <param name="moving">It isn't where it is going yet. A locked door never moves.</param>
    public bool IsStuck(bool moving, bool blocked, float now)
    {
        if (!blocked)
        {
            _movedAt = now;
        }
        bool stuck = _watching && moving && now - _movedAt >= Patience;
        _watching &= moving && !stuck;
        return stuck;
    }
}
