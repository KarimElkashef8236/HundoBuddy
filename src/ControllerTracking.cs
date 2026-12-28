using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Whether SteamVR can see one of your VR controllers right now.
///
/// SubmersedVR's hand objects exist whether or not anything moves them. With a controller switched off, or the game
/// running on the monitor, they simply stay where they were or sit at your feet, and that used to be sent as if it
/// were your hand: friends saw an arm stuck in the air or stretched down. Such a hand is now left out, so on their
/// side the arm goes back to its normal animation.
///
/// SteamVR's own component on each controller object knows, so this asks that component.
/// </summary>
internal sealed class ControllerTracking
{
    /// <summary>Seconds a hand still counts after the last good reading, so a short dropout doesn't drop the arm.</summary>
    internal const float HoldFor = 0.3f;
    private const float RetryAfterError = 5f;

    private static bool _resolved, _reported;
    private static Type _poseType;
    private static MethodInfo _isActive, _isValid;

    private GameObject _controller;
    private Func<bool> _active, _valid;
    private float _lastGood = -100f, _retryAt;

    /// <summary>Whether this SteamVR plugin has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (_resolved)
        {
            return _poseType != null;
        }
        _resolved = true;
        Type pose = Hooks.FindType("SteamVR", "Valve.VR.SteamVR_Behaviour_Pose");
        PropertyInfo active = pose?.GetProperty("isActive"), valid = pose?.GetProperty("isValid");
        if (active?.PropertyType == typeof(bool) && valid?.PropertyType == typeof(bool))
        {
            _isActive = active.GetGetMethod();
            _isValid = valid.GetGetMethod();
            _poseType = pose;
            return true;
        }
        Plugin.Log.LogWarning("Couldn't find how SteamVR says a controller is tracked, so your hands are shared even when it isn't.");
        return false;
    }

    /// <param name="controller">The object SteamVR moves with the controller. Another one after a new rig is made.</param>
    public bool IsTracked(GameObject controller, float now)
    {
        if (!Resolve())
        {
            return true; // Can't tell, so do what older versions did.
        }
        if (!ReferenceEquals(controller, _controller))
        {
            // Bound once per controller object, so asking every time costs nothing.
            Component pose = controller ? controller.GetComponent(_poseType) : null;
            _active = pose ? (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), pose, _isActive) : null;
            _valid = pose ? (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), pose, _isValid) : null;
            _controller = controller;
            _lastGood = -100f;
            _retryAt = 0f;
        }
        return Counts(Read(now), now, ref _lastGood);
    }

    /// <summary>Whether SteamVR sees it in this very frame. Without that, what it says about the place is made up.</summary>
    public bool Sees(GameObject controller, float now) => !Resolve() || (IsTracked(controller, now) && _lastGood >= now);

    private bool Read(float now)
    {
        if (_active == null || now < _retryAt)
        {
            return false;
        }
        try
        {
            return _active() && _valid();
        }
        catch (Exception e)
        {
            // SteamVR has no such controller set up. The component moves the hand with the same data, so it can't be
            // moving it either.
            _retryAt = now + RetryAfterError;
            if (!_reported)
            {
                _reported = true;
                Plugin.Verbose($"SteamVR can't say whether a controller is tracked, so that hand isn't shared for now: {e.GetType().Name}");
            }
            return false;
        }
    }

    /// <summary>True for a good reading, and for a short while after the last one.</summary>
    internal static bool Counts(bool good, float now, ref float lastGood)
    {
        if (good)
        {
            lastGood = now;
        }
        return good || (now >= lastGood && now - lastGood < HoldFor);
    }
}

/// <summary>
/// Where a hand was when SteamVR last saw it. For the moment in which a lost controller still counts, friends see it stay
/// there. What SteamVR says about its place by then is made up.
/// </summary>
internal sealed class LastSeen
{
    private Vector3 _place;
    private Quaternion _turn;
    private bool _has;

    public void Bridge(bool sees, ref Vector3 place, ref Quaternion turn)
    {
        if (sees)
        {
            (_place, _turn, _has) = (place, turn, true);
        }
        else if (_has)
        {
            (place, turn) = (_place, _turn);
        }
    }
}
