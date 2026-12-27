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
/// Only on foot aboard a Cyclops, and only with nothing in the way: no menu, PDA, ladder, helm or habitat builder. A
/// grip that closes on nothing does what it always did.
///
/// A fist also pulls the trigger, and the left trigger clicks what the laser points at. So for an open left hand that
/// is in reach of something, the click waits a moment to see whether the grip follows, as it does at the helm's wheel.
/// The right trigger works the tool in that hand, which would spray foam or throw a flare at every rung. See FistTrigger.
/// </summary>
internal static class ShipHands
{
    private sealed class Hand
    {
        public readonly WheelGrip Grip = new();
        public HandSpot Held, Near;
        public Vector3 Palm;         // In the ship's axes.
        public Vector3 InRoom, From; // The palm in the room you play in, now and when it took hold.
        public float NextTick, TookAt = -100f;
    }

    internal const float GripFollows = 0.2f; // Seconds between the fingers of a closing fist.
    private const float TriggerFollows = 0.5f;
    private const float FastestHand = 6f; // Metres per second. Faster than that, the view was recentred.
    private const float TickEvery = 1f;

    private static readonly Hand[] Hands = { new(), new() };
    private static readonly List<HandSpot> Spots = new();
    private static readonly HookGuard Trigger = new("the left trigger of a hand that takes hold of something");
    private static readonly FistTrigger RightTrigger = new();
    private static ConfigEntry<bool> _bottles, _cells, _ladders, _decoys, _doors;
    private static SubRoot _ship;
    private static float _tickedAt = -100f;
    private static int _triggerFrame = -100; // The last one in which RightTrigger was kept up to date.

    // A click of the left trigger that waits for the grip.
    private static GameObject _clicked;
    private static GUIHand _clicker;
    private static float _clickAt;
    private static bool _clicking;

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
            Hooks.Add(Hooks.Game, "GUIHand", "Send", typeof(ShipHands), prefix: nameof(Send_Prefix));
            Hooks.Add(Hooks.Game, "GameInput", "GetButtonDown", typeof(ShipHands), postfix: nameof(ButtonDown_Postfix));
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

    /// <summary>Whether this hand has hold of something aboard, so it neither knocks nor claps.</summary>
    public static bool IsHolding(bool left) => Hands[left ? 0 : 1].Held != null;

    /// <summary>Whether this hand is open and in reach of something aboard.</summary>
    public static bool Reaches(int hand) => _ship && Hands[hand].Near != null;

    public static void Tick()
    {
        float now = Time.unscaledTime;
        FriendCarry.Tick(now); // Also on a monitor.
        if (!Hooks.SubmersedVr)
        {
            return;
        }
        _tickedAt = now;
        FollowRightTrigger(now);
        SubRoot ship = Aboard();
        if (ship && !ReferenceEquals(ship, _ship))
        {
            Rest(0);
            Rest(1);
            _ship = ship; // First, so that a failure isn't repeated every frame.
            Spots.Clear();
            LookAround(ship);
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
        ClickLate(ship, now);
        ExtinguisherSpot.Tick(now, Hands[1].Palm);
        DoorSpot.Tick(now);
    }

    public static void Reset()
    {
        Drop(0);
        Drop(1);
        Spots.Clear();
        _ship = null;
        _clicked = null;
        _triggerFrame = -100;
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
            if (HelmWheelShape.Jumped(was, hand.InRoom, FastestHand, Time.unscaledDeltaTime))
            {
                hand.From += hand.InRoom - was;
            }
        }

        HandSpot spot = tracked && hand.Held == null && !HandDesk.Busy(index) ? Nearest(index, hand.Palm) : null;
        bool took = hand.Grip.Step(closed, spot != null, tracked && hand.Held != null, now);
        if (hand.Held != null && !hand.Grip.Holding)
        {
            LetGo(index, opened: tracked && !closed);
        }
        else if (took)
        {
            Take(index, spot);
        }
        else if (hand.Held != null)
        {
            HandSpot held = hand.Held;
            hand.Held = null; // It only has it again when that went well.
            Vector3 pulled = Quaternion.Inverse(ship.rotation) * (room.rotation * (hand.InRoom - hand.From));
            if (!held.Gone && held.Hold(index, hand.Palm, pulled))
            {
                hand.Held = held;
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
    }

    private static HandSpot Nearest(int index, Vector3 palm)
    {
        HandSpot nearest = null, inOther = Hands[1 - index].Held;
        float best = float.MaxValue;
        for (int i = Spots.Count - 1; i >= 0; i--)
        {
            HandSpot spot = Spots[i];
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

    private static void Take(int index, HandSpot spot)
    {
        Hand hand = Hands[index];
        if (index == 0)
        {
            _clicked = null; // The trigger was part of the fist.
        }
        hand.Near = spot;
        hand.TookAt = Time.unscaledTime;
        hand.From = hand.InRoom;
        if (spot.Take(index, hand.Palm))
        {
            hand.Held = spot;
            Haptics.Buzz((Haptics.Hand)index, 0.04f, 120f, 0.8f);
        }
    }

    private static void ComesNear(int index, HandSpot spot, float now)
    {
        Hand hand = Hands[index];
        if (ReferenceEquals(spot, hand.Near))
        {
            return;
        }
        hand.Near = spot;
        if (spot != null && spot.Ticks && now >= hand.NextTick)
        {
            hand.NextTick = now + TickEvery;
            Haptics.Buzz((Haptics.Hand)index, 0.02f, 150f, 0.2f);
        }
    }

    private static void LetGo(int index, bool opened)
    {
        Hand hand = Hands[index];
        HandSpot held = hand.Held;
        hand.Held = null;
        held.LetGo(index, hand.Palm, opened);
        HandCarry.Drop(index); // Whatever the spot did: a hand that holds nothing carries nothing.
    }

    /// <summary>Something is in the way of the hands. A grip that stays closed takes nothing afterwards either.</summary>
    private static void Rest(int index)
    {
        Hand hand = Hands[index];
        hand.Near = null;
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

    /// <summary>Before the hands are followed, so that it doesn't stand still when that fails.</summary>
    private static void FollowRightTrigger(float now)
    {
        Hand right = Hands[1];
        bool climbed = LadderSpot.Resting(now), closed = climbed && HelmWheelInput.Closed(1);
        bool fist = right.Held != null || now - right.TookAt < TriggerFollows || closed || RightFist.Closed(now, TriggerFollows);
        bool mayClose = right.Grip.Trigger(now) == TriggerUse.Wait || (climbed && !closed) || RightFist.MayClose;
        RightTrigger.Step(RightTriggerHeld, fist, mayClose && Inventory.main && Inventory.main.GetHeld() != null, now);
        _triggerFrame = Time.frameCount;
        PlayerTool tool = RightTrigger.GoesUp && Inventory.main ? Inventory.main.GetHeldTool() : null;
        if (tool)
        {
            tool.OnRightHandUp();
        }
    }

    // SteamVR is only asked once a hand could close on something. In the main menu it doesn't know its buttons yet.
    private static bool RightTriggerHeld => (_ship is not null || RightFist.IsUsed) && HelmInput.RightTriggerHeld();

    // When Tick has stopped for good, the trigger is the tool's.
    private static bool FollowsRightTrigger => Time.frameCount - _triggerFrame <= 1;

    /// <summary>Whether the game isn't told about the right trigger now.</summary>
    public static bool HidesRightTrigger => FollowsRightTrigger && RightTrigger.Hides(RightTriggerHeld);

    // Postfix on GameInput.GetButtonDown(action), for a press that had to wait. SubmersedVR has answered already.
    public static void ButtonDown_Postfix(GameInput.Button action, ref bool __result)
    {
        if (action == GameInput.Button.RightHand && RightTrigger.GoesDown && FollowsRightTrigger)
        {
            __result = true;
        }
    }

    // Prefix on GUIHand.Send(target, event, hand). It also runs every frame for what you only point at.
    public static bool Send_Prefix(GameObject __0, HandTargetEventType __1, GUIHand __2)
    {
        // When Tick has stopped for good, nothing may wait for it.
        if (__1 != HandTargetEventType.Click || _clicking || !Trigger.On || Time.unscaledTime - _tickedAt > 1f)
        {
            return true;
        }
        try
        {
            if (!HelmInput.LeftTriggerDown()) // It is A, which never belongs to a fist.
            {
                return true;
            }
            Hand left = Hands[0];
            float now = Time.unscaledTime;
            if (left.Held != null || now - left.TookAt < TriggerFollows || BoardHand.Has(0))
            {
                return false;
            }
            if (left.Grip.Trigger(now) != TriggerUse.Wait && !(BoardHand.Reaches(0) && Aboard()))
            {
                return true;
            }
            _clicked = __0;
            _clicker = __2;
            _clickAt = now + GripFollows;
            return false;
        }
        catch (Exception e)
        {
            Trigger.Failed(e);
            return true;
        }
    }

    /// <summary>The grip didn't follow, so the trigger was a click after all.</summary>
    private static void ClickLate(SubRoot ship, float now)
    {
        if (_clicked is null || (ship && now < _clickAt))
        {
            return;
        }
        GameObject target = _clicked;
        _clicked = null;
        if (!ship || !target || !_clicker || BoardHand.Has(0))
        {
            return;
        }
        _clicking = true;
        try
        {
            GUIHand.Send(target, HandTargetEventType.Click, _clicker);
        }
        finally
        {
            _clicking = false;
        }
    }
}

/// <summary>
/// Whether a press of the right trigger is meant for the tool in that hand, or part of a fist around something aboard.
///
/// The fingers of a fist don't close all at once. So a press belongs to it while the hand holds something, shortly after
/// it took hold, and when the grip follows within a moment. The tool hears nothing of such a press until the trigger was
/// let go, also when the hand has let go long before.
///
/// While an open hand is in reach of something, nobody can tell yet, so the press waits. When no grip follows, the tool
/// gets it a little later. A short tap is over by then, so it goes down in one frame and up in the next.
/// </summary>
internal sealed class FistTrigger
{
    private enum Press
    {
        Tools,
        Fists,
        /// <summary>It waits for the grip.</summary>
        Open,
    }

    private Press _press;
    private bool _down, _fist, _mayClose; // At the last step.
    private bool _toolKnows;              // The tool saw it go down, so it has to see it go up as well.
    private float _since;

    /// <summary>For the tool, a press that waited goes down now, until the next step.</summary>
    public bool GoesDown { get; private set; }

    /// <summary>And it is over already.</summary>
    public bool GoesUp { get; private set; }

    /// <summary>Once per frame.</summary>
    /// <param name="fist">The hand holds something aboard, or took hold a moment ago.</param>
    /// <param name="mayClose">It is open, has a tool in it, and is where it might take hold of something.</param>
    public void Step(bool down, bool fist, bool mayClose, float now)
    {
        GoesUp = GoesDown && !down;
        GoesDown = false;
        if (down && !_down)
        {
            // Judged by the last step, because some tools have asked in this frame already.
            _press = _fist ? Press.Fists : _mayClose ? Press.Open : Press.Tools;
            _toolKnows = _press == Press.Tools;
            _since = now;
        }
        if (_press == Press.Open && !fist && (!down || now - _since >= ShipHands.GripFollows))
        {
            _press = Press.Tools;
            GoesDown = _toolKnows = true;
        }
        else if (fist && (down || _press == Press.Open))
        {
            _press = Press.Fists;
        }
        else if (!down && !_down) // Only a step after it went up, because "up" is hidden too.
        {
            _press = Press.Tools;
        }
        _down = down;
        _fist = fist;
        _mayClose = mayClose;
    }

    /// <summary>Whether the tool may not know about the trigger. It can be asked at any time between two steps.</summary>
    /// <param name="down">How the trigger is right now, which may be newer than the last step.</param>
    public bool Hides(bool down) =>
        down && !_down ? _fist || _mayClose : _press != Press.Tools && (down || !_toolKnows);
}
