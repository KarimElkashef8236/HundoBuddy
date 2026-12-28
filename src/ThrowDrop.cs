using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>The end of a flight in the water: the thing leaves your bag and is really there, for everyone, as if you had dropped it.</summary>
internal static class ThrowDrop
{
    private static readonly HookGuard Guard = new("letting a thrown thing go in the water");

    /// <summary>False when that isn't possible here. Then nothing has changed.</summary>
    public static bool Real(Flight flight, float now)
    {
        Pickupable item = flight.Item;
        if (!Guard.On || !Inventory.CanDropItemHere(item))
        {
            return false;
        }
        bool left = false;
        try
        {
            Vector3 place = flight.InWorld(flight.Place(now)), speed = flight.Path.Speed;
            NitroxBridge.TryGetId(item.gameObject, out Guid id);
            item.Drop(place, speed, false); // Nitrox hears of it here, and puts it into every other game.
            left = true;
            if (item.randomizeRotationWhenDropped)
            {
                item.transform.rotation = UnityEngine.Random.rotation; // The rest as in Inventory.InternalDropItem.
            }
            SkyEnvironmentChanged.Send(item.gameObject, Player.main.GetSkyEnvironment());
            // The game pushes it while it still stands still, which does nothing.
            if (item.TryGetComponent(out Rigidbody body) && !body.isKinematic)
            {
                body.velocity = speed;
            }
            flight.Real = item;
            flight.RealId = id;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            if (!left && Inventory.main.Contains(item))
            {
                return false;
            }
            flight.Real = item;
        }
        flight.Goes(FlightState.Real, now);
        Throws.TellReal(flight);
        HandLog.Say("a throw ended", $"{flight.Type} left your bag {(flight.Path.HitAt < 100f ? "at a wall" : "in the water")}.");
        return true;
    }
}
