using System;
using System.Collections.Generic;

namespace HundoBuddy;

/// <summary>What is raw, how a list is cut into pages, and which locker is the nearest.</summary>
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

    internal static bool IsRaw(TechType type) => RawThings.Contains(type);

    /// <summary>At least one, so that an empty list has a page as well.</summary>
    internal static int Pages(int rows, int perPage) => Math.Max(1, (rows + perPage - 1) / perPage);

    /// <summary>The page to show after turning it. Past the end it starts over.</summary>
    internal static int Turn(int page, int by, int pages) => ((page + by) % pages + pages) % pages;

    /// <summary>How far one has to walk, roughly. The other deck is only near when you look through the floor.</summary>
    internal static float Walk(float along, float up) => along + (Math.Abs(up) > 2f ? 8f : 0f);
}
