using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy;

/// <summary>
/// A few calm lines in front of your eyes, with a bar under them if you like, for the seconds in which something is
/// urgent. The game's message corner is too slow for a countdown, and you can't see it while you are passed out.
///
/// It sits in the canvas in which the game draws the dark of running out of air, right after that dark, so it stays
/// readable. SubmersedVR keeps that canvas in front of your eyes. Without VR it is simply the screen.
/// </summary>
internal sealed class RescueText
{
    private const float BarWidth = 360f, BarHeight = 14f;

    private static readonly HookGuard Guard = new("showing a countdown in front of your eyes");

    private readonly float _height, _size;
    private RectTransform _root, _fill;
    private GameObject _bar;
    private TextMeshProUGUI _text;
    private string _shown;

    /// <param name="height">Where it is, up from the middle of the screen, which is 1080 high.</param>
    /// <param name="size">Of the letters.</param>
    public RescueText(float height, float size)
    {
        _height = height;
        _size = size;
    }

    /// <summary>Whether it can be read now.</summary>
    public bool IsShown => _root && _root.gameObject.activeSelf;

    /// <param name="bar">How full the bar is, or negative for none.</param>
    public void Show(string text, Color color, float bar = -1f)
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            if (!_root && !Make())
            {
                return;
            }
            if (!_root.gameObject.activeSelf)
            {
                _root.gameObject.SetActive(true);
                _root.SetAsLastSibling();
            }
            if (_shown != text)
            {
                _text.text = _shown = text;
            }
            if (_text.color != color)
            {
                _text.color = color;
            }
            if (_bar.activeSelf != bar >= 0f)
            {
                _bar.SetActive(bar >= 0f);
            }
            if (bar >= 0f)
            {
                _fill.localScale = new Vector3(Mathf.Clamp01(bar), 1f, 1f);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    public void Hide()
    {
        if (_root && _root.gameObject.activeSelf)
        {
            _root.gameObject.SetActive(false);
        }
    }

    public void Remove()
    {
        if (_root)
        {
            UnityEngine.Object.Destroy(_root.gameObject);
        }
        _root = null;
        _shown = null;
    }

    private bool Make()
    {
        TextMeshProUGUI like = HandReticle.main ? HandReticle.main.compTextHand : null;
        Transform canvas = uGUI.main && uGUI.main.overlays ? uGUI.main.overlays.transform.parent : null;
        if (!like || !canvas)
        {
            return false;
        }
        _root = Part("HundoBuddyRescueText", canvas);
        _root.anchoredPosition = new Vector2(0f, _height);

        _text = Part("Text", _root).gameObject.AddComponent<TextMeshProUGUI>();
        _text.rectTransform.sizeDelta = new Vector2(1000f, 400f);
        _text.font = like.font;
        _text.fontSharedMaterial = like.fontSharedMaterial;
        _text.fontSize = _size;
        _text.alignment = TextAlignmentOptions.Center;
        _text.raycastTarget = false;

        RectTransform bar = Part("Bar", _root);
        bar.anchoredPosition = new Vector2(0f, -3.6f * _size);
        bar.sizeDelta = new Vector2(BarWidth, BarHeight);
        Paint(bar, new Color(1f, 1f, 1f, 0.18f));
        _fill = Part("Fill", bar);
        _fill.pivot = new Vector2(0f, 0.5f); // So it grows from the left.
        _fill.anchoredPosition = new Vector2(-BarWidth / 2f, 0f);
        _fill.sizeDelta = new Vector2(BarWidth, BarHeight);
        Paint(_fill, new Color(1f, 1f, 1f, 0.85f));
        _bar = bar.gameObject;
        _bar.SetActive(false);
        _shown = null;
        return true;
    }

    private static RectTransform Part(string name, Transform parent)
    {
        var part = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
        var place = part.GetComponent<RectTransform>();
        place.SetParent(parent, false);
        place.anchorMin = place.anchorMax = place.pivot = new Vector2(0.5f, 0.5f);
        return place;
    }

    private static void Paint(RectTransform part, Color color)
    {
        var image = part.gameObject.AddComponent<Image>(); // Without a picture it is a plain rectangle.
        image.color = color;
        image.raycastTarget = false;
    }
}
