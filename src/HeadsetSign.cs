using HundoBuddy.Art;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy;

/// <summary>
/// The sign over the head of a friend who took the headset off: a mug that turns slowly, with "be right back" under it.
/// It always faces you, and grows a little with the distance, so it can be read from the other end of the ship. Until the
/// model of the mug is ready, or if it never is, there is a flat cup.
/// </summary>
internal sealed class HeadsetSign
{
    internal const float Unit = 0.0022f;     // Metres for one dot of the picture.
    private const float Farthest = 40f;

    /// <summary>The mug (art/models/mug.py).</summary>
    internal const string Model = "mug";
    internal const float MugUp = 66f;        // Units from the words to its middle.

    // Not constants, so they can be tried out while the game runs.
    private static float _above = 0.50f;     // Metres above the eyes, so that the words are over the friend's name.
    private static float _growsFrom = 3f;    // Metres. From there on it stays as large as it looks.
    private static float _turns = 40f, _tips = 14f; // Degrees a second, and towards you: it is higher than your eyes.

    private static readonly Color Ink = new(1f, 0.93f, 0.8f, 0.95f);

    private GameObject _root, _flat;
    private ModelThing _mug;
    private Component _around; // Whose light falls on the mug. Null: that of the sea.

    /// <param name="around">The ship, the base or the lifepod that the friend is in, or null.</param>
    public void Show(Transform head, Transform eyes, Component around)
    {
        Vector3 way = head.position + Vector3.up * _above - eyes.position;
        float distance = way.magnitude;
        if (distance > Farthest || distance < 0.05f)
        {
            Hide();
            return;
        }
        if (!_root && !Make())
        {
            return;
        }
        if (!_root.activeSelf)
        {
            _root.SetActive(true);
        }
        Transform place = _root.transform;
        place.position = eyes.position + way;
        way.y = 0f; // Upright, however you hold your head.
        if (way.sqrMagnitude > 0.0001f)
        {
            place.rotation = Quaternion.LookRotation(way);
        }
        place.localScale = Vector3.one * (Unit * Mathf.Max(1f, distance / _growsFrom));
        if (_mug == null && ModelStock.IsReady(Model))
        {
            // A part of the sign, so that it is hidden, grows and goes with it.
            _mug = ModelStock.Make(Model, place).LitByPlace();
            _mug.Root.localPosition = new Vector3(0f, MugUp, 0f);
            _mug.Root.localScale = Vector3.one / Unit;
            _around = null;
            _flat.SetActive(false);
        }
        if (_mug != null)
        {
            if (!ReferenceEquals(around, _around))
            {
                _around = around;
                SkyEnvironmentChanged.Send(_mug.Root.gameObject, around); // The sign hangs on nothing, so the game can't find it out.
            }
            _mug.Root.localRotation = Quaternion.Euler(-_tips, 0f, 0f) * Quaternion.Euler(0f, Time.unscaledTime * _turns % 360f, 0f);
        }
    }

    public void Hide()
    {
        if (_root && _root.activeSelf)
        {
            _root.SetActive(false);
        }
    }

    public void Remove()
    {
        if (_root)
        {
            Object.Destroy(_root);
        }
        _root = _flat = null;
        _mug = null;
    }

    private bool Make()
    {
        TextMeshProUGUI like = HandReticle.main ? HandReticle.main.compTextHand : null;
        if (!like)
        {
            return false;
        }
        _root = new GameObject("HundoBuddyBeRightBack", typeof(RectTransform), typeof(Canvas));
        _root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        _mug = null; // It went with the one before, when that was destroyed with a scene.
        _flat = new GameObject("Cup", typeof(RectTransform));
        _flat.transform.SetParent(_root.transform, false);
        Box(0f, 62f, 56f, 46f);    // The cup,
        Box(36f, 78f, 18f, 6f);    // its handle,
        Box(42f, 64f, 6f, 28f);
        Box(36f, 50f, 18f, 6f);
        Box(0f, 32f, 92f, 6f);     // the saucer,
        Box(-14f, 98f, 5f, 16f);   // and steam.
        Box(0f, 104f, 5f, 20f);
        Box(14f, 98f, 5f, 16f);

        var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        text.rectTransform.SetParent(_root.transform, false);
        text.rectTransform.sizeDelta = new Vector2(400f, 40f);
        text.font = like.font;
        text.fontSharedMaterial = like.fontSharedMaterial;
        text.fontSize = 30f;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        text.color = Ink;
        text.text = "be right back";
        return true;
    }

    private void Box(float x, float y, float width, float height)
    {
        var box = new GameObject("Part", typeof(RectTransform)).AddComponent<Image>(); // Without a picture it is a plain rectangle.
        box.rectTransform.SetParent(_flat.transform, false);
        box.rectTransform.anchoredPosition = new Vector2(x, y);
        box.rectTransform.sizeDelta = new Vector2(width, height);
        box.color = Ink;
        box.raycastTarget = false;
    }
}
