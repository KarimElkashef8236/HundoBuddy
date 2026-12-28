using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Your own hands at the helm: where they really are, and drawing them on the wheel while they hold it.
///
/// SubmersedVR moves the VR rig, and with it the controllers, to your seat once per frame, late in the frame. Until
/// then the controllers are still where the ship was a frame ago, which is up to 7 cm off at full speed and would turn
/// the wheel by itself. So a hand's place is taken inside the rig, and put where the rig is about to go.
///
/// SubmersedVR draws each hand exactly on its controller, after the animations. Right after that, a hand that holds
/// the wheel is put on the rim instead. The wheel you see is turned to where your hands say at the same moment, because
/// the game's own animation mixes turning and tilting and then shows less of both.
/// </summary>
internal static class HelmWheelHands
{
    private const float SlideTime = 0.14f; // Seconds from the real hand to the rim, and back.
    private const float FingersRest = 0.6f; // Seconds after which the fingers are surely back to normal.
    private const float StaysFor = 2f;   // Seconds that a lost hand stays where it was seen last. Whoever asks decides how long that counts.
    private const int MaxFailures = 5;

    private sealed class Hand
    {
        public Transform Bone, Elbow, Target, Rig;
        public Vector3 Palm;             // From the wrist to the middle of the palm, in the hand's own directions.
        public readonly ControllerTracking Tracking = new();
        public RemoteFingers Fingers;

        public Vector3 SeenPlace;        // Where SteamVR saw it last, in the axes of the rig.
        public Quaternion SeenWay;
        public float SeenAt = -100f;

        public bool Holding;
        public Vector3 Position;         // On the wheel, in the axes of the wheel bone.
        public Quaternion Rotation;
        public float Share;              // 0 on the controller, 1 on the wheel.
        public float HeldAt = -100f;
    }

    // A loose fist around the rim, or around a bottle: thumb, index, middle, ring and little finger.
    internal static readonly float[] Grip = { 0.5f, 0.6f, 0.7f, 0.7f, 0.7f };

    private static readonly Hand[] Hands = { new(), new() };
    private static bool _resolved;
    private static Type _rigType;
    private static FieldInfo _rigParent;
    private static Transform _rigGoesTo;
    private static int _failures;

    /// <summary>Queues the hook. Only with SubmersedVR.</summary>
    public static void Register() =>
        Hooks.Add(Hooks.Submersed, "SubmersedVR.VRHands", "LateUpdate", typeof(HelmWheelHands), postfix: nameof(LateUpdate_Postfix));

    /// <summary>Whether this SubmersedVR has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            _rigType = Hooks.FindType(Hooks.Submersed, "SubmersedVR.VRCameraRig");
            _rigParent = _rigType?.GetField("rigParentTarget", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (_rigParent?.FieldType != typeof(Transform))
            {
                _rigParent = null;
                Plugin.Log.LogWarning("This SubmersedVR version doesn't say where its view is attached, so you can't take hold of the Cyclops's wheel. The stick still steers.");
            }
        }
        return _rigParent != null;
    }

    // Postfix on SubmersedVR.VRHands.LateUpdate(). Only your own body has one; see RemoteArmsGuard.
    public static void LateUpdate_Postfix(Transform ___leftHand, Transform ___rightHand, Transform ___leftElbow, Transform ___rightElbow,
        Transform ___leftTarget, Transform ___rightTarget)
    {
        if (_failures > MaxFailures)
        {
            return;
        }
        try
        {
            Learn(0, ___leftHand, ___leftElbow, ___leftTarget);
            Learn(1, ___rightHand, ___rightElbow, ___rightTarget);
            Draw(HelmWheel.WheelBone, Time.deltaTime, Time.unscaledTime);
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("helm-hands", $"Couldn't draw your hands on the Cyclops's wheel; they stay on your controllers if this keeps happening. {e}");
        }
    }

    // Costs nothing but two comparisons, except when there is a new body or a new rig.
    private static void Learn(int index, Transform bone, Transform elbow, Transform target)
    {
        Hand hand = Hands[index];
        if (ReferenceEquals(hand.Bone, bone) && ReferenceEquals(hand.Target, target))
        {
            return;
        }
        hand.Bone = bone;
        hand.Elbow = elbow;
        hand.Target = target;
        hand.Rig = null;
        hand.Holding = false;
        hand.Share = 0f;
        hand.Palm = RemoteVrHands.MiddleOfPalm(bone, index == 0 ? "hand_L_midl_base" : "hand_R_midl_base");
        hand.Fingers = RemoteFingers.Create(bone, left: index == 0);
        // The target hangs on the controller, and the controller on the rig.
        if (Resolve() && target.parent && target.parent.parent && target.parent.parent.GetComponent(_rigType) is Component rig && rig)
        {
            hand.Rig = rig.transform;
            _rigGoesTo = _rigParent.GetValue(rig) as Transform;
        }
    }

    /// <summary>Whether a controller is there to be followed. Ask every frame, because it bridges short dropouts.</summary>
    public static bool IsTracked(int index, float now)
    {
        Transform target = Hands[index].Target;
        return target && target.parent && Hands[index].Tracking.IsTracked(target.parent.gameObject, now);
    }

    /// <summary>Your wrist, in the world, where it will be once the rig has caught up with the ship this frame.</summary>
    public static bool TryWrist(int index, out Vector3 position, out Quaternion rotation)
    {
        Hand hand = Hands[index];
        if (_failures > MaxFailures || !hand.Target || !hand.Rig || !_rigGoesTo)
        {
            position = default;
            rotation = Quaternion.identity;
            return false;
        }
        Quaternion toRig = Quaternion.Inverse(hand.Rig.rotation), way = toRig * hand.Target.rotation;
        Vector3 place = toRig * (hand.Target.position - hand.Rig.position);
        float now = Time.unscaledTime;
        if (!hand.Target.parent || hand.Tracking.Sees(hand.Target.parent.gameObject, now))
        {
            hand.SeenPlace = place;
            hand.SeenWay = way;
            hand.SeenAt = now;
        }
        else if (now - hand.SeenAt < StaysFor)
        {
            place = hand.SeenPlace; // SteamVR puts a controller it has lost at the middle of your room.
            way = hand.SeenWay;
        }
        position = _rigGoesTo.position + _rigGoesTo.rotation * place;
        rotation = _rigGoesTo.rotation * way;
        return true;
    }

    /// <summary>
    /// Your eyes, moved ahead just as <see cref="TryWrist"/> moves the hand. Not measured from the controller: SteamVR may
    /// have lost that one, and then the way from it to your eyes is made up.
    /// </summary>
    internal static bool TryEyes(int index, Transform eyes, out Vector3 position)
    {
        Transform rig = Hands[index].Rig;
        if (!rig || !_rigGoesTo)
        {
            position = eyes.position;
            return false;
        }
        position = _rigGoesTo.position + _rigGoesTo.rotation * (Quaternion.Inverse(rig.rotation) * (eyes.position - rig.position));
        return true;
    }

    /// <summary>From the wrist to the middle of the palm, in the hand's own directions.</summary>
    public static Vector3 Palm(int index) => Hands[index].Palm;

    /// <summary>The bone your hand is drawn with, or null.</summary>
    public static Transform Wrist(int index) => Hands[index].Bone;

    /// <summary>The bone it hung on before SubmersedVR took it, or null.</summary>
    internal static Transform Elbow(int index) => Hands[index].Elbow;

    /// <summary>The room you play in: it goes where you walk and turns with the stick, but not with your head. Or null.</summary>
    public static Transform Room => _rigGoesTo;

    /// <summary>From now on this hand is drawn on the wheel, at a place in the axes of the wheel bone.</summary>
    public static void PutOnWheel(int index, Vector3 position, Quaternion rotation)
    {
        Hand hand = Hands[index];
        hand.Position = position;
        hand.Rotation = rotation;
        hand.Holding = true;
    }

    public static void TakeOffWheel(int index) => Hands[index].Holding = false;

    /// <summary>Where on the wheel this hand is drawn. False when it isn't.</summary>
    public static bool OnWheel(int index, out Vector3 position, out Quaternion rotation)
    {
        position = Hands[index].Position;
        rotation = Hands[index].Rotation;
        return Hands[index].Holding;
    }

    private static void Draw(Transform wheel, float deltaTime, float now)
    {
        if (wheel && (Hands[0].Holding || Hands[1].Holding))
        {
            HelmWheel.TurnDrawnWheel();
        }
        for (int i = 0; i < Hands.Length; i++)
        {
            Hand hand = Hands[i];
            if (!wheel)
            {
                hand.Holding = false;
                hand.Share = 0f;
            }
            hand.Share = Mathf.MoveTowards(hand.Share, hand.Holding ? 1f : 0f, deltaTime / SlideTime);
            if (hand.Share > 0f)
            {
                Place(hand, i, wheel);
            }
            bool isClosed = hand.Holding || InHand.Carries(i);
            if (isClosed)
            {
                hand.HeldAt = now;
            }
            if (hand.Fingers != null && now - hand.HeldAt < FingersRest)
            {
                hand.Fingers.Follow(isClosed, Grip, deltaTime);
                hand.Fingers.Apply(true);
            }
        }
    }

    private static void Place(Hand hand, int index, Transform wheel)
    {
        Vector3 position = wheel.position + wheel.rotation * hand.Position;
        Quaternion rotation = wheel.rotation * hand.Rotation;
        if (hand.Share < 1f && TryWrist(index, out Vector3 real, out Quaternion realWay))
        {
            float share = Mathf.SmoothStep(0f, 1f, hand.Share);
            position = Vector3.Lerp(real, position, share);
            rotation = Quaternion.Slerp(realWay, rotation, share);
        }
        hand.Bone.SetPositionAndRotation(position, rotation);
        // SubmersedVR shrinks the forearm to nothing and hides it in the hand, so it has to come along.
        hand.Elbow.SetPositionAndRotation(position, rotation);
    }

    /// <summary>Both hands are back on the controllers, at once.</summary>
    public static void Reset()
    {
        foreach (Hand hand in Hands)
        {
            hand.Holding = false;
        }
    }
}
