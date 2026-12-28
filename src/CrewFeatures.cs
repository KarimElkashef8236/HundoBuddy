using BepInEx.Configuration;
using HundoBuddy.Halls;
using HundoBuddy.Prayers;

namespace HundoBuddy;

/// <summary>What came with 0.7.0: things two friends do together, in one list. Each part has its own file.</summary>
internal static class CrewFeatures
{
    private static readonly Feature Desk = new("HandDesk", HandDesk.Tick, HandDesk.Reset);
    private static readonly Feature Referee = new("ButtonReferee", ButtonReferee.Tick, ButtonReferee.Reset);
    private static readonly Feature Hints = new("HandHint", HandHint.Tick, HandHint.Reset);

    private static readonly Feature[] Parts =
    {
        new("ViewHeight", ViewHeight.Tick, ViewHeight.Reset),
        new("LaserReach", LaserReach.Tick, LaserReach.Reset),
        new("FriendHold", FriendHold.Tick, FriendHold.Reset),
        new("HoldTight", HoldTight.Tick, HoldTight.Reset),
        new("HelmCrew", HelmCrew.Tick, HelmCrew.Reset),
        new("HomeComforts", HomeComforts.Tick, HomeComforts.Reset),
        new("Cockpits", Cockpits.Tick, Cockpits.Reset),
        new("GiveAndTake", GiveAndTake.Tick, GiveAndTake.Reset),
        new("Throws", Throws.Tick, Throws.Reset),
        new("ToolBelt", ToolBelt.Tick, ToolBelt.Reset),
        new("Rescue", Rescue.Tick, Rescue.Reset),
        new("Senses", Senses.Tick, Senses.Reset),
        new("Playtime", Playtime.Tick, Playtime.Reset),
        new("HullDock", HullDock.Tick, HullDock.Reset),
        new("ShipPet", ShipPet.Tick, ShipPet.Reset),
        new("BoardGames", BoardGames.Tick, BoardGames.Reset),
        new("Hall", HallGames.Tick, HallGames.Reset),
        new("TableTennis", TableTennis.Tick, TableTennis.Reset, TableTennis.TurnedOff),
        new("PoolTable", PoolTable.Tick, PoolTable.Reset, PoolTable.TurnedOff), // After the tennis, which looks after the wall for both.
        new("NightSky", NightSky.Tick, NightSky.Reset),
        new("QuestProfile", QuestProfile.Tick, QuestProfile.Reset),
        new("PrayerTimes", PrayerTimes.Tick, PrayerTimes.Reset),
    };

    private static volatile bool _sessionEnded;

    public static void Bind(ConfigFile config)
    {
        ButtonReferee.Bind(config);
        HandHint.Bind(config);
        QuestProfile.Bind(config);
        ViewHeight.Bind(config);
        LaserReach.Bind(config);
        FriendHold.Bind(config);
        HoldTight.Bind(config);
        HelmCrew.Bind(config);
        HomeComforts.Bind(config);
        Cockpits.Bind(config);
        GiveAndTake.Bind(config);
        Throws.Bind(config);
        ToolBelt.Bind(config);
        Rescue.Bind(config);
        Senses.Bind(config);
        Playtime.Bind(config);
        HullDock.Bind(config);
        ShipPet.Bind(config);
        BoardGames.Bind(config);
        HallRoom.Bind(config);
        HallHunger.Bind(config);
        TableTennis.Bind(config);
        PoolTable.Bind(config);
        NightSky.Bind(config);
        PrayerTimes.Bind(config);
    }

    public static void Register()
    {
        ButtonReferee.Register();
        QuestProfile.Register();
        ViewHeight.Register();
        LaserReach.Register();
        FriendHold.Register();
        HoldTight.Register();
        HelmCrew.Register();
        HomeComforts.Register();
        Cockpits.Register();
        GiveAndTake.Register();
        Throws.Register();
        ToolBelt.Register();
        Rescue.Register();
        Senses.Register();
        Playtime.Register();
        HullDock.Register();
        ShipPet.Register();
        BoardGames.Register();
        HallGames.Register();
        HallHunger.Register();
        TableTennis.Register();
        PoolTable.Register();
        NightSky.Register();
        PrayerTimes.Register();
        // Only noted here: Nitrox raises this in the middle of its own cleaning up.
        NitroxBridge.SessionEnded += () => _sessionEnded = true;
    }

    /// <summary>
    /// Called every frame, before everything else that looks at your hands: it decides whose they are, and then what
    /// their buttons mean.
    /// </summary>
    public static void TickHands()
    {
        Desk.Tick();
        Referee.Tick();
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
        Hints.Tick(); // After everything that has something to say.
        if (ended)
        {
            Desk.Reset(); // Last, so that each part could still let go by itself.
            Referee.Reset();
            Hints.Reset();
        }
    }
}
