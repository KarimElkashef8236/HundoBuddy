using System;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Whoever looks through the Cyclops's outside cameras stands still, and always gets out of them again.
///
/// The game made them for the pilot, who sits. For a passenger the stick stays connected to their feet: they look at the
/// sea floor while their body walks through the ship, down a ladder or into the pilot. So their feet let go of the stick
/// for as long as a camera is open. Also, nothing closed the cameras when you died or were taken off the ship. You came
/// back to life still looking at the sea from the ship, unable to do anything until you happened to press B.
///
/// This looks at the cameras every frame instead of waiting for them to open or close, so it lets go whatever ends it.
/// It works in a headset and on a monitor.
/// </summary>
internal static class CameraStand
{
    internal enum Step { None, Hold, GiveBack, Forget }

    private static AccessTools.FieldRef<PlayerMotor, bool> _jump, _sprint;
    private static SubRoot _ship;
    private static CyclopsExternalCams _cameras; // Of the ship you are in.
    private static bool _holding;

    /// <summary>
    /// For marking a creature through a camera: X, or the reload key, calls this with the ship and with where the middle
    /// of your view points. SeaMapMarks sets it.
    /// </summary>
    internal static Action<SubRoot, Ray> MarkInView;

    /// <summary>Whether you look through an outside camera now, steering or not.</summary>
    public static bool Open => _cameras && _cameras.GetActive();

    /// <summary>The cameras you look through, or null.</summary>
    public static CyclopsExternalCams Cameras => Open ? _cameras : null;

    /// <summary>The ship whose cameras you look through, or null.</summary>
    public static SubRoot Ship => Open ? _ship : null;

    public static void Tick()
    {
        Player player = Player.main;
        if (!player || !player.playerController || !player.liveMixin)
        {
            return;
        }
        bool alive = player.liveMixin.IsAlive();
        if (_cameras is object && !_cameras)
        {
            _cameras = null; // The whole ship was taken out of the world.
            GiveViewBack(player, alive);
        }
        if (!Open && !ReferenceEquals(player.currentSub, _ship))
        {
            _ship = player.currentSub;
            _cameras = _ship && _ship.isCyclops ? _ship.GetComponentInChildren<CyclopsExternalCams>(true) : null;
        }
        if (Open && (!alive || player.currentSub != _ship))
        {
            Close(alive);
        }
        PlayerController feet = player.playerController;
        switch (Next(_holding, Open && player.GetMode() == Player.Mode.Normal, alive, feet.inputEnabled))
        {
            case Step.Hold:
                _holding = true;
                feet.inputEnabled = false;
                LetGoOfButtons(feet.activeController);
                break;
            case Step.GiveBack:
                GiveBack(feet);
                break;
            case Step.Forget:
                _holding = false;
                break;
        }
        if (MarkInView != null && Open && MainCamera.camera && HaveInput(InputHandlerStack.main, _cameras)
            && GameInput.GetButtonDown(GameInput.Button.Reload))
        {
            Transform eyes = MainCamera.camera.transform;
            MarkInView(_ship, new Ray(eyes.position, eyes.forward));
        }
    }

    public static void Reset()
    {
        Player player = Player.main;
        if (_holding && player && player.playerController && player.liveMixin && player.liveMixin.IsAlive())
        {
            GiveBack(player.playerController);
        }
        _holding = false;
        _ship = null;
        _cameras = null;
    }

    /// <summary>
    /// Whether what you press is meant for the cameras. They stay open while you type in the chat or have a menu in front,
    /// and on a keyboard the button is a letter: every R would mark a creature for everyone, or take its mark away.
    /// </summary>
    internal static bool HaveInput(InputHandlerStack input, IInputHandler cameras) => input is object && input.IsFocused(cameras);

    /// <summary>
    /// What to do about the stick. The game also takes it away, when you die and in a teleporter, and gives it back by
    /// itself. So it is only taken when you have it, and only given back when it was taken here.
    /// </summary>
    /// <param name="looking">Standing at a camera.</param>
    /// <param name="connected">Whether the stick moves you now.</param>
    internal static Step Next(bool holding, bool looking, bool alive, bool connected)
    {
        if (looking && alive)
        {
            return connected ? Step.Hold : Step.None;
        }
        return !holding ? Step.None : alive ? Step.GiveBack : Step.Forget;
    }

    private static void GiveBack(PlayerController feet)
    {
        _holding = false;
        feet.inputEnabled = true;
        GameInput.AutoMove = false; // The cameras listen to that key as well, and you would walk off now.
    }

    /// <summary>A jump button that was down when the stick went away stays down for the game, and you would hop on and on.</summary>
    private static void LetGoOfButtons(PlayerMotor motor)
    {
        if (motor && Resolve())
        {
            _jump(motor) = false;
            _sprint(motor) = false;
        }
    }

    internal static bool Resolve()
    {
        _jump ??= AccessTools.FieldRefAccess<PlayerMotor, bool>("jumpPressed");
        _sprint ??= AccessTools.FieldRefAccess<PlayerMotor, bool>("sprintPressed");
        return _jump != null && _sprint != null;
    }

    /// <summary>What closing the cameras does for you, for when they are gone and can't be closed any more.</summary>
    private static void GiveViewBack(Player player, bool alive)
    {
        uGUI_CameraCyclops screen = uGUI_CameraCyclops.main;
        if (!screen || !screen.content.activeSelf || !SNCameraRoot.main || !MainCameraControl.main)
        {
            return; // You weren't looking through one.
        }
        SNCameraRoot.main.transform.localPosition = Vector3.zero;
        SNCameraRoot.main.transform.localRotation = Quaternion.identity;
        MainCameraControl.main.enabled = alive;
        player.SetHeadVisible(false);
        screen.SetCamera(-1);
    }

    private static void Close(bool alive)
    {
        _cameras.SetActive(false);
        if (!alive && MainCameraControl.main)
        {
            MainCameraControl.main.enabled = false; // Dying turned your view off, and closing the cameras turns it on.
        }
    }
}
