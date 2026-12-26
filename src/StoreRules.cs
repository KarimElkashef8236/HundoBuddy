using System;
using System.Collections.Generic;

namespace HundoBuddy;

/// <summary>The tabs of the list of what is in the lockers.</summary>
internal enum StoreGroup
{
    All,
    Raw,
    Parts,
    Food,
    Gear,
    Other,
}

/// <summary>One kind of thing in the lockers.</summary>
internal sealed class StoreRow
{
    public TechType Type;
    public string Name;
    public int Count;
    public StoreGroup Group;
}

/// <summary>How the list of what is in the lockers is sorted, cut into pages and put into words.</summary>
internal static class StoreRules
{
    /// <summary>What you pick up in the sea to build something from. The game has no list of these.</summary>
    private static readonly HashSet<TechType> RawThings = new()
    {
        TechType.Titanium, TechType.ScrapMetal, TechType.Copper, TechType.Lead, TechType.Silver, TechType.Gold,
        TechType.Quartz, TechType.Salt, TechType.Diamond, TechType.Lithium, TechType.Magnetite, TechType.Nickel,
        TechType.Sulphur, TechType.CrashPowder, TechType.AluminumOxide, TechType.Kyanite, TechType.UraniniteCrystal,
        TechType.Uranium, TechType.MercuryOre, TechType.Magnesium, TechType.PrecursorIonCrystal,
        TechType.LimestoneChunk, TechType.SandstoneChunk, TechType.ShaleChunk, TechType.BasaltChunk,
        TechType.CreepvinePiece, TechType.CreepvineSeedCluster, TechType.AcidMushroom, TechType.WhiteMushroom,
        TechType.JeweledDiskPiece, TechType.CoralChunk, TechType.BloodOil, TechType.StalkerTooth, TechType.GasPod,
    };

    /// <param name="group">Where the game's fabricators and builder have it.</param>
    /// <param name="wearable">It fits into a slot, of yours or of a vehicle.</param>
    internal static StoreGroup GroupOf(TechType type, TechGroup group, bool wearable, bool eatable)
    {
        if (RawThings.Contains(type))
        {
            return StoreGroup.Raw;
        }
        if (group == TechGroup.Resources)
        {
            return StoreGroup.Parts; // Batteries fit into slots as well, but they are here with the rest of the electronics.
        }
        if (eatable || group == TechGroup.Survival)
        {
            return StoreGroup.Food;
        }
        bool made = group is TechGroup.Personal or TechGroup.Machines or TechGroup.Workbench or TechGroup.VehicleUpgrades
            or TechGroup.MapRoomUpgrades or TechGroup.Cyclops;
        return made || wearable ? StoreGroup.Gear : StoreGroup.Other;
    }

    /// <summary>By name, because that is how one looks for something in a list.</summary>
    internal static int Compare(StoreRow a, StoreRow b)
    {
        int names = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
        return names != 0 ? names : a.Type.CompareTo(b.Type);
    }

    internal static bool IsIn(StoreRow row, StoreGroup group) => group == StoreGroup.All || row.Group == group;

    /// <summary>At least one, so that an empty list has a page as well.</summary>
    internal static int Pages(int rows, int perPage) => Math.Max(1, (rows + perPage - 1) / perPage);

    /// <summary>The page to show after turning it. Past the end it starts over.</summary>
    internal static int Turn(int page, int by, int pages) => ((page + by) % pages + pages) % pages;

    /// <summary>What it says below the list while the lockers light up.</summary>
    /// <param name="metres">To the nearest one.</param>
    /// <param name="up">How much higher than you it is, in metres.</param>
    /// <param name="label">What a player wrote on the nearest one, ready to be shown. Null or empty when nothing.</param>
    internal static string Found(string name, int count, int lockers, float metres, float up, string label)
    {
        string where = up > 2f ? ", one deck up" : up < -2f ? ", one deck down" : "";
        string named = string.IsNullOrEmpty(label) ? "" : $"\"{label}\", ";
        return $"{name}: {count} in {lockers} {(lockers == 1 ? "place" : "places")}\n"
            + $"{(lockers == 1 ? "There" : "Nearest")}: {named}{Math.Max(1, (int)Math.Round(metres))} m{where}";
    }

    /// <summary>How far one has to walk, roughly. The other deck is only near when you look through the floor.</summary>
    internal static float Walk(float along, float up) => along + (Math.Abs(up) > 2f ? 8f : 0f);
}
