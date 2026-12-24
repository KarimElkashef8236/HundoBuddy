using System;
using BepInEx.Configuration;
using HarmonyLib;

namespace HundoBuddy;

/// <summary>
/// Underwater plants in pots aboard, and fish that breed in the aquarium.
///
/// Pots and planter boxes in the Cyclops take only plants that grow in air, although everything after that works for the
/// others as well: they grow, Nitrox shares and saves them, and you can harvest them. So the small ones are let in: acid
/// mushrooms, deep shrooms, gel sacks and three more. The large ones, such as creepvine, would go through the ceiling.
///
/// Only the game of whoever puts the seed in asks whether it may. Everyone else's just plants it, so a friend without
/// HundoBuddy sees it grow too, and it stays when this is switched off later.
/// </summary>
internal static class ShipGarden
{
    private static readonly ShipSystems.Faults Planting = new("water-plants",
        "Couldn't check whether an underwater plant fits into a pot aboard, so it is refused as in the game");

    private static ConfigEntry<bool> _waterPlants;
    private static Func<Planter, bool, int> _freeSlot;

    public static void Bind(ConfigFile config)
    {
        _waterPlants = config.Bind("Cyclops", "WaterPlantsAboard", true,
            "Small underwater plants, such as acid mushrooms and gel sacks, also grow in the pots and planter boxes in the Cyclops.");
        FishTank.Bind(config);
    }

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "Planter", "IsAllowedToAdd", typeof(ShipGarden), postfix: nameof(IsAllowedToAdd_Postfix));
        ShipKeeper.Register();
    }

    public static void Tick() => FishTank.Tick();

    public static void Reset() => ShipKeeper.Reset();

    // Postfix on Planter.IsAllowedToAdd(Pickupable pickupable, bool verbose), when you move something into a pot, and for
    // each thing in your pockets while one is open.
    public static void IsAllowedToAdd_Postfix(Planter __instance, Pickupable __0, ref bool __result)
    {
        if (__result || !_waterPlants.Value || !__instance.isIndoor || !__0 || Planting.Off)
        {
            return;
        }
        try
        {
            if (__0.TryGetComponent(out Plantable plant) && FitsAboard(plant.underwater, plant.size) && IsInCyclops(__instance))
            {
                _freeSlot ??= AccessTools.MethodDelegate<Func<Planter, bool, int>>(
                    AccessTools.Method(typeof(Planter), "GetFreeSlotID") ?? throw new MissingMethodException("Planter.GetFreeSlotID"));
                __result = _freeSlot(__instance, false) >= 0;
            }
        }
        catch (Exception e)
        {
            Planting.Note(e);
        }
    }

    internal static bool FitsAboard(bool underwater, Plantable.PlantSize size) => underwater && size == Plantable.PlantSize.Small;

    private static bool IsInCyclops(Planter planter)
    {
        var ship = planter.GetComponentInParent<SubRoot>();
        return ship && ship.isCyclops;
    }
}
