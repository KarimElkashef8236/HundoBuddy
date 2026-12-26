using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The clamps that hold a vehicle on the hull: two arms that come out of the ship, each with a pair of jaws that close
/// around the vehicle from above. Made from simple shapes, because no game files may be copied, and lit like everything
/// else out there. There is nothing to bump into, so they are never in anybody's way.
///
/// They aren't hung under the ship, or its own light would fall on them instead of the sea's.
/// </summary>
internal sealed class HullClamps
{
    private static float _armThick = 0.16f, _barThick = 0.14f, _jawThick = 0.1f, _padLong = 0.22f;
    private static float _open = 65f, _closed = -7f; // Degrees away from the vehicle's side.
    private static Color _metal = new(0.2f, 0.21f, 0.23f), _paint = new(0.75f, 0.42f, 0.08f);

    /// <summary>One arm. In the vehicle's own axes: right is +x, up is +y, the nose is +z.</summary>
    internal struct Arm
    {
        public Vector3 Root;  // Where it comes out of the hull.
        public Vector3 Bar;   // The middle of the bar above the vehicle.
        public float Half;    // From there to each of the jaws.
        public float Jaw;     // How long a jaw is.
    }

    private sealed class Parts
    {
        public Arm Arm;
        public Transform Strut, Bar, Left, Right;
    }

    private readonly Vector3 _at;
    private readonly GameObject _root;
    private readonly Material _metalLook, _paintLook;
    private readonly List<Parts> _arms = new();
    private readonly List<Renderer> _shapes = new();
    private float _closedNow = -1f;

    public HullClamps(int place, bool suit)
    {
        _at = HullPlaces.At(place, suit);
        _metalLook = Lit(_metal);
        _paintLook = Lit(_paint);
        _root = new GameObject("HundoBuddyHullClamps");
        for (int i = 0; i < 2; i++)
        {
            Arm arm = ArmOf(place, suit, i);
            var parts = new Parts
            {
                Arm = arm,
                Strut = Shape(PrimitiveType.Cylinder, _root.transform, Vector3.zero, Vector3.one, _metalLook),
                Bar = Shape(PrimitiveType.Cube, _root.transform, arm.Bar, new Vector3(arm.Half * 2f + _barThick, _barThick, _barThick), _metalLook),
                Left = Jaw(arm.Jaw),
                Right = Jaw(arm.Jaw),
            };
            _arms.Add(parts);
        }
        var light = _root.AddComponent<SkyApplier>(); // The light of the sea around it.
        light.renderers = _shapes.ToArray();
        light.dynamic = true; // It goes from one biome to the next.
    }

    /// <summary>
    /// The arms sit in front of and behind the middle of the vehicle, clear of the fin of the Seamoth and the hatch of the
    /// Prawn Suit. The bar is just above the roof.
    /// </summary>
    internal static Arm ArmOf(int place, bool suit, int number)
    {
        float along = suit ? number == 0 ? 0.3f : -0.5f : number == 0 ? 0.75f : -0.25f;
        Vector3 mount = HullPlaces.Mount(place) - HullPlaces.At(place, suit);
        return new Arm
        {
            Root = new Vector3(-mount.x, mount.y, along), // The vehicle faces the bow, so left and right change places.
            Bar = new Vector3(0f, suit ? 2.68f : 0.95f, along),
            Half = suit ? 1.35f : 1f,
            Jaw = suit ? 0.9f : 1.05f,
        };
    }

    /// <summary>How far the arm has come out of the hull, and how far its jaws have closed after that.</summary>
    internal static void Steps(float closed, out float reach, out float grip)
    {
        reach = HullPlaces.Smooth(closed / 0.6f);
        grip = HullPlaces.Smooth((closed - 0.5f) / 0.5f);
    }

    /// <param name="closed">From 0, all the way inside the hull, to 1.</param>
    public void Follow(Pose ship, float closed)
    {
        if (!_root)
        {
            return;
        }
        _root.transform.SetPositionAndRotation(HullRide.Outside(ship, _at), ship.rotation * HullPlaces.Facing);
        if (closed == _closedNow)
        {
            return;
        }
        _closedNow = closed;
        _root.SetActive(closed > 0f);
        Steps(closed, out float reach, out float grip);
        float angle = Mathf.Lerp(_open, _closed, grip);
        foreach (Parts parts in _arms)
        {
            Arm arm = parts.Arm;
            Vector3 end = Vector3.Lerp(arm.Root, arm.Bar, reach), way = end - arm.Root;
            float length = way.magnitude;
            parts.Strut.localPosition = arm.Root + way * 0.5f;
            parts.Strut.localRotation = length > 0.001f ? Quaternion.FromToRotation(Vector3.up, way) : Quaternion.identity;
            parts.Strut.localScale = new Vector3(_armThick, length * 0.5f, _armThick);
            parts.Bar.localPosition = end;
            parts.Left.localPosition = end + Vector3.left * arm.Half;
            parts.Right.localPosition = end + Vector3.right * arm.Half;
            parts.Left.localRotation = Quaternion.Euler(0f, 0f, -angle);
            parts.Right.localRotation = Quaternion.Euler(0f, 0f, angle);
        }
    }

    /// <summary>Hangs down from its hinge, with a painted pad at the end.</summary>
    private Transform Jaw(float length)
    {
        Transform hinge = new GameObject("Jaw").transform;
        hinge.SetParent(_root.transform, false);
        Shape(PrimitiveType.Cube, hinge, new Vector3(0f, -length * 0.5f, 0f), new Vector3(_jawThick, length, _jawThick), _metalLook);
        Shape(PrimitiveType.Cube, hinge, new Vector3(0f, _padLong * 0.5f - length, 0f), new Vector3(_jawThick * 1.5f, _padLong, _jawThick * 2.4f), _paintLook);
        return hinge;
    }

    private Transform Shape(PrimitiveType type, Transform parent, Vector3 place, Vector3 size, Material look)
    {
        GameObject shape = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(shape.GetComponent<Collider>()); // At once, or something would bump into it for a moment.
        shape.transform.SetParent(parent, false);
        shape.transform.localPosition = place;
        shape.transform.localScale = size;
        var renderer = shape.GetComponent<Renderer>();
        renderer.sharedMaterial = look;
        _shapes.Add(renderer);
        return shape.transform;
    }

    /// <summary>The look of nearly everything in the game. Plain colour when this version doesn't have it.</summary>
    private static Material Lit(Color color)
    {
        Shader shader = Shader.Find("MarmosetUBER");
        return shader ? new Material(shader) { color = color } : Markers.SolidMaterial(color);
    }

    public void Remove()
    {
        if (_root) Object.Destroy(_root);
        if (_metalLook) Object.Destroy(_metalLook);
        if (_paintLook) Object.Destroy(_paintLook);
    }
}
