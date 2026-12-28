using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The parts of the VR controllers that the game's own button checks can't tell apart, from SteamVR by reflection.
///
/// SubmersedVR gives the left trigger and A the same name, "LeftHand", and answers for both hands at once. SteamVR
/// also knows which hand it was. The right stick isn't one of the game's buttons at all.
///
/// What is read here is the bare button. Whether a press means anything to the game is settled by ButtonReferee.
/// </summary>
internal static class HelmInput
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

    /// <summary>One button of one hand. It says "no" to everything until SteamVR knows its buttons.</summary>
    internal sealed class Reading
    {
        private readonly string _action, _hand;
        private Func<bool> _held, _down, _up;

        /// <param name="action">SubmersedVR's name for what it does.</param>
        /// <param name="hand">Which hand's, or null for any.</param>
        public Reading(string action, string hand = null)
        {
            _action = action;
            _hand = hand;
        }

        /// <summary>Whether there is such a button on these controllers.</summary>
        public bool Exists => Ready() && _held != null;

        public bool Held() => Exists && _held();

        /// <summary>It went down since the last picture.</summary>
        public bool Down() => Exists && _down();

        public bool Up() => Exists && _up();

        internal void LookUp()
        {
            object button = _getButton.Invoke(null, new object[] { _action, false });
            if (button != null && _hand != null)
            {
                PropertyInfo perHand = PerHand(button.GetType());
                button = perHand.GetValue(button, new[] { Enum.Parse(perHand.GetIndexParameters()[0].ParameterType, _hand) });
            }
            _held = Read<bool>(button, "state");
            _down = Read<bool>(button, "stateDown");
            _up = Read<bool>(button, "stateUp");
        }
    }

    public static readonly Reading LeftTrigger = new("LeftHand", "LeftHand"), RightTrigger = new("RightHand"),
        A = new("LeftHand", "RightHand"), B = new("Exit"), Y = new("PDA");

    private static readonly Reading Stick = new("OpenQuickSlotWheel");

    private static bool _resolved, _lookedUp;
    private static MethodInfo _getButton, _getStick;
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
            && PerHand(button.ReturnType).PropertyType.GetProperty("stateUp")?.PropertyType == typeof(bool)
            && button.ReturnType.GetProperty("state")?.PropertyType == typeof(bool)
            && button.ReturnType.GetProperty("stateDown")?.PropertyType == typeof(bool)
            && button.ReturnType.GetProperty("stateUp")?.PropertyType == typeof(bool)
            && stick?.ReturnType.GetProperty("axis")?.PropertyType == typeof(Vector2))
        {
            _getButton = button;
            _getStick = stick;
            return true;
        }
        Plugin.Log.LogWarning("SteamVR's buttons weren't found the way HundoBuddy expects. The grips stay \"up\" and \"down\", and at the "
                              + "Cyclops's helm the left trigger doesn't change cameras and the right stick doesn't recentre or move the seat.");
        return false;
    }

    /// <summary>The left trigger went down this frame. Always false when it can't be told apart from A.</summary>
    public static bool LeftTriggerDown() => LeftTrigger.Down();

    /// <summary>The left trigger is pulled. Always false when it can't be told apart from A.</summary>
    public static bool LeftTriggerHeld() => LeftTrigger.Held();

    /// <summary>
    /// The right trigger went down this frame. The game's own check also knows when SubmersedVR ignores the controllers,
    /// but builds a text each time, so SteamVR is asked first. Near something that can be taken hold of, a press comes a
    /// moment after SteamVR's.
    /// </summary>
    public static bool RightTriggerDown() =>
        (!RightTrigger.Exists || RightTrigger.Down() || ButtonReferee.RightTriggerComesLate) && GameInput.GetButtonDown(GameInput.Button.RightHand);

    /// <summary>The right trigger is pulled, also while the game isn't told (see FistTrigger).</summary>
    public static bool RightTriggerHeld() => RightTrigger.Held();

    public static bool RightStickPressed() => Stick.Held();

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
        foreach (Reading button in new[] { LeftTrigger, RightTrigger, A, B, Y, Stick })
        {
            button.LookUp();
        }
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
