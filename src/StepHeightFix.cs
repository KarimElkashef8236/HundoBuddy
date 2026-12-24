using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Lets you walk over small steps and up slopes again: door sills in bases, moonpool stairs, wrecks, beaches.
///
/// When you spawn, Nitrox 1.8.1 adds a second walking motor to you, for inside a Cyclops. While it starts up, that
/// motor writes its built-in step height and slope limit (0.3 m and 45 degrees) to the character controller it
/// shares with the game's own motor, and copies the real settings only afterwards. So everyone walks with
/// too low a step height from then on, Cyclops or not, and stops dead at ledges the game lets you walk over.
///
/// This puts the game's own values back once Nitrox is done. A Nitrox version that already does it right is left alone.
/// </summary>
internal static class StepHeightFix
{
    // Postfix on NitroxClient...CyclopsMotor.Initialize(GroundMotor reference), which runs once per spawn.
    public static void Initialize_Postfix(GroundMotor __0)
    {
        try
        {
            CharacterController body = __0 ? __0.controller : null;
            GroundMotor.CharacterMotorController wanted = __0 ? __0.controllerSetup : null;
            if (!body || wanted == null || (body.stepOffset == wanted.stepOffset && body.slopeLimit == wanted.slopeLimit))
            {
                return;
            }
            string before = $"{body.stepOffset:F2} m and {body.slopeLimit:F0} degrees";
            body.stepOffset = wanted.stepOffset;
            body.slopeLimit = wanted.slopeLimit;
            Plugin.Log.LogInfo($"Put your step height and slope limit back to {body.stepOffset:F2} m and {body.slopeLimit:F0} degrees (Nitrox had set {before}).");
        }
        catch (Exception e)
        {
            Plugin.LogOnce("step-height", $"Couldn't put your step height back, so you may get stuck on small steps: {e}");
        }
    }
}
