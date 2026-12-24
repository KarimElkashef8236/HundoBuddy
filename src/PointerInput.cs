using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Where the right controller points, and whether X is held, from SubmersedVR and SteamVR by reflection.
///
/// X is the game's "reload" button. The game only uses it for the tool in your hand, so it is free when that is empty.
/// SubmersedVR answers the game's own button check by building the button's name as text each time, so SteamVR's button
/// is read directly first, and the game is only asked while it is really down.
/// </summary>
internal static class PointerInput
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

    private static bool _resolved, _buttonLookedUp;
    private static MethodInfo _getButton;
    private static PropertyInfo _state;
    private static Func<Transform> _aim;
    private static Func<bool> _pressed;

    /// <summary>Whether SubmersedVR and SteamVR have what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (_resolved)
        {
            return _aim != null;
        }
        _resolved = true;
        MethodInfo aim = Hooks.FindType(Hooks.Submersed, "SubmersedVR.VRCameraRig")?.GetMethod("GetTargetTansform", Any, null, Type.EmptyTypes, null);
        _getButton = Hooks.FindType("SteamVR", "Valve.VR.SteamVR_Input")?.GetMethod("GetBooleanAction", Any, null, new[] { typeof(string), typeof(bool) }, null);
        _state = _getButton?.ReturnType.GetProperty("state");
        if (aim?.ReturnType == typeof(Transform) && _state?.PropertyType == typeof(bool))
        {
            _aim = (Func<Transform>)Delegate.CreateDelegate(typeof(Func<Transform>), aim);
            return true;
        }
        Plugin.Log.LogWarning("The controller pointer or its X button wasn't found, so you can't place 'look here' markers. You still see your friend's.");
        return false;
    }

    public static bool Held()
    {
        if (!Resolve())
        {
            return false;
        }
        if (!_buttonLookedUp)
        {
            _buttonLookedUp = true;
            object button = _getButton.Invoke(null, new object[] { "Reload", false });
            _pressed = button == null ? null : (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), button, _state.GetGetMethod());
        }
        // The game's own check also knows when SubmersedVR ignores the controllers, as on a loading screen.
        return _pressed != null && _pressed() && GameInput.GetButtonHeld(GameInput.Button.Reload);
    }

    /// <summary>The start and direction of the right controller's pointer. Only while there is a VR rig.</summary>
    public static Transform Aim() => _aim();
}
