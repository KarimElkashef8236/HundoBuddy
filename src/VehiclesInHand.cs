using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>The Seamoth and the Prawn Suit in VR: arms, torpedoes and getting in and out.</summary>
internal static class VehiclesInHand
{
    public static ConfigEntry<bool> HandsAreArms { get; private set; }

    public static ConfigEntry<bool> PrawnSteps { get; private set; }

    public static ConfigEntry<bool> NoLean { get; private set; }

    public static void Bind(ConfigFile config)
    {
        HandsAreArms = config.Bind("Vehicles", "PrawnArmsFollowHands", true,
            "In VR, each steel arm of the Prawn Suit turns to where your hand on that side points, and works there. "
            + "Off: both arms work where your right hand points.");
        PrawnSteps = config.Bind("Vehicles", "PrawnSnapTurning", true,
            "In VR, if you chose snap turning in SubmersedVR's options, the Prawn Suit turns in the same steps. Off: it always turns smoothly.");
        NoLean = config.Bind("Vehicles", "SeamothStaysLevel", true,
            "In VR, the Seamoth stays level however you turn, with the nose up or down as well, so the horizon never tips. "
            + "It steers the same, but the nose stops just before straight up or down, where the game would roll you over.");
        CockpitSeat.Bind(config);
    }

    public static void Register()
    {
        FriendPrawnArms.Register(); // On a monitor you see a friend's hands move his suit as well.
        if (Hooks.SubmersedVr)
        {
            PrawnArms.Register();
            VehicleShots.Register();
            VehicleExit.Register();
            VehicleTurns.Register();
            CockpitSeat.Register();
        }
    }

    public static void Tick()
    {
        if (Hooks.SubmersedVr)
        {
            ViewFade.Tick(); // Ends the blinks of VehicleExit and CockpitSeat. Being called twice in a frame doesn't change it.
            CockpitSeat.Tick();
            PrawnArms.Tick();
        }
    }

    public static void Reset()
    {
        ViewFade.Clear();
        CockpitSeat.Reset();
        PrawnArms.Reset();
        FriendPrawnArms.Reset();
    }
}
