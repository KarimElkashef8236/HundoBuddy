using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// After joining, dying wakes you up at home again, and not in the lifepod.
///
/// The game wakes you in the last ship or base you were in, and saves which one that was. Nitrox doesn't save it, so if
/// you died before you had been aboard, you woke up in the lifepod, often far away. HundoBuddy remembers it on your PC.
/// The first time, when it can't know yet, it takes the Cyclops if there is exactly one.
/// </summary>
internal static class WakeAboard
{
    private static readonly FieldInfo LastValidSub = AccessTools.Field(typeof(Player), "lastValidSub");
    private static SubRoot _in;
    private static bool _joined;

    /// <summary>Called about once a second in a session.</summary>
    public static void Tick()
    {
        Player player = Player.main;
        if (!_joined)
        {
            _joined = true;
            if (LastValidSub == null)
            {
                Plugin.LogOnce("wake-aboard",
                    "Couldn't find where the game keeps your last ship, so after joining you may wake up in the lifepod.");
            }
            else if (!(LastValidSub.GetValue(player) as SubRoot) && Home() is SubRoot home)
            {
                LastValidSub.SetValue(player, home);
            }
        }
        SubRoot now = player.currentSub;
        if (now != _in && (!now || Remember(now)))
        {
            _in = now;
        }
    }

    public static void Reset()
    {
        _joined = false;
        _in = null;
    }

    /// <summary>From now on, dying wakes you up in this ship, until you enter another one.</summary>
    internal static void WakeIn(SubRoot ship) => LastValidSub?.SetValue(Player.main, ship);

    private static bool Remember(SubRoot place)
    {
        if (!NitroxBridge.TryGetId(place.gameObject, out Guid id))
        {
            return false;
        }
        if (HomeMemory.Mine.Places.Put(id, ""))
        {
            HomeMemory.Changed();
        }
        return true;
    }

    private static SubRoot Home()
    {
        HomeMemory.Shelf places = HomeMemory.Mine.Places;
        for (int i = 0; i < places.Count; i++)
        {
            GameObject thing = NitroxBridge.FindObject(places.IdAt(i));
            SubRoot place = thing ? thing.GetComponent<SubRoot>() : null;
            if (place && (place.isBase || ShipHome.IsLivingShip(place)) && place.GetComponentInChildren<RespawnPoint>())
            {
                return place;
            }
        }
        SubRoot only = null;
        foreach (SubRoot ship in UnityEngine.Object.FindObjectsOfType<SubRoot>())
        {
            if (ShipHome.IsLivingShip(ship))
            {
                if (only)
                {
                    return null; // Two ships, and no way to tell which one is yours.
                }
                only = ship;
            }
        }
        return only;
    }
}
