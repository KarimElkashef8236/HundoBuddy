using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A cuddlefish or another creature from your tank that is in your bag or a locker is still there after you join again.
///
/// Creatures that only a tank gives you become something to carry at birth. Built anew from the game's files they are
/// not. The game makes up for that when it loads your bag. Nitrox doesn't: it gave up on the creature, and it was gone.
/// Now it is made ready to carry just before Nitrox needs that, and tame, as the game does for one born in a tank.
///
/// Once you let it go, nobody can pick it up again, just like one that comes straight from its tank. That matters: the
/// server can't place a cuddlefish that is let go a second time, and it would be gone for everyone.
///
/// And it stays one creature. When one swims into the sea around you, the server tells your game to put it there. Nitrox
/// skips that when it is there already. But what you once had in your bag it still took for a thing in a bag, so it put
/// a second one beside it, and the first hung still in the water, for you alone. The game takes most creatures away
/// when they are far off, but never a cuddlefish.
/// </summary>
internal static class BagCreatures
{
    private static MethodInfo _bornInTank;

    public static void Register()
    {
        _bornInTank = AccessTools.Method(typeof(WaterParkCreature), "InitializeCreatureBornInWaterPark");
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.Spawning.InventoryItemEntitySpawner", "SetupObject", typeof(BagCreatures),
            prefix: nameof(Setup_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.Entities", "WasAlreadySpawned", typeof(BagCreatures), postfix: nameof(Known_Postfix));
    }

    // Postfix on Entities.WasAlreadySpawned(Entity), which Nitrox asks just before it puts something into the world.
    public static void Known_Postfix(object __0, ref bool __result)
    {
        try
        {
            __result = __result || IsSwimming(NitroxBridge.AlreadyHere(__0));
        }
        catch (Exception e)
        {
            Plugin.LogOnce("creature-twins", $"Couldn't check whether a creature is there already: {e}");
        }
    }

    // Not one that is in a bag, a locker or a tank here: it can have been let go just now by a friend.
    private static bool IsSwimming(GameObject thing) =>
        thing && thing.activeInHierarchy && thing.GetComponent<Creature>()
        && !(thing.TryGetComponent(out Pickupable carry) && carry.attached) && !thing.GetComponentInParent<WaterPark>();

    /// <summary>Makes it tame, and tells the game what to take away when you let it go.</summary>
    internal static void MakeCarried(WaterParkCreature creature, Pickupable carry)
    {
        creature.pickupable = carry;
        creature.bornInside = true;
    }

    /// <summary>What the game does with a creature at birth in a tank, so that it is tame and fits into a bag.</summary>
    internal static void MakeReady(GameObject creature)
    {
        var carry = creature.EnsureComponent<Pickupable>();
        if (creature.TryGetComponent(out WaterParkCreature born))
        {
            MakeCarried(born, carry);
            _bornInTank?.Invoke(born, null);
        }
    }

    // Prefix on InventoryItemEntitySpawner.SetupObject(entity, GameObject gameObject, parentObject, container).
    public static void Setup_Prefix(GameObject __1)
    {
        try
        {
            if (__1 && !__1.GetComponent<Pickupable>())
            {
                MakeReady(__1);
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("bag-creatures", $"Couldn't put a creature back into the bag: {e}");
        }
    }
}
