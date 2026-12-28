using System;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Moves your view and your hands together, in one place for everything that does so: the seat at the helm, the seats of
/// the vehicles, and the height you stand at.
///
/// Recentring puts your eyes where the game wants them, 1.62 m over the floor, whatever you are doing at that moment. The
/// helm recentres while you sit. Then you stand up and are half a metre too tall: the hatch, the ladders and everything
/// else near the floor are too low, and nothing tells you why. So when your head stays well above where it was at the
/// last recentring, the view goes back to its normal height, in a blink.
///
/// The other way round you are a dwarf. The view never moves for that by itself, because ducking is something you do on
/// purpose, under smoke for example. You are told once how to put it right.
///
/// Everything of yours hangs from one part of the game's camera, which the game itself only turns.
/// </summary>
internal static class ViewHeight
{
    /// <summary>Whose share of the move it is. They are added up, so nobody overwrites anybody else's.</summary>
    internal enum Who
    {
        Helm,
        Cockpit,
        Standing,
    }

    private const int FramesToJump = 3; // After asking for it, the headset's numbers change in one of the next frames.

    private static readonly HookGuard Guard = new("the height of your view");
    private static readonly Vector3[] Moves = new Vector3[3];
    private static readonly StandingHeight Stand = new();
    private static ConfigEntry<bool> _on;
    private static Transform _view;
    private static Vector3 _usualPlace; // The one the game gave it.
    private static Vector3 _head;
    private static int _recentredAt = -100;

    /// <summary>
    /// How far your head is above where it was at the last recentring, in metres, as the ship sees it. Below 0 when you duck.
    /// </summary>
    internal static float Raised => (MainCamera.camera ? MainCamera.camera.transform.localPosition.y : 0f) + Moves[(int)Who.Standing].y;

    public static void Bind(ConfigFile config) => _on = config.Bind("Movement", "NormalHeightAfterSitting", true,
        "VR: when you sat while the view was recentred, as at the helm, and then stand up, your view goes back to its normal height in a blink. "
        + "Otherwise you are half a metre too tall, and the hatch and the ladders are out of reach.");

    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            Hooks.Add("Assembly-CSharp-firstpass", "VRUtil", "Recenter", typeof(ViewHeight), postfix: nameof(Recenter_Postfix));
        }
    }

    // HelmSeat can say no to a recentring.
    public static void Recenter_Postfix(bool __runOriginal)
    {
        if (__runOriginal)
        {
            _recentredAt = Time.frameCount;
        }
    }

    // ---------- The one place that moves it ----------

    /// <summary>Where this one has moved the view, from the place the game gave it.</summary>
    internal static Vector3 MoveOf(Who who) => Moves[(int)who];

    /// <summary>Moves the view for one of its users, at once. A view that drifts by itself makes people sick.</summary>
    /// <param name="by">Metres, in the axes of your body.</param>
    internal static void Move(Who who, Vector3 by)
    {
        MainCameraControl control = MainCameraControl.main;
        if (!control)
        {
            return;
        }
        if (!ReferenceEquals(_view, control.cameraUPTransform))
        {
            _view = control.cameraUPTransform; // Another game was loaded, with a camera of its own.
            _usualPlace = _view.localPosition;
            Array.Clear(Moves, 0, Moves.Length);
        }
        Moves[(int)who] = by;
        _view.localPosition = _usualPlace + Moves[0] + Moves[1] + Moves[2];
    }

    // ---------- Standing up, and sitting down ----------

    public static void Tick()
    {
        Camera camera = MainCamera.camera;
        if (!Hooks.SubmersedVr || !Guard.On || !camera || !Player.main || !XRSettings.enabled)
        {
            return;
        }
        try
        {
            Vector3 head = camera.transform.localPosition, was = _head;
            _head = head;
            if (WasRecentred(was, head))
            {
                _recentredAt = -100;
                Stand.Restart();
                MoveTo(0f);
            }
            else if (Player.main.GetMode() is Player.Mode.Piloting or Player.Mode.LockedPiloting)
            {
                Stand.Restart(); // The seat has its own height, and its own recentring.
                MoveTo(0f);
            }
            else
            {
                Follow(head.y);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static bool WasRecentred(Vector3 was, Vector3 head)
    {
        bool asked = _recentredAt >= 0 && (Time.frameCount - _recentredAt >= FramesToJump || StandingHeight.Jumped(was, head));
        return asked || StandingHeight.IsRecentring(was, head);
    }

    private static void Follow(float head)
    {
        switch (Stand.Step(Time.unscaledDeltaTime, head, _on.Value && MayMove(), Raised < 0f && HasSmoke()))
        {
            case StandingHeight.Then.Move:
                HandLog.Say("view", $"your head is {head:F2} m above the last recentring, so the view moves by {Stand.Offset:F2} m.");
                MoveTo(Stand.Offset);
                break;
            case StandingHeight.Then.Offer:
                HandLog.Say("view", $"your head is {head:F2} m over the last recentring for a long time.");
                if (HandHint.Count("normal-height", 4))
                {
                    GameMessages.Show("Hold the Quest button to be your normal height.");
                }
                break;
        }
    }

    private static void MoveTo(float height)
    {
        if (MoveOf(Who.Standing).y != height)
        {
            ViewFade.Dark(stay: false);
            Move(Who.Standing, new Vector3(0f, height, 0f));
        }
    }

    /// <summary>On your feet aboard, with your hands empty and nothing in front of you.</summary>
    private static bool MayMove()
    {
        Player player = Player.main;
        return player.currentSub && player.GetMode() == Player.Mode.Normal && !player.currentMountedVehicle && !player.cinematicModeActive
            && player.motorMode is not (Player.MotorMode.Dive or Player.MotorMode.Seaglide) && player.IsAlive() && !WaitScreen.IsWaiting
            && HelmControls.HandsFree() && !(player.GetPDA() && player.GetPDA().isInUse) && !HandDesk.HasBoth && !HelmCameras.Open
            && BoardTables.Near == null && !HandDesk.Holds(0) && !HandDesk.Holds(1) && !ShipHands.IsHolding(true) && !ShipHands.IsHolding(false);
    }

    private static bool HasSmoke() => MainCamera.camera.TryGetComponent(out CyclopsSmokeScreenFX smoke) && smoke.enabled;

    public static void Reset()
    {
        Stand.Restart();
        for (int who = 0; who < Moves.Length; who++)
        {
            if (Moves[who] != Vector3.zero)
            {
                Move((Who)who, Vector3.zero);
            }
        }
        _recentredAt = -100;
    }
}

/// <summary>
/// Whether somebody stands who was sitting when their view was recentred, or sits who was standing. Heights in metres,
/// from where the head was at the last recentring.
/// </summary>
internal sealed class StandingHeight
{
    public enum Then
    {
        Nothing,
        /// <summary>The view goes to Offset.</summary>
        Move,
        /// <summary>Tell how to be as tall as normal again.</summary>
        Offer,
    }

    // Not constants, so they can be tried out while the game runs.
    private static float _tooHigh = 0.3f, _tooLow = -0.3f; // Metres. Nobody grows by that much on tiptoe.
    private static float _standsFor = 1.5f, _lowFor = 20f, _sitsFor = 8f; // Seconds.
    private static float _settles = 0.25f; // Seconds in which the height follows the head, because nobody stands quite still.

    private const float Jump = 0.1f, NearZero = 0.09f; // Metres.

    private float _height, _high, _low;
    private bool _knows, _offered;

    /// <summary>How far the view is moved now, in metres. Never above 0.</summary>
    public float Offset { get; private set; }

    /// <summary>The view was recentred: everything is right at this moment.</summary>
    public void Restart()
    {
        Offset = _high = _low = 0f;
        _knows = _offered = false;
    }

    /// <summary>Every frame.</summary>
    /// <param name="free">Whether the view may be moved now. The time only counts while it may.</param>
    /// <param name="hides">There is smoke, so ducking for long is what you want.</param>
    public Then Step(float seconds, float head, bool free, bool hides)
    {
        _height = _knows ? _height + (head - _height) * Math.Min(1f, seconds / _settles) : head;
        _knows = true;
        float over = head + Offset;
        _high = free && over >= _tooHigh ? _high + seconds : 0f;
        _low = free && !hides && over <= _tooLow ? _low + seconds : 0f;
        if (_high >= _standsFor)
        {
            _high = 0f;
            Offset = -_height;
            return Then.Move;
        }
        if (_low >= _sitsFor && Offset < 0f)
        {
            // It moved you down when you stood up, and you have sat down again. Who only ducked for that long gets it back
            // a moment after getting up.
            _low = 0f;
            Offset = 0f;
            return Then.Move;
        }
        if (_low >= _lowFor && !_offered)
        {
            _offered = true;
            return Then.Offer;
        }
        return Then.Nothing;
    }

    /// <summary>Whether the headset's numbers changed further in one frame than a head moves.</summary>
    internal static bool Jumped(Vector3 was, Vector3 now) => (now - was).sqrMagnitude > Jump * Jump;

    /// <summary>The Quest button was held: all at once your head is where everything is counted from.</summary>
    internal static bool IsRecentring(Vector3 was, Vector3 now) => Jumped(was, now) && now.sqrMagnitude < NearZero * NearZero;
}
