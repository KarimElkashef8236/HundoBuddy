using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What your hands carry aboard, such as a power cell.
///
/// The game can only hold tools. So the item stays in your bag the whole time and the hand shows a picture of it.
/// Whatever interrupts you, a menu, a dead controller or your own death, the item is where the game knows it.
/// </summary>
internal static class HandCarry
{
    private sealed class Load
    {
        public Pickupable Item;
        public TechType Type;
        public float Since;
        public GameObject Picture;
    }

    public const float Least = 0.3f; // Seconds to carry something, so that a hand that opens by accident puts nothing in.

    private static readonly Load[] Loads = { new(), new() };
    private static readonly List<InventoryItem> Fitting = new();
    private static readonly List<float> Charges = new();

    /// <summary>What this hand carries, or null.</summary>
    public static Pickupable Item(int hand) => Loads[hand].Item;

    public static bool Carries(int hand, TechType type) => Loads[hand].Item && Loads[hand].Type == type;

    /// <summary>Whether a hand can carry something. The game draws your tool in the right one.</summary>
    public static bool Free(int hand) => hand == 0 || Inventory.main.GetHeld() == null;

    /// <param name="item">Has to be in your bag.</param>
    public static void Take(int hand, Pickupable item)
    {
        Drop(hand);
        Load load = Loads[hand];
        load.Item = item;
        load.Type = item.GetTechType();
        load.Since = Time.unscaledTime;
        FriendCarry.Tell(hand, load.Type);
    }

    /// <summary>Every frame while the hand carries something. False when it can't any longer.</summary>
    public static bool Keep(int hand)
    {
        Load load = Loads[hand];
        if (!load.Item || !Inventory.main.Contains(load.Item) || !Free(hand))
        {
            return false;
        }
        if (!load.Picture) // Also after you got a new body.
        {
            load.Picture = HandPicture.Make(load.Type, HelmWheelHands.Wrist(hand), HelmWheelHands.Palm(hand), hand == 0);
        }
        return true;
    }

    /// <summary>The hand is empty again.</summary>
    /// <param name="seconds">For how long it carried it.</param>
    /// <returns>What it carried. It is still in the bag, unless something took it out since.</returns>
    public static Pickupable Drop(int hand, out float seconds)
    {
        Load load = Loads[hand];
        Pickupable item = load.Item;
        seconds = Time.unscaledTime - load.Since;
        load.Item = null;
        if (load.Picture)
        {
            UnityEngine.Object.Destroy(load.Picture);
        }
        load.Picture = null;
        FriendCarry.Tell(hand, TechType.None);
        return item;
    }

    public static void Drop(int hand) => Drop(hand, out _);

    /// <summary>The fullest item in your bag that fits, or null. Things without a charge are all as good.</summary>
    /// <param name="hand">The hand that wants it. What the other one carries is taken.</param>
    public static Pickupable FromBag(int hand, Func<InventoryItem, bool> fits)
    {
        Pickupable taken = Loads[1 - hand].Item;
        Fitting.Clear();
        Charges.Clear();
        foreach (InventoryItem item in (IEnumerable<InventoryItem>)Inventory.main.container)
        {
            if (item.item && item.item != taken && fits(item))
            {
                Fitting.Add(item);
                Charges.Add(item.item.GetComponent<IBattery>()?.charge ?? 0f);
            }
        }
        int best = HandReach.Fullest(Charges);
        Pickupable found = best < 0 ? null : Fitting[best].item;
        Fitting.Clear();
        return found;
    }

    /// <summary>The bag's own entry for an item, or null when it isn't in there any more.</summary>
    public static InventoryItem InBag(Pickupable item)
    {
        if (item)
        {
            foreach (InventoryItem entry in (IEnumerable<InventoryItem>)Inventory.main.container)
            {
                if (entry.item == item)
                {
                    return entry;
                }
            }
        }
        return null;
    }
}
