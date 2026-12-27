using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Three things that every Cyclops gets: a finer wheel on its dive hatch (HatchLook), a yellow rail on the hull on either
/// side of that hatch (RailRules), and a tow eye at the stern. All of it is only a sight with nothing to bump into, and
/// each game puts it there by itself, so a friend without it misses nothing.
/// </summary>
internal static class ShipOutfit
{
    /// <summary>The model (art/models/outfit.py). The Seaglide's gauge is in it as well.</summary>
    internal const string Model = "outfit";

    private sealed class Set
    {
        public SubRoot Ship;
        public HatchLook Wheel;
        public ModelThing[] Rails;
        public ModelThing Eye;
        public SkyApplier Light; // Of the sea around it, for what is outside.

        public bool IsWhole => ShipHome.IsLivingShip(Ship);

        public void RemoveOutside()
        {
            if (Rails != null)
            {
                foreach (ModelThing rail in Rails)
                {
                    rail.Remove();
                }
            }
            Eye?.Remove();
            if (Light)
            {
                UnityEngine.Object.Destroy(Light);
            }
            Rails = null;
            Eye = null;
            Light = null;
        }

        public void Remove()
        {
            Wheel?.Remove();
            Wheel = null;
            RemoveOutside();
        }
    }

    private const float LookEvery = 0.5f;

    // Metres from your eyes. The ship is 53 m long, so this is measured to each thing and not to the ship.
    private static float _shownWithin = 60f;

    private static readonly List<Set> Sets = new();
    private static readonly Predicate<SubRoot> Dress = ship =>
    {
        Look(ship);
        return false; // On to the next one.
    };

    private static ConfigEntry<bool> _wheel, _rails, _eye;
    private static float _lookAt;

    public static void Bind(ConfigFile config)
    {
        _wheel = config.Bind("Cyclops", "FineHatchWheel", true,
            "Show a finer wheel on the Cyclops's lower dive hatch, with rubber grips. Off: the game's own.");
        _rails = config.Bind("Cyclops", "HullRails", true,
            "Show a yellow rail on the outside of the Cyclops on either side of its dive hatch. In VR, close your empty hand on one to hold on to it, "
            + "also while nobody is aboard. Needs the setting Hold on to hull.");
        _eye = config.Bind("Cyclops", "TowEye", true,
            "Show a tow eye at the stern of the Cyclops, where a Prawn Suit's hook holds well for water skiing. The hook still holds anywhere on the ship.");
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now < _lookAt || !MainCamera.camera)
        {
            return;
        }
        _lookAt = now + LookEvery;
        if (_wheel.Value || _rails.Value || _eye.Value || GlideGauge.On)
        {
            ModelStock.Want(Model); // Early, so that the first Seaglide in your hand has its gauge at once.
        }
        for (int i = Sets.Count - 1; i >= 0; i--)
        {
            if (!Sets[i].IsWhole)
            {
                Sets[i].Remove(); // It sinks, or it is gone.
                Sets.RemoveAt(i);
            }
        }
        if (_wheel.Value || _rails.Value || _eye.Value || Sets.Count > 0)
        {
            ShipSystems.FindShip(Dress);
        }
    }

    public static void Reset()
    {
        foreach (Set set in Sets)
        {
            set.Remove();
        }
        Sets.Clear();
        _lookAt = 0f;
    }

    private static void Look(SubRoot ship)
    {
        Set set = Of(ship);
        if (set == null)
        {
            if (!ModelStock.IsReady(Model) || !ShipHome.IsLivingShip(ship) || !IsBuilt(ship))
            {
                return;
            }
            set = new Set { Ship = ship };
            Sets.Add(set);
        }
        if (_wheel.Value && set.Wheel == null)
        {
            set.Wheel = new HatchLook(ship);
        }
        else if (!_wheel.Value && set.Wheel != null)
        {
            set.Wheel.Remove();
            set.Wheel = null;
        }
        if (_rails.Value != (set.Rails != null) || _eye.Value != (set.Eye != null))
        {
            set.RemoveOutside();
            HangOutside(set);
        }
        Vector3 eyes = MainCamera.camera.transform.position;
        Show(set.Rails, eyes);
        if (set.Eye != null)
        {
            Show(set.Eye, eyes);
        }
    }

    private static void HangOutside(Set set)
    {
        var drawn = new List<Renderer>();
        if (_rails.Value)
        {
            set.Rails = new ModelThing[RailRules.Rails.Length];
            for (int i = 0; i < set.Rails.Length; i++)
            {
                HandleRules.Place place = RailRules.Rails[i];
                ModelThing rail = set.Rails[i] = Hang(set.Ship, "Rail", place.Middle, drawn);
                rail.Root.localRotation = Quaternion.LookRotation(Vector3.Cross(place.Way, place.Out), place.Out);
            }
        }
        if (_eye.Value)
        {
            set.Eye = Hang(set.Ship, "TowEye", RailRules.TowEye, drawn);
            set.Eye.Root.localRotation = RailRules.Astern;
        }
        if (drawn.Count == 0)
        {
            return;
        }
        // On the ship itself, as the game does it for the hull. Anything below the ship gets the light of its rooms.
        set.Light = set.Ship.gameObject.AddComponent<SkyApplier>();
        set.Light.renderers = drawn.ToArray();
        set.Light.dynamic = true; // The ship goes from one biome to the next.
    }

    private static ModelThing Hang(SubRoot ship, string part, Vector3 place, List<Renderer> drawn)
    {
        ModelThing thing = ModelStock.Make(Model, ship.transform, part);
        thing.Root.name = "HundoBuddy" + part;
        thing.Root.localPosition = place;
        drawn.AddRange(thing.Renderers);
        return thing;
    }

    private static void Show(ModelThing[] things, Vector3 eyes)
    {
        for (int i = 0; things != null && i < things.Length; i++)
        {
            Show(things[i], eyes);
        }
    }

    private static void Show(ModelThing thing, Vector3 eyes)
    {
        bool isNear = (thing.Root.position - eyes).sqrMagnitude < _shownWithin * _shownWithin;
        if (thing.Root.gameObject.activeSelf != isNear)
        {
            thing.Root.gameObject.SetActive(isNear);
        }
    }

    /// <summary>Whether this ship has rails to hold. False for null.</summary>
    public static bool HasRails(SubRoot ship) => Of(ship) is { Rails: not null };

    /// <summary>
    /// The rail of this ship that a palm closes around, and where along it. Null when none is near enough.
    /// </summary>
    /// <param name="other">What your other hand holds, if that is a rail, and where along it.</param>
    public static Transform RailNear(SubRoot ship, Vector3 palm, Transform other, float otherAlong, out float along)
    {
        along = 0f;
        if (Of(ship) is not { Rails: { } rails })
        {
            return null;
        }
        foreach (ModelThing rail in rails)
        {
            Transform bar = rail.Root;
            if (bar && bar.gameObject.activeSelf
                && RailRules.Reach(Quaternion.Inverse(bar.rotation) * (palm - bar.position), ReferenceEquals(bar, other), otherAlong, out along))
            {
                return bar;
            }
        }
        return null;
    }

    /// <summary>While one is being built, the game draws all its parts with a material of its own.</summary>
    private static bool IsBuilt(SubRoot ship) => !ship.TryGetComponent(out VFXConstructing building) || building.IsConstructed();

    private static Set Of(SubRoot ship)
    {
        foreach (Set set in Sets)
        {
            if (ReferenceEquals(set.Ship, ship))
            {
                return set;
            }
        }
        return null;
    }
}

/// <summary>Where the rails and the tow eye are, and how a hand holds a rail. Plain numbers, for testing.</summary>
internal static class RailRules
{
    /// <summary>Metres from the middle of the bar to the hull.</summary>
    internal const float Clear = 0.078f;

    /// <summary>From the middle of a rail to either foot.</summary>
    internal const float Half = 0.56f;

    private const float Thick = 0.040f;

    // How far from the middle a fist still fits, before the bar bends, and how far apart the middles of two fists are. A fist
    // reaches 9 cm to the side of its thumb, and the thumbs of someone who hangs there point at each other.
    private const float Room = 0.44f, Apart = 0.19f;

    private static float _snap = 0.22f; // Metres from your palm to the bar that it closes around.

    // Measured on the game's own hull: a flat strip on either side of the keel, 40 cm higher than the hinges of the hatch's
    // outer doors, which open downwards and to the side. The ship isn't quite in the middle of its own axes.
    private const float Keel = -0.0495f;
    private static readonly Vector3 Outward = new(0.9855f, -0.1697f, 0f), OnHull = new(1.3575f, -5.70f, -21.1f);

    /// <summary>On the pilot's left and on his right, in the axes of the ship.</summary>
    internal static readonly HandleRules.Place[] Rails = { On(1f), On(-1f) };

    /// <summary>The middle of its plate, on the end of the fin below the propeller, over the light.</summary>
    internal static readonly Vector3 TowEye = new(-0.0495f, -1.872f, 25.967f);

    /// <summary>The model faces -z, and it looks back at whoever is towed.</summary>
    internal static readonly Quaternion Astern = new(0f, 1f, 0f, 0f);

    private static HandleRules.Place On(float side)
    {
        var outward = new Vector3(Outward.x * side, Outward.y, 0f);
        return new HandleRules.Place(new Vector3(OnHull.x * side + Keel, OnHull.y, OnHull.z) + outward * Clear, Vector3.forward, outward);
    }

    /// <summary>Whether a palm closes around a rail, and where along it.</summary>
    /// <param name="palm">In the axes of the rail: x along the bar, y away from the hull.</param>
    /// <param name="hasOther">Whether your other hand has the same rail, at otherAlong.</param>
    internal static bool Reach(Vector3 palm, bool hasOther, float otherAlong, out float along)
    {
        along = Mathf.Clamp(palm.x, -Room, Room);
        if (hasOther && Mathf.Abs(along - otherAlong) < Apart)
        {
            // Beside the other fist, on the side it came from, unless the rail ends there.
            float side = along < otherAlong ? -1f : 1f;
            along = otherAlong + side * Apart;
            if (Mathf.Abs(along) > Room)
            {
                along = otherAlong - side * Apart;
            }
        }
        float beside = palm.x - along;
        return beside * beside + palm.y * palm.y + palm.z * palm.z < _snap * _snap;
    }

    /// <summary>
    /// The bar for a fist at this place. The palm lies on it from outside, as on the handles of the vehicles. The fist doesn't
    /// slide along it, or two of them would slide into each other.
    /// </summary>
    internal static HandBar BarAt(float along) =>
        new(new Vector3(along, 0f, 0f), Vector3.right, room: 0f, thick: Thick, isEitherWay: true, palm: Vector3.down, swing: 65f);
}
