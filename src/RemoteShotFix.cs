using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Lets a friend's stasis rifle shot fly where they aimed it.
///
/// SubmersedVR turns every stasis ball toward your controller as it is fired, which is right for your own rifle.
/// Nitrox fires the friend's ball here through that same method, so their ball left their rifle and flew off in
/// the direction you happened to be pointing.
///
/// So while Nitrox fires a friend's ball, the direction it asked for is put back after SubmersedVR's change.
/// </summary>
internal static class RemoteShotFix
{
    private static bool _remoteShot;
    private static Quaternion _aim;

    // Around NitroxClient...BulletManager.ShootStasisSphere(playerId, position, rotation, speed, lifeTime, charge).
    public static void RemoteShot_Prefix(Quaternion __2)
    {
        _remoteShot = true;
        _aim = __2;
    }

    // Also runs when the shot failed, so your own next shot is never mistaken for a friend's.
    public static Exception RemoteShot_Finalizer(Exception __exception)
    {
        _remoteShot = false;
        return __exception;
    }

    // Last prefix on StasisSphere.Shoot(position, rotation, speed, lifeTime, charge), after SubmersedVR's.
    public static void Shoot_Prefix(ref Quaternion __1)
    {
        if (_remoteShot)
        {
            __1 = _aim;
        }
    }
}
