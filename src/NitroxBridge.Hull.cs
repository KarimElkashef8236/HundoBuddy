using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>The parts of Nitrox that share a Cyclops's health, holes and inner doors. Used by ShipHull.</summary>
internal static partial class NitroxBridge
{
    private static bool _hullResolved, _hullOk;
    private static Type _shipServiceType, _doorServiceType, _shipLockType;
    private static MethodInfo _shareShip, _shareHoles, _shareDoor, _hasShipLock, _dropId;
    private static object _shipService, _doorService, _shipLocks;

    /// <summary>Resolves everything here once, or throws with what is missing. After that it is just false.</summary>
    internal static bool ResolveHull()
    {
        if (!_hullResolved && ResolveEntities())
        {
            _hullResolved = true;
            Type id = _entityId.FieldType;
            _shipServiceType = Need(Client, "NitroxClient.GameLogic.Cyclops");
            _shareShip = _shipServiceType.GetMethod("BroadcastMetadataChange", new[] { id })
                         ?? throw Missing("Cyclops.BroadcastMetadataChange");
            _shareHoles = _shipServiceType.GetMethod("OnCreateDamagePoint", new[] { typeof(SubRoot) })
                          ?? throw Missing("Cyclops.OnCreateDamagePoint");
            _doorServiceType = Need(Client, "NitroxClient.GameLogic.Interior");
            _shareDoor = _doorServiceType.GetMethod("OpenableStateChanged", new[] { id, typeof(bool), typeof(float) })
                         ?? throw Missing("Interior.OpenableStateChanged");
            _shipLockType = Need(Client, "NitroxClient.GameLogic.SimulationOwnership");
            _hasShipLock = _shipLockType.GetMethod("HasAnyLockType", new[] { id }) ?? throw Missing("SimulationOwnership.HasAnyLockType");

            _dropId = _entityType.GetMethod("RemoveFrom", new[] { typeof(GameObject) }) ?? throw Missing("NitroxEntity.RemoveFrom");

            SessionEnded += () => _shipService = _doorService = _shipLocks = null;
            _hullOk = true;
        }
        return _hullOk;
    }

    /// <summary>The number Nitrox knows this object by, or null when it doesn't share it.</summary>
    public static object SharedId(GameObject thing)
    {
        Component entity = ResolveHull() && thing ? thing.GetComponent(_entityType) : null;
        return entity ? _entityId.GetValue(entity) : null;
    }

    /// <summary>Nitrox won't find this object any more, so nothing about it is shared, in either direction.</summary>
    public static void DropSharedId(GameObject thing)
    {
        if (ResolveHull() && thing.GetComponent(_entityType))
        {
            _dropId.Invoke(null, new object[] { thing });
        }
    }

    /// <summary>Whether this game is the one that works out what happens to the ship.</summary>
    public static bool IsShipOurs(object id) =>
        ResolveHull() && Locate(_shipLockType, ref _shipLocks) is object locks && (bool)_hasShipLock.Invoke(locks, new[] { id });

    /// <summary>Sends the ship's health, engine and switches to everyone, and to the server, which saves them.</summary>
    public static void ShareShip(object id)
    {
        if (ResolveHull() && Locate(_shipServiceType, ref _shipService) is object service)
        {
            _shareShip.Invoke(service, new[] { id });
        }
    }

    /// <summary>Sends which holes and fires the ship has. Not saved. Nitrox sends nothing for a ship without health.</summary>
    public static void ShareHoles(SubRoot ship)
    {
        if (ResolveHull() && Locate(_shipServiceType, ref _shipService) is object service)
        {
            _shareHoles.Invoke(service, new object[] { ship });
        }
    }

    /// <summary>Sends whether an inner door or floor hatch is open. Not saved.</summary>
    public static void ShareDoor(object id, bool open, float seconds)
    {
        if (ResolveHull() && Locate(_doorServiceType, ref _doorService) is object service)
        {
            _shareDoor.Invoke(service, new[] { id, open, seconds });
        }
    }
}
