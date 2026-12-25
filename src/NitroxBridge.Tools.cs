using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A friend's hand, and how to recognise a friend's body. Used by ToolsTogether.
/// </summary>
internal static partial class NitroxBridge
{
    private static bool _toolsResolved, _toolsOk;
    private static Type _friendMark;
    private static PropertyInfo _attachPoint;

    /// <summary>Resolves everything here once, or throws with what is missing. After that it is just false.</summary>
    internal static bool ResolveTools()
    {
        if (!_toolsResolved && ResolveRemote())
        {
            _toolsResolved = true;
            _friendMark = Need(Client, "NitroxClient.GameLogic.PlayerLogic.RemotePlayerIdentifier");
            _attachPoint = Prop(Need(Client, "NitroxClient.GameLogic.RemotePlayer"), "ItemAttachPoint");
            _toolsOk = true;
        }
        return _toolsOk;
    }

    /// <summary>Where Nitrox puts what a friend holds, or null.</summary>
    public static Transform HandOf(object remote) => ResolveTools() && remote != null ? _attachPoint.GetValue(remote) as Transform : null;

    /// <summary>Whether this object is the body of another player.</summary>
    public static bool IsFriend(GameObject thing) => ResolveTools() && thing && thing.GetComponent(_friendMark);
}
