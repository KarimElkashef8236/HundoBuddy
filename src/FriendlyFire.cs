using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Your knife doesn't hurt your friend, and theirs doesn't hurt you.
///
/// Nitrox tells a friend about every knife hit on their body, and their game takes it off their health. Two people
/// cutting coral next to each other do that all the time. The server has a switch for it, but it is on by default and
/// easy to miss. Now such a hit isn't sent, and one that comes in from a friend without HundoBuddy is ignored.
/// </summary>
internal static class FriendlyFire
{
    private static bool Off => ToolsTogether.NoFriendlyFire.Value;

    public static void Register()
    {
        Hooks.Add(Hooks.Patcher, "NitroxPatcher.Patches.Dynamic.LiveMixin_TakeDamage_Patch", "HandlePvP", typeof(FriendlyFire),
            prefix: nameof(Hit_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.Communication.Packets.Processors.PvPAttackProcessor", "Process", typeof(FriendlyFire),
            prefix: nameof(GotHit_Prefix));
    }

    // Prefix on LiveMixin_TakeDamage_Patch.HandlePvP(LiveMixin, GameObject dealer, float), which answers "that was a player".
    public static bool Hit_Prefix(LiveMixin __0, ref bool __result)
    {
        try
        {
            if (Off && __0 && NitroxBridge.IsFriend(__0.gameObject))
            {
                __result = true;
                return false;
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("friendly-fire", $"Couldn't tell whether you hit your friend: {e.Message}");
        }
        return true;
    }

    // Prefix on PvPAttackProcessor.Process(PvPAttack).
    public static bool GotHit_Prefix() => !Off;
}
