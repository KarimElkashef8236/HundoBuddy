using System;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Sitting at the Cyclops's helm in a headset: which way you face, and how the seat fits you.
///
/// SubmersedVR makes the way your head faces "forward" at the moment you sit down. That moment comes a little after you
/// press the button, because Nitrox first asks the server for the seat, so you have often looked away again and end up
/// facing past the bow. Now it only happens while you look straight ahead: at once if you do, or else as soon as you do.
/// Holding the right stick in for a second does it whenever you like.
///
/// The seat itself is the same for everyone. SeatForward and SeatHeight move your view in it, and you can set them right
/// there: hold X and move the right stick. Until the stick moves, X is for pointing at something (see Markers).
/// </summary>
internal static class HelmSeat
{
    internal const float MaxForward = 0.3f, MaxHeight = 0.4f; // Metres.
    private const float TextFor = 6f;                         // Seconds.
    private const float DeadZone = 0.35f;
    private const float SettleTime = 0.2f;

    private static readonly HookGuard Guard = new("the seat at the helm");
    private static readonly StraightHead Head = new();
    private static readonly HeldLong Stick = new();

    private static ConfigEntry<float> _forward, _height;
    private static int _muted;
    private static float _satAt = -100f, _shiftedAt = -100f;
    private static bool _moved, _adjusting;
    private static float _newForward, _newHeight;
    private static Vector3 _seat, _usualPlace; // Where your view is now, from the place the game gave it.
    private static string _text;
    private static int _textForward, _textHeight;

    /// <summary>While X and the stick move the seat, here or in a vehicle. The pointer waits then.</summary>
    public static bool Adjusting => _adjusting || CockpitSeat.Adjusting;

    /// <summary>
    /// While your view is being put somewhere else, and for the few frames until the headset's numbers follow. Your
    /// hands jump along with it then, seen from the ship, without having moved.
    /// </summary>
    public static bool Shifting => _adjusting || Time.unscaledTime - _shiftedAt < SettleTime;

    public static void Bind(ConfigFile config)
    {
        _forward = config.Bind("Cyclops", "SeatForward", 0f, new ConfigDescription(
            "In VR, moves you forward (metres) in the Cyclops's pilot seat, or back below 0. "
            + "At the helm you can also hold X and push the right stick right or left.",
            new AcceptableValueRange<float>(-MaxForward, MaxForward)));
        _height = config.Bind("Cyclops", "SeatHeight", 0f, new ConfigDescription(
            "In VR, moves you up (metres) in the Cyclops's pilot seat, or down below 0. "
            + "At the helm you can also hold X and push the right stick up or down.",
            new AcceptableValueRange<float>(-MaxHeight, MaxHeight)));
    }

    public static void Register()
    {
        Hooks.Add("Assembly-CSharp-firstpass", "VRUtil", "Recenter", typeof(HelmSeat), prefix: nameof(Recenter_Prefix));
        Hooks.Add(Hooks.Game, "Player", "EnterPilotingMode", typeof(HelmSeat),
            prefix: nameof(EnterPilotingMode_Prefix), finalizer: nameof(EnterPilotingMode_Finalizer));
        Hooks.Add(Hooks.Game, "PilotingChair", "Update", typeof(HelmSeat),
            prefix: nameof(ChairUpdate_Prefix), postfix: nameof(ChairUpdate_Postfix));
        Hooks.Add(Hooks.Submersed, "SubmersedVR.VRQuickSlots", "Activate", typeof(HelmSeat), prefix: nameof(QuickSlots_Prefix));
    }

    // ---------- Facing the bow ----------

    /// <summary>Between these two calls nothing recentres the view. They come in pairs, from a prefix and its finalizer.</summary>
    public static void Mute(bool on) => _muted += on ? 1 : -1;

    public static bool Recenter_Prefix()
    {
        if (_muted > 0)
        {
            return false;
        }
        Head.Forget(); // Everything is measured from the new forward from now on.
        _shiftedAt = Time.unscaledTime;
        return true;
    }

    // SubmersedVR recentres in a postfix here. The finalizer runs after it. Tick decides when to do it instead.
    public static void EnterPilotingMode_Prefix(out bool __state)
    {
        __state = Guard.On && HelmControls.Running;
        if (__state)
        {
            Mute(true);
        }
    }

    public static void EnterPilotingMode_Finalizer(bool __state)
    {
        if (__state)
        {
            Mute(false);
        }
    }

    // SubmersedVR's wheel of tools opens on the same stick. At the helm it is empty, because you can't hold a tool there,
    // and while you look through the cameras it would change what you hold without you seeing it.
    public static bool QuickSlots_Prefix() => !HelmControls.Running || !(HelmControls.Steering() || HelmCameras.Open);

    // ---------- "Exit" on your hand ----------

    // This is all the game's own method does. It wrote the text on your hand for as long as you sat there.
    public static bool ChairUpdate_Prefix(Player ___currentPlayer) =>
        !___currentPlayer || !Guard.On || !HelmControls.Running || !HelmControls.Ship
        || (Time.unscaledTime - _satAt < TextFor && !_adjusting);

    public static void ChairUpdate_Postfix(Player ___currentPlayer, bool __runOriginal)
    {
        if (!__runOriginal || !___currentPlayer || !Guard.On || !HelmControls.Ship)
        {
            return;
        }
        try
        {
            if (HelmControls.HandsFree() && HandReticle.main)
            {
                HandReticle.main.SetTextRaw(HandReticle.TextType.UseSubscript,
                    "Hold the right stick in to face the bow\nHold X and move the right stick to shift the seat");
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // ---------- Every frame ----------

    public static void SitDown()
    {
        _satAt = Time.unscaledTime;
        Head.Sit();
    }

    public static void StandUp()
    {
        StopAdjusting();
        _satAt = -100f;
        Head.Stand();
        Stick.Step(Time.unscaledTime, false);
        if (_moved)
        {
            _moved = false;
            _seat = Vector3.zero;
            if (MainCameraControl.main)
            {
                MainCameraControl.main.cameraUPTransform.localPosition = _usualPlace;
            }
        }
    }

    public static void Tick()
    {
        Transform head = MainCamera.camera ? MainCamera.camera.transform : null;
        if (!head || !Player.main)
        {
            return;
        }
        // The view's own movement inside SubmersedVR's rig, so how you turn with the stick or with the ship doesn't matter.
        Vector3 facing = head.localRotation * Vector3.forward;
        if (!HelmControls.Ship)
        {
            Head.Follow(Time.unscaledDeltaTime, facing);
            return;
        }
        bool cameras = HelmCameras.Open;
        if (!cameras && Head.Step(Time.unscaledDeltaTime, facing, head.localPosition))
        {
            VRUtil.Recenter();
        }
        if (Stick.Step(Time.unscaledTime, (cameras || HelmControls.HandsFree()) && HelmInput.RightStickPressed()))
        {
            VRUtil.Recenter();
            Haptics.Buzz(Haptics.Hand.Right, 0.08f, 80f, 0.6f);
        }
        if (!cameras && HelmControls.HandsFree() && PointerInput.Held() && (_adjusting || IsPushed(HelmInput.RightStick())))
        {
            Adjust();
        }
        else
        {
            StopAdjusting();
        }
        MoveSeat();
    }

    private static void MoveSeat()
    {
        var wanted = new Vector3(0f, _adjusting ? _newHeight : _height.Value, _adjusting ? _newForward : _forward.Value);
        if (wanted == _seat || !MainCameraControl.main)
        {
            return;
        }
        // Everything of yours hangs from this: your view and, through SubmersedVR's rig, your hands. The game only turns it.
        Transform view = MainCameraControl.main.cameraUPTransform;
        if (!_moved)
        {
            _moved = true;
            _usualPlace = view.localPosition;
        }
        _seat = wanted; // At once, also when a setting changes: a view that drifts by itself makes people sick.
        view.localPosition = _usualPlace + wanted;
        _shiftedAt = Time.unscaledTime;
    }

    // ---------- Moving the seat with the stick ----------

    private static void Adjust()
    {
        if (!_adjusting)
        {
            _adjusting = true;
            _newForward = _forward.Value;
            _newHeight = _height.Value;
            _text = null;
        }
        Vector2 stick = HelmInput.RightStick();
        _newForward = Pushed(_newForward, stick.x, Time.unscaledDeltaTime, MaxForward);
        _newHeight = Pushed(_newHeight, stick.y, Time.unscaledDeltaTime, MaxHeight);
        int forward = Mathf.RoundToInt(_newForward * 100f), height = Mathf.RoundToInt(_newHeight * 100f);
        if (_text == null || forward != _textForward || height != _textHeight)
        {
            _textForward = forward;
            _textHeight = height;
            _text = $"Right stick: up, down, forward (right) or back (left)\nHeight {height} cm    Forward {forward} cm";
        }
        if (HandReticle.main)
        {
            HandReticle.main.SetTextRaw(HandReticle.TextType.Use, _text);
        }
    }

    /// <summary>Only saved now, because every change of a setting writes the whole file.</summary>
    private static void StopAdjusting()
    {
        if (!_adjusting)
        {
            return;
        }
        _adjusting = false;
        if (_newForward != _forward.Value)
        {
            _forward.Value = _newForward;
        }
        if (_newHeight != _height.Value)
        {
            _height.Value = _newHeight;
        }
    }

    private static bool IsPushed(Vector2 stick) => Mathf.Max(Mathf.Abs(stick.x), Mathf.Abs(stick.y)) > DeadZone;

    /// <summary>A setting after the stick was pushed for a moment. Small pushes don't count, so it stays put when you let go.</summary>
    internal static float Pushed(float value, float stick, float seconds, float limit)
    {
        const float Speed = 0.2f; // Metres per second.
        float push = Mathf.Max(0f, Mathf.Abs(stick) - DeadZone) / (1f - DeadZone);
        return Mathf.Clamp(value + (stick < 0f ? -push : push) * Speed * seconds, -limit, limit);
    }
}

/// <summary>
/// Finds the moment to make "forward" the way your body faces: while your head isn't turned away from where it usually
/// points. Directions and places are those of the headset in your room, from the present "forward".
/// </summary>
internal sealed class StraightHead
{
    internal const float Straight = 12f;  // Degrees from the usual direction.
    internal const float StillFor = 0.3f; // Seconds.
    internal const float GiveUp = 10f;
    private const float Memory = 3f;      // Seconds it takes the usual direction to follow you.
    private const float Known = 1f;       // Seconds of looking before there is a usual direction.
    private const float FitsTurn = 8f, FitsPlace = 0.1f;

    private Vector3 _usual;
    private float _seen, _waited, _still;
    private bool _waiting, _first;

    /// <summary>Whether that moment came only after you had sat down, so that you see your view jump.</summary>
    public bool Late { get; private set; }

    /// <summary>Every frame while you aren't at the helm.</summary>
    public void Follow(float seconds, Vector3 facing)
    {
        facing.y = 0f; // Looking down at something counts for less.
        _usual = _seen <= 0f ? facing : Vector3.Lerp(_usual, facing, 1f - (float)Math.Exp(-seconds / Memory));
        _seen += seconds;
    }

    /// <summary>"Forward" has just changed, so nothing is known any more, and there is nothing left to wait for.</summary>
    public void Forget()
    {
        _seen = 0f;
        _waiting = false;
    }

    public void Sit()
    {
        _waiting = _first = true;
        _waited = _still = 0f;
        Late = false;
    }

    public void Stand() => _waiting = false;

    /// <summary>Every frame at the helm. True once, when now is the moment.</summary>
    public bool Step(float seconds, Vector3 facing, Vector3 place)
    {
        if (!_waiting)
        {
            return false;
        }
        bool straight = _seen < Known || Between(facing, _usual) <= Straight;
        if (_first)
        {
            // You have just been put in the seat, so one more change of view isn't noticed.
            _first = false;
            _waiting = !straight;
            return straight;
        }
        _waited += seconds;
        _still = straight ? _still + seconds : 0f;
        if (_waited > GiveUp)
        {
            _waiting = false;
            return false;
        }
        if (_still < StillFor)
        {
            return false;
        }
        _waiting = false;
        Late = true;
        // Now it would be noticed, so not when the seat already fits.
        return Between(facing, Vector3.forward) > FitsTurn || place.sqrMagnitude > FitsPlace * FitsPlace;
    }

    /// <summary>Degrees between two directions over the ground. 180 when one of them points straight up or down.</summary>
    internal static float Between(Vector3 a, Vector3 b)
    {
        if (a.x * a.x + a.z * a.z < 0.01f || b.x * b.x + b.z * b.z < 0.01f)
        {
            return 180f;
        }
        return Mathf.Abs(Mathf.Atan2(a.x * b.z - a.z * b.x, a.x * b.x + a.z * b.z)) * Mathf.Rad2Deg;
    }
}

/// <summary>A button that only counts after it was held for a second, and then once.</summary>
internal sealed class HeldLong
{
    internal const float For = 1f;

    private float _since;
    private bool _held, _counted;

    public bool Step(float now, bool held)
    {
        if (!held || !_held)
        {
            _held = held;
            _since = now;
            _counted = false;
            return false;
        }
        if (_counted || now - _since < For)
        {
            return false;
        }
        _counted = true;
        return true;
    }
}
