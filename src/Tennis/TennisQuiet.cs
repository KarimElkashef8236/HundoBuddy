using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// What the game needn't draw while the hall hides it anyway: the ship, the sea, the fog, and everything far away. This is
/// what makes the hall save time. Each step remembers what it found, and Use is the only place where one is taken or
/// given back, so a step that isn't wanted any more is always undone, whatever the reason.
/// </summary>
internal static class TennisQuiet
{
    private const float Near = 12f; // Metres. The hall is 6 m long, and the largest room 10 m from corner to corner.

    private static readonly HookGuard Guard = new("leaving out what the hall at the tennis table hides");
    private static readonly TennisHidden Ship = new(), Signs = new();
    private static readonly float[] Distances = new float[32];
    private static readonly GameSwitch Water = new(), Shafts = new(), Fog = new();

    private static QuietStep _on;
    private static Camera _camera;
    private static float[] _distancesFound;
    private static WaterSurfaceOnCamera _surface;
    private static WaterSunShaftsOnCamera _shafts;
    private static WaterscapeVolumeOnCamera _volume;
    private static AccessTools.FieldRef<WaterSurfaceOnCamera, bool> _didDraw;
    private static bool _isResolved;

    /// <summary>The steps that are on right now.</summary>
    public static QuietStep On => _on;

    /// <summary>Queues the hook.</summary>
    public static void Register() =>
        Hooks.Add(Hooks.Game, "WaterscapeVolumeOnCamera", "OnPreCull", typeof(TennisQuiet), postfix: nameof(OnPreCull_Postfix));

    /// <summary>Called every frame, and with None to give everything back.</summary>
    /// <param name="kept">What stays visible in the ship: players, and everything of the tennis.</param>
    public static void Use(QuietStep wanted, SubRoot ship, List<Transform> kept)
    {
        wanted = Guard.On && ship && MainCamera.camera ? wanted : QuietStep.None;
        foreach (QuietStep step in Steps)
        {
            bool isOn = (_on & step) != 0, isWanted = (wanted & step) != 0;
            if (isOn == isWanted)
            {
                continue;
            }
            try
            {
                if (isWanted)
                {
                    _on |= step; // Before it is done, so that a step that fails halfway is given back like any other.
                    Take(step, ship, kept);
                }
                else
                {
                    Give(step);
                    _on &= ~step; // And here after it: what couldn't be given back is tried again.
                }
            }
            catch (Exception e)
            {
                Guard.Failed(e);
            }
        }
        if ((_on & QuietStep.HideSigns) != 0)
        {
            Signs.Hold();
        }
        if ((_on & QuietStep.NoWater) != 0 && _surface)
        {
            Water.Hold(_surface.GetVisible(), out bool isAgain);
            if (isAgain)
            {
                _surface.SetVisible(false);
            }
            // It keeps on working out its waves when the last picture before had some.
            if (_didDraw != null && _didDraw(_surface))
            {
                _didDraw(_surface) = false;
            }
        }
        if ((_on & QuietStep.NoWater) != 0 && _shafts)
        {
            HoldShafts();
        }
        if ((_on & QuietStep.NoFog) != 0 && _volume)
        {
            Fog.Hold(_volume.GetVisible(), out bool isAgain);
            if (isAgain)
            {
                _volume.SetVisible(false);
            }
        }
    }

    private static readonly QuietStep[] Steps =
    {
        QuietStep.CullFar, QuietStep.HideShip, QuietStep.NoWater, QuietStep.NoFog, QuietStep.HideSigns,
    };

    private static bool GameShowsWater => !Player.main || Player.main.displaySurfaceWater;

    // As the game decides it, see WaterSunShaftsOnCamera.UpdateForQuality.
    private static bool GameShowsShafts => QualitySettings.shadows != ShadowQuality.Disable;

    private static void Take(QuietStep step, SubRoot ship, List<Transform> kept)
    {
        Camera camera = MainCamera.camera;
        switch (step)
        {
            case QuietStep.CullFar:
                _camera = camera;
                _distancesFound = camera.layerCullDistances;
                for (int i = 0; i < Distances.Length; i++)
                {
                    Distances[i] = Near;
                }
                break;
            case QuietStep.HideShip:
                Ship.Take(ship.gameObject, kept, alsoCanvases: false);
                break;
            case QuietStep.HideSigns:
                // What sleeps now as well: a warning may light up on a display at any moment.
                Signs.Take(ship.gameObject, kept, alsoCanvases: true, alsoSleeping: true);
                break;
            case QuietStep.NoWater:
                Resolve();
                _surface = camera.GetComponent<WaterSurfaceOnCamera>();
                if (_surface)
                {
                    Water.Take(_surface.GetVisible(), GameShowsWater);
                    _surface.SetVisible(false);
                }
                TakeShafts(camera);
                break;
            case QuietStep.NoFog:
                _volume = camera.GetComponent<WaterscapeVolumeOnCamera>();
                if (_volume)
                {
                    Fog.Take(_volume.GetVisible(), GameShowsWater);
                    _volume.SetVisible(false);
                }
                break;
        }
    }

    private static void Give(QuietStep step)
    {
        switch (step)
        {
            case QuietStep.CullFar:
                if (_camera && _distancesFound != null)
                {
                    _camera.layerCullDistances = _distancesFound;
                }
                _camera = null;
                _distancesFound = null;
                break;
            case QuietStep.HideShip:
                Ship.Give();
                break;
            case QuietStep.HideSigns:
                Signs.Give();
                break;
            case QuietStep.NoWater:
                if (_surface)
                {
                    _surface.SetVisible(Water.Give(GameShowsWater));
                }
                _surface = null;
                GiveShafts();
                break;
            case QuietStep.NoFog:
                if (_volume)
                {
                    _volume.SetVisible(Fog.Give(GameShowsWater));
                }
                _volume = null;
                break;
        }
    }

    // The rays of the sun are laid over the finished picture. Inside the ship its hull keeps them away, but that is hidden,
    // so they would shine through the hall, with the shadows of the plants outside in them.
    private static void TakeShafts(Camera camera)
    {
        _shafts = camera.GetComponent<WaterSunShaftsOnCamera>();
        if (_shafts)
        {
            Shafts.Take(_shafts.enabled, GameShowsShafts);
            _shafts.enabled = false;
        }
    }

    private static void HoldShafts()
    {
        Shafts.Hold(_shafts.enabled, out bool isAgain);
        if (isAgain)
        {
            _shafts.enabled = false;
        }
    }

    private static void GiveShafts()
    {
        if (_shafts)
        {
            _shafts.enabled = Shafts.Give(GameShowsShafts);
        }
        _shafts = null;
    }

    private static void Resolve()
    {
        if (_isResolved)
        {
            return;
        }
        _isResolved = true;
        if (AccessTools.Field(typeof(WaterSurfaceOnCamera), "didRenderThisFrame")?.FieldType == typeof(bool))
        {
            _didDraw = AccessTools.FieldRefAccess<WaterSurfaceOnCamera, bool>("didRenderThisFrame");
        }
    }

    // Postfix on WaterscapeVolumeOnCamera.OnPreCull(), which writes its own distances in every picture. The far end of the
    // camera itself stays where it is: water, shades and the other cameras read that.
    public static void OnPreCull_Postfix(Camera ___camera)
    {
        try
        {
            if (TennisHall.IsLeftAlone)
            {
                TennisHall.Clear(); // Nobody looks after the hall any more, so nobody else would give anything back.
            }
            else if (Guard.On && (_on & QuietStep.CullFar) != 0 && ReferenceEquals(___camera, _camera))
            {
                ___camera.layerCullDistances = Distances;
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }
}

/// <summary>
/// A switch of the game that is held at off for a while. The game may switch it meanwhile, and then its newest wish
/// counts and not what was found at the start.
/// </summary>
internal sealed class GameSwitch
{
    private bool _found, _wish;

    /// <param name="isOn">How the switch is right now.</param>
    /// <param name="wish">What the game itself has noted down that it wants.</param>
    public void Take(bool isOn, bool wish)
    {
        _found = isOn;
        _wish = wish;
    }

    /// <param name="isAgain">The game has switched it on since, so it has to be switched off again.</param>
    public void Hold(bool isOn, out bool isAgain)
    {
        isAgain = isOn;
        _found |= isOn;
    }

    /// <summary>How the switch has to be from now on.</summary>
    public bool Give(bool wish) => wish == _wish ? _found : wish;
}
