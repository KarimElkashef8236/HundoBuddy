using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UWE;

namespace HundoBuddy;

/// <summary>
/// Puts a new thing into a locker or an aquarium so that every player gets it, exactly once.
///
/// Nitrox shares and saves a new thing when it enters a container, but only if it has an id by then. The id is worked
/// out from the place, the kind and the time (see MachineRules.ItemId), so when two games make the same thing by mistake
/// it is still one thing for the server and for everyone.
/// </summary>
internal static class ItemMaker
{
    private static readonly ShipSystems.Faults Trouble = new("item-maker",
        "Couldn't make something in a locker, so the water maker and the fish tank may stop working");
    private static readonly Dictionary<TechType, GameObject> Prefabs = new();
    private static readonly HashSet<TechType> Loading = new();
    private static readonly List<Vector2int> Sizes = new();
    private static bool _looked, _able;

    /// <summary>False when Nitrox has changed and nothing can be made.</summary>
    public static bool Able
    {
        get
        {
            if (!_looked)
            {
                _looked = true;
                try
                {
                    _able = NitroxBridge.Machines.Resolve();
                }
                catch (Exception e)
                {
                    Plugin.LogOnce("item-maker-off", $"The water maker and the fish tank are off, because Nitrox has changed: {e.Message}");
                }
            }
            return _able && !Trouble.Off;
        }
    }

    /// <summary>What the game makes this kind of thing from. Null while it is loading, which starts with the first call.</summary>
    public static GameObject Prefab(TechType type)
    {
        if (Prefabs.TryGetValue(type, out GameObject prefab) && prefab)
        {
            return prefab;
        }
        if (Loading.Add(type))
        {
            CoroutineHost.StartCoroutine(Load(type));
        }
        return null;
    }

    private static IEnumerator Load(TechType type)
    {
        CoroutineTask<GameObject> task = CraftData.GetPrefabForTechTypeAsync(type, false);
        yield return task;
        Prefabs[type] = task.GetResult();
        Loading.Remove(type);
    }

    /// <summary>Whether all of these can be made right now, and fit in together. If not, ask again in a second.</summary>
    public static bool CanMake(StorageContainer storage, params TechType[] types)
    {
        bool ready = Able && NitroxBridge.Machines.WouldShare();
        Sizes.Clear();
        foreach (TechType type in types)
        {
            ready &= Prefab(type);
            Sizes.Add(TechData.GetItemSize(type));
        }
        return ready && storage.container.HasRoomFor(Sizes);
    }

    /// <param name="slot">Which stretch of time it belongs to. In each, a kind is made only once in the same place.</param>
    /// <returns>False when it went wrong and nothing was made.</returns>
    public static bool Make(StorageContainer storage, Guid place, TechType type, long slot) =>
        Make(storage, MachineRules.ItemId(place, (int)type, slot), Prefab(type));

    /// <param name="prepare">Makes the new thing ready before it goes in, for one that can't be carried as it is.</param>
    public static bool Make(StorageContainer storage, Guid id, GameObject prefab, Action<GameObject> prepare = null)
    {
        GameObject made = null;
        try
        {
            if (NitroxBridge.FindObject(id))
            {
                return true; // Another game was faster. Making it again would pull it out of whoever's pocket it is in.
            }
            made = NitroxBridge.Machines.Spawn(prefab, id);
            prepare?.Invoke(made);
            var pickupable = made.GetComponent<Pickupable>();
            pickupable.Initialize();
            var item = new InventoryItem(pickupable);
            pickupable.destroyOnDeath = false;
            storage.container.UnsafeAdd(item);
            return true;
        }
        catch (Exception e)
        {
            Trouble.Note(e);
            if (made)
            {
                UnityEngine.Object.Destroy(made); // It takes itself out of the locker.
            }
            return false;
        }
    }

    public static void Reset() => Loading.Clear();
}
