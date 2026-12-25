using System;
using HarmonyLib;

namespace HundoBuddy;

/// <summary>
/// Your controllers only buzz for the vehicle you sit in.
///
/// SubmersedVR adds its vibration after the game's methods and doesn't ask whose vehicle it is. Nitrox plays your
/// friend's punches and hook in your game, and those go through the same methods. So your hands buzzed with every punch
/// of his claw, all the time his hook was out, and when any vehicle or ship nearby was too deep.
///
/// The game's own part already stops early for a friend's suit. Now SubmersedVR's does too.
/// </summary>
internal static class OwnBuzz
{
    private static AccessTools.FieldRef<ExosuitClawArm, Exosuit> _clawSuit;
    private static AccessTools.FieldRef<ExosuitGrapplingArm, Exosuit> _hookSuit;

    public static void Register()
    {
        if (!Hooks.SubmersedVr)
        {
            return;
        }
        Hooks.Add(Hooks.Submersed, "SubmersedVR.CrushDamagetHaptics", "Postfix", typeof(OwnBuzz), prefix: nameof(TooDeep_Prefix));
        try
        {
            _clawSuit = AccessTools.FieldRefAccess<ExosuitClawArm, Exosuit>("exosuit");
            _hookSuit = AccessTools.FieldRefAccess<ExosuitGrapplingArm, Exosuit>("exosuit");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"A friend's Prawn Suit can still make your controllers buzz in this version of the game: {e.Message}");
            return;
        }
        Hooks.Add(Hooks.Submersed, "SubmersedVR.ExosuitClawArmHaptics", "Postfix", typeof(OwnBuzz), prefix: nameof(Claw_Prefix));
        Hooks.Add(Hooks.Submersed, "SubmersedVR.ExosuitGrapplingArmHaptics", "Postfix", typeof(OwnBuzz), prefix: nameof(Hook_Prefix));
        Hooks.Add(Hooks.Submersed, "SubmersedVR.ExosuitGrapplingActiveArmHaptics", "Postfix", typeof(OwnBuzz), prefix: nameof(Hook_Prefix));
    }

    // Prefixes on SubmersedVR's own postfixes, which take the arm as their only argument. False skips the buzz.
    public static bool Claw_Prefix(ExosuitClawArm __0) => IsMine(__0 ? _clawSuit(__0) : null);

    public static bool Hook_Prefix(ExosuitGrapplingArm __0) => IsMine(__0 ? _hookSuit(__0) : null);

    // The same for the one that buzzes when something is below its crush depth: a vehicle, or a Cyclops.
    public static bool TooDeep_Prefix(CrushDamage __0)
    {
        if (!__0)
        {
            return false;
        }
        if (__0.vehicle)
        {
            return IsMine(__0.vehicle);
        }
        return Player.main && Player.main.currentSub && Player.main.currentSub.gameObject == __0.gameObject;
    }

    private static bool IsMine(Vehicle vehicle) => vehicle && vehicle.GetPilotingMode();
}
