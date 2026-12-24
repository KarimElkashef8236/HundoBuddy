using System;
using HarmonyLib;

namespace HundoBuddy;

/// <summary>
/// Sends the names of beacons, lockers, signs, ships and vehicles, typed on SubmersedVR's keyboard, to the other players.
///
/// Nitrox sends a new name when the game's own text dialog or label editor closes. SubmersedVR replaces both:
///   - Beacons: it sets the label straight from the VR keyboard, so Nitrox never hears about it.
///   - Lockers and signs: it closes the editor first and puts the new text in afterwards, so Nitrox sends the
///     name from before the edit.
///   - A Cyclops, or a vehicle at a console: it puts the new name on the screen, but doesn't always tell the ship.
///
/// Both happen inside SubmersedVR's "keyboard closed" handler. So only while that runs, a changed beacon label
/// is sent, and a label whose text changed after Nitrox sent it is sent again. Names arriving from other
/// players, and labels set while the world loads, never pass through that handler, so nothing is echoed back.
/// </summary>
internal static class LabelSync
{
    private static bool _keyboardClosing;
    private static uGUI_SignInput _sign;
    private static string _signTextBefore;
    private static SubNameInput _nameScreen;

    // Around SubmersedVR.VirtualKeyboard.OnKeyboardClosed.
    public static void KeyboardClosed_Prefix()
    {
        _keyboardClosing = true;
        _sign = null;
        _signTextBefore = null;
        _nameScreen = null;
        try
        {
            FPSInputModule input = FPSInputModule.current;
            _sign = input ? input.lastGroup as uGUI_SignInput : null;
            _nameScreen = input ? input.lastGroup as SubNameInput : null;
            if (_sign)
            {
                _signTextBefore = _sign.text;
            }
        }
        catch (Exception e)
        {
            _sign = null;
            Plugin.LogOnce("label-before", $"Couldn't check which label is being edited: {e}");
        }
    }

    public static Exception KeyboardClosed_Finalizer(Exception __exception)
    {
        _keyboardClosing = false;
        try
        {
            if (_sign && _sign.text != _signTextBefore && NitroxBridge.SendSignLabel(_sign))
            {
                Plugin.Verbose("Sent a locker or sign name typed on the VR keyboard.");
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("label-sign", $"Couldn't send a locker or sign name: {e}");
        }
        try
        {
            if (_nameScreen && _nameScreen.inputField && NameTarget(_nameScreen) is { } named && named
                && NameDiffers(_nameScreen.inputField.text, named.GetName()))
            {
                _nameScreen.OnNameChange(_nameScreen.inputField.text); // Nitrox sends it from here.
                Plugin.Verbose("Sent a ship or vehicle name typed on the VR keyboard.");
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("label-ship", $"Couldn't send a ship or vehicle name: {e}");
        }
        _sign = null;
        _signTextBefore = null;
        _nameScreen = null;
        return __exception;
    }

    private static readonly AccessTools.FieldRef<SubNameInput, SubName> NameTarget =
        AccessTools.FieldRefAccess<SubNameInput, SubName>("target");

    /// <summary>Whether a typed name still has to be passed on. An emptied field never renames anything.</summary>
    internal static bool NameDiffers(string typed, string current) => !string.IsNullOrWhiteSpace(typed) && typed != current;

    // Postfix on BeaconLabel.SetLabel.
    public static void BeaconSetLabel_Postfix(BeaconLabel __instance)
    {
        if (!_keyboardClosing)
        {
            return;
        }
        try
        {
            if (NitroxBridge.SendBeaconLabel(__instance))
            {
                Plugin.Verbose("Sent a beacon name typed on the VR keyboard.");
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("label-beacon", $"Couldn't send a beacon name: {e}");
        }
    }
}
