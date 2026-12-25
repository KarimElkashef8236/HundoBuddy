using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>Everything HundoBuddy adds outside the Cyclops, in one list. Each part has its own file.</summary>
internal static class DiveFeatures
{
    private static readonly Feature[] Parts =
    {
        new("GlideMap", GlideMap.Tick, GlideMap.Reset),
        new("GlideTogether", GlideTogether.Tick, GlideTogether.Reset),
        new("ToolsTogether", ToolsTogether.Tick, ToolsTogether.Reset),
        new("ToolsInHand", ToolsInHand.Tick, ToolsInHand.Reset),
        new("VehiclesTogether", VehiclesTogether.Tick, VehiclesTogether.Reset),
        new("VehiclesInHand", VehiclesInHand.Tick, VehiclesInHand.Reset),
        new("WorldTogether", WorldTogether.Tick, WorldTogether.Reset),
    };

    private static volatile bool _sessionEnded;

    public static void Bind(ConfigFile config)
    {
        GlideMap.Bind(config);
        GlideTogether.Bind(config);
        ToolsTogether.Bind(config);
        ToolsInHand.Bind(config);
        VehiclesTogether.Bind(config);
        VehiclesInHand.Bind(config);
        WorldTogether.Bind(config);
    }

    public static void Register()
    {
        GlideMap.Register();
        GlideTogether.Register();
        ToolsTogether.Register();
        ToolsInHand.Register();
        VehiclesTogether.Register();
        VehiclesInHand.Register();
        WorldTogether.Register();
        // Only noted here: Nitrox raises this in the middle of its own cleaning up.
        NitroxBridge.SessionEnded += () => _sessionEnded = true;
    }

    /// <summary>Called every frame by the plugin, once Nitrox has loaded.</summary>
    public static void Tick()
    {
        bool ended = _sessionEnded;
        _sessionEnded = false;
        foreach (Feature part in Parts)
        {
            if (ended)
            {
                part.Reset();
            }
            part.Tick();
        }
    }
}
