using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Fish in an aquarium aboard have young. It is the game's alien containment in small: that one can only be built in a
/// base, needs a day for a fish to grow up, and lets every pair breed twice a day. Here each kind with at least two fish
/// gets one more a day, full grown.
///
/// The game's day changes at the same moment for everyone, so there is nothing to remember: only a game that was running
/// the ship before and after that moment does anything. One place always stays free, because the game breaks when there
/// are more fish than the aquarium can show, and a friend may be putting one in right now.
/// </summary>
internal static class FishTank
{
    private const int Day = 1200;

    internal static readonly AccessTools.FieldRef<WaterParkCreature, WaterParkCreatureData> Data =
        AccessTools.FieldRefAccess<WaterParkCreature, WaterParkCreatureData>("data");

    private static ConfigEntry<bool> _enabled;
    private static int _look;

    public static bool Wanted => _enabled.Value;

    public static void Bind(ConfigFile config) =>
        _enabled = config.Bind("Cyclops", "FishTank", true,
            "Two fish of the same kind in an aquarium in the Cyclops have a young one every day, once you know how to build alien "
            + "containment. Set it the same in both games.");

    public static void Tick()
    {
        ShipKeeper.Tick();
        if (_look == ShipKeeper.Looks || !DayNightCycle.main)
        {
            return;
        }
        _look = ShipKeeper.Looks;
        long day = MachineRules.Slot(DayNightCycle.main.timePassed, Day);
        foreach (ShipKeeper.Ship ship in ShipKeeper.Ships)
        {
            bool works = ship.Works && IsOn();
            bool newDay = works && IsNextDay(ship.Day, day);
            ship.Day = works ? day : -1;
            foreach (ShipKeeper.Box box in ship.Boxes)
            {
                if (!box.Tank || !box.Storage)
                {
                    continue;
                }
                if (newDay)
                {
                    FindPairs(box);
                }
                else if (!works)
                {
                    box.Due.Clear();
                }
                if (box.Due.Count > 0 && !box.Storage.GetOpen())
                {
                    AddYoung(box, day);
                }
            }
        }
    }

    /// <summary>
    /// Whether a day has just passed while this game was looking. Not after joining, and not when the time jumped over
    /// several days.
    /// </summary>
    internal static bool IsNextDay(long before, long now) => before >= 0 && now == before + 1;

    /// <summary>Whether one more fits, with one place to spare.</summary>
    internal static bool HasPlace(int fish, int places) => fish + 1 < places;

    private static bool IsOn() => _enabled.Value && ItemMaker.Able && CrafterLogic.IsCraftRecipeUnlocked(TechType.BaseWaterPark);

    private static void FindPairs(ShipKeeper.Box box)
    {
        box.Due.Clear();
        foreach (TechType type in box.Storage.container.GetItemTypes())
        {
            if (IsPair(box, type))
            {
                box.Due.Add(type);
            }
        }
    }

    private static bool IsPair(ShipKeeper.Box box, TechType type)
    {
        IList<InventoryItem> fish = box.Storage.container.GetItems(type);
        return fish != null && fish.Count >= 2 && IsFish(fish[0]) && fish[0].item.TryGetComponent(out WaterParkCreature kind)
               && Data(kind) && Data(kind).canBreed;
    }

    private static bool IsFish(InventoryItem item) => item.item && item.item.GetComponent<AquariumFish>();

    /// <summary>
    /// How many of the things in an aquarium swim on one of its tracks. Eggs, and what hatched from them, don't: see
    /// EggTank.
    /// </summary>
    internal static int Fish(ItemsContainer inside)
    {
        int fish = 0;
        foreach (InventoryItem item in (IEnumerable<InventoryItem>)inside)
        {
            fish += IsFish(item) ? 1 : 0;
        }
        return fish;
    }

    /// <summary>One each second, so the game has time to load a kind it hasn't made yet.</summary>
    private static void AddYoung(ShipKeeper.Box box, long day)
    {
        TechType type = box.Due[box.Due.Count - 1];
        if (!HasPlace(Fish(box.Storage.container), box.Tank.trackObjects.Length) || !IsPair(box, type))
        {
            box.Due.RemoveAt(box.Due.Count - 1);
        }
        else if (ItemMaker.CanMake(box.Storage, type))
        {
            box.Due.RemoveAt(box.Due.Count - 1);
            ItemMaker.Make(box.Storage, box.Id, type, day);
        }
    }

    /// <summary>What it says when you point at an aquarium aboard. Null when the game's own text will do.</summary>
    internal static string Describe(ShipKeeper.Box box)
    {
        int fish = IsOn() ? Fish(box.Storage.container) : 0;
        if (fish == 0)
        {
            return null;
        }
        if (!HasPlace(fish, box.Tank.trackObjects.Length))
        {
            return "Too full for young fish";
        }
        foreach (TechType type in box.Storage.container.GetItemTypes())
        {
            if (IsPair(box, type))
            {
                double left = Day - DayNightCycle.main.timePassed % Day;
                return $"Next young fish in {MachineRules.Minutes(left)}";
            }
        }
        return "Two fish of the same kind have young here";
    }
}
