using System;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What only a base could do before, for players who live in the Cyclops.
///
/// Upgrades: the first modules and arms for the Seamoth and the Prawn Suit are made at a moonpool's console and nowhere
/// else, and the workbench only improves them. Without a base you never get any. The Cyclops's own fabricator now has
/// them too, in a tab of their own. What you have to find first, and what it costs, stays as it is. Nitrox shares what a
/// fabricator is making by its name, so friends without HundoBuddy see it and can take it out as well.
///
/// Terminal: the game's Cyclops has a finished terminal in the launch bay to name and paint what is docked there, just
/// like the one in a moonpool. It was switched off before the game came out. This switches it on and connects it.
/// </summary>
internal static class ShipWorkshop
{
    internal const string Tab = "HundoBuddyVehicles";
    private const string Fabricator = "CyclopsFabricator", Console = "SeamothUpgrades";
    private const float LookEvery = 0.5f;

    private static ConfigEntry<bool> _upgrades, _terminal;

    private static CraftNode _tab;
    private static bool _tabIn;

    private static SubRoot _ship;
    private static float _nextLook;
    private static GameObject _access, _paint, _idle;
    private static SubNameInput _input;
    private static TextMeshProUGUI _idleText;
    private static VehicleDockingBay _bay;
    private static Vehicle _shown;
    private static bool _shownOnce;

    /// <summary>Makes the settings. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config)
    {
        _upgrades = config.Bind("Cyclops", "VehicleUpgradesAboard", true,
            "Make Seamoth and Prawn Suit upgrades at the Cyclops's own fabricator, without building a moonpool.");
        _terminal = config.Bind("Cyclops", "LaunchBayTerminal", true,
            "Switch on the terminal in the Cyclops's launch bay, where you name and paint the docked Seamoth or Prawn Suit.");
    }

    /// <summary>Queues the hooks and starts listening. Called once, from Hooks.Initialize.</summary>
    public static void Register()
    {
        Hooks.Add(Hooks.Game, "uGUI_CraftingMenu", "CreateIcon", typeof(ShipWorkshop), postfix: nameof(CreateIcon_Postfix));
        Hooks.Add(Hooks.Game, "uGUI_CraftingMenu", "GetIconMetrics", typeof(ShipWorkshop), postfix: nameof(GetIconMetrics_Postfix));
        Hooks.Add(Hooks.Game, "TooltipFactory", "CraftNode", typeof(ShipWorkshop), prefix: nameof(CraftNode_Prefix));
    }

    /// <summary>Called every frame, once Nitrox has loaded.</summary>
    public static void Tick()
    {
        if (Time.unscaledTime < _nextLook || !Player.main)
        {
            return;
        }
        _nextLook = Time.unscaledTime + LookEvery;
        if (_tabIn != _upgrades.Value)
        {
            ShowTab(_upgrades.Value);
        }
        SubRoot sub = Player.main.currentSub;
        if (!sub || !sub.isCyclops || sub.subDestroyed || !_terminal.Value)
        {
            // Left switched on when you step out, as friends may still use theirs and it can be seen through the hatch.
            if (_access && !_terminal.Value)
            {
                _access.SetActive(false);
                Forget();
            }
            return;
        }
        if (sub != _ship)
        {
            SwitchOn(sub);
        }
        if (_input)
        {
            Connect();
        }
    }

    /// <summary>Called when a multiplayer session ends, before the next Tick.</summary>
    public static void Reset() => Forget();

    private static void Forget()
    {
        _ship = null;
        _access = _paint = _idle = null;
        _input = null;
        _idleText = null;
        _bay = null;
        _shown = null;
        _shownOnce = false;
    }

    // ---------- Upgrades in the ship's fabricator ----------

    private static void ShowTab(bool show)
    {
        _tabIn = show;
        CraftNode menu = CraftTree.GetTree(CraftTree.Type.CyclopsFabricator).nodes;
        if (show)
        {
            _tab ??= MakeTab(CraftTree.GetTree(CraftTree.Type.SeamothUpgrades).nodes);
            menu.AddNode(_tab);
        }
        else if (_tab != null)
        {
            menu.RemoveNode(_tab);
        }
    }

    /// <summary>One tab that holds a copy of a whole menu.</summary>
    internal static CraftNode MakeTab(CraftNode menu)
    {
        var tab = new CraftNode(Tab, TreeAction.Expand);
        foreach (CraftNode node in menu)
        {
            tab.AddNode(CopyOf(node));
        }
        return tab;
    }

    private static CraftNode CopyOf(CraftNode node)
    {
        var copy = (CraftNode)node.Copy();
        foreach (CraftNode child in node)
        {
            copy.AddNode(CopyOf(child));
        }
        return copy;
    }

    private static readonly FieldInfo NodeIcon =
        AccessTools.Inner(typeof(uGUI_CraftingMenu), "Node")?.GetField("icon", AccessTools.all);

    // The game looks up the picture and the name of a tab under the name of its menu. Ours come from another menu.
    // Postfix on uGUI_CraftingMenu.CreateIcon(Node node, RectTransform canvas, float size, float x, float y).
    public static void CreateIcon_Postfix(TreeNode __0, string ___id)
    {
        if (___id != Fabricator || !IsOurs(__0) || NodeIcon?.GetValue(__0) is not uGUI_ItemIcon icon || !icon)
        {
            return;
        }
        Sprite picture = __0.id == Tab
            ? SpriteManager.Get(TechType.BaseUpgradeConsole)
            : SpriteManager.Get(SpriteManager.Group.Category, $"{Console}_{__0.id}", SpriteManager.defaultSprite);
        icon.SetForegroundSprite(picture);
    }

    // The game draws a menu as a block only if there is no tab in it. Ours turned the ship's modules into one column of up
    // to nine icons, far up and down in a headset.
    // Postfix on uGUI_CraftingMenu.GetIconMetrics(canvas, Node node, int index, int siblings, grid, out size, out x, out y).
    public static void GetIconMetrics_Postfix(TreeNode __1, int __2, int __3, float __5, ref float __6, ref float __7, string ___id)
    {
        TreeNode menu = __1.parent;
        if (___id != Fabricator || menu == null || !menu.isRoot)
        {
            return;
        }
        int tab = 0;
        while (tab < __3 && menu[tab].id != Tab)
        {
            tab++;
        }
        if (tab < __3)
        {
            Vector2 place = PlaceFor(__2, tab, __3);
            __6 += place.x * __5; // The game has put everything in the first column.
            __7 = place.y * __5;
        }
    }

    /// <summary>
    /// Where an icon goes, in icons to the right of the first column and up from the middle. The ship's own modules form the
    /// block they are in without the tab. The tab stands to the right of it, because what it opens appears on its right.
    /// </summary>
    internal static Vector2 PlaceFor(int index, int tab, int icons)
    {
        int modules = icons - 1;
        int columns = Mathf.CeilToInt(Mathf.Sqrt(modules));
        if (index == tab)
        {
            return new Vector2(columns, 0f);
        }
        if (index > tab)
        {
            index--; // Learned while the menu was open, so it was added after the tab.
        }
        int row = index / columns, lastRow = (modules - 1) / columns;
        return new Vector2(index - row * columns, 0.5f * lastRow - row);
    }

    private static bool IsOurs(TreeNode node)
    {
        // Our tab, or a tab right inside it. The modules themselves already have the right picture.
        return node != null && (node.id == Tab || node.parent != null && node.parent.id == Tab);
    }

    // Prefix on TooltipFactory.CraftNode(string label, bool expanded, TooltipData data).
    public static void CraftNode_Prefix(ref string __0) => __0 = LabelFor(__0);

    /// <summary>The game's own name for one of our tabs, or the label as it was.</summary>
    internal static string LabelFor(string label)
    {
        const string start = Fabricator + "Menu_";
        if (label == null || !label.StartsWith(start, StringComparison.Ordinal))
        {
            return label;
        }
        string tab = label.Substring(start.Length);
        return tab == Tab ? nameof(TechType.BaseUpgradeConsole) : $"{Console}Menu_{tab}";
    }

    // ---------- The terminal in the launch bay ----------

    private static void SwitchOn(SubRoot ship)
    {
        Forget();
        _ship = ship;
        Transform access = ship.transform.Find("DockedVehicleAccess");
        Transform screen = access ? access.Find("GUIScreen") : null;
        Transform paint = screen ? screen.Find("CustomizeScreen") : null;
        Transform idle = screen ? screen.Find("BuildScreen") : null;
        SubNameInput input = paint ? paint.GetComponent<SubNameInput>() : null;
        _bay = ship.GetComponentInChildren<VehicleDockingBay>(true);
        if (!input || !idle || !_bay)
        {
            Plugin.LogOnce("bay-terminal", "Couldn't find the terminal in the Cyclops's launch bay. It stays switched off.");
            return;
        }
        _access = access.gameObject;
        _paint = paint.gameObject;
        _idle = idle.gameObject;
        _input = input;
        _idleText = idle.GetComponentInChildren<TextMeshProUGUI>(true);
        // Made for a button the game never got. Only its line of text is used, to say that nothing is docked.
        foreach (Transform part in idle)
        {
            part.gameObject.SetActive(_idleText && part == _idleText.transform);
        }
        _access.SetActive(true);
        foreach (Canvas canvas in _access.GetComponentsInChildren<Canvas>(true))
        {
            canvas.enabled = true; // From here on the game switches it with the deck you are on, like its other screens.
        }
        MakeSolid();
        Plugin.Verbose("Switched on the terminal in the Cyclops's launch bay.");
    }

    // Shows what is docked now. The two screens never show together.
    private static void Connect()
    {
        Vehicle docked = _bay.GetDockedVehicle();
        if (_shownOnce && docked == _shown)
        {
            return;
        }
        _shownOnce = true;
        _shown = docked;
        bool any = docked && docked.subName;
        _paint.SetActive(any);
        _idle.SetActive(!any);
        // After switching its screen on, because it only reads the name and colours of a vehicle while it is on. Nitrox
        // sends nothing while this runs, and sends every change you make afterwards as it does in a moonpool.
        _input.SetTarget(any ? docked.subName : null);
        if (!any && _idleText)
        {
            _idleText.text = Language.main.Get("SubmersibleNotDocked");
        }
    }

    // Aboard with Nitrox you walk through an invisible second Cyclops. Without this you would walk through the terminal.
    private static void MakeSolid()
    {
        Transform copy = NitroxBridge.WalkingCopy();
        Transform access = copy ? copy.Find("DockedVehicleAccess") : null;
        if (!access)
        {
            return;
        }
        foreach (Transform part in access)
        {
            part.gameObject.SetActive(part.GetComponent<Collider>());
        }
        access.gameObject.SetActive(true);
    }
}
