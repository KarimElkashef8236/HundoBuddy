using System;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What the Cyclops sounds, looks and feels like while you live in it. Each part has its own file and turns itself off
/// on its own if it fails: the groaning hull, the feel of the ship, the light moods and high beams, and "power low".
/// </summary>
internal static class ShipLife
{
    internal static ConfigEntry<bool> HullCreaks, FeelTheShip, LightMoods, HighBeams, PowerLowVoice;

    private static readonly Feature[] Parts =
    {
        new("ShipCreaks", ShipCreaks.Tick, ShipCreaks.Reset),
        new("ShipFeel", ShipFeel.Tick, ShipFeel.Reset),
        new("ShipLights", ShipLights.Tick, ShipLights.Reset),
        new("ShipVoice", ShipVoice.Tick, ShipVoice.Reset),
    };

    /// <summary>Makes the settings. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config)
    {
        HullCreaks = config.Bind("Cyclops", "HullCreaks", true,
            "The Cyclops's hull groans now and then when you go deep, and when you dive fast. You both hear the same groan.");
        FeelTheShip = config.Bind("Cyclops", "FeelTheShip", true,
            "In VR you feel the Cyclops in your hands: a soft hum at the engine and at full speed, and a touch when it sets off, stops hard or scrapes along something.");
        LightMoods = config.Bind("Cyclops", "LightMoods", true,
            "Hold the Cyclops's inside light switch for half a second to change the mood: normal, evening, deep blue, red night watch. You both see it.");
        HighBeams = config.Bind("Cyclops", "HighBeams", true,
            "Hold the Cyclops's floodlight switch for half a second to turn on high beams that reach further ahead. You both see them.");
        PowerLowVoice = config.Bind("Cyclops", "PowerLowVoice", true,
            "The Cyclops tells you when its power falls below 20 percent, at most once in five minutes.");
    }

    /// <summary>Queues the hooks and starts listening. Called once, from Hooks.Initialize.</summary>
    public static void Register()
    {
        ShipCreaks.Register();
        ShipFeel.Register();
        ShipLights.Register();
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

    /// <summary>The Cyclops you are in, or null. Not while the game still loads, and not once the ship is lost.</summary>
    internal static SubRoot Aboard()
    {
        SubRoot ship = Player.main ? Player.main.currentSub : null;
        return ship && ship.isCyclops && !ship.subDestroyed && !WaitScreen.IsWaiting ? ship : null;
    }

    /// <summary>Where your eyes are, in the ship's axes: the bow is at negative z.</summary>
    internal static bool EyesIn(SubRoot ship, out Vector3 place)
    {
        Camera camera = MainCamera.camera;
        place = camera ? ship.transform.InverseTransformPoint(camera.transform.position) : Vector3.zero;
        return camera;
    }
}
