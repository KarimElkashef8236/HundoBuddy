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
/// A hand that closes around the steering wheel closes its trigger too, a little before or after the grip. That is no
/// press. So a trigger that goes down near the wheel waits a moment to see whether the grip follows.
///
/// The laser also reaches ten metres and goes through walls, so someone at the other end of the ship could switch the
/// engine off by accident. Whoever isn't steering now has to stand near the helm.
/// </summary>
internal static class HelmButtons
{
    /// <summary>Metres from your eyes to the button. Enough to help from behind the pilot's seat.</summary>
    internal const float Reach = 3f;

    private const float GripFollows = 0.2f; // Seconds from the trigger to the grip, when a hand closes around the wheel.

    private static readonly HookGuard Guard = new("the laser on the helm's buttons");
    private static AccessTools.FieldRef<CyclopsFireSuppressionSystemButton, bool> _pointingAtFire;

    // The button the laser was last on, and whether it is one of a helm. Looked up once per button.
    private static LeftHandButton _button;
    private static bool _onHelm;
    private static int _pointedAt = -100; // The frame.
    private static int _elsewhereAt = -100;

    /// <summary>What a hand's trigger will do unless that hand takes the wheel.</summary>
    private sealed class LatePress
    {
        public LeftHandButton Button;
        public CyclopsLightingPanel Lights;
        public float At;
    }

    private static readonly LatePress[] Late = { new(), new() }; // Left and right hand.
    private static bool _pressingLate;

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
            if (eyes && !MayPress(HelmControls.Steering(), Vector3.Distance(eyes.transform.position, __instance.transform.position)))
            {
                return false;
            }
            return !(HelmInput.LeftTriggerDown() && GameInput.GetButtonDown(GameInput.Button.LeftHand) && IsForWheel(0, __instance, null));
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
                && Inventory.main && Inventory.main.GetHeld() == null && !IsForWheel(1, __instance, null))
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
    public static bool ToggleFloodlights_Prefix(CyclopsLightingPanel __instance)
    {
        if (!Guard.On || _pressingLate)
        {
            return true;
        }
        try
        {
            SubRoot ship = HelmControls.Steering();
            if (!ship)
            {
                return true;
            }
            // The game tells every Cyclops there is. Only the lights of yours can wait.
            return !(OnButton || JustPointedAt(Time.frameCount, _elsewhereAt) || PointingAtFireButton(ship))
                   && !IsForWheel(1, null, __instance.cyclopsRoot == ship ? __instance : null);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
    }

    /// <summary>
    /// Whether this trigger isn't a press, or not yet. Only asked when one goes down. Give what it would press.
    /// </summary>
    private static bool IsForWheel(int hand, LeftHandButton button, CyclopsLightingPanel lights)
    {
        TriggerUse use = HelmWheel.Trigger(left: hand == 0);
        if (use != TriggerUse.Wait)
        {
            return use == TriggerUse.Grab;
        }
        if (!HelmControls.Running)
        {
            return false; // Nobody would press it later.
        }
        if (button || lights)
        {
            Late[hand].Button = button;
            Late[hand].Lights = lights;
            Late[hand].At = Time.unscaledTime + GripFollows;
        }
        return true;
    }

    /// <summary>Every frame: presses what waited, once it is clear that the hand didn't take the wheel.</summary>
    public static void Tick()
    {
        for (int hand = 0; hand < Late.Length; hand++)
        {
            LatePress late = Late[hand];
            if (late.At <= 0f)
            {
                continue;
            }
            bool dropped = HelmWheel.IsHolding(left: hand == 0) || !HelmControls.Steering() || !HelmControls.HandsFree();
            if (!dropped && Time.unscaledTime < late.At)
            {
                continue;
            }
            late.At = 0f;
            if (!dropped)
            {
                Press(late);
            }
        }
    }

    private static void Press(LatePress late)
    {
        _pressingLate = true;
        try
        {
            if (late.Button && late.Button.isActiveAndEnabled)
            {
                late.Button.onClick.Invoke();
            }
            else if (late.Lights)
            {
                late.Lights.ToggleFloodlights();
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
        finally
        {
            _pressingLate = false;
        }
    }

    /// <summary>The button that puts out fires is of another kind. Only looked up when the trigger is pressed.</summary>
    private static bool PointingAtFireButton(SubRoot ship)
    {
        CyclopsFireSuppressionSystemButton fire = ship.GetComponentInChildren<CyclopsFireSuppressionSystemButton>();
        return fire && Resolve() && _pointingAtFire(fire);
    }

    /// <summary>The laser is on one of the game's own buttons.</summary>
    internal static bool OnButton => JustPointedAt(Time.frameCount, _pointedAt);

    /// <summary>The laser is on something of ours that takes the right trigger, so that leaves the lights alone.</summary>
    internal static void OnSomethingElse() => _elsewhereAt = Time.frameCount;

    internal static bool Resolve() =>
        (_pointingAtFire ??= AccessTools.FieldRefAccess<CyclopsFireSuppressionSystemButton, bool>("mouseHover")) != null;

    internal static bool MayPress(bool steering, float distance) => steering || distance <= Reach;

    /// <summary>The laser is handled at the end of a frame and the lights at its start, so the last frame counts too.</summary>
    internal static bool JustPointedAt(int frame, int pointedAt) => frame - pointedAt <= 1;
}
