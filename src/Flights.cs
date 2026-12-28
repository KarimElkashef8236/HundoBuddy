using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Everything that is in the air, floats or lies there after a throw, yours and your friends'.
///
/// A thrown thing is only a picture. The thing itself stays in the thrower's bag, marked as loose, until somebody has caught
/// it. So a lost message, a crash or a wall can't lose it, and nobody ever has it twice. Only the thrower's game decides what
/// becomes of it; the others draw the same path and say when they have a hand on it.
///
/// Inside a ship, a base or the lifepod the game knows no loose things. There it lies as a picture until somebody takes it,
/// and after two minutes it is back in the bag. Outside it becomes the real thing where it ends up, as if you had dropped it
/// there. A tool never does. It waits in the water for a moment and is back in your bag.
/// </summary>
internal static class Flights
{
    /// <summary>Metres. How thick everything is to the walls.</summary>
    internal const float Radius = 0.05f;

    // Seconds. In the water it flies this long at most, and this long a thing lies there, inside and outside.
    private static float _longestInWater = 2.5f, _liesInside = 120f, _liesOutside = 15f;

    // A friend's catch takes as long as two messages to get here. Until then nothing may have become of the thing.
    private const float Grace = 0.6f;
    private const float FriendsLast = 10f; // Added to the others' times: their game says when it is over.
    private const float RealFor = 60f, RealWithin = 5f;

    private const float SlowInWater = 0.5f;        // Metres per second.
    private const float Lost = 12f, FarAway = 40f; // Metres below and from where it was thrown: it fell out of the ship.
    private const int Most = 8;                    // Things of yours at a time. For one more the oldest comes back.

    private static readonly List<Flight> Known = new();
    private static readonly RaycastHit[] Hits = new RaycastHit[24];
    private static int _solid;
    private static int _ticket;
    private static Flight _sweeping; // Whose walls are asked for.

    /// <summary>All of them. Look at the state before you use one.</summary>
    public static List<Flight> All => Known;

    // ---------- Throwing ----------

    /// <summary>Lets a thing from your bag fly. It has to be out of your hand already.</summary>
    /// <param name="from">Where the hand is, in the world.</param>
    /// <param name="speed">In the world, with the help already in it.</param>
    public static Flight Throw(Pickupable item, ThrowKind kind, Vector3 from, Vector3 speed, float now)
    {
        Flight flight = New(NitroxBridge.InSession(out ushort me) ? me : (ushort)0, item.GetTechType(), _ticket = (_ticket + 1) % HandOver.MostTickets);
        flight.IsMine = true;
        flight.Item = item;
        flight.Kind = kind;
        Here(out flight.Room, out flight.Frame, out flight.Dry);
        flight.Hull = flight.Frame ? flight.Frame.GetComponent<Rigidbody>() : null;
        Vector3 start = flight.InRoom(from), eyes = flight.InRoom(MainCamera.camera.transform.position);
        _sweeping = flight;
        if (WallBetween(eyes, start, out Vector3 at, out _))
        {
            start = at; // The hand is in a wall. The thing shouldn't come out on the other side.
        }
        Vector3 goes = flight.Frame ? flight.Frame.InverseTransformDirection(speed) : speed;
        Aim(flight, start, goes);
        flight.Began = now;
        flight.Goes(FlightState.Flies, now);
        Known.Add(flight);
        KeepFew(now);
        return flight;
    }

    /// <summary>Whether a throw from here goes through water.</summary>
    public static bool IsWet(Vector3 place)
    {
        Here(out _, out _, out bool dry);
        return !dry && place.y < Ocean.GetOceanLevel();
    }

    private static void Aim(Flight flight, Vector3 start, Vector3 speed)
    {
        bool wet = !flight.Dry && start.y < Ocean.GetOceanLevel();
        float surface = Surface(flight);
        if (ThrowAim.Find(flight, start, speed, wet, out Vector3 target, out Vector3 bent, out float time))
        {
            flight.Path.Begin(start, bent, surface, WallBetween);
            flight.Path.Know(time);
            if (flight.Path.FromPath(target, 0f, time) < 0.4f)
            {
                flight.IsAimed = true;
                return;
            }
        }
        flight.Path.Begin(start, speed, surface, WallBetween); // Nobody there, or something is in between.
    }

    private static float Surface(Flight flight) => flight.Dry ? float.NegativeInfinity : Ocean.GetOceanLevel();

    /// <summary>What you are in.</summary>
    private static void Here(out FlightRoom room, out Transform frame, out bool dry)
    {
        Player player = Player.main;
        room = player.currentSub ? FlightRoom.Ship : player.currentEscapePod ? FlightRoom.Pod : FlightRoom.World;
        frame = room == FlightRoom.Ship ? player.currentSub.transform : room == FlightRoom.Pod ? player.currentEscapePod.transform : null;
        dry = room != FlightRoom.World || player.precursorOutOfWater;
    }

    private static Flight New(ushort thrower, TechType type, int ticket) => new() { Thrower = thrower, Type = type, Ticket = ticket };

    private static void KeepFew(float now)
    {
        int mine = 0;
        for (int i = Known.Count - 1; i >= 0; i--)
        {
            if (Known[i].IsMine && Known[i].State != FlightState.Real && ++mine > Most)
            {
                ComesBack(Known[i], "it made room for another one");
            }
        }
    }

    // ---------- What friends throw ----------

    /// <summary>A friend threw something, or it lies there already and you have just come.</summary>
    /// <param name="speed">Null for something that lies there.</param>
    public static void Friends(ushort thrower, TechType type, int ticket, FlightRoom room, bool dry, Vector3 place, Vector3? speed, float now)
    {
        Flight flight = Find(thrower, ticket);
        if (flight != null && speed == null && flight.State != FlightState.Real)
        {
            flight.Path.Lie(place); // The place that counts is the one in the thrower's game.
            flight.Goes(FlightState.Lies, now);
            return;
        }
        if (flight != null)
        {
            Remove(flight); // Tickets start over after a while.
        }
        flight = New(thrower, type, ticket);
        flight.Room = room;
        flight.Dry = dry;
        flight.Frame = RoomOf(thrower, room);
        if (!flight.HasRoom)
        {
            return; // They are in a ship that isn't loaded here.
        }
        flight.Hull = flight.Frame ? flight.Frame.GetComponent<Rigidbody>() : null;
        flight.Began = now;
        if (speed is Vector3 goes)
        {
            flight.Path.Begin(place, goes, Surface(flight), WallBetween);
            flight.Goes(FlightState.Flies, now);
        }
        else
        {
            flight.Path.Lie(place);
            flight.Goes(FlightState.Lies, now);
        }
        Known.Add(flight);
    }

    private static Transform RoomOf(ushort friend, FlightRoom room)
    {
        object remote = room == FlightRoom.World ? null : NitroxBridge.FindRemote(friend);
        if (remote == null)
        {
            return null;
        }
        Component place = room == FlightRoom.Ship ? NitroxBridge.SubRootOf(remote) : NitroxBridge.Rescues.PodOf(remote);
        return place ? place.transform : null;
    }

    public static Flight Find(ushort thrower, int ticket)
    {
        foreach (Flight flight in Known)
        {
            if (flight.Thrower == thrower && flight.Ticket == ticket)
            {
                return flight;
            }
        }
        return null;
    }

    /// <summary>Whether a thing from your bag is flying or lying around, so nothing else may use it.</summary>
    public static bool IsLoose(Pickupable item)
    {
        foreach (Flight flight in Known)
        {
            if (flight.IsMine && ReferenceEquals(flight.Item, item) && flight.State != FlightState.Real)
            {
                return true;
            }
        }
        return false;
    }

    // ---------- Every frame ----------

    public static void Tick(float now)
    {
        for (int i = Known.Count - 1; i >= 0; i--)
        {
            Flight flight = Known[i];
            bool stays = flight.HasRoom && (flight.State == FlightState.Real ? StaysReal(flight, now)
                : flight.IsMine ? FollowMine(flight, now) : FollowFriends(flight, now));
            if (!stays)
            {
                // Mine has said so itself, except when its ship is gone.
                if (flight.IsMine && !flight.HasRoom)
                {
                    Throws.TellGone(flight, taker: null);
                }
                Remove(flight);
            }
            else if (ThrowCatch.IsComing(flight))
            {
                flight.RemovePicture(); // Your hand has it.
            }
            else if (flight.State != FlightState.Real)
            {
                flight.Draw(now);
            }
        }
    }

    private static void Moves(Flight flight, float now)
    {
        if (flight.State != FlightState.Lies)
        {
            _sweeping = flight;
            flight.Path.Know(flight.Age(now));
        }
    }

    /// <summary>False when it is over. The others have been told then.</summary>
    private static bool FollowMine(Flight flight, float now)
    {
        if (!flight.Item || !Inventory.main.Contains(flight.Item))
        {
            Throws.TellGone(flight, taker: null); // Eaten, put away or used in some other way. It was yours all the time.
            return false;
        }
        string why = !Player.main.IsAlive() ? "you died" : IsInHand(flight.Item) ? "you took it out of your bag" : !StillHere(flight) ? "you left" : null;
        if (why != null)
        {
            return ComesBack(flight, why);
        }
        Moves(flight, now);
        float age = flight.Age(now), length = flight.Path.Length;
        switch (flight.State)
        {
            case FlightState.Flies when flight.Room == FlightRoom.World && !flight.Dry:
                bool isWet = flight.Place(now).y < Ocean.GetOceanLevel();
                bool slow = isWet && flight.Path.Speed.sqrMagnitude < SlowInWater * SlowInWater;
                if ((flight.Path.Rests && age >= length) || (isWet && age >= _longestInWater) || slow)
                {
                    if (flight.Kind == ThrowKind.Tool)
                    {
                        Lies(flight, now);
                    }
                    else
                    {
                        flight.Goes(FlightState.Ends, now);
                    }
                }
                return true;
            case FlightState.Flies:
                Vector3 way = flight.Path.End - flight.Path.At(0f);
                if (way.y < -Lost || way.sqrMagnitude > FarAway * FarAway)
                {
                    return ComesBack(flight, "it fell out of the ship");
                }
                if (flight.Path.Rests && age >= length)
                {
                    Lies(flight, now);
                }
                return true;
            case FlightState.Lies:
                return now - flight.StateAt < (flight.Dry ? _liesInside : _liesOutside) || ComesBack(flight, "nobody took it", say: true);
            default:
                return now - flight.StateAt < Grace || ThrowDrop.Real(flight, now) || ComesBack(flight, "it can't be dropped here");
        }
    }

    private static void Lies(Flight flight, float now)
    {
        flight.Path.Lie(flight.Place(now));
        flight.Goes(FlightState.Lies, now);
        Throws.TellLies(flight);
        HandLog.Say("a throw lies", $"{flight.Type} lies {Where(flight)}.");
    }

    private static string Where(Flight flight) => flight.Dry ? "inside" : "in the water";

    /// <summary>Whether you took it out of the bag again yourself, so the picture has to go.</summary>
    private static bool IsInHand(Pickupable item) =>
        HandCarry.Item(0) == item || HandCarry.Item(1) == item || Inventory.main.GetHeld() == item;

    private static bool StillHere(Flight flight)
    {
        Here(out FlightRoom room, out Transform frame, out _);
        return room == flight.Room && ReferenceEquals(frame, flight.Frame) && !Player.main.currentMountedVehicle;
    }

    private static bool FollowFriends(Flight flight, float now)
    {
        Moves(flight, now);
        float most = flight.State == FlightState.Lies ? flight.Dry ? _liesInside : _liesOutside : flight.Path.Length;
        return now - flight.StateAt < most + FriendsLast && FriendBodies.Find(flight.Thrower) != null;
    }

    /// <summary>The real thing in the water, for as long as a hand may still want it.</summary>
    private static bool StaysReal(Flight flight, float now)
    {
        if (!flight.Real && !flight.IsMine && !flight.WasReal)
        {
            // In a friend's game it comes through the server. Until then what is found is still in the thrower's bag.
            GameObject thing = NitroxBridge.FindObject(flight.RealId);
            Pickupable item = thing && thing.activeInHierarchy ? thing.GetComponent<Pickupable>() : null;
            flight.Real = item && !item.attached ? item : null;
            if (!flight.Real)
            {
                flight.Draw(now);
                return now - flight.StateAt < RealWithin;
            }
        }
        flight.WasReal = true;
        flight.RemovePicture();
        return flight.Real && !flight.Real.attached && now - flight.StateAt < RealFor;
    }

    /// <summary>It is only in your bag again, where it was all the time. Always false, for whoever asks whether it stays.</summary>
    public static bool ComesBack(Flight flight, string why, bool say = false)
    {
        Throws.TellGone(flight, taker: null);
        HandLog.Say("a throw came back", $"{flight.Type} is back in your bag, because {why}.");
        if (say && HandHint.Count("throw-back", 3))
        {
            GameMessages.Show("Nobody took it. It is back in your bag.");
        }
        Remove(flight);
        return false;
    }

    /// <summary>All of yours, while the others can still be told.</summary>
    public static void AllComeBack(string why)
    {
        for (int i = Known.Count - 1; i >= 0; i--)
        {
            if (Known[i].IsMine && Known[i].State != FlightState.Real)
            {
                ComesBack(Known[i], why);
            }
        }
    }

    public static void Remove(Flight flight)
    {
        flight.RemovePicture();
        Known.Remove(flight);
    }

    /// <summary>The session ended, or you did. Everything is in the bag anyway.</summary>
    public static void Reset()
    {
        foreach (Flight flight in Known)
        {
            flight.RemovePicture();
        }
        Known.Clear();
        _sweeping = null;
    }

    // ---------- Walls ----------

    /// <summary>
    /// The first solid thing between two places in the axes of the flight that is being worked out. Players, creatures and
    /// loose things don't count: they are somewhere else in every game.
    /// </summary>
    private static bool WallBetween(Vector3 from, Vector3 to, out Vector3 at, out Vector3 normal)
    {
        at = to;
        normal = Vector3.up;
        // A moving ship is drawn between two steps of the physics, and its walls are where the last step has put them.
        Transform frame = _sweeping.Frame;
        Rigidbody hull = _sweeping.Hull;
        Vector3 zero = hull ? hull.position : frame ? frame.position : Vector3.zero;
        Quaternion turn = hull ? hull.rotation : frame ? frame.rotation : Quaternion.identity;
        Vector3 start = zero + turn * from, way = turn * (to - from);
        float far = way.magnitude;
        if (far < 1e-5f)
        {
            return false;
        }
        way /= far;
        if (_solid == 0)
        {
            _solid = HangThing.Solid | 1 << LayerID.TerrainCollider;
        }
        int count = Physics.SphereCastNonAlloc(start, Radius, way, Hits, far, _solid, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = Hits[i];
            float distance = hit.distance;
            Vector3 away = hit.normal;
            if (distance <= 0f)
            {
                // It touches this one already, as in a corner. That only stops it on its way in, not on its way out.
                if (!hit.collider.Raycast(new Ray(start, way), out RaycastHit inner, far + Radius))
                {
                    continue;
                }
                distance = Mathf.Max(0f, inner.distance - Radius);
                away = inner.normal;
            }
            if (distance < nearest && IsWall(hit.collider))
            {
                nearest = distance;
                normal = away;
            }
        }
        if (nearest > far)
        {
            return false;
        }
        Quaternion back = Quaternion.Inverse(turn);
        at = from + back * (way * nearest);
        normal = back * normal;
        return true;
    }

    private static bool IsWall(Collider thing) =>
        !thing.transform.IsChildOf(Player.main.transform) && !thing.GetComponentInParent<Pickupable>() && !thing.GetComponentInParent<Creature>()
        && !IsFriend(thing.transform);

    private static bool IsFriend(Transform part)
    {
        foreach (FriendBodies.Friend friend in FriendBodies.All)
        {
            if (friend.Eyes && part.IsChildOf(friend.Eyes))
            {
                return true;
            }
        }
        return false;
    }
}
