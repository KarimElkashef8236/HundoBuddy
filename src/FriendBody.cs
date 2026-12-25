using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Small fish no longer eat your friend.
///
/// Some fish nibble at anything dead. Every bite takes a unit of mass away, and at one unit the game deletes what they
/// ate. While a friend is knocked out, their body counts as dead in your game too, and Nitrox gives it a mass of one. So
/// the first bite deleted it. From then on that friend was invisible to you, and stayed so when they left and came
/// back, because Nitrox stumbles over the missing body every time. Only starting your own game again helped.
///
/// Fish now leave friends alone. Should a body ever go missing for another reason, your friend can at least leave
/// properly, and is there again after rejoining.
/// </summary>
internal static class FriendBody
{
    private static readonly HookGuard Guard = new("keeping fish away from your friend");

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "NibbleMeat", "OnTriggerEnter", typeof(FriendBody), prefix: nameof(Nibble_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.HUD.PlayerVitalsManager", "RemoveForPlayer", typeof(FriendBody),
            finalizer: nameof(BarsRemoved_Finalizer));
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.RemotePlayer", "Destroy", typeof(FriendBody), finalizer: nameof(Left_Finalizer));
    }

    // Prefix on NibbleMeat.OnTriggerEnter(Collider), which goes by the Rigidbody of what it touches in the same way.
    public static bool Nibble_Prefix(Collider __0)
    {
        if (!Guard.On || !__0)
        {
            return true;
        }
        try
        {
            Rigidbody whole = __0.attachedRigidbody;
            return !NitroxBridge.IsFriend(whole ? whole.gameObject : __0.gameObject);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
    }

    // Finalizer on PlayerVitalsManager.RemoveForPlayer(ushort), the first step when a friend leaves. It takes their health
    // bar off its list and then deletes it, which fails when it is gone already: it goes together with the body.
    public static Exception BarsRemoved_Finalizer(Exception __exception) => __exception is NullReferenceException ? null : __exception;

    // Finalizer on RemotePlayer.Destroy(), the second step. An error in it keeps them on Nitrox's list.
    public static Exception Left_Finalizer(object __instance, Exception __exception)
    {
        if (__exception == null || NitroxBridge.BodyOf(__instance))
        {
            return __exception;
        }
        Plugin.Log.LogInfo("A friend left whose body was already gone. They will be back when they rejoin.");
        return null;
    }
}
