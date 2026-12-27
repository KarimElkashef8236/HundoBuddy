using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HundoBuddy.Art;

/// <summary>One model in the world: its parts, hanging together as they did in Blender. It has nothing to bump into.</summary>
internal sealed class ModelThing
{
    private readonly Transform[] _nodes;
    private readonly string[] _names;

    /// <param name="part">Only this part and what hangs on it. Null: everything.</param>
    public ModelThing(ModelFile file, Mesh[] meshes, Material[] looks, Transform parent, string part = null)
    {
        _nodes = new Transform[file.Nodes.Length];
        _names = new string[file.Nodes.Length];
        Root = new GameObject("HundoBuddyModel").transform;
        Root.SetParent(parent, false);
        var drawn = new List<Renderer>();
        bool[] isWanted = NodesOf(file, part);
        for (int i = 0; i < _nodes.Length; i++)
        {
            if (!isWanted[i])
            {
                continue;
            }
            ModelFile.Node node = file.Nodes[i];
            Transform made = new GameObject(node.Name).transform;
            _nodes[i] = made;
            _names[i] = node.Name;
            made.SetParent(node.Parent >= 0 && _nodes[node.Parent] ? _nodes[node.Parent] : Root, false);
            made.localPosition = node.Place;
            made.localRotation = node.Turn;
            made.localScale = node.Size;
            if (node.Shape < 0)
            {
                continue;
            }
            made.gameObject.AddComponent<MeshFilter>().sharedMesh = meshes[node.Shape];
            var renderer = made.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = Array.ConvertAll(node.Looks, look => looks[look]);
            drawn.Add(renderer);
        }
        Renderers = drawn.ToArray();
    }

    // The wanted part and all that hangs on it.
    private static bool[] NodesOf(ModelFile file, string part)
    {
        var isWanted = new bool[file.Nodes.Length];
        for (int i = 0; i < isWanted.Length; i++)
        {
            ModelFile.Node node = file.Nodes[i]; // Parents come first, so everything on the wanted part finds its own.
            isWanted[i] = part == null || node.Name == part || node.Parent >= 0 && isWanted[node.Parent];
        }
        return isWanted;
    }

    /// <summary>The looks that a part needs, as numbers of the file.</summary>
    /// <param name="part">As for the constructor.</param>
    internal static int[] LooksOf(ModelFile file, string part)
    {
        bool[] isWanted = NodesOf(file, part);
        var looks = new HashSet<int>();
        for (int i = 0; i < isWanted.Length; i++)
        {
            if (isWanted[i] && file.Nodes[i].Shape >= 0)
            {
                looks.UnionWith(file.Nodes[i].Looks);
            }
        }
        var found = new int[looks.Count];
        looks.CopyTo(found);
        return found;
    }

    public Transform Root { get; }

    public Renderer[] Renderers { get; }

    /// <summary>A part by its name in Blender. Null when there is none, or when it was left out.</summary>
    public Transform Find(string name)
    {
        int at = Array.IndexOf(_names, name);
        return at >= 0 ? _nodes[at] : null;
    }

    /// <summary>Lets the light of the place it stands in fall on it.</summary>
    public ModelThing LitByPlace()
    {
        PlaceLight.FallOn(Root.gameObject, Renderers);
        return this;
    }

    public void Remove()
    {
        if (Root)
        {
            Object.Destroy(Root.gameObject);
        }
    }
}
