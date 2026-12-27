using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Eggs and tank creatures aboard don't get lost when something goes wrong around the aquarium.
///
/// When a Cyclops is destroyed, what is in its lockers stays inside the wreck, where nobody can reach it. For a
/// cuddlefish that would be the end of the only one you may ever find. So they come to your bag. One game does it: the
/// one that decides about the wreck, and another only when that one hasn't after a while. Without room they wait in the
/// wreck, also until you play again. When both games do it in the same moment, ItemCrossing settles who has it.
/// </summary>
internal static class EggRescue
{
    private sealed class Wreck
    {
        public SubRoot Ship;
        public float FoundAt;
        public bool Asked;
    }

    private const float LookEvery = 3f, OthersAfter = 9f;

    private static readonly ShipSystems.Faults Trouble = new("egg-rescue", "Couldn't look for eggs in the wreck of a Cyclops. They stay in there");
    private static readonly List<Wreck> Wrecks = new();
    private static readonly List<Pickupable> Inside = new();
    private static float _nextLook;

    private static bool IsPrecious(Pickupable item) => item.GetComponent<CreatureEgg>() || EggTank.IsTankBorn(item);

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (Trouble.Off || !ShipHome.InSession || !Inventory.main)
        {
            return;
        }
        try
        {
            if (Time.unscaledTime >= _nextLook)
            {
                _nextLook = Time.unscaledTime + LookEvery;
                Search();
            }
        }
        catch (Exception e)
        {
            Trouble.Note(e);
        }
    }

    public static void Reset() => Wrecks.Clear();

    private static void PutInBag(Pickupable thing)
    {
        thing.destroyOnDeath = false;
        Inventory.main.container.UnsafeAdd(new InventoryItem(thing)); // That also takes it out of where it was.
    }

    // ---------- Wrecks ----------

    private static void Search()
    {
        ShipSystems.FindShip(near =>
        {
            Look(near);
            return false; // All of them.
        });
        GameObject root = LargeWorldStreamer.main ? LargeWorldStreamer.main.globalRoot : null;
        for (int i = 0; root && i < root.transform.childCount; i++)
        {
            if (root.transform.GetChild(i).TryGetComponent(out SubRoot far))
            {
                Look(far);
            }
        }
        Wrecks.RemoveAll(w => !w.Ship);
        foreach (Wreck wreck in Wrecks)
        {
            Empty(wreck);
        }
    }

    private static void Look(SubRoot ship)
    {
        if (ship && ship.isCyclops && ship.subDestroyed && !Wrecks.Exists(w => w.Ship == ship) && NitroxBridge.TryGetId(ship.gameObject, out _))
        {
            Wrecks.Add(new Wreck { Ship = ship, FoundAt = Time.unscaledTime });
        }
    }

    private static void Empty(Wreck wreck)
    {
        if (!Player.main || !Player.main.IsAlive() || Player.main.cinematicModeActive || WaitScreen.IsWaiting
            || (Time.unscaledTime - wreck.FoundAt < OthersAfter && !NitroxBridge.Systems.IsOurs(wreck.Ship.gameObject)))
        {
            return;
        }
        Inside.Clear();
        Collect(wreck.Ship.transform);
        if (wreck.Ship.GetModulesRoot() != wreck.Ship.transform)
        {
            Collect(wreck.Ship.GetModulesRoot());
        }
        if (Inside.Count == 0 || !ItemMaker.Able || !NitroxBridge.Machines.WouldShare())
        {
            return;
        }
        foreach (Pickupable thing in Inside)
        {
            string name = Language.main.Get(thing.GetTechType().AsString());
            if (Inventory.main.HasRoomFor(thing))
            {
                PutInBag(thing);
                GameMessages.Show($"Saved from the aquarium of the lost Cyclops, and now in your inventory: {name}");
            }
            else if (!wreck.Asked)
            {
                wreck.Asked = true;
                GameMessages.Show($"Make room in your inventory to save this from the aquarium of the lost Cyclops: {name}");
            }
        }
    }

    private static void Collect(Transform parent)
    {
        for (int i = 0; parent && i < parent.childCount; i++)
        {
            if (!parent.GetChild(i).TryGetComponent(out Aquarium tank) || !tank.storageContainer || tank.storageContainer.container == null)
            {
                continue;
            }
            foreach (InventoryItem item in (IEnumerable<InventoryItem>)tank.storageContainer.container)
            {
                if (item.item && IsPrecious(item.item))
                {
                    Inside.Add(item.item);
                }
            }
        }
    }
}
