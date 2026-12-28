using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The wheel of the lower dive hatch, from inside: take hold with one hand or both, turn it, and out you go.
///
/// The end is the hatch's own click, the same as with the laser. So the game lets you out the way it always does, and
/// ShipLadders keeps your view and your tool as it does for every hatch. Until then nothing has happened, so letting go
/// halfway costs nothing. It doesn't matter which way you turn.
///
/// The wheel lies near the floor, half a metre below hanging hands and out of reach of anyone who plays sitting down.
/// So a hand in the air above it takes hold as well, up to a little below your eyes (see ShipSpot). Turning means moving
/// it in a circle, or only turning the wrist (see HatchTurn).
/// </summary>
internal sealed class HatchSpot : ShipSpot
{
    private const float WalkedOff = 0.6f; // Metres.
    private const float Passing = 1f;     // Metres per second. Who runs past closes a hand for something else.
    private const string Way = "cyclops_outerhatch_out", Bone = "hatch_handle";

    // Metres, in the ship's axes. How far beside the rim a hand may be, how high and low with the usual eyes, and how high
    // with any: the bridge is above that.
    private static float _beside = 0.4f, _top = -4.85f, _bottom = -6.1f, _highest = -3.6f;

    private readonly CinematicModeTrigger _trigger;
    private readonly SubRoot _ship;
    private readonly ConfigEntry<bool> _on;
    private readonly HatchWheel.Wheel _wheel;
    private readonly HatchTurn _turn = new();
    private Vector3 _from;
    private readonly Vector3[] _took = new Vector3[2];
    private readonly Quaternion[] _wrist = new Quaternion[2]; // In the room you play in, so the stick doesn't turn it.

    private HatchSpot(CinematicModeTrigger trigger, HatchWheel.Wheel wheel, SubRoot ship, ConfigEntry<bool> on) : base(trigger)
    {
        _trigger = trigger;
        _wheel = wheel;
        _ship = ship;
        _on = on;
    }

    public static void Add(SubRoot ship, List<ShipSpot> spots, ConfigEntry<bool> on)
    {
        CinematicModeTrigger trigger = Find(ship);
        HatchWheel.Wheel wheel = trigger ? HatchWheel.Of(ship) : null;
        if (wheel == null)
        {
            Plugin.LogOnce("hatch-wheel", "The wheel of the Cyclops's dive hatch wasn't found, so it can't be turned by hand. Clicking on the hatch still works.");
            return;
        }
        spots.Add(new HatchSpot(trigger, wheel, ship, on));
    }

    /// <summary>What you click on to leave through the lower hatch.</summary>
    internal static CinematicModeTrigger Find(SubRoot ship)
    {
        foreach (CinematicModeTrigger trigger in ship.GetComponentsInChildren<CinematicModeTrigger>(true))
        {
            if (trigger.cinematicController && trigger.cinematicController.playerViewAnimationName == Way)
            {
                return trigger;
            }
        }
        return null;
    }

    /// <summary>The bone that carries the wheel you see.</summary>
    internal static Transform FindBone(CinematicModeTrigger trigger)
    {
        foreach (Transform bone in trigger.cinematicController.GetComponentsInChildren<Transform>(true))
        {
            if (bone.name == Bone)
            {
                return bone;
            }
        }
        return null;
    }

    public override string Name => "dive hatch";

    public override float TellsWithin => 0.25f;

    public override string Hint(int hand, out string key)
    {
        key = "dive-hatch";
        return "Close your grip and turn," + OrPoint;
    }

    public override string Doing(int hand, out string key)
    {
        key = "dive-hatch-turn";
        return "Turn it, like a wheel.";
    }

    /// <summary>How high above the wheel a hand still has it.</summary>
    internal static float TopFor(float eyes) => SpotZone.Top(_top, eyes, SpotZone.Under, _highest);

    /// <summary>How far a palm is beside the wheel's rim, for somebody with their eyes this high.</summary>
    internal static float Reach(Vector3 palm, Vector3 middle, float eyes) =>
        SpotZone.OverWheel(palm - middle, palm.y, _beside, _bottom, TopFor(eyes));

    public override float Distance(Vector3 palm) => Reach(palm, _wheel.Middle, Eyes.y);

    public override float Outside(Vector3 palm) =>
        SpotZone.OutsideWheel(palm - _wheel.Middle, palm.y, _beside, _bottom, TopFor(Eyes.y));

    // Once it opens, you are on your way out.
    public override bool Ready(int hand) =>
        _on.Value && _trigger.isActiveAndEnabled && !_wheel.Opening(Time.unscaledTime) && Pace < Passing && !IsForTheBelt(hand);

    /// <summary>
    /// Standing over a hatch, your hip is above it too. A hand that a tool on your belt is offered to is there for that.
    /// </summary>
    internal static bool IsForTheBelt(int hand) => hand == 1 && RightFist.MayClose;

    public override bool Shared(int hand) => true;

    public override bool Take(int hand, Vector3 palm)
    {
        if (_turn.Hands == 0)
        {
            _from = Here(_ship.transform);
            _turn.Start(_wheel.Turned);
        }
        _took[hand] = palm;
        _turn.Take(hand, palm);
        TryWrist(hand, out _wrist[hand]);
        return true;
    }

    private static bool TryWrist(int hand, out Quaternion inRoom)
    {
        Transform room = HelmWheelHands.Room;
        bool there = HelmWheelHands.TryWrist(hand, out _, out Quaternion turn) && room;
        inRoom = there ? Quaternion.Inverse(room.rotation) * turn : Quaternion.identity;
        return there;
    }

    /// <summary>How far the wrist turned since the last time, seen from above.</summary>
    private float Twisted(int hand)
    {
        Quaternion was = _wrist[hand];
        if (!TryWrist(hand, out Quaternion now))
        {
            return 0f;
        }
        _wrist[hand] = now;
        return HatchTurn.Twist(now * Quaternion.Inverse(was), Time.unscaledDeltaTime);
    }

    public override bool Hold(int hand, Vector3 palm, Vector3 pulled)
    {
        float now = Time.unscaledTime;
        if (_turn.Hands == 0 || HandReach.AlongFloor(Here(_ship.transform), _from) > WalkedOff)
        {
            _turn.LetGo(hand); // Also the one that is left after the other hand opened the hatch.
            if (_turn.Hands == 0 && !_wheel.Opening(now))
            {
                Note(hand, "walked off");
            }
            return false;
        }
        // From where it took hold and how far the arm moved, so walking with the stick doesn't turn the wheel.
        switch (_turn.Move(hand, _took[hand] + pulled, Twisted(hand)))
        {
            case HatchTurn.Feel.Click:
                Haptics.Buzz((Haptics.Hand)hand, 0.03f, 130f, 0.45f);
                break;
            case HatchTurn.Feel.Open:
                _turn.LetGoAll();
                Haptics.Buzz(Haptics.Hand.Both, 0.12f, 70f, 1f);
                Note(hand, "opened");
                Open(now);
                return false;
        }
        HatchWheel.Turn(_wheel, _turn.Turned, now);
        return true;
    }

    private void Open(float now)
    {
        HatchWheel.Open(_wheel, now);
        _trigger.OnHandClick(Player.main.guiHand);
        // The game doesn't let you go while you are using a tool.
        if (!_trigger.cinematicController.cinematicModeActive && Player.main.currentSub == _ship)
        {
            RefusedPress.Buzz();
        }
    }

    public override void LetGo(int hand, Vector3 palm, bool opened)
    {
        _turn.LetGo(hand);
        Note(hand, $"let go at {_turn.Furthest:F0} of {HatchTurn.Needed:F0} degrees");
    }
}

/// <summary>
/// How far the wheel is turned by the hands on it. Plain sums, in the ship's axes.
///
/// Nobody in the air above a wheel moves around its real middle, and a hand that closes a little early is still on its
/// way when it takes hold. So there is no middle here at all. Each hand drags a point behind it on a short leash, and
/// what counts is how far the way it drags has turned: a circle is a circle wherever it is. A straight pull, a tremble
/// and a hand that goes back and forth turn nothing.
///
/// Most people turn a small wheel by turning the wrist, and the palm hardly moves then. So that counts as well,
/// whichever of the two got further. Two hands share it, so nothing jumps when one joins or lets go, and one hand can do
/// it in two goes.
/// </summary>
internal sealed class HatchTurn
{
    public enum Feel
    {
        Nothing,
        /// <summary>Another tooth of the lock.</summary>
        Click,
        /// <summary>That was enough: the hatch opens.</summary>
        Open,
    }

    /// <summary>Metres from the middle of the wheel to its rim.</summary>
    internal const float Rim = 0.27f;

    private const float Leash = 0.06f;        // Metres. A hand that only trembles or sways stays within it.
    private const float Leap = 0.15f;         // Metres in one frame, more than the leash: the stick turned you, not the wheel.
    private const float FastestTwist = 1000f; // Degrees per second. Faster than that, the view was recentred.

    // Degrees, and the teeth of the lock. A hand has moved round by about 20 more when its way is clear, so it comes to a
    // hundred: as far as an arm gets in one go, also beside your knees on a chair.
    private static float _needed = 75f, _tooth = 15f;

    private sealed class Hold
    {
        public bool On, Drags;
        public Vector3 Behind;             // The point on the leash.
        public float Way;                  // Where the hand is from there, in degrees.
        public float Round, Wrist, Added;  // Degrees since it took hold, both ways of turning, and what of that counted.
    }

    private readonly Hold[] _holds = { new(), new() };
    private float _least, _most;

    public int Hands => (_holds[0].On ? 1 : 0) + (_holds[1].On ? 1 : 0);

    /// <summary>Degrees, either way.</summary>
    public float Turned { get; private set; }

    /// <summary>
    /// The furthest it was turned in one go, in degrees. Which way doesn't matter, nor where that began: the last bit of
    /// the hand's way to the wheel may have been a turn too.
    /// </summary>
    public float Furthest => Math.Max(Turned - _least, _most - Turned);

    internal static float Needed => _needed;

    /// <summary>The first hand takes hold of a wheel that is still turned this far.</summary>
    public void Start(float turned)
    {
        Turned = turned;
        _least = Math.Min(0f, turned);
        _most = Math.Max(0f, turned);
    }

    public void Take(int hand, Vector3 palm)
    {
        Hold hold = _holds[hand];
        hold.On = true;
        hold.Drags = false;
        hold.Behind = palm;
        hold.Round = hold.Wrist = hold.Added = 0f;
    }

    /// <summary>Every frame for each hand that has hold.</summary>
    /// <param name="twisted">How far the wrist turned since the last frame, in degrees.</param>
    public Feel Move(int hand, Vector3 palm, float twisted = 0f)
    {
        Hold hold = _holds[hand];
        if (!hold.On)
        {
            return Feel.Nothing;
        }
        Vector3 off = palm - hold.Behind;
        off.y = 0f;
        float far = off.magnitude, before = Turned;
        if (far > Leash + Leap)
        {
            hold.Drags = false;
            hold.Behind = palm;
        }
        else if (far > Leash)
        {
            float way = (float)(Math.Atan2(off.x, off.z) * 180 / Math.PI);
            hold.Round += hold.Drags ? Bend(hold.Way, way) : 0f;
            hold.Way = way;
            hold.Drags = true;
            hold.Behind = palm - off * (Leash / far);
        }
        hold.Wrist += twisted;
        float counts = Together(hold.Round, hold.Wrist);
        Turned += (counts - hold.Added) / Hands;
        hold.Added = counts;
        _least = Math.Min(_least, Turned);
        _most = Math.Max(_most, Turned);
        return Furthest >= _needed ? Feel.Open : Tooth(before) != Tooth(Turned) ? Feel.Click : Feel.Nothing;
    }

    public void LetGo(int hand) => _holds[hand].On = false;

    public void LetGoAll() => _holds[0].On = _holds[1].On = false;

    /// <summary>The tooth the lock is at. A click is heard whenever it changes.</summary>
    internal static int Tooth(float turned) => (int)Math.Round(turned / _tooth);

    /// <summary>
    /// How far a way has turned, in degrees that grow clockwise as you look down on it. Going back where it came from is
    /// no turn.
    /// </summary>
    internal static float Bend(float was, float now)
    {
        float turned = Mathf.DeltaAngle(was, now);
        return turned > 90f ? turned - 180f : turned < -90f ? turned + 180f : turned;
    }

    /// <summary>How far a wrist turns something that lies flat, the same way round. 0 when no wrist turns that fast.</summary>
    internal static float Twist(Quaternion turn, float seconds)
    {
        float degrees = Mathf.DeltaAngle(0f, (float)(2 * Math.Atan2(turn.y, turn.w) * 180 / Math.PI));
        return Math.Abs(degrees) > FastestTwist * seconds ? 0f : degrees;
    }

    /// <summary>What two ways of turning come to: the one that got further. When they go against each other, what is left.</summary>
    internal static float Together(float round, float wrist) =>
        Math.Max(0f, Math.Max(round, wrist)) + Math.Min(0f, Math.Min(round, wrist));
}
