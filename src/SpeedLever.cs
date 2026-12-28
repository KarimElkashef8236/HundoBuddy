using System;
using BepInEx.Configuration;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Something at the helm that whoever sits there may take hold of as well. All other things to grab are out of the
/// question for them, because there their grips belong to the wheel (see HandDesk).
/// </summary>
internal interface IAtTheHelm
{
}

/// <summary>
/// A lever beside the Cyclops's wheel, like the telegraph of an old ship: Astern, Stop, Slow, Standard, Flank.
///
/// It is not a second way to drive. It is the handle of the cruise control (see ShipCruise) and of the game's three speed
/// buttons: where it stands is worked out from what the ship does, in every game by itself, so it can't disagree with
/// them. Pressing a speed button or the button for cruise control moves it too.
///
/// Only the game that moves the ship can set its speed. So when somebody else aboard moves the lever, their game asks that
/// one, and the lever goes back by itself when the answer is no or doesn't come.
/// </summary>
internal static class SpeedLever
{
    private const float AnswerWithin = 2f; // Seconds.

    private static float _reach = 0.16f;     // Metres from the palm to the knob.
    private static float _touches = 0.12f;   // And where a hand could also take the wheel.
    private static float _slips = 0.3f;      // From this far the hand has lost it.
    private static float _rests = 0.25f;     // Seconds at a place before it counts, so slamming it forward is one order.
    private static float _swing = 200f;      // Degrees a second when it moves by itself.
    private static float _settles = 0.12f, _settlesAtStop = 0.6f; // Seconds before it follows. Longer while pilots change.
    private static float _loud = 1f, _twice = 0.2f;

    private static ConfigEntry<bool> _enabled;

    private static SubRoot _ship;
    private static CyclopsMotorMode _motor;
    private static LeverLook _look;
    private static object _id;

    private static SpeedOrder _order, _next;       // What it shows, and what it may be about to show.
    private static float _nextSince, _angle, _drawn = float.NaN, _bellAt = float.PositiveInfinity;

    private static int _hand = -1;                 // The hand that has it, or -1.
    private static SpeedOrder _place, _given;      // Where that hand has it, and what it last asked for.
    private static float _offset, _placedAt;

    private static float _askedAt = -100f;
    private static SpeedOrder _asked;
    private static bool _waits;
    private static int _tickedIn = -100;           // Which frame Tick last ran in.

    /// <summary>Makes the setting. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config) =>
        _enabled = config.Bind("Cyclops", "SpeedLever", true,
            "A speed lever stands left of the Cyclops's wheel: Astern, Stop, Slow, Standard, Flank. In VR, close your hand on it and push or pull. "
            + "The ship keeps that speed while you steer, or walk around. Your friend can move it too. Needs the setting Cruise control.");

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.SpeedLever, Received);
        if (Hooks.SubmersedVr)
        {
            HandDesk.Add("speed lever", new Handle());
        }
    }

    /// <summary>
    /// Whether there is a lever, so cruise control keeps the speed while a hand steers. Tick stops for good after repeated
    /// errors. Then the lever is gone, and cruise control has to be what it is without one.
    /// </summary>
    public static bool On => _enabled.Value && Time.frameCount - _tickedIn <= 2 && !ModelStock.HasFailed(LeverLook.Model);

    /// <summary>Whether you asked the pilot's game for a speed a moment ago. You needn't be told what comes of it.</summary>
    public static bool Asked => Time.unscaledTime - _askedAt < AnswerWithin + 1f;

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        _tickedIn = Time.frameCount;
        if (_hand >= 0 && !HandDesk.Has(_hand))
        {
            _hand = -1; // The desk takes a hand away without a word when something went wrong in it.
        }
        SubRoot ship = On ? ShipLife.Aboard() : null;
        ship = ship && ModelStock.IsReady(LeverLook.Model) ? ship : null;
        if (!ReferenceEquals(ship, _ship) || (_look != null && !_look.Exists))
        {
            Leave();
            if (ship)
            {
                Come(ship);
            }
        }
        if (_look == null)
        {
            return;
        }
        float now = Time.unscaledTime;
        Follow(now);
        if (_hand >= 0)
        {
            BarHands.Hold(_hand, _look.Arm, LeverLook.Grip);
        }
        else
        {
            float rest = LeverRules.AngleOf(_waits ? _asked : _order);
            _angle = Mathf.MoveTowards(_angle, rest, _swing * Time.deltaTime);
        }
        if (_angle != _drawn)
        {
            _drawn = _angle;
            _look.Turn(_angle);
        }
        if (now >= _bellAt)
        {
            _bellAt = float.PositiveInfinity;
            SoundStock.Play(SoundStock.Bell, _look.Place, _loud);
        }
    }

    /// <summary>Called when a multiplayer session ends.</summary>
    public static void Reset()
    {
        Leave();
        _askedAt = -100f;
    }

    private static void Come(SubRoot ship)
    {
        _ship = ship;
        var helm = ship.GetComponent<SubControl>();
        _motor = helm ? helm.cyclopsMotorMode : null;
        if (!_motor)
        {
            return;
        }
        _id = NitroxBridge.SharedId(ship);
        _look = new LeverLook(ship);
        _order = _next = ShipCruise.Order(ship, _motor);
        _angle = LeverRules.AngleOf(_order);
        _drawn = float.NaN;
        _look.Light(_order);
    }

    private static void Leave()
    {
        _look?.Remove();
        _look = null;
        _ship = null;
        _motor = null;
        _id = null;
        _hand = -1;
        _waits = false;
        _bellAt = float.PositiveInfinity;
    }

    // ---------- Showing what the ship does ----------

    private static void Follow(float now)
    {
        SpeedOrder order = ShipCruise.Order(_ship, _motor);
        if (order != _next)
        {
            _next = order;
            _nextSince = now;
        }
        if (_next != _order && now - _nextSince >= (_next == SpeedOrder.Stop ? _settlesAtStop : _settles))
        {
            Show(_next, now);
        }
        if (_waits && (order == _asked || now - _askedAt > AnswerWithin))
        {
            _waits = false;
            if (order != _asked)
            {
                GameMessages.Show("The pilot's game didn't answer the speed lever.");
                Haptics.Buzz(Haptics.Hand.Both, 0.12f, 40f, 0.5f);
            }
        }
    }

    /// <summary>It moves there for everybody aboard, with the bell.</summary>
    private static void Show(SpeedOrder order, float now)
    {
        _order = _next = order;
        _look.Light(order);
        SoundStock.Play(SoundStock.Bell, _look.Place, _loud);
        _bellAt = now + _twice;
    }

    // ---------- Moving it ----------

    private static void Order(SpeedOrder order)
    {
        _given = order;
        _waits = false;
        if (ShipCruise.Order(_ship, _motor) == order)
        {
            return;
        }
        float now = Time.unscaledTime;
        if (NitroxBridge.Moves(_id))
        {
            if (ShipCruise.Give(_ship, order) is CruiseRefusal why)
            {
                Refused(why, mine: true);
            }
            else
            {
                Show(order, now);
            }
        }
        else if (!NitroxBridge.FriendMovesShip(_ship) || !PeerEvents.Send(PeerEvents.SpeedLever, LeverRules.PackAsk(order), Vector3.zero, Quaternion.identity))
        {
            Refused(CruiseRefusal.NotOurs);
        }
        else
        {
            _waits = true;
            _asked = order;
            _askedAt = now;
        }
    }

    /// <param name="mine">This game itself said no, not the pilot's.</param>
    private static void Refused(CruiseRefusal why, bool mine = false)
    {
        string text = mine && why == CruiseRefusal.Off ? "The speed lever needs the setting \"Cruise control\", which is off."
            : CruiseRules.Text(why, lever: true);
        if (text != null)
        {
            GameMessages.Show(text);
        }
        Haptics.Buzz(_hand >= 0 ? (Haptics.Hand)_hand : Haptics.Hand.Both, 0.12f, 40f, 0.6f);
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (LeverRules.IsNo(data, out CruiseRefusal why))
        {
            // Everybody hears the answer. It is for whoever asked.
            if (_waits && NitroxBridge.InSession(out ushort me) && Mathf.RoundToInt(position.x) == me)
            {
                _waits = false;
                Refused(why);
            }
            return;
        }
        object friend = NitroxBridge.FindRemote(sender);
        SubRoot ship = NitroxBridge.SubRootOf(friend);
        if (!LeverRules.IsAsk(data, out SpeedOrder order) || !ship || !ship.isCyclops || ship.subDestroyed
            || !NitroxBridge.Moves(NitroxBridge.SharedId(ship)))
        {
            return; // Another player's game moves that ship.
        }
        CruiseRefusal? no = Player.main && Player.main.currentSub == ship ? ShipCruise.Give(ship, order) : CruiseRefusal.NotAboard;
        if (no != null)
        {
            PeerEvents.Send(PeerEvents.SpeedLever, LeverRules.PackNo(no.Value), new Vector3(sender, 0f, 0f), Quaternion.identity);
            return;
        }
        GameMessages.Show($"{NitroxBridge.NameOf(friend, sender)} moved the speed lever: {LeverRules.Name(order)}.",
            $"Another player moved the speed lever: {LeverRules.Name(order)}.");
        if (HelmControls.Steering() == ship)
        {
            Haptics.Buzz(Haptics.Hand.Left, 0.06f, 60f, 0.5f);
        }
    }

    // ---------- In a hand ----------

    private sealed class Handle : Grab, IAtTheHelm
    {
        public override int Rank => HandDesk.Control;

        public override bool Ready(Player player) => _look != null && _look.Exists && !_ship.subDestroyed;

        public override float Distance(int hand, HandPlace at)
        {
            if (_hand >= 0)
            {
                return float.MaxValue; // The other hand has it.
            }
            Vector3 palm = InShip(at);
            float miss = LeverRules.Miss(palm, _angle);
            return miss <= SpotZone.AtHelm(palm, _touches, _reach) ? miss : float.MaxValue;
        }

        public override bool Take(int hand, HandPlace at)
        {
            _hand = hand;
            _place = _given = _waits ? _asked : _order;
            _placedAt = Time.unscaledTime;
            _offset = LeverRules.AngleAt(InShip(at)) - _angle;
            return true;
        }

        public override bool Hold(int hand, HandPlace at)
        {
            Vector3 palm = InShip(at);
            if (LeverRules.Miss(palm, _angle) > _slips)
            {
                LetGo(hand, opened: true);
                return false;
            }
            float now = Time.unscaledTime, angle = LeverRules.Within(LeverRules.AngleAt(palm) - _offset);
            SpeedOrder place = HelmSeat.Shifting ? _place : LeverRules.Place(angle, _place);
            if (place != _place)
            {
                _place = place;
                _placedAt = now;
                Haptics.Buzz((Haptics.Hand)hand, 0.04f, 130f, 0.8f);
                SoundStock.Play(place is SpeedOrder.Astern or SpeedOrder.Flank ? SoundStock.Stop : SoundStock.Detent, _look.Place, _loud);
            }
            _angle = LeverRules.Drawn(angle, _place);
            if (_place != _given && now - _placedAt >= _rests)
            {
                Order(_place);
            }
            return true;
        }

        public override void LetGo(int hand, bool opened)
        {
            if (opened && _look != null && _place != _given)
            {
                Order(_place);
            }
            _hand = -1;
        }

        private static Vector3 InShip(HandPlace at) => _ship.transform.InverseTransformPoint(at.Palm);
    }
}
