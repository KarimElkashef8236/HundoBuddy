using System;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// The table with its net, and the ball with what belongs to it. Axes of TableRoot: x to the side, y up, z along the
/// table towards B's end, from the middle of the top. Metres.
/// </summary>
internal static partial class TennisShapes
{
    internal const float FloorY = -0.76f, NetHalf = 0.915f, BallRadius = 0.02f;

    private static readonly Color Edge = new(0.13f, 0.33f, 0.41f), Apron = new(0.07f, 0.13f, 0.17f),
        Metal = new(0.33f, 0.40f, 0.44f), Rubber = new(0.10f, 0.13f, 0.15f);

    /// <summary>All of the table that needs no texture: the soft shade on the floor, legs, sides and the net's posts.</summary>
    public static TennisShape Table()
    {
        var shape = new TennisShape { Dark = 0.30f };
        FloorShade(shape); // First: the legs are drawn over it.
        const float Half = TennisPaint.Wide / 2f, End = TennisPaint.Long / 2f;
        shape.Box(new Vector3(0f, -0.013f, 0f), new Vector3(2f * Half, 0.024f, 2f * End), Edge);
        foreach (int side in Sides)
        {
            shape.Box(new Vector3(side * (Half - 0.06f), -0.05f, 0f), new Vector3(0.02f, 0.05f, 2f * End - 0.12f), Apron);
            shape.Box(new Vector3(0f, -0.05f, side * (End - 0.06f)), new Vector3(2f * Half - 0.14f, 0.05f, 0.02f), Apron);
            // A pair of slim legs under each half, on one long foot.
            float z = side * 0.86f;
            shape.Box(new Vector3(0f, -0.045f, z), new Vector3(1.10f, 0.04f, 0.05f), Metal);
            foreach (int leg in Sides)
            {
                Leg(shape, new Vector3(leg * 0.50f, -0.045f, z), new Vector3(leg * 0.58f, FloorY + 0.03f, z));
            }
            shape.Box(new Vector3(0f, FloorY + 0.022f, z), new Vector3(1.28f, 0.032f, 0.055f), Metal);
            foreach (int end in Sides)
            {
                shape.Box(new Vector3(end * 0.62f, FloorY + 0.008f, z), new Vector3(0.09f, 0.016f, 0.09f), Rubber);
            }
            // The net's post, and the arm that holds it to the table.
            shape.Box(new Vector3(side * (NetHalf + 0.007f), 0.056f, 0f), new Vector3(0.014f, 0.20f, 0.018f), Metal);
            shape.Box(new Vector3(side * (Half + 0.082f), -0.032f, 0f), new Vector3(0.164f, 0.014f, 0.030f), Metal);
        }
        return shape;
    }

    private static readonly int[] Sides = { -1, 1 };

    private static void Leg(TennisShape shape, Vector3 top, Vector3 foot)
    {
        const float Thick = 0.022f;
        Vector3 x = Vector3.right * Thick, z = Vector3.forward * Thick;
        shape.Side(foot - x - z, top - x - z, top + x - z, foot + x - z, Metal);
        shape.Side(foot + x + z, top + x + z, top - x + z, foot - x + z, Metal);
        shape.Side(foot - x + z, top - x + z, top - x - z, foot - x - z, Metal);
        shape.Side(foot + x - z, top + x - z, top + x + z, foot + x + z, Metal);
    }

    // As if soft light came from everywhere above: dark under the table, fading out over half a metre around it.
    private static void FloorShade(TennisShape shape)
    {
        const int Steps = 9;
        const float Out = 0.45f, Most = 0.62f;
        float halfX = TennisPaint.Wide / 2f, halfZ = TennisPaint.Long / 2f;
        for (int i = 0; i < 2 * Steps; i++)
        {
            for (int k = 0; k < 2 * Steps; k++)
            {
                float across = Stop(i, Steps), along = Stop(k, Steps);
                float x = Math.Sign(across) * (halfX - Out + 2f * Out * Math.Abs(across));
                float z = Math.Sign(along) * (halfZ - Out + 2f * Out * Math.Abs(along));
                float dark = Most * Fade(Math.Abs(across)) * Fade(Math.Abs(along));
                shape.Corner(new Vector3(x, FloorY + 0.003f, z), new Color(0f, 0f, 0f, dark));
            }
        }
        for (int i = 0; i < 2 * Steps - 1; i++)
        {
            for (int k = 0; k < 2 * Steps - 1; k++)
            {
                int a = i * 2 * Steps + k;
                shape.Square(a, a + 1, a + 2 * Steps + 1, a + 2 * Steps);
            }
        }
    }

    // From -1 to 1, without 0: the two in the middle stand at the two ends of the even part.
    private static float Stop(int index, int steps) => index < steps
        ? -Math.Max((steps - 1f - index) / (steps - 1f), 1e-6f)
        : Math.Max((index - steps) / (steps - 1f), 1e-6f);

    private static float Fade(float share) => 1f - share * share * (3f - 2f * share);

    /// <summary>The top itself, for the texture. Its width goes along z.</summary>
    public static TennisShape TableTop()
    {
        const float Half = TennisPaint.Wide / 2f, End = TennisPaint.Long / 2f;
        var shape = new TennisShape();
        for (int i = 0; i < 4; i++)
        {
            bool isRight = i is 2 or 3, isFar = i is 1 or 2;
            shape.Corner(new Vector3(isRight ? Half : -Half, 0f, isFar ? End : -End), Color.white);
            shape.Spots.Add(new Vector2(isFar ? 1f : 0f, isRight ? 1f : 0f));
        }
        shape.Square(0, 1, 2, 3);
        return shape;
    }

    // ---------- The net ----------

    internal const int NetColumns = 40, NetRows = 5;

    /// <summary>The net, hanging straight. It is seen from both sides.</summary>
    public static TennisShape Net()
    {
        var shape = new TennisShape();
        for (int row = 0; row <= NetRows; row++)
        {
            for (int column = 0; column <= NetColumns; column++)
            {
                float x = NetHalf * (2f * column / NetColumns - 1f), up = (float)row / NetRows;
                shape.Corner(new Vector3(x, up * TennisPaint.NetHeight, 0f), Color.white);
                shape.Spots.Add(new Vector2(x / TennisPaint.Cell, up));
            }
        }
        for (int row = 0; row < NetRows; row++)
        {
            for (int column = 0; column < NetColumns; column++)
            {
                int a = row * (NetColumns + 1) + column, b = a + NetColumns + 1;
                shape.Square(a, b, b + 1, a + 1);
            }
        }
        return shape;
    }

    /// <summary>How far a place on the net gives way, as a share of the most.</summary>
    /// <param name="x">Metres from where the ball hit it.</param>
    /// <param name="up">0 at the table, 1 at the band.</param>
    internal static float Bulge(float x, float up) =>
        (float)Math.Exp(-(x * x) / (0.17f * 0.17f)) * (2.6f * up * (1f - up) + 0.35f * up);

    /// <summary>The net's swing after a hit: out within 50 ms, back, a little past the middle, still after 0.3 s.</summary>
    internal static float Swing(float seconds)
    {
        const float Out = 0.05f, Rest = 0.25f;
        if (seconds <= 0f || seconds >= Out + Rest)
        {
            return 0f;
        }
        if (seconds < Out)
        {
            return (float)Math.Sin(Math.PI / 2.0 * seconds / Out);
        }
        float share = (seconds - Out) / Rest;
        return (float)Math.Cos(1.5 * Math.PI * share) * (1f - share) * (1f - share);
    }

    // ---------- The ball ----------

    /// <summary>The ball without its marks. It isn't turned, so that its bright side stays on top.</summary>
    public static TennisShape Ball()
    {
        var shape = new TennisShape { Dark = 0.50f };
        shape.Ball(Vector3.zero, Vector3.one * BallRadius, 18, 28, Color.white);
        return shape;
    }

    private static readonly Color Ink = new(0.07f, 0.16f, 0.42f);

    /// <summary>
    /// A band, a big dot on one side of it and a small one on the other. They turn with the ball, so you see which way it
    /// spins and how fast. No dot is right in the middle of its side, where it would hardly move.
    /// </summary>
    public static TennisShape Marks()
    {
        var shape = new TennisShape();
        // The soft edges take the place of the smoothing that the game doesn't have in VR.
        Ring(shape, Vector3.up, new[] { 78f, 81.5f, 98.5f, 102f }, new[] { 0f, 1f, 1f, 0f }, 48, Ink);
        var big = new Vector3((float)Math.Sin(0.73), (float)Math.Cos(0.73), 0f);
        var small = new Vector3(-(float)Math.Sin(0.70), -(float)Math.Cos(0.70), 0f);
        Ring(shape, big, new[] { 0f, 12f, 24f, 32.5f, 36f }, new[] { 1f, 1f, 1f, 1f, 0f }, 32, Ink);
        Ring(shape, small, new[] { 0f, 9f, 16.5f, 20f }, new[] { 1f, 1f, 1f, 0f }, 24, Ink);
        return shape;
    }

    /// <summary>
    /// The same ball when it turns too fast to see its marks: soft rings around the axis (y). At 90 pictures a second a
    /// turning mark would only flicker, and could even seem to turn the other way.
    /// </summary>
    public static TennisShape Rings()
    {
        var shape = new TennisShape();
        float[] ways = { 0f, 14f, 22f, 38f, 44f, 54f, 60f, 76f, 82f, 98f, 104f, 120f, 126f, 136f, 142f, 158f, 166f, 180f };
        float[] dark = { 0.6f, 0.6f, 0f, 0f, 0.42f, 0.42f, 0f, 0f, 0.6f, 0.6f, 0f, 0f, 0.42f, 0.42f, 0f, 0f, 0.6f, 0.6f };
        Ring(shape, Vector3.up, ways, dark, 36, new Color(0.20f, 0.27f, 0.42f));
        return shape;
    }

    /// <summary>Rings on the ball around an axis.</summary>
    /// <param name="ways">Degrees from the axis, in order.</param>
    /// <param name="solid">How solid the colour is at each of them.</param>
    private static void Ring(TennisShape shape, Vector3 axis, float[] ways, float[] solid, int columns, Color seen)
    {
        const float Above = 1.012f; // A quarter of a millimetre, so that it doesn't fight with the ball below it.
        Vector3 across = Vector3.Cross(axis, Math.Abs(axis.z) < 0.9f ? Vector3.forward : Vector3.right).normalized;
        Vector3 third = Vector3.Cross(axis, across);
        int first = shape.Corners.Count;
        for (int row = 0; row < ways.Length; row++)
        {
            double from = ways[row] * Math.PI / 180.0;
            for (int column = 0; column <= columns; column++)
            {
                double around = 2.0 * Math.PI * column / columns;
                Vector3 way = axis * (float)Math.Cos(from)
                    + (across * (float)Math.Cos(around) + third * (float)Math.Sin(around)) * (float)Math.Sin(from);
                Color color = TennisShape.Lit(seen);
                color.a = solid[row];
                shape.Corner(way * (BallRadius * Above), color);
            }
        }
        for (int row = 0; row < ways.Length - 1; row++)
        {
            if (solid[row] <= 0f && solid[row + 1] <= 0f)
            {
                continue;
            }
            for (int column = 0; column < columns; column++)
            {
                int a = first + row * (columns + 1) + column, b = a + columns + 1;
                shape.Square(a, b, b + 1, a + 1);
            }
        }
    }

    /// <summary>The ball's shade on table or floor: 1 wide at half of its darkness.</summary>
    public static TennisShape Shade()
    {
        var shape = new TennisShape();
        var radii = new[] { 0.22f, 0.36f, 0.5f, 0.64f, 0.8f };
        var dark = new[] { 1f, 0.96f, 0.80f, 0.50f, 0.20f, 0f };
        shape.Disc(Vector3.zero, 28, radii, Array.ConvertAll(dark, a => new Color(0f, 0f, 0f, a)));
        return shape;
    }
}
