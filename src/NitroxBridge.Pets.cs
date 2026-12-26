using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What the eggs aboard and the cuddlefish need from Nitrox. All of it goes through an unmodified server.</summary>
internal static partial class NitroxBridge
{
    private static bool _petsResolved, _petsOk;
    private static ConstructorInfo _destroyed;

    /// <summary>Resolves everything here once, or throws with what is missing. After that it is just false.</summary>
    internal static bool ResolvePets()
    {
        if (!_petsResolved && ResolveWorld() && ResolveHome())
        {
            _petsResolved = true;
            _destroyed = Ctor(Need(ModelSn, "Nitrox.Model.Subnautica.Packets.EntityDestroyed"), _entityId.FieldType);
            _petsOk = true;
        }
        return _petsOk;
    }

    /// <summary>
    /// Tells the server that this thing is gone for good: eaten, or hatched. The caller destroys it here. The server
    /// forgets it and takes it from every other player.
    /// </summary>
    public static bool SendGone(Guid id) => ResolvePets() && Send(_destroyed.Invoke(new[] { NewId(id.ToByteArray()) }));

    /// <summary>
    /// Has the server write down how far an egg is, and tells the other games. For an egg outside the alien
    /// containment Nitrox sends only that number, which is what we want: it means the same in every game.
    /// </summary>
    public static bool SendEgg(CreatureEgg egg)
    {
        object id = InSession(out _) && ResolvePets() ? PetId(egg.gameObject) : null;
        object entities = id == null ? null : Locate(_entitiesServiceType, ref _entities);
        if (entities == null)
        {
            return false;
        }
        _metadataChanged.Invoke(entities, new[] { egg, id });
        return true;
    }

    /// <summary>
    /// Says where a creature is and where it swims, as Nitrox does whenever a creature sets out for a place. Only
    /// heard when this game is the one that moves it.
    /// </summary>
    public static void ReportSwim(GameObject creature, Vector3 to, Vector3 facing, float speed)
    {
        if (PetId(creature) is object id && IsCreatureOurs(id))
        {
            _reportMovement.Invoke(null, new[] { id, creature, to, facing, speed });
        }
    }
}
