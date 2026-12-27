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
    private float _lateAt, _rigAt;
    private bool _hasRig;

    /// <summary>
    /// Whether a press can be meant for something of ours that hangs beside whoever steers this ship. At the wheel the game
    /// looks for nothing you could use, so such a thing has to find the laser or the crosshair itself. On foot the game does
    /// all this.
    /// </summary>
    /// <param name="hasRig">There are real hands, with a laser out of the right one.</param>
    public static bool MayPoint(SubRoot ship, bool hasRig)
    {
        Player player = Player.main;
        if (!ReferenceEquals(HelmControls.Steering(), ship) || player.IsFreeToInteract() || !player.liveMixin.IsAlive())
        {
            return false;
        }
        // The laser comes out of the right hand, also when that hand is steering and points wherever the wheel takes it.
        bool steers = hasRig && HelmWheel.IsHolding(left: false);
        return !steers && HelmControls.HandsFree() && !HelmControls.Typing() && !HelmSeat.Shifting && !HelmCameras.Open
               && !CameraStand.Open && !HelmButtons.OnButton && !SeaMapPointing.OnButton && !FriendScreen.TakesPress
               && !player.GetPDA().isInUse;
    }

    /// <summary>Whether there are real hands with a laser. Asks again every second.</summary>
    public bool HasRig(float now)
    {
        if (now >= _rigAt)
        {
            _rigAt = now + 1f;
            _hasRig = Hooks.SubmersedVr && HandSync.LocalHands(out _, out _) && PointerInput.Resolve();
        }
        return _hasRig;
    }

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
