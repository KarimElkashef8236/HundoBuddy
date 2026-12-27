using System.Collections.Generic;
using BepInEx.Configuration;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Yellow handles on the outside of every Seamoth and Prawn Suit, for a friend who is carried along (see HangOn). You see
/// where a hand belongs, and one that takes hold close to a handle closes around it.
///
/// They are only a sight and a place to hold. You can still hang on to the bare hull, and a friend without this version
/// sees your hand in the right place, because it is told as any other place.
/// </summary>
internal static class GrabHandles
{
    /// <summary>The model (art/models/grabhandle.py): x along the bar, y away from the hull, from the middle of the bar.</summary>
    internal const string Model = "grabhandle";

    private sealed class Set
    {
        public Vehicle Vehicle;
        public readonly ModelThing[] Handles = new ModelThing[3];
        public bool Shown = true;

        public bool IsWhole => Vehicle && Handles[0].Root;

        public void Remove()
        {
            foreach (ModelThing handle in Handles)
            {
                handle.Remove();
            }
        }
    }

    private const float LookEvery = 0.5f;

    private static float _shownWithin = 40f; // Metres from your eyes. Further away nobody sees them.
    private static float _snap = 0.22f;      // Metres from your palm to a handle of a Seamoth that it closes around.

    private static readonly List<Set> Sets = new();
    private static ConfigEntry<bool> _on;
    private static float _lookAt;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Vehicles", "GrabHandles", true,
            "Show three yellow handles on the outside of every Seamoth and Prawn Suit. They mark where a friend can hang on.");

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (!_on.Value)
        {
            Reset();
            return;
        }
        float now = Time.unscaledTime;
        if (now < _lookAt || !MainCamera.camera)
        {
            return;
        }
        _lookAt = now + LookEvery;
        for (int i = Sets.Count - 1; i >= 0; i--)
        {
            if (!Sets[i].IsWhole)
            {
                Sets[i].Remove();
                Sets.RemoveAt(i);
            }
        }
        Vector3 eyes = MainCamera.camera.transform.position;
        foreach (Vehicle vehicle in VehicleList.All())
        {
            bool isNear = (vehicle.transform.position - eyes).sqrMagnitude < _shownWithin * _shownWithin;
            Set set = Of(vehicle);
            if (set == null && isNear && ModelStock.IsReady(Model) && VehicleList.IsFinished(vehicle) && IsShut(vehicle))
            {
                set = Add(vehicle);
            }
            if (set != null && set.Shown != isNear)
            {
                set.Shown = isNear;
                foreach (ModelThing handle in set.Handles)
                {
                    handle.Root.gameObject.SetActive(isNear);
                }
            }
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

    /// <summary>The handle of a suit that belongs to a seat. Null when there is none to be seen.</summary>
    public static Transform At(Vehicle suit, int seat) => Of(suit) is { Shown: true, IsWhole: true } set ? set.Handles[seat].Root : null;

    /// <summary>The handle that a palm closes around. Null when none is near enough.</summary>
    /// <param name="taken">The one that your other hand has.</param>
    public static Transform Near(Vehicle vehicle, Vector3 palm, Transform taken)
    {
        if (Of(vehicle) is not { Shown: true, IsWhole: true } set)
        {
            return null;
        }
        Transform nearest = null;
        float least = _snap * _snap;
        foreach (ModelThing handle in set.Handles)
        {
            float far = (handle.Root.position - palm).sqrMagnitude;
            if (far < least && !ReferenceEquals(handle.Root, taken))
            {
                least = far;
                nearest = handle.Root;
            }
        }
        return nearest;
    }

    /// <summary>The place on the lid of the suit's storage is measured with the lid down.</summary>
    private static bool IsShut(Vehicle vehicle) =>
        vehicle is not Exosuit suit || !suit.storageFlap || Vector3.Dot(suit.storageFlap.up, -suit.storageFlap.parent.forward) > 0.9999f;

    private static Set Of(Vehicle vehicle)
    {
        foreach (Set set in Sets)
        {
            if (ReferenceEquals(set.Vehicle, vehicle))
            {
                return set;
            }
        }
        return null;
    }

    private static Set Add(Vehicle vehicle)
    {
        var suit = vehicle as Exosuit;
        // The suit's shell sways as it walks, and the handles with it.
        Transform bone = suit ? vehicle.transform.Find(CockpitLayout.SuitCabin) : null;
        Vector3 shift = bone ? CockpitLayout.SuitCabinAt : Vector3.zero;
        HandleRules.Place[] places = suit ? HandleRules.Suit : HandleRules.Moth;
        var set = new Set { Vehicle = vehicle };
        for (int i = 0; i < places.Length; i++)
        {
            ModelThing handle = ModelStock.Make(Model, bone ? bone : vehicle.transform);
            handle.Root.name = "HundoBuddyGrabHandle";
            handle.Root.localPosition = places[i].Middle - shift;
            handle.Root.localRotation = Quaternion.LookRotation(Vector3.Cross(places[i].Way, places[i].Out), places[i].Out);
            handle.LitByPlace();
            handle.Root.GetComponent<SkyApplier>().dynamic = true;
            set.Handles[i] = handle;
        }
        if (suit && suit.storageFlap)
        {
            set.Handles[HandleRules.OnLid].Root.SetParent(suit.storageFlap, true); // It swings up with the lid.
        }
        Sets.Add(set);
        return set;
    }
}

/// <summary>Where the handles are, and how a hand holds one. Plain numbers, for testing.</summary>
internal static class HandleRules
{
    internal readonly struct Place
    {
        /// <summary>The middle of the bar, in the axes of the vehicle.</summary>
        public readonly Vector3 Middle;

        /// <summary>Along the bar, and away from the hull. Each is one metre long, and they are square to each other.</summary>
        public readonly Vector3 Way, Out;

        public Place(Vector3 middle, Vector3 way, Vector3 outward)
        {
            Middle = middle;
            Way = way.normalized;
            Out = (outward - Way * Vector3.Dot(outward, Way)).normalized;
        }

        public Place Mirrored => new(Across(Middle), Across(Way), Across(Out));

        private static Vector3 Across(Vector3 v) => new(-v.x, v.y, v.z);
    }

    /// <summary>Metres from the middle of the bar down to the hull.</summary>
    internal const float Clear = 0.055f;

    /// <summary>The one of the suit that is on the lid of its storage.</summary>
    internal const int OnLid = 2;

    // Measured on the game's own hulls, so that both feet stand on them, and clear of everything that opens or is put in there.
    private static readonly Place Wing =
        new(new Vector3(1.0086f, -0.1965f, -0.4701f), new Vector3(0.0183f, 0.1827f, 0.983f), new Vector3(0.1743f, 0.9675f, -0.1831f));
    private static readonly Place Shoulder = new(new Vector3(0.6685f, 1.8354f, -0.380f), Vector3.forward, new Vector3(0.2213f, 0.9752f, 0f));

    /// <summary>On the roots of the Seamoth's wings, and on its spine between the storage boxes.</summary>
    internal static readonly Place[] Moth =
    {
        Wing, Wing.Mirrored, new(new Vector3(0f, 0.7356f, -0.4613f), Vector3.right, new Vector3(0f, 0.9852f, -0.1712f)),
    };

    /// <summary>On the suit's shoulders, right beside the hatch, and on the lid of its storage. In the order of PrawnSeats.</summary>
    internal static readonly Place[] Suit =
    {
        Shoulder, Shoulder.Mirrored, new(new Vector3(0f, 1.8729f, -1.2314f), Vector3.right, new Vector3(0f, 0.9808f, -0.1952f)),
    };

    /// <summary>
    /// The bar in the axes of a handle. The thumb may be at either end, but the palm lies on it from outside: the other way
    /// round, the arm would come out of the hull.
    /// </summary>
    internal static readonly HandBar Bar =
        new(Vector3.zero, Vector3.right, room: 0.02f, thick: 0.030f, isEitherWay: true, palm: Vector3.down, swing: 65f);
}
