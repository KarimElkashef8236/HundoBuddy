using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy;

/// <summary>
/// A page with HundoBuddy's settings in the game's own options, both in the main menu and in the game.
///
/// The settings were only in a text file, so changing one meant taking the headset off. The page is made with the
/// game's own switches, sliders and lists, from whatever settings the plugin has. So the laser works on it like on the
/// other pages, and a new setting shows up by itself. What the text file says about a setting appears when you point at
/// it. A change counts at once and goes into the same file.
/// </summary>
internal static class OptionsPage
{
    private const string Diagnostics = "Diagnostics";
    // The page's own switch isn't on it: turned off there, it could only be turned on again in the text file.
    private const string OwnSection = "World", OwnKey = "SettingsInOptionsMenu";

    // In this order. The names on the right are for people; the ones on the left are those in the file.
    private static readonly KeyValuePair<string, string>[] Titles =
    {
        new("Controls", "Your controllers"),
        new("Performance", "Picture and speed"),
        new("Together", "Friends"),
        new("Hands", "Hands on avatars"),
        new("Movement", "Moving about"),
        new("Cyclops", "Cyclops"),
        new("Seaglide", "Seaglide"),
        new("Tools", "Tools"),
        new("Vehicles", "Vehicles"),
        new("World", "World"),
        new("Games", "Table tennis and pool"),
        new("TableTennis", "Table tennis"),
        new("Pool", "Pool table"),
        new("Voice", "Talking"),
        new("Sky", "Sky"),
        new("Creatures", "Creatures"),
        new("Prayer", "Prayer times"),
        new("Messages", "Messages"),
        new("Input", "Keys"),
        new(Diagnostics, "When something is wrong"),
    };

    // Read only while the game starts.
    private static readonly HashSet<string> AfterRestart = new() { "KeepNitroxHotkeys" };

    private static ConfigFile _config;
    private static ConfigEntry<bool> _on;

    public static void Bind(ConfigFile config)
    {
        _config = config;
        _on = config.Bind(OwnSection, OwnKey, true,
            "Show a HundoBuddy page with all these settings in the game's options menu, so you can change them with the headset on.");
    }

    // Last, so that the pages of SubmersedVR and Nitrox are there already.
    public static void Register() =>
        Hooks.Add(Hooks.Game, "uGUI_OptionsPanel", "AddTabs", typeof(OptionsPage), postfix: nameof(AddTabs_Postfix), priority: Priority.Last);

    // Postfix on uGUI_OptionsPanel.AddTabs, which runs each time the options are opened.
    public static void AddTabs_Postfix(uGUI_OptionsPanel __instance)
    {
        if (!_on.Value)
        {
            return;
        }
        try
        {
            int tab = __instance.AddTab(Plugin.Name);
            FitList(__instance.tabsContainer);
            __instance.AddHeading(tab, "Point at a line to read what it does");
            foreach (List<ConfigEntryBase> section in Sections(_config))
            {
                __instance.AddHeading(tab, Title(section[0].Definition.Section));
                foreach (ConfigEntryBase setting in section)
                {
                    Add(__instance, tab, setting);
                }
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("options-page", $"Couldn't make HundoBuddy's page in the options. The settings are still in the text file. {e}");
        }
    }

    /// <summary>
    /// Makes the lines in the list of pages a little lower when there are too many. With Nitrox and SubmersedVR it is
    /// exactly full, and one more page would lie on the Back button.
    /// </summary>
    private static void FitList(RectTransform list)
    {
        float space = list.parent is RectTransform middle ? middle.rect.height : 0f;
        if (space <= 0f)
        {
            return;
        }
        float gap = list.TryGetComponent(out VerticalLayoutGroup group) ? group.spacing : 0f;
        foreach (Transform line in list)
        {
            if (line.TryGetComponent(out LayoutElement size))
            {
                size.minHeight = LineHeight(list.childCount, space, gap, size.minHeight);
            }
        }
    }

    internal static float LineHeight(int lines, float space, float gap, float usual) => Mathf.Min(usual, (space + gap) / lines - gap);

    /// <summary>The settings that can be changed on the page, by section.</summary>
    internal static List<List<ConfigEntryBase>> Sections(ConfigFile config)
    {
        var sections = new List<List<ConfigEntryBase>>();
        foreach (KeyValuePair<ConfigDefinition, ConfigEntryBase> setting in config)
        {
            if (!CanShow(setting.Value) || (setting.Key.Section == OwnSection && setting.Key.Key == OwnKey))
            {
                continue;
            }
            List<ConfigEntryBase> section = sections.Find(s => s[0].Definition.Section == setting.Key.Section);
            if (section == null)
            {
                sections.Add(section = new List<ConfigEntryBase>());
            }
            section.Add(setting.Value);
        }
        sections.Sort((a, b) => Place(a[0].Definition.Section).CompareTo(Place(b[0].Definition.Section)));
        return sections;
    }

    // A section that isn't in the list goes just before the last one.
    private static int Place(string section)
    {
        int at = Array.FindIndex(Titles, t => t.Key == section);
        return at < 0 ? Titles.Length * 2 - 3 : at * 2;
    }

    private static string Title(string section)
    {
        int at = Array.FindIndex(Titles, t => t.Key == section);
        return at < 0 ? Words(section) : Titles[at].Value;
    }

    /// <summary>On or off, a number within limits, or one of a list. Anything else would need a keyboard.</summary>
    internal static bool CanShow(ConfigEntryBase setting) =>
        setting is ConfigEntry<bool> || setting.SettingType.IsEnum
        || (setting is ConfigEntry<float> && setting.Description.AcceptableValues is AcceptableValueRange<float>)
        || (setting is ConfigEntry<int> && setting.Description.AcceptableValues is AcceptableValueRange<int>);

    private static void Add(uGUI_OptionsPanel panel, int tab, ConfigEntryBase setting)
    {
        string label = Words(setting.Definition.Key), help = Help(setting);
        AcceptableValueBase limits = setting.Description.AcceptableValues;
        switch (setting)
        {
            case ConfigEntry<bool> onOff:
                panel.AddToggleOption(tab, label, onOff.Value, value => onOff.Value = value, help);
                break;
            case ConfigEntry<float> number when limits is AcceptableValueRange<float> range:
                float step = Step(range.MinValue, range.MaxValue);
                panel.AddSliderOption(tab, label, number.Value, range.MinValue, range.MaxValue, (float)number.DefaultValue, step,
                    value => number.Value = OnStep(value, step), SliderLabelMode.Float, step < 0.1f ? "0.00" : step < 1f ? "0.0" : "0", help);
                break;
            case ConfigEntry<int> whole when limits is AcceptableValueRange<int> range:
                panel.AddSliderOption(tab, label, whole.Value, range.MinValue, range.MaxValue, (int)whole.DefaultValue, 1f,
                    value => whole.Value = Mathf.RoundToInt(value), SliderLabelMode.Int, "0", help);
                break;
            default:
                Array choices = Enum.GetValues(setting.SettingType);
                string[] names = Array.ConvertAll(Enum.GetNames(setting.SettingType), name => Choice(setting.SettingType, name));
                panel.AddChoiceOption(tab, label, names, Array.IndexOf(choices, setting.BoxedValue), index => setting.BoxedValue = choices.GetValue(index), help);
                break;
        }
    }

    internal static string Help(ConfigEntryBase setting)
    {
        string usual = setting.DefaultValue is bool on ? on ? "on" : "off"
            : setting.DefaultValue is float number ? number.ToString("0.##")
            : setting.DefaultValue is Enum ? Choice(setting.SettingType, setting.DefaultValue.ToString()) : setting.DefaultValue.ToString();
        return setting.Description.Description + (AfterRestart.Contains(setting.Definition.Key) ? " Counts after a restart." : "") + $"\n\nUsually: {usual}";
    }

    /// <summary>What a choice is called: by its description, when it is still stored under an older name.</summary>
    internal static string Choice(Type type, string name)
    {
        var told = (DescriptionAttribute)Attribute.GetCustomAttribute(type.GetField(name), typeof(DescriptionAttribute));
        return told?.Description ?? Words(name);
    }

    /// <summary>"ShareMyHands" becomes "Share my hands".</summary>
    internal static string Words(string name)
    {
        var text = new StringBuilder(name.Length + 8);
        for (int i = 0; i < name.Length; i++)
        {
            bool starts = i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]);
            bool oneLetter = i + 1 >= name.Length || !char.IsUpper(name[i + 1]);
            text.Append(starts ? " " : "").Append(starts && oneLetter ? char.ToLowerInvariant(name[i]) : name[i]);
        }
        return text.Replace("You tube", "YouTube").ToString();
    }

    /// <summary>A round number that gives a slider 20 to 50 steps.</summary>
    internal static float Step(float from, float to)
    {
        float rough = (to - from) / 50f;
        float ten = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(rough)));
        float times = rough / ten;
        return ten * (times <= 1.001f ? 1f : times <= 2.001f ? 2f : times <= 5.001f ? 5f : 10f);
    }

    /// <summary>Without the crumbs of a slider, such as 0.14999.</summary>
    internal static float OnStep(float value, float step) => (float)Math.Round(Math.Round(value / step) * step, 4);
}
