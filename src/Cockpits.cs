using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>
/// Your hands in the cockpit of a Seamoth and a Prawn Suit: the Seamoth's two handles (SeamothSticks), lit buttons beside
/// the controls (CockpitButtons), and two suits that meet fist to fist (SteelFist).
/// </summary>
internal static class Cockpits
{
    // On their own, so that trouble with one of them doesn't take the others along.
    private static readonly Feature[] Parts =
    {
        new("SeamothGrips", () => SeamothGrips.Tick(_driven), SeamothGrips.Reset), // First, the hands lie on them.
        new("SeamothSticks", SeamothSticks.Tick, SeamothSticks.Reset),
        new("CockpitButtons", () => CockpitButtons.Tick(_driven), CockpitButtons.Remove),
        new("CockpitTriggers", () => CockpitTriggers.Tick(_driven), CockpitTriggers.Reset),
        new("PrawnLamp", PrawnLamp.Tick, PrawnLamp.Reset),
        new("SteelFist", () => SteelFist.Tick(_driven), SteelFist.Reset),
        new("GrabHandles", GrabHandles.Tick, GrabHandles.Reset),
    };

    private static Vehicle _driven;

    public static void Bind(ConfigFile config)
    {
        SeamothSticks.Bind(config);
        SeamothGrips.Bind(config);
        CockpitButtons.Bind(config);
        SteelFist.Bind(config);
        GrabHandles.Bind(config);
    }

    public static void Register()
    {
        VehicleList.Register();
        PrawnLamp.Register();
        SteelFist.Register();
        if (Hooks.SubmersedVr)
        {
            SeamothSticks.Register();
            CockpitTriggers.Register();
        }
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        _driven = Driven(Player.main);
        foreach (Feature part in Parts)
        {
            part.Tick();
        }
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        _driven = null;
        foreach (Feature part in Parts)
        {
            part.Reset();
        }
    }

    /// <summary>
    /// SubmersedVR's wheel of modules is open, as long as you press the right stick in. It goes by where your right hand
    /// moves, so that hand can't mean anything else meanwhile.
    /// </summary>
    internal static bool WheelIsOpen => FPSInputModule.current && FPSInputModule.current.lockRotation;

    /// <summary>The Seamoth or Prawn Suit you sit in and could drive now, or null. Not while it hangs in a dock.</summary>
    internal static Vehicle Driven(Player player)
    {
        if (!player || player.GetMode() != Player.Mode.LockedPiloting)
        {
            return null;
        }
        Vehicle vehicle = player.currentMountedVehicle;
        return vehicle && !vehicle.docked ? vehicle : null;
    }
}
