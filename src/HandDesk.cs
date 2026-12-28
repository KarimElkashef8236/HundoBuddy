using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>Where one of your hands is, in the world.</summary>
internal readonly struct HandPlace
{
    /// <summary>The middle of the palm.</summary>
    public readonly Vector3 Palm;
    public readonly Vector3 Wrist;
    /// <summary>The way the hand is turned, with the axes of the hand's bone.</summary>
    public readonly Quaternion Turn;

    public HandPlace(Vector3 palm, Vector3 wrist, Quaternion turn)
    {
        Palm = palm;
        Wrist = wrist;
        Turn = turn;
    }
}

/// <summary>
/// Something a closing hand can take hold of: a friend, a hull, a tool on your belt. The desk (see HandDesk) finds out
/// which one a grip is meant for, so a Grab only knows its own thing. Hands are 0 for left and 1 for right.
/// </summary>
internal abstract class Grab
{
    /// <summary>When several things are in reach, the highest rank gets the hand, and among equals the nearest one.</summary>
    public abstract int Rank { get; }

    /// <summary>Whether there is any point in looking now. Asked every frame, so it has to be cheap.</summary>
    public abstract bool Ready(Player player);

    /// <summary>How far this hand is from it: 0 when it is right there, float.MaxValue when it is out of reach.</summary>
    public abstract float Distance(int hand, HandPlace at);

    /// <summary>The hand closes on it. False when that is all there was to it, or when there was nothing to take.</summary>
    public abstract bool Take(int hand, HandPlace at);

    /// <summary>Every frame while the hand has it. False when it is done, or can't be held any longer.</summary>
    public abstract bool Hold(int hand, HandPlace at);

    /// <summary>The hand lets go. Not called after Take or Hold returned false.</summary>
    /// <param name="opened">You opened your hand. False when a menu, a lost controller or the like took it away.</param>
    public abstract void LetGo(int hand, bool opened);

    /// <summary>Whether a hand that holds a tool, or the open PDA, can take it as well.</summary>
    public virtual bool WithFullHand(int hand) => false;

    /// <summary>
    /// Whether a hand that something sits in (see HandDesk.Occupy) can take it as well. Only for a place where such things
    /// are put. Everything else would take the thing out of the hand for something it wasn't closed for.
    /// </summary>
    public virtual bool WithThingInHand => false;

    /// <summary>Whether an open hand feels a tick when it comes into reach.</summary>
    public virtual bool Ticks => true;

    /// <summary>
    /// Whether nothing but the closed grip counts while you have it, so it survives the open PDA and a controller that is
    /// out of sight for a moment. Not for anything that goes by where the hand is.
    /// </summary>
    public virtual bool OnlyNeedsTheGrip => false;

    /// <summary>A few words next to an open hand that is in reach, such as "Close your grip to hold on". Null for none.</summary>
    /// <param name="key">Which hint it is. Each is shown a few times (see HandHint).</param>
    public virtual string Hint(int hand, out string key)
    {
        key = null;
        return null;
    }

    /// <summary>
    /// The hand closed and got nothing at all. What the log should say when it was meant for this, such as "0.72 m from
    /// his chest". Null when it was nowhere near. Only asked while this is ready.
    /// </summary>
    public virtual string Missed(int hand, HandPlace at) => null;
}

/// <summary>
/// Decides what a closing hand takes hold of, for everything that isn't fixed to the inside of a ship (see ShipHands).
///
/// By now many things can be grabbed. If each of them watched the grips itself, one fist could do three things at once.
/// So each only says how near a hand is, and this gives the hand to one of them until it opens. In a vehicle the grips
/// are also "up" and "down". As long as one belongs to something here, it isn't (see ButtonReferee).
///
/// Nobody closes a hand at the very moment it arrives. So a fist that comes a little early still takes what it comes to.
/// </summary>
internal static class HandDesk
{
    /// <summary>Ranks. What you reach for on purpose comes before what is just always near you.</summary>
    public const int Body = 10, Thing = 20, Friend = 30, Control = 40, Urgent = 50;

    private const int MaxFailures = 5;
    private const float TickEvery = 0.6f;
    private const float BlindFor = 10f; // Seconds that a hold which only needs the grip lasts without seeing the hand.
    // The same for the others. A headset loses sight of a hand all the time: behind your back, at your hip, too close.
    private const float BlindElse = 1.5f;
    private const float EarlyForThings = 0.35f, EarlyForFriends = 0.6f; // Seconds that a hand may close too soon.

    private sealed class Entry
    {
        public Grab Grab;
        public string Name;
        public bool Ready;
        public int Failures;
    }

    private sealed class Hand
    {
        public readonly WheelGrip Grip = new();
        public Entry Held, Near;
        public HandPlace At;
        public object Occupant;
        public int TookAt = -100;
        public float NextTick, SeenAt, ClosedAt = -100f, FistAt = -100f;
        public bool WasClosed = true, Misses, HasTaken;
    }

    private static readonly List<Entry> Entries = new();
    private static readonly Hand[] Hands = { new(), new() };
    private static object _only;

    /// <summary>Whether SteamVR knows its buttons. In the main menu it doesn't yet.</summary>
    public static bool CanRead { get; private set; }

    /// <summary>Called once per thing, from Register.</summary>
    public static void Add(string name, Grab grab) => Entries.Add(new Entry { Name = name, Grab = grab });

    /// <summary>Whether this hand holds on to one of these things, or took one a moment ago.</summary>
    public static bool Has(int hand) => Hands[hand].Held != null || Time.frameCount - Hands[hand].TookAt <= 1;

    /// <summary>Whether this hand is closed around one of these things right now.</summary>
    public static bool Holds(int hand) => Hands[hand].Held != null;

    /// <summary>Whether this hand has something of HundoBuddy's in it or on it, so it can't do anything else.</summary>
    public static bool Busy(int hand) => _only != null || Hands[hand].Occupant != null || Has(hand);

    /// <summary>
    /// This closed hand has taken something already, though it may have nothing any more: a tool from your belt goes on in
    /// the game's own hands. So it takes nothing else before it has been open.
    /// </summary>
    public static bool HasTaken(int hand) => Hands[hand].HasTaken;

    /// <summary>When this hand closed, in unscaled time.</summary>
    public static float ClosedAt(int hand) => Hands[hand].ClosedAt;

    /// <summary>Whether this hand's grip belongs to the desk right now, so it doesn't mean "up" or "down".</summary>
    public static bool Claims(int hand) => Hands[hand].Grip.Claimed;

    /// <summary>Whether a game such as table tennis has both hands.</summary>
    public static bool HasBoth => _only != null;

    /// <summary>Whether this hand is closed around something, or has just closed, so its trigger is only a finger.</summary>
    public static bool IsFist(int hand, float now, float within) => Has(hand) || now - Hands[hand].FistAt < within;

    /// <summary>Whether this hand is open and would take something if it closed, so a pulled trigger may be the start of that.</summary>
    public static bool MayClose(int hand, float now) => Hands[hand].Grip.Trigger(now) == TriggerUse.Wait;

    /// <summary>What sits in this hand, such as a clipped torch. Null when nothing does.</summary>
    public static object Occupant(int hand) => Hands[hand].Occupant;

    /// <summary>Puts something into a hand for as long as you like. False when there is something already.</summary>
    public static bool Occupy(int hand, object who)
    {
        Hand mine = Hands[hand];
        if (mine.Occupant != null && !ReferenceEquals(mine.Occupant, who))
        {
            return false;
        }
        mine.Occupant = who;
        return true;
    }

    public static void Vacate(int hand, object who)
    {
        if (ReferenceEquals(Hands[hand].Occupant, who))
        {
            Hands[hand].Occupant = null;
        }
    }

    /// <summary>A game with both hands, such as table tennis: until it ends, a closing hand means nothing else.</summary>
    public static bool TakeBoth(object who)
    {
        if (_only != null && !ReferenceEquals(_only, who))
        {
            return false;
        }
        _only = who;
        return true;
    }

    public static void GiveBack(object who)
    {
        if (ReferenceEquals(_only, who))
        {
            _only = null;
        }
    }

    /// <summary>Lets go of whatever this hand has here, as if something had taken it away.</summary>
    public static void Release(int hand) => Drop(Hands[hand], hand);

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (!Hooks.SubmersedVr)
        {
            return;
        }
        Player player = Player.main;
        // Sitting at the helm counts as a cinematic. There the grips belong to the wheel and what stands beside it.
        bool seated = HelmControls.Steering();
        bool fine = _only == null && player && Inventory.main && XRSettings.enabled && !WaitScreen.IsWaiting && player.IsAlive()
            && (!player.cinematicModeActive || seated);
        bool able = fine && HelmControls.HandsFree() && HelmWheelInput.Ready();
        CanRead |= able;
        if (fine && !able && KeepsUnderPda(player))
        {
            return;
        }
        bool any = false;
        foreach (Entry entry in Entries)
        {
            entry.Ready = able && (!seated || entry.Grab is IAtTheHelm) && entry.Failures <= MaxFailures && IsReady(entry, player);
            any |= entry.Ready;
        }
        if (!any)
        {
            Rest(0);
            Rest(1);
            return;
        }
        Follow(0, player);
        Follow(1, player);
    }

    /// <summary>
    /// The PDA is in your left hand. The right one can hang on to a ship or pull a friend meanwhile, but takes nothing new.
    /// </summary>
    private static bool KeepsUnderPda(Player player)
    {
        Entry kept = Hands[1].Held;
        PDA pda = kept != null && kept.Grab.OnlyNeedsTheGrip ? player.GetPDA() : null;
        // Asked in this order, because the second one builds the PDA's screen when there is none yet. It is false in the menu.
        if (!pda || !pda.isInUse || !pda.isFocused)
        {
            return false;
        }
        foreach (Entry entry in Entries)
        {
            entry.Ready = false;
        }
        kept.Ready = kept.Failures <= MaxFailures && IsReady(kept, player);
        Rest(0); // First, so that whoever hangs by both hands goes on hanging by the right one.
        Follow(1, player);
        return true;
    }

    public static void Reset()
    {
        Drop(Hands[0], 0);
        Drop(Hands[1], 1);
        Hands[0].Occupant = Hands[1].Occupant = null;
        _only = null;
    }

    private static bool IsReady(Entry entry, Player player)
    {
        try
        {
            return entry.Grab.Ready(player);
        }
        catch (Exception e)
        {
            Failed(entry, e);
            return false;
        }
    }

    private static void Follow(int index, Player player)
    {
        Hand hand = Hands[index];
        float now = Time.unscaledTime;
        bool closed = HelmWheelInput.Closed(index);
        hand.HasTaken &= closed;
        // An unseen hand still has a place: SteamVR guesses it, and it goes with you.
        bool placed = HelmWheelHands.TryWrist(index, out Vector3 wrist, out Quaternion turn) && Place(hand, index, wrist, turn);
        bool tracked = HelmWheelHands.IsTracked(index, now) && placed;
        if (ShipHands.IsHolding(index == 0) || HelmWheel.IsHolding(index == 0))
        {
            Rest(index);
            return;
        }
        if (hand.Held is { Ready: false })
        {
            Drop(hand, index);
        }
        Entry near = tracked && hand.Held == null ? Nearest(index, hand.At, IsFull(index, player), hand.Occupant != null) : null;
        if (hand.Occupant != null && near == null)
        {
            Rest(index, EarlyForFriends); // A fist with a bottle in it can still come to a friend who has passed out.
            return;
        }
        if (tracked)
        {
            hand.SeenAt = now;
        }
        bool keeps = tracked || (hand.Held != null && (placed || hand.Held.Grab.OnlyNeedsTheGrip) && now - hand.SeenAt < BlindTime(hand.Held.Grab));
        bool took = hand.Grip.Step(closed, near != null, keeps && hand.Held != null, now,
            EarlyFor(near?.Grab.Rank));
        FollowMiss(hand, index, closed, tracked, now);
        if (hand.Held != null && !hand.Grip.Holding)
        {
            LetGo(hand, index, opened: keeps && !closed);
        }
        else if (took)
        {
            Take(hand, index, near);
        }
        else if (hand.Held != null)
        {
            Keep(hand, index);
        }
        else if (!closed)
        {
            ComesNear(hand, index, near, now);
        }
    }

    // A lever has to know where the hand is, or it moves the ship by itself.
    private static float BlindTime(Grab grab) => grab.OnlyNeedsTheGrip ? BlindFor : grab.Rank == Control ? 0f : BlindElse;

    /// <summary>A hand that closed and still has nothing when it can't get anything any more. The log says how far away it was.</summary>
    private static void FollowMiss(Hand hand, int index, bool closed, bool tracked, float now)
    {
        if (closed && !hand.WasClosed)
        {
            hand.ClosedAt = now;
            hand.Misses = true;
        }
        hand.WasClosed = closed;
        hand.Misses &= !hand.Grip.Holding && !hand.Grip.Claimed && hand.Occupant == null;
        if (!hand.Misses || (closed && now - hand.ClosedAt < EarlyForFriends))
        {
            return;
        }
        hand.Misses = false;
        foreach (Entry entry in Entries)
        {
            try
            {
                string why = entry.Ready ? entry.Grab.Missed(index, hand.At) : null;
                if (why != null)
                {
                    HandLog.Say(entry.Name, $"{(index == 0 ? "left" : "right")} hand closed on nothing, {why}{(tracked ? "" : ", hand not seen")}.");
                }
            }
            catch (Exception e)
            {
                Failed(entry, e);
            }
        }
    }

    private static bool Place(Hand hand, int index, Vector3 wrist, Quaternion turn)
    {
        hand.At = new HandPlace(wrist + turn * HelmWheelHands.Palm(index), wrist, turn);
        return true;
    }

    private static bool IsFull(int hand, Player player)
    {
        if (hand == 1)
        {
            return Inventory.main.GetHeld() != null;
        }
        PDA pda = player.GetPDA();
        return pda && pda.isInUse;
    }

    private static Entry Nearest(int index, HandPlace at, bool full, bool hasThing)
    {
        Entry best = null;
        float nearest = float.MaxValue;
        bool shipFirst = ShipHands.Reaches(index);
        foreach (Entry entry in Entries)
        {
            if (!entry.Ready || (full && !entry.Grab.WithFullHand(index)) || (hasThing && !entry.Grab.WithThingInHand)
                || (shipFirst && entry.Grab.Rank < Friend))
            {
                continue;
            }
            float distance;
            try
            {
                distance = entry.Grab.Distance(index, at);
            }
            catch (Exception e)
            {
                Failed(entry, e);
                continue;
            }
            if (distance < float.MaxValue && Wins(entry.Grab.Rank, distance, best?.Grab.Rank, nearest))
            {
                best = entry;
                nearest = distance;
            }
        }
        return best;
    }

    /// <summary>Whether a thing in reach gets the hand rather than the best one so far, if there is one.</summary>
    internal static bool Wins(int rank, float distance, int? bestRank, float bestDistance) =>
        bestRank == null || rank > bestRank || (rank == bestRank && distance < bestDistance);

    private static void Take(Hand hand, int index, Entry entry)
    {
        hand.Near = entry;
        hand.TookAt = Time.frameCount;
        hand.FistAt = Time.unscaledTime;
        hand.HasTaken = true;
        try
        {
            if (entry.Grab.Take(index, hand.At))
            {
                hand.Held = entry;
                Haptics.Buzz((Haptics.Hand)index, 0.04f, 120f, 0.8f);
            }
        }
        catch (Exception e)
        {
            Failed(entry, e);
        }
    }

    private static void Keep(Hand hand, int index)
    {
        Entry held = hand.Held;
        hand.Held = null; // It only has it again when that went well.
        try
        {
            if (held.Grab.Hold(index, hand.At))
            {
                hand.Held = held;
            }
        }
        catch (Exception e)
        {
            Failed(held, e);
        }
    }

    private static void ComesNear(Hand hand, int index, Entry near, float now)
    {
        if (near != null)
        {
            string text = near.Grab.Hint(index, out string key);
            HandHint.Near(index, key, text);
        }
        if (ReferenceEquals(near, hand.Near))
        {
            return;
        }
        hand.Near = near;
        if (near != null && near.Grab.Ticks && now >= hand.NextTick)
        {
            hand.NextTick = now + TickEvery;
            Haptics.InReach(index);
        }
    }

    private static void LetGo(Hand hand, int index, bool opened)
    {
        Entry held = hand.Held;
        hand.Held = null;
        try
        {
            held.Grab.LetGo(index, opened);
        }
        catch (Exception e)
        {
            Failed(held, e);
        }
    }

    private static void Drop(Hand hand, int index)
    {
        hand.Near = null;
        if (hand.Held != null)
        {
            LetGo(hand, index, opened: false);
        }
    }

    /// <summary>
    /// Seconds that a hand may close before it arrives. While nothing is near, nobody knows yet what it will come to, so the
    /// longest time counts. It is asked again once something is.
    /// </summary>
    internal static float EarlyFor(int? rank) => rank == null || rank >= Friend ? EarlyForFriends : EarlyForThings;

    /// <summary>Something is in the way of the hand.</summary>
    /// <param name="early">Seconds that a grip which stays closed can still take something afterwards.</param>
    private static void Rest(int index, float early = 0f)
    {
        Hand hand = Hands[index];
        hand.WasClosed = !CanRead || HelmWheelInput.Closed(index);
        hand.Misses = false;
        hand.Grip.Step(hand.WasClosed, false, false, Time.unscaledTime, early);
        Drop(hand, index);
    }

    private static void Failed(Entry entry, Exception e)
    {
        entry.Failures++;
        Plugin.LogOnce("hand-desk-" + entry.Name, $"{entry.Name}: taking hold of it went wrong. It is left alone if this keeps happening. {e}");
    }
}
