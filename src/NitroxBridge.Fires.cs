using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>The parts of Nitrox that share the fires in a Cyclops. Used by ShipFires.</summary>
internal static partial class NitroxBridge
{
    private static bool _firesResolved, _firesOk;
    private static MethodInfo _fireKeepId, _fireSetId, _fireShareAll, _fireHasLock;
    private static PropertyInfo _fireDataId, _fireDataShip, _fireDataRoom, _fireDataNode, _fireDousedId, _fireDousedAmount;
    private static FieldInfo _fireDousedField;
    private static ConstructorInfo _fireDoused;
    private static Func<bool> _fireFromPacket;
    private static Type _fireServiceType, _fireLocksType;
    private static object _fireService, _fireLocks;

    /// <summary>
    /// Resolves everything here once, or throws with what is missing. After that it is just false. Also false for a
    /// Nitrox that keeps fires on its server, as its next version does: there they need no help.
    /// </summary>
    internal static bool ResolveFires()
    {
        if (!_firesResolved && ResolveEntities())
        {
            _firesResolved = true;
            if (Hooks.FindType(ModelSn, "Nitrox.Model.Subnautica.DataStructures.GameLogic.Entities.CyclopsFireEntity") != null)
            {
                Plugin.Log.LogInfo("This Nitrox version shares the fires in a Cyclops itself, so HundoBuddy leaves them alone.");
                return false;
            }
            Type id = _entityId.FieldType;
            _fireKeepId = _entityType.GetMethod("GetIdOrGenerateNew", new[] { typeof(GameObject) })
                          ?? throw Missing("NitroxEntity.GetIdOrGenerateNew");
            _fireSetId = _entityType.GetMethod("SetNewId", new[] { typeof(GameObject), id }) ?? throw Missing("NitroxEntity.SetNewId");

            Type data = Need(ModelSn, "Nitrox.Model.Subnautica.DataStructures.GameLogic.CyclopsFireData");
            _fireDataId = Prop(data, "FireId");
            _fireDataShip = Prop(data, "CyclopsId");
            _fireDataRoom = Prop(data, "Room");
            _fireDataNode = Prop(data, "NodeIndex");

            Type doused = Need(ModelSn, "Nitrox.Model.Subnautica.Packets.FireDoused");
            _fireDoused = Ctor(doused, id, typeof(float));
            _fireDousedId = Prop(doused, "Id");
            _fireDousedAmount = Prop(doused, "DouseAmount");
            _fireDousedField = doused.GetField("<DouseAmount>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                               ?? throw Missing("FireDoused.DouseAmount");

            // Asked every frame while you spray, so not by reflection.
            MethodInfo suppressed = Need(Client, "NitroxClient.Communication.PacketSuppressor`1").MakeGenericType(doused)
                                        .GetProperty("IsSuppressed", BindingFlags.Public | BindingFlags.Static)?.GetGetMethod()
                                    ?? throw Missing("PacketSuppressor.IsSuppressed");
            _fireFromPacket = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), suppressed);

            _fireServiceType = Need(Client, "NitroxClient.GameLogic.Cyclops");
            _fireShareAll = _fireServiceType.GetMethod("OnCreateDamagePoint", new[] { typeof(SubRoot) })
                            ?? throw Missing("Cyclops.OnCreateDamagePoint");

            _fireLocksType = Need(Client, "NitroxClient.GameLogic.SimulationOwnership");
            _fireHasLock = _fireLocksType.GetMethod("HasAnyLockType", new[] { id }) ?? throw Missing("SimulationOwnership.HasAnyLockType");

            SessionEnded += () => _fireService = _fireLocks = null;
            _firesOk = true;
        }
        return _firesOk;
    }

    /// <summary>Gives the fire a number of its own, unless it has one.</summary>
    public static void KeepFireId(Fire fire) => _fireKeepId.Invoke(null, new object[] { fire.gameObject });

    /// <summary>The number Nitrox knows the fire by, or null when it has none.</summary>
    public static object FireId(Fire fire, out Guid number)
    {
        Component entity = fire.GetComponent(_entityType);
        object id = entity ? _entityId.GetValue(entity) : null;
        number = id != null ? (Guid)_idGuid.GetValue(id) : default;
        return id;
    }

    /// <summary>Reads the CyclopsFireData of a fire somewhere else. The ship is null when it isn't known here.</summary>
    public static void ReadFire(object data, out object id, out Guid number, out SubFire ship, out CyclopsRooms room, out int node)
    {
        id = _fireDataId.GetValue(data);
        number = (Guid)_idGuid.GetValue(id);
        GameObject hull = FireObject(_fireDataShip.GetValue(data));
        ship = hull ? hull.GetComponent<SubFire>() : null;
        room = (CyclopsRooms)_fireDataRoom.GetValue(data);
        node = (int)_fireDataNode.GetValue(data);
    }

    public static void SetFireId(Fire fire, object id) => _fireSetId.Invoke(null, new[] { fire.gameObject, id });

    private static GameObject FireObject(object id)
    {
        object[] args = { id, null };
        return id != null && (bool)_tryGetObject.Invoke(null, args) ? args[1] as GameObject : null;
    }

    /// <summary>Whether Nitrox is putting out a fire because another game said so, and not because you spray it.</summary>
    public static bool FireDousedByPacket() => _fireFromPacket();

    /// <summary>Reads a FireDoused packet. The fire is null when it isn't burning here.</summary>
    public static Fire ReadDoused(object packet, out float amount)
    {
        amount = (float)_fireDousedAmount.GetValue(packet);
        GameObject fire = FireObject(_fireDousedId.GetValue(packet));
        return fire ? fire.GetComponent<Fire>() : null;
    }

    public static void ChangeDoused(object packet, float amount) => _fireDousedField.SetValue(packet, amount);

    public static void SendDoused(object fireId, float amount) => Send(_fireDoused.Invoke(new[] { fireId, amount }));

    /// <summary>Whether this game is the one that starts fires in the ship.</summary>
    public static bool StartsFiresIn(SubRoot ship)
    {
        Component entity = ship.GetComponent(_entityType);
        return entity && Locate(_fireLocksType, ref _fireLocks) is object locks
               && (bool)_fireHasLock.Invoke(locks, new[] { _entityId.GetValue(entity) });
    }

    /// <summary>Sends the whole list of what burns and leaks in the ship. Nitrox sends nothing for a ship without health.</summary>
    public static void ShareFiresOf(SubRoot ship)
    {
        if (Locate(_fireServiceType, ref _fireService) is object service)
        {
            _fireShareAll.Invoke(service, new object[] { ship });
        }
    }
}
