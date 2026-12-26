using System;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// A small screen at the helm that shows how much water is left behind, below or above the Cyclops.
///
/// From the helm you only see ahead, and the stern is fifty metres behind you. The game's own sensors beep near the sea
/// floor, but say nothing about wrecks and bases, nor how far away anything is. This screen lights up by itself when the
/// ship really moves that way, and goes out when it stops. There is nothing to press.
///
/// It hangs right of the window, where the game's health display hangs on the left. Everything is worked out in your own
/// game from how the ship moves, so a friend beside you sees it too, and somewhere else aboard it costs nothing.
///
/// With OutsidePicture it also shows a live picture (see OutsideCamera), as long as that doesn't make your view stutter
/// (see PictureBudget).
/// </summary>
internal static class OutsideScreen
{
    // In the ship's axes, where the bow is at negative z and the pilot's right at negative x.
    internal static readonly Vector3 Place = new(-1.006f, 0.498f, -25.278f);
    internal static readonly Vector3 Eyes = new(-0.05f, 1.09f, -23.66f);

    private const float Width = 420f, Height = 236f, UnitSize = 0.001f, Band = 54f;
    private const float Near = 3.5f;          // How close your eyes have to be to it.
    private const float LooksWithin = 0.643f; // The cosine of 50 degrees.
    private const float TooOld = 1f;          // A picture from a second ago says nothing about now.
    private const float LookAgain = 0.5f;
    private const string PictureOff = "The outside picture is off, so your view stays smooth. The distance stays.";

    private static readonly Color Edge = new(0.3f, 0.8f, 1f, 0.7f);
    private static readonly ShipMotion Motion = new();
    private static readonly WayWatch Ways = new();
    private static readonly PictureBudget Budget = new();

    private static ConfigEntry<bool> _on, _withPicture;
    private static SubRoot _ship, _helm;
    private static Rigidbody _body;
    private static SeaAround _sea;
    private static bool _bySteps, _lit, _failed, _noPicture;
    private static float _nextLook, _drawnAt;

    private static GameObject _glass, _lines;
    private static RawImage _picture;
    private static Image _band;
    private static TextMeshProUGUI _name, _metres;
    private static string _shownText;
    private static OutsideWay _shownWay;
    private static int _shownMetres;
    private static bool _shownPicture;

    public static void Bind(ConfigFile config)
    {
        _on = config.Bind("Cyclops", "OutsideScreen", true,
            "When the Cyclops backs up, or sinks or rises towards something, a small screen lights up right of the helm's window "
            + "and shows how many metres are left.");
        _withPicture = config.Bind("Cyclops", "OutsidePicture", true,
            "Also show a live picture of the water behind, below or above the Cyclops on that screen. It takes some computing "
            + "power and turns itself off if your view would stutter.");
    }

    /// <summary>Whether it takes pictures now. Two screens doing that at once would be too much.</summary>
    public static bool ShowsPicture => _glass && _glass.activeSelf && _shownPicture;

    public static void Register()
    {
    }

    public static void Tick()
    {
        SubRoot ship = _on.Value ? ShipLife.Aboard() : null;
        // By reference, because a ship that was destroyed counts as null, and the camera doesn't go down with it.
        if (!ReferenceEquals(ship, _ship) || (ship && !_failed && !_glass))
        {
            Reset();
            if (ship)
            {
                Board(ship);
            }
        }
        if (!ship || _failed)
        {
            return;
        }
        SubRoot helm = HelmControls.Steering();
        if (helm != _helm)
        {
            _helm = helm;
            if (helm)
            {
                Budget.TryAgain();
            }
        }
        // Only for whoever is at the helm or beside it. Looking through the outside cameras, your eyes are out of the ship.
        if (!ShipLife.EyesIn(ship, out Vector3 eyes) || (eyes - Place).sqrMagnitude > Near * Near || eyes.z < Place.z
            || HelmCameras.Open)
        {
            Motion.Clear();
            Ways.Clear();
            GoDark();
            return;
        }
        OutsideWay way = Watch(ship);
        if (way == OutsideWay.None)
        {
            GoDark();
            return;
        }
        if (_sea == null || _sea.Way != way)
        {
            _sea = new SeaAround(ship, way);
            _lit = false;
            _drawnAt = float.NegativeInfinity;
        }
        _sea.Tick(Time.time);
        float clear = _sea.Clear;
        _lit = OutsideView.Lit(_lit, way, _sea.Looked && !_sea.Unknown, clear);
        if (!_lit)
        {
            Budget.Rest(Time.unscaledDeltaTime);
            Show(false);
            return;
        }
        Show(true);
        ShowMetres(way, clear);
        ShowPicture(way);
    }

    public static void Reset()
    {
        OutsideCamera.Remove();
        if (_glass)
        {
            UnityEngine.Object.Destroy(_glass);
        }
        _glass = _lines = null;
        _picture = null;
        _band = null;
        _name = _metres = null;
        _ship = _helm = null;
        _body = null;
        _sea = null;
        _lit = _failed = _noPicture = false;
        Motion.Clear();
        Ways.Clear();
    }

    private static void Board(SubRoot ship)
    {
        _ship = ship;
        _body = ship.GetComponent<Rigidbody>();
        _nextLook = 0f;
        _drawnAt = float.NegativeInfinity;
        Budget.TryAgain();
        _failed = !Build(ship);
    }

    /// <summary>Which way the ship really moves, from its place. Its own speed is always zero in a passenger's game.</summary>
    private static OutsideWay Watch(SubRoot ship)
    {
        if (Time.time >= _nextLook)
        {
            _nextLook = Time.time + LookAgain;
            bool bySteps = ShipFeel.MovesBySteps(ship, _body);
            if (bySteps != _bySteps)
            {
                _bySteps = bySteps;
                Motion.Clear(); // The two clocks differ a little.
            }
        }
        Transform hull = ship.transform;
        Motion.Tick(_bySteps ? Time.fixedTime : Time.time, hull.position, hull.right, hull.up, hull.forward);
        return Ways.Tick(Motion.Velocity, Time.deltaTime);
    }

    private static void GoDark()
    {
        _sea = null;
        _lit = false;
        Budget.Rest(Time.unscaledDeltaTime);
        Show(false);
    }

    private static void Show(bool lit)
    {
        if (_glass.activeSelf != lit)
        {
            _glass.SetActive(lit);
            _shownMetres = -1;
        }
    }

    // ---------- The metres ----------

    private static void ShowMetres(OutsideWay way, float clear)
    {
        if (way != _shownWay)
        {
            _shownWay = way;
            _shownMetres = -1;
            _name.text = OutsideView.Name(way);
        }
        string text = "...";
        Color colour = Color.white;
        if (_sea.Unknown)
        {
            text = "not loaded";
        }
        else if (_sea.Looked)
        {
            _shownMetres = OutsideView.Metres(clear, _shownMetres);
            text = OutsideView.Text(_shownMetres);
            colour = OutsideView.Colour(_shownMetres);
        }
        if (!ReferenceEquals(text, _shownText))
        {
            _shownText = text;
            _metres.text = text;
            _metres.color = colour;
        }
    }

    // ---------- The picture ----------

    private static void ShowPicture(OutsideWay way)
    {
        float lastFrame = Time.unscaledDeltaTime, shouldTake = FrameTime();
        if (!_withPicture.Value || _noPicture || !HelmControls.HandsFree() || !LooksAtIt())
        {
            Budget.Rest(lastFrame);
        }
        else
        {
            bool stopped = Budget.Stopped != null;
            if (Budget.Frame(lastFrame, shouldTake))
            {
                Draw(way, shouldTake);
            }
            if (!stopped && Budget.Stopped != null)
            {
                TurnOff();
            }
        }
        Texture picture = _withPicture.Value && Time.unscaledTime - _drawnAt < TooOld ? OutsideCamera.Picture : null;
        bool shown = picture;
        if (shown)
        {
            _picture.texture = picture;
            _picture.uvRect = way == OutsideWay.Astern ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f);
        }
        if (shown != _shownPicture)
        {
            _shownPicture = shown;
            LayOut(shown);
        }
        bool lines = shown && way == OutsideWay.Astern;
        if (_lines.activeSelf != lines)
        {
            _lines.SetActive(lines);
        }
    }

    /// <summary>The metres don't need the picture, so whatever goes wrong with it stays here.</summary>
    private static void Draw(OutsideWay way, float shouldTake)
    {
        try
        {
            float took = OutsideCamera.Draw(_ship, way);
            if (took >= 0f)
            {
                _drawnAt = Time.unscaledTime;
                Budget.Drew(took / 1000f, shouldTake);
                return;
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("outside-picture", "The outside screen can't draw its picture. The distance stays. " + e);
        }
        _noPicture = true;
        OutsideCamera.Remove();
    }

    /// <summary>At most twice before the game is started again, because the budget gives it only one more try.</summary>
    private static void TurnOff()
    {
        OutsideCamera.Remove();
        GameMessages.Show(PictureOff, PictureOff + " Reason: " + Budget.Stopped + ". Pictures drawn: " + OutsideCamera.Drawn + ".");
    }

    /// <summary>How long a frame of this headset takes, or 0 on a monitor or when the headset doesn't say.</summary>
    internal static float FrameTime()
    {
        float rate = XRSettings.enabled ? XRDevice.refreshRate : 0f;
        return rate >= 30f && rate <= 500f ? 1f / rate : 0f;
    }

    private static bool LooksAtIt()
    {
        Transform eyes = MainCamera.camera.transform;
        return Vector3.Dot(eyes.forward, (_glass.transform.position - eyes.position).normalized) > LooksWithin;
    }

    // ---------- Building ----------

    private static bool Build(SubRoot ship)
    {
        CyclopsHelmHUDManager helm = ship.GetComponentInChildren<CyclopsHelmHUDManager>(true);
        TextMeshProUGUI letters = helm ? helm.depthText : null;
        if (!letters)
        {
            Plugin.LogOnce("outside-screen", "This Cyclops's helm isn't as expected, so it has no outside screen.");
            return false;
        }
        _glass = new GameObject("HundoBuddy outside screen", typeof(RectTransform), typeof(Canvas));
        _glass.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace; // Without a raycaster the laser goes through it.
        Transform root = _glass.transform;
        root.SetParent(ship.transform, false);
        root.localPosition = Place;
        root.localRotation = Quaternion.LookRotation(Place - Eyes, Vector3.up);
        root.localScale = Vector3.one * UnitSize;
        ((RectTransform)root).sizeDelta = new Vector2(Width, Height);

        Add<Image>("Back", root, Vector2.zero, new Vector2(Width, Height)).color = new Color(0.01f, 0.05f, 0.08f, 0.85f);
        _picture = Add<RawImage>("Picture", root, Vector2.zero, new Vector2(Width, Height));
        AddLines(root);
        _band = Add<Image>("Band", root, new Vector2(0f, (Band - Height) / 2f), new Vector2(Width, Band));
        _band.color = new Color(0f, 0.03f, 0.05f, 0.7f);
        _name = AddText("Where", root, letters);
        _metres = AddText("Metres", root, letters);
        AddEdge(root);

        _shownText = null;
        _shownWay = OutsideWay.None;
        _shownMetres = -1;
        _shownPicture = false;
        LayOut(false);
        _glass.SetActive(false);
        return true;
    }

    /// <summary>A thin line around it, in the colour of the helm's own displays. Without it the picture looks like a hole in the window.</summary>
    private static void AddEdge(Transform root)
    {
        const float thick = 3f;
        for (int side = -1; side <= 1; side += 2)
        {
            Add<Image>("Edge", root, new Vector2(side * Width / 2f, 0f), new Vector2(thick, Height + thick)).color = Edge;
            Add<Image>("Edge", root, new Vector2(0f, side * Height / 2f), new Vector2(Width + thick, thick)).color = Edge;
        }
    }

    /// <summary>With a picture the words go under it, small. Without one they fill the screen.</summary>
    private static void LayOut(bool picture)
    {
        _picture.enabled = picture;
        _band.enabled = picture;
        const float under = (Band - Height) / 2f;
        SetText(_name, picture ? under : 62f, picture ? 32f : 40f, picture ? TextAlignmentOptions.Left : TextAlignmentOptions.Center);
        SetText(_metres, picture ? under : -22f, picture ? 40f : 84f, picture ? TextAlignmentOptions.Right : TextAlignmentOptions.Center);
    }

    private static void SetText(TextMeshProUGUI text, float y, float size, TextAlignmentOptions alignment)
    {
        text.rectTransform.anchoredPosition = new Vector2(0f, y);
        text.rectTransform.sizeDelta = new Vector2(Width - 32f, size * 1.4f);
        text.fontSize = size;
        text.alignment = alignment;
    }

    /// <summary>
    /// Thin lines behind the stern: how wide the ship is at its widest, on the level of the keel, and where 10 and 20
    /// metres are. Like those of a car's rear camera.
    /// </summary>
    private static void AddLines(Transform root)
    {
        _lines = new GameObject("Lines", typeof(RectTransform));
        _lines.transform.SetParent(root, false);
        foreach (OutsideView.Line line in OutsideView.SternLines(OutsideCamera.PoseOf(OutsideWay.Astern), Width / Height))
        {
            // The picture is mirrored, so these are too.
            Vector2 from = OnGlass(line.From), to = OnGlass(line.To);
            Vector2 along = to - from;
            Image image = Add<Image>("Line", _lines.transform, (from + to) / 2f, new Vector2(along.magnitude, 2f));
            image.color = new Color(1f, 1f, 1f, 0.4f);
            image.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg);
        }
        _lines.SetActive(false);
    }

    private static Vector2 OnGlass(Vector2 inPicture) => new(-inPicture.x * Width / 2f, inPicture.y * Height / 2f);

    internal static TextMeshProUGUI AddText(string name, Transform root, TextMeshProUGUI like)
    {
        TextMeshProUGUI text = Add<TextMeshProUGUI>(name, root, Vector2.zero, Vector2.one);
        text.font = like.font;
        text.fontSharedMaterial = like.fontSharedMaterial;
        text.enableWordWrapping = false;
        return text;
    }

    internal static T Add<T>(string name, Transform parent, Vector2 at, Vector2 size) where T : Graphic
    {
        var made = new GameObject(name, typeof(RectTransform));
        var place = (RectTransform)made.transform;
        place.SetParent(parent, false);
        place.anchoredPosition = at;
        place.sizeDelta = size;
        T graphic = made.AddComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }
}
