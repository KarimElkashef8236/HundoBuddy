using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddyTests.Tennis;

/// <summary>One of our own models, to measure its parts.</summary>
internal sealed class Parts
{
    public readonly ModelFile File;

    public Parts(string name) => File = ModelFile.Read(ModelStock.Load(name));

    public ModelFile.Node Of(string name) => File.Nodes.Single(node => node.Name == name);

    public bool Has(params string[] names) => names.All(name => File.Nodes.Count(node => node.Name == name) == 1);

    /// <summary>What hangs on it, and itself.</summary>
    public IEnumerable<int> Under(string root)
    {
        int top = Array.IndexOf(File.Nodes, Of(root));
        for (int i = 0; i < File.Nodes.Length; i++)
        {
            int up = i;
            while (up >= 0 && up != top)
            {
                up = File.Nodes[up].Parent;
            }
            if (up == top)
            {
                yield return i;
            }
        }
    }

    /// <summary>A place on a part, in the axes of a part above it. That one's own place and turn don't count.</summary>
    public Vector3 Out(int node, Vector3 place, int root)
    {
        for (int i = node; i >= 0 && i != root; i = File.Nodes[i].Parent)
        {
            ModelFile.Node one = File.Nodes[i];
            place = one.Place + one.Turn * new Vector3(place.x * one.Size.x, place.y * one.Size.y, place.z * one.Size.z);
        }
        return place;
    }

    /// <summary>All corners of a part and of everything on it.</summary>
    /// <param name="wanted">Only the parts that hang on it with such a name. Null: all.</param>
    public List<Vector3> Corners(string root, Predicate<string> wanted = null)
    {
        int top = Array.IndexOf(File.Nodes, Of(root));
        return Under(root).Where(i => File.Nodes[i].Shape >= 0 && (wanted == null || wanted(File.Nodes[i].Name)))
            .SelectMany(i => File.Shapes[File.Nodes[i].Shape].Places.Select(at => Out(i, at, top))).ToList();
    }

    /// <summary>All triangles of them, three corners each.</summary>
    public List<Vector3> Triangles(string root)
    {
        int top = Array.IndexOf(File.Nodes, Of(root));
        var all = new List<Vector3>();
        foreach (int i in Under(root).Where(i => File.Nodes[i].Shape >= 0))
        {
            ModelFile.Shape shape = File.Shapes[File.Nodes[i].Shape];
            all.AddRange(shape.Parts.SelectMany(part => part).Select(corner => Out(i, shape.Places[corner], top)));
        }
        return all;
    }

    /// <summary>How far a point is from the nearest triangle of a part.</summary>
    public float Gap(string root, Vector3 from) => ToTriangles(Triangles(root), from);

    /// <param name="all">Three corners for each.</param>
    /// <param name="most">Farther away than this doesn't matter: then the answer is this.</param>
    public static float ToTriangles(List<Vector3> all, Vector3 from, float most = float.MaxValue)
    {
        for (int i = 0; i < all.Count; i += 3)
        {
            Vector3 a = all[i], b = all[i + 1], c = all[i + 2];
            // Nearly all of them are farther away along one of the axes already.
            if (IsAside(from.x, a.x, b.x, c.x, most) || IsAside(from.y, a.y, b.y, c.y, most) || IsAside(from.z, a.z, b.z, c.z, most))
            {
                continue;
            }
            most = Math.Min(most, (OnTriangle(from, a, b, c) - from).magnitude);
        }
        return most;
    }

    /// <summary>How near the nearest of these points is to the triangles.</summary>
    public static float ToTriangles(List<Vector3> all, IEnumerable<Vector3> points, float most = float.MaxValue) => points.Aggregate(most, (least, at) => ToTriangles(all, at, least));

    private static bool IsAside(float at, float a, float b, float c, float most) => at < Math.Min(a, Math.Min(b, c)) - most || at > Math.Max(a, Math.Max(b, c)) + most;

    private static Vector3 OnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 across = Vector3.Cross(b - a, c - a);
        if (across.sqrMagnitude > 1e-16f)
        {
            Vector3 flat = p - across * (Vector3.Dot(p - a, across) / across.sqrMagnitude);
            if (Vector3.Dot(Vector3.Cross(b - a, flat - a), across) >= 0f && Vector3.Dot(Vector3.Cross(c - b, flat - b), across) >= 0f
                && Vector3.Dot(Vector3.Cross(a - c, flat - c), across) >= 0f)
            {
                return flat;
            }
        }
        Vector3 on = OnLine(p, a, b), second = OnLine(p, b, c), third = OnLine(p, c, a);
        on = (second - p).sqrMagnitude < (on - p).sqrMagnitude ? second : on;
        return (third - p).sqrMagnitude < (on - p).sqrMagnitude ? third : on;
    }

    private static Vector3 OnLine(Vector3 p, Vector3 a, Vector3 b)
    {
        float share = (b - a).sqrMagnitude > 1e-16f ? Mathf.Clamp01(Vector3.Dot(p - a, b - a) / (b - a).sqrMagnitude) : 0f;
        return a + (b - a) * share;
    }
}
