using System;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Which way you look and how deep the camera is, under the name of the Cyclops's outside camera. The game shows a pilot
/// no compass there. A passenger may see the one from diving, but it has only letters, and the depth is that of their body.
/// So a lookout could only say "reaper over there". Now it is "reaper at 210".
/// </summary>
internal static class CameraReadout
{
    private const float Every = 0.15f; // Seconds. You can't read it faster.

    private static readonly string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

    private static ConfigEntry<bool> _on;
    private static string _plain, _shown; // The text without and with ours.
    private static int _heading, _depth;
    private static float _yaw, _nextAt;
    private static uGUI_DepthCompass _own;       // Where a passenger sees how deep they are themselves.
    private static bool _ownHidden;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Cyclops", "CameraHeading", true,
            "Show which way you look and how deep you are in the Cyclops's outside cameras, so you can call out \"reaper at 210\".");

    public static void Tick()
    {
        uGUI_CameraCyclops screen = uGUI_CameraCyclops.main;
        Camera view = MainCamera.camera;
        if (!_on.Value || !CameraStand.Open || !screen || !view)
        {
            Reset();
            return;
        }
        ShowOwnDepth(false);
        // The game writes a new text for every camera, and HelmCameras adds the buttons to it.
        string text = screen.textTitle.text;
        bool changed = text != _shown;
        float now = Time.unscaledTime;
        if (!changed && now < _nextAt)
        {
            return;
        }
        _nextAt = now + Every;
        _yaw = HelmCameras.LevelYaw(view.transform.forward, _yaw);
        int heading = Heading(_yaw), depth = Mathf.RoundToInt(Ocean.GetDepthOf(view.transform.position));
        if (!changed && heading == _heading && depth == _depth)
        {
            return;
        }
        if (changed)
        {
            _plain = text;
        }
        _heading = heading;
        _depth = depth;
        _shown = With(_plain, heading, depth);
        screen.textTitle.text = _shown;
    }

    public static void Reset()
    {
        ShowOwnDepth(true);
        if (_shown == null)
        {
            return;
        }
        if (uGUI_CameraCyclops.main && uGUI_CameraCyclops.main.textTitle.text == _shown)
        {
            uGUI_CameraCyclops.main.textTitle.text = _plain;
        }
        _plain = _shown = null;
    }

    /// <summary>
    /// The game hides its own depth reading from a pilot. A passenger keeps it, right on top of this text, and it is the
    /// wrong depth here: that of their body in the ship. The game never touches how see-through these parts are, so nothing
    /// of its own state changes.
    /// </summary>
    private static void ShowOwnDepth(bool show)
    {
        if (show && !_ownHidden)
        {
            return;
        }
        if (!_own && uGUI.main)
        {
            _own = uGUI.main.GetComponentInChildren<uGUI_DepthCompass>(true);
        }
        _ownHidden = !show;
        if (!_own)
        {
            return;
        }
        float alpha = show ? 1f : 0f;
        _own.shadow.canvasRenderer.SetAlpha(alpha);
        _own.halfMoon.canvasRenderer.SetAlpha(alpha);
        _own.depthText.canvasRenderer.SetAlpha(alpha);
        _own.suffixText.canvasRenderer.SetAlpha(alpha);
    }

    /// <summary>A whole number of degrees from 0 to 359, clockwise from north, as on the ship's compass.</summary>
    internal static int Heading(float yaw) => ((int)Math.Round(yaw) % 360 + 360) % 360;

    internal static string Point(int heading) => Points[(heading * 2 + 45) / 90 % 8];

    /// <summary>The text with one line more, right under the camera's name.</summary>
    internal static string With(string text, int heading, int depth)
    {
        int end = text.IndexOf('\n');
        string name = end < 0 ? text : text.Substring(0, end), rest = end < 0 ? string.Empty : text.Substring(end);
        return $"{name}\n<size=75%>{Point(heading)} {heading:000}    {depth} m deep</size>{rest}";
    }
}
