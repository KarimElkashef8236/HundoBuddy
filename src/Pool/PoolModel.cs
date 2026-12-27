using System;
using System.Collections.Generic;
using HundoBuddy.Art;
using UnityEngine;
using UnityEngine.Rendering;

namespace HundoBuddy.Pool;

/// <summary>
/// Several parts of a model as one shape. A table has 25 parts with up to five looks each, and each of them would be drawn
/// on its own. Nothing on it ever moves, so all that has the same look becomes one piece: 9 instead of 50. Pure, so the
/// work is done on another thread.
/// </summary>
internal sealed class PoolModel
{
    public Vector3[] Places, Normals;
    public Vector4[] Tangents;
    public Vector2[] Uvs, LightUvs;

    /// <summary>One list of triangles for each look, and the looks as numbers of the file.</summary>
    public int[][] Parts;
    public int[] Looks;

    /// <summary>Takes a part and what hangs on it, if the filter wants it, as it stands in the axes of that part.</summary>
    /// <param name="wants">Null: everything.</param>
    /// <returns>Null when nothing of it has a shape.</returns>
    public static PoolModel Of(ModelFile file, string part, Predicate<string> wants = null)
    {
        int root = Array.FindIndex(file.Nodes, node => node.Name == part);
        if (root < 0)
        {
            return null;
        }
        var ways = new Matrix4x4[file.Nodes.Length];
        var isPart = new bool[file.Nodes.Length];
        List<Vector3> places = new(), normals = new();
        List<Vector4> tangents = new();
        List<Vector2> uvs = new(), lights = new();
        var lists = new SortedDictionary<int, List<int>>();
        for (int i = 0; i < file.Nodes.Length; i++)
        {
            ModelFile.Node node = file.Nodes[i];
            isPart[i] = i == root || node.Parent >= 0 && isPart[node.Parent];
            if (!isPart[i])
            {
                continue;
            }
            ways[i] = i == root ? Matrix4x4.identity : ways[node.Parent] * Way(node.Place, node.Turn, node.Size);
            if (node.Shape < 0 || wants != null && !wants(node.Name))
            {
                continue;
            }
            Add(file.Shapes[node.Shape], ways[i], places, normals, tangents, uvs, lights, node.Looks, lists);
        }
        if (places.Count == 0)
        {
            return null;
        }
        var made = new PoolModel
        {
            Places = places.ToArray(), Normals = normals.ToArray(), Tangents = tangents.ToArray(), Uvs = uvs.ToArray(), LightUvs = lights.ToArray(),
            Parts = new int[lists.Count][], Looks = new int[lists.Count],
        };
        int next = 0;
        foreach (KeyValuePair<int, List<int>> list in lists)
        {
            made.Looks[next] = list.Key;
            made.Parts[next++] = list.Value.ToArray();
        }
        return made;
    }

    private static void Add(ModelFile.Shape shape, in Matrix4x4 way, List<Vector3> places, List<Vector3> normals, List<Vector4> tangents,
        List<Vector2> uvs, List<Vector2> lights, int[] looks, SortedDictionary<int, List<int>> lists)
    {
        int first = places.Count;
        for (int i = 0; i < shape.Places.Length; i++)
        {
            places.Add(way.MultiplyPoint3x4(shape.Places[i]));
            normals.Add(way.MultiplyVector(shape.Normals[i]).normalized);
            Vector3 along = way.MultiplyVector(shape.Tangents[i]).normalized;
            tangents.Add(new Vector4(along.x, along.y, along.z, shape.Tangents[i].w));
            uvs.Add(shape.Uvs[i]);
            lights.Add(shape.LightUvs != null ? shape.LightUvs[i] : Vector2.zero);
        }
        for (int part = 0; part < shape.Parts.Length && part < looks.Length; part++)
        {
            if (!lists.TryGetValue(looks[part], out List<int> list))
            {
                lists.Add(looks[part], list = new List<int>());
            }
            foreach (int corner in shape.Parts[part])
            {
                list.Add(first + corner);
            }
        }
    }

    /// <summary>The same as Matrix4x4.TRS, which only exists inside the game.</summary>
    internal static Matrix4x4 Way(Vector3 at, Quaternion q, Vector3 size)
    {
        Matrix4x4 way = Matrix4x4.identity;
        way.SetColumn(0, new Vector4(1f - 2f * (q.y * q.y + q.z * q.z), 2f * (q.x * q.y + q.z * q.w), 2f * (q.x * q.z - q.y * q.w), 0f) * size.x);
        way.SetColumn(1, new Vector4(2f * (q.x * q.y - q.z * q.w), 1f - 2f * (q.x * q.x + q.z * q.z), 2f * (q.y * q.z + q.x * q.w), 0f) * size.y);
        way.SetColumn(2, new Vector4(2f * (q.x * q.z + q.y * q.w), 2f * (q.y * q.z - q.x * q.w), 1f - 2f * (q.x * q.x + q.y * q.y), 0f) * size.z);
        way.SetColumn(3, new Vector4(at.x, at.y, at.z, 1f));
        return way;
    }

    public Mesh ToMesh(string name)
    {
        var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
        if (Places.Length > 65535)
        {
            mesh.indexFormat = IndexFormat.UInt32;
        }
        mesh.vertices = Places;
        mesh.normals = Normals;
        mesh.tangents = Tangents;
        mesh.uv = Uvs;
        mesh.uv2 = LightUvs;
        mesh.subMeshCount = Parts.Length;
        for (int i = 0; i < Parts.Length; i++)
        {
            mesh.SetTriangles(Parts[i], i, false);
        }
        mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        return mesh;
    }
}
