using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace HundoBuddy;

/// <summary>
/// Lights up the lockers that hold what you looked for, each with how many are in it, and draws a line to the nearest.
///
/// It is seen through everything else aboard. The lockers are often behind you, behind a wall or on the other deck, and
/// a light you can't see is no help. Only you see it. It hangs from the ship, not from the lockers, so that nothing of
/// it is copied or taken apart with them.
/// </summary>
internal static class LockerGlow
{
    // Seconds, metres, and how strong the light is, from 0 to 1.
    private static float _lasts = 15f, _grown = 0.02f, _fill = 0.16f, _beat = 0.07f, _lineWidth = 0.012f, _letters = 0.12f;
    private static Color _color = new(1f, 0.75f, 0.2f);

    private const float Unit = 0.001f;

    private sealed class Lamp
    {
        public LockerList.Store Store;
        public TextMeshProUGUI Text;
        public int Holds;
    }

    private static readonly List<Lamp> Lamps = new();
    private static GameObject _root;
    private static LineRenderer _line;
    private static Material _inside, _edges, _text;
    private static Mesh _box, _frame;
    private static float _until;

    public static bool Shows => _root;

    /// <param name="stores">Those with nothing in Holds stay dark.</param>
    /// <param name="from">Where the line starts, in the world.</param>
    /// <param name="again">It shows already, and doesn't stay longer for being shown anew.</param>
    public static void Show(SubRoot ship, List<LockerList.Store> stores, LockerList.Store nearest, Vector3 from, bool again)
    {
        if (again && _root && _line && SameLamps(stores))
        {
            foreach (Lamp lamp in Lamps)
            {
                if (lamp.Holds != lamp.Store.Holds)
                {
                    lamp.Holds = lamp.Store.Holds;
                    lamp.Text.text = "x" + lamp.Holds;
                }
            }
            _line.SetPosition(1, _root.transform.InverseTransformPoint(nearest.Shape.TransformPoint(nearest.Middle)));
            return;
        }
        Remove();
        MakeMaterials();
        _root = new GameObject("HundoBuddyLockerGlow");
        _root.transform.SetParent(ship.transform, false);
        if (!again)
        {
            _until = Time.unscaledTime + _lasts;
        }
        foreach (LockerList.Store store in stores)
        {
            if (store.Holds > 0 && store.Shape)
            {
                Light(store, ReferenceEquals(store, nearest));
            }
        }
        Vector3 to = nearest.Shape.TransformPoint(nearest.Middle);
        LineRenderer line = _root.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.sharedMaterial = _edges;
        line.startWidth = line.endWidth = _lineWidth;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.SetPosition(0, _root.transform.InverseTransformPoint(from));
        line.SetPosition(1, _root.transform.InverseTransformPoint(to));
        _line = line;
    }

    /// <summary>Whether the same lockers light up as now, so only their numbers can be different.</summary>
    private static bool SameLamps(List<LockerList.Store> stores)
    {
        int at = 0;
        foreach (LockerList.Store store in stores)
        {
            if (store.Holds > 0 && store.Shape && (at >= Lamps.Count || !ReferenceEquals(Lamps[at++].Store, store)))
            {
                return false;
            }
        }
        return at == Lamps.Count;
    }

    /// <summary>Every frame while you are aboard.</summary>
    public static void Tick(float now)
    {
        if (_root is null)
        {
            return;
        }
        Camera camera = MainCamera.camera;
        if (!_root || now >= _until || !camera)
        {
            Remove();
            return;
        }
        Color color = _color;
        color.a = (_fill + _beat * Mathf.Sin(now * 4f)) * Mathf.Clamp01(_until - now);
        _inside.SetColor(ShaderPropertyID._Color, color);
        Vector3 eyes = camera.transform.position, up = _root.transform.up;
        foreach (Lamp lamp in Lamps)
        {
            Transform label = lamp.Text.transform.parent;
            Vector3 off = label.position - eyes;
            if (off.sqrMagnitude > 0.01f)
            {
                label.rotation = Quaternion.LookRotation(off, up); // Texts are read from the side their z points away from.
            }
        }
    }

    public static void Remove()
    {
        if (_root)
        {
            Object.Destroy(_root);
        }
        _root = null;
        _line = null;
        Lamps.Clear();
        foreach (Material material in new[] { _inside, _edges, _text })
        {
            if (material)
            {
                Object.Destroy(material);
            }
        }
        _inside = _edges = _text = null;
    }

    private static void Light(LockerList.Store store, bool nearest)
    {
        var made = new GameObject("Locker");
        Transform box = made.transform;
        box.SetParent(_root.transform, false);
        box.SetPositionAndRotation(store.Shape.TransformPoint(store.Middle), store.Shape.rotation);
        Vector3 size = Vector3.Scale(store.Size, store.Shape.lossyScale);
        box.localScale = new Vector3(Mathf.Abs(size.x) + _grown, Mathf.Abs(size.y) + _grown, Mathf.Abs(size.z) + _grown);
        Draw(made, _box, _inside);
        var edges = new GameObject("Edges");
        edges.transform.SetParent(box, false);
        Draw(edges, _frame, _edges);

        var label = new GameObject("Count", typeof(RectTransform), typeof(Canvas));
        label.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        label.transform.SetParent(_root.transform, false);
        label.transform.position = box.position;
        label.transform.localScale = Vector3.one * Unit;
        TextMeshProUGUI text = WallPanel.Text(label.transform, new HelmPadLayout.Spot(0f, 0f, 600f, 200f),
            _letters / Unit * (nearest ? 1.4f : 1f), TextAlignmentOptions.Center);
        text.fontSharedMaterial = _text;
        text.color = Color.white;
        text.text = "x" + store.Holds;
        Lamps.Add(new Lamp { Store = store, Text = text, Holds = store.Holds });
    }

    private static void Draw(GameObject on, Mesh mesh, Material material)
    {
        on.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = on.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    /// <summary>The game's own shader for plain colours can be told not to care what is in front of it. So can its letters.</summary>
    private static void MakeMaterials()
    {
        _inside = SeenThroughAll(_color);
        _edges = SeenThroughAll(_color);
        _text = new Material(HandReticle.main.compTextHand.font.material) { renderQueue = (int)RenderQueue.Overlay + 1 };
        _text.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
        if (!_box)
        {
            _box = Shape(LockerBox.Sides, MeshTopology.Triangles);
            _frame = Shape(LockerBox.Edges, MeshTopology.Lines);
        }
    }

    private static Material SeenThroughAll(Color color)
    {
        Material material = Markers.SolidMaterial(color);
        material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        material.SetInt("_Cull", (int)CullMode.Off);
        material.SetInt("_ZWrite", 0);
        material.SetInt("_ZTest", (int)CompareFunction.Always);
        material.renderQueue = (int)RenderQueue.Overlay;
        return material;
    }

    private static Mesh Shape(int[] indices, MeshTopology topology)
    {
        var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, vertices = LockerBox.Corners };
        mesh.SetIndices(indices, topology, 0);
        mesh.RecalculateBounds();
        return mesh;
    }
}

/// <summary>A box one metre wide around its middle: its corners, and which of them make its sides and edges.</summary>
internal static class LockerBox
{
    // Corner number: 1 for right, 2 for top, 4 for back.
    internal static readonly Vector3[] Corners =
    {
        new(-0.5f, -0.5f, -0.5f), new(0.5f, -0.5f, -0.5f), new(-0.5f, 0.5f, -0.5f), new(0.5f, 0.5f, -0.5f),
        new(-0.5f, -0.5f, 0.5f), new(0.5f, -0.5f, 0.5f), new(-0.5f, 0.5f, 0.5f), new(0.5f, 0.5f, 0.5f),
    };

    /// <summary>Two triangles for each side. They are seen from both sides, so it doesn't matter which way they turn.</summary>
    internal static readonly int[] Sides =
    {
        0, 1, 3, 0, 3, 2, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 3, 7, 1, 7, 5,
    };

    internal static readonly int[] Edges = { 0, 1, 2, 3, 4, 5, 6, 7, 0, 2, 1, 3, 4, 6, 5, 7, 0, 4, 1, 5, 2, 6, 3, 7 };
}
