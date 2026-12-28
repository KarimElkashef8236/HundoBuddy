using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Taking hold of things aboard with your own hands.
///
/// One rule for everything: close your grip on a thing to take hold, pull a little, open your hand to let go. This
/// file knows your hands; what there is to take hold of are the spots (see HandSpot). They are looked up once, when
/// you come aboard. A new kind of spot is a class of its own and one line in LookAround.
///
/// The hands never do anything the game couldn't do itself: a spot ends in the same call as a click with the laser or
/// a choice in the menu, so Nitrox shares and stores it. And the real item is always in the bag, in a slot or in its
/// holder. The hand only carries a picture of it (see HandCarry), so nothing is lost when something goes wrong.
///
/// Only on foot aboard a Cyclops, and only with nothing in the way: no menu, PDA, ladder, helm or habitat builder.
///
/// Real hands close too early, a hand's width beside the thing, and the headset loses sight of them. So a fist that
/// comes a little early still takes what it comes to, a hold outlasts a moment without the controller, and a hand that
/// closed beside something is told so. Everything is written to the log, with the places.
///
/// A fist also pulls the trigger, and the triggers click, spray foam or throw a flare. ButtonReferee sorts that out.
/// </summary>
internal static class ShipHands
{
    private sealed class Hand
    {
        public readonly WheelGrip Grip = new();
        public ShipSpot Held, Near;
        public Vector3 Palm;         // In the ship's axes.
        public Vector3 InRoom, From; // The palm in the room you play in, now and when it took hold.
        public float NextTick, TookAt = -100f, SeenAt = -100f;
        public float Frozen;         // Seconds for which it was always at the very same place, or not seen at all.
        public bool Ticked;

        // A hand that closed and got nothing.
        public float ClosedAt = -100f, Away;
        public bool WasClosed = true, Misses;
        public ShipSpot Beside;

        // What it is being told.
        public string Key, Text;
        public float TellUntil = -100f;
    }

    internal const float GripFollows = 0.2f; // Seconds between the fingers of a closing fist.
    private const float Early = 0.35f; // Seconds that a hand may close before it is there.
    private const float FastestHand = 6f; // Metres per second. Faster than that, the view was recentred.
    private const float TickEvery = 1f;
    private const float Tells = 2.5f; // Seconds.
    private static float _blind = 1.5f;  // Seconds that a hold lasts without seeing the hand.
    private static float _returns = 0.4f; // Metres. An arm can have got that far meanwhile.

    private static readonly Hand[] Hands = { new(), new() };
    private static readonly List<ShipSpot> Spots = new();
    private static ConfigEntry<bool> _bottles, _cells, _ladders, _decoys, _doors;
    private static SubRoot _ship;
    private static Vector3 _head; // In the room you play in.
    private static bool _viewJumped;

    public static void Bind(ConfigFile config)
    {
        _bottles = config.Bind("Cyclops", "GrabExtinguisher", true,
            "In VR, close your grip on a fire extinguisher and pull it off the wall. Hold it in the empty bracket and close your grip to hang it back.");
        _cells = config.Bind("Cyclops", "PowerCellsByHand", true,
            "In VR, close your grip on one of the Cyclops's power cells and pull it out, or on an empty slot to put your fullest one in.");
        _ladders = config.Bind("Cyclops", "ClimbLadders", true,
            "In VR, climb the Cyclops's ladders with your hands: close your grip on a rung and pull, one hand after the other. Your view stands still until you are there.");
        _decoys = config.Bind("Cyclops", "DecoysByHand", true,
            "In VR, with a decoy in your bag, close your grip at the decoy tube to take it in your hand, and open your hand there to load it.");
        _doors = config.Bind("Cyclops", "DoorsByHand", true,
            "In VR, close your grip on a door handle or on the door of a built-in locker in the Cyclops and pull to open it. Doors close the same way. One that swings towards you needs you to step back.");
    }

    public static void Register()
    {
        CellSwap.Register();
        FriendCarry.Register();
        if (Hooks.SubmersedVr)
        {
            DoorSpot.Register();
        }
    }

    /// <summary>Everything aboard that can be taken hold of. Once, when you come aboard.</summary>
    private static void LookAround(SubRoot ship)
    {
        ExtinguisherSpot.Add(ship, Spots, _bottles);
        PowerCellSpot.Add(ship, Spots, _cells);
        LadderSpot.Add(ship, Spots, _ladders);
        DecoySpot.Add(ship, Spots, _decoys);
        DoorSpot.Add(ship, Spots, _doors);
        HatchSpot.Add(ship, Spots, HatchWheel.On);
    }

    /// <summary>Where the middle of this palm was last seen, in the ship's axes.</summary>
    public static Vector3 Palm(int hand) => Hands[hand].Palm;

    /// <summary>What the log calls the thing that this belongs to, or null when it is none of these.</summary>
    public static string NameOf(GameObject target)
    {
        foreach (ShipSpot spot in Spots)
        {
            if (!spot.Gone && spot.IsOn(target))
            {
                return spot.Name;
            }
        }
        return null;
    }

    /// <summary>A few words next to this hand, for a moment. As often as any other hint (see HandHint).</summary>
    public static void Tell(int hand, string key, string text)
    {
        Hands[hand].Key = key;
        Hands[hand].Text = text;
        Hands[hand].TellUntil = Time.unscaledTime + Tells;
    }

    /// <summary>Whether this hand has hold of something aboard, so it neither knocks nor claps.</summary>
    public static bool IsHolding(bool left) => Hands[left ? 0 : 1].Held != null;

    /// <summary>Whether this hand is open and in reach of something aboard.</summary>
    public static bool Reaches(int hand) => _ship && Hands[hand].Near != null;

    /// <summary>Whether this hand is closed around something aboard, or has just closed, so its trigger is only a finger.</summary>
    public static bool IsFist(int hand, float now, float within) => Hands[hand].Held != null || now - Hands[hand].TookAt < within;

    /// <summary>Whether this hand is open and would take something if it closed, so a pulled trigger may be the start of that.</summary>
    public static bool MayClose(int hand, float now) => Hands[hand].Grip.Trigger(now) == TriggerUse.Wait;

    public static void Tick()
    {
        float now = Time.unscaledTime;
        FriendCarry.Tick(now); // Also on a monitor.
        if (!Hooks.SubmersedVr)
        {
            return;
        }
        SubRoot ship = Aboard();
        if (ship && !ReferenceEquals(ship, _ship))
        {
            Rest(0);
            Rest(1);
            _ship = ship; // First, so that a failure isn't repeated every frame.
            Spots.Clear();
            LookAround(ship);
        }
        if (ship)
        {
            ShipSpot.Look(ship.transform, Time.unscaledDeltaTime);
            Vector3 head = MainCamera.camera ? MainCamera.camera.transform.localPosition : _head;
            _viewJumped = HelmWheelShape.Jumped(_head, head, FastestHand, Time.unscaledDeltaTime);
            _head = head;
        }
        for (int hand = 0; hand < Hands.Length; hand++)
        {
            if (!ship)
            {
                Rest(hand);
                continue;
            }
            try
            {
                Follow(hand, ship.transform, now);
            }
            catch
            {
                Drop(hand);
                throw;
            }
        }
        ExtinguisherSpot.Tick(now, Hands[1].Palm);
        DoorSpot.Tick(now);
    }

    public static void Reset()
    {
        Drop(0);
        Drop(1);
        Spots.Clear();
        _ship = null;
        ExtinguisherSpot.Reset();
        DoorSpot.Reset();
        PowerCellSpot.Reset();
        LadderSpot.Reset();
        FriendCarry.Reset();
        HandPicture.Reset();
    }

    /// <summary>The Cyclops you walk around in with both hands to yourself, or null.</summary>
    private static SubRoot Aboard()
    {
        Player player = Player.main;
        SubRoot ship = player ? player.currentSub : null;
        if (!ship || !ship.isCyclops || ship.subDestroyed || !Inventory.main || !XRSettings.enabled || WaitScreen.IsWaiting
            || player.GetMode() != Player.Mode.Normal || player.cinematicModeActive || PlayerCinematicController.cinematicModeCount > 0
            || player.currentMountedVehicle || !player.IsAlive() || !HelmControls.HandsFree() || HelmCameras.Open || !HelmWheelInput.Ready())
        {
            return null;
        }
        PDA pda = player.GetPDA();
        return (pda && pda.isInUse) || Inventory.main.GetHeldTool() is BuilderTool ? null : ship;
    }

    private static void Follow(int index, Transform ship, float now)
    {
        Hand hand = Hands[index];
        bool closed = HelmWheelInput.Closed(index);
        Transform room = HelmWheelHands.Room;
        bool tracked = HelmWheelHands.IsTracked(index, now); // Every frame, because it bridges short dropouts.
        if (!HelmWheelHands.TryWrist(index, out Vector3 wrist, out Quaternion way) || !room)
        {
            tracked = false;
        }
        if (tracked)
        {
            Vector3 palm = wrist + way * HelmWheelHands.Palm(index), was = hand.InRoom;
            hand.Palm = ship.InverseTransformPoint(palm);
            hand.InRoom = Quaternion.Inverse(room.rotation) * (palm - room.position);
            float moved = (hand.InRoom - was).magnitude;
            if (_viewJumped || WasPut(moved, hand.Frozen, Time.unscaledDeltaTime))
            {
                hand.From += hand.InRoom - was;
            }
            hand.Frozen = moved < 0.0005f ? hand.Frozen + Time.unscaledDeltaTime : 0f;
            hand.SeenAt = now;
        }
        else
        {
            hand.Frozen += Time.unscaledDeltaTime;
        }

        ShipSpot spot = tracked && hand.Held == null && !HandDesk.Busy(index) && !HandDesk.HasTaken(index) ? Nearest(index, hand.Palm) : null;
        bool keeps = hand.Held != null && now - hand.SeenAt < _blind; // Where it was last seen, until it is back.
        bool took = hand.Grip.Step(closed, spot != null, keeps, now, Early);
        if (hand.Held != null && !hand.Grip.Holding)
        {
            LetGo(index, opened: keeps && !closed);
        }
        else if (took)
        {
            Take(index, spot);
        }
        else if (hand.Held != null)
        {
            ShipSpot held = hand.Held;
            hand.Held = null; // It only has it again when that went well.
            Vector3 pulled = Quaternion.Inverse(ship.rotation) * (room.rotation * (hand.InRoom - hand.From));
            if (!held.Gone && held.Hold(index, hand.Palm, pulled))
            {
                hand.Held = held;
                string text = held.Doing(index, out string key);
                HandHint.Near(index, key, text);
            }
            else
            {
                HandCarry.Drop(index);
            }
        }
        else if (!closed)
        {
            ComesNear(index, spot, now);
        }
        FollowMiss(index, spot, closed, tracked, now);
    }

    /// <summary>
    /// Whether a hand that is somewhere else than a frame ago was put there, so that isn't a pull: nobody moves that fast.
    /// One that was out of sight comes back where it really is by now, and that is a pull like any other.
    /// </summary>
    /// <param name="moved">Metres since the last frame.</param>
    /// <param name="frozen">Seconds before that in which it didn't move at all.</param>
    internal static bool WasPut(float moved, float frozen, float seconds) =>
        frozen > 0.05f ? moved > _returns : seconds > 0f && moved > FastestHand * seconds;

    /// <summary>A hand that closed and still has nothing when it can't get anything any more hears how it goes, if it was close.</summary>
    private static void FollowMiss(int index, ShipSpot spot, bool closed, bool tracked, float now)
    {
        Hand hand = Hands[index];
        if (closed && !hand.WasClosed)
        {
            hand.ClosedAt = now;
            hand.Misses = true;
            hand.Beside = null;
            hand.Away = float.MaxValue;
        }
        hand.WasClosed = closed;
        if (hand.Misses)
        {
            hand.Misses = hand.TookAt < hand.ClosedAt && !HandDesk.Busy(index) && !(index == 1 && RightFist.Closed(now, now - hand.ClosedAt + Early));
            if (hand.Misses && tracked && ShipSpot.Stands)
            {
                FindBeside(index, hand);
            }
            if (hand.Misses && !(closed && now - hand.ClosedAt < Early))
            {
                hand.Misses = false;
                if (hand.Beside != null)
                {
                    ShipSpot.Weak(index);
                    string words = hand.Beside.Hint(index, out string key);
                    Tell(index, key + "-beside", words);
                    hand.Beside.Note(index, $"closed {hand.Away * 100f:F0} cm beside it");
                }
            }
        }
        if (now < hand.TellUntil)
        {
            HandHint.Near(index, hand.Key, hand.Text);
        }
        else if (closed && spot != null && hand.TookAt < hand.ClosedAt && now - hand.ClosedAt > 2f * Early && ShipSpot.Stands)
        {
            HandHint.Near(index, "open-first", "Open your hand, then close it here.");
        }
    }

    /// <summary>What this hand may have been meant for. The closest it came counts, because hands are still moving then.</summary>
    private static void FindBeside(int index, Hand hand)
    {
        foreach (ShipSpot spot in Spots)
        {
            if (spot.Gone || spot.TellsWithin <= 0f)
            {
                continue;
            }
            float away = spot.Outside(hand.Palm);
            if (away <= spot.TellsWithin && away < hand.Away && spot.Ready(index))
            {
                hand.Away = away;
                hand.Beside = spot;
            }
        }
    }

    private static ShipSpot Nearest(int index, Vector3 palm)
    {
        ShipSpot nearest = null, inOther = Hands[1 - index].Held;
        float best = float.MaxValue;
        for (int i = Spots.Count - 1; i >= 0; i--)
        {
            ShipSpot spot = Spots[i];
            if (spot.Gone)
            {
                Spots.RemoveAt(i);
                continue;
            }
            float distance = spot.Distance(palm);
            if (distance < best && (!ReferenceEquals(spot, inOther) || spot.Shared(index)) && spot.Ready(index))
            {
                best = distance;
                nearest = spot;
            }
        }
        return nearest;
    }

    private static void Take(int index, ShipSpot spot)
    {
        Hand hand = Hands[index];
        hand.Near = spot;
        hand.Ticked = true;
        hand.TellUntil = -100f;
        hand.TookAt = Time.unscaledTime;
        hand.From = hand.InRoom;
        if (spot.Take(index, hand.Palm))
        {
            hand.Held = spot;
            Haptics.Buzz((Haptics.Hand)index, 0.04f, 120f, 0.8f);
            spot.Note(index, "taken");
        }
    }

    private static void ComesNear(int index, ShipSpot spot, float now)
    {
        Hand hand = Hands[index];
        if (spot != null && ShipSpot.Stands)
        {
            string text = spot.Hint(index, out string key);
            HandHint.Near(index, key, text);
        }
        if (!ReferenceEquals(spot, hand.Near))
        {
            hand.Near = spot;
            hand.Ticked = false;
        }
        if (spot != null && !hand.Ticked && spot.Ticks && now >= hand.NextTick)
        {
            hand.Ticked = true;
            hand.NextTick = now + TickEvery;
            Haptics.InReach(index);
        }
    }

    private static void LetGo(int index, bool opened)
    {
        Hand hand = Hands[index];
        ShipSpot held = hand.Held;
        hand.Held = null;
        held.LetGo(index, hand.Palm, opened);
        HandCarry.Drop(index); // Whatever the spot did: a hand that holds nothing carries nothing.
    }

    /// <summary>Something is in the way of the hands. A grip that stays closed takes nothing afterwards either.</summary>
    private static void Rest(int index)
    {
        Hand hand = Hands[index];
        hand.Near = null;
        hand.WasClosed = true;
        hand.Misses = false;
        hand.TellUntil = -100f;
        hand.Grip.Step(true, false, false, Time.unscaledTime);
        if (hand.Held != null)
        {
            LetGo(index, opened: false);
        }
    }

    /// <summary>Empties the hand without asking the spot, which may be what went wrong.</summary>
    private static void Drop(int index)
    {
        Hands[index].Held = Hands[index].Near = null;
        HandCarry.Drop(index);
    }
}
