using System;
using System.Collections.Generic;

namespace HundoBuddy;

/// <summary>
/// Which kind of torpedo a Seamoth or a Prawn Suit shoots next.
///
/// The game has no choice: every tube takes the first kind on the vehicle's own list that it has loaded, so with both
/// kinds aboard you only ever got the one until it ran out. Moving another kind to the front of that list is all it
/// takes. A friend's game goes by the kind in Nitrox's message and not by this list, so it shows the right one.
/// </summary>
internal static class TorpedoChoice
{
    private static readonly string[] PrawnArms = { "ExosuitArmLeft", "ExosuitArmRight" };

    /// <summary>What the vehicle's tubes are loaded from.</summary>
    public static void FindTubes(Vehicle vehicle, List<ItemsContainer> tubes)
    {
        tubes.Clear();
        if (vehicle is Exosuit)
        {
            foreach (string arm in PrawnArms)
            {
                Add(vehicle.GetStorageInSlot(vehicle.GetSlotIndex(arm), TechType.ExosuitTorpedoArmModule), tubes);
            }
            return;
        }
        for (int slot = 0; slot < vehicle.GetSlotCount(); slot++)
        {
            Add(vehicle.GetStorageInSlot(slot, TechType.SeamothTorpedoModule), tubes);
        }
    }

    private static void Add(ItemsContainer tube, List<ItemsContainer> tubes)
    {
        if (tube != null)
        {
            tubes.Add(tube);
        }
    }

    /// <summary>The kind that is shot next, and how many of it there are. None when the tubes are empty.</summary>
    /// <param name="others">Whether another kind is loaded as well.</param>
    public static TechType Next(Vehicle vehicle, List<ItemsContainer> tubes, out int count, out bool others)
    {
        TechType next = TechType.None;
        count = 0;
        others = false;
        foreach (TorpedoType kind in vehicle.torpedoTypes)
        {
            int loaded = Loaded(kind.techType, tubes);
            if (loaded > 0 && next == TechType.None)
            {
                next = kind.techType;
                count = loaded;
            }
            else if (loaded > 0)
            {
                others = true;
            }
        }
        return next;
    }

    /// <summary>The next kind that is loaded comes first from now on.</summary>
    public static void Change(Vehicle vehicle, List<ItemsContainer> tubes) =>
        vehicle.torpedoTypes = Turned(vehicle.torpedoTypes, kind => Loaded(kind.techType, tubes) > 0);

    private static int Loaded(TechType kind, List<ItemsContainer> tubes)
    {
        int count = 0;
        foreach (ItemsContainer tube in tubes)
        {
            count += tube.GetCount(kind);
        }
        return count;
    }

    /// <summary>
    /// The same list, starting at the second thing that is there. Going round like this comes by all of them. A new list,
    /// because other vehicles may share the old one.
    /// </summary>
    internal static T[] Turned<T>(T[] list, Predicate<T> isThere)
    {
        int first = Array.FindIndex(list, isThere);
        int second = first < 0 ? -1 : Array.FindIndex(list, first + 1, isThere);
        if (second < 0)
        {
            return list;
        }
        var turned = new T[list.Length];
        for (int i = 0; i < list.Length; i++)
        {
            turned[i] = list[(second + i) % list.Length];
        }
        return turned;
    }
}
