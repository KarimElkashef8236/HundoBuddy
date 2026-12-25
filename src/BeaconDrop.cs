using System;

namespace HundoBuddy;

/// <summary>
/// Keeps a friend's beacon where they dropped it.
///
/// A beacon gives itself a push the moment it is dropped, in the direction you are looking. Every beacon that Nitrox
/// puts into your world wakes up as "just dropped", so your friend's beacon was pushed as well, in the direction you
/// happened to be looking, and so were the old ones you swam towards.
///
/// So a beacon that only just appeared does everything a dropped one does, except for the push.
/// </summary>
internal static class BeaconDrop
{
    private static bool _waking;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "Beacon", "Awake", typeof(BeaconDrop), prefix: nameof(Awake_Prefix), finalizer: nameof(Awake_Finalizer));
        Hooks.Add(Hooks.Game, "Beacon", "OnDropped", typeof(BeaconDrop), prefix: nameof(Dropped_Prefix));
    }

    // Around Beacon.Awake.
    public static void Awake_Prefix() => _waking = true;

    // Also runs when waking up failed, so your own next drop is never mistaken for a friend's.
    public static Exception Awake_Finalizer(Exception __exception)
    {
        _waking = false;
        return __exception;
    }

    // Prefix on Beacon.OnDropped(Pickupable). What the game does there, without the push.
    public static bool Dropped_Prefix(Beacon __instance, ref bool ___beaconActiveState)
    {
        if (!_waking || !Hooks.NitroxLoaded)
        {
            return true;
        }
        ___beaconActiveState = true;
        __instance.beaconLabel.OnDropped();
        return false;
    }
}
