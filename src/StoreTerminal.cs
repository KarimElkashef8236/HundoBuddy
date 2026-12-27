using HundoBuddy.Art;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy;

/// <summary>
/// One of the three terminals as it hangs on its wall: the housing with its alcove and its big button, and what is on the
/// screen while nobody is near. The page with everything on it is only there once and goes to the terminal you stand at,
/// see StorePage. None of it is in anybody's way.
/// </summary>
internal sealed class StoreTerminal
{
    /// <summary>The model (art/models/terminal.py).</summary>
    public const string Model = "terminal";

    // How bright its lights are while nobody is near, how fast that changes, and how fast the button comes back out.
    private static float _asleep = 0.25f, _wakes = 4f, _back = 0.06f, _dip = 0.12f;

    private static readonly Color SlotColour = new(0.3f, 0.85f, 1f);
    private static readonly int GlowStrength = Shader.PropertyToID("_GlowStrength"), GlowStrengthNight = Shader.PropertyToID("_GlowStrengthNight");
    private static readonly MaterialPropertyBlock Block = new();

    public readonly TerminalPlace Place;

    /// <summary>The middle of the screen. Its axes are the terminal's: right, up, into the wall.</summary>
    public readonly Transform Root;

    /// <summary>Null when the housing can't be shown. Then only the screen hangs there.</summary>
    public readonly StoreAlcove Alcove;

    private readonly Transform _button;
    private readonly Vector3 _buttonHome;
    private readonly LightSheet _ring, _slot;
    private readonly Renderer[] _painted; // Whose light is painted on, so it has to be turned down separately.
    private readonly float _paintedGlow;
    private readonly GameObject _cover;
    private readonly CanvasGroup _coverFade;
    private readonly TextMeshProUGUI _full;
    private readonly RectTransform _bar;
    private readonly Image _barColour;
    private float _light = _asleep, _shownLight = -1f, _in, _dipsUntil, _fill = -1f;

    public StoreTerminal(SubRoot ship, TerminalPlace place)
    {
        Place = place;
        Root = new GameObject("HundoBuddyTerminal").transform;
        Root.SetParent(ship.transform, false);
        Root.localPosition = place.Middle;
        Root.localRotation = place.Turn;
        ModelThing thing = ModelStock.Make(Model, Root)?.LitByPlace();
        if (thing != null)
        {
            StandOnWall(thing, place.Gap);
            _button = thing.Find("Button");
            _buttonHome = _button.localPosition;
            _ring = new LightSheet(thing.Find("Ring"));
            _slot = new LightSheet(thing.Find("Slot"));
            _painted = System.Array.ConvertAll(new[] { "Alcove", "Plate", "Button", "ShutterUp", "ShutterDown" },
                name => thing.Find(name).GetComponent<Renderer>());
            _paintedGlow = _painted[0].sharedMaterial.GetFloat(GlowStrength);
            Alcove = new StoreAlcove(thing);
        }

        _cover = new GameObject("Cover", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        _cover.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        _coverFade = _cover.GetComponent<CanvasGroup>();
        Transform sheet = _cover.transform;
        sheet.SetParent(Root, false);
        sheet.localPosition = new Vector3(0f, 0f, 0.002f); // Behind the page, so that it is drawn first while the two fade.
        sheet.localScale = Vector3.one * HelmPadLayout.UnitSize;
        WallPanel.Box(sheet, new HelmPadLayout.Spot(0f, 0f, TerminalRules.Width, TerminalRules.Height), WallPanel.Paper);
        TextMeshProUGUI word = WallPanel.Text(sheet, new HelmPadLayout.Spot(0f, 170f, 1800f, 360f), 300f, TextAlignmentOptions.Center);
        word.text = "STORES";
        word.color = WallPanel.Faint;
        WallPanel.Box(sheet, new HelmPadLayout.Spot(0f, -90f, BarWidth + 16f, 66f), WallPanel.Rest);
        _barColour = WallPanel.Box(sheet, new HelmPadLayout.Spot(-BarWidth / 2f, -90f, BarWidth, 50f), WallPanel.Chosen);
        _bar = _barColour.rectTransform;
        _bar.pivot = new Vector2(0f, 0.5f);
        _full = WallPanel.Text(sheet, new HelmPadLayout.Spot(0f, -240f, 1800f, 150f), 110f, TextAlignmentOptions.Center);
        _full.color = WallPanel.Faint;
    }

    private const float BarWidth = 1000f;

    /// <summary>False once its ship is gone.</summary>
    public bool Exists => Root;

    public bool IsShown => Root.gameObject.activeSelf;

    /// <summary>The model has its feet at the farthest wall. They slide into each other for the nearer ones.</summary>
    private static void StandOnWall(ModelThing thing, float gap)
    {
        const float Farthest = 0.349f; // As it was drawn.
        Transform foot = thing.Find("Foot"), middle = thing.Find("Middle"), cable = thing.Find("Cable");
        foot.localPosition = new Vector3(foot.localPosition.x, foot.localPosition.y, gap);
        middle.localPosition = new Vector3(middle.localPosition.x, middle.localPosition.y, gap * 0.5f);
        float from = cable.localPosition.z;
        cable.localScale = new Vector3(1f, 1f, (gap - from) / (Farthest - from));
    }

    public void Show(bool isShown)
    {
        if (IsShown != isShown)
        {
            Root.gameObject.SetActive(isShown);
        }
    }

    /// <summary>Every frame while it can be seen.</summary>
    /// <param name="page">How much of the page is there, from 0 to 1.</param>
    /// <param name="pushed">How far a finger has the big button in, in metres.</param>
    /// <param name="ring">What the light around that button says.</param>
    public void Tick(float now, float seconds, float page, float pushed, Color ring)
    {
        _light = Mathf.MoveTowards(_light, page > 0f ? 1f : _asleep, _wakes * seconds);
        if (_cover.activeSelf != page < 1f)
        {
            _cover.SetActive(page < 1f);
        }
        if (_coverFade.alpha != 1f - page)
        {
            _coverFade.alpha = 1f - page;
        }
        if (_button)
        {
            _ring.Show(ring * _light);
            _slot.Show(SlotColour * _light);
            PaintedLight();
            MoveButton(now < _dipsUntil ? TerminalRules.ButtonIn : pushed, seconds);
        }
    }

    /// <summary>A click with the laser or the mouse, or a finger too fast to be seen: the button goes in and comes back.</summary>
    public void Dip(float now) => _dipsUntil = now + _dip;

    private void MoveButton(float to, float seconds)
    {
        float into = to >= _in ? to : Mathf.MoveTowards(_in, to, _back * seconds);
        if (into != _in)
        {
            _in = into;
            _button.localPosition = _buttonHome + new Vector3(0f, 0f, into);
        }
    }

    private void PaintedLight()
    {
        if (Mathf.Abs(_light - _shownLight) < 0.01f && (_light != 1f || _shownLight == 1f))
        {
            return;
        }
        _shownLight = _light;
        foreach (Renderer part in _painted)
        {
            part.GetPropertyBlock(Block); // The light of the place is in there, too.
            Block.SetFloat(GlowStrength, _paintedGlow * _light);
            Block.SetFloat(GlowStrengthNight, _paintedGlow * _light);
            part.SetPropertyBlock(Block);
        }
    }

    /// <summary>How full the lockers are, on the calm picture.</summary>
    public void Write(float fill)
    {
        if (fill == _fill)
        {
            return;
        }
        _fill = fill;
        _full.text = StockRules.FillText(fill);
        _bar.sizeDelta = new Vector2(BarWidth * Mathf.Clamp01(fill), _bar.sizeDelta.y);
        _barColour.color = fill >= StockRules.NearlyFull ? TerminalRules.Warning(fill) : WallPanel.Chosen;
    }

    public void Remove()
    {
        if (Root)
        {
            Object.Destroy(Root.gameObject);
        }
    }
}
