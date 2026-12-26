using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy;

/// <summary>
/// The tiny lamp that is lit whenever the microphone is open, so nobody ever talks to others without knowing: red while
/// it only listens, green while others hear you. Under it stands who talks over the radio, because with a radio you
/// don't hear where they are.
/// </summary>
internal static class VoiceLamp
{
    public enum Light { Off, Open, Sending }

    private const int Dot = 32; // Pixels of the picture of a dot.

    private static Vector2 Place = new(0f, -285f); // From the middle of the screen, in its own units.
    private static readonly Color Red = new(1f, 0.25f, 0.2f, 0.75f), Green = new(0.35f, 1f, 0.45f, 0.95f), Pale = new(0.75f, 0.93f, 1f, 0.85f);

    private static GameObject _root;
    private static Image _dot;
    private static TextMeshProUGUI _who;
    private static Texture2D _picture;
    private static Light _light;
    private static string _name;

    /// <summary>What it shows now.</summary>
    public static Light Now => _root && _dot && _dot.enabled ? _light : Light.Off;

    public static string Who => _root && _who ? _who.text : "";

    /// <summary>Whether it can be shown. Makes it when it isn't there yet.</summary>
    public static bool Ready() => _root || Make();

    /// <param name="who">Who talks over the radio, or null.</param>
    public static void Show(Light light, string who)
    {
        if (!_root && ((light == Light.Off && who == null) || !Ready()))
        {
            return;
        }
        if (light != _light)
        {
            _light = light;
            _dot.enabled = light != Light.Off;
            _dot.color = light == Light.Sending ? Green : Red;
        }
        if (!ReferenceEquals(who, _name))
        {
            _name = who;
            _who.text = who ?? "";
        }
    }

    public static void Remove()
    {
        if (_root)
        {
            Object.Destroy(_root);
        }
        if (_picture)
        {
            Object.Destroy(_picture);
        }
        _root = null;
        _dot = null;
        _who = null;
        _picture = null;
        _light = Light.Off;
        _name = null;
    }

    private static bool Make()
    {
        Canvas screen = uGUI.main ? uGUI.main.screenCanvas : null;
        TextMeshProUGUI like = HandReticle.main ? HandReticle.main.compTextHand : null;
        if (!screen || !like || !like.font)
        {
            return false;
        }
        Remove();
        _root = new GameObject("HundoBuddy voice", typeof(RectTransform));
        _root.layer = screen.gameObject.layer;
        var place = (RectTransform)_root.transform;
        place.SetParent(screen.transform, false);
        place.anchorMin = place.anchorMax = new Vector2(0.5f, 0.5f);
        place.anchoredPosition = Place;

        _picture = MakeDot();
        _dot = Add<Image>("Lamp", place, Vector2.zero, new Vector2(16f, 16f));
        _dot.sprite = Sprite.Create(_picture, new Rect(0f, 0f, Dot, Dot), Vector2.one / 2f);
        _dot.enabled = false;
        _who = Add<TextMeshProUGUI>("Who", place, new Vector2(0f, -26f), new Vector2(500f, 30f));
        _who.font = like.font;
        _who.fontSize = 20f;
        _who.color = Pale;
        _who.alignment = TextAlignmentOptions.Center;
        _who.enableWordWrapping = false;
        _who.richText = false; // Players choose their names themselves.
        _who.text = "";
        return true;
    }

    private static T Add<T>(string name, Transform parent, Vector2 at, Vector2 size) where T : Graphic
    {
        var made = new GameObject(name, typeof(RectTransform));
        made.layer = parent.gameObject.layer;
        var place = (RectTransform)made.transform;
        place.SetParent(parent, false);
        place.anchoredPosition = at;
        place.sizeDelta = size;
        T graphic = made.AddComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    private static Texture2D MakeDot()
    {
        var picture = new Texture2D(Dot, Dot, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < Dot; y++)
        {
            for (int x = 0; x < Dot; x++)
            {
                float out_ = new Vector2(x + 0.5f - Dot / 2f, y + 0.5f - Dot / 2f).magnitude / (Dot / 2f);
                // A small dot with a soft shine around it.
                float shine = out_ < 0.55f ? 1f : Mathf.Pow(Mathf.Clamp01((1f - out_) / 0.45f), 2f) * 0.6f;
                picture.SetPixel(x, y, new Color(1f, 1f, 1f, shine));
            }
        }
        picture.Apply();
        return picture;
    }
}
