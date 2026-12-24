using System;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The Cyclops's outside cameras with VR controllers.
///
/// Three things were wrong. The buttons for the next and previous camera aren't on any VR controller, so you never got
/// past the first one. Your view was turned with the camera, up, down and sideways, which is unpleasant in a headset:
/// the first camera hangs 25 degrees nose down. And opening or closing them took the way your head happened to face as
/// the new forward, so you came back to a crooked helm.
///
/// So this handles the buttons itself: the triggers change camera, A is the lamp and B goes back. The view only turns
/// left and right with the camera and stays level, the lamp shines where you look, and forward stays where it was.
/// </summary>
internal static class HelmCameras
{
    /// <summary>The press that opened the cameras, or a trigger still held then, doesn't count as the first one.</summary>
    internal const float IgnoreFirst = 0.3f;
    private const float TextOnHandFor = 6f;

    private const string Buttons = "Right trigger: next camera    Left trigger: previous\nA: lamp    B: back to the helm";
    private const string ButtonsAndMark =
        "Right trigger: next camera    Left trigger: previous\nA: lamp    X: mark a creature    B: back to the helm";

    private static readonly HookGuard Guard = new("the outside cameras");
    private static bool _resolved;
    private static Action<CyclopsExternalCams, int> _change;
    private static Action<CyclopsExternalCams> _setLamp;
    private static Action _nextLamp;
    private static AccessTools.FieldRef<uGUI_CameraCyclops, string> _textOnHand;

    private static CyclopsExternalCams _cameras;
    private static float _openedAt, _yaw;
    private static bool _textGone;

    /// <summary>Whether you are looking through them now.</summary>
    public static bool Open => _cameras && _cameras.GetActive();

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "CyclopsExternalCams", "SetActive", typeof(HelmCameras),
            prefix: nameof(SetActive_Prefix), finalizer: nameof(SetActive_Finalizer));
        Hooks.Add(Hooks.Game, "CyclopsExternalCams", "HandleInput", typeof(HelmCameras), prefix: nameof(HandleInput_Prefix));
        Hooks.Add(Hooks.Game, "uGUI_CameraCyclops", "SetCamera", typeof(HelmCameras), postfix: nameof(SetCamera_Postfix));
    }

    /// <summary>The game's own steps, which are private. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            _change = AccessTools.MethodDelegate<Action<CyclopsExternalCams, int>>(AccessTools.Method(typeof(CyclopsExternalCams), "ChangeCamera"));
            _setLamp = AccessTools.MethodDelegate<Action<CyclopsExternalCams>>(AccessTools.Method(typeof(CyclopsExternalCams), "SetLight"));
            _nextLamp = AccessTools.MethodDelegate<Action>(AccessTools.Method(typeof(CyclopsExternalCams), "IterateLightState"));
            _textOnHand = AccessTools.FieldRefAccess<uGUI_CameraCyclops, string>("stringControls");
        }
        return _change != null && _setLamp != null && _nextLamp != null && _textOnHand != null;
    }

    // Both the game and SubmersedVR recentre inside this method. The finalizer runs after both of them.
    public static void SetActive_Prefix(CyclopsExternalCams __instance, bool __0, out bool __state)
    {
        __state = Guard.On;
        if (__state)
        {
            HelmSeat.Mute(true);
            if (__0)
            {
                _cameras = __instance;
                _openedAt = Time.unscaledTime;
                _textGone = false;
            }
        }
    }

    public static void SetActive_Finalizer(bool __state)
    {
        if (__state)
        {
            HelmSeat.Mute(false);
        }
    }

    /// <summary>Instead of the game's own. That one still runs when the cameras have to close by themselves.</summary>
    public static bool HandleInput_Prefix(CyclopsExternalCams __instance, bool ___active, int ___cameraIndex, ref bool __result)
    {
        if (!___active || !Guard.On)
        {
            return true;
        }
        try
        {
            Transform place = __instance.externalCamPositions[___cameraIndex];
            if (!Resolve() || !__instance.liveMixin.IsAlive() || !place || !place.TryGetComponent(out CyclopsCameraInput camera))
            {
                return true;
            }
            if (GameInput.GetButtonDown(GameInput.Button.Exit))
            {
                __instance.SetActive(false);
                __result = false;
                return false;
            }
            if (Time.unscaledTime - _openedAt > IgnoreFirst)
            {
                HandleButtons(__instance);
            }
            camera.HandleInput();
            _yaw = LevelYaw(place.forward, _yaw);
            SNCameraRoot.main.transform.SetPositionAndRotation(place.position, Quaternion.Euler(0f, _yaw, 0f));
            if (MainCamera.camera)
            {
                __instance.cameraLight.transform.rotation = MainCamera.camera.transform.rotation;
            }
            __result = true;
            return false;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
    }

    private static void HandleButtons(CyclopsExternalCams cameras)
    {
        if (HelmInput.RightTriggerDown())
        {
            _change(cameras, 1);
        }
        else if (GameInput.GetButtonDown(GameInput.Button.LeftHand)) // The left trigger or A.
        {
            if (HelmInput.LeftTriggerDown())
            {
                _change(cameras, -1);
            }
            else
            {
                _nextLamp();
                _setLamp(cameras);
            }
        }
    }

    /// <summary>
    /// The game's text names buttons that no VR controller has. The right ones go under the camera's name, where they
    /// stay, and for a moment on your hand, where the game puts them.
    /// </summary>
    public static void SetCamera_Postfix(uGUI_CameraCyclops __instance, int __0, ref string ___stringControls)
    {
        if (__0 < 0 || !Guard.On)
        {
            return;
        }
        try
        {
            string title = __instance.textTitle.text, buttons = SeaMapMarks.Enabled ? ButtonsAndMark : Buttons;
            string onScreen = $"\n<size=55%>{buttons}</size>";
            if (!title.EndsWith(onScreen, StringComparison.Ordinal))
            {
                __instance.textTitle.text = title + onScreen;
            }
            ___stringControls = _textGone ? string.Empty : buttons;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    public static void Tick()
    {
        if (!_textGone && Open && Time.unscaledTime - _openedAt > TextOnHandFor)
        {
            _textGone = true;
            if (uGUI_CameraCyclops.main && Resolve())
            {
                _textOnHand(uGUI_CameraCyclops.main) = string.Empty;
            }
        }
    }

    /// <summary>
    /// Which way something faces over the ground, in degrees, whatever its tilt. Straight up or down there is no such
    /// direction, so then it stays what it was.
    /// </summary>
    internal static float LevelYaw(Vector3 forward, float last) =>
        forward.x * forward.x + forward.z * forward.z < 0.01f ? last : Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
}
