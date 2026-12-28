using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy;

/// <summary>
/// A few words next to your hand when it is at something it can take hold of: what that is, and what to do.
///
/// Most of what your hands can do can't be seen. The buzz in the controller says that there is something, but not what.
/// So the words come up while the open hand stays there, a few times for each kind of thing. After that you know it, and
/// they don't get in the way any more. How often each was shown is kept in a small file, for all worlds on this PC.
/// </summary>
internal static class HandHint
{
    private sealed class Label
    {
        public GameObject Root;
        public Image Back;
        public TextMeshProUGUI Text;
        public string Key, Says;
        public int Frame = -100;     // The last one in which it was asked for.
        public float Since;
        public bool Counted, MayShow;
    }

    private const int Most = 6;      // Times that each text is shown.
    private const string FileName = "HundoBuddy-hints.txt";

    // Not constants, so they can be tried out while the game runs.
    private static float _after = 0.25f, _countsAfter = 1f;    // Seconds that the hand is there.
    private static float _unit = 0.00055f;                     // Metres for one dot of the picture.
    private static float _above = 0.12f;                       // Metres over the palm.

    private static readonly Label[] Labels = { new(), new() };
    private static readonly HookGuard Guard = new("the words next to your hand");
    private static Dictionary<string, int> _shown;
    private static ConfigEntry<bool> _on;

    public static void Bind(ConfigFile config) => _on = config.Bind("Controls", "HintsAtYourHand", true,
        "VR: show a few words next to your hand when it is at something it can take hold of. Each is shown a few times.");

    /// <summary>This open hand is at something. Say it in every frame.</summary>
    /// <param name="key">Which hint it is, for counting.</param>
    public static void Near(int hand, string key, string text)
    {
        Label label = Labels[hand];
        if (text == null)
        {
            return;
        }
        if (label.Key != key || Time.frameCount - label.Frame > 1)
        {
            label.Key = key;
            label.Since = Time.unscaledTime;
            label.Counted = false;
            label.MayShow = _on.Value && Shown(key) < Most;
        }
        label.Says = text;
        label.Frame = Time.frameCount;
    }

    /// <summary>Counts one more time for something that is only said so often. False when that was enough.</summary>
    public static bool Count(string key, int most)
    {
        int times = Shown(key);
        if (times >= most)
        {
            return false;
        }
        _shown[key] = times + 1;
        Save();
        return true;
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (!Hooks.SubmersedVr || !Guard.On)
        {
            return;
        }
        for (int hand = 0; hand < Labels.Length; hand++)
        {
            Label label = Labels[hand];
            float there = Time.unscaledTime - label.Since;
            bool shows = label.MayShow && Time.frameCount - label.Frame <= 1 && there >= _after;
            try
            {
                shows = shows && Place(label, hand);
            }
            catch (Exception e)
            {
                Guard.Failed(e);
                shows = false;
            }
            if (label.Root && label.Root.activeSelf != shows)
            {
                label.Root.SetActive(shows);
            }
            if (shows && !label.Counted && there >= _countsAfter)
            {
                label.Counted = true;
                Count(label.Key, Most);
            }
        }
    }

    public static void Reset()
    {
        foreach (Label label in Labels)
        {
            label.Frame = -100;
            if (label.Root)
            {
                label.Root.SetActive(false);
            }
        }
    }

    private static bool Place(Label label, int hand)
    {
        Camera eyes = MainCamera.camera;
        if (!eyes || !HelmWheelHands.TryWrist(hand, out Vector3 wrist, out Quaternion turn) || (!label.Root && !Make(label)))
        {
            return false;
        }
        if (label.Text.text != label.Says)
        {
            label.Text.text = label.Says;
            Vector2 size = label.Text.GetPreferredValues(label.Says);
            label.Back.rectTransform.sizeDelta = new Vector2(size.x + 28f, size.y + 16f);
        }
        Vector3 place = wrist + turn * HelmWheelHands.Palm(hand) + Vector3.up * _above, way = place - eyes.transform.position;
        Transform root = label.Root.transform;
        root.position = place;
        if (way.sqrMagnitude > 0.0001f)
        {
            root.rotation = Quaternion.LookRotation(way);
        }
        root.localScale = Vector3.one * (_unit * Mathf.Clamp(way.magnitude / 0.55f, 0.7f, 1.6f));
        return true;
    }

    private static bool Make(Label label)
    {
        TextMeshProUGUI like = HandReticle.main ? HandReticle.main.compTextHand : null;
        if (!like)
        {
            return false;
        }
        label.Root = new GameObject("HundoBuddyHandHint", typeof(RectTransform), typeof(Canvas));
        label.Root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        label.Back = new GameObject("Back", typeof(RectTransform)).AddComponent<Image>(); // Without a picture it is a plain rectangle.
        label.Back.rectTransform.SetParent(label.Root.transform, false);
        label.Back.color = new Color(0.02f, 0.07f, 0.1f, 0.72f);
        label.Back.raycastTarget = false;
        label.Text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        label.Text.rectTransform.SetParent(label.Root.transform, false);
        label.Text.rectTransform.sizeDelta = new Vector2(600f, 120f);
        label.Text.font = like.font;
        label.Text.fontSharedMaterial = like.fontSharedMaterial;
        label.Text.fontSize = 28f;
        label.Text.alignment = TextAlignmentOptions.Center;
        label.Text.enableWordWrapping = false;
        label.Text.raycastTarget = false;
        label.Text.color = new Color(1f, 0.95f, 0.85f, 1f);
        label.Text.text = "";
        return true;
    }

    // ---------- How often ----------

    private static int Shown(string key)
    {
        _shown ??= Load();
        return _shown.TryGetValue(key, out int times) ? times : 0;
    }

    /// <summary>One hint on each line: its name, a space, and how often it was shown.</summary>
    internal static Dictionary<string, int> Read(IEnumerable<string> lines)
    {
        var shown = new Dictionary<string, int>();
        foreach (string line in lines)
        {
            int gap = line.LastIndexOf(' ');
            if (gap > 0 && int.TryParse(line.Substring(gap + 1), out int times) && times > 0)
            {
                shown[line.Substring(0, gap)] = times;
            }
        }
        return shown;
    }

    internal static List<string> Write(Dictionary<string, int> shown)
    {
        var lines = new List<string>();
        foreach (KeyValuePair<string, int> hint in shown)
        {
            lines.Add($"{hint.Key} {hint.Value}");
        }
        return lines;
    }

    private static Dictionary<string, int> Load()
    {
        try
        {
            string file = Path.Combine(Paths.ConfigPath, FileName);
            return File.Exists(file) ? Read(File.ReadAllLines(file)) : new Dictionary<string, int>();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("hand-hint-read", $"Couldn't read which hints were shown, so they start again. {e.Message}");
            return new Dictionary<string, int>();
        }
    }

    private static void Save()
    {
        try
        {
            File.WriteAllLines(Path.Combine(Paths.ConfigPath, FileName), Write(_shown));
        }
        catch (Exception e)
        {
            Plugin.LogOnce("hand-hint-write", $"Couldn't write down which hints were shown. {e.Message}");
        }
    }
}
