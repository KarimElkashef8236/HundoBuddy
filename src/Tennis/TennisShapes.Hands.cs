using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// Bats and gloves. A bat's axes: z out of its red side, y to the tip, from the middle of the blade. A glove's axes:
/// y out of the palm, z along the fingers, from the middle of the palm. All are made for the right hand.
/// </summary>
internal static partial class TennisShapes
{
    internal const float BladeWide = 0.150f, BladeHigh = 0.158f;

    /// <summary>From the middle of the blade to the end of the handle.</summary>
    internal const float HandleEnd = 0.164f;

    private const float Face = 0.0052f, Wood = 0.0030f; // Half as thick as the bat, and as its wood.
    private const float RubberFrom = -0.064f;           // Below this the wood shows.

    private static readonly Color Red = new(0.74f, 0.10f, 0.11f), Black = new(0.155f, 0.170f, 0.190f),
        Ply = new(0.80f, 0.63f, 0.42f), Grain = new(0.62f, 0.44f, 0.27f);

    // A label at the foot of each rubber and the stripe on that side of the handle tell what it is: all-round, spinny, slow,
    // long pimples, anti.
    private static readonly Color[] Stripes =
    {
        new(0.16f, 0.45f, 0.66f), new(0.86f, 0.46f, 0.13f), new(0.28f, 0.58f, 0.36f), new(0.62f, 0.40f, 0.78f), new(0.80f, 0.80f, 0.76f),
    };

    /// <summary>The colour on the handle that tells one kind of rubber from another.</summary>
    internal static Color StripeOf(BatKind kind) => Stripes[(int)kind];

    private static readonly Color Cloth = new(0.40f, 0.51f, 0.57f), Cuff = new(0.17f, 0.25f, 0.30f),
        Seam = new(0.62f, 0.76f, 0.80f), Inside = new(0.05f, 0.07f, 0.09f);

    internal enum Grip { Open, Closed, Points }

    // ---------- The bat ----------

    public static TennisShape Bat(Rubbers bat)
    {
        var shape = new TennisShape();
        Vector2[] edge = BladeEdge();
        foreach (bool isRed in new[] { true, false })
        {
            BatKind kind = bat.Of(isRed);
            Color rubber = isRed ? Red : Black, label = Stripes[(int)kind];
            float z = isRed ? Face : -Face;
            // Anti is as dull as an old rubber.
            FaceOf(shape, edge, z, kind == BatKind.Anti ? Color.Lerp(rubber, new Color(0.36f, 0.33f, 0.32f), 0.35f) : rubber);
            if (kind == BatKind.LongPimples)
            {
                Pimples(shape, z, TennisShape.Lit(rubber, 1.45f));
            }
            Patch(shape, new Vector2(0f, RubberFrom + 0.009f), 0.019f, 0.0035f, z, label);
        }
        Rim(shape, edge);
        Handle(shape, Stripes[(int)bat.Red], Stripes[(int)bat.Black]);
        return shape;
    }

    // Rows of little dots, a bit farther apart than on a real one, or nobody would see them.
    private static void Pimples(TennisShape shape, float z, Color color)
    {
        const float Between = 0.0085f, Inside = 0.93f;
        for (int row = -8; row <= 8; row++)
        {
            for (int i = -8; i <= 8; i++)
            {
                var at = new Vector2((i + (row & 1) * 0.5f) * Between, 0.006f + row * Between * 0.87f);
                float across = at.x / (BladeWide / 2f), up = (at.y - 0.006f) / (BladeHigh / 2f - 0.006f);
                if (across * across + up * up < Inside * Inside && at.y > RubberFrom + 0.016f)
                {
                    Pimple(shape, at, z, color);
                }
            }
        }
    }

    private static void Pimple(TennisShape shape, Vector2 middle, float z, Color color)
    {
        const float Wide = 0.0021f, High = 0.0008f;
        float side = z > 0f ? 1f : -1f;
        int tip = shape.Corner(new Vector3(middle.x, middle.y, z + side * High), color), foot = shape.Corners.Count;
        for (int i = 0; i < 4; i++)
        {
            shape.Corner(new Vector3(middle.x + (i == 0 ? Wide : i == 2 ? -Wide : 0f) * side, middle.y + (i == 1 ? Wide : i == 3 ? -Wide : 0f), z), color);
        }
        for (int i = 0; i < 4; i++)
        {
            shape.Triangle(tip, foot + i, foot + (i + 1) % 4);
        }
    }

    // Something that stands out from a rubber by a hair, with sloping sides.
    private static void Patch(TennisShape shape, Vector2 middle, float wide, float high, float z, Color color)
    {
        const float Above = 0.0004f;
        float side = z > 0f ? 1f : -1f;
        int Corner(int i, float size, float up)
        {
            float x = i is 0 or 3 ? -wide : wide, y = i < 2 ? -high : high;
            return shape.Corner(new Vector3(middle.x + x * size * side, middle.y + y * size, z + up * side), TennisShape.Lit(color, size > 1f ? 0.7f : 1f));
        }
        int top = shape.Corners.Count;
        for (int i = 0; i < 4; i++)
        {
            Corner(i, 1f, Above);
        }
        for (int i = 0; i < 4; i++)
        {
            Corner(i, 1.25f, 0f);
        }
        shape.Square(top, top + 1, top + 2, top + 3);
        for (int i = 0; i < 4; i++)
        {
            int next = (i + 1) % 4;
            shape.Square(top + next, top + i, top + 4 + i, top + 4 + next);
        }
    }

    /// <summary>The outline of the blade, round like a clock when you look at the red side.</summary>
    internal static Vector2[] BladeEdge()
    {
        const int Points = 72;
        const float Middle = 0.006f; // The blade is widest a little above its middle.
        var edge = new Vector2[Points];
        for (int i = 0; i < Points; i++)
        {
            double around = 2.0 * Math.PI * i / Points;
            double x = Math.Sin(around), y = Math.Cos(around);
            // Above nearly a circle, a little fuller. Below it narrows towards the handle.
            double full = y >= 0 ? 2.12 : 1.86, high = y >= 0 ? BladeHigh / 2f - Middle : BladeHigh / 2f + Middle;
            double size = Math.Pow(Math.Pow(Math.Abs(x), full) + Math.Pow(Math.Abs(y), full), -1.0 / full);
            edge[i] = new Vector2((float)(x * size * BladeWide / 2f), Middle + (float)(y * size * high));
        }
        return edge;
    }

    // One side: the rubber, a thin light rim, so that the black side doesn't get lost in the dark, and bare wood below.
    private static void FaceOf(TennisShape shape, Vector2[] edge, float z, Color rubber)
    {
        var inside = new List<Vector2>();
        var wood = new List<Vector2>();
        for (int i = 0; i < edge.Length; i++)
        {
            Vector2 a = edge[i], b = edge[(i + 1) % edge.Length];
            (a.y >= RubberFrom ? inside : wood).Add(a);
            if (a.y >= RubberFrom != b.y >= RubberFrom)
            {
                Vector2 cut = Vector2.Lerp(a, b, (RubberFrom - a.y) / (b.y - a.y));
                inside.Add(cut);
                wood.Add(cut);
            }
        }
        // Seen from its own side the red one goes round like a clock, and the black one the other way.
        Fan(shape, inside, new Vector2(0f, 0.012f), z, z > 0f, y => TennisShape.Lit(rubber, 0.80f + 3.2f * y));
        float bare = z > 0f ? Wood : -Wood;
        Fan(shape, wood, new Vector2(0f, RubberFrom - 0.006f), bare, z > 0f, _ => TennisShape.Lit(Ply, 0.85f));
        // The step from the wood up to the rubber.
        Vector2 left = Vector2.zero, right = Vector2.zero;
        foreach (Vector2 at in inside)
        {
            if (Math.Abs(at.y - RubberFrom) < 1e-6f)
            {
                left = at.x < 0f ? at : left;
                right = at.x > 0f ? at : right;
            }
        }
        Vector2 from = z > 0f ? right : left, to = z > 0f ? left : right;
        shape.Side(new Vector3(from.x, from.y, bare), new Vector3(from.x, from.y, z), new Vector3(to.x, to.y, z),
            new Vector3(to.x, to.y, bare), rubber);
    }

    private static void Fan(TennisShape shape, List<Vector2> edge, Vector2 middle, float z, bool isFront, Func<float, Color> paint)
    {
        int first = shape.Corners.Count, count = edge.Count;
        shape.Corner(new Vector3(middle.x, middle.y, z), paint(middle.y));
        float[] shares = { 0.55f, 0.968f, 0.972f, 1f };
        for (int ring = 0; ring < shares.Length; ring++)
        {
            foreach (Vector2 at in edge)
            {
                Vector2 place = Vector2.Lerp(middle, at, shares[ring]);
                shape.Corner(new Vector3(place.x, place.y, z), ring < 2 ? paint(place.y) : TennisShape.Lit(Ply, 0.8f));
            }
        }
        void Add(int a, int b, int c)
        {
            shape.Triangle(a, isFront ? b : c, isFront ? c : b);
        }
        for (int i = 0; i < count; i++)
        {
            int next = (i + 1) % count;
            Add(first, first + 1 + next, first + 1 + i);
            for (int ring = 0; ring < shares.Length - 1; ring++)
            {
                int a = first + 1 + ring * count, b = a + count;
                Add(a + i, a + next, b + next);
                Add(a + i, b + next, b + i);
            }
        }
    }

    // The edge all around: red rubber, wood, black rubber. Below the rubber there is only the wood.
    private static void Rim(TennisShape shape, Vector2[] edge)
    {
        float[] heights = { Face, Wood, -Wood, -Face };
        Color[] colors = { Red, Ply, Black };
        for (int i = 0; i < edge.Length; i++)
        {
            Vector2 a = edge[i], b = edge[(i + 1) % edge.Length];
            bool hasRubber = (a.y + b.y) / 2f >= RubberFrom;
            for (int band = 0; band < 3; band++)
            {
                if (band != 1 && !hasRubber)
                {
                    continue;
                }
                Color light = TennisShape.Lit(colors[band], band == 1 ? 0.95f : 0.65f);
                float up = heights[band], down = heights[band + 1];
                shape.Square(shape.Corner(new Vector3(a.x, a.y, up), light), shape.Corner(new Vector3(b.x, b.y, up), light),
                    shape.Corner(new Vector3(b.x, b.y, down), light), shape.Corner(new Vector3(a.x, a.y, down), light));
            }
        }
    }

    private static void Handle(TennisShape shape, Color redStripe, Color blackStripe)
    {
        const int Around = 28;
        const float From = -0.066f;
        float[] shares = { 0f, 0.10f, 0.45f, 0.85f, 0.985f, 1f };
        float[] wide = { 0.0145f, 0.0140f, 0.0140f, 0.0162f, 0.0168f, 0.0150f };
        float[] deep = { 0.0050f, 0.0108f, 0.0114f, 0.0118f, 0.0116f, 0.0100f }; // Rounded towards the blade.
        int first = shape.Corners.Count;
        for (int ring = 0; ring < shares.Length; ring++)
        {
            float y = From + (-HandleEnd - From) * shares[ring];
            for (int i = 0; i < Around; i++)
            {
                double around = 2.0 * Math.PI * (i + 0.5) / Around;
                double x = Math.Sin(around), z = Math.Cos(around);
                double size = Math.Pow(Math.Pow(Math.Abs(x), 3.0) + Math.Pow(Math.Abs(z), 3.0), -1.0 / 3.0);
                float across = (float)(x * size);
                // Light and dark layers of wood, and the stripe in the middle of each broad side.
                Color seen = Math.Abs(across) < 0.30f ? z > 0.0 ? redStripe : blackStripe : Math.Abs(across) < 0.72f ? Ply : Grain;
                shape.Corner(new Vector3(across * wide[ring], y, (float)(z * size) * deep[ring]),
                    TennisShape.Lit(seen, 0.60f + 0.40f * (float)Math.Abs(z)));
            }
        }
        for (int ring = 0; ring < shares.Length - 1; ring++)
        {
            for (int i = 0; i < Around; i++)
            {
                int next = (i + 1) % Around, a = first + ring * Around, b = a + Around;
                shape.Square(a + i, b + i, b + next, a + next);
            }
        }
        int cap = shape.Corner(new Vector3(0f, -HandleEnd, 0f), TennisShape.Lit(Grain, 0.8f));
        int last = first + (shares.Length - 1) * Around;
        for (int i = 0; i < Around; i++)
        {
            shape.Triangle(cap, last + (i + 1) % Around, last + i);
        }
    }

    // ---------- The gloves ----------

    /// <summary>The hand that holds the bat, in the axes of that bat.</summary>
    public static TennisShape BatGlove(bool isLeft, bool isPen)
    {
        var shape = new TennisShape();
        shape.Add(BatGlove(), isLeft);
        if (isPen)
        {
            Vector3 blade = BatGrip.PenBlade(isLeft, out Quaternion turn);
            Quaternion back = BatGrip.Back(turn);
            for (int i = 0; i < shape.Corners.Count; i++)
            {
                shape.Corners[i] = back * (shape.Corners[i] - blade);
            }
        }
        return shape;
    }

    /// <summary>The hand around the handle, in the bat's axes: the thumb on the red side, the first finger on the black one.</summary>
    public static TennisShape BatGlove()
    {
        // Light from the red side and a little from above, so that the fingers stand out from each other.
        var shape = new TennisShape { Light = new Vector3(0.1f, 0.75f, 0.65f).normalized, Dark = 0.22f };
        var wrist = new Vector3(-0.052f, -0.138f, -0.014f);
        shape.Ball(new Vector3(-0.020f, -0.118f, -0.0215f), new Vector3(0.030f, 0.029f, 0.0125f), 10, 14, Cloth);
        for (int finger = 0; finger < 4; finger++)
        {
            float y = -0.088f - 0.0172f * finger, thick = finger == 3 ? 0.0078f : 0.0088f;
            var knuckle = new Vector3(0.006f, y, -0.0235f);
            shape.Rod(wrist + new Vector3(0f, 0.018f - 0.012f * finger, 0f), knuckle, 0.0135f, 0.0105f, 10, Cloth);
            if (finger == 0)
            {
                // Along the lower edge of the black rubber.
                Bent(shape, thick, Cloth, knuckle, new Vector3(0.027f, -0.066f, -0.0165f), new Vector3(0.049f, -0.039f, -0.0145f));
                continue;
            }
            Bent(shape, thick, Cloth, knuckle, new Vector3(0.0265f, y - 0.001f, -0.009f), new Vector3(0.0245f, y - 0.002f, 0.0125f),
                new Vector3(0.006f, y - 0.002f, 0.0205f));
        }
        Bent(shape, 0.0102f, Cloth, wrist + new Vector3(0.006f, 0.012f, 0.004f), new Vector3(-0.031f, -0.100f, 0.0095f),
            new Vector3(-0.012f, -0.060f, 0.0150f));
        CuffOf(shape, wrist, wrist + new Vector3(-0.030f, -0.030f, -0.004f));
        return shape;
    }

    /// <summary>The free hand.</summary>
    public static TennisShape Glove(Grip grip)
    {
        var shape = new TennisShape { Light = new Vector3(0.15f, 0.9f, -0.4f).normalized, Dark = 0.25f };
        var wrist = new Vector3(0f, -0.016f, -0.052f);
        float[] across = { 0.030f, 0.010f, -0.010f, -0.029f }; // From the first finger to the little one.
        float[] longs = { 0.070f, 0.078f, 0.072f, 0.056f };
        shape.Ball(new Vector3(0f, -0.0135f, -0.004f), new Vector3(0.037f, 0.0125f, 0.050f), 10, 16, Cloth);
        for (int finger = 0; finger < 4; finger++)
        {
            float x = across[finger], length = longs[finger], thick = finger == 3 ? 0.0082f : 0.0094f;
            var knuckle = new Vector3(x, -0.012f, 0.036f + (finger is 1 or 2 ? 0.004f : 0f));
            shape.Rod(wrist + new Vector3(x * 0.55f, 0f, 0f), knuckle, 0.0130f, 0.0118f, 10, Cloth);
            if (grip == Grip.Open)
            {
                Bent(shape, thick, Cloth, knuckle, knuckle + new Vector3(x * 0.10f, 0.004f, 0.44f * length),
                    knuckle + new Vector3(x * 0.16f, 0.015f, 0.76f * length), knuckle + new Vector3(x * 0.18f, 0.030f, length));
            }
            else if (grip == Grip.Points && finger == 0)
            {
                Bent(shape, thick, Cloth, knuckle, PointTip + new Vector3(0.003f, -0.006f, -0.038f), PointTip - new Vector3(0f, 0f, thick * 0.8f));
            }
            else
            {
                // Around a ball in the palm, or nearly a fist when one finger points.
                float open = grip == Grip.Closed ? 1f : 0.62f;
                Bent(shape, thick, Cloth, knuckle, new Vector3(x * 0.92f, 0.010f * open, 0.052f), new Vector3(x * 0.72f, 0.044f * open, 0.042f),
                    new Vector3(x * 0.55f, 0.062f * open, 0.016f + 0.004f * open));
            }
        }
        var ball = new Vector3(0.024f, -0.012f, -0.030f);
        Vector3 joint = grip == Grip.Open ? new Vector3(0.052f, -0.004f, 0.004f) : new Vector3(0.044f, 0.010f, 0.004f);
        Vector3 tip = grip == Grip.Open ? new Vector3(0.062f, 0.010f, 0.034f)
            : grip == Grip.Closed ? new Vector3(0.029f, 0.039f, 0.014f) : new Vector3(0.016f, 0.026f, 0.030f);
        Bent(shape, 0.0108f, Cloth, ball, joint, tip);
        CuffOf(shape, wrist, wrist + new Vector3(0f, -0.002f, -0.036f));
        return shape;
    }

    /// <summary>The end of the finger that points, for the right hand.</summary>
    internal static readonly Vector3 PointTip = new(0.025f, 0.004f, 0.102f);

    private static void Bent(TennisShape shape, float thick, Color seen, params Vector3[] joints)
    {
        for (int i = 0; i < joints.Length - 1; i++)
        {
            shape.Rod(joints[i], joints[i + 1], thick * (1f - 0.05f * i), thick * (0.95f - 0.05f * i), 10, seen);
        }
    }

    // The wrist and a sleeve with a light seam. It is open and dark inside: that is the side you see of your own hand.
    private static void CuffOf(TennisShape shape, Vector3 wrist, Vector3 end)
    {
        shape.Turned(wrist, end, 20, new[] { -0.55f, 0f, 0.45f, 0.45f, 0.50f, 0.86f, 0.86f, 0.94f, 0.94f, 1f, 1f, 0.90f, 0.70f },
            new[] { 0.004f, 0.0215f, 0.0230f, 0.0255f, 0.0272f, 0.0290f, 0.0290f, 0.0292f, 0.0292f, 0.0290f, 0.0262f, 0.0255f, 0f },
            new[] { Cloth, Cloth, Cloth, Cuff, Cuff, Cuff, Seam, Seam, Cuff, Cuff, Inside, Inside, Inside });
    }
}
