using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Decides whose game runs the machines and the fish tanks of a Cyclops. It must be exactly one: with two, everything
/// would be made twice and burned twice.
///
/// Nitrox lets one game decide about each ship, mostly that of whoever was last at the helm. That game is the keeper.
/// But it may not have HundoBuddy, or an old one, and Nitrox tells nobody which game it is. So a keeper says every few
/// seconds that it is there. When nobody has said so for a while, another game with HundoBuddy stands in, and it stops
/// at once when a better one speaks up. Before a game starts to work it says so for ten seconds, so whoever worked until
/// then has stopped by the time it does.
/// </summary>
internal static class ShipKeeper
{
    /// <summary>One game's side of the agreement about one ship.</summary>
    internal sealed class Claim
    {
        public const float SayEvery = 5f;
        public const float SayFirst = 10f;
        public const float SilentFor = 12f;

        private readonly float _seenAt;
        private bool _owner, _otherOwner;
        private ushort _me, _other;
        private float _lostAt = float.NegativeInfinity, _otherAt = float.NegativeInfinity, _claimedAt = -1f, _saidAt;
        private float _heardAt = float.NegativeInfinity, _offAt = -1f;

        public Claim(float now) => _seenAt = now;

        public bool Works { get; private set; }

        /// <summary>The game that decides about the ship comes first, then the lower player number.</summary>
        internal static bool Outranks(bool owner, ushort player, bool otherOwner, ushort other) =>
            owner != otherOwner ? owner : player < other;

        /// <summary>Another game says it is the keeper.</summary>
        public void Hear(float now, bool otherOwner, ushort other)
        {
            _heardAt = now;
            if (!Outranks(_owner, _me, otherOwner, other))
            {
                _otherAt = now;
                _otherOwner = otherOwner;
                _other = other;
                Stop();
            }
        }

        /// <summary>Call about once a second. True when it is time to tell the others.</summary>
        public bool Update(float now, bool owner, ushort me)
        {
            _offAt = -1f;
            if (owner != _owner || me != _me)
            {
                _lostAt = _owner && !owner ? now : _lostAt;
                _owner = owner;
                _me = me;
                Stop();
            }
            bool taken = now - _otherAt < SilentFor && !Outranks(owner, me, _otherOwner, _other);
            bool silent = now - Math.Max(_seenAt, _lostAt) >= SilentFor;
            if (taken || (!owner && !silent))
            {
                Stop();
                return false;
            }
            if (_claimedAt < 0f)
            {
                _claimedAt = now;
                _saidAt = float.NegativeInfinity;
            }
            Works = now - _claimedAt >= SayFirst;
            if (now - _saidAt < SayEvery)
            {
                return false;
            }
            _saidAt = now;
            return true;
        }

        /// <summary>
        /// Call instead of Update while everything is switched off in this game. True when no other game has it on either:
        /// one that has would have stepped in by then, and said so.
        /// </summary>
        public bool Rest(float now)
        {
            Stop();
            _offAt = _offAt < 0f ? now : _offAt;
            return now - Math.Max(_offAt, _heardAt) >= SilentFor + SayFirst;
        }

        private void Stop()
        {
            Works = false;
            _claimedAt = -1f;
        }
    }

    /// <summary>A wall locker or an aquarium aboard.</summary>
    internal sealed class Box
    {
        public StorageContainer Storage;
        public uGUI_SignInput Sign;
        public Aquarium Tank;
        public Guid Id;

        /// <summary>How many things were in it at the last look, and since when. Below zero before the first look.</summary>
        public int Count = -1;
        public float ChangedAt;

        // What ShipMachines knows about a locker it runs.
        public MachineKind Running;
        public float Level;
        public string Written;
        public float RenamedAt;

        /// <summary>What the label said at the last look.</summary>
        public string Seen;

        // The young that FishTank still has to put in.
        public readonly List<TechType> Due = new();
    }

    /// <summary>A living Cyclops with what is aboard.</summary>
    internal sealed class Ship
    {
        public SubRoot Root;
        public long Id;
        public Claim Claim;
        public readonly List<Box> Boxes = new();

        /// <summary>The day the fish tanks were last looked at. Below zero before that.</summary>
        public long Day = -1;

        /// <summary>Whether this game runs what is aboard.</summary>
        public bool Works => Claim.Works;

        /// <summary>Nobody runs what is aboard, because it is switched off in every game.</summary>
        public bool Unused;
    }

    private const float LookEvery = 1f;
    private const float SearchEvery = 5f;
    private const float LongestStep = 5f;

    /// <summary>After a pause this long, another game may have stepped in. Shorter than that takes: see Claim.</summary>
    private const float LongestPause = 10f;

    private static readonly List<Ship> _ships = new();
    private static float _nextLook, _nextSearch;
    private static double _lastTime;
    private static bool _listening;

    /// <summary>Goes up with every look, about once a second.</summary>
    public static int Looks { get; private set; }

    /// <summary>
    /// The game seconds since the last look. Never more than five, so a stutter or a night slept through makes nothing.
    /// </summary>
    public static float Step { get; private set; }

    public static List<Ship> Ships => _ships;

    /// <summary>Called by everything that needs a keeper. Only the first call does something.</summary>
    public static void Register()
    {
        if (!_listening)
        {
            _listening = true;
            PeerEvents.Listen(PeerEvents.Keeper, Received);
        }
    }

    /// <summary>Called every frame by everything that needs a keeper, so none of them depends on another.</summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now < _nextLook)
        {
            return;
        }
        if (now - _nextLook > LongestPause)
        {
            // This game stood still, so what it knows about the machines may be old. Read everything again, and say
            // nothing about it.
            _ships.Clear();
            _nextSearch = 0f;
        }
        _nextLook = now + LookEvery;
        if (!ShipHome.InSession || !DayNightCycle.main || !NitroxBridge.InSession(out ushort me))
        {
            _ships.Clear();
            return;
        }
        double time = DayNightCycle.main.timePassed;
        Step = Mathf.Clamp((float)(time - _lastTime), 0f, LongestStep);
        _lastTime = time;
        Looks++;
        if (now >= _nextSearch)
        {
            _nextSearch = now + SearchEvery;
            Search();
        }
        bool wanted = ShipMachines.Wanted || FishTank.Wanted || EggTank.Wanted;
        for (int i = _ships.Count - 1; i >= 0; i--)
        {
            Ship ship = _ships[i];
            if (!ShipHome.IsLivingShip(ship.Root))
            {
                _ships.RemoveAt(i); // Destroyed. What lies in its lockers is the game's business, as ever.
                continue;
            }
            ship.Unused = !wanted && ship.Claim.Rest(now); // Someone else may have it on.
            if (!wanted)
            {
                continue;
            }
            bool owner = NitroxBridge.Systems.IsOurs(ship.Root.gameObject);
            if (ship.Claim.Update(now, owner, me))
            {
                PeerEvents.Send(PeerEvents.Keeper, (byte)(owner ? 1 : 0), ShipId.Pack(ship.Id, 0), Quaternion.identity);
            }
        }
    }

    public static void Reset()
    {
        _ships.Clear();
        _nextSearch = 0f;
        Step = 0f;
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!ShipId.Unpack(position, out long id, out _))
        {
            return;
        }
        foreach (Ship ship in _ships)
        {
            if (ship.Id == id)
            {
                ship.Claim.Hear(Time.unscaledTime, (data & 1) != 0, sender);
            }
        }
    }

    // ---------- What there is ----------

    /// <summary>
    /// The ships near you, and those far away, which hang under the world's global root. The game's hidden template and
    /// Nitrox's walkable copy have no id, so they don't count.
    /// </summary>
    private static void Search()
    {
        ShipSystems.FindShip(near =>
        {
            AddShip(near);
            return false; // All of them.
        });
        GameObject root = LargeWorldStreamer.main ? LargeWorldStreamer.main.globalRoot : null;
        for (int i = 0; root && i < root.transform.childCount; i++)
        {
            if (root.transform.GetChild(i).TryGetComponent(out SubRoot far))
            {
                AddShip(far);
            }
        }
        foreach (Ship ship in _ships)
        {
            if (!ship.Root)
            {
                continue;
            }
            ship.Boxes.RemoveAll(b => !IsBuilt(b.Storage, out _));
            Transform modules = ship.Root.GetModulesRoot();
            AddBoxes(ship, ship.Root.transform);
            if (modules && modules != ship.Root.transform)
            {
                AddBoxes(ship, modules);
            }
        }
    }

    private static void AddShip(SubRoot sub)
    {
        if (ShipHome.IsLivingShip(sub) && !_ships.Exists(s => s.Root == sub))
        {
            _ships.Add(new Ship { Root = sub, Id = ShipId.Of(sub), Claim = new Claim(Time.unscaledTime) });
        }
    }

    private static void AddBoxes(Ship ship, Transform parent)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            if (!parent.GetChild(i).TryGetComponent(out StorageContainer storage) || !IsBuilt(storage, out TechType type)
                || (type != TechType.SmallLocker && type != TechType.Aquarium) || storage.container == null
                || ship.Boxes.Exists(b => b.Storage == storage)
                || !NitroxBridge.Systems.TryGetGuid(storage.gameObject, out Guid id))
            {
                continue;
            }
            var box = new Box { Storage = storage, Id = id };
            box.Sign = type == TechType.SmallLocker ? storage.GetComponentInChildren<uGUI_SignInput>(true) : null;
            box.Tank = type == TechType.Aquarium ? storage.GetComponent<Aquarium>() : null;
            if (box.Sign || box.Tank)
            {
                ship.Boxes.Add(box);
            }
        }
    }

    private static bool IsBuilt(StorageContainer storage, out TechType type)
    {
        type = TechType.None;
        if (!storage || !storage.TryGetComponent(out Constructable built) || !built.constructed)
        {
            return false;
        }
        type = built.techType;
        return true;
    }
}
