using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>
/// Things that are only for fun. Each part has its own file and turns itself off on its own if it fails: shoving a friend
/// with the repulsion cannon, spraying them with foam, showing them what is on your PDA, and music aboard the Cyclops.
/// </summary>
internal static class Playtime
{
    internal static ConfigEntry<bool> ShoveFriends, SprayFriends, ShowMyPda, ScanNews, PlayMusic, RadioFillsIn;
    internal static ConfigEntry<float> RadioVolume;

    private static readonly Feature[] Parts =
    {
        new("FriendShove", FriendShove.Tick, FriendShove.Reset),
        new("FoamFight", FoamFight.Tick, FoamFight.Reset),
        new("PdaCard", PdaCard.Tick, PdaCard.Reset),
        new("ShipRadio", ShipRadio.Tick, ShipRadio.Reset),
    };

    /// <summary>Makes the settings. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config)
    {
        ShoveFriends = config.Bind("Tools", "ShoveFriends", true,
            "The repulsion cannon gives a friend a harmless shove in the water, if you both have this on. Never inside, and at "
            + "most once every three seconds.");
        SprayFriends = config.Bind("Tools", "FoamFight", true,
            "Spray a friend with the fire extinguisher and they get foam at the edge of their view, never over the middle. It "
            + "slides off, or you wave it off with a hand. Never while someone is in danger.");
        ShowMyPda = config.Bind("Together", "ShowMyPda", true,
            "What you look at in your PDA is on a card at the PDA in your avatar's hand, and you see what a friend looks at: an "
            + "item, a blueprint and what it needs, a databank entry. Messages, beacons and photos are never shown.");
        ScanNews = config.Bind("Together", "ScanNews", true,
            "One line when a friend has scanned something new, such as \"scanned Seamoth Fragment: 2 of 3\".");
        PlayMusic = config.Bind("Cyclops", "ShipRadio", true,
            "A radio panel to the left of the Cyclops's pilot seat plays the game's music for everyone aboard, or your own ogg, "
            + "mp3 and wav files from BepInEx/config/HundoBuddy-Music. If you stream or record, your own songs can get you into "
            + "trouble over copyright.");
        RadioVolume = config.Bind("Cyclops", "RadioVolume", 0.6f, new ConfigDescription(
            "How loud the ship's radio is, only for you. The - and + on its panel change it too.",
            new AcceptableValueRange<float>(0f, 1f)));
        RadioFillsIn = config.Bind("Cyclops", "RadioFillsIn", true,
            "When a friend plays a file on the ship's radio that you don't have, you hear the game's music instead. Off: you hear "
            + "nothing.");
    }

    /// <summary>Queues the hooks and starts listening. Called once, from Hooks.Initialize.</summary>
    public static void Register()
    {
        FriendShove.Register();
        FoamFight.Register();
        PdaCard.Register();
        FriendScans.Register();
        ShipRadio.Register();
    }

    /// <summary>Called every frame, once Nitrox has loaded.</summary>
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
