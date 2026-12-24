using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>
/// Sailing the Cyclops as a crew: cruising, and who is where. Pointing out of the window is part of Markers.
/// </summary>
internal static class ShipCrew
{
    // Apart from each other, so trouble in one doesn't turn off the rest.
    private static readonly Feature[] Parts =
    {
        new("ShipCruise", ShipCruise.Tick, ShipCruise.Reset),
        new("CrewDots", CrewDots.Tick, CrewDots.Reset),
        new("HelmNews", HelmNews.Tick, HelmNews.Reset),
    };

    /// <summary>Makes the settings. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config)
    {
        ShipCruise.Bind(config);
        CrewDots.Bind(config);
        HelmNews.Bind(config);
    }

    /// <summary>Queues the hooks and starts listening. Called once, from Hooks.Initialize.</summary>
    public static void Register() => ShipCruise.Register();

    /// <summary>Called every frame, once Nitrox has loaded.</summary>
    public static void Tick()
    {
        foreach (Feature part in Parts)
        {
            part.Tick();
        }
    }

    /// <summary>Called when a multiplayer session ends, before the next Tick.</summary>
    public static void Reset()
    {
        foreach (Feature part in Parts)
        {
            part.Reset();
        }
    }
}
