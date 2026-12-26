using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Where in the Cyclops you are after you join, after you die, and when the game missed that you are aboard.
///
/// Nitrox puts you back where in the world you logged out. When your friend has driven on since, that is a place in the
/// open sea, or in a rock: you are aboard for a second, and then the game notices how far away the ship is and drops
/// you there. The server does know where aboard you were, so this puts you there, wherever the ship is now.
///
/// When you die aboard, the game moves you to the ship's respawn place. But aboard a ship Nitrox moves you to where your
/// stand-in is, a body in a motionless copy of the ship, every frame. The stand-in wasn't told, so you
/// woke up where you died, in the fire for example. Now it moves along.
///
/// About one time in 25 the game misses that you came in, and you swim through the ship and lose air (Nitrox issue
/// 2712). Nobody knows why. When you have been in one of the ship's dry rooms for a second, this puts you aboard.
///
/// Places are in the ship's axes: the bow is at negative z, and your place is at the height of your eyes.
/// </summary>
internal static class ShipPlaces
{
    internal readonly struct Room
    {
        private readonly Vector3 _from, _to;

        /// <summary>How high your eyes are when you stand in it.</summary>
        public readonly float Standing;

        public Room(Vector3 from, Vector3 to, float standing)
        {
            _from = from;
            _to = to;
            Standing = standing;
        }

        public bool Holds(Vector3 p, float above = 0f) =>
            p.x >= _from.x && p.x <= _to.x && p.z >= _from.z && p.z <= _to.z && p.y >= _from.y - above && p.y <= _to.y + above;
    }

    private const float LowerDeck = -4.45f, UpperDeck = 0.75f;

    /// <summary>At the foot of the long ladder, where the game lets you respawn. Its own point is half a metre into the floor.</summary>
    internal static readonly Vector3 Entry = new(-0.2f, LowerDeck, -15.72f);

    /// <summary>A step behind whoever is at the wheel.</summary>
    internal static readonly Vector3 BehindHelm = new(-0.05f, 1f, -22.5f);

    // Everywhere you can stand and stay. Not the dive chamber, and not the vehicle bay, where the floor opens.
    private static readonly Room[] Decks =
    {
        new(new Vector3(-3.2f, 0.3f, -25f), new Vector3(3.2f, 2.6f, 14.3f), UpperDeck),
        new(new Vector3(-1.3f, -5f, -19.5f), new Vector3(1.3f, -2.3f, -10.9f), LowerDeck),
        new(new Vector3(-1.3f, -5f, -3.3f), new Vector3(1.3f, -1.1f, 12.9f), LowerDeck),
    };

    // The middles of four dry rooms, at about the height of your eyes when you stand. Going by the boxes the game itself
    // uses as the hull, water can't get to any of them, and is at least 1 m away. The dive chamber and the vehicle bay
    // are left out, with the doors to them.
    private static readonly Room[] DryRooms =
    {
        new(new Vector3(-1.2f, 0.4f, -20.4f), new Vector3(1.2f, 1.5f, -10.4f), UpperDeck),
        new(new Vector3(-0.6f, -4.8f, -18.9f), new Vector3(0.6f, -3.8f, -11.6f), LowerDeck),
        new(new Vector3(-1.2f, 0.4f, -3.5f), new Vector3(1.2f, 1.5f, 0.6f), UpperDeck),
        new(new Vector3(-0.5f, -4.8f, -2.2f), new Vector3(0.5f, -3.8f, 1.4f), LowerDeck),
    };

    private const float LookEvery = 0.1f;
    private const float HasToLast = 1f;
    private const float MostDrift = 3f;
    private const float HeadRoom = 0.5f;

    private static readonly ShipSystems.Faults Joining = new("ship-join",
        "Couldn't find your place aboard the Cyclops, so you join where Nitrox puts you");
    private static readonly ShipSystems.Faults Respawn = new("ship-respawn",
        "Couldn't move you to the Cyclops's respawn place, so you wake up where you died");
    private static readonly ShipSystems.Faults Swimming = new("ship-swimming",
        "Couldn't put you aboard the Cyclops you are swimming in");
    private static readonly Predicate<SubRoot> HoldsMe = ship => RoomAround(ship) != null;

    private static Vector3? _left;
    private static SubRoot _ship;
    private static Vector3 _place;
    private static float _since, _nextLook;

    public static void Register()
    {
        Hooks.Add(Hooks.Client, "NitroxClient.Communication.Packets.Processors.InitialPlayerSyncProcessor", "Process", typeof(ShipPlaces),
            prefix: nameof(Join_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.InitialSync.PlayerPositionInitialSyncProcessor", "Process", typeof(ShipPlaces),
            prefix: nameof(JoinPosition_Prefix));
        Hooks.Add(Hooks.Game, "Player", "MovePlayerToRespawnPoint", typeof(ShipPlaces),
            prefix: nameof(Respawn_Prefix), postfix: nameof(Respawn_Postfix));
    }

    public static void Reset()
    {
        _left = null;
        _ship = null;
    }

    // ---------- Joining ----------

    // Prefix on Nitrox's InitialPlayerSyncProcessor.Process(InitialPlayerSync packet), when you have just joined. Already
    // now, because Nitrox takes the ships out of the packet while it makes them.
    public static void Join_Prefix(object __0)
    {
        _left = null;
        try
        {
            if (NitroxBridge.Systems.ReadPlaceAboard(__0, out Vector3 place))
            {
                _left = place;
            }
        }
        catch (Exception e)
        {
            Joining.Note(e);
        }
    }

    // Prefix on Nitrox's PlayerPositionInitialSyncProcessor.Process(InitialPlayerSync packet, ...), with the same packet.
    // By now the ship exists. Nitrox reads where to put you after this.
    public static void JoinPosition_Prefix(object __0)
    {
        try
        {
            GameObject aboard = NitroxBridge.Systems.JoiningAboard(__0);
            SubRoot ship = aboard ? aboard.GetComponent<SubRoot>() : null;
            if (!ship || !ship.isCyclops || ship.subDestroyed)
            {
                return; // You were outside, or in a base or lifepod. Those stay where they are.
            }
            Vector3 place = OwnBunk.Beside(ship, out Vector3 bunk) ? bunk : JoinAt(_left);
            NitroxBridge.Systems.SetJoiningPlace(__0, ship.transform.TransformPoint(place));
            string left = _left.HasValue ? _left.Value.ToString("F2") : "an unknown place";
            Plugin.Log.LogInfo($"You left aboard the Cyclops at {left}, so you join aboard it at {place.ToString("F2")}.");
        }
        catch (Exception e)
        {
            Joining.Note(e);
        }
    }

    /// <summary>Whether one can stand and stay here. The place is that of your eyes.</summary>
    internal static bool IsOnDeck(Vector3 place) => Array.FindIndex(Decks, d => d.Holds(place)) >= 0;

    /// <summary>Where aboard you join, given where aboard you left, if the server knows.</summary>
    internal static Vector3 JoinAt(Vector3? left)
    {
        if (!left.HasValue || !IsOnDeck(left.Value))
        {
            return Entry;
        }
        // At the wheel. Your friend can be there now.
        return left.Value.z < -22.9f && Math.Abs(left.Value.x) < 0.6f ? BehindHelm : left.Value;
    }

    // ---------- Dying ----------

    // Prefix on Player.MovePlayerToRespawnPoint(), which wakes you up in the last ship or base you were in.
    public static void Respawn_Prefix() => OwnBunk.WakeInItsShip();

    // Postfix on Player.MovePlayerToRespawnPoint(), while the screen is still dark.
    public static void Respawn_Postfix(Player __instance)
    {
        SubRoot ship = __instance.currentSub;
        if (!ship || !ship.isCyclops || Respawn.Off)
        {
            return;
        }
        try
        {
            MoveTo(__instance, ship, OwnBunk.Beside(ship, out Vector3 bunk) ? bunk
                : OutOfTheFloor(ship.transform.InverseTransformPoint(__instance.transform.position)));
        }
        catch (Exception e)
        {
            Respawn.Note(e);
        }
    }

    /// <summary>The same place, but high enough to stand if it is in the floor of the lower deck.</summary>
    internal static Vector3 OutOfTheFloor(Vector3 place) =>
        place.y < LowerDeck && place.y > LowerDeck - 1.5f ? new Vector3(place.x, LowerDeck, place.z) : place;

    private static void MoveTo(Player me, SubRoot ship, Vector3 place)
    {
        if (NitroxBridge.Systems.MoveMyPawn(place))
        {
            me.SetPosition(ship.transform.TransformPoint(place));
        }
    }

    // ---------- Swimming indoors ----------

    public static void Tick()
    {
        if (Swimming.Off || Time.time < _nextLook)
        {
            return;
        }
        _nextLook = Time.time + LookEvery;
        try
        {
            SubRoot ship = OnMyOwn(Player.main) ? ShipSystems.FindShip(HoldsMe) : null;
            Vector3 place = ship ? ship.transform.InverseTransformPoint(Player.main.transform.position) : default;
            // A ship that sweeps over you in the sea moves on. Indoors you hardly get anywhere in a second.
            if (!ship || ship != _ship || (place - _place).sqrMagnitude > MostDrift * MostDrift)
            {
                _ship = ship;
                _place = place;
                _since = Time.time;
            }
            else if (Time.time - _since >= HasToLast && NitroxBridge.InSession(out _) && NitroxBridge.Systems.IsShared(ship))
            {
                _ship = null;
                PutAboard(Player.main, ship, place);
            }
        }
        catch (Exception e)
        {
            Swimming.Note(e);
        }
    }

    /// <summary>Whether you swim freely: alive, and not in a ship, base, vehicle or lifepod, or on your way in or out of one.</summary>
    private static bool OnMyOwn(Player me) =>
        me && !me.currentSub && !me.GetVehicle() && !me.currentEscapePod && !me.currentWaterPark && me.GetMode() == Player.Mode.Normal
        && !me.cinematicModeActive && me.liveMixin && me.liveMixin.IsAlive();

    /// <summary>The dry room of this ship that you are in, both your body and your head. Null when you aren't, or it isn't dry.</summary>
    private static Room? RoomAround(SubRoot ship)
    {
        if (!ship.isCyclops || ship.subDestroyed || ship.IsLeaking() || !MainCamera.camera)
        {
            return null;
        }
        Vector3 body = ship.transform.InverseTransformPoint(Player.main.transform.position);
        Room? room = DryRoom(body, ship.transform.InverseTransformPoint(MainCamera.camera.transform.position));
        return room != null && IsWhole(ship) ? room : null;
    }

    private static bool IsWhole(SubRoot ship)
    {
        var hull = ship.GetComponent<LiveMixin>();
        var building = ship.GetComponent<VFXConstructing>();
        return hull && hull.IsAlive() && (!building || building.IsConstructed());
    }

    /// <summary>The dry room with both your body and your head in it. In VR your head can be a bit higher or lower.</summary>
    internal static Room? DryRoom(Vector3 body, Vector3 head)
    {
        foreach (Room room in DryRooms)
        {
            if (room.Holds(body) && room.Holds(head, HeadRoom))
            {
                return room;
            }
        }
        return null;
    }

    private static void PutAboard(Player me, SubRoot ship, Vector3 place)
    {
        float standing = RoomAround(ship)?.Standing ?? place.y;
        me.SetCurrentSub(ship, forced: true); // Nitrox tells the others.
        // Swimmers are a metre shorter. Under a low ceiling you would stay that way, and grow in the seat of the helm.
        me.playerController.ForceControllerSize();
        MoveTo(me, ship, new Vector3(place.x, Mathf.Max(place.y, standing), place.z)); // Your feet shouldn't be in the floor.
        Plugin.Log.LogInfo($"The game had missed that you came into the Cyclops, and you were swimming at {place.ToString("F2")}. Put you aboard.");
    }
}
