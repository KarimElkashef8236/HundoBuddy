using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Keeps SubmersedVR's player-body patches on the local player only.
///
/// SubmersedVR patches ArmsController.Start, Reconfigure and StartInspectObjectAsync, and assumes the
/// only ArmsController in the game is yours. Nitrox builds every remote player from a copy of your
/// body, so each remote avatar has an ArmsController too. When one starts, SubmersedVR:
///   - attaches VR hands to the friend's avatar and points VRHands.instance at it, so your headset and
///     controllers drive their avatar instead of you,
///   - re-runs the whole VR camera setup, which duplicates the VR quick slots and breaks the wrist HUD.
///
/// So while a non-local ArmsController runs one of those methods, the matching SubmersedVR patches
/// are skipped, and the game's original code runs for that avatar as it would without VR.
/// </summary>
internal static class RemoteArmsGuard
{
    [ThreadStatic] private static int _remoteDepth;
    private static bool _loggedSkip;

    public static bool InRemote => _remoteDepth > 0;

    internal static bool IsLocal(ArmsController arms)
    {
        try
        {
            Player local = Player.main;
            // Before the local player exists, or if anything is odd, assume local: that is plain SubmersedVR behaviour.
            return local == null || arms == null || arms.transform.IsChildOf(local.transform);
        }
        catch
        {
            return true;
        }
    }

    // Runs first on ArmsController.Start / Reconfigure / StartInspectObjectAsync.
    public static void Enter_Prefix(ArmsController __instance, MethodBase __originalMethod, out bool __state)
    {
        __state = !IsLocal(__instance);
        if (!__state && __originalMethod != null && __originalMethod.Name == "Start")
        {
            SnapshotIfLocalPlayer(__instance);
        }
        if (__state)
        {
            _remoteDepth++;
            if (!_loggedSkip)
            {
                _loggedSkip = true;
                Plugin.Log.LogInfo($"Remote player avatar '{__instance.name}' detected; keeping SubmersedVR's VR hands and camera on the local player.");
            }
        }
    }

    // Before SubmersedVR's Start postfix rewires the arms for VR. See BoneSnapshot.
    private static void SnapshotIfLocalPlayer(ArmsController arms)
    {
        try
        {
            Player local = Player.main;
            if (local && arms && arms.transform.IsChildOf(local.transform))
            {
                BoneSnapshot.Capture(arms.transform);
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("bone-snapshot", $"Couldn't save the local arm bones: {e}");
        }
    }

    // Runs last, after every prefix and postfix, so the flag covers SubmersedVR's postfixes too.
    public static Exception Exit_Finalizer(Exception __exception, bool __state)
    {
        if (__state)
        {
            _remoteDepth--;
        }
        return __exception;
    }

    // Placed on SubmersedVR's void patch methods: skip them for remote avatars.
    public static bool SkipForRemote_Prefix() => !InRemote;

    // Placed on SubmersedVR's bool prefixes: for remote avatars, skip them and let the game's original run.
    public static bool SkipBoolForRemote_Prefix(ref bool __result)
    {
        if (InRemote)
        {
            __result = true;
            return false;
        }
        return true;
    }
}
