using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Your left hand when the PDA doesn't open.
///
/// The game can refuse to open it, for example at a helm or while a tool is busy. SubmersedVR turns the left hand to hold
/// a PDA all the same, and turns it back only when one closes. So the hand stayed bent until the next time.
/// </summary>
internal static class PdaHand
{
    internal struct Pose
    {
        public Transform Hand;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    /// <summary>The postfix has to come after SubmersedVR's, which turns the hand.</summary>
    public static void Register() =>
        Hooks.Add(Hooks.Game, "PDA", "Open", typeof(PdaHand), prefix: nameof(Open_Prefix), postfix: nameof(Open_Postfix), priority: Priority.Low);

    public static void Open_Prefix(out Pose __state)
    {
        __state = default;
        if (HandSync.LocalHands(out Transform left, out _))
        {
            __state = new Pose { Hand = left, Position = left.localPosition, Rotation = left.localRotation };
        }
    }

    public static void Open_Postfix(PDA __instance, bool __result, Pose __state)
    {
        // It also refuses when it is open already. Then the hand is right.
        if (!__result && !__instance.isInUse && __state.Hand)
        {
            __state.Hand.localPosition = __state.Position;
            __state.Hand.localRotation = __state.Rotation;
        }
    }
}
