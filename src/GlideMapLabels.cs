using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The small texts on the Seaglide's map: names and distances at its rim, and how far down the sea floor is.
///
/// The glowing ground is drawn over everything that is see-through, also over text in front of it. So each text has a dark
/// card behind it that counts as solid, and nothing behind that is drawn.
/// </summary>
internal static class GlideMapLabels
{
    internal sealed class Label
    {
        public Transform Root, Card;
        public TextMeshProUGUI Text;
        public string Name, Unit; // What the text says now.
        public int Number;
        public float Width;       // Metres.
    }

    private const float Unit = 0.001f; // Metres per unit of text.
    private const int Most = 7;

    // Can be changed while the game runs, to try things out. New labels use them, so close and open the map.
    private static float _letterSize = 10f, _rowHeight = 14f; // Units. Capitals are about 7 mm high.
    private static Color _dark = new(0.01f, 0.05f, 0.08f, 0.6f);

    private static readonly List<Label> All = new(), Free = new();
    private static readonly List<Label> Placed = new(); // In this frame.
    private static Vector3 _eyes;
    private static Material _card;

    /// <summary>A label, or null when all are taken or there are no letters.</summary>
    public static Label Take(Transform parent)
    {
        if (Free.Count == 0)
        {
            // The letters are those of the texts the game shows at your hand. They are there as long as you play.
            TextMeshProUGUI like = HandReticle.main ? HandReticle.main.compTextHand : null;
            if (All.Count >= Most || !like || !like.font)
            {
                return null;
            }
            Label made = Make(parent, like);
            All.Add(made);
            Free.Add(made);
        }
        Label label = Free[Free.Count - 1];
        Free.RemoveAt(Free.Count - 1);
        label.Name = label.Unit = null;
        label.Number = -1;
        return label;
    }

    public static void GiveBack(ref Label label)
    {
        if (label == null)
        {
            return;
        }
        if (label.Root)
        {
            label.Root.gameObject.SetActive(false);
            Free.Add(label);
        }
        label = null;
    }

    /// <summary>Puts a text on a label. True when it was another one, which costs a moment.</summary>
    /// <param name="name">What comes before the number, or null.</param>
    public static bool Write(Label label, string name, int number, string unit, Color color)
    {
        if (label.Number == number && ReferenceEquals(label.Name, name) && ReferenceEquals(label.Unit, unit))
        {
            return false;
        }
        label.Name = name;
        label.Number = number;
        label.Unit = unit;
        label.Root.gameObject.SetActive(true); // A text that is switched off can't be measured.
        label.Text.color = Color.Lerp(color, Color.white, 0.4f); // Readable in every colour.
        label.Text.text = name == null ? $"{number} {unit}" : $"{name} {number} {unit}";
        float width = label.Text.preferredWidth + 6f;
        label.Card.localScale = new Vector3(width, _rowHeight, 1f);
        label.Width = width * Unit;
        return true;
    }

    /// <summary>Starts a frame's round of placing. Those placed first keep their place, the others make room.</summary>
    public static void BeginPlacing(Vector3 eyes)
    {
        _eyes = eyes;
        Placed.Clear();
    }

    /// <summary>Puts a label somewhere, facing you, and up to two rows higher when another is in the way.</summary>
    public static void Place(Label label, Vector3 at)
    {
        if (label.Number < 0)
        {
            label.Root.gameObject.SetActive(false); // Its text hasn't been written yet.
            return;
        }
        Vector3 side = Vector3.Cross(Vector3.up, at - _eyes).normalized;
        float row = _rowHeight * Unit;
        for (int tries = 0; tries < 3 && !IsClear(label, at, side, row); tries++)
        {
            at += Vector3.up * row;
        }
        label.Root.SetPositionAndRotation(at, Quaternion.LookRotation(at - _eyes, Vector3.up));
        Placed.Add(label);
    }

    private static bool IsClear(Label label, Vector3 at, Vector3 side, float row)
    {
        for (int i = 0; i < Placed.Count; i++)
        {
            Vector3 apart = Placed[i].Root.position - at;
            if (!GlideMapRules.AreClear(Vector3.Dot(apart, side), apart.y, (Placed[i].Width + label.Width) * 0.5f, row * 0.95f))
            {
                return false;
            }
        }
        return true;
    }

    private static Label Make(Transform parent, TextMeshProUGUI like)
    {
        if (!_card)
        {
            _card = Markers.SolidMaterial(_dark);
            _card.hideFlags = HideFlags.HideAndDontSave;
            _card.renderQueue = 2999; // Before the text, which would otherwise be behind it now and then.
        }
        var made = new GameObject("Label", typeof(RectTransform), typeof(Canvas));
        made.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        made.transform.SetParent(parent, false);
        made.transform.localScale = Vector3.one * Unit;

        GameObject card = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(card.GetComponent<Collider>());
        card.transform.SetParent(made.transform, false);
        card.transform.localPosition = new Vector3(0f, 0f, 1.5f); // Just behind the text.
        GlideMapGround.Plain(card.GetComponent<MeshRenderer>(), _card);

        var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        text.rectTransform.SetParent(made.transform, false);
        text.rectTransform.sizeDelta = new Vector2(300f, _rowHeight);
        text.font = like.font;
        text.fontSize = _letterSize;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.richText = false;
        text.raycastTarget = false;
        return new Label { Root = made.transform, Card = card.transform, Text = text };
    }

    /// <summary>Forgets all labels. They go with the disc they hang on.</summary>
    public static void Clear()
    {
        foreach (Label label in All)
        {
            if (label.Root)
            {
                Object.Destroy(label.Root.gameObject);
            }
        }
        All.Clear();
        Free.Clear();
        Placed.Clear();
        if (_card)
        {
            Object.Destroy(_card);
        }
        _card = null;
    }
}
