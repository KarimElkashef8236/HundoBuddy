using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Finding a free place on the hull while you drive a Seamoth or a Prawn Suit, and parking there by getting out.
///
/// Near the ship the outline of a vehicle glows at the nearest free place. Slow down next to it and a line under the
/// usual "press to exit" says that getting out parks it. So there is no new button, and getting out anywhere else is what
/// it always was.
///
/// You come out on the side away from the ship, because the clamps pull the vehicle in towards the ship.
/// </summary>
internal static class HullApproach
{
    internal enum State
    {
        /// <summary>No free place near.</summary>
        None,
        /// <summary>One in sight, but not here.</summary>
        Far,
        ShipTooFast,
        TooFast,
        NoRoom,
        /// <summary>Somebody's game couldn't hold it.</summary>
        FriendCant,
        Ready,
    }

    // Metres a second. A Prawn Suit can't hover, so it gets caught in passing.
    private static float _shipSlow = 3f, _mothSlow = 3f, _suitSlow = 6f;

    private const float SeenFrom = 14f;    // Metres to the way in.
    private const float ShipNear = 50f;    // Metres to the middle of the ship.
    private const float LookEvery = 0.2f;
    private const float Room = 1.6f;       // Metres around the middle of a place that must be free of rocks.
    private const float StepOut = 3f;      // Metres. As far as the game puts you.
    private const float Beside = 0.5f;     // Metres. Closer to the ship's side than this, you would be in the way.

    private static readonly HookGuard Guard = new("parking on the hull");
    private static readonly Collider[] Hits = new Collider[32];
    private static readonly string[] MothTexts = new string[(int)State.Ready + 1], SuitTexts = new string[(int)State.Ready + 1];
    private static Vehicle _vehicle;
    private static SubRoot _ship;
    private static int _place;
    private static State _state;
    private static bool _room;
    private static LaunchRide _shipWay, _way; // How fast the ship goes, and the vehicle in the ship's axes.
    private static HullOutline _outline;
    private static float _nextLook;

    internal struct Spot
    {
        public SubRoot Ship;
        public int Place;
    }

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "Player", "TryEject", typeof(HullApproach), prefix: nameof(Eject_Prefix), postfix: nameof(Eject_Postfix));
        Hooks.Add(Hooks.Game, "SeaMoth", "Update", typeof(HullApproach), postfix: nameof(Text_Postfix));
        Hooks.Add(Hooks.Game, "Exosuit", "Update", typeof(HullApproach), postfix: nameof(Text_Postfix));
    }

    // ---------- Getting out ----------

    // Prefix on Player.TryEject(), which the button for getting out ends up in.
    public static void Eject_Prefix(Player __instance, out Spot __state)
    {
        __state = default;
        if (_state == State.Ready && Guard.On && _vehicle && _ship && ReferenceEquals(__instance.currentMountedVehicle, _vehicle))
        {
            __state = new Spot { Ship = _ship, Place = _place };
        }
    }

    // You may still be in it: the game doesn't let you out where there is no room for you.
    public static void Eject_Postfix(Player __instance, Spot __state)
    {
        if (!__state.Ship || !Guard.On)
        {
            return;
        }
        try
        {
            Vehicle vehicle = _vehicle;
            if (!vehicle || __instance.currentMountedVehicle || __instance.isPiloting || vehicle.docked
                || !vehicle.liveMixin || !vehicle.liveMixin.IsAlive())
            {
                return;
            }
            StepAside(__instance, vehicle, __state);
            HullParking.Park(vehicle, __state.Ship, __state.Place);
            Forget();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>
    /// The game may have put you between the vehicle and the ship. Then you come out on the other side instead, in the same
    /// frame, so you never see the first place. Your view keeps its direction.
    /// </summary>
    private static void StepAside(Player player, Vehicle vehicle, Spot spot)
    {
        Transform ship = spot.Ship.transform;
        float side = HullPlaces.Side(spot.Place);
        float me = side * ship.InverseTransformPoint(player.transform.position).x;
        if (me > side * ship.InverseTransformPoint(vehicle.transform.position).x + Beside)
        {
            return;
        }
        Vector3 away = ship.right * side;
        away.y = 0f;
        Vector3 place = vehicle.transform.position + away.normalized * StepOut;
        if (player.playerController.WayToPositionClear(place, vehicle.gameObject, ignoreLiving: true))
        {
            player.SetPosition(place);
        }
    }

    // ---------- What you see ----------

    // Postfix on SeaMoth.Update and Exosuit.Update, which have just written how to get out, and nothing below it.
    public static void Text_Postfix(Vehicle __instance)
    {
        if (_state >= State.ShipTooFast && ReferenceEquals(__instance, _vehicle) && HandReticle.main && __instance.GetPilotingMode())
        {
            HandReticle.main.SetTextRaw(HandReticle.TextType.UseSubscript, Text(_state, __instance is Exosuit));
        }
    }

    internal static string Text(State state, bool suit)
    {
        string[] texts = suit ? SuitTexts : MothTexts;
        string what = suit ? "Prawn Suit" : "Seamoth";
        return texts[(int)state] ??= state switch
        {
            State.Ready => $"Get out here to park the {what} on the hull",
            State.TooFast => $"Slower, to park the {what} on the hull",
            State.ShipTooFast => "The Cyclops is too fast to park on its hull",
            State.NoRoom => "No room to park on the hull here",
            State.FriendCant => $"To park on the hull, every player needs HundoBuddy {HullHelm.First}",
            _ => string.Empty,
        };
    }

    // ---------- Every frame ----------

    public static void Tick()
    {
        Vehicle vehicle = HullDock.Park.Value && ShipHome.InSession && Guard.On && HullParking.Works && Player.main ? Player.main.currentMountedVehicle : null;
        if (!vehicle || vehicle.docked || HullParking.Find(vehicle) != null)
        {
            Forget();
            return;
        }
        if (!ReferenceEquals(vehicle, _vehicle))
        {
            Forget();
            _vehicle = vehicle;
        }
        if (Time.unscaledTime >= _nextLook)
        {
            _nextLook = Time.unscaledTime + LookEvery;
            Look();
        }
        if (!_ship)
        {
            _state = State.None;
            return;
        }
        Vector3 at = _ship.transform.InverseTransformPoint(vehicle.transform.position);
        _shipWay.Tick(_ship.transform.position, Time.deltaTime);
        _way.Tick(at, Time.deltaTime);
        bool suit = vehicle is Exosuit;
        _state = Judge(HullPlaces.Miss(at, _place, suit), _shipWay.Speed.magnitude, _way.Speed.magnitude, suit, _room);
        if (_state > State.Far && !HullParking.EverybodyCan)
        {
            _state = State.FriendCant;
        }
    }

    internal static State Judge(float miss, float shipSpeed, float speed, bool suit, bool room) =>
        miss > HullPlaces.Reach ? State.Far
        : shipSpeed > _shipSlow ? State.ShipTooFast
        : speed > (suit ? _suitSlow : _mothSlow) ? State.TooFast
        : room ? State.Ready : State.NoRoom;

    /// <summary>The nearest free place of any ship near you.</summary>
    private static void Look()
    {
        SubRoot ship = null;
        int place = 0;
        float least = SeenFrom;
        bool suit = _vehicle is Exosuit;
        foreach (ShipKeeper.Ship near in ShipKeeper.Ships)
        {
            if (!near.Root || (near.Root.transform.position - _vehicle.transform.position).sqrMagnitude > ShipNear * ShipNear)
            {
                continue;
            }
            Vector3 at = near.Root.transform.InverseTransformPoint(_vehicle.transform.position);
            for (int i = 0; i < HullPlaces.Count; i++)
            {
                float miss = HullPlaces.Miss(at, i, suit);
                if (miss < least && HullParking.IsFree(near.Id, i))
                {
                    least = miss;
                    ship = near.Root;
                    place = i;
                }
            }
        }
        if (!ReferenceEquals(ship, _ship) || place != _place)
        {
            if (!ReferenceEquals(ship, _ship) && ship)
            {
                _shipWay = new LaunchRide(ship.transform.position);
                _way = new LaunchRide(ship.transform.InverseTransformPoint(_vehicle.transform.position));
            }
            _ship = ship;
            _place = place;
        }
        _room = _ship && least <= HullPlaces.Reach && HasRoom(suit);
    }

    /// <summary>Whether no rock and no other vehicle is where it would be parked. Fish swim away by themselves.</summary>
    private static bool HasRoom(bool suit)
    {
        Vector3 place = _ship.transform.TransformPoint(HullPlaces.At(_place, suit));
        int solid = LayerID.GetAllCollisionsMask(LayerID.Vehicle);
        int hits = Physics.OverlapSphereNonAlloc(place, Room, Hits, solid, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits; i++)
        {
            Rigidbody body = Hits[i].attachedRigidbody; // Creatures and everything that floats have one. Rocks don't.
            if (body
                ? body.TryGetComponent(out Vehicle other) && !ReferenceEquals(other, _vehicle)
                : !Hits[i].transform.IsChildOf(_ship.transform))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Called at the end of the frame, once the ship is where it is drawn.</summary>
    public static void Follow()
    {
        if (_state == State.None || !_ship || !_vehicle)
        {
            _outline?.Hide();
            return;
        }
        bool suit = _vehicle is Exosuit;
        if (_outline == null || _outline.Suit != suit)
        {
            _outline?.Remove();
            _outline = new HullOutline(suit);
        }
        _outline.Show(HullParking.PoseOf(_ship.transform), HullPlaces.At(_place, suit), _state);
    }

    private static void Forget()
    {
        _vehicle = null;
        _ship = null;
        _state = State.None;
        _nextLook = 0f;
    }

    public static void Reset()
    {
        Forget();
        _outline?.Remove();
        _outline = null;
    }
}
