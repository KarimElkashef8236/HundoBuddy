using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>
/// Room for more than one vehicle: a Seamoth or a Prawn Suit can be parked in one of four places on the outside of the
/// Cyclops and rides along. HullPlaces has the places, HullRide how it moves, HullParking what is parked where in
/// everybody's game, and HullApproach how you park. HullClamps, HullOutline and HullDots are what you see of it.
/// </summary>
internal static class HullDock
{
    public static ConfigEntry<bool> Park { get; private set; }
    public static ConfigEntry<bool> Warn { get; private set; }
    public static ConfigEntry<bool> OnHologram { get; private set; }

    public static void Bind(ConfigFile config)
    {
        Park = config.Bind("Vehicles", "ParkOnHull", true,
            "Park a Seamoth or Prawn Suit in one of four places on the outside of the Cyclops: get out next to a glowing outline, and clamps hold it. "
            + "Get in to let it go. Out there it isn't protected as in the bay: the depth can crush it, and creatures can attack it.");
        Warn = config.Bind("Cyclops", "WarnBeforeHullVehiclesCrush", true,
            "Aboard the Cyclops, warn 50 and 10 metres before a vehicle parked on its hull gets crushed by the depth.");
        OnHologram = config.Bind("Cyclops", "HullVehiclesOnHologram", true,
            "Show vehicles that are parked on the hull in the hologram of the Cyclops next to the helm.");
    }

    public static void Register()
    {
        HullParking.Register();
        HullApproach.Register();
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        HullParking.Tick();
        HullApproach.Tick();
        HullDots.Tick();
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        HullParking.Reset();
        HullApproach.Reset();
        HullDots.Reset();
    }
}
