using HundoBuddy.Art;
using UnityEngine;
using UnityEngine.Rendering;

namespace HundoBuddy;

/// <summary>
/// The little figures on the Seaglide's map and in the hologram of the ship, the "look here" pin and the lumps of foam.
/// They are drawn in one plain colour. Their shade lies in the corners of the shapes, as the plain look knows no light.
///
/// Until they have been read, and if that ever fails, Make gives nothing, and whoever asked shows a ball as before.
/// </summary>
internal static class Figures
{
    // Parts of the model. All of them look to +z. How they are placed and how large they are, see art/models/smallparts.py.
    public const string Model = "smallparts";
    public const string Cyclops = "Cyclops", Seamoth = "Seamoth", Prawn = "Prawn", Swimming = "Swimming", Standing = "Standing", Pin = "Pin", Foam = "Foam";

    /// <summary>How long, or for those that stand how high, the real ones are, in metres. The figures measure 1.</summary>
    public const float CyclopsLength = 54f, SeamothLength = 4.03f, PrawnHeight = 4.51f, PersonHeight = 1.8f;

    /// <summary>How high the eyes of the standing figure are above its middle, for a height of 1.</summary>
    public const float Eyes = 0.436f;

    private static bool _areReady;

    /// <summary>Has them read ahead of time. Asking again costs nothing.</summary>
    public static void Want() => ModelStock.Want(Model);

    public static bool AreReady => _areReady || (_areReady = ModelStock.IsReady(Model));

    /// <summary>One figure. Null while they aren't ready.</summary>
    /// <param name="look">From Look below, or the figure may show its back through its front.</param>
    public static Transform Make(string figure, Transform parent, Material look)
    {
        Mesh shape = AreReady ? ModelStock.ShapeOf(Model, figure) : null;
        if (!shape)
        {
            return null;
        }
        var made = new GameObject(figure);
        made.transform.SetParent(parent, false);
        made.AddComponent<MeshFilter>().sharedMesh = shape;
        GlideMapGround.Plain(made.AddComponent<MeshRenderer>(), look);
        return made.transform;
    }

    /// <summary>
    /// The plain look, set up so that near parts hide far ones, whichever is drawn first. A ball needs no such thing. Both
    /// sides are drawn, because the arrow on the map is open to one side.
    /// </summary>
    public static Material Look(Color color)
    {
        Material look = Markers.SolidMaterial(color);
        look.SetInt("_SrcBlend", (int)BlendMode.One);
        look.SetInt("_DstBlend", (int)BlendMode.Zero);
        look.SetInt("_ZWrite", 1);
        look.SetInt("_ZTest", (int)CompareFunction.LessEqual);
        look.SetInt("_Cull", (int)CullMode.Off);
        return look;
    }

    /// <summary>Which figure a parked vehicle is.</summary>
    public static string Of(bool suit) => suit ? Prawn : Seamoth;

    /// <summary>How large a vehicle's figure has to be to fit a place where one metre is that long.</summary>
    public static float Size(bool suit, float metre) => (suit ? PrawnHeight : SeamothLength) * metre;
}
