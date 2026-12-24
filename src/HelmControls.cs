using System;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Cameras, buttons and seat at the Cyclops's helm, made for VR controllers.
///
/// The helm was made for a mouse, and SubmersedVR leaves most of it as it is. Each part has its own file: the outside
/// cameras (HelmCameras), the laser on the buttons (HelmButtons), the seat and which way you face (HelmSeat), and small
/// buttons for your fingers (HelmPad). This one keeps track of whether you are at the helm.
///
/// Only with SubmersedVR. On a monitor nothing here runs.
/// </summary>
internal static class HelmControls
{
    // On its own, so that trouble with the finger buttons doesn't take the seat along.
    private static readonly Feature Pad = new("HelmPad", HelmPad.Tick, HelmPad.Remove);

    private static float _tickedAt = -100f;

    /// <summary>The ship you are steering, or null.</summary>
    public static SubRoot Ship { get; private set; }

    /// <summary>
    /// Whether Tick is still running. It stops for good after repeated errors, and then nothing may wait for it.
    /// </summary>
    public static bool Running => Time.unscaledTime - _tickedAt < 1f;

    /// <summary>Makes the settings. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config)
    {
        HelmSeat.Bind(config);
        HelmPad.Bind(config);
    }

    /// <summary>Queues the hooks and starts listening. Called once, from Hooks.Initialize.</summary>
    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            HelmCameras.Register();
            HelmButtons.Register();
            HelmSeat.Register();
        }
    }

    /// <summary>Called every frame, once Nitrox has loaded.</summary>
    public static void Tick()
    {
        if (!Hooks.SubmersedVr)
        {
            return;
        }
        _tickedAt = Time.unscaledTime;
        SubRoot ship = Steering();
        if (!ReferenceEquals(ship, Ship))
        {
            StandUp();
            Ship = ship;
            if (ship)
            {
                HelmSeat.SitDown();
            }
        }
        HelmCameras.Tick();
        HelmButtons.Tick();
        HelmSeat.Tick();
        Pad.Tick();
    }

    /// <summary>Called when a multiplayer session ends, before the next Tick.</summary>
    public static void Reset() => StandUp();

    private static void StandUp()
    {
        Ship = null;
        HelmSeat.StandUp();
        Pad.Reset();
    }

    /// <summary>
    /// The Cyclops you are steering right now, or null. Always from your own player: Nitrox keeps a second, hidden
    /// Cyclops around for its own use, so looking for a helm in the world could find the wrong one.
    /// </summary>
    internal static SubRoot Steering()
    {
        Player player = Player.main;
        if (!player || player.GetMode() != Player.Mode.Piloting)
        {
            return null;
        }
        SubRoot ship = player.currentSub;
        return ship && ship.isCyclops ? ship : null;
    }

    /// <summary>No menu, PDA or loading screen in front.</summary>
    internal static bool HandsFree() => AvatarInputHandler.main && AvatarInputHandler.main.IsEnabled();

    /// <summary>
    /// Whether the keys write a text now, in the chat, the console or on a sign. The game then doesn't let you walk
    /// either. Unlike HandsFree, this says nothing about the outside cameras: you can steer while you look through them.
    /// </summary>
    internal static bool Typing() => FPSInputModule.current && FPSInputModule.current.lockMovement;
}

/// <summary>Counts what goes wrong inside a group of hooks, and turns the group off when it keeps happening.</summary>
internal sealed class HookGuard
{
    private const int MaxFailures = 5;

    private readonly string _what;
    private int _failures;

    /// <param name="what">What stops working, for the log.</param>
    public HookGuard(string what) => _what = what;

    public bool On => _failures <= MaxFailures;

    public void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("helm-" + _what, $"Something went wrong with {_what}. HundoBuddy leaves that alone if it keeps happening. {e}");
    }
}
