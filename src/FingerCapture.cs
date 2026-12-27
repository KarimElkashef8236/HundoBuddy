using System;
using System.Reflection;

namespace HundoBuddy;

/// <summary>
/// Reads how curled your fingers are from SteamVR: the same values SubmersedVR uses to pose your own hands, but
/// whether or not its "Articulated Hands" option is on.
///
/// Touch controllers don't measure fingers. SteamVR estimates them from the triggers, grips and touch sensors.
/// </summary>
internal static class FingerCapture
{
    private const int MaxFailures = 5;

    private static readonly object[] LeftName = { "LeftHandSkeleton", false };
    private static readonly object[] RightName = { "RightHandSkeleton", false };

    private static bool _resolved;
    private static MethodInfo _getAction;
    private static PropertyInfo _active, _curls;
    private static int _failures;

    /// <summary>Whether this SteamVR plugin has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (_resolved)
        {
            return _getAction != null;
        }
        _resolved = true;
        MethodInfo getAction = Hooks.FindType("SteamVR", "Valve.VR.SteamVR_Input")?.GetMethod("GetSkeletonAction",
            BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(bool) }, null);
        _active = getAction?.ReturnType.GetProperty("active");
        _curls = getAction?.ReturnType.GetProperty("fingerCurls");
        if (_active?.PropertyType == typeof(bool) && _curls?.PropertyType == typeof(float[]))
        {
            _getAction = getAction;
            return true;
        }
        Plugin.Log.LogWarning("SteamVR's finger values weren't found, so your fingers aren't shared. Hands still are.");
        return false;
    }

    /// <summary>
    /// Fills in both hands. A hand is only marked for showing when its fingers are free: like SubmersedVR does for
    /// your own hands, the left hand keeps its animation while the PDA is open and the right one while it holds an
    /// item. False when there is nothing to show.
    /// </summary>
    public static bool Read(FingerCurls into)
    {
        into.Flags = 0;
        if (_failures > MaxFailures || !Resolve())
        {
            return false;
        }
        try
        {
            PDA pda = Player.main ? Player.main.GetPDA() : null;
            if (OwnHands.LeftIsClosed)
            {
                Array.Copy(OwnHands.Closed, into.Left, FingerCurls.PerHand);
                into.Flags |= HandCodec.FlagLeft;
            }
            else if (!(pda && pda.isOpen) && ReadHand(LeftName, into.Left))
            {
                into.Flags |= HandCodec.FlagLeft;
            }
            Inventory inventory = Inventory.main;
            if (inventory && inventory.GetHeld() == null && ReadHand(RightName, into.Right))
            {
                into.Flags |= HandCodec.FlagRight;
            }
            InHand.CloseFingers(into);
            BarHands.CloseFingers(into);
        }
        catch (Exception e)
        {
            into.Flags = 0;
            _failures++;
            Plugin.LogOnce("fingers-read", $"Couldn't read your finger positions; they stop being shared if this keeps happening. {e}");
        }
        return into.Flags != 0;
    }

    private static bool ReadHand(object[] name, float[] into)
    {
        object action = _getAction.Invoke(null, name);
        // Not active means SteamVR has no finger data for this controller, and the values would read as an open hand.
        if (action == null || !(bool)_active.GetValue(action) || !(_curls.GetValue(action) is float[] curls) || curls.Length < FingerCurls.PerHand)
        {
            return false;
        }
        Array.Copy(curls, into, FingerCurls.PerHand);
        return true;
    }
}
