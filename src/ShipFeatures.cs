using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>Everything HundoBuddy adds to the Cyclops, in one list. Each part has its own file.</summary>
internal static class ShipFeatures
{
    private static readonly Feature[] Parts =
    {
        new("ShipHull", ShipHull.Tick, ShipHull.Reset),
        new("ShipFires", ShipFires.Tick, ShipFires.Reset),
        new("ShipSystems", ShipSystems.Tick, ShipSystems.Reset),
        new("HelmWheel", HelmWheel.Tick, HelmWheel.Reset),
        new("HelmControls", HelmControls.Tick, HelmControls.Reset),
        new("ShipInterior", ShipInterior.Tick, ShipInterior.Reset),
        new("ShipCrew", ShipCrew.Tick, ShipCrew.Reset),
        new("ShipLife", ShipLife.Tick, ShipLife.Reset),
        new("ShipHome", ShipHome.Tick, ShipHome.Reset),
        new("ShipWorkshop", ShipWorkshop.Tick, ShipWorkshop.Reset),
        new("SeaMap", SeaMap.Tick, SeaMap.Reset),
        new("Lookout", Lookout.Tick, Lookout.Reset),
        new("ShipHands", ShipHands.Tick, ShipHands.Reset),
        new("OutsideScreen", OutsideScreen.Tick, OutsideScreen.Reset),
        new("ShipMachines", ShipMachines.Tick, ShipMachines.Reset),
        new("MachineFronts", MachineFronts.Tick, MachineFronts.Reset),
        new("ShipGarden", ShipGarden.Tick, ShipGarden.Reset),
        new("PeerMail", PeerMail.Tick, PeerMail.Reset),
        new("PhotoWall", PhotoWall.Tick, PhotoWall.Reset),
        new("ShipsLog", ShipsLog.Tick, ShipsLog.Reset),
        new("ShipOutfit", ShipOutfit.Tick, ShipOutfit.Reset),
    };

    private static volatile bool _sessionEnded;

    public static void Bind(ConfigFile config)
    {
        ShipHull.Bind(config);
        ShipFires.Bind(config);
        ShipSystems.Bind(config);
        HelmWheel.Bind(config);
        HelmControls.Bind(config);
        ShipInterior.Bind(config);
        ShipCrew.Bind(config);
        ShipLife.Bind(config);
        ShipHome.Bind(config);
        ShipWorkshop.Bind(config);
        SeaMap.Bind(config);
        Lookout.Bind(config);
        ShipHands.Bind(config);
        OutsideScreen.Bind(config);
        ShipMachines.Bind(config);
        ShipGarden.Bind(config);
        PeerMail.Bind(config);
        PhotoWall.Bind(config);
        ShipsLog.Bind(config);
        ShipOutfit.Bind(config);
    }

    public static void Register()
    {
        ShipAlarm.Register();
        ShipFixes.Register();
        ShipHull.Register();
        ShipFires.Register();
        ShipSystems.Register();
        HelmWheel.Register();
        HelmControls.Register();
        ShipInterior.Register();
        ShipCrew.Register();
        ShipLife.Register();
        ShipHome.Register();
        ShipWorkshop.Register();
        SeaMap.Register();
        Lookout.Register();
        ShipHands.Register();
        OutsideScreen.Register();
        ShipMachines.Register();
        ShipGarden.Register();
        PeerMail.Register();
        PhotoWall.Register();
        ShipsLog.Register();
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
