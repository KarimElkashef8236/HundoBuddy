using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Locker doors and the dive hatch of the Cyclops move for everyone. Only for the eye: nothing here blocks anyone.
///
/// Nitrox shares what is in the five built-in lockers, and the sound of their doors, but not the doors. So your
/// friend rummaged in a closed locker. Now whoever opens or closes one says so. A door stays open while anyone has it
/// open, and the message says "open" or "closed", never "the other way round", so it can't end up reversed.
///
/// The dive hatch only opened for you. A friend swam through closed doors. This opens it when a friend's body is near
/// it, which needs no message, so it also works for friends without HundoBuddy.
/// </summary>
internal static class ShipDoors
{
    internal sealed class Locker
    {
        public CyclopsLocker Door;
        public SubRoot Ship;
        public bool Mine;                          // Open because of you.
        public readonly List<ushort> Theirs = new(); // The friends who have it open.
        public bool IsOpen => Mine || Theirs.Count > 0;
    }

    private sealed class Hatch
    {
        public CyclopsEntryHatch Door;
        public SphereCollider Zone;
        public bool Ours; // Opened here, for a friend.
    }

    internal const float SameLocker = 0.45f;     // They stand 0.9 m apart or more.
    private const float HatchMargin = 0.4f;      // The zone waits for a body to touch it, not for its middle.
    private const float HatchEvery = 0.2f, FriendsEvery = 1f;
    private const float InSight = 50f;
    private const int MaxFailures = 5;
    private const float TellAfter = 2f;

    private static readonly List<Locker> Lockers = new();
    private static readonly List<Hatch> Hatches = new();
    private static readonly List<ushort> Friends = new();
    private static AccessTools.FieldRef<CyclopsLocker, bool> _lockerOpen;
    private static AccessTools.FieldRef<CyclopsEntryHatch, bool> _hatchOpen;
    private static float _nextHatch, _nextFriends, _tellAt = float.PositiveInfinity;
    private static int _failures;

    public static void Register()
    {
        try
        {
            _lockerOpen = AccessTools.FieldRefAccess<CyclopsLocker, bool>("openState");
            _hatchOpen = AccessTools.FieldRefAccess<CyclopsEntryHatch, bool>("hatchOpen");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"The Cyclops's locker doors and dive hatch won't move for friends in this version of the game: {e.Message}");
            return;
        }
        Hooks.Add(Hooks.Game, "CyclopsLocker", "ToggleDoor", typeof(ShipDoors), prefix: nameof(Toggle_Prefix), postfix: nameof(Toggle_Postfix));
        Hooks.Add(Hooks.Game, "CyclopsEntryHatch", "Start", typeof(ShipDoors), postfix: nameof(HatchStart_Postfix));
        PeerEvents.Listen(PeerEvents.ShipDoor, Received);
        // Somebody new doesn't know what you have open. Their game needs a moment to learn which ship you are in.
        HandSync.PeerFound += () => _tellAt = Time.unscaledTime + TellAfter;
    }

    // ---------- Lockers ----------

    // Prefix on CyclopsLocker.ToggleDoor, which you cause by opening and by closing the locker.
    public static bool Toggle_Prefix(CyclopsLocker __instance, ref bool ___openState, out Locker __state)
    {
        __state = null;
        if (_failures > MaxFailures)
        {
            return true;
        }
        try
        {
            Locker locker = Know(__instance);
            // The game calls this even when your PDA refused to open. The door would then be the wrong way round for good.
            if (!locker.Mine && __instance.TryGetComponent(out StorageContainer storage) && !storage.GetOpen())
            {
                return false;
            }
            // Your own part of it, so that the game turns the right way and plays the right sound.
            ___openState = locker.Mine;
            __state = locker;
        }
        catch (Exception e)
        {
            Failed(e);
        }
        return true;
    }

    public static void Toggle_Postfix(ref bool ___openState, Locker __state)
    {
        if (__state == null)
        {
            return;
        }
        try
        {
            __state.Mine = ___openState;
            ___openState = __state.IsOpen;
            Tell(__state);
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static void Tell(Locker locker)
    {
        if (locker.Ship && locker.Door)
        {
            Vector3 place = locker.Ship.transform.InverseTransformPoint(locker.Door.transform.position);
            PeerEvents.Send(PeerEvents.ShipDoor, (byte)(locker.Mine ? 1 : 0), place, Quaternion.identity);
        }
    }

    // The place is in the axes of the ship the sender is in. Nitrox passes on the sound by itself.
    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        SubRoot ship = NitroxBridge.SubRootOf(NitroxBridge.FindRemote(sender));
        CyclopsLocker door = ship && ship.isCyclops ? Nearest(ship, position) : null;
        if (!door)
        {
            return;
        }
        Locker locker = Know(door);
        locker.Theirs.Remove(sender);
        if (data != 0)
        {
            locker.Theirs.Add(sender);
        }
        _lockerOpen(door) = locker.IsOpen;
    }

    private static CyclopsLocker Nearest(SubRoot ship, Vector3 place)
    {
        CyclopsLocker best = null;
        float least = SameLocker * SameLocker;
        foreach (CyclopsLocker door in ship.GetComponentsInChildren<CyclopsLocker>(true))
        {
            float distance = (ship.transform.InverseTransformPoint(door.transform.position) - place).sqrMagnitude;
            if (distance < least)
            {
                best = door;
                least = distance;
            }
        }
        return best;
    }

    private static Locker Know(CyclopsLocker door)
    {
        foreach (Locker known in Lockers)
        {
            if (ReferenceEquals(known.Door, door))
            {
                return known;
            }
        }
        var locker = new Locker { Door = door, Ship = door.GetComponentInParent<SubRoot>(), Mine = _lockerOpen(door) };
        Lockers.Add(locker);
        return locker;
    }

    /// <summary>Closes what was left open by friends who dropped out, died or were moved elsewhere.</summary>
    private static void CheckLockers()
    {
        for (int i = Lockers.Count - 1; i >= 0; i--)
        {
            Locker locker = Lockers[i];
            if (!locker.Door)
            {
                Lockers.RemoveAt(i);
                continue;
            }
            for (int friend = locker.Theirs.Count - 1; friend >= 0; friend--)
            {
                SubRoot ship = NitroxBridge.SubRootOf(NitroxBridge.FindRemote(locker.Theirs[friend]));
                if (!ship || ship != locker.Ship)
                {
                    locker.Theirs.RemoveAt(friend);
                    _lockerOpen(locker.Door) = locker.IsOpen;
                }
            }
        }
    }

    // ---------- The dive hatch ----------

    // Postfix on CyclopsEntryHatch.Start.
    public static void HatchStart_Postfix(CyclopsEntryHatch __instance)
    {
        if (__instance.TryGetComponent(out SphereCollider zone))
        {
            Hatches.Add(new Hatch { Door = __instance, Zone = zone });
        }
    }

    private static void CheckHatches()
    {
        Vector3 me = Player.main.transform.position;
        for (int i = Hatches.Count - 1; i >= 0; i--)
        {
            Hatch hatch = Hatches[i];
            if (!hatch.Door || !hatch.Zone)
            {
                Hatches.RemoveAt(i);
                continue;
            }
            Vector3 middle = hatch.Zone.transform.TransformPoint(hatch.Zone.center);
            float reach = hatch.Zone.radius * hatch.Zone.transform.lossyScale.x + HatchMargin;
            bool friend = (middle - me).sqrMagnitude < InSight * InSight && FriendNear(middle, reach);
            bool open = _hatchOpen(hatch.Door);
            Decide(friend, (middle - me).sqrMagnitude < reach * reach, ref open, ref hatch.Ours);
            _hatchOpen(hatch.Door) = open;
        }
    }

    /// <summary>
    /// What to do with the hatch. It opens for a friend, and closes behind them, but not on you: once you are at the
    /// hatch, the game itself closes it when you have gone.
    /// </summary>
    internal static void Decide(bool friendNear, bool meNear, ref bool open, ref bool ours)
    {
        if (friendNear)
        {
            ours |= !open;
            open = true;
        }
        else if (ours && !meNear)
        {
            open = ours = false;
        }
    }

    private static bool FriendNear(Vector3 middle, float reach)
    {
        foreach (ushort id in Friends)
        {
            object friend = NitroxBridge.FindRemote(id);
            GameObject body = NitroxBridge.BodyOf(friend);
            // Whoever is aboard already is past it, and a Seamoth passing by doesn't fit through.
            if (body && (body.transform.position - middle).sqrMagnitude < reach * reach
                && !NitroxBridge.SubRootOf(friend) && !NitroxBridge.InVehicleOrChair(friend))
            {
                return true;
            }
        }
        return false;
    }

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now < _nextHatch || _failures > MaxFailures || !Player.main || !NitroxBridge.RemoteReady || !NitroxBridge.InSession(out _))
        {
            return;
        }
        _nextHatch = now + HatchEvery;
        if (now >= _nextFriends)
        {
            _nextFriends = now + FriendsEvery;
            NitroxBridge.RemotePlayerIds(Friends);
            CheckLockers();
        }
        if (now >= _tellAt)
        {
            _tellAt = float.PositiveInfinity;
            foreach (Locker locker in Lockers)
            {
                if (locker.Mine)
                {
                    Tell(locker);
                }
            }
        }
        CheckHatches();
    }

    public static void Reset()
    {
        foreach (Locker locker in Lockers)
        {
            if (locker.Door)
            {
                _lockerOpen(locker.Door) = locker.Mine;
            }
        }
        foreach (Hatch hatch in Hatches)
        {
            if (hatch.Door && hatch.Ours)
            {
                _hatchOpen(hatch.Door) = hatch.Ours = false;
            }
        }
        Lockers.Clear();
        Hatches.Clear();
        Friends.Clear();
        _nextHatch = _nextFriends = 0f;
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("ship-doors", $"Couldn't share a locker door of the Cyclops: {e}");
    }
}
