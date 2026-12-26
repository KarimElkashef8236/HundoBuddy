using TMPro;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// The folded table that stands in the ship: two halves on a frame with wheels, two bats on hooks, and a small sign.
/// Built from plain shapes in the ship's own kind of material, so the ship's light falls on it, also in an alarm. It has
/// no colliders, so nobody bumps into it and nothing can be built against it by mistake.
/// </summary>
internal sealed class FoldedTable
{
    // Metres, from the middle of its back edge on the floor: x along the wall, y up, z into the room.
    internal const float Width = 1.53f, Height = 1.50f, Depth = 0.40f;

    private const float HalfWide = 1.525f, HalfHigh = 1.28f, HalfMiddle = 0.86f, HalfThick = 0.025f, FrontZ = 0.29f, BackZ = 0.11f;
    private const float FoldTime = 0.5f, SignUnit = 0.001f;

    /// <summary>The middle of each bat's handle, which is where a hand reaches for it.</summary>
    private static readonly Vector3[] OnTable = { new(-0.34f, 0.93f, 0.345f), new(0.34f, 0.93f, 0.345f) };

    // Beside the sign over the doorway, for a ship in which there is no wall left for the table.
    private static readonly Vector3[] BesideSign = { new(-0.62f, 1.78f, 0.05f), new(0.62f, 1.78f, 0.05f) };

    private readonly GameObject _root;
    private readonly Transform _halves;
    private readonly Transform[] _bats = new Transform[2];
    private readonly Material _steel, _top, _line, _red, _black, _wood;
    private readonly TextMeshProUGUI _title, _words;
    private float _folded = 1f;
    private bool _isOpen;

    /// <param name="place">In the ship.</param>
    /// <param name="isSignOnly">No room for the table itself.</param>
    /// <param name="letters">Whose font the sign gets. Null: no sign.</param>
    public FoldedTable(Transform ship, Vector3 place, Quaternion turn, bool isSignOnly, TextMeshProUGUI letters)
    {
        _root = new GameObject("HundoBuddy folded table");
        _root.transform.SetParent(ship, false);
        _root.transform.localPosition = place;
        _root.transform.localRotation = turn;
        _steel = Lit(new Color(0.30f, 0.33f, 0.36f));
        _top = Lit(new Color(0.05f, 0.20f, 0.27f));
        _line = Lit(new Color(0.85f, 0.88f, 0.88f));
        _red = Lit(new Color(0.60f, 0.06f, 0.05f));
        _black = Lit(new Color(0.03f, 0.03f, 0.035f));
        _wood = Lit(new Color(0.55f, 0.36f, 0.18f));
        if (!isSignOnly)
        {
            AddFrame();
            _halves = AddHalves();
        }
        Vector3[] bats = isSignOnly ? BesideSign : OnTable;
        for (int i = 0; i < 2; i++)
        {
            _bats[i] = AddBat(bats[i]);
        }
        if (letters)
        {
            _title = AddSign(new Vector3(0f, isSignOnly ? 2.02f : 1.72f, 0.06f), letters, out _words);
        }
        _root.AddComponent<SkyApplier>().renderers = _root.GetComponentsInChildren<Renderer>(true);
    }

    /// <summary>It goes with the ship.</summary>
    public bool Exists => _root;

    /// <summary>How far this place in the world is from the nearest bat that hangs there, in metres.</summary>
    public float DistanceToBat(Vector3 place)
    {
        float nearest = float.MaxValue;
        foreach (Transform bat in _bats)
        {
            if (bat && bat.gameObject.activeSelf)
            {
                nearest = Mathf.Min(nearest, (bat.position - place).magnitude);
            }
        }
        return nearest;
    }

    /// <param name="taken">How many are in somebody's hand.</param>
    public void ShowBats(int taken)
    {
        _bats[0].gameObject.SetActive(taken < 1);
        _bats[1].gameObject.SetActive(taken < 2);
    }

    /// <summary>The halves go where the table is, or come back.</summary>
    public void Unfold(bool isOpen) => _isOpen = isOpen;

    public void Tick(float seconds)
    {
        float goal = _isOpen ? 0f : 1f;
        if (!_halves || _folded == goal)
        {
            return;
        }
        _folded = Mathf.MoveTowards(_folded, goal, seconds / FoldTime);
        float share = _folded * _folded * (3f - 2f * _folded);
        _halves.localScale = new Vector3(1f, share, 1f);
        _halves.gameObject.SetActive(_folded > 0f);
    }

    /// <summary>The second line of the sign. The names in it are the players' own.</summary>
    public void Say(string words)
    {
        if (_words && _words.text != words)
        {
            _words.text = words;
        }
    }

    public void Remove()
    {
        if (_root)
        {
            Object.Destroy(_root);
        }
        foreach (Material look in new[] { _steel, _top, _line, _red, _black, _wood })
        {
            Object.Destroy(look);
        }
    }

    // ---------- Building ----------

    private void AddFrame()
    {
        Transform root = _root.transform;
        for (int side = -1; side <= 1; side += 2)
        {
            Shape(PrimitiveType.Cube, root, new Vector3(side * 0.55f, 0.13f, Depth / 2f), new Vector3(0.05f, 0.04f, 0.36f), _steel);
            Shape(PrimitiveType.Cube, root, new Vector3(side * 0.55f, 0.65f, Depth / 2f), new Vector3(0.04f, 1.04f, 0.05f), _steel);
            for (int end = -1; end <= 1; end += 2)
            {
                Transform wheel = Shape(PrimitiveType.Cylinder, root, new Vector3(side * 0.55f, 0.055f, Depth / 2f + end * 0.14f),
                    new Vector3(0.11f, 0.015f, 0.11f), _black);
                wheel.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
        }
        Shape(PrimitiveType.Cube, root, new Vector3(0f, 0.13f, Depth / 2f), new Vector3(1.10f, 0.04f, 0.04f), _steel);
        Shape(PrimitiveType.Cube, root, new Vector3(0f, 1.15f, Depth / 2f), new Vector3(1.10f, 0.04f, 0.04f), _steel);
    }

    /// <summary>Hung from the top edge of the lower rim, so that they sink into the frame when the table is taken out.</summary>
    private Transform AddHalves()
    {
        const float rim = 0.02f, thin = 0.002f, bottom = HalfMiddle - HalfHigh / 2f;
        Transform halves = new GameObject("Halves").transform;
        halves.SetParent(_root.transform, false);
        halves.localPosition = new Vector3(0f, bottom, 0f);
        const float middle = HalfHigh / 2f, face = FrontZ + HalfThick / 2f;
        Shape(PrimitiveType.Cube, halves, new Vector3(0f, middle, BackZ), new Vector3(HalfWide, HalfHigh, HalfThick), _top);
        Shape(PrimitiveType.Cube, halves, new Vector3(0f, middle, FrontZ), new Vector3(HalfWide, HalfHigh, HalfThick), _top);
        Shape(PrimitiveType.Cube, halves, new Vector3(0f, HalfHigh - rim / 2f, face), new Vector3(HalfWide, rim, thin), _line);
        Shape(PrimitiveType.Cube, halves, new Vector3(0f, middle, face), new Vector3(0.006f, HalfHigh, thin), _line);
        for (int side = -1; side <= 1; side += 2)
        {
            Shape(PrimitiveType.Cube, halves, new Vector3(side * (HalfWide - rim) / 2f, middle, face), new Vector3(rim, HalfHigh, thin), _line);
        }
        return halves;
    }

    /// <summary>Its own middle is the middle of the handle, with the tip up and the red side into the room.</summary>
    private Transform AddBat(Vector3 place)
    {
        Transform bat = new GameObject("Bat").transform;
        bat.SetParent(_root.transform, false);
        bat.localPosition = place;
        bat.localRotation = Quaternion.Euler(0f, 0f, place.x > 0f ? -8f : 8f);
        Shape(PrimitiveType.Cube, bat, Vector3.zero, new Vector3(0.030f, 0.10f, 0.024f), _wood);
        Blade(bat, 0f, new Vector3(0.152f, 0.0035f, 0.160f), _wood);
        Blade(bat, 0.005f, new Vector3(0.147f, 0.002f, 0.155f), _red);
        Blade(bat, -0.005f, new Vector3(0.147f, 0.002f, 0.155f), _black);
        return bat;
    }

    private static void Blade(Transform bat, float z, Vector3 size, Material look) =>
        Shape(PrimitiveType.Cylinder, bat, new Vector3(0f, 0.11f, z), size, look).localRotation = Quaternion.Euler(90f, 0f, 0f);

    private static Transform Shape(PrimitiveType type, Transform parent, Vector3 place, Vector3 size, Material look)
    {
        GameObject shape = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(shape.GetComponent<Collider>()); // At once, or you would bump into it for a moment.
        shape.transform.SetParent(parent, false);
        shape.transform.localPosition = place;
        shape.transform.localScale = size;
        shape.GetComponent<Renderer>().sharedMaterial = look;
        return shape.transform;
    }

    /// <summary>The look of nearly everything in the game. Plain colour when this version doesn't have it.</summary>
    private static Material Lit(Color color)
    {
        Shader shader = Shader.Find("MarmosetUBER");
        return shader ? new Material(shader) { color = color, hideFlags = HideFlags.HideAndDontSave } : Markers.SolidMaterial(color);
    }

    private TextMeshProUGUI AddSign(Vector3 place, TextMeshProUGUI letters, out TextMeshProUGUI words)
    {
        var made = new GameObject("Sign", typeof(RectTransform), typeof(Canvas));
        made.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace; // Without a raycaster the laser goes through it.
        Transform sign = made.transform;
        sign.SetParent(_root.transform, false);
        sign.localPosition = place;
        sign.localRotation = Quaternion.Euler(0f, 180f, 0f); // A canvas is read from behind.
        sign.localScale = Vector3.one * SignUnit;
        ((RectTransform)sign).sizeDelta = new Vector2(1000f, 260f);
        TextMeshProUGUI title = Line("Title", sign, letters, 45f, 110f);
        title.text = "Table tennis";
        words = Line("Words", sign, letters, -65f, 62f);
        words.text = "";
        return title;
    }

    private static TextMeshProUGUI Line(string name, Transform sign, TextMeshProUGUI letters, float y, float size)
    {
        TextMeshProUGUI line = OutsideScreen.AddText(name, sign, letters);
        line.rectTransform.anchoredPosition = new Vector2(0f, y);
        line.rectTransform.sizeDelta = new Vector2(1500f, size * 1.4f);
        line.fontSize = size;
        line.alignment = TextAlignmentOptions.Center;
        line.richText = false; // There are names on it.
        line.color = new Color(0.72f, 0.92f, 0.96f);
        return line;
    }
}
