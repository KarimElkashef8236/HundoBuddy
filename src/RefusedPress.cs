using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Presses that the ship refuses.
///
/// A locked door, a light switch without power or during silent running, a vehicle that can't be launched: the game
/// just does nothing, and in VR that feels like you missed. Now both controllers buzz twice, shortly. The light
/// switches gave no hint at all, so they also say why.
///
/// One of them was worse than nothing. With a full inventory a fire extinguisher can't be taken from its holder, but
/// Nitrox marks the holder as empty before the game has checked, and tells everyone. The extinguisher was gone for
/// good. Now the check comes first.
/// </summary>
internal static class RefusedPress
{
    // Nitrox passes a click on a docked vehicle on twice: once to ask the server, and again with its answer.
    private const float LeastBetween = 0.6f;
    private const int MaxFailures = 5;

    private static float _nextBuzz;
    private static int _failures;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "FireExtinguisherHolder", "OnHandClick", typeof(RefusedPress), prefix: nameof(Extinguisher_Prefix));
        Hooks.Add(Hooks.Game, "CyclopsLightingControlLightingButton", "OnHandClick", typeof(RefusedPress), prefix: nameof(Lights_Prefix));
        Hooks.Add(Hooks.Game, "CyclopsLightingControlFloodlightsButton", "OnHandClick", typeof(RefusedPress), prefix: nameof(Lights_Prefix));
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Game, "Openable", "OnHandClick", typeof(RefusedPress), prefix: nameof(Door_Prefix));
            Hooks.Add(Hooks.Game, "DockedVehicleHandTarget", "OnHandClick", typeof(RefusedPress), prefix: nameof(Vehicle_Prefix));
            Hooks.Add(Hooks.Game, "CyclopsSilentRunningAbilityButton", "OnClick", typeof(RefusedPress), prefix: nameof(Switch_Prefix));
            Hooks.Add(Hooks.Game, "CyclopsShieldButton", "OnClick", typeof(RefusedPress), prefix: nameof(Switch_Prefix));
            Hooks.Add(Hooks.Game, "CyclopsSonarButton", "OnClick", typeof(RefusedPress), prefix: nameof(Button_Prefix));
            Hooks.Add(Hooks.Game, "CyclopsFireSuppressionSystemButton", "OnClick", typeof(RefusedPress), prefix: nameof(Button_Prefix));
        }
    }

    // Prefix on FireExtinguisherHolder.OnHandClick(hand).
    public static bool Extinguisher_Prefix(FireExtinguisherHolder __instance, bool ___isTakeTankAsyncInProgress)
    {
        try
        {
            if (!__instance.hasTank || ___isTakeTankAsyncInProgress || !Inventory.main || Inventory.main.HasRoomFor(TechType.FireExtinguisher))
            {
                return true;
            }
            ErrorMessage.AddError(Language.main.Get("InventoryFull")); // As the game itself says it.
            Buzz();
            return false;
        }
        catch (Exception e)
        {
            Failed(e);
            return true;
        }
    }

    // Prefix on Openable.OnHandClick(hand). A door that is still moving isn't refusing anything.
    public static void Door_Prefix(Openable __instance, bool ___animating) =>
        BuzzIf(() => !___animating && (__instance.isLocked || (__instance.TryGetComponent(out Sealed seal) && seal.IsSealed())));

    // Prefix on OnHandClick(hand) of the two light switches. Unlike the others, they don't say why in any way.
    public static void Lights_Prefix(HandTarget __instance) =>
        BuzzIf(() =>
        {
            CyclopsLightingPanel panel = __instance.GetComponentInParent<CyclopsLightingPanel>();
            SubRoot ship = panel ? panel.cyclopsRoot : null;
            bool noPower = ship && ship.powerRelay.GetPowerStatus() == PowerSystem.Status.Offline;
            if (!noPower && !(ship && ship.silentRunning))
            {
                return false;
            }
            GameMessages.Show(noPower ? "The lights have no power." : "The lights stay off during silent running.");
            return true;
        });

    // Prefix on DockedVehicleHandTarget.OnHandClick(hand).
    public static void Vehicle_Prefix(DockedVehicleHandTarget __instance) =>
        BuzzIf(() => __instance.dockingBay.GetDockedVehicle() && !__instance.dockingBay.HasUndockingClearance());

    // Prefix on OnClick of silent running and the shield. Switching them off always works.
    public static void Switch_Prefix(SubRoot ___subRoot, bool ___active) => BuzzIf(() => !___active && HasNoPower(___subRoot));

    // Prefix on OnClick of the sonar and the fire suppression.
    public static void Button_Prefix(SubRoot ___subRoot) => BuzzIf(() => HasNoPower(___subRoot));

    private static bool HasNoPower(SubRoot ship) => ship && Player.main.currentSub == ship && !ship.powerRelay.IsPowered();

    private static void BuzzIf(Func<bool> refused)
    {
        try
        {
            if (_failures <= MaxFailures && refused())
            {
                Buzz();
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    /// <summary>In both hands: either trigger can press what the right one points at.</summary>
    internal static void Buzz()
    {
        if (Time.unscaledTime >= _nextBuzz)
        {
            _nextBuzz = Time.unscaledTime + LeastBetween;
            Haptics.Buzz(Haptics.Hand.Both, 0.04f, 120f, 0.6f);
            Haptics.Buzz(Haptics.Hand.Both, 0.04f, 120f, 0.6f, 0.13f);
        }
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("refused-press", $"Couldn't check whether the ship refuses a press: {e}");
    }
}
