using System;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// A level view while a Seamoth or Prawn suit is launched from the Cyclops, or docked.
///
/// During these animations the game copies the turning of the animated body onto your view, nodding included: up to 25
/// degrees down and up in the Seamoth, 11 in the Prawn. On a monitor that looks alive. In VR your head didn't do it,
/// and your stomach notices.
///
/// This keeps the turning to the side and takes the nodding and tilting out, so "up" stays the ship's up, as it is
/// when you walk aboard. Your eyes keep the place the animation gives them.
/// </summary>
internal static class CalmDockingView
{
    private const int MaxFailures = 5;

    private static int _failures;
    private static PlayerCinematicController _known; // Whose ship was looked up last.
    private static SubRoot _ship;

    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Game, "PlayerCinematicController", "ManagedLateUpdate", typeof(CalmDockingView), postfix: nameof(Moved_Postfix));
        }
    }

    internal static bool IsDocking(string animation) =>
        animation is "cyclops_launch" or "cyclops_dock" or "exosuit_launch" or "exosuit_dock";

    // Postfix on PlayerCinematicController.ManagedLateUpdate, every frame for every one of them. The player is null
    // when it is a friend's vehicle.
    public static void Moved_Postfix(PlayerCinematicController __instance, Player ___player)
    {
        if (!__instance.cinematicModeActive || !___player || _failures > MaxFailures || !IsDocking(__instance.playerViewAnimationName)
            || !ShipInterior.CalmDocking.Value || !XRSettings.enabled)
        {
            return;
        }
        try
        {
            if (!ReferenceEquals(_known, __instance))
            {
                _known = __instance;
                _ship = __instance.GetComponentInParent<SubRoot>();
            }
            if (!_ship)
            {
                return;
            }
            Vector3 up = _ship.transform.up;
            Transform body = ___player.transform;
            Vector3 ahead = Flatten(body.forward, up);
            if (ahead == Vector3.zero)
            {
                return;
            }
            Vector3 eyes = ___player.camAnchor.position;
            Quaternion level = Quaternion.LookRotation(ahead, up);
            body.rotation = level;
            body.position += eyes - ___player.camAnchor.position; // The eyes aren't where the body turns.
            MainCameraControl.main.transform.SetPositionAndRotation(eyes, level);
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("calm-docking", $"Couldn't keep the view level while docking: {e}");
        }
    }

    /// <summary>The part of a direction that is at right angles to "up". Zero when there is next to nothing left.</summary>
    internal static Vector3 Flatten(Vector3 direction, Vector3 up)
    {
        Vector3 flat = direction - up * Vector3.Dot(direction, up);
        return flat.sqrMagnitude > 0.01f ? flat : Vector3.zero;
    }
}
