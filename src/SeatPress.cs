using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A press with a trigger, the A button or the mouse on something of ours, also at the ship's wheel. There a hand that
/// takes the wheel pulls its trigger as well, so such a press waits a moment and is dropped when the hand did.
/// </summary>
internal sealed class SeatPress
{
    private const int NoTrigger = 2;
    private const float GripFollows = 0.2f; // Seconds from the trigger to the grip, when a hand closes around the wheel.

    private int _lateHand = -1;
    private float _lateAt;

    /// <summary>Ask every frame while something is pointed at.</summary>
    /// <param name="hasRig">There are real hands, with a laser out of the right one.</param>
    public bool Comes(bool hasRig, float now)
    {
        int hand = PressedWith(hasRig);
        if (hand is 0 or 1 && HelmWheel.Trigger(left: hand == 0) == TriggerUse.Wait)
        {
            _lateHand = hand;
            _lateAt = now + GripFollows;
            return false;
        }
        if (hand == NoTrigger || (hand >= 0 && HelmWheel.Trigger(left: hand == 0) == TriggerUse.Press))
        {
            return true;
        }
        if (_lateHand < 0 || now < _lateAt)
        {
            return false;
        }
        bool tookWheel = HelmWheel.IsHolding(left: _lateHand == 0);
        _lateHand = -1;
        return !tookWheel;
    }

    /// <summary>Nothing is pointed at any more.</summary>
    public void Lost() => _lateHand = -1;

    /// <summary>The hand whose trigger went down now, NoTrigger for a mouse or the A button, or -1.</summary>
    private static int PressedWith(bool hasRig)
    {
        if (GameInput.GetButtonDown(GameInput.Button.LeftHand))
        {
            return !hasRig || !HelmInput.LeftTriggerDown() ? NoTrigger : HandDesk.Busy(0) ? -1 : 0;
        }
        bool empty = Inventory.main && Inventory.main.GetHeld() == null && !HandDesk.Busy(1);
        return hasRig && empty && HelmInput.RightTriggerDown() ? 1 : -1;
    }
}
