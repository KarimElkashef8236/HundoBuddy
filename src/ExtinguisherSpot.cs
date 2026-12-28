using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A fire extinguisher on the wall: take it, pull, and it is in your hand. Hold it in the empty bracket and close your
/// grip, and it hangs there again.
///
/// Both are the bracket's own click, so the check for a full bag comes first (see RefusedPress) and Nitrox shares the
/// bottle with its filling. The game only draws a new bottle when your hand is empty and it is your first. Somebody
/// who rips one off the wall wants to spray, so it is drawn in the other cases too.
///
/// Your hand is still at the bracket then, and its grip is also for running. So the bottle isn't hung back until that
/// hand was away from the bracket once.
/// </summary>
internal sealed class ExtinguisherSpot : ShipSpot
{
    private const float Margin = 0.12f, PullOff = 0.10f, Lost = 0.6f; // Metres.
    private const float ArrivesWithin = 3f; // Seconds. The game loads the bottle first.
    private const int GameDrawsIn = 2;      // Frames.

    private static ItemsContainer _bag; // While a bottle is on its way into it.
    private static float _until;
    private static InventoryItem _arrived;
    private static int _arrivedIn;
    private static ExtinguisherSpot _emptied; // Where a bottle was just taken, until the right hand is out of its reach.

    private readonly FireExtinguisherHolder _holder;
    private readonly ConfigEntry<bool> _on;
    private readonly ReachBox _box;
    private Vector3 _tookAt;

    private ExtinguisherSpot(FireExtinguisherHolder holder, ReachBox box, ConfigEntry<bool> on) : base(holder)
    {
        _holder = holder;
        _box = box;
        _on = on;
    }

    public static void Add(SubRoot ship, List<ShipSpot> spots, ConfigEntry<bool> on)
    {
        foreach (FireExtinguisherHolder holder in ship.GetComponentsInChildren<FireExtinguisherHolder>(true))
        {
            if (holder.TryGetComponent(out BoxCollider box))
            {
                spots.Add(new ExtinguisherSpot(holder, ReachBox.Of(box, ship.transform), on));
            }
        }
    }

    public override string Name => "extinguisher";

    public override string Hint(int hand, out string key)
    {
        key = _holder.hasTank ? "extinguisher" : "extinguisher-back";
        return (_holder.hasTank ? "Close your grip and pull it off," : "Close your grip to hang it up,") + OrPoint;
    }

    public override string Doing(int hand, out string key)
    {
        key = "extinguisher-pull";
        return "Pull it off.";
    }

    public override float Distance(Vector3 palm) => _box.Distance(palm, Margin);

    public override float Outside(Vector3 palm) => Math.Max(0f, _box.Distance(palm, float.MaxValue) - Margin);

    public override bool Ready(int hand) => _on.Value && _holder.isActiveAndEnabled && (_holder.hasTank || Brings(hand));

    /// <summary>Whether this hand has a bottle to hang up. The game always draws it in the right one.</summary>
    private bool Brings(int hand) =>
        hand == 1 && !ReferenceEquals(this, _emptied) && Inventory.main.GetHeldTool() is FireExtinguisher;

    public override bool Take(int hand, Vector3 palm)
    {
        if (_holder.hasTank)
        {
            _tookAt = palm;
            return true;
        }
        // The game hangs back the bottle that came into the bag last, whichever one you hold.
        IList<InventoryItem> bottles = Inventory.main.container.GetItems(TechType.FireExtinguisher);
        if (bottles != null && Inventory.main.GetHeldTool() is FireExtinguisher held
            && bottles[bottles.Count - 1].item.TryGetComponent(out FireExtinguisher last))
        {
            TradeFilling(held, last);
        }
        _holder.OnHandClick(Player.main.guiHand);
        if (_holder.hasTank)
        {
            Firm(hand);
        }
        Note(hand, _holder.hasTank ? "hung up" : "refused");
        return false;
    }

    /// <summary>Bottles only differ in how full they are. So this hangs up the one you hold. With one bottle, nothing changes.</summary>
    internal static void TradeFilling(FireExtinguisher held, FireExtinguisher hungBack) =>
        (held.fuel, hungBack.fuel) = (hungBack.fuel, held.fuel);

    public override bool Hold(int hand, Vector3 palm, Vector3 pulled)
    {
        if (!_holder.hasTank || (palm - _tookAt).magnitude > Lost) // Your friend was faster, or you walked away.
        {
            return false;
        }
        if (pulled.magnitude < PullOff)
        {
            return true;
        }
        bool fits = Inventory.main.HasRoomFor(TechType.FireExtinguisher);
        Note(hand, fits ? "pulled off" : "refused, the bag is full");
        if (fits)
        {
            Expect();
            Firm(hand);
            _emptied = this;
        }
        _holder.OnHandClick(Player.main.guiHand); // Says so itself when the bag is full.
        return false;
    }

    public override void LetGo(int hand, Vector3 palm, bool opened) => Note(hand, "let go before it came off");

    private static void Expect()
    {
        StopWaiting();
        _arrived = null;
        _until = Time.unscaledTime + ArrivesWithin;
        _bag = Inventory.main.container;
        _bag.onAddItem += Arrived;
    }

    private static void StopWaiting()
    {
        if (_bag != null)
        {
            _bag.onAddItem -= Arrived;
            _bag = null;
        }
    }

    private static void Arrived(InventoryItem item)
    {
        if (item != null && item.item && item.item.GetTechType() == TechType.FireExtinguisher)
        {
            _arrived = item;
            _arrivedIn = Time.frameCount;
            StopWaiting();
        }
    }

    /// <summary>Every frame, also when your hands are busy.</summary>
    /// <param name="rightPalm">Where it was last seen, in the ship's axes.</param>
    public static void Tick(float now, Vector3 rightPalm)
    {
        if (_emptied != null && _emptied.Distance(rightPalm) == float.MaxValue)
        {
            _emptied = null;
        }
        if (_bag != null && now > _until)
        {
            StopWaiting();
        }
        if (_arrived != null && Time.frameCount >= _arrivedIn + GameDrawsIn)
        {
            InventoryItem bottle = _arrived;
            _arrived = null;
            Draw(bottle);
        }
    }

    /// <summary>Takes the new bottle in hand, unless the game did already.</summary>
    private static void Draw(InventoryItem bottle)
    {
        if (!Inventory.main || bottle.container != Inventory.main.container || !HelmControls.HandsFree())
        {
            return;
        }
        QuickSlots slots = Inventory.main.quickSlots;
        int slot = slots.GetSlotByItem(bottle);
        // The game gives no slot to a second bottle. With an empty hand, the one that has a slot comes instead, filled like
        // the one you pulled off.
        if (slot < 0 && Inventory.main.GetHeld() == null)
        {
            slot = SlotOfAnother(slots, bottle);
        }
        if (slot < 0)
        {
            GameMessages.Show("The extinguisher is in your bag.");
        }
        else if (slots.GetActiveSlotID() != slot) // Selecting it twice would put it away.
        {
            slots.Select(slot);
        }
    }

    private static int SlotOfAnother(QuickSlots slots, InventoryItem bottle)
    {
        foreach (InventoryItem other in Inventory.main.container.GetItems(TechType.FireExtinguisher))
        {
            int slot = slots.GetSlotByItem(other);
            if (slot >= 0 && other.item.TryGetComponent(out FireExtinguisher bound)
                && bottle.item.TryGetComponent(out FireExtinguisher pulled))
            {
                TradeFilling(bound, pulled);
                return slot;
            }
        }
        return -1;
    }

    public static void Reset()
    {
        StopWaiting();
        _arrived = null;
        _emptied = null;
    }
}
