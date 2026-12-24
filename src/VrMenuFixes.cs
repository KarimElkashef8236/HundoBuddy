using System;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Small problems with Nitrox's menus and windows in VR. Each one was made for a monitor, a mouse and a keyboard.
/// Registers the hooks for VrChat too. All of this is only used together with SubmersedVR.
/// </summary>
internal static class VrMenuFixes
{
    private static PropertyInfo _oneButton;

    public static void Register()
    {
        // Chat in the headset. See VrChat.
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.ChatUI.PlayerChatManager", "AddMessage", typeof(VrChat), postfix: nameof(VrChat.AddMessage_Postfix));
        Hooks.Add(Hooks.Submersed, "SubmersedVR.VRCameraRig", "SetupPDA", typeof(VrChat), postfix: nameof(VrChat.SetupPda_Postfix));
        Hooks.Add(Hooks.Submersed, "SubmersedVR.VirtualKeyboard", "OpenKeyboardWithText", typeof(VrChat), prefix: nameof(VrChat.KeyboardOpens_Prefix));
        Hooks.Add(Hooks.Submersed, "SubmersedVR.VirtualKeyboard", "OnKeyboardClosed", typeof(VrChat), prefix: nameof(VrChat.KeyboardCloses_Prefix));

        Hooks.Add(Hooks.Client, "NitroxClient.MonoBehaviours.Gui.Chat.PlayerChat", "SetupChatComponents", typeof(VrMenuFixes), postfix: nameof(SetupChat_Postfix));
        Hooks.Add(Hooks.Submersed, "SubmersedVR.VirtualKeyboard", "OpenKeyboardOnTextField", typeof(VrMenuFixes), prefix: nameof(OpenKeyboard_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.MonoBehaviours.Gui.MainMenu.ServerJoin.MainMenuJoinServerPanel", "FocusNameInputField", typeof(VrMenuFixes), prefix: nameof(FocusName_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.MonoBehaviours.Gui.Modals.Modal", "UpdateModal", typeof(VrMenuFixes), postfix: nameof(UpdateModal_Postfix));
    }

    /// <summary>
    /// Nitrox hides its chat window by making it see-through, but it still catches the laser. A tool pointed that way
    /// then misses a trigger pull, and on the text field you can't move either. In VR the window is out of view
    /// anyway, so the laser now goes through it. Typing with a real keyboard doesn't need this and still works.
    /// </summary>
    public static void SetupChat_Postfix(Component __instance)
    {
        try
        {
            if (XRSettings.enabled && __instance.TryGetComponent(out CanvasGroup window))
            {
                window.blocksRaycasts = false;
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("chat-laser", $"Couldn't stop the hidden chat window from catching the laser: {e}");
        }
    }

    /// <summary>
    /// Nitrox activates the player name field while it is still building the hidden join screen. The game ignores
    /// that, but SubmersedVR opened the keyboard for it, right on the main menu. In the game this never steps in.
    /// </summary>
    public static bool OpenKeyboard_Prefix(TMP_InputField inputField)
    {
        try
        {
            return Player.main || !inputField || inputField.IsActive();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("menu-keyboard", $"Couldn't check whether the VR keyboard should open: {e}");
            return true;
        }
    }

    /// <summary>
    /// The join screen selects the player name, which opens the keyboard over the Join button. That only helps when
    /// there is no usable name yet. Clicking the name still opens the keyboard.
    /// </summary>
    public static bool FocusName_Prefix(TMP_InputField ___playerNameInputField)
    {
        try
        {
            return !XRSettings.enabled || !___playerNameInputField || !IsPlayerName(___playerNameInputField.text);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("join-keyboard", $"Couldn't check the player name on the join screen: {e}");
            return true;
        }
    }

    /// <summary>Nitrox's own rule: 3 to 25 letters, digits, dots, dashes or underscores.</summary>
    internal static bool IsPlayerName(string name)
    {
        if (name == null || name.Length < 3 || name.Length > 25)
        {
            return false;
        }
        foreach (char c in name)
        {
            if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-'))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Nitrox centers the only button of a message (lost connection, kicked, server stopped) with world positions.
    /// That works for a menu that faces straight ahead, as on a monitor. In VR the menu faces where you looked when
    /// it last opened, so the button ended up beside the panel or in front of it, and the game is frozen until it is
    /// pressed. Placed within its own panel, it is right whichever way that faces.
    /// </summary>
    public static void UpdateModal_Postfix(object __instance, GameObject ___modalSubWindow)
    {
        try
        {
            _oneButton ??= __instance.GetType().GetProperty("HideNoButton");
            if (!XRSettings.enabled || _oneButton == null || !(bool)_oneButton.GetValue(__instance)
                || !(___modalSubWindow.transform is RectTransform panel) || !(panel.Find("ButtonYes") is RectTransform button))
            {
                return;
            }
            // The panel is as high as the message's Height, and Nitrox puts buttons at 50 - Height.
            button.anchoredPosition3D = new Vector3(0f, 50f - panel.sizeDelta.y, 0f);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("message-button", $"Couldn't center a message's button: {e}");
        }
    }
}
