using System;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What only a base could do before: vehicle upgrades aboard the Cyclops.
/// </summary>
internal static class ShipWorkshop
{
    /// <summary>Makes the settings. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config)
    {
    }

    /// <summary>Queues the hooks and starts listening. Called once, from Hooks.Initialize.</summary>
    public static void Register()
    {
    }

    /// <summary>Called every frame, once Nitrox has loaded.</summary>
    public static void Tick()
    {
    }

    /// <summary>Called when a multiplayer session ends, before the next Tick.</summary>
    public static void Reset()
    {
    }
}
