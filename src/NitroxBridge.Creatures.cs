using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>The parts of Nitrox that say who moves a creature, and that change it. Used by CreatureKills.</summary>
internal static partial class NitroxBridge
{
    private static bool _creaturesResolved, _creaturesOk;
    private static MethodInfo _hasLock, _requestLock, _announcesDeath, _watchEntity, _unwatchEntity, _reportMovement;
    private static PropertyInfo _corpseId;
    private static object _politeLock, _firmLock;
    private static Type _ownershipType, _liveMixinsType, _worldEntityType;
    private static object _ownership, _liveMixins;

    /// <summary>Resolves everything here once, or throws with what is missing. After that it is just false.</summary>
    internal static bool ResolveCreatures()
    {
        if (!_creaturesResolved && ResolveEntities())
        {
            _creaturesResolved = true;
            Type id = _entityId.FieldType;
            Type lockType = Need(Model, "Nitrox.Model.DataStructures.SimulationLockType");
            _politeLock = Enum.Parse(lockType, "TRANSIENT"); // Only granted when nobody else has the creature.
            _firmLock = Enum.Parse(lockType, "EXCLUSIVE");   // Also takes it from its usual owner, but not from someone holding it.

            _ownershipType = Need(Client, "NitroxClient.GameLogic.SimulationOwnership");
            _hasLock = _ownershipType.GetMethod("HasAnyLockType", new[] { id }) ?? throw Missing("SimulationOwnership.HasAnyLockType");
            _requestLock = _ownershipType.GetMethod("RequestSimulationLock", new[] { id, lockType }) ?? throw Missing("SimulationOwnership.RequestSimulationLock");
            _liveMixinsType = Need(Client, "NitroxClient.GameLogic.LiveMixinManager");
            _announcesDeath = _liveMixinsType.GetMethod("ShouldBroadcastDeath", new[] { typeof(LiveMixin) }) ?? throw Missing("LiveMixinManager.ShouldBroadcastDeath");

            Type broadcaster = Need(Client, "NitroxClient.MonoBehaviours.EntityPositionBroadcaster");
            _watchEntity = broadcaster.GetMethod("WatchEntity", new[] { id }) ?? throw Missing("EntityPositionBroadcaster.WatchEntity");
            _unwatchEntity = broadcaster.GetMethod("StopWatchingEntity", new[] { id }) ?? throw Missing("EntityPositionBroadcaster.StopWatchingEntity");
            _reportMovement = broadcaster.GetMethod("RegisterSplineMovementChange", new[] { id, typeof(GameObject), typeof(Vector3), typeof(Vector3), typeof(float) })
                              ?? throw Missing("EntityPositionBroadcaster.RegisterSplineMovementChange");
            _corpseId = Prop(Need(ModelSn, "Nitrox.Model.Subnautica.Packets.RemoveCreatureCorpse"), "CreatureId");
            _worldEntityType = Need(ModelSn, "Nitrox.Model.Subnautica.DataStructures.GameLogic.Entities.WorldEntity");

            SessionEnded += () => _ownership = _liveMixins = null;
            _creaturesOk = true;
        }
        return _creaturesOk;
    }

    private static object Ownership() =>
        (ResolveCreatures() ? Locate(_ownershipType, ref _ownership) : null) ?? throw new InvalidOperationException("Nitrox's list of who moves what isn't available.");

    /// <summary>The creature's id in Nitrox, or null when Nitrox doesn't share this creature.</summary>
    public static object CreatureId(CreatureDeath death)
    {
        Component entity = ResolveCreatures() ? death.GetComponent(_entityType) : null;
        return entity ? _entityId.GetValue(entity) : null;
    }

    public static GameObject CreatureBody(object id)
    {
        object[] args = { id, null };
        return ResolveCreatures() && id != null && (bool)_tryGetObject.Invoke(null, args) ? args[1] as GameObject : null;
    }

    /// <summary>The creature a RemoveCreatureCorpse packet is about, or null when it isn't loaded here.</summary>
    public static GameObject CorpseBody(object packet) => ResolveCreatures() && packet != null ? CreatureBody(_corpseId.GetValue(packet)) : null;

    /// <summary>Whether this game is the one moving the creature.</summary>
    public static bool IsCreatureOurs(object id) => (bool)_hasLock.Invoke(Ownership(), new[] { id });

    /// <summary>Whether Nitrox sends the death of this creature as "destroyed", whoever kills it.</summary>
    public static bool AnnouncesDeath(LiveMixin creature)
    {
        object liveMixins = ResolveCreatures() ? Locate(_liveMixinsType, ref _liveMixins) : null;
        return liveMixins == null || (bool)_announcesDeath.Invoke(liveMixins, new object[] { creature });
    }

    /// <summary>What is already here of something the server wants to have in the open world, or null.</summary>
    public static GameObject AlreadyHere(object entity)
    {
        if (!ResolveCreatures() || !ResolveHeld() || !_worldEntityType.IsInstanceOfType(entity))
        {
            return null;
        }
        object[] args = { _spawnId.GetValue(entity), null };
        return args[0] != null && (bool)_tryGetObject.Invoke(null, args) ? args[1] as GameObject : null;
    }

    /// <summary>
    /// Asks the server for the creature. Refused when another player has it. The answer goes to
    /// SimulationOwnership.ReceivedSimulationLockResponse.
    /// </summary>
    public static void AskForCreature(object id) => _requestLock.Invoke(Ownership(), new[] { id, _politeLock });

    /// <summary>Takes the creature over from its owner. Refused when they are holding it, with a propulsion cannon for example.</summary>
    public static void TakeCreature(object id)
    {
        // An owner reports where the creature is. Nitrox leaves setting that up to whoever asks. Until the server
        // agrees nothing is sent. Doing it now also covers a fish the owner cooks just before losing it.
        _watchEntity.Invoke(null, new[] { id });
        _requestLock.Invoke(Ownership(), new[] { id, _firmLock });
    }

    /// <summary>
    /// Has Nitrox tell the others where this is, four times a second, as long as this game is the one that moves it.
    /// Nitrox stops by itself once somebody picks it up or takes it over.
    /// </summary>
    public static void ReportPlace(GameObject thing)
    {
        if (ResolveCreatures() && thing.GetComponent(_entityType) is Component entity && entity)
        {
            _watchEntity.Invoke(null, new[] { _entityId.GetValue(entity) });
        }
    }

    /// <summary>TakeCreature was refused, so there is nothing to report about this creature.</summary>
    public static void LeaveCreature(object id) => _unwatchEntity.Invoke(null, new[] { id });

    /// <summary>
    /// Tells the server and the other players that the creature stopped where it is here. Otherwise the server could
    /// still have it in the neighbouring cell of the map when it gets cooked, and would keep a raw copy there.
    /// </summary>
    public static void ReportCreatureStopped(object id, GameObject creature)
    {
        Transform t = creature.transform;
        _reportMovement.Invoke(null, new[] { id, creature, t.position, t.forward, 0f });
    }
}
