using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HundoBuddy.Tennis;

/// <summary>
/// A mesh while it is made. Everything at the table is worked out here in code, so there are no files to load.
///
/// Nothing of the engine is asked before ToMesh, so a test can make every shape and draw it. The ship's own light goes
/// down to a thirtieth in an alarm, so nothing here is lit by it: light and shade are painted into the corners instead.
/// Colours are given the way one sees them. The game draws in linear light and takes the colours of corners as they are,
/// so they are changed into that here.
/// </summary>
internal sealed class TennisShape
{
    public readonly List<Vector3> Corners = new();
    public readonly List<Color> Colors = new();
    public readonly List<Vector2> Spots = new(); // On a texture. Only filled when there is one.
    public readonly List<int> Order = new();

    /// <summary>Where the painted light comes from, and how bright a side is that is turned away from it.</summary>
    public Vector3 Light = Vector3.up;

    public float Dark = 0.35f;

    /// <summary>One channel of a colour as one sees it, as an amount of light.</summary>
    internal static float Linear(float seen) =>
        seen <= 0.04045f ? seen / 12.92f : (float)Math.Pow((seen + 0.055) / 1.055, 2.4);

    /// <summary>The colour as light, dimmed. How see-through it is stays the same.</summary>
    internal static Color Lit(Color seen, float light = 1f) =>
        new(Linear(seen.r) * light, Linear(seen.g) * light, Linear(seen.b) * light, seen.a);

    /// <summary>A colour that is light already, dimmed.</summary>
    internal static Color Dim(Color light, float share) => new(light.r * share, light.g * share, light.b * share, light.a);

    /// <summary>How much of the painted light falls on a side.</summary>
    /// <param name="way">Out of the side, length 1.</param>
    public float Shade(Vector3 way)
    {
        float share = 0.5f + 0.5f * Vector3.Dot(way, Light);
        return Mathf.Lerp(Dark, 1f, share * share * (3f - 2f * share));
    }

    /// <summary>One corner in a colour that is light already.</summary>
    public int Corner(Vector3 at, Color light)
    {
        Corners.Add(at);
        Colors.Add(light);
        return Corners.Count - 1;
    }

    /// <summary>A triangle that is seen from where its corners go round like a clock.</summary>
    public void Triangle(int a, int b, int c)
    {
        Order.Add(a);
        Order.Add(b);
        Order.Add(c);
    }

    public void Square(int a, int b, int c, int d)
    {
        Triangle(a, b, c);
        Triangle(a, c, d);
    }

    /// <summary>A flat side with corners of its own, shaded by the way it faces.</summary>
    public void Side(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color seen)
    {
        Color light = Lit(seen, Shade(Vector3.Cross(b - a, c - a).normalized));
        Square(Corner(a, light), Corner(b, light), Corner(c, light), Corner(d, light));
    }

    public void Box(Vector3 middle, Vector3 size, Color seen)
    {
        Vector3 h = size * 0.5f;
        Vector3 At(float x, float y, float z) => middle + new Vector3(x * h.x, y * h.y, z * h.z);
        Side(At(-1, 1, -1), At(-1, 1, 1), At(1, 1, 1), At(1, 1, -1), seen);
        Side(At(-1, -1, 1), At(-1, -1, -1), At(1, -1, -1), At(1, -1, 1), seen);
        Side(At(-1, -1, -1), At(-1, 1, -1), At(1, 1, -1), At(1, -1, -1), seen);
        Side(At(1, -1, 1), At(1, 1, 1), At(-1, 1, 1), At(-1, -1, 1), seen);
        Side(At(-1, -1, 1), At(-1, 1, 1), At(-1, 1, -1), At(-1, -1, -1), seen);
        Side(At(1, -1, -1), At(1, 1, -1), At(1, 1, 1), At(1, -1, 1), seen);
    }

    /// <summary>A ball, or an egg along the three axes.</summary>
    /// <param name="paint">The light at a way out of the middle, or null for one shaded colour.</param>
    public void Ball(Vector3 middle, Vector3 radii, int rows, int columns, Color seen, Func<Vector3, Color> paint = null)
    {
        int first = Corners.Count;
        for (int row = 0; row <= rows; row++)
        {
            double up = Math.PI * row / rows;
            for (int column = 0; column <= columns; column++)
            {
                double around = 2.0 * Math.PI * column / columns;
                var way = new Vector3((float)(Math.Sin(up) * Math.Cos(around)), (float)Math.Cos(up),
                    (float)(Math.Sin(up) * Math.Sin(around)));
                Vector3 faces = new Vector3(way.x / radii.x, way.y / radii.y, way.z / radii.z).normalized;
                Corner(middle + Vector3.Scale(way, radii), paint != null ? paint(way) : Lit(seen, Shade(faces)));
            }
        }
        int wide = columns + 1;
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                int a = first + row * wide + column;
                if (row > 0)
                {
                    Triangle(a, a + 1, a + wide);
                }
                if (row < rows - 1)
                {
                    Triangle(a + 1, a + wide + 1, a + wide);
                }
            }
        }
    }

    /// <summary>A rod with round ends, thicker at one of them if one likes.</summary>
    public void Rod(Vector3 from, Vector3 to, float fromRadius, float toRadius, int sides, Color seen)
    {
        Vector3 along = (to - from).normalized;
        Vector3 across = Vector3.Cross(along, Math.Abs(along.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 third = Vector3.Cross(along, across);
        const int Cap = 4;
        int first = Corners.Count, rings = 0;
        for (int end = 0; end < 2; end++)
        {
            for (int step = 0; step <= Cap; step++)
            {
                double lean = Math.PI / 2.0 * (end == 0 ? step - Cap : step) / Cap;
                float radius = end == 0 ? fromRadius : toRadius;
                Vector3 middle = (end == 0 ? from : to) + along * (radius * (float)Math.Sin(lean));
                for (int i = 0; i <= sides; i++)
                {
                    double around = 2.0 * Math.PI * i / sides;
                    Vector3 way = across * (float)Math.Cos(around) + third * (float)Math.Sin(around);
                    Corner(middle + way * (radius * (float)Math.Cos(lean)),
                        Lit(seen, Shade(way * (float)Math.Cos(lean) + along * (float)Math.Sin(lean))));
                }
                rings++;
            }
        }
        for (int ring = 0; ring < rings - 1; ring++)
        {
            for (int i = 0; i < sides; i++)
            {
                int a = first + ring * (sides + 1) + i, b = a + sides + 1;
                Square(a, a + 1, b + 1, b);
            }
        }
    }

    /// <summary>Something round, as if made on a lathe.</summary>
    /// <param name="shares">Where along the axis each ring is: 0 at from, 1 at to.</param>
    public void Turned(Vector3 from, Vector3 to, int sides, float[] shares, float[] radii, Color[] seen)
    {
        Vector3 along = (to - from).normalized;
        Vector3 across = Vector3.Cross(along, Math.Abs(along.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 third = Vector3.Cross(along, across);
        int first = Corners.Count;
        for (int ring = 0; ring < shares.Length; ring++)
        {
            for (int i = 0; i <= sides; i++)
            {
                double around = 2.0 * Math.PI * i / sides;
                Vector3 way = across * (float)Math.Cos(around) + third * (float)Math.Sin(around);
                Corner(from + (to - from) * shares[ring] + way * radii[ring], Lit(seen[ring], Shade(way)));
            }
        }
        for (int ring = 0; ring < shares.Length - 1; ring++)
        {
            for (int i = 0; i < sides; i++)
            {
                int a = first + ring * (sides + 1) + i, b = a + sides + 1;
                Square(a, a + 1, b + 1, b);
            }
        }
    }

    /// <summary>A flat disc that faces up, from one colour in its middle to the next ones further out.</summary>
    public void Disc(Vector3 middle, int sides, float[] radii, Color[] light)
    {
        int first = Corners.Count;
        Corner(middle, light[0]);
        for (int ring = 0; ring < radii.Length; ring++)
        {
            for (int i = 0; i < sides; i++)
            {
                double around = 2.0 * Math.PI * i / sides;
                Corner(middle + new Vector3((float)Math.Cos(around), 0f, (float)Math.Sin(around)) * radii[ring], light[ring + 1]);
            }
        }
        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            Triangle(first, first + 1 + next, first + 1 + i);
            for (int ring = 0; ring < radii.Length - 1; ring++)
            {
                int inner = first + 1 + ring * sides, outer = inner + sides;
                Square(inner + i, inner + next, outer + next, outer + i);
            }
        }
    }

    /// <summary>Adds another shape to this one, so that both are drawn at once.</summary>
    /// <param name="isMirrored">Left and right changed, for the other hand.</param>
    public void Add(TennisShape other, bool isMirrored = false)
    {
        int first = Corners.Count;
        for (int i = 0; i < other.Corners.Count; i++)
        {
            Vector3 at = other.Corners[i];
            Corner(isMirrored ? new Vector3(-at.x, at.y, at.z) : at, other.Colors[i]);
        }
        for (int i = 0; i < other.Order.Count; i += 3)
        {
            // A mirror also turns the way round in which the corners go, and with that the side that is seen.
            int b = other.Order[i + 1], c = other.Order[i + 2];
            Triangle(first + other.Order[i], first + (isMirrored ? c : b), first + (isMirrored ? b : c));
        }
    }

    public Mesh ToMesh(string name)
    {
        var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
        if (Corners.Count > 65535)
        {
            mesh.indexFormat = IndexFormat.UInt32;
        }
        mesh.SetVertices(Corners);
        mesh.SetColors(Colors); // As floats, or the dark ones would show steps.
        if (Spots.Count > 0)
        {
            mesh.SetUVs(0, Spots);
        }
        mesh.SetTriangles(Order, 0);
        return mesh;
    }
}
