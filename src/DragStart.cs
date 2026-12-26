using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Dragging starts in every direction.
///
/// On the PDA you drag things with the laser. SubmersedVR starts that when the laser has moved 4 centimetres, but measures
/// only sideways and upwards, not in depth. With the PDA lying flat in your hand, "up" on its screen is mostly depth, and
/// what you pulled there stayed where it was. So the depth counts here too.
/// </summary>
internal static class DragStart
{
    private const float Far = 0.04f; // Metres, the same as SubmersedVR's.

    private static readonly HookGuard Guard = new("dragging with the laser");

    private static AccessTools.FieldRef<FPSInputModule, RaycastResult> _last; // Where the laser last met a menu.

    /// <summary>Queues the hook. Only with SubmersedVR.</summary>
    public static void Register() =>
        Hooks.Add(Hooks.Game, "FPSInputModule", "ProcessDrag", typeof(DragStart), prefix: nameof(ProcessDrag_Prefix));

    /// <summary>Whether this version of the game has what's needed.</summary>
    internal static bool Resolve()
    {
        _last ??= AccessTools.FieldRefAccess<FPSInputModule, RaycastResult>("lastRaycastResult");
        return _last != null;
    }

    // Prefix on FPSInputModule.ProcessDrag(pointerEvent), three times a frame. The game sets useDragThreshold again with
    // each press.
    public static void ProcessDrag_Prefix(FPSInputModule __instance, PointerEventData __0)
    {
        if (!Guard.On || !XRSettings.enabled || !__0.useDragThreshold || __0.dragging || !__0.pointerDrag)
        {
            return;
        }
        try
        {
            if (Resolve() && IsFar(__0.pointerPressRaycast.worldPosition, _last(__instance).worldPosition))
            {
                __0.useDragThreshold = false;
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    internal static bool IsFar(Vector3 pressed, Vector3 now) => (now - pressed).sqrMagnitude >= Far * Far;
}
