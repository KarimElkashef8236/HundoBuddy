using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Pointing at things aboard from a little further away.
///
/// The game finds what you can use within two metres. With a crosshair that is one step more. With a laser you see it
/// end on a hatch, pull the trigger, and nothing happens. Aboard a Cyclops the laser now reaches three metres, which is
/// from one side of a room to the other.
///
/// The game's own look comes first, and what it finds is what you get. Only when that is nothing you can use, this looks
/// again. A single longer look would find less: what is a hand's width beside the laser only counts while the laser
/// itself meets nothing at all, and further away there is always a wall.
///
/// It also writes down what was clicked aboard and from where, as ShipHands does for your hands. Otherwise an evening in
/// which a hatch didn't open leaves no trace.
/// </summary>
internal static class LaserReach
{
    private static readonly HookGuard Guard = new("the longer laser");
    private static ConfigEntry<bool> _on;
    private static float _reach = 3f; // Metres.
    private static bool _isAboard;

    public static void Bind(ConfigFile config) => _on = config.Bind("Cyclops", "LongerLaser", true,
        "VR: aboard the Cyclops, the laser reaches things you can use from 3 metres away instead of 2.");

    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Game, "GUIHand", "UpdateActiveTarget", typeof(LaserReach), transpiler: nameof(Target_Transpiler));
            Hooks.Add(Hooks.Game, "GUIHand", "Send", typeof(LaserReach), prefix: nameof(Send_Prefix));
        }
    }

    // Transpiler on GUIHand.UpdateActiveTarget(). Its one look at what is ahead goes through Look below.
    public static IEnumerable<CodeInstruction> Target_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var look = AccessTools.Method(typeof(Targeting), nameof(Targeting.GetTarget),
            new[] { typeof(GameObject), typeof(float), typeof(GameObject).MakeByRefType(), typeof(float).MakeByRefType() });
        List<CodeInstruction> found = look == null ? new List<CodeInstruction>() : code.FindAll(c => c.Calls(look));
        if (found.Count != 1)
        {
            Plugin.Log.LogWarning("The game looks for what you point at in another way in this version, so the laser reaches 2 metres everywhere.");
            return code;
        }
        found[0].opcode = OpCodes.Call;
        found[0].operand = AccessTools.Method(typeof(LaserReach), nameof(Look));
        return code;
    }

    /// <summary>In place of the game's look ahead, with the same arguments.</summary>
    public static bool Look(GameObject ignore, float reach, out GameObject target, out float distance)
    {
        bool found = Targeting.GetTarget(ignore, reach, out target, out distance);
        if (!_isAboard || reach >= _reach || !Guard.On)
        {
            return found;
        }
        try
        {
            float beside = DebugTargetConsoleCommand.radius; // How far beside the laser it was, or below 0 right on it.
            if (found && (beside < 0f || IsUseful(target)))
            {
                return true; // Something solid ends the laser. A second look would find the same.
            }
            if (Targeting.GetTarget(ignore, _reach, out GameObject further, out float away) && further.GetComponentInParent<IHandTarget>() != null)
            {
                target = further;
                distance = away;
                return true;
            }
            DebugTargetConsoleCommand.radius = beside; // Others ask for it.
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
        return found;
    }

    /// <summary>Something with a use of its own, or a plant that you could pick.</summary>
    private static bool IsUseful(GameObject target) =>
        target.GetComponentInParent<IHandTarget>() != null || TechData.GetHarvestType(CraftData.GetTechType(target)) == HarvestType.Pick;

    public static void Tick() => _isAboard = Hooks.SubmersedVr && _on.Value && XRSettings.enabled && ShipLife.Aboard();

    public static void Reset() => _isAboard = false;

    // Prefix on GUIHand.Send(target, what, hand), which every click goes through.
    public static void Send_Prefix(GameObject __0, HandTargetEventType __1)
    {
        if (__1 != HandTargetEventType.Click || !__0 || !Guard.On || !ShipLife.Aboard())
        {
            return;
        }
        try
        {
            string name = ShipHands.NameOf(__0) ?? (__0.TryGetComponent(out IHandTarget thing) ? thing.GetType().Name : null);
            if (name != null)
            {
                ShipSpot.NoteLaser(name, HelmInput.RightTrigger.Held() ? "right trigger" : HelmInput.LeftTrigger.Held() ? "left trigger" : "button",
                    __0.transform.position);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }
}
