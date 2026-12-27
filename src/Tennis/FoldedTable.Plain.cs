using HundoBuddy.Art;
using TMPro;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// The folded table from plain shapes in the ship's own kind of material, for when the model can't be loaded: two halves on
/// a frame with wheels, two bats on hooks, and a sign. Without cues: there is no pool without its models.
/// </summary>
internal sealed partial class FoldedTable
{
    private const float HalfWide = 1.525f, HalfHigh = 1.28f, HalfMiddle = 0.86f, HalfThick = 0.025f, FrontZ = 0.29f, BackZ = 0.11f;

    // Metres over the floor. The second one is for a ship in which there is no wall left for the table.
    private const float PlainSign = 1.72f, PlainSignOverDoor = 2.02f;

    // From the middle of the sign to the middle of a bat's handle. They don't hang on the table, which rolls away.
    private const float BatAside = 0.62f, BatUnder = 0.10f, BatUnderDoorSign = 0.24f;

    private Material _steel, _top, _line, _red, _black, _wood;
    private Material[] _plainLooks = { };

    private void BuildPlain(bool isSignOnly, TextMeshProUGUI letters)
    {
        _steel = Lit(new Color(0.30f, 0.33f, 0.36f));
        _top = Lit(new Color(0.05f, 0.20f, 0.27f));
        _line = Lit(new Color(0.85f, 0.88f, 0.88f));
        _red = Lit(new Color(0.60f, 0.06f, 0.05f));
        _black = Lit(new Color(0.03f, 0.03f, 0.035f));
        _wood = Lit(new Color(0.55f, 0.36f, 0.18f));
        _plainLooks = new[] { _steel, _top, _line, _red, _black, _wood };
        if (!isSignOnly)
        {
            _table = new GameObject("Table").transform;
            _table.SetParent(_root.transform, false);
            AddFrame();
            AddHalves();
        }
        float sign = isSignOnly ? PlainSignOverDoor : PlainSign;
        for (int i = 0; i < 2; i++)
        {
            _bats[i] = AddBat(new Vector3(i == 0 ? -BatAside : BatAside, sign - (isSignOnly ? BatUnderDoorSign : BatUnder), 0.05f));
        }
        if (letters)
        {
            Transform canvas = AddCanvas(_root.transform, new Vector3(0f, sign, 0.06f));
            Line("Title", canvas, letters, 45f, 110f).text = "Table tennis";
            _words = Line("Words", canvas, letters, -65f, 62f);
        }
        PlaceLight.FallOn(_root, _root.GetComponentsInChildren<Renderer>(true));
    }

    private void AddFrame()
    {
        Transform root = _table;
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

    private void AddHalves()
    {
        const float rim = 0.02f, thin = 0.002f, face = FrontZ + HalfThick / 2f;
        Shape(PrimitiveType.Cube, _table, new Vector3(0f, HalfMiddle, BackZ), new Vector3(HalfWide, HalfHigh, HalfThick), _top);
        Shape(PrimitiveType.Cube, _table, new Vector3(0f, HalfMiddle, FrontZ), new Vector3(HalfWide, HalfHigh, HalfThick), _top);
        Shape(PrimitiveType.Cube, _table, new Vector3(0f, HalfMiddle + (HalfHigh - rim) / 2f, face), new Vector3(HalfWide, rim, thin), _line);
        Shape(PrimitiveType.Cube, _table, new Vector3(0f, HalfMiddle, face), new Vector3(0.006f, HalfHigh, thin), _line);
        for (int side = -1; side <= 1; side += 2)
        {
            Shape(PrimitiveType.Cube, _table, new Vector3(side * (HalfWide - rim) / 2f, HalfMiddle, face), new Vector3(rim, HalfHigh, thin), _line);
        }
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
}
