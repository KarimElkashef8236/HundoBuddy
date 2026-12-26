using TMPro;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The speed lever as you see it: a post beside the wheel with a lever on top, and a small sign for each of its places.
/// Made from simple shapes, because no game files may be copied, and lit like everything else in the ship. It has nothing
/// to bump into, so it is never in anybody's way.
/// </summary>
internal sealed class LeverLook
{
    // In the ship's axes, in metres.
    private static float _floor = -0.6f;
    private static float _postWide = 0.05f, _footWide = 0.14f, _footHigh = 0.02f;
    private static float _drumWide = 0.13f, _drumThick = 0.055f;
    private static float _armWide = 0.016f, _knob = 0.05f;
    private static float _signsOut = 0.165f, _signsAside = 0.045f; // From the pivot, and towards the pilot.
    private static Vector3 _readFrom = new(0.15f, 1.1f, -23.7f);  // Between the pilot's eyes and those of somebody behind it.
    private static float _unit = 0.0005f, _letters = 34f, _signHigh = 44f, _signWide = 190f;

    private static Color _metal = new(0.2f, 0.21f, 0.23f), _brass = new(0.72f, 0.52f, 0.2f), _red = new(0.7f, 0.07f, 0.05f);
    private static Color _dim = new(0.62f, 0.68f, 0.72f, 0.75f), _lit = new(1f, 0.82f, 0.35f, 1f);
    private static Color _card = new(0.01f, 0.03f, 0.05f, 0.8f);

    private readonly GameObject _root;
    private readonly Transform _arm;
    private readonly TextMeshProUGUI[] _signs = new TextMeshProUGUI[(int)SpeedOrder.Flank + 1];
    private readonly Material _metalLook, _brassLook, _redLook, _cardLook;

    /// <param name="letters">A text of the ship's own displays, whose letters the signs use. Without one there are no signs.</param>
    public LeverLook(SubRoot ship, TextMeshProUGUI letters)
    {
        _metalLook = Lit(_metal);
        _brassLook = Lit(_brass);
        _redLook = Lit(_red);
        _cardLook = Markers.SolidMaterial(_card);
        _cardLook.renderQueue = 2999; // Before the text, which would otherwise be behind it now and then.

        _root = new GameObject("HundoBuddySpeedLever");
        _root.transform.SetParent(ship.transform, false);
        _root.transform.localPosition = LeverRules.Pivot;
        float down = LeverRules.Pivot.y - _floor;
        Transform root = _root.transform;
        var shapes = new[]
        {
            Shape(PrimitiveType.Cylinder, root, new Vector3(0f, _footHigh * 0.5f - down, 0f), new Vector3(_footWide, _footHigh * 0.5f, _footWide), _metalLook),
            Shape(PrimitiveType.Cylinder, root, new Vector3(0f, -down * 0.5f, 0f), new Vector3(_postWide, down * 0.5f, _postWide), _metalLook),
            Shape(PrimitiveType.Cylinder, root, Vector3.zero, new Vector3(_drumWide, _drumThick * 0.5f, _drumWide), _brassLook),
            null, null,
        };
        shapes[2].transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        _arm = new GameObject("Arm").transform;
        _arm.SetParent(root, false);
        shapes[3] = Shape(PrimitiveType.Cylinder, _arm, new Vector3(0f, LeverRules.Arm * 0.5f, 0f), new Vector3(_armWide, LeverRules.Arm * 0.5f, _armWide), _brassLook);
        shapes[4] = Shape(PrimitiveType.Sphere, _arm, new Vector3(0f, LeverRules.Arm, 0f), Vector3.one * _knob, _redLook);
        _root.AddComponent<SkyApplier>().renderers = shapes; // The ship's own light falls on it.
        for (int i = 0; letters && i < _signs.Length; i++)
        {
            _signs[i] = Sign((SpeedOrder)i, letters);
        }
    }

    /// <summary>Whether it is still there. It goes with the ship.</summary>
    public bool Exists => _root;

    public Vector3 Place => _root.transform.position;

    public void Turn(float angle) => _arm.localRotation = Quaternion.Euler(-angle, 0f, 0f);

    /// <summary>Lights the sign of the place it is at.</summary>
    public void Light(SpeedOrder place)
    {
        for (int i = 0; i < _signs.Length; i++)
        {
            if (_signs[i])
            {
                _signs[i].color = i == (int)place ? _lit : _dim;
            }
        }
    }

    public void Remove()
    {
        Object.Destroy(_root);
        foreach (Material look in new[] { _metalLook, _brassLook, _redLook, _cardLook })
        {
            Object.Destroy(look);
        }
    }

    /// <summary>The look of nearly everything in the game. Plain colour when this version doesn't have it.</summary>
    private static Material Lit(Color color)
    {
        Shader shader = Shader.Find("MarmosetUBER");
        return shader ? new Material(shader) { color = color } : Markers.SolidMaterial(color);
    }

    private static Renderer Shape(PrimitiveType type, Transform parent, Vector3 place, Vector3 size, Material look)
    {
        GameObject shape = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(shape.GetComponent<Collider>()); // At once, or you would bump into it for a moment.
        shape.transform.SetParent(parent, false);
        shape.transform.localPosition = place;
        shape.transform.localScale = size;
        var renderer = shape.GetComponent<Renderer>();
        renderer.sharedMaterial = look;
        return renderer;
    }

    private TextMeshProUGUI Sign(SpeedOrder place, TextMeshProUGUI like)
    {
        var made = new GameObject("Sign", typeof(RectTransform), typeof(Canvas));
        made.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        made.transform.SetParent(_root.transform, false);
        made.transform.localScale = Vector3.one * _unit;
        Vector3 at = LeverRules.Way(LeverRules.AngleOf(place)) * _signsOut + Vector3.left * _signsAside;
        made.transform.localPosition = at;
        made.transform.localRotation = Quaternion.LookRotation(LeverRules.Pivot + at - _readFrom, Vector3.up);

        GameObject card = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(card.GetComponent<Collider>());
        card.transform.SetParent(made.transform, false);
        card.transform.localPosition = new Vector3(0f, 0f, 2f); // Just behind the text.
        card.transform.localScale = new Vector3(_signWide, _signHigh, 1f);
        var renderer = card.GetComponent<Renderer>();
        renderer.sharedMaterial = _cardLook;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        text.rectTransform.SetParent(made.transform, false);
        text.rectTransform.sizeDelta = new Vector2(_signWide, _signHigh);
        text.font = like.font;
        text.fontSharedMaterial = like.fontSharedMaterial;
        text.fontSize = _letters;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.richText = false;
        text.raycastTarget = false;
        text.text = LeverRules.Name(place).ToUpperInvariant();
        return text;
    }
}
