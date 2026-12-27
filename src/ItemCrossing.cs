using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Things don't get lost any more when two of you move the same one in the same moment: the last battery in a locker, an
/// egg in the aquarium, or something that one takes while the other puts it away. What goes wrong there and how it is
/// settled is in Crossings. This is the part of it that knows the game.
///
/// It watches every thing you move, with a button of HundoBuddy or by hand, anywhere and not only aboard. It also works
/// when only one of you has HundoBuddy.
/// </summary>
internal static class ItemCrossing
{
    private const float LookEvery = 1f; // Seconds, for who is there.

    private static readonly ModVersion First = new(0, 9, 0); // An older one doesn't know this rule.
    private static readonly HookGuard Guard = new("things that two of you move at the same time");
    private static readonly Crossings Watch = new();
    private static readonly List<Crossings.Watched> Open = new();
    private static readonly List<ushort> Friends = new();
    private static readonly Action<Guid> Say = SayWhere;
    private static readonly Action<Crossings.Watched> Settled = TellYou;
    private static bool _friendsKnow;
    private static int _before;
    private static float _lookAt;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "ItemsContainer", "NotifyAddItem", typeof(ItemCrossing), postfix: nameof(Added_Postfix));
        Hooks.Add(Hooks.Client, "NitroxClient.Communication.Packets.Processors.EntityReparentedProcessor", "Process",
            typeof(ItemCrossing), prefix: nameof(Moved_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.RemotePlayer", "Destroy", typeof(ItemCrossing), prefix: nameof(Left_Prefix));
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (Watch.Count == 0 || !Guard.On || !ShipHome.InSession)
        {
            return;
        }
        LookWhoIsThere();
        Watch.Tick(Time.unscaledDeltaTime, _before, Say, Settled);
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        Watch.Clear();
        _lookAt = 0f;
    }

    // ---------- What happens to things ----------

    // Postfix on ItemsContainer.NotifyAddItem(InventoryItem item). Every way into a container ends there, and it is where
    // Nitrox sends its message too.
    public static void Added_Postfix(ItemsContainer __instance, InventoryItem __0)
    {
        if (!Guard.On || !ShipHome.InSession || __0 == null || !__0.item || !Inventory.main)
        {
            return;
        }
        try
        {
            bool isMyBag = ReferenceEquals(__instance, Inventory.main.container);
            if (NitroxBridge.Stores.IsTold())
            {
                StoreNet.NoteTold(__0.item, __instance, isMyBag);
                return;
            }
            // What grows gets a new id when it is planted. And what you hand to a friend goes to them another way, see HandOver.
            if (IsPlanter(__instance) || !NitroxBridge.TryGetId(__0.item.gameObject, out Guid id)
                || (!isMyBag && FriendWith(__instance) != null))
            {
                return;
            }
            Watch.Moved(id, __instance);
            StoreNet.NotePut(__0.item, __instance);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // Prefix on EntityReparentedProcessor.Process(EntityReparented packet). False leaves everything where it is. When the
    // thing is there already, Nitrox would take it out and put it in again, and a tool would fall out of your hand.
    public static bool Moved_Prefix(object __0)
    {
        if (!Guard.On || !ShipHome.InSession || !Inventory.main)
        {
            return true;
        }
        try
        {
            if (!NitroxBridge.Stores.ReadMove(__0, out Guid id, out Guid to) || !(Find(id) is Pickupable thing))
            {
                return true;
            }
            IItemsContainer box = Store.EntryOf(thing)?.container;
            bool isMine = box != null && (ReferenceEquals(box, Inventory.main.container)
                || ReferenceEquals(box, Inventory.main.equipment));
            ItemsContainer owned = isMine ? Inventory.main.container : box as ItemsContainer;
            bool isThere = owned != null && NitroxBridge.Stores.TryGetOwner(owned, out Guid owner) && owner == to;
            LookWhoIsThere();
            Watch.Heard(id, isMine && !isThere, _friendsKnow, isThere);
            return !isThere;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
    }

    // Prefix on RemotePlayer.Destroy(). Their body goes, and everything that is in their bag in this game goes with it.
    public static void Left_Prefix(object __instance)
    {
        if (!Guard.On || !ShipHome.InSession || !Inventory.main)
        {
            return;
        }
        try
        {
            _lookAt = 0f;
            Watch.Unsettled(Open);
            ItemsContainer bag = Open.Count > 0 ? NitroxBridge.Stores.BagOf(__instance) : null;
            foreach (Crossings.Watched one in Open)
            {
                if (bag != null && Find(one.Id) is Pickupable thing && ReferenceEquals(Store.EntryOf(thing)?.container, bag))
                {
                    StoreNet.TakeBack(thing, bag, one.MyPlace as ItemsContainer);
                }
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // ---------- Settling it ----------

    private static void SayWhere(Guid id)
    {
        // What you wear or dropped meanwhile was a move of another kind, which everyone has heard of.
        if (Find(id) is Pickupable thing && Store.EntryOf(thing)?.container is ItemsContainer box && !IsPlanter(box)
            && NitroxBridge.Stores.SayWhere(id, box))
        {
            StoreNet.NotePut(thing, box);
        }
    }

    /// <summary>You had it in your bag, and then it was gone. So you hear who has it.</summary>
    private static void TellYou(Crossings.Watched one)
    {
        if (one.IsSure && Inventory.main && ReferenceEquals(one.MyPlace, Inventory.main.container)
            && Find(one.Id) is Pickupable thing && Store.EntryOf(thing)?.container is ItemsContainer box
            && FriendWith(box) is string friend)
        {
            GameMessages.Show($"You both took it, and {friend} has it now: {Language.main.Get(thing.GetTechType())}");
        }
    }

    // ---------- Who and what ----------

    private static Pickupable Find(Guid id)
    {
        GameObject found = NitroxBridge.FindObject(id);
        return found && found.TryGetComponent(out Pickupable thing) ? thing : null;
    }

    private static bool IsPlanter(ItemsContainer box) =>
        box.containerType is ItemsContainerType.LandPlants or ItemsContainerType.WaterPlants;

    /// <summary>The name of the friend whose bag this is, or null.</summary>
    private static string FriendWith(ItemsContainer box)
    {
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            object remote = NitroxBridge.FindRemote(id);
            if (ReferenceEquals(NitroxBridge.Stores.BagOf(remote), box))
            {
                return NitroxBridge.NameOf(remote, id);
            }
        }
        return null;
    }

    private static void LookWhoIsThere()
    {
        if (Time.unscaledTime < _lookAt || !NitroxBridge.InSession(out ushort me))
        {
            return;
        }
        _lookAt = Time.unscaledTime + LookEvery;
        _friendsKnow = true;
        _before = 0;
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            _friendsKnow &= PeerCheck.Knows(id, First);
            _before += id < me && !PeerCheck.Lacks(id, First) ? 1 : 0;
        }
    }
}
