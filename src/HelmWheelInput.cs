using System;
using System.Reflection;

namespace HundoBuddy;

/// <summary>
/// Which hand's grip is closed, read from SteamVR.
///
/// The game only knows "up" and "down", not which hand asks for it. SteamVR keeps every button apart for each hand,
/// so this asks there. On most controllers a grip is "up" (right) or "down" (left) and "sprint" as well.
/// </summary>
internal static class HelmWheelInput
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

    private sealed class Hand
    {
        public Func<bool> Up, Down, Sprint;
    }

    private static readonly Hand[] Hands = { new(), new() };
    private static bool _resolved, _found, _lookedUp, _ready;
    private static MethodInfo _getButton, _state;
    private static PropertyInfo _ofHand;

    /// <summary>Whether this SteamVR has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            Type hands = Hooks.FindType("SteamVR", "Valve.VR.SteamVR_Input_Sources");
            _getButton = Hooks.FindType("SteamVR", "Valve.VR.SteamVR_Input")
                ?.GetMethod("GetBooleanAction", Any, null, new[] { typeof(string), typeof(bool) }, null);
            _ofHand = hands == null ? null : _getButton?.ReturnType.GetProperty("Item", new[] { hands });
            PropertyInfo state = _ofHand?.PropertyType.GetProperty("state");
            _state = state?.PropertyType == typeof(bool) ? state.GetGetMethod() : null;
            _found = _state != null;
            if (!_found)
            {
                Plugin.Log.LogWarning("Couldn't find how SteamVR says which grip is closed, so you can't take hold of the Cyclops's wheel. The stick still steers.");
            }
        }
        return _found;
    }

    /// <summary>Whether the grips can be read. The buttons are looked up the first time you sit at a helm.</summary>
    public static bool Ready()
    {
        if (!_lookedUp && Resolve())
        {
            _lookedUp = true;
            for (int hand = 0; hand < 2; hand++)
            {
                object name = Enum.Parse(_ofHand.GetIndexParameters()[0].ParameterType, hand == 0 ? "LeftHand" : "RightHand");
                Hands[hand].Up = Button("MoveUp", name);
                Hands[hand].Down = Button("MoveDown", name);
                Hands[hand].Sprint = Button("Sprint", name);
            }
            _ready = true;
        }
        return _ready;
    }

    // Asking for a hand's button once is also what makes SteamVR keep it up to date.
    private static Func<bool> Button(string action, object hand)
    {
        object button = _getButton.Invoke(null, new object[] { action, false });
        object ofHand = button == null ? null : _ofHand.GetValue(button, new[] { hand });
        return ofHand == null ? Never : (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), ofHand, _state);
    }

    private static bool Never() => false;

    /// <param name="hand">0 left, 1 right. Only when Ready.</param>
    public static bool Up(int hand) => Hands[hand].Up();

    public static bool Down(int hand) => Hands[hand].Down();

    public static bool Closed(int hand) => (hand == 0 ? Down(hand) : Up(hand)) || Hands[hand].Sprint();
}
