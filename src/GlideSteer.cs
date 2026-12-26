using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What "forward" means while you hold a Seaglide. The names are what a player types in the settings file.</summary>
internal enum GlideSteering
{
    Head,
    Nose,
    Halfway,
}

/// <summary>
/// Fly where you point: with a Seaglide in hand, "forward" can be where its nose points instead of where you look.
///
/// The game turns your stick by the view's rotation once per physics step. That one rotation is exchanged here. The
/// view itself is never touched, and without a Seaglide, or with the setting on Head, nothing changes at all. That
/// includes SubmersedVR's own setting for swimming where your hand points. With both hands on it, the nose always
/// steers, see GlideTwoHands.
/// </summary>
internal static class GlideSteer
{
    private const float SteadyTime = 0.12f; // Seconds. Takes out the tremble of a stretched-out hand.
    private const float Forget = 0.25f;     // After a longer break it starts from where the nose is.
    private const int MaxFailures = 5;

    private static Vector3 _nose;
    private static float _at = float.NegativeInfinity;
    private static int _failures;

    /// <summary>Queues the hook. Only with SubmersedVR: without it the Seaglide always points where you look.</summary>
    public static void Register() =>
        Hooks.Add(Hooks.Game, "UnderwaterMotor", "UpdateMove", typeof(GlideSteer), transpiler: nameof(Move_Transpiler));

    // Transpiler on UnderwaterMotor.UpdateMove(). It reads one rotation, that of the view, and gets Forward instead.
    public static IEnumerable<CodeInstruction> Move_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        MethodInfo read = AccessTools.PropertyGetter(typeof(Transform), nameof(Transform.rotation));
        List<CodeInstruction> found = code.FindAll(instruction => instruction.Calls(read));
        if (found.Count != 1)
        {
            Plugin.Log.LogWarning("This version of the game swims in another way, so the Seaglide always goes where you look.");
            return code;
        }
        found[0].opcode = OpCodes.Call;
        found[0].operand = AccessTools.Method(typeof(GlideSteer), nameof(Forward));
        return code;
    }

    /// <summary>The rotation your stick is meant in.</summary>
    public static Quaternion Forward(Transform view)
    {
        Quaternion rotation = view.rotation;
        float hands = GlideTwoHands.Share;
        if ((GlideTogether.Steering.Value == GlideSteering.Head && hands <= 0f) || _failures > MaxFailures)
        {
            return rotation;
        }
        try
        {
            Seaglide glide = Player.main && Player.main.motorMode == Player.MotorMode.Seaglide ? GlideTogether.Held() : null;
            if (!glide)
            {
                return rotation;
            }
            float now = Time.unscaledTime;
            Vector3 nose = glide.transform.forward;
            _nose = now - _at > Forget ? nose : Steady(_nose, nose, Time.deltaTime);
            _at = now;
            Vector3 look = rotation * Vector3.forward;
            Vector3 wanted = Wanted(look, _nose, GlideTogether.Steering.Value);
            if (hands > 0f)
            {
                wanted = Vector3.Slerp(wanted, _nose, hands);
            }
            return Quaternion.FromToRotation(look, wanted) * rotation;
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("glide-steer", $"Couldn't steer with the Seaglide's nose; it goes where you look if this keeps happening. {e}");
            return rotation;
        }
    }

    internal static Vector3 Steady(Vector3 was, Vector3 nose, float time)
    {
        Vector3 between = Vector3.Lerp(was, nose, 1f - Mathf.Exp(-time / SteadyTime));
        return between.sqrMagnitude > 0.01f ? between.normalized : nose; // They pointed away from each other.
    }

    internal static Vector3 Wanted(Vector3 look, Vector3 nose, GlideSteering steering)
    {
        if (steering == GlideSteering.Head)
        {
            return look;
        }
        Vector3 between = look + nose;
        return steering == GlideSteering.Nose ? nose
            : between.sqrMagnitude > 0.01f ? between.normalized : look; // Pointing straight back has no middle.
    }
}
