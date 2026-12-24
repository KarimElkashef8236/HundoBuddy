using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What the creatures on the sonar map are called and how far off they are, for whoever stands next to it, and a soft tone
/// when one starts hunting the ship.
///
/// The game only shows arrows without a name. A name is light blue, and red while the creature hunts the ship. From the
/// helm, right beside the map, you only see the names of creatures that are marked or hunting, and hear no tone: the game
/// has its own warning for a real attack, and telling the driver is what the friend at the map is for.
///
/// The glowing parts of the map are drawn over everything that is see-through, also over text in front of them. So each
/// name has a dark card behind it that counts as solid, and nothing behind that is drawn.
/// </summary>
internal static class SeaMapNames
{
    private sealed class Label
    {
        public Transform Root, Card;
        public TextMeshProUGUI Text;
        public SeaMap.Blip Blip;
        public string Name; // What the text says now.
        public int Metres;
        public float Width;
    }

    private const float ReadWithin = 2.5f; // Metres from your eyes to the map.
    private const float ChooseEvery = 0.5f;
    private const float Unit = 0.001f;     // Metres per unit of text.
    private const float RowHeight = 24f;   // Units.
    private const string Tone = "event:/interface/ping"; // Soft, and Nitrox doesn't pass it on.
    private const int MostRemembered = 64;

    // Can be changed while the game runs, to try things out.
    private static float _letterSize = 17f; // Units. Capitals are about 12 mm high.
    private static float _aboveBlip = 0.05f;

    private static readonly Color Calm = new(0.6f, 0.88f, 1f), Hunting = new(1f, 0.32f, 0.25f);
    private static readonly List<Label> Labels = new();
    private static readonly List<SeaMap.Blip> Creatures = new();
    private static readonly Dictionary<int, float> LastTones = new(); // By creature.
    private static readonly Comparison<SeaMap.Blip> InOrder = (a, b) =>
        SeaMapRules.Order(IsSpecial(a), a.Distance).CompareTo(SeaMapRules.Order(IsSpecial(b), b.Distance));

    private static ConfigEntry<bool> _enabled;
    private static CyclopsSonarDisplay _map; // Where the labels hang.
    private static Material _card;
    private static FMODAsset _tone;
    private static float _nextChoice;
    private static TextMeshProUGUI _letters;
    private static bool _noLetters;

    internal static bool Enabled => _enabled.Value;

    public static void Bind(ConfigFile config)
    {
        _enabled = config.Bind("Cyclops", "SeaMapNames", true,
            "Name the creatures on the sonar map when you stand next to it, and warn you there when one starts hunting the ship.");
    }

    public static void Tick()
    {
        if (!ReferenceEquals(_map, SeaMap.Display))
        {
            Remove();
            _map = SeaMap.Display;
        }
        bool near = _enabled.Value && _map && SeaMap.EyesAway <= ReadWithin;
        if (_enabled.Value && _map)
        {
            Warn(near && !HelmControls.Steering());
        }
        if (!near || !Prepare())
        {
            Hide();
            return;
        }
        if (Time.unscaledTime >= _nextChoice)
        {
            _nextChoice = Time.unscaledTime + ChooseEvery;
            Choose();
        }
        Write();
    }

    // ---------- The tone ----------

    /// <summary>Notes who has started hunting, and warns if you are there to hear it.</summary>
    private static void Warn(bool atMap)
    {
        float now = Time.unscaledTime;
        foreach (SeaMap.Blip blip in SeaMap.Blips)
        {
            if (blip.Hunting == blip.HuntingNoticed)
            {
                continue;
            }
            blip.HuntingNoticed = blip.Hunting;
            if (!blip.Hunting || !atMap || !blip.Shown)
            {
                continue;
            }
            int creature = blip.Thing.GetInstanceID();
            if (LastTones.TryGetValue(creature, out float last) && !SeaMapRules.MayWarn(now, last))
            {
                continue;
            }
            if (LastTones.Count >= MostRemembered)
            {
                LastTones.Clear();
            }
            LastTones[creature] = now;
            _tone ??= GameSounds.Asset(Tone);
            FMODUWE.PlayOneShot(_tone, _map.transform.position, 0.5f);
            Haptics.Buzz(Haptics.Hand.Both, 0.1f, 80f, 0.35f);
        }
    }

    // ---------- Who gets a name ----------

    private static bool IsSpecial(SeaMap.Blip blip) =>
        blip.Hunting || ReferenceEquals(blip, SeaMapPointing.PointedAt) || SeaMapMarks.IsMarked(blip.Thing);

    private static void Choose()
    {
        Creatures.Clear();
        foreach (SeaMap.Blip blip in SeaMap.Blips)
        {
            if (blip.IsCreature && blip.Shown)
            {
                Creatures.Add(blip);
            }
        }
        Creatures.Sort(InOrder);
        bool steering = HelmControls.Steering();
        int named = 0;
        while (named < Creatures.Count && SeaMapRules.GetsName(named, IsSpecial(Creatures[named]), steering))
        {
            named++;
        }
        Creatures.RemoveRange(named, Creatures.Count - named);
        // A name that stays, stays on its label, so its text isn't made again.
        foreach (Label label in Labels)
        {
            if (label.Blip != null && !Creatures.Remove(label.Blip))
            {
                label.Blip = null;
            }
        }
        foreach (Label label in Labels)
        {
            if (label.Blip == null && Creatures.Count > 0)
            {
                label.Blip = Creatures[0];
                Creatures.RemoveAt(0);
            }
        }
        Creatures.Clear();
    }

    /// <summary>Brings the texts up to date. One a frame, because laying out a text takes the game a moment.</summary>
    private static void Write()
    {
        foreach (Label label in Labels)
        {
            if (label.Blip == null || !label.Blip.Shown)
            {
                continue;
            }
            int metres = label.Blip.Metres;
            if (ReferenceEquals(label.Name, label.Blip.Name) && label.Metres == metres)
            {
                continue;
            }
            label.Name = label.Blip.Name;
            label.Metres = metres;
            label.Root.gameObject.SetActive(true); // A text that is switched off can't be measured. Late puts it in its place.
            label.Text.text = $"{label.Name} {metres} m";
            label.Width = label.Text.preferredWidth + 10f;
            label.Card.localScale = new Vector3(label.Width, RowHeight, 1f);
            return;
        }
    }

    /// <summary>After everything has moved: the names stand over their blips and face you.</summary>
    public static void Late()
    {
        Camera eyes = MainCamera.camera;
        if (!_map || !eyes)
        {
            return;
        }
        Vector3 from = eyes.transform.position;
        for (int i = 0; i < Labels.Count; i++)
        {
            Label label = Labels[i];
            SeaMap.Blip blip = label.Blip;
            // Only once the text is the right one. A label that has just changed hands still has the old one.
            bool shown = SeaMap.EyesAway <= ReadWithin && blip != null && blip.Shown && ReferenceEquals(label.Name, blip.Name)
                         && blip.Ping.pingTop.gameObject.activeInHierarchy;
            if (label.Root.gameObject.activeSelf != shown)
            {
                label.Root.gameObject.SetActive(shown);
            }
            if (!shown)
            {
                continue;
            }
            Vector3 at = blip.Ping.pingTop.position + Vector3.up * _aboveBlip;
            label.Root.SetPositionAndRotation(at + Vector3.up * Clear(i, at, from), Quaternion.LookRotation(at - from, Vector3.up));
            label.Text.color = blip.Hunting ? Hunting : Calm;
        }
    }

    /// <summary>How far up this name has to go to be clear of those already placed. No more than three rows.</summary>
    private static float Clear(int index, Vector3 at, Vector3 from)
    {
        Vector3 side = Vector3.Cross(Vector3.up, at - from).normalized;
        float up = 0f;
        for (int tries = 0; tries < 3; tries++)
        {
            bool free = true;
            for (int i = 0; i < index && free; i++)
            {
                Label other = Labels[i];
                Vector3 apart = other.Root.position - at;
                float width = (other.Width + Labels[index].Width) * 0.5f * Unit;
                free = !other.Root.gameObject.activeSelf
                       || SeaMapRules.IsClear(Vector3.Dot(apart, side), apart.y - up, width, RowHeight * Unit);
            }
            if (free)
            {
                break;
            }
            up += RowHeight * Unit;
        }
        return up;
    }

    // ---------- Making them ----------

    /// <summary>
    /// Makes the labels, one a frame. Their letters are those of the counter on the decoy button at the helm, which is a
    /// text in the ship as well. False when there are none to be had.
    /// </summary>
    private static bool Prepare()
    {
        if (_noLetters || Labels.Count >= SeaMapRules.MostNames)
        {
            return !_noLetters;
        }
        if (!_letters)
        {
            CyclopsDecoyLaunchButton button = SeaMap.Ship.GetComponentInChildren<CyclopsDecoyLaunchButton>(true);
            _letters = button ? button.decoyCountText : null;
            _noLetters = !_letters || !_letters.font;
            if (_noLetters)
            {
                Plugin.LogOnce("sea-map-names", "The letters for the sea map weren't found, so its creatures have no names.");
            }
            return !_noLetters;
        }
        if (!_card)
        {
            _card = Markers.SolidMaterial(new Color(0.01f, 0.05f, 0.08f, 0.6f));
            _card.renderQueue = 2999; // Before the text, which would otherwise be behind it now and then.
        }
        Labels.Add(MakeLabel(_letters));
        return true;
    }

    private static Label MakeLabel(TextMeshProUGUI like)
    {
        var made = new GameObject("HundoBuddyBlipName", typeof(RectTransform), typeof(Canvas));
        made.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        made.transform.SetParent(_map.transform, false);
        made.transform.localScale = Vector3.one * Unit;

        GameObject card = GameObject.CreatePrimitive(PrimitiveType.Quad);
        UnityEngine.Object.DestroyImmediate(card.GetComponent<Collider>());
        card.transform.SetParent(made.transform, false);
        card.transform.localPosition = new Vector3(0f, 0f, 2f); // Just behind the text.
        var renderer = card.GetComponent<Renderer>();
        renderer.sharedMaterial = _card;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        text.rectTransform.SetParent(made.transform, false);
        text.rectTransform.sizeDelta = new Vector2(400f, RowHeight);
        text.font = like.font;
        text.fontSharedMaterial = like.fontSharedMaterial;
        text.fontSize = _letterSize;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.richText = false;
        text.raycastTarget = false;
        made.SetActive(false); // Not before, because a text only sets itself up while it is switched on.
        return new Label { Root = made.transform, Card = card.transform, Text = text };
    }

    private static void Hide()
    {
        foreach (Label label in Labels)
        {
            label.Blip = null;
            if (label.Root && label.Root.gameObject.activeSelf)
            {
                label.Root.gameObject.SetActive(false);
            }
        }
        _nextChoice = 0f;
    }

    private static void Remove()
    {
        foreach (Label label in Labels)
        {
            if (label.Root)
            {
                UnityEngine.Object.Destroy(label.Root.gameObject);
            }
        }
        Labels.Clear();
        _map = null;
        _nextChoice = 0f;
    }

    public static void Reset()
    {
        Remove();
        if (_card)
        {
            UnityEngine.Object.Destroy(_card);
        }
        _card = null;
        _letters = null;
        _noLetters = false;
        LastTones.Clear();
    }
}
