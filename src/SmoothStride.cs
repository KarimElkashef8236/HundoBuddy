using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Makes your own walking inside a Cyclops smooth.
///
/// With Nitrox, walking aboard happens in physics steps instead of every frame, and your body is put exactly where the
/// last step ended. A headset shows frames at almost, but never quite, the pace of the steps. So some frames have no
/// step in them and some have two: your view stands still for a frame and then jumps twice as far, 2 to 6 cm at a time.
/// Whenever the game can't keep up with the headset it is nearly every frame. It is the shaking you get from walking in
/// the Cyclops but not in a seabase, where the game itself moves you every frame.
///
/// Your body is now shown on its way through the last step, as far as this frame has got. That costs one physics step
/// of delay, about 0.01 s. Where you really stand, what stops you and what friends are sent stays as it was.
/// </summary>
internal static class SmoothStride
{
    /// <summary>More than this in one step isn't walking.</summary>
    private const float Furthest = 0.5f;
    private const int MaxFailures = 5;

    private static Transform _pawn;
    private static Vector3 _before, _after;
    private static float _steppedAt = -1f;
    private static bool _stepped;
    private static int _failures;

    public static void Register() =>
        Hooks.Add(Hooks.Client, "NitroxClient.MonoBehaviours.Cyclops.CyclopsMotor", "UpdateMove", typeof(SmoothStride),
            prefix: nameof(UpdateMove_Prefix), postfix: nameof(UpdateMove_Postfix));

    // Around CyclopsMotor.UpdateMove(), one physics step of walking. It moves an invisible stand-in, Nitrox's pawn.
    public static void UpdateMove_Prefix()
    {
        _stepped = false;
        if (_pawn)
        {
            _before = _pawn.localPosition;
        }
    }

    public static void UpdateMove_Postfix()
    {
        if (_pawn)
        {
            _after = _pawn.localPosition;
            _steppedAt = Time.fixedTime;
            _stepped = true;
        }
    }

    /// <summary>Called every frame, right after Nitrox put your body where the stand-in is.</summary>
    public static void Show(GameObject body, GameObject pawn)
    {
        if (_failures > MaxFailures || !body || !pawn)
        {
            return;
        }
        try
        {
            if (_pawn != pawn.transform)
            {
                _pawn = pawn.transform; // Just came aboard. The next step is the first to know both ends of.
                _stepped = false;
                return;
            }
            // Not when something other than a step moved it since, such as a ladder, or when no step ran lately.
            if (_stepped && Plugin.SmoothWalking.Value && _pawn.localPosition == _after && Time.fixedTime == _steppedAt)
            {
                body.transform.localPosition = Between(_before, _after, Time.time - _steppedAt, Time.fixedDeltaTime);
            }
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("stride", $"Couldn't smooth your walking in a Cyclops; Nitrox's own is used if this keeps happening. {e}");
        }
    }

    /// <summary>Where to show someone, a time after the step that took them from one place to the other.</summary>
    internal static Vector3 Between(Vector3 before, Vector3 after, float since, float step)
    {
        if (!(step > 0f) || (after - before).sqrMagnitude > Furthest * Furthest)
        {
            return after;
        }
        return Vector3.Lerp(before, after, since / step);
    }
}
