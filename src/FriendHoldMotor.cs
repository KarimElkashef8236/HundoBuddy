using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The one place where a friend moves you in the water: after each step of your own swimming, it replaces the speed the
/// game has worked out. Either their Seaglide pulls you (see GlideTow), or their hand does (see FriendHeld).
///
/// Afterwards you coast. The game would stop you within half a second from the speed of a Seaglide, and in a headset that
/// feels like running into something.
/// </summary>
internal static class FriendHoldMotor
{
    internal enum Move { None, Pulled, Held, Coasting }

    private const float CoastAtMost = 4f; // Seconds.

    private static readonly HookGuard Guard = new("being pulled by a friend");
    private static float _coastUntil;
    private static bool _touched;

    /// <summary>False after too many errors. Then nobody pulls you any more.</summary>
    internal static bool Works => Guard.On;

    /// <summary>Whether a friend moves you right now, so nothing else may.</summary>
    internal static bool Moves => Guard.On && (GlideTow.Pulls || FriendHeld.Pulls);

    public static void Register() => Hooks.Add(Hooks.Game, "UnderwaterMotor", "UpdateMove", typeof(FriendHoldMotor),
        prefix: nameof(Move_Prefix), postfix: nameof(Move_Postfix));

    /// <summary>It is over. From now on only the water slows you down, and gently.</summary>
    internal static void Coast() => _coastUntil = Time.time + CoastAtMost;

    internal static void Reset() => _coastUntil = 0f;

    // Prefix on UnderwaterMotor.UpdateMove(), one physics step of your own swimming.
    public static void Move_Prefix(UnderwaterMotor __instance, ref Vector3 ___movementInputDirection, bool ___recentlyCollided,
        out Move __state)
    {
        if (_coastUntil > 0f && GlideTogether.MotorRuns)
        {
            _coastUntil = 0f; // Your own Seaglide needs the whole drag of the water, or it is faster than the others.
        }
        __state = !Guard.On || __instance.rb.isKinematic ? Move.None : GlideTow.Pulls ? Move.Pulled : FriendHeld.Pulls ? Move.Held
            : Time.time < _coastUntil ? Move.Coasting : Move.None;
        _touched = ___recentlyCollided;
        if (__state is Move.Pulled or Move.Held)
        {
            _coastUntil = 0f;
            ___movementInputDirection = Vector3.zero;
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
            if (__state == Move.Coasting)
            {
                float speed = body.velocity.magnitude;
                if (HangRules.HasCoasted(body.drag, speed))
                {
                    _coastUntil = 0f;
                }
                body.drag = HangRules.CoastDrag(body.drag, speed);
                return;
            }
            Vector3 next = __state == Move.Pulled ? GlideTow.Step(body.position, body.velocity, _touched, Time.deltaTime)
                : FriendHeld.Step(body.position, body.velocity, _touched, Time.deltaTime);
            body.velocity = next;
            body.drag = 0f; // The hand is all that slows you down. The game sets this anew in its next step.
            __instance.vel = __result = next;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }
}
