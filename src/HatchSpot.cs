using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The wheel of the lower dive hatch, from inside: take hold with one hand or both, turn it half round, and out you go.
///
/// The end is the hatch's own click, the same as with the laser. So the game lets you out the way it always does, and
/// ShipLadders keeps your view and your tool as it does for every hatch. Until then nothing has happened, so letting go
/// halfway costs nothing. It doesn't matter which way you turn.
///
/// The wheel lies near the floor, half a metre below hanging hands and out of reach of anyone who plays sitting down.
/// So a hand above it takes hold as well, and turning means moving in a circle as wide as the wheel, wherever the hand
/// took hold. Whoever does bend down has their hand on the real rim, and then it is the wheel's own circle.
/// </summary>
internal sealed class HatchSpot : HandSpot
{
    private const float WalkedOff = 0.6f; // Metres.
    private const string Way = "cyclops_outerhatch_out", Bone = "hatch_handle";

    // Metres, in the ship's axes. How far beside the rim a hand may be, and how high and low.
    private static float _beside = 0.2f, _top = -4.85f, _bottom = -6.1f;

    private readonly CinematicModeTrigger _trigger;
    private readonly SubRoot _ship;
    private readonly ConfigEntry<bool> _on;
    private readonly HatchWheel.Wheel _wheel;
    private readonly HatchTurn _turn = new();
    private Vector3 _from;
    private readonly Vector3[] _took = new Vector3[2];

    private HatchSpot(CinematicModeTrigger trigger, HatchWheel.Wheel wheel, SubRoot ship, ConfigEntry<bool> on) : base(trigger)
    {
        _trigger = trigger;
        _wheel = wheel;
        _ship = ship;
        _on = on;
    }

    public static void Add(SubRoot ship, List<HandSpot> spots, ConfigEntry<bool> on)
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

    public override float Distance(Vector3 palm) => Reach(palm - _wheel.Middle, palm.y, _beside, _bottom, _top);

    /// <summary>How far a palm is beside the wheel. float.MaxValue when it is too far off, too high or too low.</summary>
    internal static float Reach(Vector3 off, float height, float beside, float bottom, float top)
    {
        off.y = 0f;
        return height < bottom || height > top ? float.MaxValue : HandReach.Within(Math.Max(0f, off.magnitude - HatchTurn.Rim), beside);
    }

    // Once it opens, you are on your way out.
    public override bool Ready(int hand) => _on.Value && _trigger.isActiveAndEnabled && !_wheel.Opening(Time.unscaledTime);

    public override bool Shared(int hand) => true;

    public override bool Take(int hand, Vector3 palm)
    {
        if (_turn.Hands == 0)
        {
            _from = Here(_ship.transform);
            _turn.Start(_wheel.Turned);
        }
        _took[hand] = palm;
        _turn.Take(hand, palm, _wheel.Middle);
        return true;
    }

    public override bool Hold(int hand, Vector3 palm, Vector3 pulled)
    {
        float now = Time.unscaledTime;
        if (_turn.Hands == 0 || HandReach.AlongFloor(Here(_ship.transform), _from) > WalkedOff)
        {
            _turn.LetGo(hand); // Also the one that is left after the other hand opened the hatch.
            return false;
        }
        // From where it took hold and how far the arm moved, so walking with the stick doesn't turn the wheel.
        switch (_turn.Move(hand, _took[hand] + pulled))
        {
            case HatchTurn.Feel.Click:
                Haptics.Buzz((Haptics.Hand)hand, 0.03f, 130f, 0.45f);
                break;
            case HatchTurn.Feel.Open:
                _turn.LetGoAll();
                Haptics.Buzz(Haptics.Hand.Both, 0.12f, 70f, 1f);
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

    public override void LetGo(int hand, Vector3 palm, bool opened) => _turn.LetGo(hand);
}

/// <summary>
/// How far the wheel is turned by the hands on it. Plain sums, in the ship's axes.
///
/// Each hand adds what it moved round the middle, shared between the hands that have hold. So nothing jumps when one
/// joins or lets go, and one hand can do it in two or three goes.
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

    private const float Least = 0.18f, Most = 0.36f; // The circle a hand is taken to move on.
    private const float NoAngle = 0.06f;             // So near the middle, a tremble would be half a turn.

    // Degrees: about half a turn, and the teeth of the lock.
    private static float _needed = 170f, _tooth = 15f;

    private sealed class Hold
    {
        public bool On, Clear;
        public Vector3 Middle;
        public float Angle;
    }

    private readonly Hold[] _holds = { new(), new() };

    public int Hands => (_holds[0].On ? 1 : 0) + (_holds[1].On ? 1 : 0);

    /// <summary>Degrees, either way.</summary>
    public float Turned { get; private set; }

    internal static float Needed => _needed;

    /// <summary>The first hand takes hold of a wheel that is still turned this far.</summary>
    public void Start(float turned) => Turned = turned;

    public void Take(int hand, Vector3 palm, Vector3 middle)
    {
        Hold hold = _holds[hand];
        hold.On = true;
        hold.Middle = MiddleFor(palm, middle);
        hold.Clear = TryAngle(palm - hold.Middle, out hold.Angle);
    }

    /// <summary>
    /// What this hand turns around: the wheel's own middle for a hand near the rim. A hand further in or out gets a
    /// circle of its own that it is on the edge of.
    /// </summary>
    internal static Vector3 MiddleFor(Vector3 palm, Vector3 middle)
    {
        Vector3 off = palm - middle;
        off.y = 0f;
        float far = off.magnitude;
        // Right above the middle, any side will do. This is the one people stand on.
        Vector3 out_ = far < 0.01f ? new Vector3(0f, 0f, 1f) : off / far;
        return palm - out_ * Mathf.Clamp(far, Least, Most);
    }

    /// <summary>Every frame for each hand that has hold.</summary>
    public Feel Move(int hand, Vector3 palm)
    {
        Hold hold = _holds[hand];
        if (!hold.On)
        {
            return Feel.Nothing;
        }
        bool clear = TryAngle(palm - hold.Middle, out float angle);
        float before = Turned;
        if (clear && hold.Clear)
        {
            Turned += Mathf.DeltaAngle(hold.Angle, angle) / Hands;
        }
        hold.Angle = clear ? angle : hold.Angle;
        hold.Clear = clear; // After crossing the middle, it carries on from where the hand comes out.
        return Math.Abs(Turned) >= _needed ? Feel.Open : Tooth(before) != Tooth(Turned) ? Feel.Click : Feel.Nothing;
    }

    public void LetGo(int hand) => _holds[hand].On = false;

    public void LetGoAll() => _holds[0].On = _holds[1].On = false;

    /// <summary>The tooth the lock is at. A click is heard whenever it changes.</summary>
    internal static int Tooth(float turned) => (int)Math.Round(turned / _tooth);

    /// <summary>Which way a hand is from the middle, in degrees that grow clockwise as you look down on the wheel.</summary>
    private static bool TryAngle(Vector3 off, out float angle)
    {
        angle = (float)(Math.Atan2(off.x, off.z) * 180 / Math.PI);
        return off.x * off.x + off.z * off.z >= NoAngle * NoAngle;
    }
}
