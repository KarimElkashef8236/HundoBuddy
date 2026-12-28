using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// One of the six power cells at the Cyclops's engine: pull it out, push another one in.
///
/// Out and in are the same calls as in the game's own menu, so Nitrox shares and stores them, with the charge. A cell
/// that you pulled out is in your bag at once, and one that you push in is in your bag until it sits in its slot. The
/// hand carries a picture (see HandCarry). Open it at an empty slot and the cell goes in, anywhere else and it just
/// stays in the bag.
/// </summary>
internal sealed class PowerCellSpot : ShipSpot
{
    // Metres. The cells stand 0.6 tall and almost upright, half a metre apart.
    private const float Reach = 0.28f, UpAndDown = 0.2f, PullOut = 0.2f, Lost = 0.6f;

    private static readonly List<PowerCellSpot> Slots = new();

    private readonly EnergyMixin _slot;
    private readonly LiveMixin _ship;
    private readonly ConfigEntry<bool> _on;
    private readonly Vector3 _place;
    private readonly Vector3[] _tookAt = new Vector3[2];
    private readonly bool[] _stillHere = new bool[2]; // The hand pulled the cell out of here and hasn't left since.

    private PowerCellSpot(CyclopsBatteryHandTargetWrapper wrapper, Vector3 place, ConfigEntry<bool> on) : base(wrapper)
    {
        _slot = wrapper.batterySource;
        _ship = wrapper.subLiveMixin;
        _place = place;
        _on = on;
    }

    public static void Add(SubRoot ship, List<ShipSpot> spots, ConfigEntry<bool> on)
    {
        Slots.Clear();
        foreach (CyclopsBatteryHandTargetWrapper wrapper in ship.GetComponentsInChildren<CyclopsBatteryHandTargetWrapper>(true))
        {
            if (wrapper.batterySource && wrapper.subLiveMixin)
            {
                Vector3 place = ship.transform.InverseTransformPoint(wrapper.batterySource.transform.position);
                Slots.Add(new PowerCellSpot(wrapper, place, on));
            }
        }
        spots.AddRange(Slots);
    }

    public static void Reset() => Slots.Clear();

    public override string Name => "power cell";

    // The laser opens the game's own menu of cells here.
    public override string Hint(int hand, out string key)
    {
        bool full = _slot.HasItem();
        key = full ? "power-cell" : "power-cell-in";
        return (full ? "Close your grip and pull it out," : "Close your grip to put a power cell in,") + OrPoint;
    }

    public override string Doing(int hand, out string key)
    {
        bool carries = HandCarry.Item(hand);
        key = carries ? "power-cell-open" : "power-cell-pull";
        return carries ? "Open your hand at an empty slot\nto put it in." : "Pull it out.";
    }

    public override float Outside(Vector3 palm) => Math.Max(0f, From(palm, _place, Eyes.y) - Reach);

    public override float Distance(Vector3 palm) => HandReach.Within(From(palm, _place, Eyes.y), Reach);

    /// <summary>How far a palm is from a cell, for somebody with their eyes this high.</summary>
    internal static float From(Vector3 palm, Vector3 cell, float eyes) =>
        HandReach.FromUpright(SpotZone.Lowered(palm, cell.y, eyes), cell, UpAndDown);

    public override bool Ready(int hand) => _on.Value && Works && HandCarry.Free(hand);

    /// <summary>In a wreck the slots belong to nobody.</summary>
    private bool Works => _slot && _slot.allowBatteryReplacement && _ship && _ship.IsAlive();

    /// <summary>Once the other hand has the cell, the slot is free for this one.</summary>
    public override bool Shared(int hand) => HandCarry.Item(1 - hand);

    public override bool Take(int hand, Vector3 palm)
    {
        if (_slot.HasItem())
        {
            _tookAt[hand] = palm;
            return true;
        }
        Pickupable cell = HandCarry.FromBag(hand, _slot.Filter);
        if (!cell)
        {
            GameMessages.Show("No power cell in your bag.");
            RefusedPress.Buzz();
            Note(hand, "refused, none in the bag");
            return false;
        }
        HandCarry.Take(hand, cell);
        _stillHere[hand] = false;
        return true;
    }

    public override bool Hold(int hand, Vector3 palm, Vector3 pulled)
    {
        if (HandCarry.Item(hand))
        {
            _stillHere[hand] &= Distance(palm) < float.MaxValue;
            return HandCarry.Keep(hand);
        }
        // Your friend was faster, you walked away, or you drew a tool.
        if (!Works || !_slot.HasItem() || (palm - _tookAt[hand]).magnitude > Lost || !HandCarry.Free(hand))
        {
            return false;
        }
        return pulled.magnitude < PullOut || PulledOut(hand);
    }

    private bool PulledOut(int hand)
    {
        GameObject stored = _slot.GetBatteryGameObject();
        Pickupable cell = stored ? stored.GetComponent<Pickupable>() : null;
        if (!cell)
        {
            return false;
        }
        if (!Inventory.main.HasRoomFor(cell))
        {
            ErrorMessage.AddError(Language.main.Get("InventoryFull")); // As the game itself says it.
            RefusedPress.Buzz();
            Note(hand, "refused, the bag is full");
            return false;
        }
        _slot.Select(null);
        if (!Inventory.main.Contains(cell))
        {
            return false;
        }
        HandCarry.Take(hand, cell);
        _stillHere[hand] = true;
        Firm(hand);
        Note(hand, "pulled out");
        if (cell.TryGetComponent(out IBattery battery))
        {
            GameMessages.Show($"Power cell: {HandReach.Percent(battery.charge, battery.capacity)}%");
        }
        return true;
    }

    public override void LetGo(int hand, Vector3 palm, bool opened)
    {
        Pickupable cell = HandCarry.Drop(hand, out float seconds);
        if (!cell || !opened)
        {
            return;
        }
        InventoryItem item = seconds < HandCarry.Least ? null : HandCarry.InBag(cell);
        // A cell comes out before the hand is out of its slot's reach. Opening it there would put it straight back.
        PowerCellSpot slot = item == null ? null : EmptyAt(palm, item, _stillHere[hand] ? this : null);
        if (slot != null)
        {
            slot._slot.Select(item);
            if (slot._slot.HasItem())
            {
                Firm(hand);
                Note(hand, "put in");
                return;
            }
        }
        Soft(hand);
    }

    private static PowerCellSpot EmptyAt(Vector3 palm, InventoryItem item, PowerCellSpot except)
    {
        PowerCellSpot nearest = null;
        float best = float.MaxValue;
        foreach (PowerCellSpot spot in Slots)
        {
            float distance = spot.Distance(palm);
            if (distance < best && !ReferenceEquals(spot, except) && !spot.Gone && spot.Works && !spot._slot.HasItem() && spot._slot.Filter(item))
            {
                best = distance;
                nearest = spot;
            }
        }
        return nearest;
    }
}
