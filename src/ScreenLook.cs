using HundoBuddy.Art;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace HundoBuddy;

/// <summary>
/// One of the video screens, wherever it hangs: the part Screen of the model with the film on it and a standby lamp. All of
/// them share the same looks, so a new picture is there for all of them at once.
/// </summary>
internal sealed class ScreenLook
{
    /// <summary>
    /// When things are drawn. The film comes after the game's fog, which would swallow it, and in the halls before their walls.
    /// It covers nothing that is drawn after it, so the sheet right behind it does, and that comes before all of this.
    /// </summary>
    internal const int FilmOrder = 2966, SheetOrder = 2450, HallOrder = 2960;

    private static readonly Color Dark = new(0.010f, 0.012f, 0.014f), Standby = new(1f, 0.45f, 0.10f), Playing = new(0.95f, 0.97f, 1f);

    private static Material _film, _sheet, _standby, _playing;
    private static Texture _picture;
    private static float _bright = -1f;

    private readonly ModelThing _thing;
    private readonly Renderer _filmPart, _lampPart;
    private (bool HasFilm, bool HasPower)? _shows;

    private ScreenLook(ModelThing thing)
    {
        _thing = thing;
        Make();
        _filmPart = Dress("Picture", _film);
        _lampPart = Dress("Lamp", _standby);
        Dress("Behind", _sheet);
        Show(hasFilm: false, hasPower: true);
    }

    /// <summary>In the ship, lit by it. Only once the model is ready.</summary>
    public static ScreenLook InShip(Transform on) => new(ModelStock.Make(ScreenArm.Model, on, "Screen").LitByPlace());

    /// <summary>In a hall of the games, lit by that.</summary>
    public static ScreenLook InHall(Transform on, HallLight light) =>
        new(ModelStock.MakeInHall(ScreenArm.Model, on, light, HallOrder, "Screen"));

    public Transform Root => _thing.Root;

    /// <summary>Whether it is still there. It goes with what it hangs on.</summary>
    public bool Exists => _thing.Root;

    /// <summary>The middle of the picture, in the world.</summary>
    public Vector3 Middle => _thing.Root.TransformPoint(0f, 0f, -ScreenArm.Before);

    /// <summary>Half its width in the world, in metres.</summary>
    public float HalfWide => ScreenArm.Wide * 0.5f * _thing.Root.lossyScale.x;

    /// <param name="hasPower">Without it not even the standby lamp shines.</param>
    public void Show(bool hasFilm, bool hasPower)
    {
        if (_shows == (hasFilm, hasPower))
        {
            return;
        }
        _shows = (hasFilm, hasPower);
        _filmPart.enabled = hasFilm;
        _lampPart.enabled = hasPower || hasFilm;
        _lampPart.sharedMaterial = hasFilm ? _playing : _standby;
    }

    /// <summary>Gone in this very picture. Unity only takes it away at the end of the frame.</summary>
    public void Remove()
    {
        if (Exists)
        {
            _thing.Root.gameObject.SetActive(false);
        }
        _thing.Remove();
    }

    private Renderer Dress(string part, Material look)
    {
        var drawn = _thing.Find(part).GetComponent<MeshRenderer>();
        GlideMapGround.Plain(drawn, look);
        return drawn;
    }

    // ---------- What all of them share ----------

    /// <summary>The film on all screens.</summary>
    /// <param name="bright">1 is as bright as it comes.</param>
    public static void Film(Texture picture, float bright)
    {
        if (!_film)
        {
            return; // There is no screen yet.
        }
        if (!ReferenceEquals(picture, _picture))
        {
            _picture = picture;
            _film.mainTexture = picture;
        }
        if (bright != _bright)
        {
            _bright = bright;
            _film.color = new Color(bright, bright, bright, 1f);
        }
    }

    private static void Make()
    {
        if (_film)
        {
            return;
        }
        _picture = null;
        _bright = -1f;
        // The look of the game's flat displays: it takes no light and shows the colours as they are.
        _film = new Material(Graphic.defaultGraphicMaterial)
        {
            name = "HundoBuddy film", hideFlags = HideFlags.HideAndDontSave, renderQueue = FilmOrder,
        };
        _film.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual); // Displays leave that to their canvas.
        _sheet = Plain("sheet", Dark, SheetOrder);
        _standby = Plain("standby lamp", Standby, FilmOrder);
        _playing = Plain("lamp", Playing, FilmOrder);
    }

    private static Material Plain(string name, Color color, int order)
    {
        Material made = Markers.SolidMaterial(color);
        made.name = "HundoBuddy " + name;
        made.hideFlags = HideFlags.HideAndDontSave;
        made.renderQueue = order;
        made.SetInt("_SrcBlend", (int)BlendMode.One);
        made.SetInt("_DstBlend", (int)BlendMode.Zero);
        made.SetInt("_ZWrite", 1);
        made.SetInt("_Cull", (int)CullMode.Back);
        return made;
    }
}
