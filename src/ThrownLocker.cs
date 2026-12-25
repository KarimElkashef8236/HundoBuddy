using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A waterproof locker you throw comes to rest in the same place for everyone.
///
/// Nitrox tells the others where it left your hand. For most things it also tells them how they move from there on, but
/// not for those that belong to the whole world instead of one patch of sea, like this locker. It drifts about two
/// metres before it stops, so everyone else had to reach for it beside where you see it, and so did you after joining
/// again. Now Nitrox shares its way like that of other things, until somebody else picks it up or moves it.
/// </summary>
internal static class ThrownLocker
{
    private static readonly HookGuard Guard = new("sharing where a thrown locker ends up");

    public static void Register() =>
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.Items", "Dropped", typeof(ThrownLocker), postfix: nameof(Dropped_Postfix));

    // Postfix on Items.Dropped(GameObject, TechType?), in the game of the one who threw it. The server only listens to
    // the player it made responsible, and that is whoever dropped the thing.
    public static void Dropped_Postfix(GameObject __0)
    {
        if (!Guard.On || !__0)
        {
            return;
        }
        try
        {
            // In an alien containment, Nitrox counts from the tank instead of from the middle of the world.
            if (__0.GetComponent<DeployableStorage>() && !__0.GetComponentInParent<WaterPark>())
            {
                NitroxBridge.ReportPlace(__0);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }
}
