using System;
using HundoBuddy.Art;
using HundoBuddy.Tennis;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// The video screen on its swing arm at the helm. It is folded away before the window's frame, and comes out slowly when a
/// video starts. A hand takes one of the two bars at its sides and pulls it where it is wanted. There it stays, and turns
/// after the eyes of whoever this game belongs to. The laser or a click on it sends it to the next of a few good places.
///
/// Everybody has their own: where it stands for you is nobody else's business, and nothing of it is sent.
/// </summary>
internal static class HelmScreen
{
    private const int Pulled = -1;                          // Instead of one of ScreenArm.Places: where a hand left it.
    private const float Reach = 3f;                         // Metres for the laser and the crosshair, like everything else you use.

    // Not constants, so they can be tried out while the game runs.
    private static float _reach = 0.25f, _slips = 0.32f;    // Metres from the palm to a bar, to take it and to lose it.
    private static float _touches = 0.12f;                  // And where a hand could also take the wheel.
    private static float _lag = 0.06f, _fastest = 400f;     // In a hand: seconds behind it, and degrees a second.
    private static float _turnsAt = 12f;                    // Degrees that you go round it before it turns after you.

    // What a click does next, in the order of ScreenArm.Places.
    private static readonly string[] Hints =
    {
        "Screen: beside the pilot", "Screen: nearer", "Screen: further back", "Screen: for sitting and standing", "Screen: fold it away",
    };

    // The upright bars, in the axes of Screen. The sleeve on them is 18 mm thick.
    private static readonly HandBar[] Bars = { Bar(-1), Bar(1) };

    private static readonly SeatPress FromSeat = new();
    private static readonly ScreenSwing Arm = new();

    private static SubRoot _ship;
    private static ModelThing _arm;
    private static Transform _upper, _lower, _head, _holds;
    private static ScreenLook _screen;
    private static BoxCollider _touch;

    private static bool _isOut, _turns;

    private static int _place = ScreenArm.Rest;             // Where it belongs while a video plays.
    private static int _comesTo = ScreenArm.Rest;           // Where it comes to the next time: what you chose last, but not folded.
    private static Vector3 _pulledTo, _reader;              // The middle of the picture as a hand left it, and the eyes that it looks at.

    private static int _hand = -1, _side;                   // The hand that has it, or -1, and which bar.
    private static Vector3 _offset;                         // From the bar to that palm.

    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            HandDesk.Add("video screen", new Handle());
        }
    }

    /// <summary>How the joints stand.</summary>
    private static ArmPose Pose => Arm.Pose;

    /// <summary>Null when there is none.</summary>
    public static ScreenLook Screen => _screen is { Exists: true } ? _screen : null;

    /// <summary>Every frame while you are aboard and the model is ready.</summary>
    /// <param name="isOut">A video plays, or did a moment ago.</param>
    public static void Tick(SubRoot ship, bool isOut, float now)
    {
        if (_hand >= 0 && !HandDesk.Has(_hand))
        {
            _hand = -1; // The desk takes a hand away without a word when something went wrong in it.
        }
        if (!ReferenceEquals(ship, _ship) || Screen == null)
        {
            Remove();
            if (TennisHall.HidesShip)
            {
                return; // What is made now would stand in the middle of the hall.
            }
            Build(ship);
            Start(isOut);
            Arm.Start(Wanted()); // Nobody has seen how it came there.
            Draw();
        }
        else if (isOut != _isOut)
        {
            Start(isOut);
        }
        if (_hand >= 0)
        {
            BarHands.Hold(_hand, _screen.Root, Bars[_side < 0 ? 0 : 1]);
        }
        else
        {
            Swing();
        }
        if (_isOut)
        {
            PointFromSeat(now);
        }
    }

    /// <summary>You left the ship. What you chose is kept.</summary>
    public static void Remove()
    {
        if (_ship is null)
        {
            return;
        }
        FromSeat.Lost();
        _screen?.Remove();
        _arm?.Remove();
        _screen = null;
        _arm = null;
        _touch = null;
        _ship = null;
        _hand = -1;
        _isOut = _turns = false;
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        Remove();
        _place = _comesTo = ScreenArm.Rest;
    }

    private static HandBar Bar(int side) =>
        new(new Vector3(side * ScreenArm.BarAside, 0f, -ScreenArm.BarBefore), Vector3.up, room: 0.02f, thick: 0.018f, isEitherWay: true);

    private static void Build(SubRoot ship)
    {
        _ship = ship;
        _arm = ModelStock.Make(ScreenArm.Model, ship.transform, "Arm").LitByPlace();
        _arm.Root.name = "HundoBuddyVideoArm";
        _arm.Root.localPosition = ScreenArm.Ceiling;
        _arm.Root.localRotation = Quaternion.Euler(0f, ScreenArm.Facing, 0f);
        _upper = _arm.Find("Link1");
        _lower = _arm.Find("Link2");
        _head = _arm.Find("Head");
        _holds = _arm.Find("ArmHolds");
        _screen = ScreenLook.InShip(_holds);
        var touch = new GameObject("HundoBuddyVideoTouch") { layer = LayerID.Useable };
        touch.transform.SetParent(_screen.Root, false);
        _touch = touch.AddComponent<BoxCollider>();
        _touch.isTrigger = true; // Nobody bumps into it.
        _touch.center = new Vector3(0f, -ScreenArm.CaseBelow, -ScreenArm.CaseBefore);
        _touch.size = new Vector3(0.512f, 0.322f, 2f * ScreenArm.CaseHalf.z);
        touch.AddComponent<ScreenTouch>();
        touch.SetActive(false);
    }

    private static void Draw()
    {
        _upper.localRotation = Quaternion.Euler(0f, Pose.Shoulder, 0f);
        _lower.localRotation = Quaternion.Euler(0f, Pose.Elbow, 0f);
        _head.localRotation = Quaternion.Euler(0f, Pose.Pan, 0f);
        _holds.localRotation = Quaternion.Euler(-Pose.Down, 0f, 0f);
    }

    // ---------- Where it belongs ----------

    private static void Start(bool isOut)
    {
        _isOut = isOut;
        _touch.gameObject.SetActive(isOut);
        FromSeat.Lost();
        Arm.Start(Pose);
        if (isOut)
        {
            GoTo(_comesTo);
        }
    }

    private static void GoTo(int place)
    {
        _place = place;
        _turns = false;
        Arm.Start(Pose);
        if (place != ScreenArm.Away)
        {
            _comesTo = place;
            _reader = TurnsToYou && ShipLife.EyesIn(_ship, out Vector3 eyes) && ScreenMoves.IsReader(Picture, eyes) ? eyes
                : place == Pulled ? _reader : ScreenArm.Places[place].Eyes;
        }
    }

    /// <summary>The place for sitting and standing suits both without that.</summary>
    private static bool TurnsToYou => _place is not (ScreenArm.Away or ScreenArm.Both);

    private static Vector3 Picture => _place == Pulled ? _pulledTo : ScreenArm.PictureOf(_place, isMonitor: !XRSettings.enabled);

    private static ArmPose Wanted() =>
        !_isOut || _place == ScreenArm.Away ? ScreenArm.Folded
            : ScreenArm.Towards(Picture, _reader, _place == Pulled ? Pose.Shoulder : float.NaN);

    /// <summary>By itself: to where it belongs, and round after its reader.</summary>
    private static void Swing()
    {
        if (!_isOut && ScreenMoves.Apart(Pose, ScreenArm.Folded) == 0f)
        {
            return; // As it is most of the time.
        }
        bool hasEyes = ShipLife.EyesIn(_ship, out Vector3 eyes);
        if (_isOut && TurnsToYou && hasEyes && ScreenMoves.IsReader(Picture, eyes))
        {
            // Not with every move of the head, or the picture would never be still. Once it turns, it does until it is there.
            _turns = _turns ? ScreenMoves.Apart(Pose, Wanted()) > 1f : ScreenMoves.Off(Picture, _reader, eyes) > _turnsAt;
            if (_turns)
            {
                _reader = eyes;
            }
        }
        if (Arm.Step(Wanted(), hasEyes ? eyes : ScreenArm.Pilot, Time.deltaTime))
        {
            Draw();
        }
    }

    // ---------- The laser and a click ----------

    /// <summary>Says what a click would do. Every frame while it is pointed at.</summary>
    internal static void Offer()
    {
        if (!MayStep)
        {
            return;
        }
        HandReticle.main.SetIcon(HandReticle.IconType.Interact);
        HandReticle.main.SetText(HandReticle.TextType.Hand, Hints[ScreenArm.After(_place)], false, GameInput.Button.LeftHand);
        HandReticle.main.SetText(HandReticle.TextType.HandSubscript, "", false);
    }

    /// <summary>To the next place.</summary>
    internal static void Step()
    {
        if (MayStep)
        {
            SoundStock.Play(SoundStock.Button, _screen.Middle, 0.6f);
            GoTo(ScreenArm.After(_place));
        }
    }

    private static bool MayStep => _isOut && _hand < 0 && Screen != null;

    /// <summary>At the wheel the game looks for nothing you could use, so there the screen hears from neither of them.</summary>
    private static void PointFromSeat(float now)
    {
        bool hasRig = FromSeat.HasRig(now);
        if (!MayStep || RadioPanel.OnButton || !SeatPress.MayPoint(_ship, hasRig) || !IsPointedAt(hasRig))
        {
            FromSeat.Lost();
            return;
        }
        if (hasRig)
        {
            HelmButtons.OnSomethingElse(); // The right trigger is also the switch for the ship's lights.
        }
        Offer();
        if (FromSeat.Comes(hasRig, now))
        {
            Step();
        }
    }

    private static bool IsPointedAt(bool hasRig)
    {
        Transform aim = hasRig ? PointerInput.Aim() : MainCamera.camera ? MainCamera.camera.transform : null;
        if (!aim)
        {
            return false;
        }
        if (_touch.Raycast(new Ray(aim.position, aim.forward), out _, Reach))
        {
            return true;
        }
        Transform ship = _ship.transform;
        return !XRSettings.enabled && ScreenMoves.LooksAside(ship.InverseTransformPoint(aim.position),
            ship.InverseTransformDirection(aim.forward), ship.InverseTransformPoint(_screen.Middle));
    }

    // ---------- In a hand ----------

    /// <summary>Both bars. Only one hand can have the screen.</summary>
    private sealed class Handle : Grab, IAtTheHelm
    {
        public override int Rank => HandDesk.Control;

        public override bool Ready(Player player) => (_isOut || _hand >= 0) && Screen != null && !_ship.subDestroyed;

        public override float Distance(int hand, HandPlace at)
        {
            if (_hand >= 0)
            {
                return float.MaxValue; // The other hand has it.
            }
            Vector3 palm = InShip(at);
            float miss = Nearest(palm, out _);
            return miss <= SpotZone.AtHelm(palm, _touches, _reach) ? miss : float.MaxValue;
        }

        public override string Hint(int hand, out string key)
        {
            key = "video-screen";
            return "Close your grip to move the screen,\nor point and pull the trigger.";
        }

        public override bool Take(int hand, HandPlace at)
        {
            Vector3 palm = InShip(at);
            Nearest(palm, out _side);
            _offset = palm - ScreenMoves.BarAt(Pose, _side);
            _hand = hand;
            return true;
        }

        public override bool Hold(int hand, HandPlace at)
        {
            Vector3 bar = InShip(at) - _offset;
            if (!ShipLife.EyesIn(_ship, out Vector3 eyes))
            {
                eyes = _reader;
            }
            ArmPose wanted = ScreenArm.Towards(ScreenMoves.Pulled(bar, _side, eyes), eyes, Pose.Shoulder);
            ArmPose next = ScreenMoves.Follow(Pose, wanted, Time.deltaTime, _lag, _fastest);
            if (ScreenSwing.MayGo(Pose, next, eyes))
            {
                Arm.Start(next); // From here it goes on when the hand opens.
                Draw();
            }
            // There it stays, whatever happens to the hand.
            _reader = eyes;
            _pulledTo = ScreenArm.PictureAt(Pose);
            _place = _comesTo = Pulled;
            if (ScreenMoves.Miss(bar, ScreenMoves.BarAt(Pose, _side)) > _slips)
            {
                LetGo(hand, opened: true);
                return false;
            }
            return true;
        }

        public override void LetGo(int hand, bool opened) => _hand = -1;

        private static float Nearest(Vector3 palm, out int side)
        {
            float left = ScreenMoves.Miss(palm, ScreenMoves.BarAt(Pose, -1)), right = ScreenMoves.Miss(palm, ScreenMoves.BarAt(Pose, 1));
            side = left <= right ? -1 : 1;
            return Math.Min(left, right);
        }

        private static Vector3 InShip(HandPlace at) => _ship.transform.InverseTransformPoint(at.Palm);
    }
}

/// <summary>The front of the screen at the helm, for the laser and for the crosshair on a monitor.</summary>
internal sealed class ScreenTouch : MonoBehaviour, IHandTarget
{
    private static readonly HookGuard Guard = new("the video screen at the helm");

    public void OnHandHover(GUIHand hand)
    {
        if (Guard.On && hand.IsFreeToInteract())
        {
            HelmScreen.Offer();
        }
    }

    public void OnHandClick(GUIHand hand)
    {
        if (!Guard.On || !hand.IsFreeToInteract())
        {
            return;
        }
        try
        {
            HelmScreen.Step();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }
}
