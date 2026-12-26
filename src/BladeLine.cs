using UnityEngine;

namespace HundoBuddy;

/// <summary>Where the blade of a knife is, and the sums behind swinging one.</summary>
internal static class BladeLine
{
    // From the guard to the tip, in the knife's own directions. The heat blade has the same shape. Metres.
    private static float _guard = 0.03f, _tip = 0.2f;

    /// <summary>The blade in your own hand, in the axes of the room you play in, where your hand really is.</summary>
    /// <param name="wrist">In the same axes.</param>
    public static bool TryOwn(Knife knife, Transform room, out Vector3 guard, out Vector3 tip, out Vector3 wrist)
    {
        Transform bone = HelmWheelHands.Wrist(1);
        guard = tip = wrist = default;
        if (!bone || !room || !HelmWheelHands.IsTracked(1, Time.unscaledTime) || !HelmWheelHands.TryWrist(1, out Vector3 at, out Quaternion turn))
        {
            return false;
        }
        // The hand is drawn late in the frame, and may still be where the ship was a frame ago.
        Quaternion move = turn * Quaternion.Inverse(bone.rotation);
        Ends(knife, out Vector3 from, out Vector3 to);
        guard = room.InverseTransformPoint(at + move * (from - bone.position));
        tip = room.InverseTransformPoint(at + move * (to - bone.position));
        wrist = room.InverseTransformPoint(at);
        return true;
    }

    /// <summary>The blade where it is drawn, in the world.</summary>
    public static void Ends(Knife knife, out Vector3 guard, out Vector3 tip)
    {
        guard = knife.transform.TransformPoint(new Vector3(0f, _guard, 0f));
        tip = knife.transform.TransformPoint(new Vector3(0f, _tip, 0f));
    }

    /// <summary>How close two lines come, and where on each: 0 at its start, 1 at its end.</summary>
    internal static float Closest(Vector3 a, Vector3 aEnd, Vector3 b, Vector3 bEnd, out float onA, out float onB)
    {
        Vector3 along = aEnd - a, other = bEnd - b, between = a - b;
        float aa = Vector3.Dot(along, along), bb = Vector3.Dot(other, other), ab = Vector3.Dot(along, other);
        float ac = Vector3.Dot(along, between), bc = Vector3.Dot(other, between);
        float turned = aa * bb - ab * ab; // 0 when they are parallel, and then any place will do.
        onA = turned > 1e-8f ? Mathf.Clamp01((ab * bc - ac * bb) / turned) : 0f;
        onB = bb > 1e-8f ? Mathf.Clamp01((ab * onA + bc) / bb) : 0f;
        onA = aa > 1e-8f ? Mathf.Clamp01((ab * onB - ac) / aa) : 0f;
        return (a + along * onA - b - other * onB).magnitude;
    }
}

/// <summary>
/// How fast something moves, measured over a few frames, because the place of a controller trembles from one to the
/// next.
///
/// Pure code with no Unity calls, so it can be tested on its own.
/// </summary>
internal sealed class PaceMeter
{
    private const int Size = 16;
    private const float Stretch = 0.03f, Broken = 0.1f; // Seconds one measurement covers, and what is a hitch.
    private const float TooFast = 20f; // Metres per second. Faster than an arm: the headset lost the controller.

    private readonly Vector3[] _places = new Vector3[Size];
    private readonly float[] _times = new float[Size];
    private int _count;

    public void Clear() => _count = 0;

    /// <summary>Metres per second. Zero while there is too little to tell.</summary>
    public Vector3 Add(float now, Vector3 place)
    {
        _places[_count % Size] = place;
        _times[_count % Size] = now;
        _count++;
        for (int i = _count - 2; i >= 0 && i >= _count - Size; i--)
        {
            float time = now - _times[i % Size];
            if (time >= Stretch)
            {
                Vector3 pace = (place - _places[i % Size]) / time;
                return time <= Broken && pace.sqrMagnitude < TooFast * TooFast ? pace : Vector3.zero;
            }
        }
        return Vector3.zero;
    }
}

/// <summary>
/// Tells a real swing from a hand that just moves, and lets each swing cut once.
///
/// A swing is over when the blade has nearly stopped or goes back the other way. Pure code with no Unity calls.
/// </summary>
internal sealed class SwingGate
{
    private const float Rest = 0.5f;   // Seconds between two cuts. The game's own pause between two uses of a tool.
    private const float Latest = 1.5f; // Seconds from the pull to the game's own cut, at most.

    private bool _cut;
    private Vector3 _way;
    private float _cutAt = -100f, _usedAt = -100f, _pulledAt = -100f;

    /// <summary>Called every frame. Whether the blade cuts what it goes through now.</summary>
    /// <param name="tip">How fast the tip moves, and which way.</param>
    /// <param name="hand">How fast the hand moves.</param>
    public bool Cuts(float now, Vector3 tip, float hand, float fastTip, float fastHand)
    {
        float speed = tip.magnitude;
        if (_cut && (speed < fastTip * 0.5f || Vector3.Dot(tip, _way) < 0f))
        {
            _cut = false;
        }
        return !_cut && speed >= fastTip && hand >= fastHand && now - _cutAt >= Rest && now - _usedAt >= Rest;
    }

    /// <summary>It went through something.</summary>
    public void Cut(float now, Vector3 tip)
    {
        _cut = true;
        _way = tip;
        _cutAt = now;
    }

    /// <summary>The trigger was pulled. The game's knife only cuts later, in the middle of its own movement.</summary>
    public void Pulled(float now) => _pulledAt = now;

    /// <summary>
    /// Whether the swing in which the trigger was pulled has cut already, or cut while the game's knife was still on its
    /// way. Then the trigger doesn't make a second cut.
    /// </summary>
    /// <param name="within">Seconds between the swing's cut and the pull.</param>
    public bool JustCut(float now, float within) => _cutAt > (now - _pulledAt < Latest ? _pulledAt : now) - within;

    /// <summary>The trigger cut. The rest of the arm's movement doesn't cut again.</summary>
    public void UsedTrigger(float now) => _usedAt = now;

    public void Clear()
    {
        _cut = false;
        _cutAt = _usedAt = _pulledAt = -100f;
    }
}
