using System;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Sitting in a Seamoth or a Prawn Suit in a headset: which way is ahead, and how the seat fits you.
///
/// SubmersedVR makes the way your head faces "forward" at the moment the vehicle takes you in. That moment is not your
/// click: Nitrox asks the server for the vehicle first, and a launch from the Cyclops ends when its animation does. A
/// glance aside just then turned the cockpit for the whole trip. As at the Cyclops's helm (see HelmSeat), it now only
/// happens while you look straight ahead: at once if you do, or else as soon as you do. By then you may be on your way, so
/// the jump of your view hides in a blink.
///
/// Holding X and pressing the right stick in does it whenever you like, and while you keep holding X the stick moves the
/// seat. The stick alone opens SubmersedVR's wheel of modules in here, so it can't be the long press of the helm, and X
/// with a pushed stick is what happens when you point at something while you steer.
/// </summary>
internal static class CockpitSeat
{
    private const float MaxForward = 0.3f, MaxHeight = 0.3f; // Metres.
    private const float HintFor = 5f;                        // Seconds.

    private static readonly HookGuard Guard = new("which way you face in the Seamoth and the Prawn Suit");
    private static readonly StraightHead Head = new();

    private static ConfigEntry<float> _seamothForward, _seamothHeight, _prawnForward, _prawnHeight;
    private static ConfigEntry<float> _forward, _height; // Those of the vehicle you are in.
    private static bool _entered, _seated, _moved, _adjusting, _hadX, _hadClick;
    private static int _ticked = -100;
    private static float _satAt = -100f;
    private static float _newForward, _newHeight;
    private static Vector3 _seat, _usualPlace; // Where your view is now, from the place the game gave it.
    private static string _said;
    private static int _saidAt;
    private static string _text;
    private static int _textForward, _textHeight;

    /// <summary>While the stick moves the seat. It doesn't steer then, and the pointer waits.</summary>
    public static bool Adjusting => _adjusting;

    public static void Bind(ConfigFile config)
    {
        const string Hint = " In the seat you can also hold X, press the right stick in and then move it.";
        _seamothForward = config.Bind("Vehicles", "SeamothSeatForward", 0f, new ConfigDescription(
            "In VR, moves you forward (metres) in the Seamoth's seat, or back below 0." + Hint,
            new AcceptableValueRange<float>(-MaxForward, MaxForward)));
        _seamothHeight = config.Bind("Vehicles", "SeamothSeatHeight", 0f, new ConfigDescription(
            "In VR, moves you up (metres) in the Seamoth's seat, or down below 0." + Hint,
            new AcceptableValueRange<float>(-MaxHeight, MaxHeight)));
        _prawnForward = config.Bind("Vehicles", "PrawnSeatForward", 0f, new ConfigDescription(
            "In VR, moves you forward (metres) in the Prawn Suit, or back below 0." + Hint,
            new AcceptableValueRange<float>(-MaxForward, MaxForward)));
        _prawnHeight = config.Bind("Vehicles", "PrawnSeatHeight", 0f, new ConfigDescription(
            "In VR, moves you up (metres) in the Prawn Suit, or down below 0." + Hint,
            new AcceptableValueRange<float>(-MaxHeight, MaxHeight)));
    }

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "Player", "EnterLockedMode", typeof(CockpitSeat), prefix: nameof(Enter_Prefix), finalizer: nameof(Enter_Finalizer));
        Hooks.Add("Assembly-CSharp-firstpass", "VRUtil", "Recenter", typeof(CockpitSeat), postfix: nameof(Recenter_Postfix));
        Hooks.Add(Hooks.Submersed, "SubmersedVR.VRQuickSlots", "Activate", typeof(CockpitSeat), prefix: nameof(QuickSlots_Prefix));
    }

    // SubmersedVR recentres in a postfix here, and the finalizer runs after it. Tick decides when to do it instead. The
    // screen of a scanner room comes by here as well, without a seat, and stays as it is.
    public static void Enter_Prefix(Transform __0, out bool __state)
    {
        __state = Guard.On && Time.frameCount - _ticked <= 2 && __0 && __0.GetComponentInParent<Vehicle>();
        if (__state)
        {
            HelmSeat.Mute(true);
        }
    }

    public static void Enter_Finalizer(bool __state)
    {
        if (__state)
        {
            HelmSeat.Mute(false);
            _entered = true;
        }
    }

    // Everything is measured from the new forward from now on. HelmSeat can say no to a recentring; see Enter_Prefix.
    public static void Recenter_Postfix(bool __runOriginal)
    {
        if (__runOriginal)
        {
            Head.Forget();
        }
    }

    // The wheel of modules opens on the same press.
    public static bool QuickSlots_Prefix() => !(Guard.On && _seated && (_adjusting || PointerInput.Held()));

    public static void Tick()
    {
        if (!Guard.On)
        {
            return;
        }
        _ticked = Time.frameCount;
        try
        {
            Transform head = MainCamera.camera ? MainCamera.camera.transform : null;
            Player player = Player.main;
            if (!head || !player)
            {
                return;
            }
            // Your head's own movement inside SubmersedVR's rig, so how the vehicle turns doesn't matter.
            Vector3 facing = head.localRotation * Vector3.forward;
            Vehicle vehicle = player.GetMode() == Player.Mode.LockedPiloting ? player.currentMountedVehicle : null;
            if (!vehicle)
            {
                StandUp();
                Head.Follow(Time.unscaledDeltaTime, facing);
                return;
            }
            if (_entered || !_seated)
            {
                SitDown(vehicle);
            }
            if (Head.Step(Time.unscaledDeltaTime, facing, head.localPosition))
            {
                if (Head.Late)
                {
                    ViewFade.Dark(stay: false);
                }
                VRUtil.Recenter();
            }
            Adjust();
            MoveSeat();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            StandUp();
        }
    }

    private static void SitDown(Vehicle vehicle)
    {
        bool prawn = vehicle is Exosuit;
        _forward = prawn ? _prawnForward : _seamothForward;
        _height = prawn ? _prawnHeight : _seamothHeight;
        if (_entered)
        {
            Head.Sit();
        }
        _entered = false;
        _seated = true;
        _hadX = false;
        _satAt = Time.unscaledTime;
    }

    private static void StandUp()
    {
        if (!_seated)
        {
            return;
        }
        _seated = false;
        StopAdjusting();
        Head.Stand();
        if (_moved && MainCameraControl.main)
        {
            MainCameraControl.main.cameraUPTransform.localPosition = _usualPlace;
        }
        _moved = false;
        _seat = Vector3.zero;
    }

    // ---------- Moving the seat ----------

    private static void Adjust()
    {
        bool x = PointerInput.Held(), click = HelmInput.RightStickPressed();
        if (!_adjusting && _hadX && x && click && !_hadClick)
        {
            VRUtil.Recenter();
            Haptics.Buzz(Haptics.Hand.Right, 0.08f, 80f, 0.6f);
            _adjusting = true;
            _newForward = _forward.Value;
            _newHeight = _height.Value;
            _text = null;
        }
        _hadX = x;
        _hadClick = click;
        if (!x)
        {
            StopAdjusting();
        }
        if (_adjusting)
        {
            Vector2 stick = HelmInput.RightStick();
            _newForward = HelmSeat.Pushed(_newForward, stick.x, Time.unscaledDeltaTime, MaxForward);
            _newHeight = HelmSeat.Pushed(_newHeight, stick.y, Time.unscaledDeltaTime, MaxHeight);
            int forward = Mathf.RoundToInt(_newForward * 100f), height = Mathf.RoundToInt(_newHeight * 100f);
            if (_text == null || forward != _textForward || height != _textHeight)
            {
                _textForward = forward;
                _textHeight = height;
                _text = $"Right stick: up, down, forward (right) or back (left)\nHeight {height} cm    Forward {forward} cm";
            }
            Say(_text);
        }
        else if (Time.unscaledTime - _satAt < HintFor)
        {
            Say("Hold X and press the right stick in to face forward and move the seat");
        }
    }

    // The game writes "exit" on the other lines of your hand every frame.
    private static void Say(string text)
    {
        _said = text;
        _saidAt = Time.frameCount;
        Write();
    }

    /// <summary>
    /// After the Prawn Suit has written what its arm points at, which would otherwise take the place of the line above.
    /// </summary>
    internal static void SayAgain()
    {
        if (_said != null && Time.frameCount - _saidAt <= 1 && _seated)
        {
            Write();
        }
    }

    private static void Write()
    {
        HandReticle hand = HandReticle.main;
        if (!hand)
        {
            return;
        }
        if (_adjusting)
        {
            hand.SetTextRaw(HandReticle.TextType.Hand, string.Empty);
        }
        hand.SetTextRaw(HandReticle.TextType.HandSubscript, _said);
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

    private static void MoveSeat()
    {
        var wanted = new Vector3(0f, _adjusting ? _newHeight : _height.Value, _adjusting ? _newForward : _forward.Value);
        if (wanted == _seat || !MainCameraControl.main)
        {
            return;
        }
        // Your view and your hands hang from this. The game only turns it.
        Transform view = MainCameraControl.main.cameraUPTransform;
        if (!_moved)
        {
            _moved = true;
            _usualPlace = view.localPosition;
        }
        _seat = wanted;
        view.localPosition = _usualPlace + wanted;
    }

    public static void Reset()
    {
        StandUp();
        _entered = false;
    }
}
