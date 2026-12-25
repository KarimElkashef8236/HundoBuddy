using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Keeps a friend in the Seamoth or Prawn suit they just got into.
///
/// Nitrox takes any walking or swimming packet as "not in a vehicle any more" and puts the avatar out. "Got in" and
/// movement travel on separate channels, so the last movement packet from before they got in can arrive just after
/// it. Then the avatar pops back out and floats there, while the vehicle drives off empty until they get out.
/// VR makes that likelier, because there "got in" follows the last movement packet within milliseconds.
///
/// So for half a second after a friend gets in, movement packets are ignored (see RemoteMotion). Getting out isn't
/// delayed: that has its own message, which ends the half second.
/// </summary>
internal static class VehicleSeats
{
    internal const float SettleTime = 0.5f;

    // When each friend (Nitrox's RemotePlayer) in a vehicle got in. Taken out when they get out or leave.
    private static readonly Dictionary<object, float> SeatedAt = new();

    // Postfix on NitroxClient...RemotePlayer.SetVehicle(vehicle). The vehicle is null when they get out.
    public static void SetVehicle_Postfix(object __instance, Vehicle __0)
    {
        Note(__instance, __0, Time.unscaledTime);
        FriendVehicles.Settle(__instance, __0);
    }

    internal static void Note(object remote, bool seated, float now)
    {
        if (seated)
        {
            SeatedAt[remote] = now;
        }
        else
        {
            SeatedAt.Remove(remote);
        }
    }

    /// <summary>The session ended, so these players are gone.</summary>
    internal static void Clear() => SeatedAt.Clear();

    /// <summary>Whether a movement packet that is handled now must be from before this friend got in.</summary>
    internal static bool JustSeated(object remote, float now) =>
        SeatedAt.TryGetValue(remote, out float at) && now - at < SettleTime;
}
