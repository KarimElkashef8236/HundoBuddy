using System;
using System.Collections.Generic;
using HundoBuddy.Art;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace HundoBuddy;

/// <summary>
/// The clamps that hold a vehicle on the hull: two arms that slide out of the ship, each with a pair of jaws that a ram
/// closes around the vehicle from above, until their rubber pads lie on it. A lamp is amber while they move and green while
/// they hold. Lit like everything else out there. There is nothing to bump into, so they are never in anybody's way.
///
/// From some way off nobody sees bolts, bevels and holes, so from there on every part is a simpler one with the same outline.
/// That is a sixth of the triangles, and there may be four vehicles on the hull.
///
/// They aren't hung under the ship, or its own light would fall on them instead of the sea's. Until the model is ready, or
/// if it never is, they are made from simple shapes (see PlainClamps).
/// </summary>
internal sealed class HullClamps
{
    /// <summary>The model (art/models/clamps.py).</summary>
    public const string Model = "clamps";

    /// <summary>Before the name of a part in the model: the simpler one for far away.</summary>
    internal const string Simple = "Far";

    private const float MountDeep = 0.15f; // How far the foot of an arm goes into the hull.

    private sealed class Jaw
    {
        public Transform Hinge, Pad, RamBody, RamRod;
    }

    private sealed class Parts
    {
        public HullClampFit.Arm Arm;
        public Transform Mount, Beam;
        public readonly Transform[] Tubes = new Transform[3];
        public Jaw Right, Left;
        public GameObject Moves, Holds;
        public Vector3 Way;
    }

    private readonly Vector3 _at;
    private readonly GameObject _root;
    private readonly List<Parts> _arms = new();
    private readonly List<Renderer> _fine = new(), _simple = new();
    private readonly int _place;
    private readonly bool _suit;
    private PlainClamps _plain; // Null once there is the model.
    private float _closedNow = -1f;
    private bool _isFar;

    public HullClamps(int place, bool suit)
    {
        _place = place;
        _suit = suit;
        _at = HullPlaces.At(place, suit);
        _root = new GameObject("HundoBuddyHullClamps");
        if (ModelStock.IsReady(Model))
        {
            Build();
        }
        else
        {
            _plain = new PlainClamps(_root.transform, place, suit);
        }
    }

    /// <summary>Has the model made ready. Early, so that the first vehicle to be parked already gets it.</summary>
    public static void Prepare() => ModelStock.Want(Model);

    private void Build()
    {
        var shapes = new List<Renderer>();
        for (int i = 0; i < 2; i++)
        {
            _arms.Add(Build(HullClampFit.ArmOf(_place, _suit, i), _suit, shapes));
        }
        var light = _root.AddComponent<SkyApplier>(); // The light of the sea around it.
        light.renderers = shapes.ToArray();
        light.dynamic = true; // It goes from one biome to the next.
        foreach (Renderer shape in shapes)
        {
            bool isSimple = shape.name.StartsWith(Simple, StringComparison.Ordinal);
            if (isSimple || !shape.name.StartsWith("Lamp", StringComparison.Ordinal)) // The lamps are the same from everywhere.
            {
                (isSimple ? _simple : _fine).Add(shape);
                shape.enabled = isSimple == _isFar;
            }
        }
    }

    /// <summary>Which of the two versions is drawn. Your eyes decide, also on a screen or in the helm's cameras.</summary>
    private void Look()
    {
        Camera eyes = MainCamera.camera;
        if (!eyes || _fine.Count == 0)
        {
            return;
        }
        bool isFar = HullClampFit.IsFar((eyes.transform.position - _root.transform.position).magnitude, _isFar);
        if (isFar == _isFar)
        {
            return;
        }
        _isFar = isFar;
        foreach (Renderer shape in _fine)
        {
            shape.enabled = !isFar;
        }
        foreach (Renderer shape in _simple)
        {
            shape.enabled = isFar;
        }
    }

    private Parts Build(in HullClampFit.Arm arm, bool suit, List<Renderer> shapes)
    {
        ModelThing thing = ModelStock.Make(Model, _root.transform);
        string kind = suit ? "Suit" : "Moth", other = suit ? "Moth" : "Suit";
        Transform root = thing.Root, beam = thing.Find("Beam" + kind), jaw = thing.Find("Jaw" + kind), pad = thing.Find("Pad");
        Transform body = thing.Find("RamBody"), rod = thing.Find("RamRod");
        foreach (string part in new[] { "Beam", "Jaw" })
        {
            Object.DestroyImmediate(thing.Find(part + other).gameObject); // At once, so that it isn't among the renderers below.
            Object.DestroyImmediate(thing.Find(Simple + part + other).gameObject);
        }
        root.localPosition = arm.Root;
        var parts = new Parts { Arm = arm, Mount = thing.Find("Mount"), Beam = beam, Way = (arm.Ball - arm.Root).normalized };
        parts.Mount.localRotation = Quaternion.FromToRotation(Vector3.down, arm.Off);
        for (int i = 0; i < parts.Tubes.Length; i++)
        {
            parts.Tubes[i] = thing.Find("Tube" + (i + 1));
            parts.Tubes[i].localRotation = Quaternion.FromToRotation(Vector3.down, parts.Way);
        }
        parts.Moves = thing.Find("LampMoves").gameObject;
        parts.Holds = thing.Find("LampHolds").gameObject;
        parts.Moves.transform.SetParent(beam, false);
        parts.Holds.transform.SetParent(beam, false);

        // The left side is the same as the right one, turned round.
        Transform right = Side("Right", beam, Quaternion.identity), left = Side("Left", beam, Quaternion.Euler(0f, 180f, 0f));
        pad.SetParent(jaw, false);
        pad.localPosition = new Vector3(0f, -arm.Jaw, 0f);
        jaw.SetParent(right, false);
        jaw.localPosition = new Vector3(arm.Half, 0f, 0f);
        body.SetParent(right, false);
        rod.SetParent(right, false);
        parts.Right = new Jaw { Hinge = jaw, Pad = pad, RamBody = body, RamRod = rod };
        foreach (Transform fine in new[] { parts.Mount, beam, jaw, pad, body, rod, parts.Tubes[0], parts.Tubes[1], parts.Tubes[2] })
        {
            Transform simple = thing.Find(Simple + fine.name); // It moves with the fine one.
            simple.SetParent(fine, false);
        }
        Transform jaw2 = Object.Instantiate(jaw, left, false);
        parts.Left = new Jaw
        {
            Hinge = jaw2, Pad = jaw2.Find("Pad"), RamBody = Object.Instantiate(body, left, false), RamRod = Object.Instantiate(rod, left, false),
        };

        foreach (Renderer shape in root.GetComponentsInChildren<Renderer>(true))
        {
            shapes.Add(shape);
        }
        Transform[] details =
        {
            pad, parts.Left.Pad, body, rod, parts.Left.RamBody, parts.Left.RamRod, parts.Moves.transform, parts.Holds.transform,
        };
        foreach (Transform small in details)
        {
            foreach (Renderer shape in small.GetComponentsInChildren<Renderer>(true)) // The simpler one hangs on it.
            {
                shape.shadowCastingMode = ShadowCastingMode.Off; // Nobody would miss them.
            }
        }
        return parts;
    }

    private static Transform Side(string name, Transform beam, Quaternion turn)
    {
        Transform side = new GameObject(name).transform;
        side.SetParent(beam, false);
        side.localRotation = turn;
        return side;
    }

    /// <param name="closed">From 0, all the way inside the hull, to 1.</param>
    public void Follow(Pose ship, float closed)
    {
        if (!_root)
        {
            return;
        }
        _root.transform.SetPositionAndRotation(HullRide.Outside(ship, _at), ship.rotation * HullPlaces.Facing);
        if (_plain != null && ModelStock.IsReady(Model))
        {
            _plain.Remove(); // The game was just loaded with a vehicle on the hull.
            _plain = null;
            _closedNow = -1f;
            Build();
        }
        Look();
        if (closed == _closedNow)
        {
            return;
        }
        _closedNow = closed;
        _root.SetActive(closed > 0f);
        _plain?.Follow(closed);
        foreach (Parts parts in _arms)
        {
            HullClampFit.Arm arm = parts.Arm;
            HullClampFit.Moment now = HullClampFit.At(arm, closed);
            parts.Mount.localPosition = arm.Off * (MountDeep * (now.Mount - 1f));
            for (int i = 0; i < parts.Tubes.Length; i++)
            {
                parts.Tubes[i].localPosition = parts.Way * (now.Mast * (i + 1) / parts.Tubes.Length);
            }
            parts.Beam.localPosition = parts.Way * now.Mast - new Vector3(0f, HullClampFit.OverBeam, 0f);
            Turn(parts.Right, arm, now.Right, now.PadRight, now.Taper);
            Turn(parts.Left, arm, now.Left, now.PadLeft, -now.Taper); // Its axes are turned round.
            parts.Moves.SetActive(closed < 1f);
            parts.Holds.SetActive(closed >= 1f);
        }
    }

    private static void Turn(Jaw jaw, in HullClampFit.Arm arm, float angle, float pad, float taper)
    {
        jaw.Hinge.localRotation = Quaternion.Euler(0f, 0f, angle);
        jaw.Pad.localRotation = Quaternion.Euler(0f, 0f, pad) * Quaternion.Euler(0f, taper, 0f);
        HullClampFit.Ram(arm, angle, out Vector2 onBeam, out Vector2 onJaw, out float aim);
        Quaternion along = Quaternion.Euler(0f, 0f, aim);
        jaw.RamBody.localPosition = onBeam;
        jaw.RamBody.localRotation = along;
        jaw.RamRod.localPosition = onJaw;
        jaw.RamRod.localRotation = along;
    }

    public void Remove()
    {
        if (_root) Object.Destroy(_root);
        _plain?.Remove();
    }
}

/// <summary>The clamps without the model: struts, bars and jaws from simple shapes.</summary>
internal sealed class PlainClamps
{
    private static float _armThick = 0.16f, _barThick = 0.14f, _jawThick = 0.1f, _padLong = 0.22f;
    private static Color _metal = new(0.2f, 0.21f, 0.23f), _paint = new(0.75f, 0.42f, 0.08f);

    private sealed class Parts
    {
        public HullClampFit.Arm Arm;
        public Transform Strut, Bar, Left, Right;
    }

    private readonly Transform _root;
    private readonly Material _metalLook, _paintLook;
    private readonly List<Parts> _arms = new();
    private readonly List<Renderer> _shapes = new();

    public PlainClamps(Transform parent, int place, bool suit)
    {
        _root = new GameObject("Plain").transform;
        _root.SetParent(parent, false);
        _metalLook = Lit(_metal);
        _paintLook = Lit(_paint);
        for (int i = 0; i < 2; i++)
        {
            HullClampFit.Arm arm = HullClampFit.ArmOf(place, suit, i);
            _arms.Add(new Parts
            {
                Arm = arm,
                Strut = Shape(PrimitiveType.Cylinder, _root, Vector3.zero, Vector3.one, _metalLook),
                Bar = Shape(PrimitiveType.Cube, _root, arm.Bar, new Vector3(arm.Half * 2f + _barThick, _barThick, _barThick), _metalLook),
                Left = Jaw(arm.Jaw),
                Right = Jaw(arm.Jaw),
            });
        }
        var light = _root.gameObject.AddComponent<SkyApplier>();
        light.renderers = _shapes.ToArray();
        light.dynamic = true;
    }

    public void Follow(float closed)
    {
        HullClampFit.Steps(closed, out float reach, out _);
        foreach (Parts parts in _arms)
        {
            HullClampFit.Arm arm = parts.Arm;
            HullClampFit.Moment now = HullClampFit.At(arm, closed);
            Vector3 end = Vector3.Lerp(arm.Root, arm.Bar, reach), way = end - arm.Root;
            float length = way.magnitude;
            parts.Strut.localPosition = arm.Root + way * 0.5f;
            parts.Strut.localRotation = length > 0.001f ? Quaternion.FromToRotation(Vector3.up, way) : Quaternion.identity;
            parts.Strut.localScale = new Vector3(_armThick, length * 0.5f, _armThick);
            parts.Bar.localPosition = end;
            parts.Left.localPosition = end + Vector3.left * arm.Half;
            parts.Right.localPosition = end + Vector3.right * arm.Half;
            parts.Left.localRotation = Quaternion.Euler(0f, 0f, -now.Left);
            parts.Right.localRotation = Quaternion.Euler(0f, 0f, now.Right);
        }
    }

    /// <summary>Hangs down from its hinge, with a painted pad at the end.</summary>
    private Transform Jaw(float length)
    {
        Transform hinge = new GameObject("Jaw").transform;
        hinge.SetParent(_root, false);
        Shape(PrimitiveType.Cube, hinge, new Vector3(0f, -length * 0.5f, 0f), new Vector3(_jawThick, length, _jawThick), _metalLook);
        var pad = new Vector3(_jawThick * 1.5f, _padLong, _jawThick * 2.4f);
        Shape(PrimitiveType.Cube, hinge, new Vector3(0f, _padLong * 0.5f - length, 0f), pad, _paintLook);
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
        if (_root) Object.Destroy(_root.gameObject);
        if (_metalLook) Object.Destroy(_metalLook);
        if (_paintLook) Object.Destroy(_paintLook);
    }
}
