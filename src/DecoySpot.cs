using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The tube that decoys are loaded into, in the middle of the upper deck. Close your hand there and a decoy from your
/// bag is in it, open your hand there and it is loaded.
///
/// The decoy goes from the bag into the tube in one step, as it does in the tube's menu. So Nitrox shares and stores it,
/// and both games count it and play the sound by themselves.
/// </summary>
internal sealed class DecoySpot : ShipSpot
{
    private readonly CyclopsDecoyLoadingTube _tube;
    private readonly ConfigEntry<bool> _on;
    private readonly ReachBox _box;

    private DecoySpot(CyclopsDecoyLoadingTube tube, ReachBox box, ConfigEntry<bool> on) : base(tube)
    {
        _tube = tube;
        _box = box;
        _on = on;
    }

    public static void Add(SubRoot ship, List<ShipSpot> spots, ConfigEntry<bool> on)
    {
        foreach (CyclopsDecoyLoadingTube tube in ship.GetComponentsInChildren<CyclopsDecoyLoadingTube>(true))
        {
            if (tube.TryGetComponent(out BoxCollider box))
            {
                spots.Add(new DecoySpot(tube, ReachBox.Of(box, ship.transform), on));
            }
        }
    }

    public override string Name => "decoy tube";

    public override float TellsWithin => 0.1f;

    public override string Hint(int hand, out string key)
    {
        key = "decoy";
        return "Close your grip to take a decoy," + OrPoint;
    }

    public override string Doing(int hand, out string key)
    {
        key = "decoy-in";
        return Distance(ShipHands.Palm(hand)) == 0f ? "Open your hand to load it." : null;
    }

    public override float Outside(Vector3 palm) => _box.Distance(palm, float.MaxValue);

    // The zone you click on is a cube of a metre, which is generous already.
    public override float Distance(Vector3 palm) => _box.Distance(palm, 0f);

    public override bool Ready(int hand) =>
        _on.Value && _tube.isActiveAndEnabled && _tube.decoySlots != null && HandCarry.Free(hand)
        && Inventory.main.container.GetCount(TechType.CyclopsDecoy) > (HandCarry.Carries(1 - hand, TechType.CyclopsDecoy) ? 1 : 0);

    public override bool Shared(int hand) => true;

    public override bool Take(int hand, Vector3 palm)
    {
        if (IsFull())
        {
            Note(hand, "refused, it is full");
            return false;
        }
        Pickupable decoy = HandCarry.FromBag(hand, IsDecoy);
        if (!decoy)
        {
            return false;
        }
        HandCarry.Take(hand, decoy);
        return true;
    }

    private static bool IsDecoy(InventoryItem item) => item.item.GetTechType() == TechType.CyclopsDecoy;

    private bool IsFull()
    {
        if (_tube.decoySlots.GetFreeSlot(EquipmentType.DecoySlot, out _))
        {
            return false;
        }
        GameMessages.Show("The decoy tube is full.");
        RefusedPress.Buzz();
        return true;
    }

    public override bool Hold(int hand, Vector3 palm, Vector3 pulled) => HandCarry.Keep(hand);

    public override void LetGo(int hand, Vector3 palm, bool opened)
    {
        Pickupable decoy = HandCarry.Drop(hand, out float seconds);
        if (!decoy || !opened)
        {
            return;
        }
        InventoryItem item = seconds < HandCarry.Least || Distance(palm) > 0f ? null : HandCarry.InBag(decoy);
        if (item == null)
        {
            Soft(hand);
        }
        else if (!IsFull() && ((IItemsContainer)_tube.decoySlots).AddItem(item)) // Your friend may have been faster.
        {
            Firm(hand);
            Note(hand, "loaded");
        }
    }
}
