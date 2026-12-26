using UnityEngine;

namespace HundoBuddy;

// The hand with which a friend hangs on to a vehicle, a hull or a creature. Their real hand sways a little and is measured
// from their eyes, so here it would slide over the thing. See HangFriends.
internal sealed partial class RemoteVrHands
{
    private const float HangFadeTime = 0.2f;

    private Vector3 _hangsAt;
    private bool _hangsLeft;
    private int _hangsIn = -100; // The last frame in which this was said.
    private float _hangShare;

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

    /// <summary>Once per frame, while the arms are posed.</summary>
    private void FollowHang() =>
        _hangShare = Mathf.MoveTowards(_hangShare, _hangsIn == Time.frameCount ? 1f : 0f, Time.deltaTime / HangFadeTime);

    private Vector3 Hanging(bool left, Vector3 wrist) =>
        left == _hangsLeft && _hangShare > 0f ? Vector3.Lerp(wrist, _hangsAt, _hangShare) : wrist;
}
