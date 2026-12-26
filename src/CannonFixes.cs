using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Makes the propulsion and the repulsion cannon work for two.
///
/// Propulsion: while you hold something, Nitrox reserves it for you, and nobody else can even touch it. It hands it
/// back when you let go, but shooting it away is a different path in the game, and Nitrox forgot that one. So whatever
/// you shot stayed locked for your friend until you left. Now shooting hands it back the way letting go does: you
/// still decide where it flies, and anyone may grab it.
///
/// Repulsion: Nitrox doesn't know this cannon at all. If your friend's game moves the thing you blast, that game puts
/// it right back. So this takes it over first, as Nitrox does for the propulsion cannon, and hands it back at once.
///
/// A friend's body is an object like any other for the repulsion cannon. The blast sent it tumbling on your screen
/// only, while your friend felt nothing. So friends are left out here, and get a shove from their own game instead: see
/// FriendShove.
/// </summary>
internal static class CannonFixes
{
    private const int MaxFailures = 5;

    private static readonly HashSet<object> Asked = new(); // Nitrox's ids of what a blast hit, until the server answers.
    private static int _failures;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "PropulsionCannon", "OnShoot", typeof(CannonFixes),
            prefix: nameof(Shoot_Prefix), postfix: nameof(Shoot_Postfix));
        Hooks.Add(Hooks.Game, "RepulsionCannon", "ShootObject", typeof(CannonFixes), prefix: nameof(Blast_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.SimulationOwnership", "ReceivedSimulationLockResponse", typeof(CannonFixes),
            postfix: nameof(LockAnswer_Postfix));
    }

    public static void Reset() => Asked.Clear();

    // Around PropulsionCannon.OnShoot, which shoots what it holds, or grabs something when it holds nothing.
    public static void Shoot_Prefix(PropulsionCannon __instance, out GameObject __state) => __state = __instance.grabbedObject;

    public static void Shoot_Postfix(PropulsionCannon __instance, GameObject __state)
    {
        if (!__state || __instance.grabbedObject || _failures > MaxFailures)
        {
            return;
        }
        try
        {
            if (NitroxBridge.InSession(out _) && NitroxBridge.SharedId(__state) is object id)
            {
                NitroxBridge.AskForCreature(id); // You have it firmly, so this only makes your hold a loose one.
            }
            ToolNews.ShotFrom(__instance);
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    // Prefix on RepulsionCannon.ShootObject(Rigidbody, Vector3), for each thing a blast hits.
    public static bool Blast_Prefix(Rigidbody __0, Vector3 __1)
    {
        if (!__0 || _failures > MaxFailures)
        {
            return true;
        }
        try
        {
            GameObject thing = __0.gameObject;
            if (NitroxBridge.IsFriend(thing))
            {
                FriendShove.Blasted(thing, __1);
                return false;
            }
            // Vehicles are moved in another way, and one with a friend in it isn't yours to take.
            if (NitroxBridge.InSession(out _) && !thing.GetComponent<Vehicle>() && !thing.GetComponent<SubRoot>()
                && NitroxBridge.SharedId(thing) is object id && !NitroxBridge.IsCreatureOurs(id))
            {
                Asked.Add(id);
                NitroxBridge.TakeCreature(id);
                NitroxBridge.AskForCreature(id); // The server answers in this order: yours, and then only loosely.
            }
        }
        catch (Exception e)
        {
            Fail(e);
        }
        return true;
    }

    // Postfix on SimulationOwnership.ReceivedSimulationLockResponse(NitroxId id, bool lockAquired, SimulationLockType).
    public static void LockAnswer_Postfix(object __0, bool __1)
    {
        if (Asked.Count == 0 || !Asked.Remove(__0) || __1)
        {
            return;
        }
        try
        {
            NitroxBridge.LeaveCreature(__0); // Your friend is holding on to it. Then it isn't yours to report either.
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    private static void Fail(Exception e)
    {
        _failures++;
        Plugin.LogOnce("cannon-fixes", $"Sharing what your propulsion or repulsion cannon moves failed: {e}");
    }
}
