using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The tool wheel in VR: it only shows where you point, and acts once, when you let go of the stick.
///
/// SubmersedVR's wheel presses the slot under your hand the moment you reach it, and puts everything away while the hand
/// is in the middle, where it always starts. So opening the wheel took your tool away, every tool on the way was drawn
/// with its sound, and your friend saw them flicker. With an item in the open PDA it was worse: a press then means "put
/// this item here", so the slots you passed on the way were emptied.
///
/// A vehicle's wheel stays as it is: there a slot doesn't take anything away.
/// </summary>
internal static class ToolWheel
{
    internal const int Middle = -1;

    /// <summary>What letting go of the stick does.</summary>
    internal enum Choice { Nothing, Bind, Draw, PutAway }

    private static float _grown = 1.25f; // How much bigger the icon you point at is.

    private static readonly HookGuard Guard = new("the tool wheel");
    private static AccessTools.FieldRef<uGUI_QuickSlots, IQuickSlots> _slotsOf;
    private static ConfigEntry<bool> _middleEmptiesHand;
    private static bool _open;
    private static int _pointedAt = Middle;
    private static InventoryItem _toBind; // The item the laser was on when the wheel came up in the open PDA.

    public static void Bind(ConfigFile config) =>
        _middleEmptiesHand = config.Bind("Tools", "WheelMiddleEmptiesHand", false,
            "VR: letting go of the tool wheel in the middle puts your tool away. Off, you keep the tool you had. B always puts it away.");

    public static void Register()
    {
        const string Wheel = "SubmersedVR.VRQuickSlots";
        Hooks.Add(Hooks.Submersed, Wheel, "Update", typeof(ToolWheel), transpiler: nameof(Update_Transpiler));
        Hooks.Add(Hooks.Submersed, Wheel, "Activate", typeof(ToolWheel), postfix: nameof(Activate_Postfix));
        Hooks.Add(Hooks.Submersed, Wheel, "Deactivate", typeof(ToolWheel), postfix: nameof(Deactivate_Postfix));
    }

    // Transpiler on SubmersedVR.VRQuickSlots.Update. Its two calls to the slots come here first, with the wheel added.
    public static IEnumerable<CodeInstruction> Update_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        MethodInfo press = AccessTools.Method(typeof(IQuickSlots), nameof(IQuickSlots.SlotKeyDown));
        MethodInfo empty = AccessTools.Method(typeof(IQuickSlots), nameof(IQuickSlots.DeselectSlots));
        if (code.FindAll(c => c.Calls(press)).Count != 1 || code.FindAll(c => c.Calls(empty)).Count != 1)
        {
            Plugin.Log.LogWarning("This SubmersedVR version's tool wheel works in another way, so it still draws every tool you pass.");
            return code;
        }
        Redirect(code, press, nameof(PointAt));
        Redirect(code, empty, nameof(RestInMiddle));
        return code;
    }

    private static void Redirect(List<CodeInstruction> code, MethodInfo from, string to)
    {
        int at = code.FindIndex(c => c.Calls(from));
        // The old instruction becomes the first new one, so that jumps to it still arrive.
        code[at].opcode = OpCodes.Ldarg_0;
        code[at].operand = null;
        code.Insert(at + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ToolWheel), to)));
    }

    /// <summary>The hand reached a slot. Called by SubmersedVR's wheel, once per slot.</summary>
    public static void PointAt(IQuickSlots slots, int slot, uGUI_QuickSlots wheel)
    {
        if (IsMine(slots))
        {
            Highlight(slots, slot, wheel);
        }
        else
        {
            slots.SlotKeyDown(slot);
        }
    }

    /// <summary>The hand is in the middle. Called by SubmersedVR's wheel every frame, for your own slots only.</summary>
    public static void RestInMiddle(IQuickSlots slots, uGUI_QuickSlots wheel)
    {
        if (!IsMine(slots))
        {
            slots.DeselectSlots();
        }
        else if (_pointedAt != Middle)
        {
            Highlight(slots, Middle, wheel);
        }
    }

    private static bool IsMine(IQuickSlots slots) => _open && Guard.On && slots is QuickSlots;

    // Postfix on SubmersedVR.VRQuickSlots.Activate: the stick went down. Skipped at a helm, where the stick is the seat's.
    public static void Activate_Postfix(uGUI_QuickSlots __instance, bool __runOriginal)
    {
        if (!__runOriginal || !Guard.On)
        {
            return;
        }
        try
        {
            if (!(SlotsOf(__instance) is QuickSlots slots))
            {
                return; // In a vehicle.
            }
            _open = true;
            _toBind = PdaInUse() ? ItemDragManager.hoveredItem : null;
            Highlight(slots, Middle, __instance);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // Postfix on SubmersedVR.VRQuickSlots.Deactivate: the stick was let go.
    public static void Deactivate_Postfix(uGUI_QuickSlots __instance)
    {
        if (!_open)
        {
            return;
        }
        int slot = _pointedAt;
        InventoryItem item = _toBind;
        Reset();
        try
        {
            if (!(SlotsOf(__instance) is QuickSlots slots) || !Inventory.main || !Player.main)
            {
                return;
            }
            Highlight(slots, Middle, __instance); // As it was, for the next time.
            bool bindable = item != null && Inventory.main.GetCanBindItem(item);
            switch (Decide(slot, PdaInUse(), bindable, slots.GetActiveSlotID(), _middleEmptiesHand.Value))
            {
                case Choice.Bind:
                    // The game takes an item off the slot it is already on. Here you'd only be making sure.
                    if (slots.GetSlotItem(slot) != item)
                    {
                        slots.Bind(slot, item);
                    }
                    break;
                case Choice.Draw:
                    slots.SlotKeyDown(slot);
                    break;
                case Choice.PutAway:
                    slots.DeselectSlots();
                    break;
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <param name="slot">The slot you point at, or Middle.</param>
    /// <param name="pda">The PDA is open, where a slot takes the item you point at instead of giving you one.</param>
    /// <param name="item">There is such an item.</param>
    /// <param name="held">The slot of the tool in your hand. Pressing that again would put it away.</param>
    /// <param name="middleEmpties">The setting.</param>
    internal static Choice Decide(int slot, bool pda, bool item, int held, bool middleEmpties)
    {
        if (pda)
        {
            return slot != Middle && item ? Choice.Bind : Choice.Nothing;
        }
        if (slot == Middle)
        {
            return middleEmpties ? Choice.PutAway : Choice.Nothing;
        }
        return slot == held ? Choice.Nothing : Choice.Draw;
    }

    /// <summary>Shows what letting go would give you: a bigger, lit icon, or in the middle the tool you have.</summary>
    private static void Highlight(IQuickSlots slots, int slot, uGUI_QuickSlots wheel)
    {
        _pointedAt = slot;
        try
        {
            for (int i = 0; wheel.GetIcon(i) is uGUI_ItemIcon icon; i++)
            {
                bool lit = slot == Middle ? slots.IsToggled(i) : i == slot;
                icon.SetBackgroundSprite(lit ? wheel.spriteHighlighted : wheel.spriteNormal);
                icon.rectTransform.localScale = Vector3.one * (i == slot ? _grown : 1f);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>What the wheel shows: your own slots, a vehicle's, or nothing.</summary>
    private static IQuickSlots SlotsOf(uGUI_QuickSlots wheel) =>
        (_slotsOf ??= AccessTools.FieldRefAccess<uGUI_QuickSlots, IQuickSlots>("target"))(wheel);

    private static bool PdaInUse() => Player.main && Player.main.GetPDA() && Player.main.GetPDA().isInUse;

    /// <summary>The session ended, or the wheel closed.</summary>
    public static void Reset()
    {
        _open = false;
        _pointedAt = Middle;
        _toBind = null;
    }
}
