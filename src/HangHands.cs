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
        public Transform On;          // One of our handles, when it holds that and not the bare hull. BarHands draws it then.
        public HandBar Bar;           // Of that handle, in its axes.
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
        hand.On = null;
    }

    /// <summary>From now on this hand is closed around a handle of the thing.</summary>
    /// <param name="bar">Where on the handle, in its axes.</param>
    public static void PutOn(int index, HangThing thing, Transform handle, in HandBar bar, HandPlace at)
    {
        Put(index, thing, thing.FromWorld(MiddleOf(handle, bar)), at); // For friends, should the handle disappear.
        Hands[index].Holding = false;
        Hands[index].On = handle;
        Hands[index].Bar = bar;
        Keep(index);
    }

    /// <summary>The handle that this hand has, or null.</summary>
    public static Transform HandleOf(int index) => Hands[index].On;

    /// <summary>How far along a rail this hand has it.</summary>
    public static float AlongOf(int index) => Hands[index].Bar.Middle.x;

    private static Vector3 MiddleOf(Transform handle, in HandBar bar) => handle.position + handle.rotation * bar.Middle;

    /// <summary>Called every frame while the hand holds on.</summary>
    public static void Keep(int index)
    {
        Hand hand = Hands[index];
        LookAfter(hand);
        if (hand.On && HelmWheelHands.TryWrist(index, out Vector3 real, out _)
            && (real - MiddleOf(hand.On, hand.Bar)).sqrMagnitude < _tooFar * _tooFar)
        {
            BarHands.Hold(index, hand.On, hand.Bar);
        }
    }

    /// <summary>
    /// The handle in this hand was taken away, by its setting for example. You still hang on, so the hand is drawn where it
    /// was from now on. Otherwise it would drop back to your real one, while your friends still see it up there.
    /// </summary>
    private static void LookAfter(Hand hand)
    {
        if (hand.On is not null && !hand.On)
        {
            hand.On = null;
            hand.Holding = hand.Thing != null;
        }
    }

    /// <summary>Where the wrist of the hand is drawn, in the axes of the thing.</summary>
    public static Vector3 WristOf(int index)
    {
        Hand hand = Hands[index];
        if (!hand.On || hand.Thing == null || !HelmWheelHands.TryWrist(index, out Vector3 real, out Quaternion turn))
        {
            return hand.Wrist;
        }
        // The shell of a suit moves under its rider, and the handle with it.
        Quaternion back = Quaternion.Inverse(hand.On.rotation);
        hand.Bar.Fit(index == 0, back * (real - hand.On.position), back * turn, out Vector3 wrist, out _);
        return hand.Wrist = hand.Thing.FromWorld(hand.On.position + hand.On.rotation * wrist);
    }

    public static void TakeOff(int index)
    {
        Hands[index].Holding = false;
        Hands[index].On = null;
    }

    public static void Reset()
    {
        foreach (Hand hand in Hands)
        {
            hand.Holding = false;
            hand.Share = 0f;
            hand.Thing = null;
            hand.On = null;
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
        LookAfter(hand);
        if (!hand.Holding && hand.Share <= 0f && Time.unscaledTime - hand.HeldAt > FingersRest)
        {
            hand.Thing = hand.On ? hand.Thing : null;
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
