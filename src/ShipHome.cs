using System;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Living in the Cyclops instead of a base: loading, beds, medical cabinets and waking up aboard.
/// Each has its own file. An error in one of them doesn't stop the others.
/// </summary>
internal static class ShipHome
{
    private const float LookEvery = 1f;

    private static readonly Feature Bed = new("Sleeping together", SleepTogether.Tick, SleepTogether.Reset);

    // None of these is in a hurry, so they run once a second and only in a session.
    private static readonly Feature[] Slow =
    {
        new("Modules of a parked ship", ParkedShip.Tick, ParkedShip.Reset),
        new("A steady ship", ShipSteady.Tick, ShipSteady.Reset),
        new("Waking up aboard", WakeAboard.Tick, WakeAboard.Reset),
        new("Medical cabinets", MedicalCabinets.Tick, MedicalCabinets.Reset),
        new("Picture frames", PictureFrames.Tick, PictureFrames.Reset),
        new("What HundoBuddy remembers", HomeMemory.Tick, HomeMemory.Reset),
    };

    private static float _nextLook;

    /// <summary>Whether you are in a session and done loading. Looked up once a second.</summary>
    public static bool InSession { get; private set; }

    /// <summary>Makes the settings. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config) => SleepTogether.Bind(config);

    /// <summary>Queues the hooks and starts listening. Called once, from Hooks.Initialize.</summary>
    public static void Register()
    {
        SpawnPace.Register();
        ParkedShip.Register();
        SleepTogether.Register();
        MedicalCabinets.Register();
        PictureFrames.Register();
        ShipFurniture.Register();
        Application.quitting += Closing;
    }

    /// <summary>
    /// With Nitrox, leaving closes the game at once. No session ends then, and no Tick or Reset comes any more, so what
    /// changed in the last seconds was lost, and the air in the tank on your back was up to a minute old.
    /// </summary>
    internal static void Closing()
    {
        SaveNow(TankAir.Reset); // Makes its last note.
        SaveNow(HomeMemory.SaveNow);
        SaveNow(PhotoWall.SaveNow);
    }

    private static void SaveNow(Action save)
    {
        try
        {
            save();
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"Couldn't save what HundoBuddy remembers about your ship while closing: {e.GetType().Name}");
        }
    }

    /// <summary>Called every frame, once Nitrox has loaded.</summary>
    public static void Tick()
    {
        Bed.Tick();
        if (Time.unscaledTime < _nextLook)
        {
            return;
        }
        _nextLook = Time.unscaledTime + LookEvery;
        InSession = NitroxBridge.InSession(out _) && Player.main;
        if (InSession)
        {
            foreach (Feature part in Slow)
            {
                part.Tick();
            }
        }
    }

    /// <summary>Called when a multiplayer session ends, before the next Tick.</summary>
    public static void Reset()
    {
        InSession = false;
        Bed.Reset();
        foreach (Feature part in Slow)
        {
            part.Reset();
        }
    }

    /// <summary>A real Cyclops that hasn't been destroyed. Nitrox's invisible copy of a ship has no id, so it isn't one.</summary>
    internal static bool IsLivingShip(SubRoot ship) =>
        ship && ship.isCyclops && !ship.subDestroyed && ship.TryGetComponent(out LiveMixin hull) && hull.IsAlive()
        && NitroxBridge.TryGetId(ship.gameObject, out _);
}
