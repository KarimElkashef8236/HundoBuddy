using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Carries what is drawn in one of your hands to where that hand really is.
///
/// Your hands, and what hangs on them, are drawn late in the frame. Until then they are where the ship or the Seaglide
/// was a frame ago, which can be 15 cm off. How a thing lies in the hand doesn't change, so that is taken from there,
/// and the place from the controller.
/// </summary>
internal readonly struct HeldPlace
{
    private readonly Vector3 _drawn, _real;
    private readonly Quaternion _turn;

    private HeldPlace(Vector3 drawn, Vector3 real, Quaternion turn)
    {
        _drawn = drawn;
        _real = real;
        _turn = turn;
    }

    /// <summary>False while that hand isn't there.</summary>
    public static bool Try(int hand, out HeldPlace place)
    {
        Transform bone = HelmWheelHands.Wrist(hand);
        if (!bone || !HelmWheelHands.TryWrist(hand, out Vector3 real, out Quaternion turn))
        {
            place = default;
            return false;
        }
        place = new HeldPlace(bone.position, real, turn * Quaternion.Inverse(bone.rotation));
        return true;
    }

    public Vector3 Point(Vector3 drawn) => _real + _turn * (drawn - _drawn);

    public Vector3 Way(Vector3 drawn) => _turn * drawn;
}

/// <summary>The directions of a hand, in the axes of its bone.</summary>
internal readonly struct HandAxes
{
    public readonly Vector3 Fingers, Palm; // Where the fingers point, and where the palm faces.

    private HandAxes(Vector3 fingers, Vector3 palm)
    {
        Fingers = fingers;
        Palm = palm;
    }

    public static bool Try(Transform wrist, bool left, out HandAxes axes)
    {
        string side = left ? "hand_L" : "hand_R";
        Transform index = wrist ? wrist.Find(side + "_point_base") : null, little = wrist ? wrist.Find(side + "_pinky_base") : null;
        Transform middle = wrist ? wrist.Find(side + "_midl_base") : null;
        if (!index || !little || !middle)
        {
            axes = default;
            return false;
        }
        Quaternion toBone = Quaternion.Inverse(wrist.rotation);
        return TryFrom(toBone * (middle.position - wrist.position), toBone * (index.position - little.position), left, out axes);
    }

    /// <summary>False for a hand that is shrunk to nothing under a glove: all its fingers are in one place, and point nowhere.</summary>
    /// <param name="toMiddle">From the wrist to the middle finger, in the axes of the bone.</param>
    /// <param name="toIndex">Across the knuckles, from the little finger to the index finger.</param>
    internal static bool TryFrom(Vector3 toMiddle, Vector3 toIndex, bool left, out HandAxes axes)
    {
        Vector3 fingers = toMiddle.normalized;
        axes = new HandAxes(fingers, HandReach.PalmFaces(fingers, toIndex, left));
        return axes.Fingers != Vector3.zero && axes.Palm != Vector3.zero;
    }

    /// <summary>
    /// How to turn this hand so that it does the same as the other one, seen in a mirror. It goes by fingers and palms,
    /// because the bones of the two hands aren't each other's mirror image.
    /// </summary>
    /// <param name="other">The other hand's directions.</param>
    /// <param name="turn">How the other hand is turned, in the axes of the thing it holds.</param>
    /// <param name="mirror">The direction of that thing in which left and right are swapped.</param>
    public Quaternion Mirrored(HandAxes other, Quaternion turn, Vector3 mirror)
    {
        Vector3 fingers = Swap(turn * other.Fingers, mirror), palm = Swap(turn * other.Palm, mirror);
        return Quaternion.LookRotation(fingers, palm) * Quaternion.Inverse(Quaternion.LookRotation(Fingers, Palm));
    }

    internal static Vector3 Swap(Vector3 way, Vector3 mirror) => way - mirror * (2f * Vector3.Dot(way, mirror));
}

/// <summary>
/// Draws your own hands where they belong when that isn't on the controller: the left one on the Seaglide's handle, or
/// closed around a torch, and the right one turned with the Seaglide in it. SubmersedVR puts them on the controllers late
/// in each frame, and this comes right after.
///
/// Whoever wants something says so every frame. When they stop, for whatever reason, the hands go back by themselves.
/// What friends get to see is the hand as it is drawn, see HandSync and FingerCapture, so it also works for friends
/// whose HundoBuddy knows nothing of this.
/// </summary>
internal static class OwnHands
{
    private const float SlideTime = 0.14f; // Seconds from the real hand to the handle, and back.
    private const float FingersRest = 0.6f; // Seconds after which the fingers are surely back to normal.
    private const int LastsFor = 2;         // Frames that a wish holds.

    /// <summary>A hand closed around something: thumb, index, middle, ring and little finger.</summary>
    internal static readonly float[] Closed = { 0.5f, 0.6f, 0.72f, 0.72f, 0.72f };

    /// <summary>What SubmersedVR moves: your left controller, and where it puts the right hand on its controller. Or null.</summary>
    public static Transform LeftController { get; private set; }

    public static Transform RightTarget { get; private set; }

    private static readonly HookGuard Guard = new("drawing your hands around what they hold");
    private static int _closeAt = -100, _hangAt = -100, _turnAt = -100;
    private static Transform _thing;
    private static Vector3 _place;
    private static Quaternion _placed, _rightTurn;
    private static float _share;
    private static RemoteFingers _fingers;
    private static Transform _fingersOf;
    private static float _closedAt = -100f;

    // Where they are drawn. The left one from its own controller, or from the right one if it holds a thing in that hand.
    private static bool _moved, _leftOnRight;
    private static Vector3 _leftAt, _rightAt;
    private static Quaternion _leftTurned, _rightTurned;

    /// <summary>Queues the hook. Only with SubmersedVR. After HelmWheelHands, which has the same one.</summary>
    public static void Register() =>
        Hooks.Add(Hooks.Submersed, "SubmersedVR.VRHands", "LateUpdate", typeof(OwnHands), postfix: nameof(LateUpdate_Postfix), priority: 200);

    /// <summary>The left hand is closed around something. Say it every frame.</summary>
    public static void CloseLeft() => _closeAt = Time.frameCount;

    public static bool LeftIsClosed => Guard.On && Time.frameCount - _closeAt <= LastsFor;

    /// <summary>The left wrist sits on this thing: one in the right hand, or its own controller. Say it every frame.</summary>
    /// <param name="place">In the axes of the thing.</param>
    public static void HangLeft(Transform thing, Vector3 place, Quaternion turn)
    {
        _thing = thing;
        _place = place;
        _placed = turn;
        _hangAt = Time.frameCount;
    }

    /// <summary>The right hand is turned a little further than its controller, around the palm. Say it every frame.</summary>
    /// <param name="turn">In the axes of the wrist.</param>
    public static void TurnRight(Quaternion turn)
    {
        _rightTurn = turn;
        _turnAt = Time.frameCount;
    }

    // Postfix on SubmersedVR.VRHands.LateUpdate(). Only your own body has one; see RemoteArmsGuard.
    public static void LateUpdate_Postfix(Transform ___leftHand, Transform ___rightHand, Transform ___leftElbow, Transform ___rightElbow,
        Transform ___leftTarget, Transform ___rightTarget)
    {
        LeftController = ___leftTarget ? ___leftTarget.parent : null;
        RightTarget = ___rightTarget;
        if (!Guard.On)
        {
            _moved = false;
            return;
        }
        try
        {
            int frame = Time.frameCount;
            bool hangs = frame - _hangAt <= LastsFor && _thing;
            _share = _thing ? Mathf.MoveTowards(_share, hangs ? 1f : 0f, Time.deltaTime / SlideTime) : 0f;
            bool turned = frame - _turnAt <= LastsFor;
            _moved = turned || _share > 0f;
            if (turned)
            {
                Vector3 palm = HelmWheelHands.Palm(1), middle = ___rightHand.position + ___rightHand.rotation * palm;
                Quaternion turn = ___rightHand.rotation * _rightTurn;
                Put(___rightHand, ___rightElbow, middle - turn * palm, turn);
            }
            if (_share > 0f)
            {
                float share = Mathf.SmoothStep(0f, 1f, _share);
                Put(___leftHand, ___leftElbow, Vector3.Lerp(___leftHand.position, _thing.TransformPoint(_place), share),
                    Quaternion.Slerp(___leftHand.rotation, _thing.rotation * _placed, share));
            }
            if (_moved)
            {
                _leftOnRight = _share > 0f && _thing.IsChildOf(___rightHand);
                From(_leftOnRight ? ___rightTarget : ___leftTarget, ___leftHand, out _leftAt, out _leftTurned);
                From(___rightTarget, ___rightHand, out _rightAt, out _rightTurned);
            }
            CurlFingers(___leftHand);
        }
        catch (Exception e)
        {
            _moved = false;
            Guard.Failed(e);
        }
    }

    private static void From(Transform target, Transform hand, out Vector3 at, out Quaternion turned)
    {
        Quaternion toTarget = Quaternion.Inverse(target.rotation);
        at = toTarget * (hand.position - target.position);
        turned = toTarget * hand.rotation;
    }

    // SubmersedVR shrinks the forearm to nothing and hides it in the hand, so it has to come along.
    private static void Put(Transform hand, Transform elbow, Vector3 position, Quaternion rotation)
    {
        hand.SetPositionAndRotation(position, rotation);
        elbow.SetPositionAndRotation(position, rotation);
    }

    private static void CurlFingers(Transform hand)
    {
        bool closed = LeftIsClosed;
        float now = Time.unscaledTime;
        if (closed)
        {
            _closedAt = now;
            if (!ReferenceEquals(_fingersOf, hand))
            {
                _fingersOf = hand;
                _fingers = RemoteFingers.Create(hand, left: true);
            }
        }
        if (_fingers != null && now - _closedAt < FingersRest)
        {
            _fingers.Follow(closed, Closed, Time.deltaTime);
            _fingers.Apply(true);
        }
    }

    /// <summary>Your hands as they are drawn, for friends. Nothing changes while they are on the controllers.</summary>
    public static void AsDrawn(ref Vector3 left, ref Quaternion leftTurn, ref Vector3 right, ref Quaternion rightTurn)
    {
        if (!_moved || !Guard.On)
        {
            return;
        }
        Vector3 from = _leftOnRight ? right : left;
        Quaternion turn = _leftOnRight ? rightTurn : leftTurn;
        left = from + turn * _leftAt;
        leftTurn = turn * _leftTurned;
        right += rightTurn * _rightAt;
        rightTurn *= _rightTurned;
    }

    public static void Reset()
    {
        _closeAt = _hangAt = _turnAt = -100;
        _share = 0f;
        _thing = null;
        _moved = false;
        LeftController = RightTarget = null;
    }
}
