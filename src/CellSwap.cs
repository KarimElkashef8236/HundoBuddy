using System;

namespace HundoBuddy;

/// <summary>
/// Swapping a battery or power cell in the game's menu, so that it arrives at your friend.
///
/// The game puts the new one into the slot first and the old one into your bag afterwards, and Nitrox tells the others
/// in that order. In their game the old one is still in the slot when the new one comes. A full slot takes nothing, and
/// Nitrox doesn't look whether it did. Then the old one goes, and the slot stays empty: their Cyclops has less power
/// than yours until they join again.
///
/// So the old one goes first. The new one leaves the bag before that, which always makes room for the old one. It is
/// the same for tools and vehicles. Without a session the game does it its own way.
/// </summary>
internal static class CellSwap
{
    private static readonly HookGuard Guard = new("the order in which a battery is swapped");

    public static void Register() =>
        Hooks.Add(Hooks.Game, "EnergyMixin", "Select", typeof(CellSwap), prefix: nameof(Select_Prefix));

    // Prefix on EnergyMixin.Select(item). Null takes the battery out, which is one step and in order already.
    public static bool Select_Prefix(InventoryItem __0, StorageSlot ___batterySlot)
    {
        InventoryItem old = ___batterySlot?.storedItem;
        if (__0 == null || old == null || old == __0 || !Guard.On)
        {
            return true;
        }
        bool started = false;
        try
        {
            if (!__0.item || !old.item || !Inventory.main || !NitroxBridge.InSession(out _)
                || (__0.container != null && !__0.container.RemoveItem(__0, false, true)))
            {
                return true;
            }
            started = true;
            InOrder(___batterySlot.RemoveItem, () => Inventory.main.ForcePickup(old.item),
                () => ___batterySlot.AddItem(__0), () => Inventory.main.ForcePickup(__0.item));
            uGUI_IconNotifier.main.Play(__0.item.GetTechType(), uGUI_IconNotifier.AnimationType.To); // As the game does.
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
        return !started;
    }

    /// <summary>The swap itself. Whatever goes wrong on the way, the new one ends up in the slot or back in the bag.</summary>
    /// <param name="newIn">Says whether the slot took it.</param>
    internal static void InOrder(Action oldOut, Action oldToBag, Func<bool> newIn, Action newToBag)
    {
        try
        {
            oldOut();
            oldToBag();
        }
        finally
        {
            if (!newIn())
            {
                newToBag();
            }
        }
    }
}
