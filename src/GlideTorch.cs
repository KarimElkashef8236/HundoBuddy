using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The Seaglide's torch goes on and off only when you press its button.
///
/// The game lights it by itself whenever there is power again, so a new battery came with a lit torch. It also starts
/// every Seaglide with its torch on and switches it off a moment after you first draw it, which clicks. And the right
/// trigger is always the torch, even when you point at something you want to pick up. In VR, SubmersedVR lets you point
/// with that same hand.
/// </summary>
internal static class GlideTorch
{
    private static Seaglide _held;
    private static bool _wasLit, _unpowered, _letThrough;

    public static void Register()
    {
        // OnPoweredChanged(bool) runs when a battery goes in or out, or runs empty.
        Hooks.Add(Hooks.Game, "ToggleLights", "OnPoweredChanged", typeof(GlideTorch), prefix: nameof(PoweredChanged_Prefix));
        // OnDraw(Player) runs when you take it in your hand, the first time before its Start.
        Hooks.Add(Hooks.Game, "Seaglide", "OnDraw", typeof(GlideTorch), prefix: nameof(Draw_Prefix));
        if (Hooks.SubmersedVr)
        {
            // CheckLightToggle() is where the torch reads the trigger. Vehicles use it too.
            Hooks.Add(Hooks.Game, "ToggleLights", "CheckLightToggle", typeof(GlideTorch), prefix: nameof(CheckToggle_Prefix));
        }
    }

    /// <summary>Every frame. Remembers whether the torch was on while there was still power.</summary>
    public static void Tick(Seaglide held)
    {
        if (!ReferenceEquals(_held, held))
        {
            _held = held;
            _wasLit = false;
            _unpowered = held && !held.HasEnergy();
        }
        if (held && !_unpowered)
        {
            _wasLit = held.toggleLights.lightsActive;
        }
    }

    /// <summary>The torch's own reaction to the trigger, once it is clear that the press was meant for it.</summary>
    public static void Press(Seaglide held)
    {
        _letThrough = true;
        try
        {
            held.toggleLights.CheckLightToggle();
        }
        finally
        {
            _letThrough = false;
        }
    }

    internal static bool CheckToggle_Prefix(ToggleLights __instance) =>
        _letThrough || !GlideMap.ReadsHand || !_held || !ReferenceEquals(__instance, _held.toggleLights);

    internal static bool PoweredChanged_Prefix(ToggleLights __instance, bool powered)
    {
        try
        {
            bool mine = _held && ReferenceEquals(__instance, _held.toggleLights);
            if (mine)
            {
                _unpowered = !powered; // What happens to the torch in between isn't your doing, so it isn't remembered.
            }
            return !powered || !__instance.GetComponent<Seaglide>() || GlideMapRules.Relights(mine, _wasLit);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("glide-torch-power", $"Seaglide: keeping the torch off after a new battery failed. {e}");
            return true;
        }
    }

    /// <param name="___screenEffectMat1">Set by Start, so it is empty before the first draw is complete.</param>
    internal static void Draw_Prefix(Seaglide __instance, Material ___screenEffectMat1)
    {
        try
        {
            ToggleLights torch = __instance.toggleLights;
            if (___screenEffectMat1 is null && torch && torch.lightsActive)
            {
                torch.lightsActive = false; // As the game is about to do itself, but without the click.
                torch.lightsParent.SetActive(false);
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("glide-torch-draw", $"Seaglide: switching the torch off before the first use failed. {e}");
        }
    }

    public static void Reset()
    {
        _held = null;
        _wasLit = _unpowered = false;
    }
}
