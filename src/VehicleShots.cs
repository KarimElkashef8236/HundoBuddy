using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Torpedoes in VR, and which controller shakes when a Prawn Suit's arm does something.
///
/// A torpedo leaves in the direction the game calls "aiming", which is the camera. SubmersedVR changed that for tools
/// and arms, but not here, so torpedoes flew where your head looked. Now they fly where your hand points: the right one
/// in the Seamoth, and the one on the arm's side in the Prawn Suit. Nitrox reads the direction from the torpedo itself,
/// so a friend sees the same shot.
///
/// SubmersedVR shakes the left controller for the hook and the torpedo arm on the right side too. It asks whether the
/// right arm is this claw, which a hook or a torpedo arm never is.
/// </summary>
internal static class VehicleShots
{
    private static readonly HookGuard Guard = new("aiming torpedoes"), BuzzGuard = new("the vibration of the Prawn Suit's right arm");

    private static bool _resolved;
    private static MethodInfo _play;
    private static readonly object[] Hook = { null, 0f, 0.2f, 10f, 0.5f }, Torpedo = { null, 1.2f, 0.8f, 10f, 1f }; // SubmersedVR's numbers.

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "Vehicle", "TorpedoShot", typeof(VehicleShots), transpiler: nameof(TorpedoShot_Transpiler));
        Hooks.Add(Hooks.Submersed, "SubmersedVR.ExosuitGrapplingArmHaptics", "Postfix", typeof(VehicleShots), prefix: nameof(HookBuzz_Prefix));
        Hooks.Add(Hooks.Submersed, "SubmersedVR.ExosuitTorpedoArmHaptics", "Postfix", typeof(VehicleShots), prefix: nameof(TorpedoBuzz_Prefix));
    }

    // ---------- Torpedoes ----------

    public static IEnumerable<CodeInstruction> TorpedoShot_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        MethodInfo aiming = AccessTools.Method(typeof(SNCameraRoot), nameof(SNCameraRoot.GetAimingTransform));
        List<CodeInstruction> asks = code.FindAll(i => (i.opcode == OpCodes.Callvirt || i.opcode == OpCodes.Call) && Equals(i.operand, aiming));
        if (asks.Count == 1)
        {
            // The third argument: the tube it leaves from, which says whose torpedo it is.
            code.Insert(code.IndexOf(asks[0]), new CodeInstruction(OpCodes.Ldarg_2));
            asks[0].opcode = OpCodes.Call;
            asks[0].operand = AccessTools.Method(typeof(VehicleShots), nameof(TorpedoAim));
        }
        else
        {
            Plugin.LogOnce("torpedo-aim", "This game version aims torpedoes in another way, so in VR they still follow your head.");
        }
        return code;
    }

    /// <summary>In the place of SNCameraRoot.GetAimingTransform. Only its direction is used.</summary>
    internal static Transform TorpedoAim(SNCameraRoot cameras, Transform tube)
    {
        if (Guard.On)
        {
            try
            {
                ExosuitTorpedoArm arm = tube.GetComponentInParent<ExosuitTorpedoArm>();
                bool left = arm && PrawnArms.IsLeftHand(arm.GetComponentInParent<Exosuit>(), arm);
                Transform hand = HandAim.Pointer(left);
                if (hand)
                {
                    return hand;
                }
            }
            catch (Exception e)
            {
                Guard.Failed(e);
            }
        }
        return cameras.GetAimingTransform();
    }

    // ---------- Vibration ----------

    // Prefixes on what SubmersedVR runs after ExosuitGrapplingArm.OnHit and ExosuitTorpedoArm.Shoot.
    public static bool HookBuzz_Prefix(ExosuitGrapplingArm __0) => Buzz(__0, Hook);

    public static bool TorpedoBuzz_Prefix(ExosuitTorpedoArm __0) => Buzz(__0, Torpedo);

    /// <returns>Whether SubmersedVR should go on: only for a left arm, which it gets right.</returns>
    private static bool Buzz(MonoBehaviour arm, object[] pulse)
    {
        if (!BuzzGuard.On)
        {
            return true;
        }
        try
        {
            Exosuit suit = arm ? arm.GetComponentInParent<Exosuit>() : null;
            if (!suit || !Resolve())
            {
                return true;
            }
            if (!PrawnArms.Drives(suit))
            {
                return false; // A friend's suit is not in your hands.
            }
            if (!ReferenceEquals(suit.GetArm(1), arm))
            {
                return true;
            }
            _play.Invoke(null, pulse);
            return false;
        }
        catch (Exception e)
        {
            BuzzGuard.Failed(e);
            return true;
        }
    }

    /// <summary>
    /// Whether this SubmersedVR has what's needed. Looked up once. This is the method that keeps to SubmersedVR's own
    /// switch for the game's vibrations, because these are its vibrations and not HundoBuddy's.
    /// </summary>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            MethodInfo play = Hooks.FindType(Hooks.Submersed, "SubmersedVR.HapticsVR")?.GetMethod("PlayGameHaptics",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            ParameterInfo[] args = play?.GetParameters();
            if (args?.Length == 5 && args[0].ParameterType.IsEnum
                && Array.TrueForAll(args, a => a.Position == 0 || a.ParameterType == typeof(float)))
            {
                Hook[0] = Torpedo[0] = Enum.Parse(args[0].ParameterType, "Right");
                _play = play;
            }
            else
            {
                Plugin.Log.LogWarning("This SubmersedVR version vibrates in another way, so the Prawn Suit's right arm still shakes the left controller.");
            }
        }
        return _play != null;
    }
}
