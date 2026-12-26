using UnityEngine;

namespace HundoBuddy;

// Where to tap a friend on the shoulder. See WheelHandover.
internal sealed partial class RemoteVrHands
{
    /// <summary>The nearest of this avatar's shoulders. False when its arms can't be used.</summary>
    public bool TryShoulder(Vector3 near, out Vector3 at)
    {
        at = default;
        Transform left = _active ? _left.Chain.nodes[0].transform : null, right = _active ? _right.Chain.nodes[0].transform : null;
        if (!left || !right)
        {
            return false;
        }
        at = (left.position - near).sqrMagnitude < (right.position - near).sqrMagnitude ? left.position : right.position;
        return true;
    }
}
