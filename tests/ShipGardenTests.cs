using System;
using System.Linq;
using HundoBuddy;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of the garden and the fish tank can be tried without the game.</summary>
internal static class ShipGardenTests
{
    public static void Run()
    {
        Check("garden: small underwater plants fit into a pot", ShipGarden.FitsAboard(true, Plantable.PlantSize.Small));
        Check("garden: large ones and what isn't one don't",
            !ShipGarden.FitsAboard(true, Plantable.PlantSize.Large) && !ShipGarden.FitsAboard(false, Plantable.PlantSize.Small));

        Check("fish: a young one comes when the day changes", FishTank.IsNextDay(4, 5));
        Check("fish: none after joining, during the day, or when time jumped",
            !FishTank.IsNextDay(-1, 5) && !FishTank.IsNextDay(-1, 0) && !FishTank.IsNextDay(5, 5) && !FishTank.IsNextDay(5, 7) && !FishTank.IsNextDay(5, 4));

        int fish = 2;
        for (int day = 0; day < 50; day++)
        {
            fish += FishTank.HasPlace(fish, 8) ? 1 : 0;
        }
        Check("fish: they stop one short of full", fish == 7, $"{fish} of 8");

        Guid tank = new("0b2f54d5-94a5-43be-9b3a-2d0f0a9d3c11");
        TechType[] kinds = { TechType.Peeper, TechType.Bladderfish, TechType.Boomerang };
        int ids = Enumerable.Range(0, 30).SelectMany(day => kinds.Select(k => MachineRules.ItemId(tank, (int)k, day))).Distinct().Count();
        Check("fish: each kind has its own young each day", ids == 90);
    }
}
