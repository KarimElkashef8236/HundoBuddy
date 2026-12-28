using System;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// Where the bat and the free hand are, and what their buttons say. The hub reads this once for each picture, just before
/// it is drawn, and everything uses that one reading: what you see is what strikes the ball.
/// </summary>
internal static class TennisHands
{
    private static readonly PalmPath Palm = new();
    private static readonly HandThere Free = new();
    private static readonly MenuHold MenuButton = new();
    private static readonly GripTuning Tuning = new();

    private static readonly OtherHandTake Other = new();

    private static bool _isLeft, _isTuning, _hasStarted, _trigger, _triggerWent, _menuWent;
    private static bool _isFreeStale, _isBatStale; // What that hand holds was closed before it became this hand.
    private static HandWish _wish;
    private static BatGrip _fist = BatGrip.Start(false), _start = _fist, _grip = _start; // In a fist, as it starts, and as it is.
    private static bool _isPen;
    private const string PenMark = " pen";
    private static double _readAt;
    private static int _frame;
    private static Vector3 _press;
    private static string _driver;

    /// <summary>
    /// Whether both controllers can be read, and at least one button that opens the game's menu. Asked again each time
    /// somebody takes a bat, because SteamVR may still be loading the first time.
    /// </summary>
    public static bool Resolve() => TennisSteam.Ready();

    /// <summary>Which hand has the bat. Setting it puts the bat into the fist as it sits at first, without any tuning.</summary>
    public static bool IsLeft
    {
        get => _isLeft;
        set
        {
            _isLeft = value;
            _hasStarted = true;
            _fist = BatGrip.Start(value);
            _isPen = false;
            string from = "the usual place, because SteamVR doesn't know a better one";
            try
            {
                if (Resolve() && TennisSteam.TryFist(value, out Vector3 fist, out Vector3 thumb))
                {
                    from = BatGrip.TryFrom(fist, thumb, value, out _fist) ? "SteamVR's place for a fist"
                        : $"the usual place, because SteamVR's fist is at {fist:0.000} towards {thumb:0.00}";
                }
            }
            catch (Exception e)
            {
                Plugin.LogOnce("tennis-fist", $"SteamVR couldn't be asked how a hand holds this controller. {e}");
            }
            _grip = _start = _fist;
            Plugin.Log.LogInfo($"Table tennis with {Driver}: the bat is in the {(value ? "left" : "right")} hand, at {from}.");
            Restart();
            _isFreeStale = _isBatStale = true;
        }
    }

    /// <summary>How the bat sits, as text for the file. Text that isn't a grip leaves everything as it is.</summary>
    internal static string Grip
    {
        get => _grip + (_isPen ? PenMark : "");
        set
        {
            bool isPen = value != null && value.EndsWith(PenMark, StringComparison.Ordinal);
            BatGrip start = isPen ? _fist.AsPen(_isLeft) : _fist;
            if (BatGrip.TryParse(isPen ? value.Substring(0, value.Length - PenMark.Length) : value, start, out BatGrip grip))
            {
                _grip = grip;
                _start = start;
                _isPen = isPen;
            }
        }
    }

    /// <summary>The bat is held like a pen. Setting it puts the bat there as it sits at first.</summary>
    public static bool IsPen
    {
        get => _isPen;
        set
        {
            _isPen = value;
            _grip = _start = value ? _fist.AsPen(_isLeft) : _fist;
            Tuning.Restart(); // What it could take back belongs to the other grip.
        }
    }

    /// <summary>There is a second controller. Away for a moment doesn't count.</summary>
    public static bool HasFreeHand => Free.IsThere;

    /// <summary>Then the panel stands on the bat's side, and the end of its handle presses.</summary>
    public static bool DoesBatPress => !Free.IsThere;

    /// <summary>The free hand's trigger went down with the last picture. True for one frame.</summary>
    public static bool FreeTriggerDown => _triggerWent && IsNew;

    /// <summary>What the free hand wants at the bat's handle. True for one frame.</summary>
    internal static HandWish Wish => IsNew ? _wish : HandWish.None;

    /// <summary>
    /// The trigger of the hand that presses the panel is pulled right now, whatever it means. The other one is often held
    /// all the time, together with the bat.
    /// </summary>
    internal static bool IsTriggerDown => IsPulled(DoesBatPress ? BatHandOf() : FreeHandOf());

    /// <summary>From 0 to 1: how long Y or B is held already, for the ring on the panel.</summary>
    public static float MenuHeld => MenuButton.Share;

    /// <summary>Y or B was held long enough, or SteamVR's menu button pressed. True for one frame.</summary>
    public static bool MenuDown => _menuWent && IsNew;

    /// <summary>And it was SteamVR's menu button, which nobody presses for anything else.</summary>
    internal static bool IsMenuButton => MenuButton.WasPressed;

    /// <summary>The free hand's stick. x to the right, y ahead.</summary>
    public static Vector2 Stick => Free.IsThere && FreeHandOf().Stick != null ? FreeHandOf().Stick() : Vector2.zero;

    /// <summary>What presses the panel, in the table's axes: the free hand's fingertip, or the end of the bat's handle.</summary>
    public static Vector3 PressPoint => _press;

    internal static bool IsTuning => _isTuning;

    /// <summary>The streaming program and the headset, as a name in the file.</summary>
    public static string Driver
    {
        get
        {
            if (_driver == null)
            {
                try
                {
                    _driver = Resolve() ? TennisSteam.Driver() : null;
                }
                catch (Exception e)
                {
                    Plugin.LogOnce("tennis-driver", $"SteamVR couldn't be asked for its name. {e}");
                    _driver = "unknown";
                }
            }
            return _driver ?? "unknown";
        }
    }

    // Whoever asks in Update sees what the last picture found out, once. If no more pictures come, it is over as well.
    private static bool IsNew => Time.frameCount - _frame <= 1;

    private static TennisSteam.Controller BatHandOf() => TennisSteam.Hands[_isLeft ? 0 : 1];

    private static TennisSteam.Controller FreeHandOf() => TennisSteam.Hands[_isLeft ? 1 : 0];

    private static bool IsPulled(TennisSteam.Controller hand) => hand.IsTracked && hand.Trigger != null && hand.Trigger();

    /// <summary>Nothing from before counts any more: somebody has just taken a bat.</summary>
    internal static void Restart()
    {
        Palm.Restart();
        Free.Restart(FreeHandOf().IsTracked);
        Tuning.Restart();
        Other.Restart();
        _wish = HandWish.None;
        _isTuning = _trigger = _triggerWent = _menuWent = false;
        MenuButton.Step(false, false, false, 0);
        if (!_hasStarted && !TennisStand.HasGuest)
        {
            IsLeft = _isLeft;
        }
    }

    // ---------- Once for each picture ----------

    /// <param name="shown">When the picture will be seen. SteamVR's places are guesses for that moment.</param>
    public static void Read(double now, double shown, ref FrameInput input)
    {
        double seconds = Math.Max(0, now - _readAt);
        _readAt = now;
        _frame = Time.frameCount;
        TennisSteam.Controller bat = BatHandOf(), free = FreeHandOf();
        bool isFreeSeen = free.IsTracked, hasBat = bat.IsTracked;
        bool isGripping = isFreeSeen && HelmWheelInput.Ready() && HelmWheelInput.Closed(_isLeft ? 1 : 0);
        ReadButtons(free, isFreeSeen, isGripping, seconds);
        _wish = HandWish.None;
        if (!TennisStand.TryToTable(out ToTable table) || bat.Place == null || free.Place == null)
        {
            input.Bat.Way = Rot.None; // Somebody may draw it, and a turning of four zeros is an error for Unity.
            return;
        }
        Look(bat, out Vector3 batPlace, out Quaternion batWay, out Vector3 batSpeed, out Vector3 batTurning);
        Look(free, out Vector3 freePlace, out Quaternion freeWay, out _, out _);
        if (_isTuning)
        {
            Quaternion back = BatGrip.Back(batWay);
            _grip = Tuning.Step(_grip, _start, hasBat && isGripping, back * (freePlace - batPlace), back * freeWay);
        }
        Vector3 blade = batWay * _grip.Blade;
        input.Bat = new RawBat
        {
            Place = TennisAxes.ToCourt(table.Point(batPlace + blade)),
            Way = TennisAxes.ToCourt(table.Turn(batWay * _grip.Way)),
            IsValid = hasBat,
            ReportedSpeed = TennisAxes.ToCourt(table.Direction(batSpeed + Vector3.Cross(batTurning, blade))),
            ReportedTurning = TennisAxes.ToCourt(table.Direction(batTurning)),
        };
        _isBatStale &= IsPulled(bat);
        input.BatTrigger = IsPulled(bat) && !_isBatStale && !TennisStand.IsTurning;
        Vector3 palm = ReadPalm(table, freePlace, freeWay, isFreeSeen, shown, ref input.Hand);
        input.Hand.IsGripping = isGripping && !_isTuning && !_isFreeStale;
        // To the whole bat: two controllers touch before the palms are 10 cm apart, so many take it by the blade or by its end.
        float away = hasBat && isFreeSeen ? OtherHandTake.Distance(palm, batPlace + batWay * _grip.HandleEnd, batPlace + blade) : float.NaN;
        float speed = Math.Max(batSpeed.magnitude, (float)input.Hand.Speed.Len);
        _wish = Other.Step(now, away, speed, isGripping, TennisStand.IsLocked && !_isTuning && !TennisStand.IsTurning);
        if (DoesBatPress)
        {
            _press = table.Point(batPlace + batWay * _grip.HandleEnd);
        }
    }

    /// <returns>The palm in SteamVR's axes.</returns>
    private static Vector3 ReadPalm(in ToTable table, Vector3 place, Quaternion way, bool isSeen, double shown, ref FreeHand hand)
    {
        BatGrip fist = BatGrip.Start(!_isLeft); // Its controller lies in the free hand as the other one does.
        Vector3 up = BatGrip.Palm(!_isLeft), thumb = fist.Way * new Vector3(0f, 1f, 0f);
        Quaternion open = way * OpenHand(up, thumb, !_isLeft);
        Vector3 palm = place + way * (fist.Handle - up * TennisNumbers.PalmBehind), tip = TennisNumbers.FingerTip;
        Vector3 at = table.Point(palm);
        if (!isSeen)
        {
            Palm.Restart();
        }
        hand.Palm = TennisAxes.ToCourt(at);
        hand.Up = TennisAxes.ToCourt(table.Direction(way * up));
        hand.Speed = TennisAxes.ToCourt(isSeen ? Palm.Step(shown, at) : Vector3.zero);
        hand.IsTracked = isSeen;
        hand.IsClosed = _trigger;
        _press = table.Point(palm + open * new Vector3(_isLeft ? tip.x : -tip.x, tip.y, tip.z));
        return palm;
    }

    /// <summary>
    /// The open hand's turning in the controller's axes: up out of the palm, ahead along the fingers. So the thumb of a
    /// right hand is on its right side.
    /// </summary>
    internal static Quaternion OpenHand(Vector3 up, Vector3 thumb, bool isLeft) =>
        BatGrip.Facing(up, isLeft ? Vector3.Cross(up, thumb) : Vector3.Cross(thumb, up));

    /// <summary>
    /// For a guest of the hall, who reads the hands himself. Only the button for the game's menu is watched here, as for
    /// the tennis. What holding Y or B does is his business: see HallHands.IsCalled.
    /// </summary>
    internal static void ReadMenu(double now)
    {
        double seconds = Math.Max(0, now - _readAt);
        _readAt = now;
        _frame = Time.frameCount;
        CountMenu(seconds);
    }

    /// <summary>Which hand has a guest's cue: it can't go to the ear for the radio, and the other one can.</summary>
    internal static void Hold(bool isLeft) => _isLeft = isLeft;

    private static void ReadButtons(TennisSteam.Controller free, bool isFreeSeen, bool isGripping, double seconds)
    {
        Free.Step(isFreeSeen, seconds);
        // A hand that has just given the bat away is still closed, and doesn't want a ball with that.
        _isFreeStale &= isGripping || IsPulled(free);
        bool trigger = IsPulled(free) && !_isFreeStale && !TennisStand.IsTurning; // Then it says where you want to stand, and nothing else.
        _triggerWent = trigger && !_trigger;
        _trigger = trigger;
        CountMenu(seconds);
    }

    private static void CountMenu(double seconds)
    {
        bool isHeld = (TennisSteam.Y != null && TennisSteam.Y()) || (TennisSteam.B != null && TennisSteam.B());
        _menuWent = MenuButton.Step(isHeld, TennisSteam.Menu != null && TennisSteam.Menu(), TennisStand.IsLocked, seconds,
            TennisStand.Guest is { IsGripTight: true });
    }

    /// <summary>One controller, for the moment of the picture. BatAhead looks a little further than SteamVR does by itself.</summary>
    internal static void Look(TennisSteam.Controller hand, out Vector3 place, out Quaternion way, out Vector3 speed, out Vector3 turning)
    {
        if (TennisNumbers.BatAhead > 0 && hand.Ahead != null
            && hand.Ahead((float)TennisHub.Lead, out place, out way, out speed, out turning))
        {
            return;
        }
        place = hand.Place();
        way = hand.Way();
        if (way.x == 0f && way.y == 0f && way.z == 0f && way.w == 0f)
        {
            way.w = 1f; // A controller that was never seen yet has no turning at all.
        }
        speed = hand.Speed();
        turning = hand.Turning();
    }

    // ---------- "Bat sits wrong" ----------

    /// <summary>While it is on, the closed grip of the free hand moves the bat in the other one.</summary>
    public static void Tune(bool isOn)
    {
        _isTuning = isOn;
        Tuning.Restart();
    }

    /// <summary>Takes back the last change.</summary>
    public static void TuneUndo() => _grip = Tuning.Undo(_grip);

    /// <summary>The bat sits as it did at first. This can be taken back, too.</summary>
    public static void TuneReset()
    {
        Tuning.Remember(_grip);
        _grip = _start;
    }
}
