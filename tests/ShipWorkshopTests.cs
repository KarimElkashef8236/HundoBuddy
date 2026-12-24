using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>Vehicle upgrades in the Cyclops's fabricator, tried on the game's own menus.</summary>
internal static class ShipWorkshopTests
{
    public static void Run()
    {
        CraftNode console = CraftTree.GetTree(CraftTree.Type.SeamothUpgrades).nodes;
        CraftNode ship = CraftTree.GetTree(CraftTree.Type.CyclopsFabricator).nodes;
        List<TechType> wanted = Items(console);
        int before = Items(ship).Count, consoleTabs = console.childCount;

        CraftNode tab = ShipWorkshop.MakeTab(console);
        ship.AddNode(tab);
        List<TechType> got = Items(tab);
        Check("workshop: the ship's fabricator can make everything a moonpool console can", wanted.Count > 10 && wanted.SequenceEqual(got), $"{got.Count} items");
        Check("workshop: the moonpool's own menu is left alone", console.childCount == consoleTabs && Items(console).SequenceEqual(wanted)
            && Nodes(console).All(n => ReferenceEquals(n.root, console)));
        Check("workshop: every item hangs in the ship's menu", Nodes(tab).All(n => ReferenceEquals(n.root, ship)));
        ship.RemoveNode(tab);
        Check("workshop: switched off, the ship's menu is as it was", Items(ship).Count == before);

        // Eight modules and the tab. Without the tab the game makes that three rows of three.
        List<Vector2> places = Enumerable.Range(0, 9).Select(i => ShipWorkshop.PlaceFor(i, 8, 9)).ToList();
        Check("workshop: the ship's modules stay the block they were", places[0] == new Vector2(0, 1) && places[2] == new Vector2(2, 1)
            && places[3] == new Vector2(0, 0) && places[7] == new Vector2(1, -1));
        Check("workshop: the new tab stands to the right of them, with nothing in the way of what it opens",
            Enumerable.Range(1, 9).All(n => Enumerable.Range(0, n - 1).All(i => ShipWorkshop.PlaceFor(i, n - 1, n).x < ShipWorkshop.PlaceFor(n - 1, n - 1, n).x)));
        Check("workshop: no two icons share a place, even with one learned while the menu is open",
            Enumerable.Range(1, 9).All(n => Enumerable.Range(0, n).All(tab => Enumerable.Range(0, n).Select(i => ShipWorkshop.PlaceFor(i, tab, n)).Distinct().Count() == n)));

        Check("workshop: tabs get the game's own names",
            ShipWorkshop.LabelFor("CyclopsFabricatorMenu_" + ShipWorkshop.Tab) == "BaseUpgradeConsole"
            && ShipWorkshop.LabelFor("CyclopsFabricatorMenu_ExosuitModules") == "SeamothUpgradesMenu_ExosuitModules"
            && ShipWorkshop.LabelFor("FabricatorMenu_Resources") == "FabricatorMenu_Resources" && ShipWorkshop.LabelFor(null) == null);
        Check("labels: a ship's name is passed on once, and never emptied", LabelSync.NameDiffers("NEPTUNE 2", "NEPTUNE")
            && !LabelSync.NameDiffers("NEPTUNE", "NEPTUNE") && !LabelSync.NameDiffers(" ", "NEPTUNE") && !LabelSync.NameDiffers(null, "NEPTUNE"));
    }

    private static List<CraftNode> Nodes(CraftNode from)
    {
        var all = new List<CraftNode>();
        IEnumerator<CraftNode> walk = from.Traverse(false);
        while (walk.MoveNext())
        {
            all.Add(walk.Current);
        }
        return all;
    }

    private static List<TechType> Items(CraftNode from) =>
        Nodes(from).Where(n => n.action == TreeAction.Craft).Select(n => n.techType0).ToList();
}
