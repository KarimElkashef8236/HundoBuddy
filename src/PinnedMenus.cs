using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Menus stay where you opened them while the ship turns.
///
/// SubmersedVR puts the pause menu, the builder menu and others in front of you once, in directions fixed to the
/// world. The rig that carries your view of them turns with the ship, or with your Seamoth, every frame. So at full
/// rudder an open menu swung out of view within seconds.
///
/// This remembers where a menu was put, seen from that rig, and keeps it there whenever the rig turns. The PDA is
/// placed anew every frame and the HUD hangs on the rig already, so both are left alone.
/// </summary>
internal static class PinnedMenus
{
    private struct Pin
    {
        public uGUI_CanvasScaler Menu;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    private const int MaxFailures = 5;

    private static readonly List<Pin> Pins = new();
    private static Transform _rig;
    private static Quaternion _was;
    private static int _failures;

    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Game, "uGUI_CanvasScaler", "UpdateTransform", typeof(PinnedMenus), postfix: nameof(Placed_Postfix));
            Hooks.Add(Hooks.Submersed, "SubmersedVR.VRCameraRig", "LateUpdate", typeof(PinnedMenus), postfix: nameof(RigTurned_Postfix));
        }
    }

    // Postfix on uGUI_CanvasScaler.UpdateTransform(camera), which has just put a menu in its place. Every frame for the PDA.
    public static void Placed_Postfix(uGUI_CanvasScaler __instance)
    {
        if (__instance.vrMode != uGUI_CanvasScaler.Mode.Static || !_rig || _failures > MaxFailures || !XRSettings.enabled)
        {
            return;
        }
        try
        {
            Transform menu = __instance.transform;
            int index = Find(__instance);
            if (menu.IsChildOf(_rig) || __instance.GetComponent<uGUI_PDA>())
            {
                if (index >= 0)
                {
                    Pins.RemoveAt(index);
                }
                return;
            }
            var pin = new Pin
            {
                Menu = __instance,
                Position = _rig.InverseTransformPoint(menu.position),
                Rotation = Quaternion.Inverse(_rig.rotation) * menu.rotation,
            };
            if (index >= 0)
            {
                Pins[index] = pin;
            }
            else
            {
                Pins.Add(pin);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // Postfix on SubmersedVR's VRCameraRig.LateUpdate, which turns the rig along with the ship.
    public static void RigTurned_Postfix(GameObject ___uiRig)
    {
        if (_failures > MaxFailures || !___uiRig)
        {
            return;
        }
        try
        {
            _rig = ___uiRig.transform;
            Quaternion now = _rig.rotation;
            // Compared exactly: == lets small turns pass, and the menu would follow in little jerks.
            if (now.Equals(_was))
            {
                return;
            }
            _was = now;
            for (int i = Pins.Count - 1; i >= 0; i--)
            {
                Pin pin = Pins[i];
                if (!pin.Menu)
                {
                    Pins.RemoveAt(i);
                }
                else if (pin.Menu.isActiveAndEnabled)
                {
                    pin.Menu.transform.SetPositionAndRotation(_rig.TransformPoint(pin.Position), now * pin.Rotation);
                }
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static int Find(uGUI_CanvasScaler menu)
    {
        for (int i = 0; i < Pins.Count; i++)
        {
            if (ReferenceEquals(Pins[i].Menu, menu))
            {
                return i;
            }
        }
        return -1;
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("pinned-menus", $"Couldn't keep a menu in its place while the ship turns: {e}");
    }
}
