using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>
/// Ladders, hatches, lockers and menus aboard the Cyclops, in VR and together. Each has its own file; this is the list.
/// </summary>
internal static class ShipInterior
{
    // Apart from each other, so that one of them failing doesn't take the rest with it.
    private static readonly Feature[] Parts =
    {
        new("ShipLadders", ShipLadders.Tick, ShipLadders.Reset),
        new("ShipDoors", ShipDoors.Tick, ShipDoors.Reset),
        new("Knocking", Knocking.Tick, Knocking.Reset),
    };

    internal static ConfigEntry<bool> SmoothLadders, CalmDocking, Knock;

    /// <summary>Makes the settings. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config)
    {
        SmoothLadders = config.Bind("Cyclops", "SmoothLadders", true,
            "In VR, ladders and hatches blink for a moment instead of jumping. You keep looking the way you looked, and your tool comes back in your hand.");
        CalmDocking = config.Bind("Cyclops", "CalmDocking", true,
            "In VR, keep your view level while the Seamoth or Prawn suit is launched or docked, instead of tilting it along.");
        Knock = config.Bind("Cyclops", "Knock", true,
            "In VR, make a fist and rap on a wall, door, window or locker in the Cyclops: everyone aboard hears it there. Off also mutes your friend's knocking.");
    }

    /// <summary>Queues the hooks and starts listening. Called once, from Hooks.Initialize.</summary>
    public static void Register()
    {
        ShipLadders.Register();
        PinnedMenus.Register();
        RefusedPress.Register();
        ShipDoors.Register();
        CalmDockingView.Register();
        Knocking.Register();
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
