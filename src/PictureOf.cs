using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Makes a copy of what a thing looks like, with its bones and movements, and of nothing else.
///
/// Copying the whole thing would also copy what it does, and give the game a second creature. So this goes through the
/// thing part by part and rebuilds only the parts that draw.
/// </summary>
internal static class PictureOf
{
    /// <summary>The copy stands where the thing's own parts stand, with the thing itself at the middle of the world.</summary>
    public static GameObject Make(Transform thing, int layer, out List<Renderer> drawn, out List<Animator> moves)
    {
        drawn = new List<Renderer>();
        moves = new List<Animator>();
        var copies = new Dictionary<Transform, Transform>();
        HashSet<Renderer> tooCoarse = CoarseOnes(thing);
        Transform root = Rebuild(thing, null, copies, layer);
        root.localPosition = Vector3.zero;
        root.localRotation = Quaternion.identity;
        root.localScale = Vector3.one;
        foreach (KeyValuePair<Transform, Transform> pair in copies)
        {
            Transform from = pair.Key;
            GameObject to = pair.Value.gameObject;
            if (from.TryGetComponent(out MeshRenderer still) && still.enabled && !tooCoarse.Contains(still)
                && from.TryGetComponent(out MeshFilter mesh) && mesh.sharedMesh)
            {
                to.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                drawn.Add(Copy(still, to.AddComponent<MeshRenderer>()));
            }
            else if (from.TryGetComponent(out SkinnedMeshRenderer soft) && soft.enabled && !tooCoarse.Contains(soft) && soft.sharedMesh)
            {
                var skin = to.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = soft.sharedMesh;
                skin.bones = Array.ConvertAll(soft.bones, bone => bone && copies.TryGetValue(bone, out Transform its) ? its : null);
                skin.rootBone = soft.rootBone && copies.TryGetValue(soft.rootBone, out Transform middle) ? middle : to.transform;
                skin.localBounds = soft.localBounds;
                drawn.Add(Copy(soft, skin));
            }
            if (from.TryGetComponent(out Animator animator) && animator.runtimeAnimatorController)
            {
                var move = to.AddComponent<Animator>();
                move.applyRootMotion = false;
                move.fireEvents = false; // They call scripts that aren't here.
                move.avatar = animator.avatar;
                move.runtimeAnimatorController = animator.runtimeAnimatorController;
                move.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                moves.Add(move);
            }
        }
        return root.gameObject;
    }

    /// <summary>How much room it takes, seen from the middle of the world, where Make puts it.</summary>
    public static Bounds Size(List<Renderer> drawn)
    {
        Bounds all = drawn.Count > 0 ? drawn[0].bounds : default;
        foreach (Renderer renderer in drawn)
        {
            all.Encapsulate(renderer.bounds);
        }
        return all;
    }

    /// <summary>Whether its movements know this number. Setting one they don't know writes a warning every time.</summary>
    public static bool Has(Animator moves, int number)
    {
        foreach (AnimatorControllerParameter parameter in moves.parameters)
        {
            if (parameter.nameHash == number && parameter.type == AnimatorControllerParameterType.Float)
            {
                return true;
            }
        }
        return false;
    }

    private static Renderer Copy(Renderer from, Renderer to)
    {
        to.sharedMaterials = from.sharedMaterials;
        to.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return to;
    }

    private static Transform Rebuild(Transform from, Transform parent, Dictionary<Transform, Transform> copies, int layer)
    {
        var made = new GameObject(from.name) { layer = layer };
        Transform to = made.transform;
        to.SetParent(parent, false);
        to.localPosition = from.localPosition;
        to.localRotation = from.localRotation;
        to.localScale = from.localScale;
        copies[from] = to;
        for (int i = 0; i < from.childCount; i++)
        {
            if (from.GetChild(i).gameObject.activeSelf)
            {
                Rebuild(from.GetChild(i), to, copies, layer);
            }
        }
        return to;
    }

    /// <summary>What is only drawn from further away. All of it at once would lie on top of each other.</summary>
    private static HashSet<Renderer> CoarseOnes(Transform thing)
    {
        var coarse = new HashSet<Renderer>();
        foreach (LODGroup group in thing.GetComponentsInChildren<LODGroup>(true))
        {
            LOD[] steps = group.GetLODs();
            for (int i = 1; i < steps.Length; i++)
            {
                coarse.UnionWith(steps[i].renderers);
            }
            if (steps.Length > 0)
            {
                coarse.ExceptWith(steps[0].renderers);
            }
        }
        coarse.Remove(null);
        return coarse;
    }
}
