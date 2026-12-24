using UnityEngine;

namespace HundoBuddy;

// Something in a friend's hand that Nitrox doesn't know about. See FriendCarry.
internal sealed partial class RemoteVrHands
{
    /// <summary>The bone of a hand that follows a controller, to hang something on. False while it doesn't.</summary>
    /// <param name="palm">From the wrist to the middle of the palm, in the bone's own directions.</param>
    public bool TryHand(bool left, out Transform wrist, out Vector3 palm)
    {
        Arm arm = left ? _left : _right;
        bool follows = _active && arm.Driving;
        wrist = follows ? arm.Chain.nodes[2].transform : null;
        palm = follows ? arm.Palm : Vector3.zero;
        return wrist;
    }
}
