using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy;

/// <summary>
/// The card at a friend's PDA. It lies a hand's breadth in front of the PDA and always faces you, the right way round,
/// whether you stand in front of your friend or look over their shoulder. From further away it is drawn a little larger.
///
/// It hangs on the avatar, although it is put in its place anew every frame. The ship and everybody in it may still move
/// after that in the same frame, and a card that didn't come along would tremble next to the PDA while you drive.
/// </summary>
internal sealed class PdaCardView
{
    // One unit is a millimetre when the card has its normal size.
    private const float Unit = 0.001f, Width = 400f, High = 272f, Low = 58f, Edge = 14f;
    private const int Rows = 8;

    // Not constants, so they can be tried out while the game runs.
    private static float _inFront = 0.07f; // Metres from the PDA towards you.

    private static readonly Color Paper = new(0.01f, 0.06f, 0.09f, 0.94f), Line = new(0.25f, 0.72f, 0.86f), Ink = new(0.88f, 0.94f, 0.96f);
    private static readonly Dictionary<uint, string> Entries = new();

    private readonly GameObject _root;
    private readonly RectTransform _paper;
    private readonly Image _tabIcon, _icon;
    private readonly RawImage _photo;
    private readonly TextMeshProUGUI _tab, _title, _text;
    private readonly Image[] _partIcons = new Image[Rows];
    private readonly TextMeshProUGUI[] _parts = new TextMeshProUGUI[Rows];
    private PdaNote _written;

    public PdaCardView()
    {
        _root = new GameObject("HundoBuddy PDA card", typeof(RectTransform), typeof(Canvas));
        _root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rect = (RectTransform)_root.transform;
        rect.sizeDelta = new Vector2(Width, High);
        Image paper = Put<Image>("Paper", 0f, 0f, Width, High);
        paper.color = Paper;
        _paper = paper.rectTransform;
        Put<Image>("Line", 0f, 0f, Width, 4f).color = Line;
        _tabIcon = Icon("Tab icon", Edge, 12f, 36f);
        _tab = Text("Tab", 60f, 10f, 320f, 40f, 25f);
        _tab.color = Line;
        _tab.alignment = TextAlignmentOptions.MidlineLeft;
        _icon = Icon("Icon", Edge, 60f, 88f);
        _photo = Put<RawImage>("Photo", Edge, 60f, 88f, 88f);
        _title = Text("Title", 114f, 58f, 272f, 92f, 34f);
        _title.enableAutoSizing = true;
        _title.fontSizeMin = 22f;
        _title.fontSizeMax = 34f;
        _title.alignment = TextAlignmentOptions.MidlineLeft;
        _text = Text("Text", Edge, 158f, 372f, 106f, 19f);
        for (int i = 0; i < Rows; i++)
        {
            float x = Edge + i % 2 * 188f, y = 156f + i / 2 * 27f;
            _partIcons[i] = Icon("Part icon", x, y, 24f);
            _parts[i] = Text("Part", x + 28f, y, 156f, 24f, 19f);
            _parts[i].alignment = TextAlignmentOptions.MidlineLeft;
            _parts[i].enableWordWrapping = false;
        }
        _root.SetActive(false);
    }

    /// <summary>False once the avatar it hung on is gone.</summary>
    public bool Exists => _root;

    /// <summary>Called every frame while it is there to be read.</summary>
    /// <param name="place">The middle of the PDA's screen.</param>
    /// <param name="avatar">Whose PDA it is.</param>
    public void Show(PdaNote note, Vector3 place, Vector3 eyes, Transform avatar)
    {
        if (_root.transform.parent != avatar)
        {
            _root.transform.SetParent(avatar, false);
        }
        if (!_root.activeSelf)
        {
            _root.SetActive(true);
        }
        if (!note.Equals(_written))
        {
            _written = note;
            Write(note);
        }
        Vector3 away = place - eyes;
        float distance = away.magnitude;
        if (distance < 0.05f)
        {
            return;
        }
        away /= distance;
        Transform card = _root.transform;
        card.position = place - away * _inFront;
        card.rotation = Quaternion.LookRotation(away, Vector3.up); // It is read from the side its z points away from.
        card.localScale = Vector3.one * (Unit * PdaCardRules.Size(distance) / Mathf.Max(0.01f, avatar.lossyScale.x));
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
    }

    // ---------- What it says ----------

    private void Write(PdaNote note)
    {
        Language words = Language.main;
        string tab = "Tab" + (PDATab)note.Tab;
        bool known = note.Tab is > (int)PDATab.Intro and <= (int)PDATab.TimeCapsule && words.Contains(tab);
        _tab.text = known ? words.Get(tab) : "PDA"; // Nitrox adds tabs of its own.
        Set(_tabIcon, known ? SpriteManager.Get(SpriteManager.Group.Tab, tab) : null);

        bool more = note.What != PdaNote.Shows.Tab;
        _paper.sizeDelta = new Vector2(Width, more ? High : Low);
        _title.text = _text.text = "";
        Set(_icon, null);
        _photo.enabled = false;
        int parts = 0;
        var type = (TechType)note.Thing;
        switch (note.What)
        {
            case PdaNote.Shows.Item:
                WriteThing(type);
                _text.text = words.Contains("Tooltip_" + type) ? words.Get("Tooltip_" + type) : "";
                break;
            case PdaNote.Shows.Recipe:
                WriteThing(type);
                parts = WriteParts(note, type);
                break;
            case PdaNote.Shows.Entry:
                WriteEntry(note.Thing);
                break;
        }
        for (int i = parts; i < Rows; i++)
        {
            Set(_partIcons[i], null);
            _parts[i].text = "";
        }
    }

    private void WriteThing(TechType type)
    {
        _title.text = Language.main.Get(type);
        Set(_icon, SpriteManager.Get(type));
    }

    /// <summary>What it is made of, and how much of that your friend has. Returns how many rows that took.</summary>
    private int WriteParts(PdaNote note, TechType type)
    {
        if (TechData.GetIngredients(type) is not { Count: > 0 } parts || !CrafterLogic.IsCraftRecipeUnlocked(type))
        {
            _text.text = "Not known yet.";
            return 0;
        }
        int rows = Mathf.Min(parts.Count, Rows);
        for (int i = 0; i < rows; i++)
        {
            Set(_partIcons[i], SpriteManager.Get(parts[i].techType));
            _parts[i].text = PdaCardRules.Part(Language.main.Get(parts[i].techType), note.Count(i), parts[i].amount);
        }
        return rows;
    }

    private void WriteEntry(uint number)
    {
        if (number == 0)
        {
            _title.text = "A time capsule";
            return;
        }
        if (!Entries.TryGetValue(number, out string key))
        {
            Learn();
            if (!Entries.TryGetValue(number, out key))
            {
                return;
            }
        }
        _title.text = Language.main.Get("Ency_" + key);
        _text.text = PdaCardRules.Start(Language.main.Get("EncyDesc_" + key));
        if (PDAEncyclopedia.GetEntryData(key, out PDAEncyclopedia.EntryData data) && data.image)
        {
            _photo.texture = data.image;
            _photo.enabled = true;
            // The whole picture, as wide as there is room.
            float wide = data.image.width, high = Mathf.Max(1f, data.image.height), scale = 88f / Mathf.Max(wide, high);
            _photo.rectTransform.sizeDelta = new Vector2(wide * scale, high * scale);
        }
    }

    /// <summary>Which databank entry has which number. The game knows all of them from the start.</summary>
    private static void Learn()
    {
        Entries.Clear();
        var all = AccessTools.StaticFieldRefAccess<Dictionary<string, PDAEncyclopedia.EntryData>>(typeof(PDAEncyclopedia), "mapping");
        if (all != null)
        {
            foreach (string key in all.Keys)
            {
                Entries[PdaCardRules.NumberOf(key)] = key;
            }
        }
    }

    // ---------- Its parts ----------

    private static void Set(Image image, Sprite sprite)
    {
        image.sprite = sprite;
        image.enabled = sprite;
    }

    private Image Icon(string name, float x, float y, float size)
    {
        Image icon = Put<Image>(name, x, y, size, size);
        icon.preserveAspect = true;
        icon.enabled = false;
        return icon;
    }

    private TextMeshProUGUI Text(string name, float x, float y, float width, float height, float size)
    {
        TextMeshProUGUI text = Put<TextMeshProUGUI>(name, x, y, width, height);
        text.font = HandReticle.main.compTextHand.font;
        text.fontSize = size;
        text.color = Ink;
        text.alignment = TextAlignmentOptions.TopLeft;
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Ellipsis;
        return text;
    }

    /// <summary>From the upper left corner of the card.</summary>
    private T Put<T>(string name, float x, float y, float width, float height) where T : Graphic
    {
        var made = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)made.transform;
        rect.SetParent(_root.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        T graphic = made.AddComponent<T>();
        graphic.raycastTarget = false; // Only something to look at. The laser goes through.
        return graphic;
    }
}
