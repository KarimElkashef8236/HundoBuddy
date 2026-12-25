using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

// What WorldTogether needs from Nitrox: the state of a sealed door, and looking after a pet.
internal static partial class NitroxBridge
{
    private static bool _worldResolved, _worldOk;
    private static PropertyInfo _doorSealed, _doorOpenedAmount;

    /// <summary>Resolves everything here once, or throws with what is missing. After that it is just false.</summary>
    internal static bool ResolveWorld()
    {
        if (!_worldResolved && ResolveLabels() && ResolveCreatures())
        {
            _worldResolved = true;
            Type door = Need(ModelSn, "Nitrox.Model.Subnautica.DataStructures.GameLogic.Entities.Metadata.SealedDoorMetadata");
            _doorSealed = Prop(door, "Sealed");
            _doorOpenedAmount = Prop(door, "OpenedAmount");
            _worldOk = true;
        }
        return _worldOk;
    }

    /// <summary>Reads Nitrox's news about a sealed door or crate. False when it can't be read.</summary>
    public static bool ReadSealedDoor(object news, out bool isSealed, out float openedAmount)
    {
        isSealed = false;
        openedAmount = 0f;
        if (!ResolveWorld() || news == null)
        {
            return false;
        }
        isSealed = (bool)_doorSealed.GetValue(news);
        openedAmount = (float)_doorOpenedAmount.GetValue(news);
        return true;
    }

    /// <summary>Tells the server and the other players how this sealed door stands here, as Nitrox does while you cut.</summary>
    public static bool SendSealedDoor(Sealed door)
    {
        Component entity = InSession(out _) && ResolveWorld() && door ? door.GetComponent(_entityType) : null;
        object id = entity ? _entityId.GetValue(entity) : null;
        object entities = id == null ? null : Locate(_entitiesServiceType, ref _entities);
        if (entities == null)
        {
            return false;
        }
        _metadataChanged.Invoke(entities, new[] { door, id });
        return true;
    }

    /// <summary>
    /// Makes this game the one that moves the pet, whoever has it now. Refused while another player holds it, with a
    /// propulsion cannon for example. The answer comes later: see Systems.IsOurs.
    /// </summary>
    public static void TakePet(GameObject pet)
    {
        if (PetId(pet) is object id)
        {
            TakeCreature(id);
        }
    }

    /// <summary>Keeps it, but lets others take it from now on. The server gives a player what they have in a weaker form.</summary>
    public static void HoldPetLoosely(GameObject pet)
    {
        if (PetId(pet) is object id)
        {
            AskForCreature(id);
        }
    }

    private static object PetId(GameObject pet)
    {
        Component entity = ResolveCreatures() && pet ? pet.GetComponent(_entityType) : null;
        return entity ? _entityId.GetValue(entity) : null;
    }
}
