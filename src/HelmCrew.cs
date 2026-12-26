using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>
/// Two at the helm. Each part has its own file and turns itself off on its own if it fails: the speed lever, handing over
/// the wheel, and the sonar's wave on the small map.
/// </summary>
internal static class HelmCrew
{
    private static readonly Feature[] Parts =
    {
        new("SpeedLever", SpeedLever.Tick, SpeedLever.Reset),
        new("WheelHandover", WheelHandover.Tick, WheelHandover.Reset),
        new("SonarWave", SonarWave.Tick, SonarWave.Reset),
    };

    /// <summary>Makes the settings. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config)
    {
        SpeedLever.Bind(config);
        WheelHandover.Bind(config);
        SonarWave.Bind(config);
    }

    /// <summary>Queues the hooks and starts listening. Called once, from Hooks.Initialize.</summary>
    public static void Register()
    {
        SpeedLever.Register();
        WheelHandover.Register();
        SonarWave.Register();
    }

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
