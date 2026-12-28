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
/// The hatch in the floor over the docking bay has a wheel instead of a bar, too low for a hand that hangs down. So the
/// air above it counts, as at the dive hatch (see ShipSpot). People walk across it all the time, and nobody should fall
/// through because an arm swung. So it only opens when you stand and lift it, and not while a vehicle hangs below.
///
/// What you can take hold of moves with the door, so its place is asked for anew each time.
/// </summary>
internal sealed class DoorSpot : ShipSpot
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

        public Vector3 Middle => Place.TransformPoint(_middle);

        public float Distance(Vector3 palmInWorld)
        {
            Vector3 beyond = HandReach.Beyond(Place.InverseTransformPoint(palmInWorld) - _middle, _half);
            return Vector3.Scale(beyond, Place.lossyScale).magnitude;
        }
    }

    private const string Bar = "doorhandle", Wheel = "steering_wheel";

    // Metres. Handles are bars of 57 cm. A locker's door is large, and people knock on it, so there you have to touch it.
    private static float _bar = 0.22f, _locker = 0.1f;
    private static float _besideWheel = 0.35f, _wheelsOwn = 0.15f, _wheelsMost = 1.6f; // Beside the rim, and over the wheel.
    private const float Pull = 0.12f, Lift = 0.2f, WalkedOff = 0.3f;
    private const float Size = 1.5f, OverHatch = 2.4f; // Nothing of a door is further than this from its hinge.

    private static readonly DoorSwing Swing = new();
    private static AccessTools.FieldRef<Openable, bool> _moving, _blocked;
    private static Openable _pulledDoor; // The one that Swing is about.

    private readonly HandTarget _door;
    private readonly Transform _ship;
    private readonly ConfigEntry<bool> _on;
    private readonly List<Handle> _handles;
    private readonly Vector3 _hinge;
    private readonly bool _isLocker;
    private readonly VehicleDockingBay _bay; // Below a hatch in the floor. Null for everything else.
    private Vector3 _from;
    private bool _wasOpen;

    private DoorSpot(HandTarget door, List<Handle> handles, bool isLocker, VehicleDockingBay bay, Transform ship, ConfigEntry<bool> on)
        : base(door)
    {
        _door = door;
        _handles = handles;
        _isLocker = isLocker;
        _bay = bay;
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

    public static void Add(SubRoot ship, List<ShipSpot> spots, ConfigEntry<bool> on)
    {
        VehicleDockingBay bay = ship.GetComponentInChildren<VehicleDockingBay>(true);
        foreach (Openable door in ship.GetComponentsInChildren<Openable>(true))
        {
            var handles = new List<Handle>();
            bool wheel = false;
            foreach (MeshFilter model in door.GetComponentsInChildren<MeshFilter>(true))
            {
                if (IsHandle(model.name) && model.sharedMesh)
                {
                    handles.Add(new Handle(model));
                    wheel |= model.name.Contains(Wheel);
                }
            }
            if (handles.Count > 0) // The door to the bridge has none. The laser opens it.
            {
                spots.Add(new DoorSpot(door, handles, false, wheel ? bay : null, ship.transform, on));
            }
        }
        foreach (CyclopsLocker locker in ship.GetComponentsInChildren<CyclopsLocker>(true))
        {
            MeshFilter model = locker.rotateTarget ? locker.rotateTarget.GetComponentInChildren<MeshFilter>(true) : null;
            if (model && model.sharedMesh && locker.TryGetComponent(out StorageContainer storage))
            {
                spots.Add(new DoorSpot(storage, new List<Handle> { new(model) }, true, null, ship.transform, on));
            }
        }
    }

    /// <summary>The doors have bars, and the hatch above the docking bay has a wheel on both sides.</summary>
    internal static bool IsHandle(string name) => name.Contains(Bar) || name.Contains(Wheel);

    public override string Name => _isLocker ? "locker" : _bay ? "bay hatch" : "door";

    public override float TellsWithin => _isLocker ? 0f : _bay ? 0.25f : 0.15f;

    // Walking through the ship would tick all the time.
    public override bool Ticks => Stands;

    public override string Hint(int hand, out string key)
    {
        if (_bay && !IsOpen)
        {
            key = "bay-hatch";
            return "Close your grip and lift," + OrPoint;
        }
        key = _isLocker ? "locker" : "door";
        return "Close your grip and pull," + OrPoint;
    }

    public override string Doing(int hand, out string key)
    {
        bool lifts = _bay && !IsOpen;
        key = lifts ? "bay-hatch-lift" : "door-pull";
        return lifts ? "Lift it." : "Pull.";
    }

    public override float Distance(Vector3 palm)
    {
        float reach = _isLocker ? _locker : _bay ? _wheelsOwn : _bar, handle = FromHandle(palm, out Vector3 wheel);
        float touched = HandReach.Within(handle, reach);
        return IsShutHatch(handle) ? Math.Min(touched, OverHatchIn(palm, wheel, Eyes.y)) : touched;
    }

    public override float Outside(Vector3 palm)
    {
        float reach = _isLocker ? _locker : _bay ? _wheelsOwn : _bar, handle = FromHandle(palm, out Vector3 wheel);
        float beyond = Math.Max(0f, handle - reach);
        return IsShutHatch(handle)
            ? Math.Min(beyond, SpotZone.OutsideWheel(palm - wheel, palm.y, _besideWheel, wheel.y - _wheelsOwn, TopOver(wheel.y, Eyes.y)))
            : beyond;
    }

    private bool IsShutHatch(float handle) => _bay && handle < float.MaxValue && !IsOpen;

    /// <summary>How far a palm is beside the wheel in the floor that you stand over, for somebody with their eyes this high.</summary>
    internal static float OverHatchIn(Vector3 palm, Vector3 wheel, float eyes) =>
        SpotZone.OverWheel(palm - wheel, palm.y, _besideWheel, wheel.y - _wheelsOwn, TopOver(wheel.y, eyes));

    private static float TopOver(float wheel, float eyes) => SpotZone.Top(wheel + _wheelsOwn, eyes, SpotZone.Under, wheel + _wheelsMost);

    /// <summary>Metres from a palm to the nearest handle. float.MaxValue when the whole door is somewhere else.</summary>
    /// <param name="wheel">The middle of the upper handle, in the ship's axes.</param>
    private float FromHandle(Vector3 palm, out Vector3 wheel)
    {
        wheel = new Vector3(0f, float.MinValue, 0f);
        float size = _bay ? OverHatch : Size, nearest = float.MaxValue;
        if ((palm - _hinge).sqrMagnitude > size * size)
        {
            return nearest;
        }
        foreach (Handle handle in _handles)
        {
            if (!handle.Place)
            {
                continue;
            }
            Vector3 middle = _ship.InverseTransformPoint(handle.Middle);
            Vector3 at = _bay || _isLocker ? palm : SpotZone.Lowered(palm, middle.y, Eyes.y);
            nearest = Mathf.Min(nearest, handle.Distance(_ship.TransformPoint(at)));
            wheel = middle.y > wheel.y ? middle : wheel;
        }
        return nearest;
    }

    public override bool Ready(int hand) => _on.Value && _door.isActiveAndEnabled && !(_bay && HatchSpot.IsForTheBelt(hand));

    private bool IsOpen => _door is Openable door && door.isOpen;

    public override bool Take(int hand, Vector3 palm)
    {
        if (_bay && !IsOpen && _bay.GetDockedVehicle())
        {
            Weak(hand);
            ShipHands.Tell(hand, "bay-hatch-docked", "A vehicle is docked here.\nPoint at it and pull the trigger.");
            Note(hand, "refused, a vehicle is docked");
            return false;
        }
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
        if (_bay && !_wasOpen ? !Lifts(pulled.y, Pace) : pulled.magnitude < Pull)
        {
            return true;
        }
        Note(hand, _wasOpen ? "closed" : "opened");
        ((IHandTarget)_door).OnHandClick(Player.main.guiHand);
        _pulledDoor = _door as Openable;
        Swing.Pulled(Time.unscaledTime);
        return false;
    }

    /// <summary>Whether a hand on the wheel in the floor opens it now.</summary>
    /// <param name="raised">How far up the arm moved it, in metres.</param>
    /// <param name="pace">How fast you walk, in metres per second.</param>
    internal static bool Lifts(float raised, float pace) => raised >= Lift && IsStill(pace);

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

    public override void LetGo(int hand, Vector3 palm, bool opened) => Note(hand, "let go before it moved");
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
