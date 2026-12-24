using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Furniture aboard a Cyclops no longer shifts the ship's balance.
///
/// When you build something in the ship, the game keeps it out of the hull's weight: a locker mustn't make the ship
/// lean or turn differently. It does the same when it loads a saved game. Nitrox does neither for things a friend built
/// or that were there when you joined, so for everyone but the builder all furniture was welded to the hull, and two
/// games had two differently balanced ships. This makes the same call the game makes.
///
/// Nitrox's invisible copy of the ship, in which you really walk, is safe from this. It makes its own plain walls
/// from the furniture, and already does so for what you built yourself, which has always had this treatment.
/// </summary>
internal static class ShipFurniture
{
    public static void Register() =>
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.Spawning.Bases.ModuleEntitySpawner", "ApplyModuleData", typeof(ShipFurniture),
            postfix: nameof(ApplyModuleData_Postfix));

    // Postfix on ModuleEntitySpawner.ApplyModuleData(moduleEntity, moduleObject, result). It is in its place by now.
    public static void ApplyModuleData_Postfix(GameObject __1)
    {
        try
        {
            Transform parent = __1 ? __1.transform.parent : null;
            SubRoot ship = parent ? parent.GetComponentInParent<SubRoot>() : null;
            if (ship && ship.isCyclops && __1.TryGetComponent(out Constructable piece))
            {
                piece.ExcludeFromSubParentRigidbody();
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("ship-furniture", $"Couldn't keep a piece of furniture out of the ship's weight: {e}");
        }
    }
}
