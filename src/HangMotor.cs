using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The one place where being carried moves you: after each step of your own swimming, it replaces the speed the game has
/// worked out. Used by HangOn while you hold on, and by ReefbackRide while you stand or lie on a reefback.
///
/// It also says when everything is where it will be drawn, once per frame. That is late in the frame, but before the
/// game poses arms and draws ropes, so friends who hang on to something are put there in time.
/// </summary>
internal static class HangMotor
{
    internal enum Move
    {
        None,
        Held,
        Riding,
        Coasting,
    }

    private static readonly HookGuard Guard = new("being carried along");
    private static GameObject _clock;
    private static bool _touched;

    public static bool On => Guard.On;

    public static void Register() =>
        Hooks.Add(Hooks.Game, "UnderwaterMotor", "UpdateMove", typeof(HangMotor),
            prefix: nameof(Move_Prefix), postfix: nameof(Move_Postfix), priority: HarmonyLib.Priority.Last);

    public static void Tick()
    {
        if (!_clock)
        {
            _clock = new GameObject("HundoBuddyHangClock");
            UnityEngine.Object.DontDestroyOnLoad(_clock);
            _clock.AddComponent<HangClock>();
        }
    }

    /// <summary>Called once per frame by HangClock.</summary>
    internal static void Look()
    {
        if (!Guard.On || Time.deltaTime <= 0f) // While the game is paused, nothing moves.
        {
            return;
        }
        try
        {
            HangOn.Look();
            ReefbackRide.Look();
            HangFriends.Place();
            ShipRope.Place();
            FriendHoldView.Place();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // Prefix on UnderwaterMotor.UpdateMove(), one physics step of your own swimming.
    public static void Move_Prefix(UnderwaterMotor __instance, ref Vector3 ___movementInputDirection, bool ___recentlyCollided,
        out Move __state)
    {
        __state = Move.None;
        if (!Guard.On || FriendHoldMotor.Moves || __instance.rb.isKinematic)
        {
            return;
        }
        if (HangOn.Pulls)
        {
            __state = Move.Held;
            _touched = ___recentlyCollided;
            ___movementInputDirection = Vector3.zero;
        }
        else if (ReefbackRide.Carries)
        {
            __state = Move.Riding;
            __instance.rb.velocity -= ReefbackRide.Added;
        }
        else if (HangOn.Coasting)
        {
            __state = Move.Coasting;
        }
    }

    public static void Move_Postfix(UnderwaterMotor __instance, ref Vector3 __result, Move __state)
    {
        if (__state == Move.None)
        {
            return;
        }
        try
        {
            Rigidbody body = __instance.rb;
            float time = Time.deltaTime;
            Vector3 speed = body.velocity;
            switch (__state)
            {
                case Move.Held:
                    speed = HangOn.Step(body.position, speed, _touched, time);
                    body.drag = 0f; // The game sets this anew in its next step.
                    break;
                case Move.Riding:
                    // The water slows down only what you swim yourself.
                    speed = speed * Mathf.Clamp01(1f - body.drag * time) + ReefbackRide.Add();
                    body.drag = 0f;
                    break;
                case Move.Coasting when HangOn.StepsAside:
                    speed = HangOn.StepAside(body.position, speed, time);
                    body.drag = 0f;
                    break;
                case Move.Coasting:
                    if (HangRules.HasCoasted(body.drag, speed.magnitude))
                    {
                        HangOn.StopCoasting();
                    }
                    if (!GlideTogether.MotorRuns) // Your own Seaglide needs the whole drag of the water.
                    {
                        body.drag = HangRules.CoastDrag(body.drag, speed.magnitude);
                    }
                    float rise = HangRules.Rise(speed.y, HangOn.RoomAbove(body.position));
                    if (rise == speed.y)
                    {
                        return;
                    }
                    speed.y = rise; // Let go on the way up, you would shoot out of the water.
                    break;
            }
            body.velocity = speed;
            __instance.vel = __result = speed;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }
}

/// <summary>Runs before every other script's LateUpdate, when everything has been moved for this frame.</summary>
[DefaultExecutionOrder(-32000)]
internal sealed class HangClock : MonoBehaviour
{
    private void LateUpdate() => HangMotor.Look();
}
