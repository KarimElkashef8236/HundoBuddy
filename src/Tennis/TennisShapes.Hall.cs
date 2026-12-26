using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// The calm hall around the table: a closed box, seen from inside, a few centimetres within the walls of the ship's
/// middle room. In the ship's axes. A dark wall without any pattern gives the eyes no distance, so the 1.7 m behind
/// the friend don't feel narrow. Only the floor has a faint pattern, so that you know where you stand.
/// </summary>
internal static partial class TennisShapes
{
    internal const float HallLeft = -3.03f, HallRight = 2.93f, HallFloor = -0.81f, HallEaves = 1.30f, HallTop = 2.55f,
        HallSlope = 2.0f, HallBack = -3.55f, HallFront = 0.70f;

    private static readonly Vector2 Pool = new(-0.05f, -1.43f); // Below the middle of the table.

    private static readonly Color Low = new(0.115f, 0.165f, 0.215f), High = new(0.050f, 0.075f, 0.105f),
        Ground = new(0.100f, 0.150f, 0.195f), Bright = new(0.220f, 0.315f, 0.380f);

    private const float Past = 0.02f;

    public static TennisShape Hall()
    {
        var shape = new TennisShape();
        Floor(shape);
        // The walls, from corner to corner, in columns that go all the way over the ceiling. Everything reaches a little
        // past its neighbours: where they only met, single pixels of what is behind would flash up.
        Vector2[] around =
        {
            new(HallLeft, HallFloor), new(HallLeft, HallEaves), new(-HallSlope, HallTop), new(HallSlope, HallTop),
            new(HallRight, HallEaves), new(HallRight, HallFloor),
        };
        for (int i = 0; i < around.Length - 1; i++)
        {
            Vector3 a = around[i], b = around[i + 1], back = new(0f, 0f, HallBack - Past), front = new(0f, 0f, HallFront + Past);
            Wall(shape, a + back, b + back, b + front, a + front);
        }
        foreach (float z in new[] { HallBack, HallFront })
        {
            End(shape, z);
        }
        return shape;
    }

    // Soft light comes up from the pool on the floor, and is lost towards the ceiling.
    private static Color WallLight(Vector3 at)
    {
        float up = Mathf.Clamp01((at.y - HallFloor) / (HallTop - HallFloor));
        float dark = 1f - (1f - up) * (1f - up);
        Color light = Color.Lerp(TennisShape.Lit(Low), TennisShape.Lit(High), dark);
        float corner = Math.Min(Math.Min(at.x - HallLeft, HallRight - at.x), Math.Min(at.z - HallBack, HallFront - at.z));
        // Where two walls meet it is only a hint darker: enough to see where they are, too little to look at.
        return TennisShape.Dim(light, 0.90f + 0.10f * Mathf.Clamp01(corner / 0.7f));
    }

    private static void Wall(TennisShape shape, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        const int Steps = 10;
        int first = shape.Corners.Count;
        for (int i = 0; i <= Steps; i++)
        {
            for (int k = 0; k <= Steps; k++)
            {
                Vector3 at = Vector3.Lerp(Vector3.Lerp(a, b, (float)i / Steps), Vector3.Lerp(d, c, (float)i / Steps), (float)k / Steps);
                shape.Corner(at, WallLight(at));
            }
        }
        Squares(shape, first, Steps, Steps, isTurned: false);
    }

    // One of the two walls along the table. Its outline has the slope, so each row is as wide as the hall is there.
    private static void End(TennisShape shape, float z)
    {
        const int Rows = 14, Columns = 14;
        int first = shape.Corners.Count;
        for (int row = 0; row <= Rows; row++)
        {
            // One row has to lie right where the slope begins.
            float y = row <= Rows / 2
                ? Mathf.Lerp(HallFloor - Past, HallEaves, row / (Rows / 2f))
                : Mathf.Lerp(HallEaves, HallTop + Past, (row - Rows / 2f) / (Rows / 2f));
            float over = Mathf.Clamp01((y - HallEaves) / (HallTop - HallEaves));
            float left = Mathf.Lerp(HallLeft, -HallSlope, over) - Past, right = Mathf.Lerp(HallRight, HallSlope, over) + Past;
            for (int column = 0; column <= Columns; column++)
            {
                var at = new Vector3(Mathf.Lerp(left, right, (float)column / Columns), y, z);
                shape.Corner(at, WallLight(at));
            }
        }
        Squares(shape, first, Rows, Columns, isTurned: z < 0f);
    }

    private static void Squares(TennisShape shape, int first, int rows, int columns, bool isTurned)
    {
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                int a = first + row * (columns + 1) + column, b = a + columns + 1;
                if (isTurned)
                {
                    shape.Square(a, a + 1, b + 1, b);
                }
                else
                {
                    shape.Square(a, b, b + 1, a + 1);
                }
            }
        }
    }

    // ---------- The floor ----------

    // Lines every half metre, 12 mm wide with soft edges: hard thin ones would crawl and flicker in a headset.
    private static void Floor(TennisShape shape)
    {
        List<float> xs = Stops(HallLeft - Past, HallRight + Past, Pool.x), zs = Stops(HallBack - Past, HallFront + Past, Pool.y);
        int first = shape.Corners.Count;
        foreach (float x in xs)
        {
            foreach (float z in zs)
            {
                shape.Corner(new Vector3(x, HallFloor, z), FloorLight(x, z));
            }
        }
        Squares(shape, first, xs.Count - 1, zs.Count - 1, isTurned: true);
    }

    private const float GridStep = 0.5f, GridHalf = 0.006f, GridSoft = 0.020f;

    private static List<float> Stops(float from, float to, float middle)
    {
        var stops = new List<float> { from };
        int first = (int)Math.Ceiling((from - middle) / GridStep), last = (int)Math.Floor((to - middle) / GridStep);
        for (int i = first; i <= last; i++)
        {
            float line = middle + i * GridStep;
            foreach (float beside in new[] { -GridSoft, -GridHalf, GridHalf, GridSoft, GridStep / 4f, GridStep / 2f, 3f * GridStep / 4f })
            {
                float at = line + beside;
                if (at > stops[stops.Count - 1] + 0.001f && at < to - 0.001f)
                {
                    stops.Add(at);
                }
            }
        }
        stops.Add(to);
        return stops;
    }

    private static Color FloorLight(float x, float z)
    {
        // The pool has the table's shape: how far a place is from it, not from its middle.
        float dx = Math.Max(Math.Abs(x - Pool.x) - 1.15f, 0f), dz = Math.Max(Math.Abs(z - Pool.y) - 0.55f, 0f);
        float far = (float)Math.Sqrt(dx * dx + dz * dz);
        float pool = (float)Math.Exp(-(far * far) / (0.95f * 0.95f));
        Color light = Color.Lerp(TennisShape.Lit(Ground), TennisShape.Lit(Bright), pool);
        float wall = Math.Min(Math.Min(x - HallLeft, HallRight - x), Math.Min(z - HallBack, HallFront - z));
        float line = Math.Max(Line(x - Pool.x), Line(z - Pool.y));
        return TennisShape.Dim(light, (0.86f + 0.14f * Mathf.Clamp01(wall / 0.6f)) * (1f + 0.26f * line));
    }

    private static float Line(float from)
    {
        float beside = Math.Abs(from - (float)Math.Round(from / GridStep) * GridStep);
        return beside <= GridHalf + 0.001f ? 1f : 0f; // Only corners ask, and the next ones are at the soft edge.
    }
}
