using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Hang on: close your empty hand on a friend's Seamoth or Prawn Suit, on the hull of the Cyclops or on a reefback, and it
/// takes you along until you open your hand.
///
/// Your place is kept in the axes of the thing, so it stays the same however the thing moves. Only your own game moves
/// you, through the speed of your ordinary swimming (see HangMotor), so walls and the ground stop you as always. Nothing
/// ever turns your view: when the ship turns, your place goes round with it and you keep looking where you looked.
///
/// A ship takes you along while a friend is aboard. The rails beside its hatch (see ShipOutfit) can always be held, because
/// they ask for a hand.
///
/// On a hull you hang by your hand: pull your arm in and you come closer, as when climbing. On a Prawn Suit, which walks,
/// jumps and leans, that would be sickening. There are three fixed places on it instead, on its shoulders and on its
/// back, and jumps are softened.
///
/// Both hands can have hold of the same thing. You hang by the one that took hold last, and when that one opens, by the
/// other. After letting go, the rest of a ship at full speed would run into you. So you keep up with it for a moment, in
/// which you can take hold again, and then drift aside until it can pass you.
/// </summary>
internal static class HangOn
{
    private const float LookEvery = 0.25f, BlockedFor = 0.3f;
    private const float Nearby = 2.6f;
    private const float Doubt = 0.25f;        // Seconds that something may be in the way.
    private const float SayAgain = 20f;
    private const float FreeAir = float.PositiveInfinity;
    private const float CoastFor = 2.5f, AsideFor = 5f, LongestShip = 60f;

    // Not constants, so they can be tried out while the game runs. Metres and seconds.
    private static float _reachHull = 0.32f, _reachSmall = 0.3f, _reachSuit = 0.45f, _reachBack = 0.35f;
    private static float _suitFrom = 0.6f;    // Above the middle of the suit. Its legs are no place for a hand.
    private static float _room = 0.5f;        // Between you and a hull that turns towards you.
    private static float _armTime = 0.06f;    // Smooths the shaking of a hand.
    private static float _longArm = 1.2f;
    private static float _climbTime = 0.8f;   // To a place on the suit.
    private static float _highest = 0.05f;    // Your eyes above the water: you can breathe there, and still swim.
    private static float _pain = 2f;          // Health lost at once that makes you let go.
    private static float _leeway = 0.12f;     // The hand was within reach a moment ago, so it doesn't close on nothing.
    private static float _slow = 3f;          // A slower ship may bump into you after you let go.
    private static float _body = 0.6f;        // How much room you need for a ship to pass you.

    private static readonly HangCrew Crew = new();
    private static readonly List<HangThing> Near = new();
    private static readonly LetThrough Pass = new();
    private static readonly Collider[] Found = new Collider[64];
    private static readonly RaycastHit[] Between = new RaycastHit[16];
    private static readonly Dictionary<HangEnd, float> Said = new();
    private static readonly Vector3[] Arms = new Vector3[2]; // From each palm to you, as last seen, in the world.

    private static ConfigEntry<bool> _vehicles, _suits, _hull;

    // What you hold.
    private static HangThing _thing;
    private static int _hand, _checkedIn = -100;
    private static Vector3 _palm, _outward;   // In the axes of the thing.
    private static float _space;
    private static Vector3 _arm;              // From your palm to you, in the world.
    private static bool _seated;
    private static Vector3 _from, _seat;      // On a suit: where you were, and where you belong. In its axes.
    private static int _seatNumber;
    private static bool _seatHasHandle;
    private static float _since, _health, _doubt, _heldUp, _blocked, _gap;
    private static HangEnd _doubted;
    private static bool _low, _explained;
    private static bool _both;                // The other hand has hold of it as well,
    private static Vector3 _otherOutward;     // where this is away from the hull.

    private static float _nextLook, _coastUntil;
    private static Player.MotorMode _motor;

    // The ship you have let go of, while it may still run into you.
    private static HangThing _behind;
    private static bool _comes;
    private static float _letGoAt;

    /// <summary>What you hang on to, or null.</summary>
    public static HangThing Thing => _thing;

    /// <summary>The hand that holds. 0 left, 1 right.</summary>
    public static int Hand => _hand;

    /// <summary>You have let go, but still have the speed.</summary>
    public static bool Coasting => _thing == null && Time.time < _coastUntil;

    /// <summary>Something to take hold of is close.</summary>
    public static bool AnyNear => _thing != null || Near.Count > 0;

    public static void Bind(ConfigFile config)
    {
        _vehicles = config.Bind("Vehicles", "HangOnToSeamoth", true,
            "Under water in VR, close your empty hand on the Seamoth a friend drives, and it takes you along. Open your hand to let go.");
        _suits = config.Bind("Vehicles", "RideOnPrawnSuit", true,
            "Under water in VR, close your empty hand on a shoulder or the back of a friend's Prawn Suit, and it carries you. "
            + "Your other hand can use a tool. Open your hand to let go.");
        _hull = config.Bind("Cyclops", "HoldOnToHull", true,
            "Under water in VR, close your empty hand on the outside of the Cyclops while a friend is aboard, and it takes you along.");
    }

    private static bool Wanted(HangKind kind) => HangMotor.On && kind switch
    {
        HangKind.Seamoth => _vehicles.Value,
        HangKind.Prawn => _suits.Value,
        HangKind.Hull => _hull.Value,
        _ => ReefbackRide.On,
    };

    /// <summary>
    /// Whether you swim, with nothing else going on. Also with your head out of the water: Player.IsSwimming says no then,
    /// and a ship that came up for air would shake you off.
    /// </summary>
    internal static bool Swims(Player player) =>
        player && player.IsUnderwaterForSwimming() && player.GetMode() == Player.Mode.Normal && !player.cinematicModeActive
        && !player.currentSub && !player.currentEscapePod && !player.currentMountedVehicle && player.IsAlive() && !WaitScreen.IsWaiting;

    /// <summary>Called every frame, after the desk has looked at your hands.</summary>
    public static void Tick()
    {
        Player player = Player.main;
        if (!Swims(player))
        {
            LetGo(HangEnd.Taken);
            Near.Clear();
            Pass.Close(now: true); // Aboard, the same parts are the floor under your feet.
            _coastUntil = 0f;
            _behind = null;
            return;
        }
        if (_behind != null)
        {
            LookBehind(player.transform.position);
        }
        float now = Time.unscaledTime;
        if (now < _nextLook && player.motorMode == _motor) // Another way of swimming: see LetThrough.Renew.
        {
            return;
        }
        _nextLook = now + LookEvery;
        _motor = player.motorMode;
        if (_thing == null)
        {
            Pass.Close(now: false);
        }
        else
        {
            Pass.Open(player.playerController.underWaterController.GetCollider(), player.playerController.groundController.GetCollider(),
                _thing.Body, player.transform.position);
        }
        LookAround(player.transform.position);
    }

    private static void LookAround(Vector3 me)
    {
        if (!Hooks.SubmersedVr || !NitroxBridge.InSession(out _))
        {
            Near.Clear();
            return;
        }
        Crew.Ask();
        for (int i = Near.Count - 1; i >= 0; i--)
        {
            if (!Offers(Near[i]) || (Near[i].Body.ClosestPointOnBounds(me) - me).sqrMagnitude > 4f * Nearby * Nearby)
            {
                Near.RemoveAt(i);
            }
        }
        int count = Physics.OverlapSphereNonAlloc(me, Nearby, Found, HangThing.Solid, QueryTriggerInteraction.Ignore);
        Rigidbody asked = null; // A ship has many parts.
        for (int i = 0; i < count; i++)
        {
            Rigidbody body = Found[i].attachedRigidbody;
            if (!body || ReferenceEquals(body, asked) || Of(body) != null)
            {
                continue;
            }
            asked = body;
            if (HangThing.Of(body) is HangThing thing && Offers(thing))
            {
                Near.Add(thing);
            }
        }
    }

    private static bool Offers(HangThing thing) =>
        thing.IsThere && Wanted(thing.Kind) && (thing.HasFriend(Crew) || ShipOutfit.HasRails(thing.Ship));

    /// <summary>With no friend in it, a ship offers only its rails.</summary>
    private static bool Offers(HangThing thing, Vector3 palm) =>
        thing.HasFriend(Crew) || ShipOutfit.RailNear(thing.Ship, palm, null, 0f, out _);

    private static HangThing Of(Rigidbody body)
    {
        foreach (HangThing thing in Near)
        {
            if (thing.Body == body)
            {
                return thing;
            }
        }
        return null;
    }

    /// <summary>Called once per frame, when everything is where it will be drawn.</summary>
    public static void Look()
    {
        foreach (HangThing thing in Near)
        {
            if (thing.IsThere)
            {
                thing.Look();
            }
        }
        Watch(_thing);
        Watch(_behind);
        if (_thing is { Kind: HangKind.Reefback } && _thing.Motion.Jump != Vector3.zero)
        {
            ReefbackRide.ComeAlong(_thing);
        }
    }

    private static void Watch(HangThing thing)
    {
        if (thing != null && !Near.Contains(thing) && thing.IsThere)
        {
            thing.Look();
        }
    }

    // ---------- Taking hold ----------

    /// <summary>What a hand could take hold of, and where.</summary>
    internal struct Touch
    {
        public HangThing Thing;
        public Vector3 Surface, Outward; // In the world, where the thing is at this moment.
        public Vector3 Late;             // See HangThing.StillToGo.
        public float Distance;
    }

    /// <summary>The nearest thing within reach of a palm. False when there is none.</summary>
    internal static bool Reach(Vector3 palm, out Touch touch, float leeway = 0f)
    {
        touch = new Touch { Distance = float.MaxValue };
        if (Near.Count == 0)
        {
            return false;
        }
        Vector3 me = Player.main.transform.position;
        int count = Physics.OverlapSphereNonAlloc(palm, _reachSuit + 0.25f, Found, HangThing.Solid, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider part = Found[i];
            HangThing thing = part.attachedRigidbody ? Of(part.attachedRigidbody) : null;
            if (thing == null || !thing.IsThere || !thing.Motion.Sure)
            {
                continue;
            }
            Vector3 late = thing.StillToGo, there = palm - late;
            if ((thing.Kind == HangKind.Prawn && thing.FromWorld(there).y < _suitFrom)
                || !Measure(part, there, me - late, out Vector3 surface, out Vector3 outward))
            {
                continue;
            }
            float distance = Vector3.Distance(surface, there);
            if (distance < touch.Distance && distance < Furthest(thing.Kind) + leeway && Offers(thing, there))
            {
                touch = new Touch { Thing = thing, Surface = surface, Outward = outward, Late = late, Distance = distance };
            }
        }
        return touch.Thing != null;
    }

    private static float Furthest(HangKind kind) => kind switch
    {
        HangKind.Seamoth => _reachSmall,
        HangKind.Prawn => _reachSuit,
        HangKind.Hull => _reachHull,
        _ => _reachBack,
    };

    /// <summary>The point of its surface where this hand is, seen from you: your hand can be inside, nothing stops it.</summary>
    private static bool Measure(Collider part, Vector3 palm, Vector3 me, out Vector3 surface, out Vector3 outward)
    {
        Vector3 way = palm - me;
        float length = way.magnitude;
        if (length > 0.01f && part.Raycast(new Ray(me, way / length), out RaycastHit hit, length + _reachSuit))
        {
            surface = hit.point;
            outward = hit.normal;
            return true;
        }
        surface = palm;
        outward = length > 0.01f ? -way / length : Vector3.up;
        if (part is not (BoxCollider or SphereCollider or CapsuleCollider) && part is not MeshCollider { convex: true })
        {
            return false; // Unity can't tell for other shapes.
        }
        surface = part.ClosestPoint(palm);
        Vector3 off = palm - surface;
        if (off.sqrMagnitude > 0.0001f)
        {
            outward = off.normalized;
        }
        return true;
    }

    /// <summary>The hand closes. The other one may have hold already: hand over hand, you climb along.</summary>
    public static bool Take(int hand, HandPlace at)
    {
        Player player = Player.main;
        Physics.SyncTransforms(); // For the physics, a ship is where it was in its last step.
        if (!Swims(player) || !Reach(at.Palm, out Touch touch, _leeway) || AirLeft(player) <= HangRules.LastAir)
        {
            return false;
        }
        HangThing thing = touch.Thing;
        bool same = ReferenceEquals(_thing, thing), both = same && hand != _hand;
        Transform handle = null;
        HandBar bar = HandleRules.Bar;
        if (thing.Kind == HangKind.Hull)
        {
            handle = ShipOutfit.RailNear(thing.Ship, at.Palm - touch.Late, both ? HangHands.HandleOf(1 - hand) : null,
                HangHands.AlongOf(1 - hand), out float along);
            bar = RailRules.BarAt(along);
            if (!handle && !thing.HasFriend(Crew))
            {
                return false; // Your other fist takes up the place where this one would go.
            }
        }
        _both = both;
        if (!_both)
        {
            HangHands.TakeOff(1 - hand);
        }
        _otherOutward = _outward;
        Vector3 me = player.transform.position;
        _hand = hand;
        _arm = Arms[hand] = Vector3.ClampMagnitude(me - at.Palm, _longArm);
        _palm = thing.FromWorld(at.Palm - touch.Late);
        _outward = Quaternion.Inverse(thing.Rotation) * touch.Outward;
        _space = Mathf.Clamp(Vector3.Dot(_arm, touch.Outward), 0f, _room);
        Vector3 shown = thing.FromWorld(touch.Surface);
        bool rode = same && _seated;
        _seated = thing.Kind == HangKind.Prawn;
        if (_seated)
        {
            _seatNumber = PrawnSeats.NumberFor(_palm);
            Transform there = GrabHandles.At(thing.Vehicle, _seatNumber);
            _seatHasHandle = there;
            PrawnSeats.Seat seat = PrawnSeats.Of(_seatNumber, _seatHasHandle);
            bool moves = !rode || seat.Eyes != _seat;
            if (!_both || moves)
            {
                shown = seat.Handle; // Otherwise your other hand is there already.
                handle = there;
            }
            if (moves)
            {
                Sit(seat, thing.FromWorld(me - touch.Late));
            }
        }
        else if (thing.Kind == HangKind.Seamoth)
        {
            // Only the hand that you see goes there. You stay where you are, so nothing pulls at your view.
            handle = GrabHandles.Near(thing.Vehicle, at.Palm - touch.Late, _both ? HangHands.HandleOf(1 - hand) : null);
        }
        _thing = thing;
        _health = player.liveMixin.health;
        _doubt = _heldUp = _blocked = _gap = 0f;
        _checkedIn = Time.frameCount;
        _coastUntil = 0f;
        _behind = null;
        if (!same)
        {
            _low = false;
            Pass.Open(player.playerController.underWaterController.GetCollider(), player.playerController.groundController.GetCollider(),
                thing.Body, me);
        }
        if (handle)
        {
            HangHands.PutOn(hand, thing, handle, bar, at);
        }
        else
        {
            HangHands.Put(hand, thing, shown, at);
        }
        HangFriends.Tell(thing, hand, on: true);
        if (!_explained)
        {
            _explained = true;
            GameMessages.Show("You are holding on. Open your hand to let go.");
        }
        return true;
    }

    /// <summary>You glide over to that seat.</summary>
    private static void Sit(PrawnSeats.Seat seat, Vector3 from)
    {
        _from = from;
        _seat = seat.Eyes;
        _since = Time.time;
    }

    /// <summary>
    /// The handle you ride at was put up or taken away just now, by its setting for example. Your hand goes to where it holds
    /// on from then on, and you an arm behind it.
    /// </summary>
    private static void SitAnew(int hand, HandPlace at, Transform handle)
    {
        _seatHasHandle = handle;
        PrawnSeats.Seat seat = PrawnSeats.Of(_seatNumber, _seatHasHandle);
        Sit(seat, Place());
        if (handle)
        {
            HangHands.PutOn(hand, _thing, handle, HandleRules.Bar, at);
        }
        else
        {
            HangHands.Put(hand, _thing, seat.Handle, at);
        }
    }

    // ---------- Holding ----------

    /// <summary>Every frame while the desk says that this hand is closed. False when it is over.</summary>
    public static bool Hold(int hand, HandPlace at)
    {
        if (_thing == null)
        {
            return false;
        }
        Player player = Player.main;
        if (HelmWheelHands.IsTracked(hand, Time.unscaledTime)) // Otherwise the hand is where it was last seen, and you aren't.
        {
            Arms[hand] = Vector3.ClampMagnitude(player.transform.position - at.Palm, _longArm);
        }
        if (hand == 1 && Inventory.main.GetHeld() != null) // You took out a tool with it.
        {
            HandLetGo(hand, opened: false);
            return false;
        }
        if (hand == _hand || _both)
        {
            HangHands.Keep(hand);
        }
        if (hand != _hand)
        {
            return _both; // Otherwise you hang on to something else now.
        }
        Transform handle = _seated ? GrabHandles.At(_thing.Vehicle, _seatNumber) : null;
        if (_seated && handle != _seatHasHandle)
        {
            SitAnew(hand, at, handle);
        }
        _arm = Vector3.Lerp(_arm, Arms[hand], 1f - Mathf.Exp(-Time.deltaTime / _armTime));
        HangEnd why = Why(player);
        if (why != HangEnd.None)
        {
            LetGo(why);
            return false;
        }
        _checkedIn = Time.frameCount;
        return true;
    }

    private static HangEnd Why(Player player)
    {
        if (!Swims(player))
        {
            return HangEnd.Taken;
        }
        if (!_thing.IsThere || !Wanted(_thing.Kind) || !(_thing.HasFriend(Crew) || HoldsRail))
        {
            return HangEnd.Gone;
        }
        float lost = _health - player.liveMixin.health;
        _health = player.liveMixin.health;
        if (lost >= _pain)
        {
            return HangEnd.Hurt;
        }
        _blocked = IsBlocked(player) ? _blocked + Time.deltaTime : 0f;
        if (_heldUp > Doubt || _blocked > BlockedFor)
        {
            return HangEnd.HeldUp;
        }
        float air = AirLeft(player);
        WarnOfAir(player, air);
        HangMotion motion = _thing.Motion;
        Vector3 place = Place();
        float over = motion.At(place, Time.time).y - Highest(player);
        HangEnd why = HangRules.Why(_gap, motion.SpeedAt(place).magnitude, motion.SwingAt(_seated ? place : _palm).magnitude, over, air,
            _thing.Kind);
        _doubt = why == HangEnd.None || why != _doubted ? 0f : _doubt + Time.deltaTime;
        _doubted = why;
        return HangRules.MayPass(why, _gap, over) && _doubt < HangRules.Patience(why) ? HangEnd.None : why;
    }

    /// <summary>With either hand.</summary>
    private static bool HoldsRail => _thing.Kind == HangKind.Hull && (HangHands.HandleOf(0) || HangHands.HandleOf(1));

    /// <summary>Whether something solid is between you and your place, other than what you hold.</summary>
    private static bool IsBlocked(Player player)
    {
        Vector3 me = player.transform.position;
        Vector3 way = _thing.ToWorld(Place()) - me;
        float length = way.magnitude;
        if (length < 0.4f)
        {
            return false;
        }
        int count = Physics.RaycastNonAlloc(me, way / length, Between, length, LayerID.DefaultCollisionMask,
            QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Rigidbody body = Between[i].rigidbody;
            if (body != _thing.Body && (!body || body.isKinematic) && body != player.rigidBody) // Fish don't count.
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>In seconds, at this depth. Infinite when the game doesn't need any.</summary>
    private static float AirLeft(Player player)
    {
        if (!GameModeUtils.RequiresOxygen())
        {
            return FreeAir;
        }
        bool rebreather = Inventory.main.equipment.GetCount(TechType.Rebreather) > 0;
        return player.GetOxygenAvailable() / (rebreather ? 1f : AirUse(player.GetDepthClass()));
    }

    /// <summary>Seconds of air that one second costs, as in Player.GetOxygenPerBreath and Player.GetBreathPeriod.</summary>
    internal static float AirUse(Ocean.DepthClass depth) => depth switch
    {
        Ocean.DepthClass.Unsafe => 1.5f,
        Ocean.DepthClass.Crush => 2f,
        _ => 1f,
    };

    // The game says it as well, but the driver has the say about how deep you go. So your hand feels it early.
    private static void WarnOfAir(Player player, float air)
    {
        bool low = air < TroubleWatch.LowAirBelow(player.GetOxygenCapacity());
        if (low && !_low)
        {
            Haptics.Buzz((Haptics.Hand)_hand, 0.12f, 60f, 0.8f);
            Haptics.Buzz((Haptics.Hand)_hand, 0.12f, 60f, 0.8f, 0.25f);
            GameMessages.Show("Your air is getting low.");
        }
        _low = low;
    }

    /// <summary>The grip opened, or a menu or the like took your hands.</summary>
    public static void HandLetGo(int hand, bool opened)
    {
        if (_thing == null)
        {
            return;
        }
        if (hand != _hand)
        {
            if (_both)
            {
                _both = false;
                HangHands.TakeOff(hand);
            }
        }
        else if (_both)
        {
            HangByOther(); // A menu takes that one as well, right after this.
        }
        else
        {
            PDA pda = Player.main ? Player.main.GetPDA() : null;
            bool isPda = !opened && hand == 0 && pda && pda.isInUse;
            LetGo(opened ? HangEnd.Opened : HangEnd.Taken);
            if (isPda)
            {
                GameMessages.Show("Your left hand has the PDA, so you let go. Hold on with the right one next time.");
            }
        }
    }

    /// <summary>The hand you hung by has opened, but the other one still has hold. You go on from where you are now.</summary>
    private static void HangByOther()
    {
        HangHands.TakeOff(_hand);
        _both = false;
        _hand = 1 - _hand;
        _arm = Arms[_hand];
        _palm = _thing.FromWorld(Player.main.transform.position - _arm - _thing.StillToGo);
        _outward = _otherOutward;
        _space = Mathf.Clamp(Vector3.Dot(_arm, _thing.Rotation * _outward), 0f, _room);
        HangFriends.Tell(_thing, _hand, on: true);
    }

    private static void LetGo(HangEnd why)
    {
        if (_thing == null)
        {
            return;
        }
        HangThing thing = _thing;
        _thing = null;
        _both = false;
        _coastUntil = Time.time + CoastFor;
        _behind = thing.Kind == HangKind.Hull && why is not (HangEnd.HeldUp or HangEnd.Gone) ? thing : null;
        _letGoAt = Time.time;
        _comes = false; // Tick finds out.
        HangHands.TakeOff(0);
        HangHands.TakeOff(1);
        HangFriends.Tell(thing, _hand, on: false);
        if (why == HangEnd.Opened)
        {
            return;
        }
        Haptics.Buzz((Haptics.Hand)_hand, 0.05f, 80f, 0.7f); // You didn't do it yourself, so your hand should know.
        Haptics.Buzz((Haptics.Hand)_hand, 0.05f, 80f, 0.7f, 0.12f);
        Plugin.Verbose($"Let go of a {thing.Kind}: {why}.");
        if (Text(why) is string text && !(Said.TryGetValue(why, out float at) && Time.unscaledTime - at < SayAgain))
        {
            Said[why] = Time.unscaledTime;
            GameMessages.Show(text);
        }
    }

    internal static string Text(HangEnd why) => why switch
    {
        HangEnd.HeldUp => "Something was in the way, so you let go.",
        HangEnd.Torn => "It was too fast, and you lost your grip.",
        HangEnd.Swung => "It turned too fast, and you lost your grip.",
        HangEnd.Hurt => "That hurt, and you lost your grip.",
        HangEnd.Air => "You let go, because your air is nearly gone.",
        HangEnd.Surface => "It left the water, so you let go.",
        _ => null,
    };

    /// <summary>Whether the ship you let go of is about to run into you: some of it is behind you on its way.</summary>
    private static void LookBehind(Vector3 me)
    {
        _comes = false;
        if (Time.time - _letGoAt < AsideFor && _behind.IsThere)
        {
            Vector3 speed = _behind.Motion.SpeedAt(_behind.FromWorld(me));
            int count = speed.sqrMagnitude < _slow * _slow ? 0
                : Physics.SphereCastNonAlloc(me, _body, -speed.normalized, Between, LongestShip, HangThing.Solid,
                    QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                _comes |= Between[i].rigidbody == _behind.Body;
            }
        }
        if (_comes)
        {
            _coastUntil = Time.time + CoastFor;
        }
        else
        {
            _behind = null;
        }
    }

    // ---------- Moving, see HangMotor ----------

    /// <summary>Where your eyes belong, in the axes of the thing.</summary>
    private static Vector3 Place()
    {
        if (_seated)
        {
            return Vector3.Lerp(_from, _seat, Mathf.SmoothStep(0f, 1f, (Time.time - _since) / _climbTime));
        }
        Quaternion back = Quaternion.Inverse(_thing.Motion.Rotation);
        return _palm + HangRules.FromHand(back * _arm, _outward, _space);
    }

    private static float Highest(Player player) => player.GetWaterLevel() + _highest;

    /// <summary>From you up to where your eyes may be at most.</summary>
    internal static float RoomAbove(Vector3 me) => Highest(Player.main) - me.y;

    /// <summary>Whether the next step of the physics is yours. Never without being watched by Hold.</summary>
    public static bool Pulls => _thing != null && Time.frameCount - _checkedIn <= 2;

    /// <summary>One step of the physics.</summary>
    /// <param name="touched">You ran into something since the last one.</param>
    public static Vector3 Step(Vector3 me, Vector3 mine, bool touched, float time)
    {
        HangMotion motion = _thing.Motion;
        Vector3 place = Place();
        // On a hull you hang by your hand. When the ship turns, you go where your hand goes, but aren't swung around it.
        Vector3 spot = _seated ? motion.At(place, Time.fixedTime) : motion.At(_palm, Time.fixedTime) + motion.Rotation * (place - _palm);
        Vector3 speed = motion.SpeedAt(_seated ? place : _palm);
        float highest = Highest(Player.main);
        if (spot.y > highest)
        {
            spot.y = highest;
            speed.y = Mathf.Min(speed.y, 0f);
        }
        Vector3 gap = spot - me;
        _gap = gap.magnitude;
        // Sliding along a rock is fine. Being kept from your place by it isn't.
        _heldUp = Mathf.Max(0f, _heldUp + (touched && _gap > 0.3f ? time : -0.5f * time));
        mine = _gap > 2f * HangRules.Furthest ? mine : HangRules.Follow(mine, speed, gap, _seated, time);
        mine.y = HangRules.Rise(mine.y, RoomAbove(me));
        return mine;
    }

    /// <summary>You have let go, and the ship has to pass you yet.</summary>
    public static bool StepsAside => _comes && _behind != null && _thing == null;

    /// <summary>One step of the physics while that is so.</summary>
    public static Vector3 StepAside(Vector3 me, Vector3 mine, float time)
    {
        Vector3 off = me - _behind.Position;
        Vector3 its = _behind.Motion.SpeedAt(Quaternion.Inverse(_behind.Rotation) * off);
        Vector3 speed = HangRules.StepAside(mine, its, off, Time.time - _letGoAt, RoomAbove(me), time);
        speed.y = HangRules.Rise(speed.y, RoomAbove(me));
        return speed;
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        _thing = _behind = null;
        _both = _comes = false;
        Near.Clear();
        Pass.Close(now: true);
        HangHands.Reset();
        _coastUntil = 0f;
        _explained = false;
        Said.Clear();
    }

    public static void StopCoasting() => _coastUntil = 0f;
}

/// <summary>The hand on it, as the desk sees it.</summary>
internal sealed class HangGrab : Grab
{
    public override int Rank => HandDesk.Thing;

    public override bool OnlyNeedsTheGrip => true;

    public override bool Ready(Player player) => HangOn.AnyNear && HangOn.Swims(player);

    public override float Distance(int hand, HandPlace at) =>
        HangOn.Reach(at.Palm, out HangOn.Touch touch) ? touch.Distance : float.MaxValue;

    public override bool Take(int hand, HandPlace at) => HangOn.Take(hand, at);

    public override bool Hold(int hand, HandPlace at) => HangOn.Hold(hand, at);

    public override void LetGo(int hand, bool opened) => HangOn.HandLetGo(hand, opened);
}
