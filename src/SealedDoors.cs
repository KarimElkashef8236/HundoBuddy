using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Two laser cutters on one sealed door.
///
/// While you cut, Nitrox sends how far the door is, and the other game takes that over whatever it had itself. With two
/// of you cutting, each kept setting the other back. And when your friend got through first, your last "still sealed"
/// was already on its way: it sealed the open door again, on the server too.
///
/// A cut can't heal, so a door here never goes from open to sealed, and never back to less than it was. When late news
/// says otherwise, the server is told once more that the door is open.
/// </summary>
internal static class SealedDoors
{
    private const int MaxFailures = 5;

    private static readonly List<Sealed> TellAgain = new();
    private static int _failures;

    public static void Register() =>
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.Spawning.Metadata.Processor.SealedDoorMetadataProcessor", "ProcessMetadata",
            typeof(SealedDoors), prefix: nameof(News_Prefix), postfix: nameof(News_Postfix));

    // Prefix on SealedDoorMetadataProcessor.ProcessMetadata(GameObject gameObject, SealedDoorMetadata metadata).
    public static bool News_Prefix(GameObject __0, object __1)
    {
        if (_failures > MaxFailures)
        {
            return true;
        }
        try
        {
            if (!__0 || !__0.TryGetComponent(out Sealed door) || !NitroxBridge.ReadSealedDoor(__1, out bool isSealed, out float amount))
            {
                return true;
            }
            bool keep = KeepsOurs(door.IsSealed(), door.openedAmount, isSealed, amount);
            // Theirs is right. But if you were cutting too, your own last word may have reached the server after it.
            bool cutToo = door.IsSealed() && !isSealed && Inventory.main && Inventory.main.GetHeldTool() is LaserCutter;
            if (((keep && !door.IsSealed()) || cutToo) && !TellAgain.Contains(door))
            {
                TellAgain.Add(door);
            }
            return !keep;
        }
        catch (Exception e)
        {
            Failed(e);
            return true;
        }
    }

    public static void News_Postfix(GameObject __0)
    {
        try
        {
            if (_failures <= MaxFailures && __0 && __0.TryGetComponent(out SupplyCrate crate)
                && __0.TryGetComponent(out Sealed seal) && !seal.IsSealed())
            {
                OpenedThings.SealGone(crate);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    /// <summary>Whether the door here is further than the news about it.</summary>
    internal static bool KeepsOurs(bool sealedHere, float amountHere, bool sealedThere, float amountThere) =>
        sealedThere && (!sealedHere || amountThere < amountHere);

    /// <summary>Called every frame. Not sent from within Nitrox's own handling of the news.</summary>
    public static void Tick()
    {
        if (TellAgain.Count == 0)
        {
            return;
        }
        Sealed door = TellAgain[TellAgain.Count - 1];
        TellAgain.RemoveAt(TellAgain.Count - 1);
        if (door && !door.IsSealed())
        {
            NitroxBridge.SendSealedDoor(door);
        }
    }

    public static void Reset() => TellAgain.Clear();

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("sealed-doors", $"Couldn't check the news about a sealed door: {e}");
    }
}
