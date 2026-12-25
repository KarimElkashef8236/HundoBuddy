using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>
/// Hand tools as your friend sees and hears them. Each part has its own file, which says what goes wrong and why the
/// fix works, and turns itself off on its own if it fails.
/// </summary>
internal static class ToolsTogether
{
    internal static ConfigEntry<bool> ToolSounds, ToolBeams, NoFriendlyFire, ShareTrail, DoctorScan;

    private static readonly Feature[] Parts =
    {
        new("ToolNews", ToolNews.Tick, ToolNews.Reset),
        new("FriendTools", FriendTools.Tick, FriendTools.Reset),
        new("SharedTrail", SharedTrail.Tick, SharedTrail.Reset),
        new("TankAir", TankAir.Tick, TankAir.Reset),
        new("DoctorScanner", DoctorScanner.Tick, DoctorScanner.Reset),
        new("CannonFixes", () => { }, CannonFixes.Reset),
    };

    public static void Bind(ConfigFile config)
    {
        ToolSounds = config.Bind("Tools", "ToolSounds", true,
            "You hear the tools in your friend's hand: the repair tool, scanner, builder, fire extinguisher, flare and cannons.");
        ToolBeams = config.Bind("Tools", "ToolBeams", true,
            "You see the beams of your friend's habitat builder and propulsion cannon, and the flash when they fire a cannon or the stasis rifle.");
        NoFriendlyFire = config.Bind("Tools", "NoFriendlyFire", true,
            "Knives don't hurt friends: yours doesn't hurt them, and theirs doesn't hurt you.");
        ShareTrail = config.Bind("Tools", "ShareTrail", true,
            "You both see the glowing discs of a Pathfinder trail. Your friend's are in their colour.");
        DoctorScan = config.Bind("Tools", "DoctorScanner", true,
            "Scan your friend with the scanner for a check-up: health, air, food, water, and an opinion.");
    }

    public static void Register()
    {
        ToolNews.Register();
        RemoteToolEffects.Register();
        SharedTrail.Register();
        TankAir.Register();
        CannonFixes.Register();
        TorchFixes.Register();
        ThrownLocker.Register();
        BeaconDrop.Register();
        FriendlyFire.Register();
        DoctorScanner.Register();
    }

    public static void Tick()
    {
        foreach (Feature part in Parts)
        {
            part.Tick();
        }
    }

    public static void Reset()
    {
        foreach (Feature part in Parts)
        {
            part.Reset();
        }
    }
}
