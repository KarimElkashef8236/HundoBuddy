using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine.InputSystem;

namespace HundoBuddy;

/// <summary>
/// Why the game freezes at the warning screen with Nitrox and SubmersedVR together:
///
/// 1. GameInput.AllActions is a static readonly array built from Enum.GetValues(Button).
/// 2. Nitrox appends its chat and Discord buttons to that result with an Enum.GetValues patch.
/// 3. If anything initializes GameInput before Nitrox's patch is live, the array is built
///    without them, and it is never rebuilt. The suspected trigger is SubmersedVR loading early.
/// 4. GameInputSystem.Initialize only creates actions for buttons in that array, but Nitrox's
///    RegisterKeybindsActions then reads actions[button] and throws KeyNotFoundException.
/// 5. GameInput.Initialize assigns its input field after that call, so input stays null, and
///    every GameInput.PrimaryDevice read afterward throws. The menu never gets working input.
///
/// So this creates the missing actions, rather than deleting Nitrox's hotkeys to avoid the crash.
/// </summary>
internal static class InputFixes
{
    private const int FirstNitroxButton = 1000;

    public static bool RegisterKeybinds_Prefix(GameInputSystem __0)
    {
        // Whatever happens here must not escape: an exception is exactly what causes the freeze.
        try
        {
            if (!Plugin.KeepNitroxHotkeys.Value)
            {
                Plugin.Log.LogInfo("Nitrox hotkeys are turned off in the config.");
                return false;
            }
            RegisterKeybinds(__0);
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"Nitrox hotkeys could not be registered, so they won't work this session. The game will still start. {e}");
        }
        return false;
    }

    private static void RegisterKeybinds(GameInputSystem system)
    {
        Type manager = Hooks.FindType("NitroxClient", "NitroxClient.MonoBehaviours.Gui.Input.KeyBindingManager")
                       ?? throw new InvalidOperationException("KeyBindingManager not found");
        var bindings = (IEnumerable)AccessTools.Field(manager, "KeyBindings").GetValue(null);
        int baseId = Convert.ToInt32(AccessTools.Field(manager, "NITROX_BASE_ID")?.GetRawConstantValue() ?? FirstNitroxButton);

        var actions = (Dictionary<GameInput.Button, InputAction>)AccessTools.Field(typeof(GameInputSystem), "actions").GetValue(system);

        int offset = 0;
        foreach (object binding in bindings)
        {
            var button = (GameInput.Button)(baseId + offset++);
            if (!actions.TryGetValue(button, out InputAction action))
            {
                action = CreateMissingAction(system, actions, button, binding);
                Plugin.Log.LogInfo($"Created missing action for Nitrox button {button}.");
            }

            action.started += (Action<InputAction.CallbackContext>)Delegate.CreateDelegate(
                typeof(Action<InputAction.CallbackContext>), binding, "Execute");
        }
    }

    /// <summary>Does for one button what GameInputSystem.Initialize does for the buttons it knows about.</summary>
    private static InputAction CreateMissingAction(GameInputSystem system, Dictionary<GameInput.Button, InputAction> actions, GameInput.Button button, object binding)
    {
        var map = (InputActionMap)AccessTools.Field(typeof(GameInputSystem), "actionMapGameplay").GetValue(system);

        // RegisterKeybindsActions runs just before the action map is enabled, so it is still editable.
        InputAction action = map.AddAction(ActionName(button, binding), InputActionType.Button);
        action.started +=(Action<InputAction.CallbackContext>)Delegate.CreateDelegate(
            typeof(Action<InputAction.CallbackContext>), system,
            AccessTools.Method(typeof(GameInputSystem), "OnActionStarted"));
        actions.Add(button, action);

        AddDefaultBinding(system, action, binding, "DefaultKeyboardKey", "<Keyboard>/", GameInput.Device.Keyboard);
        AddDefaultBinding(system, action, binding, "DefaultControllerKey", "<Gamepad>/", GameInput.Device.Controller);
        return action;
    }

    /// <summary>
    /// Nitrox normally registers a name for its buttons first, but AddAction rejects an empty name,
    /// so this can't assume that happened.
    /// </summary>
    private static string ActionName(GameInput.Button button, object binding)
    {
        string name = button.AsString();
        if (string.IsNullOrEmpty(name))
        {
            name = AccessTools.Property(binding.GetType(), "ButtonLabel")?.GetValue(binding) as string;
        }
        return string.IsNullOrEmpty(name) ? $"Nitrox{(int)button}" : name;
    }

    private static void AddDefaultBinding(GameInputSystem system, InputAction action, object binding, string property, string prefix, GameInput.Device device)
    {
        string key = AccessTools.Property(binding.GetType(), property)?.GetValue(binding) as string;
        if (string.IsNullOrEmpty(key))
        {
            return;
        }

        MethodInfo groupMethod = AccessTools.Method(typeof(GameInputSystem), "GetCompositeGroup");
        var group = (string)groupMethod.Invoke(system, new object[] { device, GameInput.BindingSet.Primary });
        action.AddBinding(prefix + key, null, null, group);
    }

    /// <summary>
    /// Last line of defense. The fix above should keep this from ever firing, but if input
    /// initialization still fails, this stops one error turning into an endless per-frame loop
    /// and logs it once so the real problem is easy to spot.
    /// </summary>
    public static Exception PrimaryDevice_Finalizer(Exception __exception, ref GameInput.Device __result)
    {
        if (__exception is NullReferenceException)
        {
            if (!_warnedPrimaryDevice)
            {
                _warnedPrimaryDevice = true;
                Plugin.Log.LogError("GameInput is not initialized; input initialization failed earlier. Check the log above this line.");
            }
            __result = GameInput.Device.Controller;
            return null;
        }
        return __exception;
    }

    private static bool _warnedPrimaryDevice;

    /// <summary>
    /// SubmersedVR forwards every button name to SteamVR. Nitrox's buttons have no SteamVR action
    /// and fire through the input system instead, so they need to be skipped. So does the right trigger while it is
    /// part of a fist, see FistTrigger. What is ignored counts as not pressed.
    /// </summary>
    public static void ShouldIgnore_Postfix(GameInput.Button action, ref bool __result)
    {
        if ((int)action >= FirstNitroxButton || (action == GameInput.Button.RightHand && ShipHands.HidesRightTrigger))
        {
            __result = true;
        }
    }
}
