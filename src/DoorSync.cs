using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Keeps bulkhead doors in bases the same for everyone.
///
/// Nitrox doesn't send them, so a door closed by one player stays open for the other. It matters most in a leak: each
/// game works out the water from its own doors, so a room could be dry for one of you and flooded for the other.
///
/// Whenever you open or close a door, its place and new state are sent. A base stands in exactly the same place in
/// every game, so the place says which door it is. Doors changed by a message aren't sent back.
///   - If the door isn't there yet (a friend can build one and open it before it is finished here), the message waits
///     for it.
///   - The server only learns about doors when someone builds onto the base, so a player who joins later gets the
///     doors as they were then. Players already in the game send them every door that was used since.
///   - Nitrox's "resync buildings" brings back the server's old doors too. Those are put right again afterwards.
/// </summary>
internal static class DoorSync
{
    private const float RetryEvery = 0.5f;
    private const float ResyncQuiet = 30f; // Seconds without a new door after which a resync must be over.

    // Every door that exists, newest last, so there is no need to search the whole world for one.
    private static readonly List<BulkheadDoor> Doors = new();
    private static readonly DoorMemory Used = new();     // Used by anyone since you joined.
    private static readonly DoorMemory Waiting = new();  // Heard of, but not here yet.
    private static float _nextTry;
    private static bool _someoneNew, _checkAll;
    private static float _resyncUntil;

    // Postfix on BulkheadDoor.Awake.
    public static void Awake_Postfix(BulkheadDoor __instance)
    {
        for (int i = Doors.Count - 1; i >= 0; i--)
        {
            if (!Doors[i])
            {
                Doors.RemoveAt(i); // Bases make all their doors anew after every change.
            }
        }
        Doors.Add(__instance);
        if (Time.unscaledTime < _resyncUntil)
        {
            _resyncUntil = Time.unscaledTime + ResyncQuiet;
            _checkAll = true;
        }
    }

    // Postfix on Nitrox's BuildingResyncProcessor.Process, which starts making all bases anew over the next frames.
    public static void Resync_Postfix() => _resyncUntil = Time.unscaledTime + ResyncQuiet;

    // Around BulkheadDoor.OnHandClick, which switches the door in VR, and OnPlayerCinematicModeEnd, which does it after
    // the animation without VR.
    public static void Use_Prefix(BulkheadDoor __instance, out bool __state) => __state = __instance.opened;

    public static void Use_Postfix(BulkheadDoor __instance, bool __state)
    {
        if (__instance.opened == __state)
        {
            return;
        }
        try
        {
            // Not in single-player, or a later session would hear about doors from another world.
            if (NitroxBridge.InSession(out _) && !IsBlueprint(__instance))
            {
                Vector3 place = __instance.transform.position;
                Used.Set(place, __instance.opened);
                Waiting.Remove(place);
                Send(place, __instance.opened);
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("door-send", $"Couldn't tell the other players about a bulkhead door: {e}");
        }
    }

    public static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        // Applied from Tick, when no base is halfway through being rebuilt.
        Waiting.Set(position, data != 0);
        _nextTry = 0f;
    }

    /// <summary>Someone joined, or their HundoBuddy answered for the first time. The doors go out with the next Tick.</summary>
    public static void PeerFound() => _someoneNew = true;

    private static void SendUsed()
    {
        for (int i = 0; i < Used.Count; i++)
        {
            Vector3 place = Used.PlaceAt(i);
            BulkheadDoor door = Find(place);
            if (door)
            {
                Send(place, door.opened);
            }
        }
    }

    public static void Tick()
    {
        if (_someoneNew)
        {
            _someoneNew = false;
            SendUsed();
        }
        if (_checkAll)
        {
            _checkAll = false;
            Waiting.AddMissing(Used); // What is waiting already is newer.
            _nextTry = 0f;
        }
        // Bases are still being put together behind the loading screen, which would undo it.
        if (Waiting.Count == 0 || Time.unscaledTime < _nextTry || WaitScreen.IsWaiting)
        {
            return;
        }
        _nextTry = Time.unscaledTime + RetryEvery;
        for (int i = Waiting.Count - 1; i >= 0; i--)
        {
            Vector3 place = Waiting.PlaceAt(i);
            bool open = Waiting.OpenAt(i);
            BulkheadDoor door = Find(place);
            if (!door)
            {
                continue;
            }
            Waiting.RemoveAt(i); // First, so a door that fails isn't tried again.
            Used.Set(place, open);
            // Only when it differs: closing a closed door again would split the base's rooms once more.
            if (door.opened != open)
            {
                door.SetState(open);
            }
        }
    }

    public static void Reset()
    {
        Used.Clear();
        Waiting.Clear();
        _someoneNew = _checkAll = false;
        _resyncUntil = 0f;
    }

    private static void Send(Vector3 place, bool open) =>
        PeerEvents.Send(PeerEvents.Door, (byte)(open ? 1 : 0), place, Quaternion.identity);

    private static BulkheadDoor Find(Vector3 place)
    {
        // Newest first: for the rest of the frame in which a base is rebuilt, the old door is still there too.
        for (int i = Doors.Count - 1; i >= 0; i--)
        {
            BulkheadDoor door = Doors[i];
            if (door && DoorMemory.Same(door.transform.position, place) && !IsBlueprint(door))
            {
                return door;
            }
        }
        return null;
    }

    /// <summary>A piece that is still being placed or built can contain a copy of the door next to it.</summary>
    private static bool IsBlueprint(BulkheadDoor door)
    {
        Base owner = door.GetComponentInParent<Base>();
        return owner && owner.isGhost;
    }
}

/// <summary>Doors by where they are, with their last known state. The oldest go first when there are too many.</summary>
internal sealed class DoorMemory
{
    public const int Max = 64;
    private const float SameWithin = 0.5f; // Metres. Doors are at least a corridor's length apart.

    private readonly List<KeyValuePair<Vector3, bool>> _doors = new();

    public int Count => _doors.Count;

    public Vector3 PlaceAt(int index) => _doors[index].Key;

    public bool OpenAt(int index) => _doors[index].Value;

    public static bool Same(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < SameWithin * SameWithin;

    public void Set(Vector3 place, bool open)
    {
        Remove(place);
        if (_doors.Count >= Max)
        {
            _doors.RemoveAt(0);
        }
        _doors.Add(new KeyValuePair<Vector3, bool>(place, open));
    }

    /// <summary>Takes over the doors from another list that this one doesn't have.</summary>
    public void AddMissing(DoorMemory other)
    {
        foreach (KeyValuePair<Vector3, bool> door in other._doors)
        {
            if (!_doors.Exists(mine => Same(mine.Key, door.Key)))
            {
                Set(door.Key, door.Value);
            }
        }
    }

    public void Remove(Vector3 place)
    {
        for (int i = _doors.Count - 1; i >= 0; i--)
        {
            if (Same(_doors[i].Key, place))
            {
                _doors.RemoveAt(i);
            }
        }
    }

    public void RemoveAt(int index) => _doors.RemoveAt(index);

    public void Clear() => _doors.Clear();
}
