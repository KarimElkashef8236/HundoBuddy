using System;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Both hands on the Seaglide: close the left hand at its left handle, and it goes where both of them point it.
///
/// One wrist trembles, and a stretched-out arm even more. The line between two hands is much steadier. So left and right
/// come from that line, as with handlebars, and up and down from both wrists together. The Seaglide is drawn that way
/// too, with your left hand on its handle.
///
/// It is also a tenth faster. The game's Seaglide has a limit just below what its push would give, so it gets a tenth
/// more of both for as long as both hands hold it. Only your own game moves you, and your friend's shows you where
/// you are. Whoever holds on to you follows at the speed you really have, see GlideTow.
/// </summary>
internal static class GlideTwoHands
{
    // The handle in the Seaglide's own axes.
    private static readonly Vector3 LeftHandle = new(-0.207f, 0f, 0.013f);

    // The left wrist when that hand is around its handle, as in the game's own animation. SubmersedVR hangs the hands on
    // other bones, so the animation doesn't reach them, and the right hand holds the Seaglide by its back.
    private static readonly Vector3 LeftWrist = new(-0.2341f, -0.013f, -0.0366f);
    private static readonly Quaternion LeftTurn = new(-0.4944f, 0.7191f, 0.2673f, 0.4087f);

    private const float BlendTime = 0.4f;  // Seconds until your hands steer, instead of your head.
    private const float PowerTime = 1f;    // Seconds to the extra speed.
    private const float SteadyTime = 0.18f; // Seconds.
    private const float MostTurn = 0.7f;   // How far both hands can turn it from where the right one points: the cosine.

    private static float _reach = 0.11f, _tooFar = 0.45f; // Metres.
    private static float _faster = 0.1f;

    private static readonly HookGuard Guard = new("going faster with both hands on the Seaglide");
    private static ConfigEntry<bool> _on;
    private static bool _holds, _explained;
    private static Seaglide _glide;
    private static float _power;

    // How everything lay when the hand closed.
    private static Vector3 _handle, _rightNose, _leftNose;
    private static float _aslant;
    private static Vector3 _steady;

    private sealed class Handle : Grab
    {
        public override int Rank => HandDesk.Control;

        public override bool Ready(Player player) => _on.Value && CanHold(player) && GlideTogether.Held();

        public override float Distance(int hand, HandPlace at)
        {
            Seaglide glide = GlideTogether.Held();
            return hand == 0 && glide && HeldPlace.Try(1, out HeldPlace held)
                ? HandReach.Within((held.Point(glide.transform.TransformPoint(LeftHandle)) - at.Palm).magnitude, _reach)
                : float.MaxValue;
        }

        public override bool Take(int hand, HandPlace at) => Begin(GlideTogether.Held(), at);

        public override bool Hold(int hand, HandPlace at) => Follow(at);

        public override void LetGo(int hand, bool opened) => End(!opened);
    }

    public static void Bind(ConfigFile config) => _on = config.Bind("Seaglide", "BothHands", true,
        "VR: close your left hand at the Seaglide's left handle to hold it with both hands. It goes where they point it, "
        + "calmer than with one wrist, and a tenth faster.");

    /// <summary>Only with SubmersedVR.</summary>
    public static void Register()
    {
        HandDesk.Add("the Seaglide's left handle", new Handle());
        Hooks.Add(Hooks.Game, "UnderwaterMotor", "UpdateMove", typeof(GlideTwoHands), prefix: nameof(Move_Prefix), finalizer: nameof(Move_Finalizer));
    }

    /// <summary>Whether both hands hold it.</summary>
    public static bool Holds => _holds;

    /// <summary>How much your hands steer, from 0 to 1. It fades in and out, so the way you go never jumps.</summary>
    public static float Share { get; private set; }

    private static bool CanHold(Player player) =>
        player.GetMode() == Player.Mode.Normal && !player.currentMountedVehicle && !(player.GetPDA() && player.GetPDA().isInUse);

    private static bool Begin(Seaglide glide, HandPlace left)
    {
        Transform room = HelmWheelHands.Room;
        if (!glide || !room || !HeldPlace.Try(1, out HeldPlace held) || !HelmWheelHands.TryWrist(1, out Vector3 right, out Quaternion rightTurn))
        {
            return false;
        }
        Transform body = glide.transform;
        Vector3 nose = held.Way(body.forward);
        _rightNose = Quaternion.Inverse(rightTurn) * nose;
        _leftNose = Quaternion.Inverse(left.Turn) * nose;
        _handle = Quaternion.Inverse(rightTurn) * (held.Point(body.TransformPoint(LeftHandle)) - right);
        _aslant = Vector3.Dot(nose, (right + rightTurn * HelmWheelHands.Palm(1) - left.Palm).normalized);
        _steady = Quaternion.Inverse(room.rotation) * nose;
        _glide = glide;
        _holds = true;
        if (!_explained)
        {
            _explained = true;
            GameMessages.Show("Both hands on the Seaglide: it goes where you point it.");
        }
        return true;
    }

    private static bool Follow(HandPlace left)
    {
        Transform room = HelmWheelHands.Room;
        Player player = Player.main;
        if (!_glide || GlideTogether.Held() != _glide || !player || !CanHold(player) || !_on.Value || !room
            || !HelmWheelHands.TryWrist(1, out Vector3 right, out Quaternion rightTurn)
            || (right + rightTurn * _handle - left.Palm).sqrMagnitude > _tooFar * _tooFar)
        {
            End(true);
            return false;
        }
        Vector3 nose = rightTurn * _rightNose;
        Vector3 way = Direction(right + rightTurn * HelmWheelHands.Palm(1) - left.Palm, nose, left.Turn * _leftNose, _aslant);
        // Steadied in the room you play in, so that turning with the stick doesn't lag behind.
        way = Quaternion.Inverse(room.rotation) * way;
        _steady = Vector3.Lerp(_steady, way, 1f - Mathf.Exp(-Time.deltaTime / SteadyTime)).normalized;
        OwnHands.TurnRight(Quaternion.FromToRotation(nose, room.rotation * _steady));
        OwnHands.HangLeft(_glide.transform, LeftWrist, LeftTurn);
        OwnHands.CloseLeft();
        return true;
    }

    /// <summary>Where two hands on a bar point it. The nose stands out from the bar, however the wrists are turned.</summary>
    /// <param name="bar">From the left hand to the right one.</param>
    /// <param name="right">Where the right wrist alone would point it.</param>
    /// <param name="left">And the left one.</param>
    /// <param name="aslant">How much the nose leaned along the bar when the hands closed. Nobody holds them quite even.</param>
    internal static Vector3 Direction(Vector3 bar, Vector3 right, Vector3 left, float aslant)
    {
        Vector3 across = bar.normalized, both = right + left;
        Vector3 ahead = both - across * Vector3.Dot(both, across);
        if (ahead.sqrMagnitude < 0.1f)
        {
            return right; // The wrists point along the bar or away from each other. That says nothing.
        }
        aslant = Mathf.Clamp(aslant, -0.9f, 0.9f);
        Vector3 way = ahead.normalized * Mathf.Sqrt(1f - aslant * aslant) + across * aslant;
        float same = Vector3.Dot(way, right);
        if (same >= MostTurn)
        {
            return way;
        }
        // It stops there. Going back to the right hand's way instead would throw you around by half a right angle.
        Vector3 aside = way - right * same;
        return aside.sqrMagnitude > 1e-4f ? right * MostTurn + aside.normalized * Mathf.Sqrt(1f - MostTurn * MostTurn) : right;
    }

    private static void End(bool byItself)
    {
        _holds = false;
        _glide = null;
        if (byItself) // You didn't open your hand, so it should know.
        {
            Haptics.Buzz(Haptics.Hand.Left, 0.05f, 80f, 0.6f);
        }
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        float time = Time.deltaTime;
        Share = Mathf.MoveTowards(Share, _holds ? 1f : 0f, time / BlendTime);
        _power = Mathf.MoveTowards(_power, _holds ? 1f : 0f, time / PowerTime);
    }

    // Prefix on UnderwaterMotor.UpdateMove(), one physics step of your own swimming.
    public static void Move_Prefix(UnderwaterMotor __instance, out Vector2 __state)
    {
        __state = new Vector2(__instance.waterAcceleration, __instance.forwardMaxSpeed);
        if (_power > 0f && Guard.On && Player.main && Player.main.motorMode == Player.MotorMode.Seaglide)
        {
            float more = 1f + _faster * _power;
            __instance.waterAcceleration = __state.x * more;
            __instance.forwardMaxSpeed = __state.y * more;
        }
    }

    // Finalizer on UnderwaterMotor.UpdateMove(): push and limit are the game's own again, whatever happened.
    public static void Move_Finalizer(UnderwaterMotor __instance, Vector2 __state)
    {
        if (__state.x > 0f)
        {
            __instance.waterAcceleration = __state.x;
            __instance.forwardMaxSpeed = __state.y;
        }
    }

    public static void Reset()
    {
        _holds = _explained = false;
        _glide = null;
        Share = _power = 0f;
    }
}
