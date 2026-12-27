using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Your hands in the alcove of the terminal you stand at. An empty one that closes in there takes the thing on the plate, or
/// another one of its kind: it goes through your bag and into that hand. One that lets go of a thing in there puts it away.
///
/// A thing you carry stays in your hand without holding a button, so there may be no grip to open. Closing the grip in there
/// or just holding the thing in there for a moment does it as well, see AlcoveHand.
/// </summary>
internal static class AlcoveHands
{
    // Metres: how far in front of the screen the alcove begins for a hand, from where its shutters open for something you
    // carry or a tool, and how far away what you took has to be before it counts as brought.
    private static float _front = 0.05f, _expects = 0.35f, _expectsTool = 0.2f, _leaves = 0.45f;
    private static float _waitsFor = 3f; // Seconds. After that you have gone on, and the thing stays in your bag.

    private sealed class Hand
    {
        public readonly AlcoveHand Rules = new();
        public bool IsThere, IsInside, IsExpected;
        public StoreOrder Coming; // What this hand has asked for.
        public float ComesBy;
        public Pickupable Took; // It came out of here and hasn't been away from it yet.
    }

    private static readonly Hand[] Hands = { new(), new() };
    private static StoreTerminal _terminal; // Null while there is none within reach.

    /// <summary>
    /// A hand is at the alcove. The laser of that hand points into it as well, and many pull the trigger along with the grip.
    /// One thing would come into the hand then, and another one into the bag.
    /// </summary>
    public static bool IsHandThere => Hands[0].IsThere || Hands[1].IsThere;

    /// <summary>A hand brings something, so the alcove has to be open and empty.</summary>
    public static bool IsExpecting => Hands[0].IsExpected || Hands[1].IsExpected;

    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            HandDesk.Add("the alcove of the lockers' terminal", new Alcove());
        }
    }

    /// <summary>Every frame while you are aboard.</summary>
    /// <param name="terminal">The one you can reach, or null.</param>
    public static void Tick(StoreTerminal terminal, float now)
    {
        if (!Hooks.SubmersedVr)
        {
            return;
        }
        _terminal = terminal?.Alcove != null && HelmControls.HandsFree() && HelmWheelInput.Ready() ? terminal : null;
        for (int hand = 0; hand < Hands.Length; hand++)
        {
            Arrive(hand, now);
            Follow(hand, now);
        }
    }

    public static void Reset()
    {
        _terminal = null;
        foreach (Hand hand in Hands)
        {
            hand.Coming = null;
            Lose(hand);
            hand.Took = null;
        }
    }

    private static void Lose(Hand hand)
    {
        hand.Rules.Lost();
        hand.IsThere = hand.IsInside = hand.IsExpected = false;
    }

    /// <summary>What you took is in your bag now. The hand that asked for it gets it, if it is still free.</summary>
    private static void Arrive(int index, float now)
    {
        Hand hand = Hands[index];
        if (hand.Coming == null || !hand.Coming.IsDone)
        {
            return;
        }
        var thing = hand.Coming.Moved > 0 ? hand.Coming.Last as Pickupable : null;
        hand.Coming = null;
        InventoryItem entry = thing && now < hand.ComesBy && !InHand.Thing(index) ? HandCarry.InBag(thing) : null;
        if (entry == null)
        {
            return;
        }
        InHand.PutBest(index, entry);
        hand.Took = thing;
        Haptics.Buzz((Haptics.Hand)index, 0.05f, 100f, 0.6f);
    }

    private static void Follow(int index, float now)
    {
        Hand hand = Hands[index];
        if (_terminal == null || !HelmWheelHands.IsTracked(index, now) || !HelmWheelHands.TryWrist(index, out Vector3 wrist, out Quaternion turn))
        {
            Lose(hand);
            return;
        }
        Vector3 palm = InTerminal(wrist + turn * HelmWheelHands.Palm(index));
        Pickupable thing = InHand.Thing(index);
        bool isCarried = thing && InHand.Carries(index);
        float away = Vector3.Distance(palm, TerminalRules.InAlcove);
        if (away > _leaves || (thing && !ReferenceEquals(thing, hand.Took))) // A tool needs a moment to be drawn.
        {
            hand.Took = null;
        }
        hand.IsThere = away < _expects;
        hand.IsInside = TerminalRules.IsInAlcove(palm, _front, hand.IsInside);
        hand.IsExpected = thing && !hand.Took && away < (isCarried ? _expects : _expectsTool);
        // A tool isn't laid down by resting it somewhere. You may only be pointing with it.
        bool rests = isCarried && TerminalRules.IsInAlcove(palm, 0f, false);
        AlcoveHand.Says says = hand.Rules.Step(thing ? thing : null, hand.IsInside, rests, HelmWheelInput.Closed(index), now);
        if (says == AlcoveHand.Says.Soon)
        {
            Haptics.Buzz((Haptics.Hand)index, 0.03f, 90f, 0.35f);
        }
        else if (says == AlcoveHand.Says.Put)
        {
            PutIn(index, thing);
        }
    }

    private static Vector3 InTerminal(Vector3 inWorld) => _terminal.Root.InverseTransformPoint(inWorld);

    private static void PutIn(int index, Pickupable thing)
    {
        Hands[index].Rules.Done();
        Hands[index].Took = null;
        StorePage.Choose(thing.GetTechType());
        StorePage.Begin(StoreNet.PutThis(thing));
        Haptics.Buzz((Haptics.Hand)index, 0.06f, 80f, 0.6f);
    }

    private static void TakeOut(int index, TechType type)
    {
        StoreOrder order = StoreNet.Take(type, 1);
        Hands[index].Coming = order;
        Hands[index].ComesBy = Time.unscaledTime + _waitsFor;
        _terminal.Alcove.Taken();
        StorePage.Begin(order);
        Haptics.Buzz((Haptics.Hand)index, 0.04f, 120f, 0.8f);
    }

    private sealed class Alcove : Grab
    {
        public override int Rank => HandDesk.Control;

        public override bool Ready(Player player) => _terminal != null && _terminal.Exists;

        // The left hand is only full when the PDA is in it.
        public override bool WithFullHand(int hand) => hand == 1;

        public override bool WithThingInHand => true;

        public override float Distance(int hand, HandPlace at)
        {
            Vector3 palm = InTerminal(at.Palm);
            // A torch on the left hand isn't a thing to put away, and leaves no room for one either.
            bool isFree = HandDesk.Occupant(hand) == null && _terminal.Alcove.Offers != TechType.None && Hands[hand].Coming == null;
            return (InHand.Thing(hand) || isFree) && TerminalRules.IsInAlcove(palm, _front, Hands[hand].IsInside) ? Vector3.Distance(palm, TerminalRules.InAlcove) : float.MaxValue;
        }

        public override bool Take(int hand, HandPlace at)
        {
            Pickupable thing = InHand.Thing(hand);
            if (thing)
            {
                PutIn(hand, thing);
            }
            else if (_terminal.Alcove.Offers != TechType.None)
            {
                TakeOut(hand, _terminal.Alcove.Offers);
            }
            return false; // Nothing here needs the grip to stay closed.
        }

        public override bool Hold(int hand, HandPlace at) => false;

        public override void LetGo(int hand, bool opened)
        {
        }
    }
}
