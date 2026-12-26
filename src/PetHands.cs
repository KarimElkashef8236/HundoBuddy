using UnityEngine;

namespace HundoBuddy;

/// <summary>Where your hands are, for calling and touching a cuddlefish.</summary>
internal static class PetHands
{
    /// <summary>The middle of both palms, in the world, where your view is now. False without a headset.</summary>
    public static bool Palms(out Vector3 left, out Vector3 right)
    {
        if (!Hooks.SubmersedVr || !HandSync.LocalHands(out Transform leftHand, out Transform rightHand))
        {
            left = right = default;
            return false;
        }
        left = leftHand.position + leftHand.rotation * HelmWheelHands.Palm(0);
        right = rightHand.position + rightHand.rotation * HelmWheelHands.Palm(1);
        return true;
    }
}
