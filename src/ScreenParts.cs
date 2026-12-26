using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Finds a part of the game's display. SubmersedVR takes the canvas out of the game's own place and hangs it before your
/// eyes, so in VR a search below uGUI alone finds nothing.
/// </summary>
internal static class ScreenParts
{
    public static T Find<T>() where T : Component
    {
        uGUI screen = uGUI.main;
        if (!screen)
        {
            return null;
        }
        T found = screen.GetComponentInChildren<T>(true);
        if (!found && screen.screenCanvas)
        {
            found = screen.screenCanvas.GetComponentInChildren<T>(true);
        }
        if (!found && screen.hud)
        {
            found = screen.hud.GetComponentInChildren<T>(true); // In a vehicle it hangs somewhere else again.
        }
        return found;
    }
}
