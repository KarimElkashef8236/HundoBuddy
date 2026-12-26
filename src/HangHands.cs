using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Your own hand on what you hang on to.
///
/// Your real hand has nothing to hold it, so it sways, and on a Prawn Suit it is somewhere else as soon as the suit turns.
/// So while you hold on, the hand you see lies on the spot it took hold of. When your real hand is too far from there, you
/// see that one instead, because a hand far from your own would be stranger than one that holds nothing.
/// </summary>
internal static class HangHands
{
    private const float SlideTime = 0.14f, FingersRest = 0.6f;

    // Not constants, so they can be tried out while the game runs.
    private static float _tooFar = 0.95f;

    private sealed class Hand
    {
        public Transform Bone, Elbow;
        public RemoteFingers Fingers;
        public HangThing Thing;
        public bool Holding;
        public Vector3 Wrist;         // In the axes of the thing.
        public Quaternion Turn;
        public float Share, HeldAt = -100f;
    }

    private static readonly float[] Grip = { 0.5f, 0.6f, 0.7f, 0.7f, 0.7f }; // As on the wheel, see HelmWheelHands.
    private static readonly HookGuard Guard = new("drawing your hand on what you hold");
    private static readonly Hand[] Hands = { new(), new() };

    /// <summary>Queues the hook. Only with SubmersedVR.</summary>
    public static void Register() =>
        Hooks.Add(Hooks.Submersed, "SubmersedVR.VRHands", "LateUpdate", typeof(HangHands), postfix: nameof(LateUpdate_Postfix));

    /// <summary>From now on this hand is drawn on the thing.</summary>
    /// <param name="palm">Where its palm lies, in the axes of the thing.</param>
    public static void Put(int index, HangThing thing, Vector3 palm, HandPlace at)
    {
        Hand hand = Hands[index];
        hand.Thing = thing;
        hand.Turn = Quaternion.Inverse(thing.Rotation) * at.Turn;
        hand.Wrist = palm + Quaternion.Inverse(thing.Rotation) * (at.Wrist - at.Palm);
        hand.Holding = true;
    }

    /// <summary>Where the wrist of the hand is drawn, in the axes of the thing.</summary>
    public static Vector3 WristOf(int index) => Hands[index].Wrist;

    public static void TakeOff(int index) => Hands[index].Holding = false;

    public static void Reset()
    {
        foreach (Hand hand in Hands)
        {
            hand.Holding = false;
            hand.Share = 0f;
            hand.Thing = null;
        }
    }

    // Postfix on SubmersedVR.VRHands.LateUpdate(), which has just put both hands on their controllers.
    public static void LateUpdate_Postfix(Transform ___leftHand, Transform ___rightHand, Transform ___leftElbow, Transform ___rightElbow)
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            Draw(0, ___leftHand, ___leftElbow);
            Draw(1, ___rightHand, ___rightElbow);
        }
        catch (System.Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void Draw(int index, Transform bone, Transform elbow)
    {
        Hand hand = Hands[index];
        if (!hand.Holding && hand.Share <= 0f && Time.unscaledTime - hand.HeldAt > FingersRest)
        {
            hand.Thing = null;
            return;
        }
        if (!ReferenceEquals(hand.Bone, bone))
        {
            hand.Bone = bone;
            hand.Elbow = elbow;
            hand.Fingers = RemoteFingers.Create(bone, left: index == 0);
        }
        bool there = hand.Thing != null && hand.Thing.IsThere;
        Vector3 place = there ? hand.Thing.ToWorld(hand.Wrist) : bone.position;
        bool shown = hand.Holding && there && (place - bone.position).sqrMagnitude < _tooFar * _tooFar;
        hand.Share = there ? Mathf.MoveTowards(hand.Share, shown ? 1f : 0f, Time.deltaTime / SlideTime) : 0f;
        if (hand.Share > 0f)
        {
            float share = Mathf.SmoothStep(0f, 1f, hand.Share);
            Vector3 position = Vector3.Lerp(bone.position, place, share);
            Quaternion rotation = Quaternion.Slerp(bone.rotation, hand.Thing.Rotation * hand.Turn, share);
            bone.SetPositionAndRotation(position, rotation);
            hand.Elbow.SetPositionAndRotation(position, rotation); // Hidden inside the hand, see HelmWheelHands.
        }
        if (hand.Holding)
        {
            hand.HeldAt = Time.unscaledTime;
        }
        if (hand.Fingers != null)
        {
            hand.Fingers.Follow(shown, Grip, Time.deltaTime);
            hand.Fingers.Apply(true);
        }
    }
}
