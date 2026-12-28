using UnityEngine;

namespace HundoBuddy;

// The hand with which a friend hangs on to a vehicle, a hull or a creature, or to you. Their real hand sways a little and is
// measured from their eyes, so here it would slide over the thing. See HangFriends and FriendHeld.
internal sealed partial class RemoteVrHands
{
    private const float HangFadeTime = 0.2f;

    private Vector3 _hangsAt;
    private bool _hangsLeft;
    private int _hangsIn = -100; // The last frame in which this was said.
    private float _hangShare;
    private Vector3 _realLeft, _realRight; // Where the wrists really are, from the body, also while one is drawn elsewhere.

    /// <summary>Say this every frame, before the arms are posed.</summary>
    /// <param name="wrist">In the world.</param>
    public void HangAt(bool left, Vector3 wrist)
    {
        if (left != _hangsLeft)
        {
            _hangsLeft = left;
            _hangShare = 0f;
        }
        _hangsAt = wrist;
        _hangsIn = Time.frameCount;
    }

    /// <summary>The same for the middle of the palm.</summary>
    public void HangPalmAt(bool left, Vector3 palm)
    {
        Arm arm = left ? _left : _right;
        HangAt(left, arm.Target ? palm - arm.Target.rotation * arm.Palm : palm);
    }

    /// <summary>
    /// Where their palm really is, not where it is drawn. Whoever is pulled by this hand has it drawn on their own body, and
    /// would otherwise follow themselves.
    /// </summary>
    public bool TryRealPalm(bool left, out Vector3 palm)
    {
        if (!TryPalm(left, out palm))
        {
            return false;
        }
        Arm arm = left ? _left : _right;
        palm = _body.position + (left ? _realLeft : _realRight) + arm.Target.rotation * arm.Palm;
        return true;
    }

    /// <summary>How far a point is from their hand and forearm. float.MaxValue while that hand isn't drawn.</summary>
    public float ToForearm(bool left, Vector3 point)
    {
        if (!TryPalm(left, out Vector3 palm))
        {
            return float.MaxValue;
        }
        Transform elbow = (left ? _left : _right).Chain.nodes[1].transform;
        return elbow ? FriendHoldRules.ToLine(point, elbow.position, palm) : Vector3.Distance(point, palm);
    }

    /// <summary>Once per frame, while the arms are posed.</summary>
    private void FollowHang() =>
        _hangShare = Mathf.MoveTowards(_hangShare, _hangsIn == Time.frameCount ? 1f : 0f, Time.deltaTime / HangFadeTime);

    private Vector3 Hanging(bool left, Vector3 wrist)
    {
        if (left)
        {
            _realLeft = wrist - _body.position;
        }
        else
        {
            _realRight = wrist - _body.position;
        }
        return left == _hangsLeft && _hangShare > 0f ? Vector3.Lerp(wrist, _hangsAt, _hangShare) : wrist;
    }
}
