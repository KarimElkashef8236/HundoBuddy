using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Your own hands for playing: where a fingertip and a palm are, which way they look, and how closed the fingers are.
///
/// Everything comes from the hands as SubmersedVR draws them, so a game reacts to what you see. They hang from the
/// ship you are in, so their places from the last frame still fit when the ship moves.
/// </summary>
internal static class GameHands
{
    private const float TipBeyondJoint = 0.02f;
    private const float ReadEvery = 0.04f;

    private sealed class Hand
    {
        public Transform Wrist, Middle, Tip;
        public Vector3 PalmFaces, ToThumb; // In the axes of the wrist.
    }

    private static readonly Hand[] Hands = { new(), new() };
    private static readonly FingerCurls Curls = new();
    private static float _nextRead;
    private static bool _read;

    /// <summary>On your feet or on a chair, with no menu, PDA, camera or blueprint in front of you.</summary>
    public static bool MayPlay()
    {
        Player player = Player.main;
        if (!player || !Inventory.main || !MainCamera.camera || WaitScreen.IsWaiting || !player.IsAlive())
        {
            return false;
        }
        Player.Mode mode = player.GetMode();
        return (mode == Player.Mode.Sitting || (mode == Player.Mode.Normal && !player.cinematicModeActive)) && !player.currentMountedVehicle
               && HelmControls.HandsFree() && !HelmCameras.Open && !player.GetPDA().isInUse && !Builder.isPlacing;
    }

    /// <summary>Whether this hand follows a controller and holds nothing. 0 is left. Ask MayPlay first.</summary>
    public static bool IsFree(int index, float now) =>
        Learn(index) && HelmWheelHands.IsTracked(index, now) && (index == 0 || Inventory.main.GetHeld() == null)
        && !HandDesk.Busy(index) && !HelmWheel.IsHolding(index == 0) && !ShipHands.IsHolding(index == 0);

    /// <summary>The bones are looked up again when the game makes you a new body.</summary>
    private static bool Learn(int index)
    {
        Transform wrist = HelmWheelHands.Wrist(index);
        Hand hand = Hands[index];
        if (!wrist)
        {
            return false;
        }
        if (!ReferenceEquals(hand.Wrist, wrist))
        {
            hand.Wrist = wrist;
            string side = index == 0 ? "hand_L" : "hand_R";
            Transform knuckle = wrist.Find(side + "_point_base"), little = wrist.Find(side + "_pinky_base");
            hand.Middle = wrist.Find($"{side}_point_base/{side}_point_mid");
            hand.Tip = hand.Middle ? hand.Middle.Find(index == 0 ? "hand_L_point_tip" : "hand_R_point_tip_rig") : null;
            if (!knuckle || !little || !hand.Tip)
            {
                hand.Tip = null;
                Plugin.LogOnce("game-hands", "Your hands aren't built as expected, so you can't play games with them. The laser still works.");
            }
            else
            {
                Vector3 across = Quaternion.Inverse(wrist.rotation) * (knuckle.position - little.position);
                hand.ToThumb = across.normalized;
                hand.PalmFaces = HandReach.PalmFaces(HelmWheelHands.Palm(index), across, left: index == 0);
            }
        }
        return hand.Tip;
    }

    // ---------- Only after IsFree said yes ----------

    /// <summary>The end of the index finger.</summary>
    public static Vector3 Tip(int index)
    {
        Vector3 joint = Hands[index].Tip.position;
        return joint + (joint - Hands[index].Middle.position).normalized * TipBeyondJoint;
    }

    public static Vector3 Palm(int index) => Hands[index].Wrist.position + Hands[index].Wrist.rotation * HelmWheelHands.Palm(index);

    /// <summary>Which way the palm looks, in the world.</summary>
    public static Vector3 PalmFaces(int index) => Hands[index].Wrist.rotation * Hands[index].PalmFaces;

    /// <summary>From the little finger to the index finger, in the world. In a fist the thumb is on that side.</summary>
    public static Vector3 ToThumb(int index) => Hands[index].Wrist.rotation * Hands[index].ToThumb;

    /// <summary>
    /// How closed each finger is, from thumb to little finger: 0 is straight, 1 is closed. Null when SteamVR doesn't
    /// say. Don't keep it, it changes.
    /// </summary>
    public static float[] Fingers(int index, float now)
    {
        if (now >= _nextRead || _nextRead > now + 1f)
        {
            _nextRead = now + ReadEvery;
            _read = FingerCapture.Read(Curls);
        }
        return !_read || (Curls.Flags & (index == 0 ? HandCodec.FlagLeft : HandCodec.FlagRight)) == 0 ? null
            : index == 0 ? Curls.Left : Curls.Right;
    }

    /// <summary>A flat hand. The index finger and the thumb often rest on their buttons, so they don't matter.</summary>
    internal static bool IsOpen(float[] curls) => curls[2] < 0.35f && curls[3] < 0.35f;
}
