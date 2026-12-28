using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>What was asked for with a button or a stick in this picture.</summary>
internal struct HandWishes
{
    public bool WantsLineUp, WantsLowOrHigh, WantsNextCue;
    /// <summary>-1 to the left, 1 to the right: 30 degrees in a blink.</summary>
    public int Turn;
    /// <summary>-1 or 1: the eyes 5 cm lower or higher.</summary>
    public int Lean;
    /// <summary>The cue hand points somewhere and its trigger was pulled: a pocket is called, or a colour named.</summary>
    public bool WantsCall;
    /// <summary>The stick of the bridge hand, for walking. Zero while the bridge stands.</summary>
    public Vector2 Walk;
}

/// <summary>
/// Turns held buttons into wishes, each once. What is held while the bridge stands or a menu is open counts for nothing,
/// also when it is still held afterwards: it was meant for something else.
/// </summary>
internal sealed class PoolButtons
{
    private static float _push = 0.7f, _back = 0.3f; // A stick counts from the first on, and again once it was below the second.
    private static float _short = 0.4f;              // Seconds. Whoever holds the upper button for longer wants the panel or the menu.

    private bool _trigger, _lower, _otherLower, _isPushed, _upper;
    private float _upperFor;

    public void Restart()
    {
        _trigger = _lower = _otherLower = _isPushed = _upper = true;
        _upperFor = float.PositiveInfinity;
    }

    /// <param name="isFree">No bridge stands, no menu is open: buttons are wishes.</param>
    /// <param name="isCalm">Only what nobody does by accident. Turning with the stick also moved the eyes up and down, and a
    /// short touch of Y or B took another cue. The panel has both.</param>
    public void Step(in HallHands.Reading cue, in HallHands.Reading other, bool isFree, bool isCalm, float seconds, out HandWishes wishes)
    {
        wishes = default;
        Vector2 stick = cue.Stick;
        float across = Mathf.Abs(stick.x), along = Mathf.Abs(stick.y), most = Mathf.Max(across, along);
        bool pushes = most > _push && !_isPushed;
        _isPushed = pushes || (_isPushed && most > _back);
        bool isUpper = cue.Upper || (_upper && !cue.IsSeen), isLetGo = _upper && !isUpper; // Out of sight, a button isn't let go.
        _upperFor = !isFree || !cue.IsSeen ? float.PositiveInfinity : !isUpper ? _upperFor : _upper ? _upperFor + seconds : 0f;
        if (isFree)
        {
            wishes.WantsCall = cue.Trigger && !_trigger;
            wishes.WantsLineUp = cue.Lower && !_lower;
            wishes.WantsLowOrHigh = other.Lower && !_otherLower;
            wishes.WantsNextCue = !isCalm && isLetGo && _upperFor < _short;
            wishes.Turn = pushes && across >= along ? stick.x > 0f ? 1 : -1 : 0;
            wishes.Lean = !isCalm && pushes && across < along ? stick.y > 0f ? 1 : -1 : 0;
            wishes.Walk = other.Stick;
        }
        (_trigger, _lower, _otherLower, _upper) = (cue.Trigger, cue.Lower, other.Lower, isUpper);
    }
}

/// <summary>One short buzz.</summary>
internal struct HandPulse
{
    public float Seconds, Hertz, Strength;
}

/// <summary>
/// Reads both controllers for the pool, once for each picture, just before it is drawn: the counterpart of TennisHands.
/// Which hand has the cue is whichever took it from the wall.
/// </summary>
internal static class PoolHands
{
    private const float Smooth = 140f, Coarse = 55f, Weak = 40f; // Hertz.
    private const float CuffUnder = 0.016f, CuffBehind = 0.055f; // Metres from the palm of the open glove to its wrist, see art/kit/grips.py.
    private static float _butt = 0.30f;              // Metres from the fist to the end of the cue.
    private static double _longestLead = 0.1;        // Seconds. Nothing guesses further ahead than that and is still right.

    private static readonly PoolButtons Buttons = new();
    private static readonly HandThere Other = new();
    private static readonly OtherHandTake Taker = new();
    private static bool _isLeft;
    private static Vector3 _press;

    /// <summary>The cue is in the left hand. Setting it starts everything new.</summary>
    public static bool IsLeft
    {
        get => _isLeft;
        set
        {
            _isLeft = value;
            Restart();
        }
    }

    /// <summary>
    /// The bridge hand's controller hasn't been seen for two seconds: then the panel offers "One hand", and the butt of the
    /// cue presses it.
    /// </summary>
    public static bool IsBridgeHandGone => !Other.IsThere;

    /// <summary>What the bridge hand wants at the other fist, as of the last <see cref="Read"/>. On a cue the hands are far apart.</summary>
    public static HandWish Wish { get; private set; }

    /// <summary>What presses the panel: the bridge hand's fingertip, or the butt of the cue when there is only one controller.</summary>
    public static Vector3 PressPoint => _press;

    /// <summary>Both hands and all buttons of this picture.</summary>
    /// <param name="isPlanted">Then only the triggers, the grips and the menu count: a tight hand presses buttons.</param>
    /// <param name="isCalm">See <see cref="PoolButtons.Step"/>.</param>
    public static void Read(in HallFrame frame, bool isPlanted, bool isCalm, out CueInput input, out HandWishes wishes)
    {
        int hand = _isLeft ? 0 : 1;
        HallHands.Read(hand, out HallHands.Reading cue);
        HallHands.Read(1 - hand, out HallHands.Reading other);
        bool isThere = HallStand.TryToTable(out ToTable way);
        if (!isThere)
        {
            cue.IsSeen = other.IsSeen = false; // Nobody knows where the hands are in the table's axes.
        }
        HallHands.Fist(hand, out Vector3 fist, out Vector3 along, out _, out _);
        HallHands.Fist(1 - hand, out _, out _, out Vector3 palm, out Vector3 fingerTip);
        Fill(frame, cue, other, way, fist, along, palm, out input);
        input.Wrist = PoolAxes.ToTable(way.Point(other.Place + other.Way * WristOf(palm, fingerTip, !_isLeft)));
        input.Side = _isLeft ? 1 : -1;
        input.IsReady = isThere && frame.IsLocked && HallStand.IsHeld;
        if (HallStand.TryEyes(out Vector3 eyes, out Quaternion look))
        {
            input.Eyes = PoolAxes.ToTable(eyes);
            input.Look = PoolAxes.ToTable(look * new Vector3(0f, 0f, 1f));
        }
        float apart = cue.IsSeen && other.IsSeen ? (float)(input.Bridge - input.Grip).Len : float.NaN;
        Wish = Taker.Step(frame.Shown, apart, Mathf.Max(cue.Speed.magnitude, other.Speed.magnitude), other.Grip, input.IsReady);
        Other.Step(other.IsSeen, frame.Seconds);
        Buttons.Step(cue, other, input.IsReady && !isPlanted, isCalm, frame.Seconds, out wishes);
        if (Other.IsThere ? other.IsSeen : cue.IsSeen) // Out of sight for a moment, the finger stays where it was.
        {
            _press = Other.IsThere ? way.Point(other.Place + other.Way * fingerTip) : way.Point(cue.Place + cue.Way * (fist - along * _butt));
        }
    }

    /// <summary>Where the wrist of the open glove is, in the axes of the controller. The free hand is drawn like that: see PoolLook.</summary>
    internal static Vector3 WristOf(Vector3 palm, Vector3 fingerTip, bool isLeft)
    {
        Vector3 up = BatGrip.Palm(isLeft);
        return palm - up * CuffUnder - TennisLook.Fingers(up, fingerTip - palm, !isLeft, Vector3.forward) * CuffBehind;
    }

    /// <summary>The places of both hands in the axes of the table. All of a controller's own places are in its own axes.</summary>
    internal static void Fill(in HallFrame frame, in HallHands.Reading cue, in HallHands.Reading other, in ToTable way, Vector3 fist, Vector3 along,
        Vector3 palm, out CueInput input)
    {
        Vector3 toFist = cue.Way * fist;
        double lead = frame.Shown - frame.Now;
        bool isMeasured = lead > 0 && lead <= _longestLead && cue.Measured != cue.Place; // The same place: nothing was guessed, or nobody can say.
        input = new CueInput
        {
            Shown = frame.Shown, Seconds = frame.Seconds, IsNewPath = frame.IsNewPath,
            Grip = PoolAxes.ToTable(way.Point(cue.Place + toFist)),
            Alone = PoolAxes.ToTable(way.Direction(cue.Way * along)),
            GripNow = PoolAxes.ToTable(way.Point(cue.Measured + toFist)),
            Lead = isMeasured ? lead : 0,
            Bridge = PoolAxes.ToTable(way.Point(other.Place + other.Way * palm)),
            IsCueSeen = cue.IsSeen, IsBridgeSeen = other.IsSeen,
            IsPlantHeld = other.IsSeen && other.Trigger, IsHighHeld = other.IsSeen && other.Grip,
            IsTriggerHeld = cue.IsSeen && cue.Trigger, IsGripHeld = cue.IsSeen && cue.Grip,
            Look = new V3(1, 0, 0),
        };
    }

    /// <summary>The bridge hand and the cue hand buzz as the stroke says.</summary>
    /// <param name="speed">m/s of the strike or of the touch.</param>
    /// <param name="strength">The setting.</param>
    public static void Buzz(CueFeel feel, double speed, bool isMiscue, float strength)
    {
        if (feel == CueFeel.None || !(strength > 0f))
        {
            return;
        }
        Pulses(feel, speed, isMiscue, out HandPulse cue, out HandPulse bridge);
        Play(cue, _isLeft, strength);
        Play(bridge, !_isLeft, strength);
    }

    /// <summary>What each hand feels. The strongest of several: a new pulse ends the one before it.</summary>
    internal static void Pulses(CueFeel feel, double speed, bool isMiscue, out HandPulse cue, out HandPulse bridge)
    {
        cue = bridge = default;
        if ((feel & CueFeel.Leans) != 0)
        {
            cue = bridge = Pulse(0.4f, Coarse, 1f);
        }
        else if ((feel & CueFeel.Struck) != 0 && isMiscue)
        {
            cue = Pulse(0.025f, Coarse, 0.8f);
            bridge = Pulse(0.010f, Coarse, 0.4f);
        }
        else if ((feel & (CueFeel.Struck | CueFeel.Touched)) != 0)
        {
            float hard = Mathf.Lerp(0.3f, 1f, ((float)speed - 0.5f) / 5.5f) * ((feel & CueFeel.Struck) != 0 ? 1f : 0.6f); // Pushed along, it only trembles.
            cue = Pulse(0.012f, Smooth, hard);
            bridge = Pulse(0.006f, Smooth, 0.5f * hard);
        }
        else if ((feel & CueFeel.Planted) != 0)
        {
            cue = Pulse(0.008f, Smooth, 0.3f);
            bridge = Pulse(0.012f, Smooth, 0.5f);
        }
        else if ((feel & CueFeel.WentAway) != 0)
        {
            bridge = Pulse(0.030f, Coarse, 0.4f);
        }
        else if ((feel & CueFeel.Refused) != 0)
        {
            HandPulse no = Pulse(0.020f, Weak, 0.15f);
            (cue, bridge) = (feel & CueFeel.RestCame) != 0 ? (no, default(HandPulse)) : (default(HandPulse), no);
        }
        else if ((feel & CueFeel.Slid) != 0)
        {
            bridge = Pulse(0.004f, Smooth, 0.1f);
        }
    }

    private static HandPulse Pulse(float seconds, float hertz, float strength) => new() { Seconds = seconds, Hertz = hertz, Strength = strength };

    private static void Play(in HandPulse pulse, bool isLeft, float strength)
    {
        if (pulse.Strength > 0f)
        {
            Haptics.Now(isLeft ? Haptics.Hand.Left : Haptics.Hand.Right, pulse.Seconds, pulse.Hertz, Mathf.Clamp01(pulse.Strength * strength));
        }
    }

    /// <summary>A soft tick in both hands: it is your turn.</summary>
    public static void BuzzTurn(float strength)
    {
        if (strength > 0f)
        {
            Haptics.Buzz(Haptics.Hand.Both, 0.015f, Smooth, Mathf.Clamp01(0.3f * strength));
        }
    }

    /// <summary>The hand has another cue.</summary>
    public static void BuzzCue(float strength) => Play(Pulse(0.012f, Smooth, 0.5f), _isLeft, strength);

    public static void Restart()
    {
        Buttons.Restart();
        Taker.Restart();
        Wish = HandWish.None;
        HallHands.Read(_isLeft ? 1 : 0, out HallHands.Reading other);
        Other.Restart(other.IsSeen);
    }
}
