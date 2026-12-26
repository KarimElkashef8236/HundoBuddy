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
/// wreck, also until you play again.
///
/// And when both of you take the same thing out in the same moment, each game puts it into its own bag and then hears
/// from the other that it is in theirs. So nobody had it until you joined again. Now the player with the lower number
/// takes it back, which the server then tells everyone.
/// </summary>
internal static class EggRescue
{
    private sealed class Wreck
    {
        public SubRoot Ship;
        public float FoundAt;
        public bool Asked;
    }

    private sealed class Taken
    {
        public Pickupable Item;
        public float Until;
        public bool Mine;
    }

    private const float LookEvery = 3f, OthersAfter = 9f;
    private const float WatchFor = 1.5f; // Much longer than a message takes, and too short to hand it to a friend.

    private static readonly ShipSystems.Faults Trouble = new("egg-rescue", "Couldn't look for eggs in the wreck of a Cyclops. They stay in there");
    private static readonly List<Wreck> Wrecks = new();
    private static readonly List<Taken> JustTaken = new();
    private static readonly List<Pickupable> Inside = new();
    private static readonly List<ushort> Friends = new();
    private static readonly ModVersion First = new(0, 7, 0); // An older one doesn't take it back.
    private static float _nextLook;

    public static void Register() =>
        Hooks.Add(Hooks.Game, "Aquarium", "RemoveItem", typeof(EggRescue), postfix: nameof(Remove_Postfix));

    // Postfix on Aquarium.RemoveItem(InventoryItem item), whoever takes it out.
    public static void Remove_Postfix(InventoryItem item)
    {
        if (ShipHome.InSession && !Trouble.Off && item.item && IsPrecious(item.item))
        {
            Watch(item.item, false);
        }
    }

    private static void Watch(Pickupable item, bool mine) =>
        JustTaken.Add(new Taken { Item = item, Until = Time.unscaledTime + WatchFor, Mine = mine });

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
            for (int i = JustTaken.Count - 1; i >= 0; i--)
            {
                if (!JustTaken[i].Item || Time.unscaledTime >= JustTaken[i].Until || IsSettled(JustTaken[i]))
                {
                    JustTaken.RemoveAt(i);
                }
            }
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

    public static void Reset()
    {
        Wrecks.Clear();
        JustTaken.Clear();
    }

    // ---------- Both took it ----------

    private static bool IsSettled(Taken taken)
    {
        if (Inventory.main.Contains(taken.Item))
        {
            taken.Mine = true;
            return false;
        }
        if (!taken.Mine || !NitroxBridge.InSession(out ushort me))
        {
            return false;
        }
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort friend in Friends)
        {
            GameObject body = NitroxBridge.BodyOf(NitroxBridge.FindRemote(friend));
            if (body && taken.Item.transform.IsChildOf(body.transform))
            {
                if (IsMine(me, friend, PeerCheck.Knows(friend, First)))
                {
                    PutInBag(taken.Item);
                }
                return true;
            }
        }
        return false;
    }

    /// <summary>Who keeps what both took. Without HundoBuddy, or with one before 0.7.0, the other one doesn't take it
    /// back, so this game does.</summary>
    internal static bool IsMine(ushort me, ushort friend, bool friendDecidesToo) => !friendDecidesToo || me < friend;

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
                Watch(thing, true);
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
