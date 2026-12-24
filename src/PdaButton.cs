using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>Buttons in the PDA's Photo Manager, next to its title. They look like those of the game's own dialogs.</summary>
internal static class PdaButton
{
    private const float Width = 280f, Height = 70f;

    /// <param name="name">Its name in the game. There is never a second one with the same.</param>
    /// <param name="middle">From the middle of the PDA's screen, which is 1195 wide and 970 high.</param>
    /// <param name="pressed">Must not throw.</param>
    public static void Add(uGUI_GalleryTab tab, string name, string text, Vector2 middle, Action pressed)
    {
        // Goes away together with the small pictures while one is shown large.
        Transform place = tab.thumbnailsCanvasGO.transform;
        uGUI_PDA pda = tab.GetComponentInParent<uGUI_PDA>(true);
        if (!pda || place.Find(name))
        {
            return;
        }
        uGUI_DialogButton button = UnityEngine.Object.Instantiate(pda.dialog.buttonPrefab, place);
        button.gameObject.name = name;
        button.text.text = text;
        button.button.onClick.AddListener(() => pressed());
        RectTransform rect = button.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = middle;
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Width);
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Height);
    }
}
