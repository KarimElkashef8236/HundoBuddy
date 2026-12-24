using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>A box collider of the ship, turned as it hangs there, in the ship's axes.</summary>
internal readonly struct ReachBox
{
    private readonly Vector3 _middle, _half;
    private readonly Quaternion _toBox;

    /// <param name="toBox">From the ship's axes to the box's own.</param>
    public ReachBox(Vector3 middle, Quaternion toBox, Vector3 half)
    {
        _middle = middle;
        _toBox = toBox;
        _half = half;
    }

    /// <summary>Only for a box that stays where it is in the ship.</summary>
    public static ReachBox Of(BoxCollider box, Transform ship)
    {
        Transform place = box.transform;
        return new ReachBox(ship.InverseTransformPoint(place.TransformPoint(box.center)),
            Quaternion.Inverse(place.rotation) * ship.rotation, Vector3.Scale(box.size, place.lossyScale) * 0.5f);
    }

    /// <summary>How far a palm is outside the box. 0 inside, float.MaxValue further out than the margin.</summary>
    public float Distance(Vector3 palm, float margin)
    {
        Vector3 inBox = _toBox * (palm - _middle);
        return HandReach.Within(HandReach.Beyond(inBox, _half).magnitude, margin);
    }
}

/// <summary>The sums behind taking hold of things: what is in reach, how far it was pulled, and how it lies in the hand.</summary>
internal static class HandReach
{
    /// <summary>How far past the end of a stretch from -half to half.</summary>
    internal static float Beyond(float at, float half) => Math.Max(0f, Math.Abs(at) - half);

    /// <summary>The same for a box, along each of its sides. Zero inside.</summary>
    internal static Vector3 Beyond(Vector3 at, Vector3 half) => new(Beyond(at.x, half.x), Beyond(at.y, half.y), Beyond(at.z, half.z));

    internal static float Within(float distance, float reach) => distance <= reach ? distance : float.MaxValue;

    /// <summary>How far a palm is from an upright line.</summary>
    /// <param name="half">Half the line's length.</param>
    internal static float FromUpright(Vector3 palm, Vector3 middle, float half)
    {
        Vector3 off = palm - middle;
        off.y = Beyond(off.y, half);
        return off.magnitude;
    }

    /// <summary>How far apart two places are when heights don't count.</summary>
    internal static float AlongFloor(Vector3 a, Vector3 b)
    {
        Vector3 off = a - b;
        off.y = 0f;
        return off.magnitude;
    }

    /// <summary>The place of the fullest one, or -1 when there is none. The first of several that are as full.</summary>
    internal static int Fullest(IList<float> charges)
    {
        int best = -1;
        for (int i = 0; i < charges.Count; i++)
        {
            if (best < 0 || charges[i] > charges[best])
            {
                best = i;
            }
        }
        return best;
    }

    internal static int Percent(float charge, float capacity) =>
        capacity > 0f ? (int)Math.Round(Mathf.Clamp01(charge / capacity) * 100f) : 0;

    /// <summary>Which of its own axes a thing is longest along.</summary>
    internal static Vector3 LongWay(Vector3 size) =>
        size.x >= size.y && size.x >= size.z ? new Vector3(1f, 0f, 0f) : size.y >= size.z ? new Vector3(0f, 1f, 0f) : new Vector3(0f, 0f, 1f);

    /// <summary>The smallest of the three sizes: how thick a thing is that you close your hand around.</summary>
    internal static float Thickness(Vector3 size) => Math.Min(size.x, Math.Min(size.y, size.z));

    /// <summary>The way the palm faces. The two hands are mirrored, so the same bones say the opposite.</summary>
    /// <param name="toFingers">From the wrist to the fingers.</param>
    /// <param name="toIndex">Across the knuckles, from the little finger to the index finger.</param>
    internal static Vector3 PalmFaces(Vector3 toFingers, Vector3 toIndex, bool left) =>
        (left ? Vector3.Cross(toIndex, toFingers) : Vector3.Cross(toFingers, toIndex)).normalized;
}
