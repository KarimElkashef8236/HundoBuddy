using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

// Where a friend looks. Used by FriendTorch.
internal static partial class NitroxBridge
{
    private static bool _lookResolved;
    private static MethodInfo _aimingRotation;

    /// <summary>The turn of a friend's view in the world, to be asked every frame. Null when they have no avatar.</summary>
    public static Func<Quaternion> LookOf(object remote)
    {
        if (!ResolveLook() || remote == null || !(_rpAnim.GetValue(remote) is UnityEngine.Object avatar) || !avatar)
        {
            return null;
        }
        return (Func<Quaternion>)Delegate.CreateDelegate(typeof(Func<Quaternion>), avatar, _aimingRotation);
    }

    /// <summary>Resolves everything here once, or throws with what is missing. After that it is just false.</summary>
    internal static bool ResolveLook()
    {
        if (!_lookResolved && ResolveRemote())
        {
            _lookResolved = true;
            _aimingRotation = Prop(_rpAnim.PropertyType, "AimingRotation").GetGetMethod() ?? throw Missing("AnimationController.AimingRotation");
        }
        return _aimingRotation != null;
    }
}
