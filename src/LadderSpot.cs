using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// One end of a Cyclops ladder: take a rung, pull, take the next one with the other hand.
///
/// Your view stands still while you climb, because moving it with your hands makes people sick. Small ticks say that a
/// pull counts. After two or three pulls the ladder is clicked, which is the same as with the laser: ShipLadders blinks
/// and puts you on the other deck, and Nitrox tells the others. Until then you never left the floor, so letting go
/// halfway does nothing.
///
/// The upper end is a hole in the floor, and its rungs begin at your knees. So the air above it counts too, up to a
/// little below your eyes (see ShipSpot).
///
/// Everyone aboard hears a hand close around a rung, as a soft knock.
/// </summary>
internal sealed class LadderSpot : ShipSpot
{
    // Metres. The zones you click on are a little behind the rungs.
    private const float Margin = 0.2f, WalkedOff = 0.5f, OtherDeck = 1f;
    private const float Arrived = 0.6f; // Seconds in which no ladder is taken, so you don't climb straight back.

    private static float _restUntil;

    private readonly CinematicModeTrigger _trigger;
    private readonly SubRoot _ship;
    private readonly ConfigEntry<bool> _on;
    private readonly ReachBox _box;
    private readonly float _top; // Of the box, in the ship's axes.
    private readonly float _end; // How high it leads.
    private readonly LadderClimb _climb = new();
    private Vector3 _from;

    private LadderSpot(CinematicModeTrigger trigger, BoxCollider box, SubRoot ship, ConfigEntry<bool> on) : base(trigger)
    {
        _trigger = trigger;
        _ship = ship;
        _on = on;
        _box = ReachBox.Of(box, ship.transform);
        _top = TopOf(box, ship.transform);
        _end = ship.transform.InverseTransformPoint(trigger.cinematicController.endTransform.position).y;
    }

    /// <summary>The highest corner of a box, in the ship's axes.</summary>
    private static float TopOf(BoxCollider box, Transform ship)
    {
        float top = float.MinValue;
        for (int corner = 0; corner < 8; corner++)
        {
            var way = new Vector3((corner & 1) - 0.5f, ((corner >> 1) & 1) - 0.5f, ((corner >> 2) & 1) - 0.5f);
            top = Math.Max(top, ship.InverseTransformPoint(box.transform.TransformPoint(box.center + Vector3.Scale(box.size, way))).y);
        }
        return top;
    }

    public static void Add(SubRoot ship, List<ShipSpot> spots, ConfigEntry<bool> on)
    {
        foreach (CinematicModeTrigger trigger in ship.GetComponentsInChildren<CinematicModeTrigger>(true))
        {
            PlayerCinematicController ladder = trigger.cinematicController;
            if (ladder && ladder.endTransform && ShipLadders.IsLadder(ladder.playerViewAnimationName) && trigger.TryGetComponent(out BoxCollider box))
            {
                spots.Add(new LadderSpot(trigger, box, ship, on));
            }
        }
    }

    public static void Reset() => _restUntil = 0f;

    /// <summary>You just came off a ladder, and may still be closing a hand around a rung that isn't there any more.</summary>
    public static bool Resting(float now) => now < _restUntil;

    public override string Name => "ladder";

    public override string Hint(int hand, out string key)
    {
        bool down = Rise < 0f;
        key = down ? "ladder-down" : "ladder-up";
        return (down ? "Climb down: close your grip and push up," : "Climb up: close your grip and pull down,") + OrPoint;
    }

    public override string Doing(int hand, out string key)
    {
        bool down = Rise < 0f;
        key = down ? "ladder-push" : "ladder-pull";
        return down ? "Push up, one hand after the other." : "Pull down, one hand after the other.";
    }

    /// <summary>Where a palm counts as being, for somebody with their eyes this high.</summary>
    internal static Vector3 Sunk(Vector3 palm, float top, bool down, float eyes)
    {
        palm.y = down ? SpotZone.Sunk(palm.y, top, eyes - SpotZone.UnderLadder) : palm.y;
        return palm;
    }

    public override float Distance(Vector3 palm) => _box.Distance(Sunk(palm, _top, Rise < 0f, Eyes.y), Margin);

    public override float Outside(Vector3 palm) =>
        Math.Max(0f, _box.Distance(Sunk(palm, _top, Rise < 0f, Eyes.y), float.MaxValue) - Margin);

    // On a short ladder a raised hand reaches the zone of the upper end from below, and that one leads to where you are.
    // With SubmersedVR's full animations the game moves your view along the ladder itself, which doesn't go with pulling.
    public override bool Ready(int hand) =>
        _on.Value && _trigger.isActiveAndEnabled && !Resting(Time.unscaledTime) && Math.Abs(Rise) > OtherDeck && GameOptions.GetVrAnimationMode();

    public override bool Shared(int hand) => true;

    /// <summary>How far up the other end is from where you are. Negative on the way down.</summary>
    private float Rise => _end - Here(_ship.transform).y;

    public override bool Take(int hand, Vector3 palm)
    {
        float now = Time.unscaledTime;
        Vector3 here = Here(_ship.transform);
        if (_climb.IsOver(now) || HandReach.AlongFloor(here, _from) > WalkedOff)
        {
            _climb.Start(Rise);
            _from = here;
        }
        _climb.Take(hand, now);
        Knocking.Tap(_ship, palm);
        return true;
    }

    public override bool Hold(int hand, Vector3 palm, Vector3 pulled)
    {
        float now = Time.unscaledTime;
        if (Resting(now) || HandReach.AlongFloor(Here(_ship.transform), _from) > WalkedOff)
        {
            return false;
        }
        switch (_climb.Pull(hand, pulled.y, now))
        {
            case LadderClimb.Feel.Tick:
                Haptics.Buzz((Haptics.Hand)hand, 0.02f, 150f, 0.25f);
                return true;
            case LadderClimb.Feel.There:
                _climb.End();
                _restUntil = now + Arrived;
                Note(hand, "climbed");
                _trigger.OnHandClick(Player.main.guiHand);
                if (Math.Abs(Rise) > OtherDeck) // The game doesn't let you go while you are using a tool.
                {
                    RefusedPress.Buzz();
                }
                return false;
            default:
                return true;
        }
    }

    public override void LetGo(int hand, Vector3 palm, bool opened) => Note(hand, "let go of a rung");
}

/// <summary>
/// How far up or down a ladder your pulls have brought you.
///
/// Every grip adds the furthest it moved the right way: down on the way up, and up on the way down. So going back and
/// forth on one rung adds nothing. A break of a few seconds starts all over.
/// </summary>
internal sealed class LadderClimb
{
    public enum Feel
    {
        Nothing,
        Tick,
        /// <summary>That was enough. You are at the other end.</summary>
        There,
    }

    private const float Share = 0.18f, Least = 0.4f, Most = 1f; // Metres to pull, for each metre of the ladder.
    private const float TickEvery = 0.1f;
    private const float Forget = 4f; // Seconds without a hand on it.

    private readonly float[] _furthest = new float[2];
    private float _goal, _done;
    private float _heldAt = float.NegativeInfinity;
    private bool _up;

    public bool IsOver(float now) => now - _heldAt > Forget;

    /// <param name="rise">Metres to the other end. Negative on the way down.</param>
    public void Start(float rise)
    {
        _up = rise > 0f;
        _goal = Goal(rise);
        _done = 0f;
    }

    public void Take(int hand, float now)
    {
        _furthest[hand] = 0f;
        _heldAt = now;
    }

    /// <summary>Every frame for each hand on the ladder.</summary>
    /// <param name="raised">How far up the hand went since it took hold.</param>
    public Feel Pull(int hand, float raised, float now)
    {
        _heldAt = now;
        float way = _up ? -raised : raised;
        if (way <= _furthest[hand])
        {
            return Feel.Nothing;
        }
        float before = _done;
        _done += way - _furthest[hand];
        _furthest[hand] = way;
        return _done >= _goal ? Feel.There : (int)(_done / TickEvery) > (int)(before / TickEvery) ? Feel.Tick : Feel.Nothing;
    }

    /// <summary>The next grip starts from the bottom, or from the top.</summary>
    public void End() => _heldAt = float.NegativeInfinity;

    /// <summary>How far to pull in all: about 0.9 m for the long ladder and 0.45 m for the short ones.</summary>
    internal static float Goal(float rise) => Mathf.Clamp(Math.Abs(rise) * Share, Least, Most);
}
