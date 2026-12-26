using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The parts of the VR controllers that the game's own button checks can't tell apart, from SteamVR by reflection.
///
/// SubmersedVR gives the left trigger and A the same name, "LeftHand", and answers for both hands at once. SteamVR
/// also knows which hand it was. The right stick isn't one of the game's buttons at all.
/// </summary>
internal static class HelmInput
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

    private static bool _resolved, _lookedUp;
    private static MethodInfo _getButton, _getStick;
    private static Func<bool> _leftTrigger, _leftHeld, _rightTrigger, _rightHeld, _stickHeld;
    private static Func<Vector2> _stick;

    /// <summary>Whether this SteamVR plugin has what's needed. Looked up once.</summary>
    /// <param name="input">Valve.VR.SteamVR_Input, or null.</param>
    internal static bool Resolve(Type input)
    {
        if (_resolved)
        {
            return _getButton != null;
        }
        _resolved = true;
        MethodInfo button = input?.GetMethod("GetBooleanAction", Any, null, new[] { typeof(string), typeof(bool) }, null);
        MethodInfo stick = input?.GetMethod("GetVector2Action", Any, null, new[] { typeof(string), typeof(bool) }, null);
        if (PerHand(button?.ReturnType)?.PropertyType.GetProperty("stateDown")?.PropertyType == typeof(bool)
            && PerHand(button.ReturnType).PropertyType.GetProperty("state")?.PropertyType == typeof(bool)
            && button.ReturnType.GetProperty("state")?.PropertyType == typeof(bool)
            && button.ReturnType.GetProperty("stateDown")?.PropertyType == typeof(bool)
            && stick?.ReturnType.GetProperty("axis")?.PropertyType == typeof(Vector2))
        {
            _getButton = button;
            _getStick = stick;
            return true;
        }
        Plugin.Log.LogWarning("SteamVR's buttons weren't found the way HundoBuddy expects, so at the Cyclops's helm the left trigger "
                              + "doesn't change cameras, and the right stick doesn't recentre or move the seat.");
        return false;
    }

    /// <summary>The left trigger went down this frame. Always false when it can't be told apart from A.</summary>
    public static bool LeftTriggerDown() => Ready() && _leftTrigger != null && _leftTrigger();

    /// <summary>The left trigger is pulled. Always false when it can't be told apart from A.</summary>
    public static bool LeftTriggerHeld() => Ready() && _leftHeld != null && _leftHeld();

    /// <summary>
    /// The right trigger went down this frame. The game's own check also knows when SubmersedVR ignores the controllers,
    /// but builds a text each time, so SteamVR is asked first.
    /// </summary>
    public static bool RightTriggerDown() =>
        (!Ready() || _rightTrigger == null || _rightTrigger()) && GameInput.GetButtonDown(GameInput.Button.RightHand);

    /// <summary>The right trigger is pulled, also while the game isn't told (see FistTrigger).</summary>
    public static bool RightTriggerHeld() => Ready() && _rightHeld != null && _rightHeld();

    public static bool RightStickPressed() => Ready() && _stickHeld != null && _stickHeld();

    public static Vector2 RightStick() => Ready() && _stick != null ? _stick() : Vector2.zero;

    /// <summary>Finds the buttons the first time one is needed. By then SteamVR has loaded them.</summary>
    private static bool Ready()
    {
        if (_lookedUp)
        {
            return true;
        }
        if (!Resolve(Hooks.FindType("SteamVR", "Valve.VR.SteamVR_Input")))
        {
            return false;
        }
        _lookedUp = true;
        object leftHand = _getButton.Invoke(null, new object[] { "LeftHand", false });
        if (leftHand != null)
        {
            PropertyInfo perHand = PerHand(leftHand.GetType());
            Type hands = perHand.GetIndexParameters()[0].ParameterType;
            object left = perHand.GetValue(leftHand, new[] { Enum.Parse(hands, "LeftHand") });
            _leftTrigger = Read<bool>(left, "stateDown");
            _leftHeld = Read<bool>(left, "state");
        }
        object rightHand = _getButton.Invoke(null, new object[] { "RightHand", false });
        _rightTrigger = Read<bool>(rightHand, "stateDown");
        _rightHeld = Read<bool>(rightHand, "state");
        _stickHeld = Read<bool>(_getButton.Invoke(null, new object[] { "OpenQuickSlotWheel", false }), "state");
        _stick = Read<Vector2>(_getStick.Invoke(null, new object[] { "Look", false }), "axis");
        return true;
    }

    /// <summary>The indexer that gives a button of one hand.</summary>
    private static PropertyInfo PerHand(Type button)
    {
        foreach (PropertyInfo property in button?.GetProperties() ?? Array.Empty<PropertyInfo>())
        {
            ParameterInfo[] index = property.GetIndexParameters();
            if (index.Length == 1 && index[0].ParameterType.Name == "SteamVR_Input_Sources")
            {
                return property;
            }
        }
        return null;
    }

    /// <summary>Bound once, so asking every frame costs nothing.</summary>
    private static Func<T> Read<T>(object action, string property) =>
        action == null ? null : (Func<T>)Delegate.CreateDelegate(typeof(Func<T>), action, action.GetType().GetProperty(property).GetGetMethod());
}
