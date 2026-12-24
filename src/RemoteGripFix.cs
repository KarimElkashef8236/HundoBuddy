using System;
using RootMotion.FinalIK;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Puts a friend's hands on the controls when they board while your PDA is open.
///
/// The game keeps hands off vehicle controls while the PDA is out, and tries again when it closes. A friend's
/// avatar checks your PDA, because it is a copy of your body, and Nitrox replaces the part that tries again. So
/// if your PDA was open when they took the controls, their hands stayed off them for the whole ride.
///
/// For avatars this does the step your PDA made the game skip. If the game didn't skip it, doing it twice
/// changes nothing.
/// </summary>
internal static class RemoteGripFix
{
    // Postfix on ArmsController.Reconfigure(PlayerTool tool). Runs when hands or tools change, not every frame.
    public static void Reconfigure_Postfix(ArmsController __instance, PlayerTool __0, FullBodyBipedIK ___ik, Transform ___leftWorldTarget, Transform ___rightWorldTarget)
    {
        try
        {
            if (__0 || (!___leftWorldTarget && !___rightWorldTarget) || !___ik || RemoteArmsGuard.IsLocal(__instance))
            {
                return;
            }
            IKSolverFullBodyBiped solver = ___ik.solver;
            if (___leftWorldTarget)
            {
                solver.leftHandEffector.target = ___leftWorldTarget;
                IKConstraintBend elbow = solver.GetBendConstraint(FullBodyBipedChain.LeftArm);
                elbow.bendGoal = null;
                elbow.weight = 0f;
            }
            if (___rightWorldTarget)
            {
                solver.rightHandEffector.target = ___rightWorldTarget;
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("remote-grip", $"Couldn't put a friend's hands on the controls: {e}");
        }
    }
}
