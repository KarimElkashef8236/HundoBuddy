using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A round bar that a fist closes around: a handle, a lever, a grip. In the axes of the thing that it belongs to, in metres.
///
/// Where a bar lies in the fist, and how far each finger closes around it, was measured on the game's own hand: its
/// hands on the Seamoth's yoke, the Cyclops's wheel and the Prawn Suit's sticks. Plain sums, for testing.
/// </summary>
internal readonly struct HandBar
{
    /// <summary>The middle of the place for the fist.</summary>
    public readonly Vector3 Middle;

    /// <summary>Along the bar, to where the thumb belongs. One metre long.</summary>
    public readonly Vector3 Way;

    /// <summary>How far from the middle the fist may hold it, to either side.</summary>
    public readonly float Room;

    public readonly float Thick;

    /// <summary>The thumb may point to either end.</summary>
    public readonly bool IsEitherWay;

    /// <summary>
    /// A round knob on a panel instead: Middle is the middle of its flat end, Way goes into the panel. The palm lies over
    /// it, the fingers close around its edge, and the hand may turn about it as it likes.
    /// </summary>
    public readonly bool IsKnob;

    /// <summary>Where the palm faces, square to the bar, when there is only one good way to hold it. One metre long, or nothing.</summary>
    public readonly Vector3 Palm;

    /// <summary>How far the fist may be turned around the bar from there, to either side, in degrees.</summary>
    public readonly float Swing;

    /// <param name="palm">For a grip with a front and a back, such as one with a trigger. Without it the fist may lie any way around the bar.</param>
    public HandBar(Vector3 middle, Vector3 way, float room, float thick, bool isEitherWay = false, Vector3 palm = default, float swing = 0f)
    {
        Middle = middle;
        Way = way / Mathf.Sqrt(Vector3.Dot(way, way));
        Room = room;
        Thick = thick;
        IsEitherWay = isEitherWay;
        palm -= Way * Vector3.Dot(palm, Way);
        float size = Mathf.Sqrt(Vector3.Dot(palm, palm));
        Palm = size > 1e-4f ? palm / size : default;
        Swing = swing;
        IsKnob = false;
    }

    private HandBar(Vector3 end, Vector3 into)
    {
        Middle = end;
        Way = into / Mathf.Sqrt(Vector3.Dot(into, into));
        Room = 0f;
        Thick = KnobSize;
        IsEitherWay = false;
        IsKnob = true;
        Palm = default;
        Swing = 0f;
    }

    /// <summary>A knob of about 45 mm that stands 25 mm out of its panel. The fingers were fitted to that size.</summary>
    /// <param name="end">The middle of its flat end.</param>
    /// <param name="into">The way into the panel.</param>
    public static HandBar Knob(Vector3 end, Vector3 into) => new(end, into);

    // In the axes of the right hand's bone: x to the fingers, y out of the palm, z to the little finger. All three are the
    // other way round in the left one.
    private const float FromWrist = 0.095f, FromThumb = 0.0145f, InPalm = 0.032f;
    private static readonly Vector3 ToThumb = new Vector3(0.2f, -0.1f, -0.97f) / 0.99544f;

    // Where a knob's flat end is in such a hand, the way into its panel, and the fingers: thumb, index and middle finger
    // touch its edge, the other two hang beside it. Found by trying all of it on the game's own hand.
    private const float KnobSize = 0.045f;
    internal static readonly Vector3 KnobInHand = new(0.144f, 0.066f, -0.016f);
    private static readonly Vector3 IntoPanel = new Vector3(0.10f, 0.986f, -0.13f) / 0.99955f;
    private static readonly float[] AroundKnob = { 0.80f, 0.34f, 0.52f, 0.69f, 0.55f };

    // For bars of 16, 20, 25 mm and so on: thumb, index, middle, ring and little finger, from 0 straight to 1 closed.
    private static readonly float[] Sizes = { 0.016f, 0.020f, 0.025f, 0.030f, 0.035f, 0.040f, 0.050f, 0.060f };
    private static readonly float[,] Closed =
    {
        { 1.00f, 0.80f, 0.92f, 0.93f, 0.93f },
        { 0.95f, 0.77f, 0.88f, 0.90f, 0.89f },
        { 0.90f, 0.74f, 0.84f, 0.86f, 0.84f },
        { 0.80f, 0.71f, 0.80f, 0.83f, 0.79f },
        { 0.70f, 0.68f, 0.77f, 0.80f, 0.75f },
        { 0.60f, 0.65f, 0.74f, 0.77f, 0.71f },
        { 0.52f, 0.60f, 0.70f, 0.71f, 0.65f },
        { 0.45f, 0.56f, 0.65f, 0.66f, 0.59f },
    };

    /// <summary>Where the middle of such a bar lies in a closed hand, in the axes of the hand's bone.</summary>
    internal static Vector3 InFist(bool isLeft, float thick)
    {
        var place = new Vector3(FromWrist, InPalm + thick * 0.5f, FromThumb);
        return isLeft ? -place : place;
    }

    /// <summary>
    /// How a hand holds this bar when it would really be at this place: turned no more than it has to be, and as near as
    /// the bar allows. All of it in the axes of the bar's thing.
    /// </summary>
    public void Fit(bool isLeft, Vector3 wrist, Quaternion turn, out Vector3 heldWrist, out Quaternion heldTurn)
    {
        if (IsKnob)
        {
            float side = isLeft ? -1f : 1f;
            heldTurn = FromTo(turn * (IntoPanel * side), Way) * turn;
            heldWrist = Middle - heldTurn * (KnobInHand * side);
            return;
        }
        Vector3 fist = InFist(isLeft, Thick), thumb = turn * (isLeft ? -ToThumb : ToThumb), way = Way;
        if (IsEitherWay && Vector3.Dot(thumb, way) < 0f)
        {
            way = -way;
        }
        heldTurn = FromTo(thumb, way) * turn;
        if (Vector3.Dot(Palm, Palm) > 0.5f)
        {
            heldTurn = BackToPalm(isLeft, heldTurn) * heldTurn;
        }
        float along = Vector3.Dot(wrist + turn * fist - Middle, Way);
        heldWrist = Middle + Way * (along < -Room ? -Room : along > Room ? Room : along) - heldTurn * fist;
    }

    /// <summary>The turn around the bar that brings the palm back to within the swing.</summary>
    private Quaternion BackToPalm(bool isLeft, Quaternion turn)
    {
        Vector3 faces = turn * new Vector3(0f, isLeft ? -1f : 1f, 0f);
        float off = Mathf.Atan2(Vector3.Dot(Vector3.Cross(Palm, faces), Way), Vector3.Dot(Palm, faces)), most = Swing * Mathf.Deg2Rad;
        float half = (off > most ? most - off : off < -most ? -most - off : 0f) * 0.5f;
        float sine = Mathf.Sin(half);
        return new Quaternion(Way.x * sine, Way.y * sine, Way.z * sine, Mathf.Cos(half));
    }

    /// <summary>How far the five fingers close around this one.</summary>
    public void Close(float[] into)
    {
        if (IsKnob)
        {
            Array.Copy(AroundKnob, into, FingerCurls.PerHand);
        }
        else
        {
            Fingers(Thick, into);
        }
    }

    /// <summary>How far the five fingers close around a bar of this size.</summary>
    public static void Fingers(float thick, float[] into)
    {
        int last = Sizes.Length - 1, i = 0;
        while (i < last - 1 && thick > Sizes[i + 1])
        {
            i++;
        }
        float share = (thick - Sizes[i]) / (Sizes[i + 1] - Sizes[i]);
        share = share < 0f ? 0f : share > 1f ? 1f : share;
        for (int finger = 0; finger < FingerCurls.PerHand; finger++)
        {
            into[finger] = Closed[i, finger] + (Closed[i + 1, finger] - Closed[i, finger]) * share;
        }
    }

    /// <summary>The shortest turn from one direction to the other. Unity's own can't run in the tests.</summary>
    internal static Quaternion FromTo(Vector3 from, Vector3 to)
    {
        Vector3 axis = Vector3.Cross(from, to);
        float w = 1f + Vector3.Dot(from, to);
        if (w < 1e-4f)
        {
            // Right the other way round: about anything that is square to it.
            axis = Vector3.Cross(from, from.x * from.x < 0.5f ? new Vector3(1f, 0f, 0f) : new Vector3(0f, 1f, 0f));
            w = 0f;
        }
        float size = Mathf.Sqrt(Vector3.Dot(axis, axis) + w * w);
        return new Quaternion(axis.x / size, axis.y / size, axis.z / size, w / size);
    }
}
