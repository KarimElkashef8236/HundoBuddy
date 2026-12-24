using System;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The Cyclops's helm buttons under SubmersedVR's laser.
///
/// The laser comes from your right hand, but the buttons only listened to the left trigger and A. The right trigger, the
/// one you'd expect, switched the floodlights instead. Now it presses the button you point at, and leaves the lights
/// alone while you point at one.
///
/// The laser also reaches ten metres and goes through walls, so someone at the other end of the ship could switch the
/// engine off by accident. Whoever isn't steering now has to stand near the helm.
/// </summary>
internal static class HelmButtons
{
    /// <summary>Metres from your eyes to the button. Enough to help from behind the pilot's seat.</summary>
    internal const float Reach = 3f;

    private static readonly HookGuard Guard = new("the laser on the helm's buttons");
    private static AccessTools.FieldRef<CyclopsFireSuppressionSystemButton, bool> _pointingAtFire;

    // The button the laser was last on, and whether it is one of a helm. Looked up once per button.
    private static LeftHandButton _button;
    private static bool _onHelm;
    private static int _pointedAt = -100; // The frame.

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "LeftHandButton", "ManagedUpdate", typeof(HelmButtons),
            prefix: nameof(ManagedUpdate_Prefix), postfix: nameof(ManagedUpdate_Postfix));
        // After Nitrox's own prefix, which notes the lights' state for its postfix.
        Hooks.Add(Hooks.Game, "CyclopsLightingPanel", "ToggleFloodlights", typeof(HelmButtons),
            prefix: nameof(ToggleFloodlights_Prefix), priority: Priority.Low);
    }

    // The game calls this every frame for the button the laser is on, also while that button is switched off.
    public static bool ManagedUpdate_Prefix(LeftHandButton __instance)
    {
        if (!Guard.On)
        {
            return true;
        }
        try
        {
            if (!ReferenceEquals(__instance, _button))
            {
                _button = __instance;
                _onHelm = __instance.GetComponentInParent<CyclopsHelmHUDManager>();
            }
            if (!_onHelm)
            {
                return true;
            }
            _pointedAt = Time.frameCount;
            Camera eyes = MainCamera.camera;
            return !eyes || MayPress(HelmControls.Steering(), Vector3.Distance(eyes.transform.position, __instance.transform.position));
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
    }

    public static void ManagedUpdate_Postfix(LeftHandButton __instance, bool __runOriginal)
    {
        if (!__runOriginal || !_onHelm || !Guard.On)
        {
            return;
        }
        try
        {
            // A tool in your hand uses the same trigger. The left trigger and A have just been handled by the game.
            if (__instance && __instance.enabled && HelmInput.RightTriggerDown() && !GameInput.GetButtonDown(GameInput.Button.LeftHand)
                && Inventory.main && Inventory.main.GetHeld() == null)
            {
                __instance.onClick.Invoke();
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // The game sends this when the right trigger goes down at the helm. The button in the lights' own panel calls it too,
    // but the laser can't be on both.
    public static bool ToggleFloodlights_Prefix()
    {
        if (!Guard.On)
        {
            return true;
        }
        try
        {
            SubRoot ship = HelmControls.Steering();
            return !ship || !(JustPointedAt(Time.frameCount, _pointedAt) || PointingAtFireButton(ship));
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
    }

    /// <summary>The button that puts out fires is of another kind. Only looked up when the trigger is pressed.</summary>
    private static bool PointingAtFireButton(SubRoot ship)
    {
        CyclopsFireSuppressionSystemButton fire = ship.GetComponentInChildren<CyclopsFireSuppressionSystemButton>();
        return fire && Resolve() && _pointingAtFire(fire);
    }

    internal static bool Resolve() =>
        (_pointingAtFire ??= AccessTools.FieldRefAccess<CyclopsFireSuppressionSystemButton, bool>("mouseHover")) != null;

    internal static bool MayPress(bool steering, float distance) => steering || distance <= Reach;

    /// <summary>The laser is handled at the end of a frame and the lights at its start, so the last frame counts too.</summary>
    internal static bool JustPointedAt(int frame, int pointedAt) => frame - pointedAt <= 1;
}
