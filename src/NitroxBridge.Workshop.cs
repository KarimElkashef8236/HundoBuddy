using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

internal static partial class NitroxBridge
{
    private static bool _copyLooked;
    private static FieldInfo _copyInstance;

    /// <summary>The invisible second Cyclops that Nitrox lets everyone walk in. Null when there is none.</summary>
    public static Transform WalkingCopy()
    {
        if (!_copyLooked)
        {
            _copyLooked = true;
            Type type = Hooks.FindType(Client, "NitroxClient.MonoBehaviours.Cyclops.VirtualCyclops");
            _copyInstance = type?.GetField("Instance", BindingFlags.Public | BindingFlags.Static);
            if (_copyInstance == null)
            {
                Plugin.LogOnce("walking-copy", "Couldn't find Nitrox's walkable copy of the Cyclops. You may walk through the launch bay terminal.");
            }
        }
        var copy = _copyInstance?.GetValue(null) as MonoBehaviour;
        return copy ? copy.transform : null;
    }
}
