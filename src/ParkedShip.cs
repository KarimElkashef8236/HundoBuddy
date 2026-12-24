using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A ship parked deep isn't crushed while nobody is near.
///
/// The game stops looking after a Cyclops that is far from you, and that includes working out how deep its modules let
/// it go. When your friend put a depth module in while you were away, your game still counted with the old depth. Once
/// your friend had left, your game was the one that decides about the ship, and crushed it within minutes. The new depth
/// now counts as soon as it matters, wherever you are.
///
/// Also, the game never lets a ship you walked out of be hurt. That rule isn't kept when you leave the session, so after
/// joining it only came back once you had been aboard. It now holds from the start.
/// </summary>
internal static class ParkedShip
{
    private static readonly FieldInfo Dirty = AccessTools.Field(typeof(SubRoot), "subModulesDirty");
    private static readonly MethodInfo SetExtraDepth = AccessTools.Method(typeof(SubRoot), "SetExtraDepth");
    private static readonly List<SubRoot> Changed = new();
    private static readonly List<ushort> Friends = new();
    private static bool _joined;

    public static void Register() =>
        Hooks.Add(Hooks.Game, "SubRoot", "OnSubModulesChanged", typeof(ParkedShip), postfix: nameof(OnSubModulesChanged_Postfix));

    // Postfix on SubRoot.OnSubModulesChanged(slot, item): a module went in or out, here or in a friend's game.
    public static void OnSubModulesChanged_Postfix(SubRoot __instance)
    {
        if (__instance.isCyclops && !Changed.Contains(__instance))
        {
            Changed.Add(__instance);
        }
    }

    /// <summary>Called about once a second in a session.</summary>
    public static void Tick()
    {
        if (!_joined)
        {
            _joined = true;
            ProtectShips();
        }
        for (int i = Changed.Count - 1; i >= 0; i--)
        {
            SubRoot ship = Changed[i];
            if (!ship || Dirty == null || SetExtraDepth == null || !(bool)Dirty.GetValue(ship))
            {
                Changed.RemoveAt(i); // Gone, or near enough that the game has done it itself.
                continue;
            }
            // The game does the rest of it, such as the icons at the console, when you come near.
            var hull = ship.GetComponent<CrushDamage>();
            if (ship.LOD.IsMinimal() && hull && hull.GetDepth() > hull.crushDepth)
            {
                SetExtraDepth.Invoke(ship, null);
                Changed.RemoveAt(i);
            }
        }
    }

    public static void Reset()
    {
        _joined = false;
        Changed.Clear();
    }

    private static void ProtectShips()
    {
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (SubRoot ship in UnityEngine.Object.FindObjectsOfType<SubRoot>())
        {
            if (ShipHome.IsLivingShip(ship) && Player.main.currentSub != ship && !FriendAboard(ship))
            {
                ship.GetComponent<LiveMixin>().invincible = true; // As in SubRoot.OnPlayerExited. Going aboard ends it.
            }
        }
    }

    private static bool FriendAboard(SubRoot ship)
    {
        foreach (ushort id in Friends)
        {
            if (NitroxBridge.SubRootOf(NitroxBridge.FindRemote(id)) == ship)
            {
                return true;
            }
        }
        return false;
    }
}
