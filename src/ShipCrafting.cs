using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// You craft and build aboard with what lies in the ship's lockers, without fetching it first.
///
/// Fabricators and workbenches that stand in the Cyclops, its own fabricator and the builder tool use what is in your bag
/// first, as always, and then what is in the lockers (see StoreNet.UseUp). Their menus, the tooltips and the pinned
/// recipes count both. What you take apart goes into your bag, as always.
///
/// The game's own code goes on running, because Nitrox tells your friend from the middle of it how far a building is. A
/// mod that builds in its own way leaves the friend with a blue outline. So the game only gets another answer to the two
/// questions it asks: how many of these are there, and is one of them used up now.
///
/// It asks Inventory.GetPickupCount and Inventory.DestroyItem. Those are not hooked, for two reasons. They are so short that
/// Mono may copy them into whoever calls them, and then a hook on them is never reached. And others ask them too, who must
/// not hear of the lockers: whether you gasp when hurt depends on a tank in your bag. Instead the question itself is
/// replaced in the five methods that craft, build or show a recipe. Those are long, so nothing copies them.
/// </summary>
internal static class ShipCrafting
{
    private static readonly HookGuard Guard = new("crafting with what is in the lockers");
    private static readonly Dictionary<TechType, int> Totals = new();

    private static ConfigEntry<bool> _on;
    private static AccessTools.FieldRef<uGUI_CraftingMenu, bool> _menuIsBehind;
    private static AccessTools.FieldRef<uGUI_PinnedRecipes, bool> _pinsAreBehind;
    private static bool _resolved;

    private static int _frame = -1, _touches, _version, _shown;
    private static bool _reached;
    private static Component _place;
    private static SubRoot _placeShip;
    private static bool _isAboard;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Cyclops", "CraftFromLockers", true,
            "In the Cyclops, fabricators, the workbench and the builder tool also use what lies in the ship's lockers, once your bag "
            + "has no more of it. Lockers whose label begins with Private or Mail are left alone.");

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "CrafterLogic", "IsCraftRecipeFulfilled", typeof(ShipCrafting), transpiler: nameof(Asks_Transpiler));
        Hooks.Add(Hooks.Game, "TooltipFactory", "WriteIngredients", typeof(ShipCrafting), transpiler: nameof(Asks_Transpiler),
            postfix: nameof(WriteIngredients_Postfix));
        Hooks.Add(Hooks.Game, "uGUI_RecipeEntry", "UpdateIngredients", typeof(ShipCrafting), transpiler: nameof(Pinned_Transpiler));
        Hooks.Add(Hooks.Game, "Inventory", "ConsumeResourcesForRecipe", typeof(ShipCrafting), transpiler: nameof(Crafts_Transpiler));
        Hooks.Add(Hooks.Game, "Constructable", "Construct", typeof(ShipCrafting), transpiler: nameof(Builds_Transpiler));
    }

    // ---------- The places in the game's code ----------

    /// <summary>
    /// Transpiler on CrafterLogic.IsCraftRecipeFulfilled(TechType) and TooltipFactory.WriteIngredients(ingredients, icons),
    /// which ask Inventory.GetPickupCount for each ingredient.
    /// </summary>
    public static IEnumerable<CodeInstruction> Asks_Transpiler(IEnumerable<CodeInstruction> instructions) =>
        Replace(instructions, AccessTools.Method(typeof(Inventory), nameof(Inventory.GetPickupCount)), nameof(Count), false);

    /// <summary>
    /// Transpiler on uGUI_RecipeEntry.UpdateIngredients(ItemsContainer container, bool ping), which asks the bag directly.
    /// </summary>
    public static IEnumerable<CodeInstruction> Pinned_Transpiler(IEnumerable<CodeInstruction> instructions) =>
        Replace(instructions, AccessTools.Method(typeof(ItemsContainer), nameof(ItemsContainer.GetCount)), nameof(CountPinned), false);

    /// <summary>Transpiler on Inventory.ConsumeResourcesForRecipe(TechType, AnimationDone).</summary>
    public static IEnumerable<CodeInstruction> Crafts_Transpiler(IEnumerable<CodeInstruction> instructions) =>
        Replace(instructions, AccessTools.Method(typeof(Inventory), nameof(Inventory.DestroyItem)), nameof(UseToCraft), false);

    /// <summary>
    /// Transpiler on Constructable.Construct(). Nitrox puts a call of its own into the same method, a few lines further down,
    /// after the part was used up. It finds its place by the lines around it, and those stay as they are.
    /// </summary>
    public static IEnumerable<CodeInstruction> Builds_Transpiler(IEnumerable<CodeInstruction> instructions) =>
        Replace(instructions, AccessTools.Method(typeof(Inventory), nameof(Inventory.DestroyItem)), nameof(UseToBuild), true);

    /// <summary>Calls a method of this class instead, wherever the game's code calls this one. It gets the same things.</summary>
    /// <param name="withThis">And at the end the object whose method it is in.</param>
    private static List<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions, MethodInfo asked, string answer, bool withThis)
    {
        var code = new List<CodeInstruction>(instructions);
        MethodInfo ours = AccessTools.Method(typeof(ShipCrafting), answer);
        int found = 0;
        for (int i = 0; asked != null && ours != null && i < code.Count; i++)
        {
            CodeInstruction one = code[i];
            if ((one.opcode != OpCodes.Callvirt && one.opcode != OpCodes.Call) || !Equals(one.operand, asked))
            {
                continue;
            }
            found++;
            if (withThis)
            {
                // Whatever jumps to the call has to pass by here as well.
                var self = new CodeInstruction(OpCodes.Ldarg_0) { labels = new List<Label>(one.labels) };
                one.labels.Clear();
                code.Insert(i++, self);
            }
            one.opcode = OpCodes.Call;
            one.operand = ours;
        }
        if (found == 0)
        {
            Plugin.LogOnce("craft-" + answer, "This version of the game crafts in another way, so the ship's lockers aren't used for it everywhere.");
        }
        return code;
    }

    // ---------- The answers ----------

    // In the place of Inventory.GetPickupCount(TechType).
    public static int Count(Inventory bag, TechType type) => bag.GetPickupCount(type) + InLockers(type);

    // In the place of ItemsContainer.GetCount(TechType), for the pinned recipes.
    public static int CountPinned(ItemsContainer bag, TechType type) => bag.GetCount(type) + InLockers(type);

    // In the place of Inventory.DestroyItem(TechType, bool). The game's own way for the bag, so Nitrox tells of that.
    public static bool UseToCraft(Inventory bag, TechType type, bool generics) =>
        bag.DestroyItem(type, generics) || UseFromLockers(type, Crafter());

    // The same for something that is being built. False makes the game stop there, as when a part is missing.
    public static bool UseToBuild(Inventory bag, TechType type, bool generics, Constructable building) =>
        bag.DestroyItem(type, generics) || UseFromLockers(type, building);

    /// <summary>How many of it whoever crafts here could use out of the lockers. 0 when the lockers don't count.</summary>
    internal static int InLockers(TechType type)
    {
        if (!Guard.On)
        {
            return 0;
        }
        try
        {
            return Reaches(Crafter()) ? CountAll(type) : 0;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return 0;
        }
    }

    private static bool UseFromLockers(TechType type, object place)
    {
        if (!Guard.On)
        {
            return false;
        }
        try
        {
            // Counted first: with a part missing, the builder tool asks in every frame.
            return Reaches(place) && CountAll(type) > 0 && StoreNet.UseUp(type) != null;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return false;
        }
    }

    /// <summary>The machine whose menu is open. It stays that while it takes what it needs. Null for the builder tool and the PDA.</summary>
    private static object Crafter()
    {
        uGUI ui = uGUI.main;
        return ui && ui.craftingMenu ? ui.craftingMenu.client : null;
    }

    /// <summary>
    /// Whether the lockers count: only aboard, and only for what is in the same ship, so not for the mobile vehicle bay. In a
    /// game without costs nothing is used, but the builder tool still asks for each part, and gets only what is in the bag.
    /// </summary>
    /// <param name="place">What crafts or is being built. Null when that is nowhere yet.</param>
    private static bool Reaches(object place)
    {
        SubRoot ship = StoreNet.Ship;
        if (!_on.Value || !ship || !StoreNet.CanMove || !GameModeUtils.RequiresIngredients())
        {
            return false;
        }
        if (place == null)
        {
            return true;
        }
        var thing = place as Component;
        if (!thing)
        {
            return false;
        }
        if (!ReferenceEquals(thing, _place) || !ReferenceEquals(ship, _placeShip))
        {
            _place = thing;
            _placeShip = ship;
            _isAboard = thing.GetComponentInParent<SubRoot>() == ship;
        }
        return _isAboard;
    }

    /// <summary>
    /// An open menu asks for a few hundred ingredients at once. So everything is added up at the first question, and again
    /// after something has moved, and in the next frame.
    /// </summary>
    private static int CountAll(TechType type)
    {
        if (_frame != Time.frameCount || _touches != StoreNet.Touches || _version != StoreNet.Version)
        {
            _frame = Time.frameCount;
            _touches = StoreNet.Touches;
            _version = StoreNet.Version;
            AddUp(StoreNet.Stores, Totals);
        }
        return Totals.TryGetValue(type, out int count) ? count : 0;
    }

    /// <summary>What can be used out of all these, by kind.</summary>
    internal static void AddUp<T>(List<T> shelves, Dictionary<TechType, int> into) where T : Shelf
    {
        into.Clear();
        for (int i = 0; i < shelves.Count; i++)
        {
            if (shelves[i].Gives)
            {
                foreach (KeyValuePair<TechType, int> kind in shelves[i].Inside)
                {
                    into[kind.Key] = (into.TryGetValue(kind.Key, out int before) ? before : 0) + kind.Value;
                }
            }
        }
    }

    // ---------- What you see ----------

    // Postfix on TooltipFactory.WriteIngredients(IList<Ingredient> ingredients, List<TooltipIcon> icons). It has just added a
    // picture with a text for each ingredient.
    public static void WriteIngredients_Postfix(IList<Ingredient> __0, List<TooltipIcon> __1)
    {
        if (!Guard.On || __0 == null || __1 == null || __1.Count < __0.Count || !Inventory.main)
        {
            return;
        }
        try
        {
            for (int i = 0; i < __0.Count; i++)
            {
                int at = __1.Count - __0.Count + i;
                string text = Mark(__1[at].text, __0[i].amount, Inventory.main.GetPickupCount(__0[i].techType), InLockers(__0[i].techType));
                __1[at] = new TooltipIcon(__1[at].sprite, text);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>
    /// Adds how many will come out of the lockers. When there are too few in all, the game itself says in red how many there
    /// are, and that number has the lockers in it.
    /// </summary>
    internal static string Mark(string text, int needed, int inBag, int inLockers)
    {
        int missing = needed - inBag;
        return missing > 0 && inLockers >= missing ? $"{text}\n<size=80%>{missing} from lockers</size>" : text;
    }

    /// <summary>Called every frame. The game looks at its lists only when something moves in your bag.</summary>
    public static void Tick()
    {
        bool reaches = Guard.On && Reaches(Crafter());
        if ((reaches == _reached && (!reaches || _shown == StoreNet.Version)) || !uGUI.main)
        {
            return;
        }
        _reached = reaches;
        _shown = StoreNet.Version;
        if (!Resolve())
        {
            return;
        }
        if (Crafter() != null)
        {
            _menuIsBehind(uGUI.main.craftingMenu) = true;
        }
        if (uGUI.main.pinnedRecipes)
        {
            _pinsAreBehind(uGUI.main.pinnedRecipes) = true;
        }
    }

    /// <summary>The session ended. Tick sees by itself that the lockers don't count any more.</summary>
    public static void Reset()
    {
        _place = null;
        _placeShip = null;
        _frame = -1;
        Totals.Clear();
    }

    /// <summary>Whether this version of the game has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            try
            {
                _menuIsBehind = AccessTools.FieldRefAccess<uGUI_CraftingMenu, bool>("isDirty");
                _pinsAreBehind = AccessTools.FieldRefAccess<uGUI_PinnedRecipes, bool>("ingredientsDirty");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Open menus and pinned recipes don't notice when something moves in a locker: {e.Message}");
            }
        }
        return _menuIsBehind != null && _pinsAreBehind != null;
    }
}
