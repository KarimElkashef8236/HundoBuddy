using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What the life aboard needs to know from Nitrox.</summary>
internal static partial class NitroxBridge
{
    private static Type _shipReplicator;

    /// <summary>
    /// Whether another player's game moves this Cyclops. Nitrox puts its replicator on a ship exactly while that is so.
    /// </summary>
    public static bool FriendMovesShip(SubRoot ship)
    {
        _shipReplicator ??= Hooks.FindType(Client, "NitroxClient.MonoBehaviours.Vehicles.CyclopsMovementReplicator");
        return _shipReplicator != null && ship && ship.GetComponent(_shipReplicator);
    }
}
