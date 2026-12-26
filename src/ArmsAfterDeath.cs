using System;
using System.Collections;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Tools sit right in your hand again after you died in a seat.
///
/// SubmersedVR hangs your hands on other bones than the game does. The animation that puts each tool into the palm knows
/// the bones from before, so that works. But when you die while you steer, sleep or sit, the game makes the animation
/// look up its bones again. It doesn't find the hands then, and for the rest of the session every tool hangs crooked
/// and a hand's width off. So after you wake up it looks them up once more, with the hands back where they were.
/// </summary>
internal static class ArmsAfterDeath
{
    private const float Wait = 1f;       // Seconds after you wake up. The screen is still dark.
    private const float Nudge = 0.0005f; // Metres. Half a millimetre, for one frame.

    /// <summary>Queues the hook. Only with SubmersedVR.</summary>
    public static void Register() =>
        Hooks.Add(Hooks.Game, "Player", "MovePlayerToRespawnPoint", typeof(ArmsAfterDeath), postfix: nameof(WokeUp_Postfix));

    // Postfix on Player.MovePlayerToRespawnPoint(), which wakes you up after a death.
    public static void WokeUp_Postfix(Player __instance) => __instance.StartCoroutine(Check(__instance));

    private static IEnumerator Check(Player player)
    {
        yield return new WaitForSecondsRealtime(Wait);
        yield return null; // Now it's before this frame's animation.
        Transform socket = Socket();
        Animator animator = player ? player.playerAnimator : null;
        if (!socket || !animator || !animator.isActiveAndEnabled)
        {
            yield break;
        }
        Vector3 nudged = socket.localPosition + new Vector3(Nudge, 0f, 0f);
        socket.localPosition = nudged;
        yield return new WaitForEndOfFrame();
        if (!socket || !animator || socket.localPosition != nudged)
        {
            yield break; // The animation has put it right, so it still knows the hand.
        }
        try
        {
            LookUpAgain(animator);
            Plugin.Log.LogInfo("Your tools sit right in your hands again.");
        }
        catch (Exception e)
        {
            Plugin.LogOnce("arms-after-death", $"Couldn't put your tools right in your hands after you woke up. {e}");
        }
    }

    /// <summary>Where tools hang in the right hand.</summary>
    private static Transform Socket()
    {
        Transform wrist = HelmWheelHands.Wrist(1);
        return wrist ? wrist.Find("attach1") : null;
    }

    private static void LookUpAgain(Animator animator)
    {
        // Looking up the bones also forgets everything the animation was told.
        AnimatorControllerParameter[] told = animator.parameters;
        var values = new float[told.Length];
        for (int i = 0; i < told.Length; i++)
        {
            values[i] = told[i].type switch
            {
                AnimatorControllerParameterType.Float => animator.GetFloat(told[i].nameHash),
                AnimatorControllerParameterType.Int => animator.GetInteger(told[i].nameHash),
                _ => animator.GetBool(told[i].nameHash) ? 1f : 0f,
            };
        }
        var weights = new float[animator.layerCount];
        for (int i = 0; i < weights.Length; i++)
        {
            weights[i] = animator.GetLayerWeight(i);
        }

        WithHandsBack(0, () => WithHandsBack(1, animator.Rebind));

        for (int i = 0; i < told.Length; i++)
        {
            if (animator.IsParameterControlledByCurve(told[i].nameHash))
            {
                continue;
            }
            switch (told[i].type)
            {
                case AnimatorControllerParameterType.Float:
                    animator.SetFloat(told[i].nameHash, values[i]);
                    break;
                case AnimatorControllerParameterType.Int:
                    animator.SetInteger(told[i].nameHash, (int)values[i]);
                    break;
                case AnimatorControllerParameterType.Bool:
                    animator.SetBool(told[i].nameHash, values[i] > 0f);
                    break;
            }
        }
        for (int i = 1; i < weights.Length; i++)
        {
            animator.SetLayerWeight(i, weights[i]);
        }
    }

    private static void WithHandsBack(int hand, Action act)
    {
        Transform wrist = HelmWheelHands.Wrist(hand), elbow = HelmWheelHands.Elbow(hand);
        if (!wrist || !elbow || wrist.parent == elbow)
        {
            throw new InvalidOperationException("SubmersedVR keeps your hands in another place than expected.");
        }
        Transform parent = wrist.parent;
        Vector3 at = wrist.position;
        Quaternion turn = wrist.rotation;
        wrist.SetParent(elbow, false);
        try
        {
            act();
        }
        finally
        {
            wrist.SetParent(parent, false);
            wrist.SetPositionAndRotation(at, turn);
        }
    }
}
