using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The sums behind showing a friend who walks inside a Cyclops. Positions are in the Cyclops's own axes.
/// Kept apart from RemoteMotionSmoother so they can be tested without the game.
/// </summary>
internal sealed class CyclopsWalk
{
    /// <summary>How far the shown position trails the received one (seconds).</summary>
    internal const float FollowTime = 0.1f;
    private const float MeasureOver = 0.1f;
    private const float PacketGap = 0.5f;
    private const float ShownGap = 0.25f;
    private const float JumpDistance = 2f;

    private Vector3 _from, _last;
    private float _since = -100f, _lastAt = -100f;
    private Vector3 _speed;

    /// <summary>
    /// Their walking velocity, from the position in every packet. Measured over a tenth of a second, because packets
    /// arrive unevenly and often two at a time, so the step between two of them says little about speed.
    /// </summary>
    public Vector3 Measure(Vector3 position, float now)
    {
        bool restart = now - _lastAt > PacketGap || IsJump(position, _last);
        _last = position;
        _lastAt = now;
        if (restart)
        {
            _speed = Vector3.zero;
        }
        else if (now - _since >= MeasureOver)
        {
            _speed = (position - _from) / (now - _since);
        }
        else
        {
            return _speed;
        }
        _from = position;
        _since = now;
        return _speed;
    }

    /// <summary>Whether to glide on from what was shown last, rather than jump to the received position (a ladder, a new Cyclops).</summary>
    public static bool Continues(Vector3 shown, float shownAt, Vector3 received, float now) =>
        now - shownAt < ShownGap && !IsJump(received, shown);

    /// <summary>The share of the remaining way to go this frame, the same at any frame rate.</summary>
    public static float Share(float deltaTime, float time) => 1f - Mathf.Exp(-deltaTime / time);

    private static bool IsJump(Vector3 a, Vector3 b) => (a - b).sqrMagnitude > JumpDistance * JumpDistance;
}
