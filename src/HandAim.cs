using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Where each of your hands points, from SubmersedVR by reflection, and which of them the game aims with.
///
/// SubmersedVR has one pointer on each controller, but sends everything the game aims to the right one. It looks that
/// pointer up anew each time, so for as long as the left one is put in its place, the left hand aims.
///
/// SubmersedVR never switched its left pointer on, so that one has no camera. The game's traces need one, to know where
/// they start. It gets a camera of its own here, which never draws anything.
/// </summary>
internal static class HandAim
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    private static readonly ControllerTracking LeftTracking = new(), RightTracking = new();

    private static bool _resolved;
    private static AccessTools.FieldRef<MonoBehaviour> _rig;
    private static AccessTools.FieldRef<MonoBehaviour, MonoBehaviour> _left, _right;
    private static AccessTools.FieldRef<MonoBehaviour, Camera> _camera;

    /// <summary>Whether this SubmersedVR has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (_resolved)
        {
            return _camera != null;
        }
        _resolved = true;
        Type rig = Hooks.FindType(Hooks.Submersed, "SubmersedVR.VRCameraRig");
        FieldInfo instance = rig?.GetField("instance", Any);
        FieldInfo left = rig?.GetField("laserPointerLeft", Any), right = rig?.GetField("laserPointer", Any);
        FieldInfo camera = right?.FieldType.GetField("eventCamera", Any);
        if (instance?.IsStatic == true && instance.FieldType == rig && typeof(MonoBehaviour).IsAssignableFrom(rig)
            && left?.FieldType == right?.FieldType && typeof(MonoBehaviour).IsAssignableFrom(right?.FieldType)
            && camera?.FieldType == typeof(Camera))
        {
            _rig = AccessTools.StaticFieldRefAccess<MonoBehaviour>(instance);
            _left = AccessTools.FieldRefAccess<MonoBehaviour, MonoBehaviour>(left);
            _right = AccessTools.FieldRefAccess<MonoBehaviour, MonoBehaviour>(right);
            _camera = AccessTools.FieldRefAccess<MonoBehaviour, Camera>(camera);
            return true;
        }
        Plugin.Log.LogWarning("This SubmersedVR version doesn't have the pointers HundoBuddy expects, so the Prawn Suit's arms and torpedoes aim as before.");
        return false;
    }

    /// <summary>The pointer of a hand, or null while there is none or SteamVR can't see that controller.</summary>
    public static Transform Pointer(bool left)
    {
        MonoBehaviour rig = Resolve() ? _rig() : null;
        MonoBehaviour pointer = rig ? (left ? _left : _right)(rig) : null;
        if (!pointer || !pointer.transform.parent)
        {
            return null;
        }
        // The pointer hangs on the object that SteamVR moves with the controller.
        ControllerTracking tracking = left ? LeftTracking : RightTracking;
        return tracking.IsTracked(pointer.transform.parent.gameObject, Time.unscaledTime) ? pointer.transform : null;
    }

    /// <summary>The camera the game aims with right now: the right hand's, or the left one's between the two calls below.</summary>
    public static Camera Current()
    {
        MonoBehaviour rig = Resolve() ? _rig() : null;
        MonoBehaviour pointer = rig ? _right(rig) : null;
        return pointer ? _camera(pointer) : null;
    }

    /// <summary>
    /// From now on the game aims with the left hand. Whoever calls this has to give the result back to Restore, whatever
    /// happens in between, or everything you hold in your right hand would aim with the left one.
    /// </summary>
    /// <returns>The right pointer, or null when nothing was changed.</returns>
    public static MonoBehaviour UseLeft()
    {
        MonoBehaviour rig = Resolve() ? _rig() : null;
        if (!rig)
        {
            return null;
        }
        MonoBehaviour left = _left(rig), right = _right(rig);
        if (!left || !right || ReferenceEquals(left, right))
        {
            return null;
        }
        if (!_camera(left))
        {
            var eye = new GameObject("HundoBuddyLeftAim");
            eye.transform.SetParent(left.transform, false);
            Camera camera = eye.AddComponent<Camera>();
            camera.enabled = false;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            _camera(left) = camera;
        }
        _right(rig) = left;
        return right;
    }

    public static void Restore(MonoBehaviour right)
    {
        MonoBehaviour rig = right ? _rig() : null;
        if (rig)
        {
            _right(rig) = right;
        }
    }
}
