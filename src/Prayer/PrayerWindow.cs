using System;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy.Prayers;

/// <summary>
/// The game's window with Yes and No. The game only has it in the red of an alarm, for things like deleting a save, and
/// with room for a line or two. While a question of ours stands in it, it has the calm blue of the other menus and is
/// taller. Afterwards it is as it was.
/// </summary>
internal static class PrayerWindow
{
    private const float Taller = 56f;

    private static readonly Color Calm = new(0.42f, 0.55f, 0.62f, 1f); // Darker than its buttons, so that those stand out.

    private static Action _undress;

    public static void Dress(uGUI_SceneConfirmation window)
    {
        Undress();
        if (!window.panel || !window.panel.TryGetComponent(out Image panel) || !window.yes.image || window.description.transform.parent != panel.transform)
        {
            return; // Another version of the game. Then it stays red.
        }
        RectTransform frame = panel.rectTransform, text = window.description.rectTransform;
        var yes = (RectTransform)window.yes.transform;
        var no = (RectTransform)window.no.transform;
        Sprite red = panel.sprite;
        Color color = panel.color;
        Vector2 size = frame.sizeDelta, room = text.sizeDelta, place = text.anchoredPosition, left = yes.anchoredPosition, right = no.anchoredPosition;
        _undress = () =>
        {
            if (!panel)
            {
                return;
            }
            panel.sprite = red;
            panel.color = color;
            frame.sizeDelta = size;
            text.sizeDelta = room;
            text.anchoredPosition = place;
            yes.anchoredPosition = left;
            no.anchoredPosition = right;
        };
        panel.sprite = window.yes.image.sprite;
        panel.color = Calm;
        // Everything in it hangs from its upper edge, which goes up with half of what it grows.
        frame.sizeDelta = size + new Vector2(0f, Taller);
        text.sizeDelta = room + new Vector2(0f, (Taller - 10f) / text.localScale.y);
        text.anchoredPosition = place - new Vector2(0f, Taller / 2f);
        yes.anchoredPosition = left - new Vector2(0f, Taller);
        no.anchoredPosition = right - new Vector2(0f, Taller);
    }

    public static void Undress()
    {
        _undress?.Invoke();
        _undress = null;
    }
}
