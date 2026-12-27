using System;
using System.Collections.Generic;

namespace HundoBuddy;

/// <summary>
/// Every Seamoth and Prawn Suit there is right now, yours, your friend's and those that nobody sits in. The game keeps no
/// such list, and searching the whole world for them would be felt. So each is noted when it starts.
/// </summary>
internal static class VehicleList
{
    private static readonly List<Vehicle> Known = new();
    private static readonly Predicate<Vehicle> IsGone = vehicle => !vehicle;

    public static void Register() => Hooks.Add(Hooks.Game, "Vehicle", "Start", typeof(VehicleList), postfix: nameof(Start_Postfix));

    // Postfix on Vehicle.Start(), which both kinds call.
    public static void Start_Postfix(Vehicle __instance)
    {
        if (!Known.Contains(__instance))
        {
            Known.Add(__instance);
        }
    }

    /// <summary>Not for every frame.</summary>
    public static List<Vehicle> All()
    {
        Known.RemoveAll(IsGone);
        return Known;
    }

    /// <summary>
    /// Whether something can be hung on it. While one is being built, the game draws all its parts with a material of its
    /// own, and afterwards gives back only what it had noted at the start.
    /// </summary>
    public static bool IsFinished(Vehicle vehicle) => !vehicle.vfxConstructing || vehicle.vfxConstructing.IsConstructed();
}
