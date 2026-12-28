using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The hand that throws. Close your grip on what is in it, swing, and let go.
///
/// Things stay in your hand without a button, so opening it alone means nothing: people open their hands all the time. Only
/// a grip that was closed around the thing, and opens while the hand swings, throws it. The fastest moment just before that
/// counts, because fingers open late.
///
/// A closed hand around something you carry belongs to the desk, so it doesn't make you swim up, and the trigger is only a
/// finger. A tool is different: its trigger has to work while you hold it tight. So for a tool the desk isn't asked. It also
/// needs a faster hand, and in the water a friend nearby: a swimmer closes and opens their hands all the time.
/// </summary>
internal static class ThrowHands
{
    private sealed class Hand
    {
        public readonly SwingTrail Trail = new();
        public readonly ThrowGrip Grip = new();
        public Pickupable Item; // Which one the kind below is about.
        public ThrowKind Kind;
        public Vector3 Swing;           // Of the hand that has just opened, in the axes of the rig.
        public float WaitsUntil = -1f;  // Until then that throw can still happen.
    }

    // How far out the hand is measured, as a part of the way from the wrist to the palm. A flick of the wrist counts then.
    private static float _tip = 1.5f;

    private static float _toolsForFriends = 20f; // Metres.
    private static float _lateTrigger = 0.15f;   // Seconds that the index finger may take longer than the others to open.
    private const int SaidAtMost = 4;            // Times that each reason is said.

    private static readonly Hand[] Hands = { new(), new() };
    private static readonly HookGuard Guard = new("throwing what is in your hand");

    public static void Register() => HandDesk.Add("what is in your hand", new Firm());

    /// <summary>Whether this hand is closed around something it could throw, so it may be winding up for that.</summary>
    public static bool IsFirm(int hand) => Hands[hand].Grip.Holds && Hands[hand].Kind != ThrowKind.Never;

    public static void Tick(float now)
    {
        if (!Hooks.SubmersedVr || !Guard.On || !HelmWheelInput.Ready())
        {
            return;
        }
        for (int hand = 0; hand < Hands.Length; hand++)
        {
            try
            {
                Follow(hand, now);
            }
            catch (Exception e)
            {
                Hands[hand].Grip.Clear();
                Hands[hand].WaitsUntil = -1f;
                Guard.Failed(e);
            }
        }
    }

    public static void Reset()
    {
        foreach (Hand hand in Hands)
        {
            hand.Trail.Clear();
            hand.Grip.Clear();
            hand.Item = null;
            hand.WaitsUntil = -1f;
        }
    }

    private static void Follow(int index, float now)
    {
        Hand hand = Hands[index];
        Pickupable item = MayThrow(index) ? InHand.Thing(index) : null;
        if (!ReferenceEquals(item, hand.Item))
        {
            hand.Item = item;
            hand.Kind = item ? KindOf(item) : ThrowKind.Never;
            hand.WaitsUntil = -1f;
        }
        Transform room = HelmWheelHands.Room;
        Vector3 palm = default;
        bool seen = room && HelmWheelHands.IsTracked(index, now) && HelmWheelHands.TryWrist(index, out Vector3 wrist, out Quaternion turn)
            && Measure(index, wrist, turn, out palm);
        if (seen)
        {
            // In the axes of the rig: walking, swimming and turning with the stick are no swing of the arm.
            hand.Trail.Add(now, room.InverseTransformPoint(palm));
        }
        bool opens = hand.Grip.Step(item, HelmWheelInput.Closed(index), now);
        if (hand.Grip.Holds)
        {
            ThrowAim.Watch(now);
        }
        else if (item && InHand.Carries(index) && hand.Kind != ThrowKind.Never && !HandDesk.MayClose(index, now))
        {
            SayHow(index, hand.Kind); // Not while the hand is at something that has words of its own.
        }
        if (opens && seen)
        {
            hand.Swing = hand.Trail.Fastest(now, ThrowRules.Counts(hand.Trail.Picture));
            hand.WaitsUntil = now + _lateTrigger;
        }
        else if (!item || !seen || hand.Grip.Holds)
        {
            hand.WaitsUntil = -1f; // Also when the headset has lost the hand. Nobody knows where it is going then.
        }
        if (hand.WaitsUntil < 0f)
        {
            return;
        }
        ThrowNo why = WhyNot(index, hand, item);
        if (why == ThrowNo.Trigger && now < hand.WaitsUntil)
        {
            return; // Fingers don't open all at once. It flies as soon as the last one has.
        }
        hand.WaitsUntil = -1f;
        if (why == ThrowNo.None)
        {
            Throw(index, item, hand.Kind, palm, room.TransformDirection(hand.Swing), now);
        }
        else if (why != ThrowNo.NotOurs)
        {
            SayNo(index, hand, item, why);
        }
    }

    private static void SayNo(int index, Hand hand, Pickupable item, ThrowNo why)
    {
        float speed = hand.Swing.magnitude;
        if (!ThrowRules.WasMeant(speed, hand.Kind == ThrowKind.Tool))
        {
            return; // They have only opened their hand.
        }
        HandLog.Say("no throw", $"{item.GetTechType()}, {(index == 0 ? "left" : "right")} hand {speed:F1} m/s: {why}.");
        string words = ThrowRules.Words(why);
        if (words != null && HandHint.Count("throw-no-" + why, SaidAtMost))
        {
            GameMessages.Show(words);
            Haptics.Buzz((Haptics.Hand)index, 0.04f, 80f, 0.4f);
        }
    }

    private static void SayHow(int hand, ThrowKind kind)
    {
        if (hand == 0 && kind is ThrowKind.Tool or ThrowKind.Own)
        {
            HandHint.Near(hand, "throw-left-tool", "Tools only work in your right hand.");
        }
        else
        {
            HandHint.Near(hand, "throw", "Close your grip, swing and let go to throw.");
        }
    }

    private static bool Measure(int index, Vector3 wrist, Quaternion turn, out Vector3 place)
    {
        place = wrist + turn * (HelmWheelHands.Palm(index) * _tip);
        return true;
    }

    private static bool MayThrow(int hand)
    {
        Player player = Player.main;
        return HelmControls.HandsFree() && !WaitScreen.IsWaiting && player.IsAlive() && !player.currentMountedVehicle && !player.currentWaterPark
            && player.GetMode() is Player.Mode.Normal or Player.Mode.Sitting && !HandDesk.HasBoth && !UsesPda(player)
            && !ShipHands.IsHolding(hand == 0) && !HelmWheel.IsHolding(hand == 0)
            && (!HandDesk.Holds(hand) || InHand.Carries(hand)); // A tool in a hand that hangs on to something else isn't let go with it.
    }

    private static bool UsesPda(Player player)
    {
        PDA pda = player.GetPDA();
        return pda && pda.isInUse;
    }

    /// <summary>What speaks against letting this fly, now that the hand has opened.</summary>
    private static ThrowNo WhyNot(int index, Hand hand, Pickupable item)
    {
        bool isTool = hand.Kind == ThrowKind.Tool, isHeld = index == 1 && Inventory.main.GetHeld() == item;
        if (hand.Kind == ThrowKind.Never || (isHeld && item.GetTechType() == TechType.Seaglide && (GlideTogether.MotorRuns || IsInWater())))
        {
            return ThrowNo.NotOurs; // A Seaglide's way through the water looks like a swing. Without it you are left behind.
        }
        if (!ThrowRules.IsThrow(hand.Swing.magnitude, isTool))
        {
            return ThrowNo.Slow;
        }
        if (isTool && hand.Grip.CameClosed)
        {
            return ThrowNo.CameClosed;
        }
        if (FirstAid.Uses(item) || !Inventory.main.Contains(item))
        {
            return ThrowNo.InUse;
        }
        if (!isHeld)
        {
            return ThrowNo.None;
        }
        if (HelmInput.RightTrigger.Held())
        {
            return hand.Kind == ThrowKind.Own && IsInWater() ? ThrowNo.NotOurs : ThrowNo.Trigger; // ToolThrow lets those go with the trigger.
        }
        if (item.GetComponent<PlayerTool>() is { isInUse: true })
        {
            return ThrowNo.InUse;
        }
        switch (item.GetTechType())
        {
            case TechType.PropulsionCannon when HoldsSomething(item):
            case TechType.Builder when Builder.isPlacing:
                return ThrowNo.InUse;
        }
        return isTool && IsInWater() && !IsSomebodyNear() ? ThrowNo.Alone : ThrowNo.None;
    }

    private static bool IsInWater() => Flights.IsWet(Player.main.transform.position);

    private static bool IsSomebodyNear()
    {
        foreach (FriendBodies.Friend friend in FriendBodies.All)
        {
            if (HandOver.Can(friend.Id, HandOver.Catches) && FriendBodies.IsNear(friend, Player.main.transform.position, _toolsForFriends))
            {
                return true;
            }
        }
        return false;
    }

    private static bool HoldsSomething(Pickupable item)
    {
        PropulsionCannon cannon = item.GetComponent<PropulsionCannon>();
        return cannon && cannon.IsGrabbingObject();
    }

    /// <summary>How a thing flies. It looks at what is on the thing, so only when another one comes into the hand.</summary>
    internal static ThrowKind KindOf(Pickupable item)
    {
        if (item.GetComponent<CuteFish>() || item.GetComponent<MapRoomCamera>())
        {
            return ThrowKind.Never;
        }
        if (item.GetComponent<GasPod>())
        {
            return ThrowKind.Own;
        }
        if (item.GetComponent<Creature>())
        {
            return ThrowKind.Fish;
        }
        PlayerTool tool = item.GetComponent<PlayerTool>();
        return tool ? KindOf(tool.GetType()) : item.GetComponent<Oxygen>() ? ThrowKind.Tool : ThrowKind.Thing;
    }

    /// <summary>
    /// The same by the kind of tool. A knife is swung with a closed hand. Beacons, lockers, pipes, lights and the vehicle bay
    /// have a place to be put, and the game does that in its own way.
    /// </summary>
    internal static ThrowKind KindOf(Type tool)
    {
        foreach (Type placed in Placed)
        {
            if (placed.IsAssignableFrom(tool))
            {
                return ThrowKind.Never;
            }
        }
        return tool == typeof(Flare) || tool == typeof(Floater) || typeof(DropTool).IsAssignableFrom(tool) ? ThrowKind.Own : ThrowKind.Tool;
    }

    private static readonly Type[] Placed =
    {
        typeof(Knife), typeof(PlaceTool), typeof(Beacon), typeof(DeployableStorage), typeof(OxygenPipe), typeof(PipeSurfaceFloater),
        typeof(Constructor), typeof(DiveReel),
    };

    private static void Throw(int index, Pickupable item, ThrowKind kind, Vector3 from, Vector3 swing, float now)
    {
        bool isHeld = index == 1 && Inventory.main.GetHeld() == item, wet = Flights.IsWet(from);
        Vector3 speed = ThrowRules.Leaves(swing, wet);
        if (wet)
        {
            speed += Player.main.playerController.velocity; // Aboard you don't throw harder because you walk.
        }
        if (kind == ThrowKind.Own && isHeld && ToolThrow.ThrowNow(item, speed, now))
        {
            HandLog.Say("a throw", $"{item.GetTechType()}, the game's own way, hand {swing.magnitude:F1} m/s.");
            return;
        }
        if (isHeld)
        {
            Inventory.main.quickSlots.DeselectImmediate(); // Every game has to put it away before it flies.
        }
        else
        {
            InHand.PutAway(index);
        }
        if (item.TryGetComponent(out Oxygen tank))
        {
            TankAir.TakenOff_Postfix(tank); // Says how much air is left in it.
        }
        Flight flight = Flights.Throw(item, kind, from, speed, now);
        Throws.TellFlies(flight);
        Haptics.Buzz((Haptics.Hand)index, 0.05f, 120f, 0.5f);
        HandLog.Say("a throw", $"{flight.Type}, {(index == 0 ? "left" : "right")} hand {swing.magnitude:F1} m/s, leaves with "
            + $"{flight.Path.Begins.magnitude:F1} m/s{(flight.IsAimed ? " to a friend" : "")}, {(flight.Dry ? "inside" : wet ? "in the water" : "outside")}.");
    }

    /// <summary>
    /// The closed hand around something you carry. It takes nothing. It only keeps everybody else away from this grip. While
    /// the hand is open the desk doesn't see it, or every pull of the trigger would come late: it could be the start of a fist.
    /// </summary>
    private sealed class Firm : Grab
    {
        public override int Rank => 1; // Whatever else is made for a hand with something in it comes first.
        public override bool WithThingInHand => true;
        public override bool Ticks => false;
        /// <summary>Not beside a friend who has passed out. A fist that comes a little early has to stay free for them.</summary>
        public override bool Ready(Player player) => Throws.IsOn && Guard.On && (InHand.Carries(0) || InHand.Carries(1))
            && !FriendHold.IsAnyNear(player, onlyOut: true);

        public override float Distance(int hand, HandPlace at) => HelmWheelInput.Closed(hand) && MayFly(hand) ? 0f : float.MaxValue;

        public override bool Take(int hand, HandPlace at) => true;

        public override bool Hold(int hand, HandPlace at) => MayFly(hand);

        public override void LetGo(int hand, bool opened)
        {
            // Tick sees the hand open by itself, for tools as well.
        }

        private static bool MayFly(int hand) => InHand.Carries(hand) && Hands[hand].Item && Hands[hand].Kind != ThrowKind.Never;
    }
}
