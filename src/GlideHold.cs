using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Turns the Seaglide in your hand nose-up, so that a relaxed wrist points it level.
///
/// SubmersedVR puts the hand on the controller so that the nose lies 47 degrees below where a Quest controller points. To go
/// level you had to bend your wrist back that far, so it always went for the sea floor. Now the drawn hand is turned with the
/// Seaglide, around the palm, and where you see its nose point is where it goes. Your friend sees the hand as it is drawn.
/// </summary>
internal static class GlideHold
{
    // Degrees. With 30, a fist at the end of a level forearm points level, and a controller that points level is 17 above it.
    // Not a constant, so it can be tried out while the game runs.
    private static float _noseUp = 30f;

    private static readonly HookGuard Guard = new("turning the Seaglide in your hand");
    private static Seaglide _withoutStreaks;

    /// <summary>Called every frame with the Seaglide in your own hand, if any.</summary>
    public static void Tick(Seaglide glide)
    {
        if (!Guard.On || !glide)
        {
            return;
        }
        try
        {
            if (!ReferenceEquals(glide, _withoutStreaks))
            {
                _withoutStreaks = glide;
                HideStreaks(glide);
            }
            if (GlidePose.Try(glide, Lift(glide), out GlidePose pose))
            {
                OwnHands.TurnRight(pose.Lift);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>
    /// The game puts a tube of streaks around your head while you are fast, ten metres long. It hangs on the Seaglide, so in
    /// VR it hung on your hand and swung with it.
    /// </summary>
    private static void HideStreaks(Seaglide glide)
    {
        Renderer streaks = glide.screenEffectModel ? glide.screenEffectModel.GetComponent<Renderer>() : null;
        if (streaks)
        {
            streaks.enabled = false; // The game switches the object itself on in every frame.
        }
    }

    /// <summary>Where it really is and points, before it is drawn there. False while the hand isn't there.</summary>
    public static bool Try(Seaglide glide, out GlidePose pose) =>
        GlidePose.Try(glide, Guard.On ? Lift(glide) : Quaternion.identity, out pose);

    /// <summary>In the axes of the wrist, so that it is the same however the hand is turned.</summary>
    private static Quaternion Lift(Seaglide glide)
    {
        Transform wrist = HelmWheelHands.Wrist(1);
        return wrist && glide ? Quaternion.AngleAxis(-_noseUp, Quaternion.Inverse(wrist.rotation) * glide.transform.right) : Quaternion.identity;
    }
}

/// <summary>
/// The Seaglide as your right hand holds it now. What is drawn is a frame behind the controller; see HeldPlace. This is the
/// same, with the hand turned around the palm.
/// </summary>
internal readonly struct GlidePose
{
    private readonly Vector3 _bone, _palm, _toPalm;
    private readonly Quaternion _toBone, _turn;

    /// <summary>How the hand is turned, in the axes of the wrist.</summary>
    public readonly Quaternion Lift;

    private GlidePose(Transform bone, Vector3 wrist, Quaternion turn, Quaternion lift)
    {
        _bone = bone.position;
        _toBone = Quaternion.Inverse(bone.rotation);
        _toPalm = HelmWheelHands.Palm(1);
        _palm = wrist + turn * _toPalm;
        _turn = turn * lift;
        Lift = lift;
    }

    public static bool Try(Seaglide glide, Quaternion lift, out GlidePose pose)
    {
        Transform bone = HelmWheelHands.Wrist(1);
        // While you draw it, it may hang somewhere else.
        if (!glide || !bone || !glide.transform.IsChildOf(bone) || !HelmWheelHands.TryWrist(1, out Vector3 wrist, out Quaternion turn))
        {
            pose = default;
            return false;
        }
        pose = new GlidePose(bone, wrist, turn, lift);
        return true;
    }

    /// <summary>Where a point of it is, from where it was drawn.</summary>
    public Vector3 Point(Vector3 drawn) => _palm + _turn * (_toBone * (drawn - _bone) - _toPalm);

    public Vector3 Way(Vector3 drawn) => _turn * (_toBone * drawn);
}
