using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Draws your own hands around what they hold when that is a bar of ours: the speed lever, a grab handle, a knob. The hand
/// slides from the controller onto the bar, closes its fingers around it and stays there while the bar moves.
///
/// Whoever wants it says so every frame. When they stop, for whatever reason, the hand goes back by itself. What friends
/// get to see is the hand as it is drawn, see HandSync and FingerCapture.
/// </summary>
internal static class BarHands
{
    private const float SlideTime = 0.12f;  // Seconds from the real hand to the bar, and back.
    private const float FingersRest = 0.6f; // Seconds after which the fingers are surely back to normal.
    private const int LastsFor = 2;         // Frames that a wish holds.

    private sealed class Hand
    {
        public Transform On, Bone;
        public HandBar Bar;
        public int AskedAt = -100;
        public float Share, HeldAt = -100f;
        public RemoteFingers Fingers;
        public readonly float[] Curls = new float[FingerCurls.PerHand];

        // How it is drawn, from where SubmersedVR puts it.
        public bool IsMoved;
        public Vector3 At;
        public Quaternion Turned;

        public bool IsAsked => Time.frameCount - AskedAt <= LastsFor && On;
    }

    private static readonly HookGuard Guard = new("drawing your hands around handles");
    private static readonly Hand[] Hands = { new(), new() };

    /// <summary>Queues the hook. Only with SubmersedVR. After HelmWheelHands and OwnHands, which have the same one.</summary>
    public static void Register() =>
        Hooks.Add(Hooks.Submersed, "SubmersedVR.VRHands", "LateUpdate", typeof(BarHands), postfix: nameof(LateUpdate_Postfix), priority: 100);

    /// <summary>This hand holds a bar of this thing. Say it every frame.</summary>
    /// <param name="bar">In the axes of the thing.</param>
    /// <param name="index">How far the index finger is closed, when it lies on a trigger instead of around the bar.</param>
    /// <param name="thumb">The same for a thumb that rests on something.</param>
    public static void Hold(int hand, Transform on, in HandBar bar, float index = -1f, float thumb = -1f)
    {
        Hand mine = Hands[hand];
        if (!ReferenceEquals(mine.On, on))
        {
            mine.On = on;
            mine.Share = 0f;
        }
        mine.Bar = bar;
        mine.AskedAt = Time.frameCount;
        bar.Close(mine.Curls);
        mine.Curls[0] = thumb >= 0f ? thumb : mine.Curls[0];
        mine.Curls[1] = index >= 0f ? index : mine.Curls[1];
    }

    // Postfix on SubmersedVR.VRHands.LateUpdate(). Only your own body has one; see RemoteArmsGuard.
    public static void LateUpdate_Postfix(Transform ___leftHand, Transform ___rightHand, Transform ___leftElbow, Transform ___rightElbow,
        Transform ___leftTarget, Transform ___rightTarget)
    {
        if (!Guard.On)
        {
            Hands[0].IsMoved = Hands[1].IsMoved = false;
            return;
        }
        try
        {
            Draw(0, ___leftHand, ___leftElbow, ___leftTarget);
            Draw(1, ___rightHand, ___rightElbow, ___rightTarget);
        }
        catch (Exception e)
        {
            Hands[0].IsMoved = Hands[1].IsMoved = false;
            Guard.Failed(e);
        }
    }

    private static void Draw(int index, Transform bone, Transform elbow, Transform target)
    {
        Hand hand = Hands[index];
        bool isAsked = hand.IsAsked;
        hand.Share = hand.On ? Mathf.MoveTowards(hand.Share, isAsked ? 1f : 0f, Time.deltaTime / SlideTime) : 0f;
        hand.IsMoved = hand.Share > 0f && target && HelmWheelHands.TryWrist(index, out _, out _);
        if (hand.IsMoved)
        {
            HelmWheelHands.TryWrist(index, out Vector3 real, out Quaternion realTurn);
            Quaternion on = hand.On.rotation, back = Quaternion.Inverse(on);
            Vector3 from = hand.On.position;
            hand.Bar.Fit(index == 0, back * (real - from), back * realTurn, out Vector3 wrist, out Quaternion turn);
            float share = Mathf.SmoothStep(0f, 1f, hand.Share);
            Vector3 position = Vector3.Lerp(real, from + on * wrist, share);
            Quaternion rotation = Quaternion.Slerp(realTurn, on * turn, share);
            bone.SetPositionAndRotation(position, rotation);
            elbow.SetPositionAndRotation(position, rotation); // SubmersedVR hides the forearm in the hand.
            Quaternion toReal = Quaternion.Inverse(realTurn);
            hand.At = toReal * (position - real);
            hand.Turned = toReal * rotation;
        }
        Curl(hand, index, bone, isAsked);
    }

    private static void Curl(Hand hand, int index, Transform bone, bool isClosed)
    {
        float now = Time.unscaledTime;
        if (isClosed)
        {
            hand.HeldAt = now;
            if (!ReferenceEquals(hand.Bone, bone))
            {
                hand.Bone = bone;
                hand.Fingers = RemoteFingers.Create(bone, left: index == 0);
            }
        }
        if (hand.Fingers != null && now - hand.HeldAt < FingersRest)
        {
            hand.Fingers.Follow(isClosed, hand.Curls, Time.deltaTime);
            hand.Fingers.Apply(true);
        }
    }

    /// <summary>Your hands as they are drawn, for friends. Nothing changes while they hold no bar.</summary>
    public static void AsDrawn(ref Vector3 left, ref Quaternion leftTurn, ref Vector3 right, ref Quaternion rightTurn)
    {
        if (Guard.On)
        {
            AsDrawn(Hands[0], ref left, ref leftTurn);
            AsDrawn(Hands[1], ref right, ref rightTurn);
        }
    }

    private static void AsDrawn(Hand hand, ref Vector3 place, ref Quaternion turn)
    {
        if (hand.IsMoved)
        {
            place += turn * hand.At;
            turn *= hand.Turned;
        }
    }

    /// <summary>For your friends: fingers around the bar, however far you press.</summary>
    public static void CloseFingers(FingerCurls mine)
    {
        for (int i = 0; i < Hands.Length; i++)
        {
            if (Guard.On && Hands[i].IsAsked)
            {
                Array.Copy(Hands[i].Curls, i == 0 ? mine.Left : mine.Right, FingerCurls.PerHand);
                mine.Flags |= i == 0 ? HandCodec.FlagLeft : HandCodec.FlagRight;
            }
        }
    }

    public static void Reset()
    {
        foreach (Hand hand in Hands)
        {
            hand.On = hand.Bone = null;
            hand.Fingers = null;
            hand.AskedAt = -100;
            hand.Share = 0f;
            hand.IsMoved = false;
        }
    }
}
