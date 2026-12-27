using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>Living aboard: finding things in the lockers, your own bed, the wheel of the dive hatch, hello and good night.</summary>
internal static class HomeComforts
{
    // Each on its own, so that one that fails turns only itself off.
    private static readonly Feature[] Parts =
    {
        new("HatchWheel", HatchWheel.Tick, HatchWheel.Reset),
        new("ItemCrossing", ItemCrossing.Tick, ItemCrossing.Reset),
        new("StoreNet", StoreNet.Tick, StoreNet.Reset),
        new("ShipCrafting", ShipCrafting.Tick, ShipCrafting.Reset),
        new("LockerList", StoreTerminals.Tick, StoreTerminals.Reset),
        new("OwnBunk", OwnBunk.Tick, OwnBunk.Reset),
        new("WelcomeAboard", WelcomeAboard.Tick, WelcomeAboard.Reset),
        new("GoodNight", GoodNight.Tick, GoodNight.Reset),
    };

    public static void Bind(ConfigFile config)
    {
        HatchWheel.Bind(config);
        ShipCrafting.Bind(config);
        StoreTerminals.Bind(config);
        OwnBunk.Bind(config);
        WelcomeAboard.Bind(config);
        GoodNight.Bind(config);
    }

    public static void Register()
    {
        HatchWheel.Register();
        ItemCrossing.Register();
        ShipCrafting.Register();
        StoreTerminals.Register();
        OwnBunk.Register();
        WelcomeAboard.Register();
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        foreach (Feature part in Parts)
        {
            part.Tick();
        }
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        foreach (Feature part in Parts)
        {
            part.Reset();
        }
    }
}
