using System;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Catching. Close a hand near something that flies, or hold an open hand in its way. What lies there is taken in the same way,
/// or with the pointer.
///
/// Your own hand and your own picture decide whether you have it, because those are what you see. Then the thrower's game is
/// told and puts the thing into your bag. Until it is there, usually a fraction of a second, the hand shows a picture of it.
/// When somebody else was faster, the hand is empty again and you feel it.
///
/// Nobody closes a hand at the right moment. The desk lets a hand close too early, and here a thing can still be taken a
/// quarter of a second after it flew by.
/// </summary>
internal static class ThrowCatch
{
    private const float Late = 0.25f;           // Seconds.
    private const float OwnAfter = 0.5f;        // Seconds before you can catch what you threw. It leaves out of that hand.
    private const float AnswerWithin = 3f, ArriveWithin = 8f;

    // Metres. From a closing hand to the path, from an open one, and from the body of a player who has no hands.
    private static float _reach = 0.25f, _open = 0.12f, _body = 0.5f;

    // Metres per second. A hand that waits for something is slower.
    private static float _still = 0.5f;

    /// <summary>What one of your hands has caught and is still on its way.</summary>
    private sealed class Coming
    {
        public bool Waits;
        public ushort Thrower;
        public int Ticket;
        public TechType Type;
        public Guid Id; // Not known until the thrower's game has answered.
        public float Until;
        public bool ToBag; // Without a hand to put it in.
        public GameObject Picture;
    }

    private static readonly object Me = new(); // Who sits in the hand meanwhile, for the desk.
    private static readonly Coming[] Hands = { new(), new() };
    private static readonly PaceMeter[] Paces = { new(), new() };
    private static readonly HookGuard Guard = new("catching what a friend throws");

    public static void Register()
    {
        HandDesk.Add("something that flies", new Flying());
        HandDesk.Add("something that lies there", new Lying());
    }

    public static void Tick(float now)
    {
        for (int hand = 0; hand < Hands.Length; hand++)
        {
            if (Hands[hand].Waits)
            {
                Wait(hand, now);
            }
        }
        if (Flights.All.Count == 0 || !Guard.On)
        {
            return;
        }
        try
        {
            if (Hooks.SubmersedVr && XRSettings.enabled)
            {
                OpenHand(0, now);
                OpenHand(1, now);
            }
            else
            {
                WithoutHands(now);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    public static void Reset()
    {
        for (int hand = 0; hand < Hands.Length; hand++)
        {
            Stop(hand);
            Paces[hand].Clear();
        }
    }

    // ---------- Having a hand on it ----------

    /// <summary>Whether this hand is empty and could keep something.</summary>
    private static bool IsFree(int hand) => !Hands[hand].Waits && InHand.IsFree(hand);

    private static bool MayCatch(Flight flight, float now) =>
        flight.State != FlightState.Real && (!flight.IsMine || flight.Age(now) > OwnAfter) && !IsComing(flight);

    /// <summary>Whether one of your hands has it already, though the thing itself is still on its way.</summary>
    public static bool IsComing(Flight flight)
    {
        foreach (Coming one in Hands)
        {
            if (one.Waits && one.Thrower == flight.Thrower && one.Ticket == flight.Ticket)
            {
                return true;
            }
        }
        return false;
    }

    private static void Catch(int hand, Flight flight, float now, bool toBag = false)
    {
        if (flight.State == FlightState.Real)
        {
            PickUp(hand, flight, toBag);
            return;
        }
        if (flight.IsMine)
        {
            InventoryItem entry = HandCarry.InBag(flight.Item);
            Flights.ComesBack(flight, "you caught it");
            if (entry != null && !toBag)
            {
                InHand.PutBest(hand, entry);
                Haptics.Buzz((Haptics.Hand)hand, 0.06f, 120f, 0.7f);
            }
            return;
        }
        if (!HasRoom(flight.Type))
        {
            return;
        }
        Coming coming = Hands[hand];
        coming.Waits = true;
        coming.Thrower = flight.Thrower;
        coming.Ticket = flight.Ticket;
        coming.Type = flight.Type;
        coming.Id = default;
        coming.Until = now + AnswerWithin;
        coming.ToBag = toBag;
        Throws.TellCaught(flight);
        HandLog.Say("a catch", $"{flight.Type}, {(toBag ? "without a hand" : hand == 0 ? "left hand" : "right hand")}, "
            + $"{(flight.State == FlightState.Lies ? "lay there" : $"{flight.Age(now):F1} s after the throw")}.");
        if (!toBag)
        {
            HandDesk.Occupy(hand, Me);
            Haptics.Buzz((Haptics.Hand)hand, 0.06f, 120f, 0.8f);
        }
    }

    private static bool HasRoom(TechType type)
    {
        if (Inventory.main.HasRoomFor(type))
        {
            return true;
        }
        ErrorMessage.AddError(Language.main.Get("InventoryFull")); // As the game itself says it.
        RefusedPress.Buzz();
        return false;
    }

    /// <summary>In the water it is the real thing by now. Then it is a pickup like any other.</summary>
    private static void PickUp(int hand, Flight flight, bool toBag)
    {
        Pickupable item = flight.Real;
        Flights.Remove(flight);
        if (!item || item.attached || !item.isPickupable || !HasRoom(flight.Type) || !Inventory.main.Pickup(item))
        {
            return;
        }
        InventoryItem entry = HandCarry.InBag(item);
        if (entry != null && !toBag)
        {
            HandOver.IntoHand(hand, entry);
        }
        HandLog.Say("a catch", $"{flight.Type}, out of the water.");
    }

    // ---------- Until it is in the bag ----------

    private static void Wait(int hand, float now)
    {
        Coming coming = Hands[hand];
        InventoryItem entry = coming.Id == default ? null : HandOver.Arrived(coming.Id);
        if (entry != null)
        {
            bool toBag = coming.ToBag;
            Stop(hand);
            if (toBag)
            {
                ItemSounds.PickUp(entry.item.GetTechType(), Player.main.transform.position);
                uGUI_IconNotifier.main.Play(entry.item.GetTechType(), uGUI_IconNotifier.AnimationType.From);
            }
            else
            {
                HandOver.IntoHand(hand, entry);
            }
            return;
        }
        if (now > coming.Until || !Player.main.IsAlive())
        {
            Stop(hand); // When it still comes, it is in the bag.
            return;
        }
        if (!coming.ToBag && !coming.Picture)
        {
            coming.Picture = HandPicture.Make(coming.Type, HelmWheelHands.Wrist(hand), HelmWheelHands.Palm(hand), hand == 0);
        }
    }

    private static void Stop(int hand)
    {
        Coming coming = Hands[hand];
        coming.Waits = false;
        if (coming.Picture)
        {
            UnityEngine.Object.Destroy(coming.Picture);
        }
        coming.Picture = null;
        HandDesk.Vacate(hand, Me);
    }

    /// <summary>The thrower's game has put it into your bag. Now it only has to get here.</summary>
    public static void Comes(ushort thrower, int ticket, Guid id)
    {
        foreach (Coming coming in Hands)
        {
            if (coming.Waits && coming.Thrower == thrower && coming.Ticket == ticket)
            {
                coming.Id = id;
                coming.Until = Time.unscaledTime + ArriveWithin;
            }
        }
    }

    /// <summary>The flight has ended in the thrower's game.</summary>
    /// <param name="isMine">You have it.</param>
    public static void IsOver(ushort thrower, int ticket, bool isMine)
    {
        for (int hand = 0; hand < Hands.Length; hand++)
        {
            Coming coming = Hands[hand];
            if (!isMine && coming.Waits && coming.Id == default && coming.Thrower == thrower && coming.Ticket == ticket)
            {
                Stop(hand);
                RefusedPress.Buzz();
            }
        }
    }

    // ---------- Without closing the hand ----------

    /// <summary>An open hand that waits in the way of it.</summary>
    private static void OpenHand(int hand, float now)
    {
        Transform room = HelmWheelHands.Room;
        if (!room || !HelmWheelHands.IsTracked(hand, now) || !HelmWheelHands.TryWrist(hand, out Vector3 wrist, out Quaternion turn))
        {
            Paces[hand].Clear();
            return;
        }
        Vector3 palm = wrist + turn * HelmWheelHands.Palm(hand);
        bool isStill = Paces[hand].Add(now, room.InverseTransformPoint(palm)).sqrMagnitude < _still * _still;
        if (!isStill || !HelmControls.HandsFree() || HelmWheelInput.Closed(hand) || HandDesk.Has(hand) || !IsFree(hand))
        {
            return;
        }
        foreach (Flight flight in Flights.All)
        {
            if (flight.State is FlightState.Flies or FlightState.Ends && MayCatch(flight, now)
                && flight.Path.FromPath(flight.InRoom(palm), flight.Age(now) - Time.unscaledDeltaTime, flight.Age(now)) <= _open)
            {
                Catch(hand, flight, now);
                return; // The list has changed.
            }
        }
    }

    /// <summary>On a monitor there is no hand to close. So what is thrown right at you goes into your bag.</summary>
    private static void WithoutHands(float now)
    {
        int free = !Hands[0].Waits ? 0 : !Hands[1].Waits ? 1 : -1;
        Player player = Player.main;
        if (free < 0 || !player.IsAlive() || player.currentMountedVehicle || player.cinematicModeActive || WaitScreen.IsWaiting)
        {
            return;
        }
        Vector3 chest = MainCamera.camera.transform.position + Vector3.down * 0.3f;
        foreach (Flight flight in Flights.All)
        {
            if (!flight.IsMine && flight.State == FlightState.Flies && MayCatch(flight, now) && Inventory.main.HasRoomFor(flight.Type)
                && flight.Path.FromPath(flight.InRoom(chest), flight.Age(now) - Time.unscaledDeltaTime, flight.Age(now)) <= _body)
            {
                Catch(free, flight, now, toBag: true);
                return;
            }
        }
    }

    /// <summary>The game's own pointer, with a click. That goes into the bag, as everywhere else in the game.</summary>
    public static void Click(Flight flight)
    {
        int free = !Hands[0].Waits ? 0 : !Hands[1].Waits ? 1 : -1;
        float now = Time.unscaledTime;
        if (free < 0 || flight.State != FlightState.Lies || !MayCatch(flight, now))
        {
            return;
        }
        if (flight.IsMine)
        {
            ItemSounds.PickUp(flight.Type, Player.main.transform.position);
        }
        Catch(free, flight, now, toBag: true);
    }

    // ---------- With a closing hand ----------

    private abstract class Loose : Grab
    {
        private readonly Flight[] _near = new Flight[2];

        public override bool Ready(Player player) => Guard.On && Flights.All.Count > 0 && !player.currentMountedVehicle && MainCamera.camera;

        protected abstract float Distance(Flight flight, Vector3 palm, float now);

        public override float Distance(int hand, HandPlace at)
        {
            _near[hand] = null;
            if (!IsFree(hand))
            {
                return float.MaxValue;
            }
            float best = float.MaxValue, now = Time.unscaledTime;
            foreach (Flight flight in Flights.All)
            {
                float distance = flight.HasRoom ? Distance(flight, at.Palm, now) : float.MaxValue;
                if (distance < best)
                {
                    best = distance;
                    _near[hand] = flight;
                }
            }
            return best;
        }

        public override bool Take(int hand, HandPlace at)
        {
            if (_near[hand] != null)
            {
                Catch(hand, _near[hand], Time.unscaledTime);
                _near[hand] = null;
            }
            return false; // It stays in the hand without the grip.
        }

        public override bool Hold(int hand, HandPlace at) => false;

        public override void LetGo(int hand, bool opened)
        {
        }
    }

    /// <summary>It comes before a friend's hand and everything else that is near: it is there for a moment only.</summary>
    private sealed class Flying : Loose
    {
        public override int Rank => HandDesk.Friend + 5;

        protected override float Distance(Flight flight, Vector3 palm, float now) =>
            flight.State is FlightState.Flies or FlightState.Ends && MayCatch(flight, now)
                ? HandReach.Within(FromPath(flight, palm, now), _reach)
                : float.MaxValue;

        private static float FromPath(Flight flight, Vector3 palm, float now) =>
            flight.Path.FromPath(flight.InRoom(palm), flight.Age(now) - Late, flight.Age(now));

        public override string Missed(int hand, HandPlace at)
        {
            float nearest = 1f, now = Time.unscaledTime;
            foreach (Flight flight in Flights.All)
            {
                if (!flight.IsMine && flight.State == FlightState.Flies && flight.HasRoom)
                {
                    nearest = Mathf.Min(nearest, FromPath(flight, at.Palm, now));
                }
            }
            return nearest < 1f ? $"{nearest:F2} m from what flew by" : null;
        }
    }

    private sealed class Lying : Loose
    {
        public override int Rank => HandDesk.Thing;

        public override string Hint(int hand, out string key)
        {
            key = "throw-take";
            return "Close your grip to take it.";
        }

        protected override float Distance(Flight flight, Vector3 palm, float now)
        {
            if (flight.State == FlightState.Real)
            {
                return flight.Real ? HandReach.Within(Vector3.Distance(flight.Real.transform.position, palm), _reach) : float.MaxValue;
            }
            if (flight.State != FlightState.Lies || !MayCatch(flight, now))
            {
                return float.MaxValue;
            }
            Vector3 thing = flight.Place(now), hand = flight.InRoom(palm);
            float near = HandReach.Within(Vector3.Distance(thing, hand), _reach);
            return near < float.MaxValue || !flight.Dry ? near
                : ThrowRules.OverIt(hand, thing, flight.InRoom(MainCamera.camera.transform.position).y - hand.y);
        }
    }
}
