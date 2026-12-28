using System;
using System.Collections;
using System.Collections.Generic;
using HundoBuddy.Art;
using UnityEngine;
using UWE;

namespace HundoBuddy;

/// <summary>
/// The picture of an item in a hand: only what it looks like, taken from the game's own model of it.
///
/// A real copy would be an item of its own, and Nitrox would tell everyone about it. So nothing is copied but the
/// meshes and their materials. The game loads the model the first time; until then the hand just looks empty.
/// </summary>
internal static class HandPicture
{
    private struct Part
    {
        public Mesh Mesh;
        public Material[] Materials;
        public Vector3 Position, Scale;
        public Quaternion Rotation;
    }

    private sealed class Model
    {
        public readonly List<Part> Parts = new();
        public Vector3 Middle, Size;
    }

    private static readonly Dictionary<TechType, Model> Models = new();

    /// <summary>
    /// Puts a picture in a hand, lying across the palm. Null while the model is still loading, so ask again.
    /// Destroy it when the hand is empty. It goes with the hand when that is destroyed.
    /// </summary>
    /// <param name="wrist">The hand's bone, of your own body or a friend's. Both are the same model.</param>
    /// <param name="palm">From the wrist to the middle of the palm, in the bone's own directions.</param>
    public static GameObject Make(TechType type, Transform wrist, Vector3 palm, bool left)
    {
        if (!wrist || !Ready(type, out Model model))
        {
            return null;
        }
        float bone = wrist.lossyScale.x, longest = Mathf.Max(model.Size.x, model.Size.y, model.Size.z);
        string side = left ? "hand_L" : "hand_R";
        Transform index = wrist.Find(side + "_point_base"), little = wrist.Find(side + "_pinky_base");
        if (bone < 0.001f || longest <= 0f || !index || !little)
        {
            return null;
        }
        Vector3 across = (Quaternion.Inverse(wrist.rotation) * (index.position - little.position)).normalized;
        float size = Length(type, longest) / longest;
        Quaternion turn = Quaternion.FromToRotation(HandReach.LongWay(model.Size), across);
        // On the palm, not inside the hand.
        Vector3 middle = palm + HandReach.PalmFaces(palm, across, left) * (HandReach.Thickness(model.Size) * size * 0.5f);

        int layer = LayerMask.NameToLayer("Viewmodel"); // Where the game draws your tools, and Nitrox your friends'.
        var picture = new GameObject("HundoBuddyCarried") { layer = layer };
        Transform root = picture.transform;
        root.SetParent(wrist, false);
        root.localRotation = turn;
        root.localScale = Vector3.one * (size / bone);
        root.localPosition = (middle - turn * (model.Middle * size)) / bone;
        var drawn = new Renderer[model.Parts.Count];
        for (int i = 0; i < drawn.Length; i++)
        {
            drawn[i] = Draw(model.Parts[i], root, layer);
        }
        PlaceLight.FallOn(picture, drawn);
        return picture;
    }

    /// <summary>
    /// Puts a picture on a plate that turns, standing on its zero. Null while the model is still loading, so ask again. It is
    /// as large as it fits there, see TerminalRules.Fit.
    /// </summary>
    public static GameObject Stand(TechType type, Transform plate)
    {
        if (!Ready(type, out Model model))
        {
            return null;
        }
        float size = TerminalRules.Fit(model.Size, out Vector3 up);
        Quaternion turn = Quaternion.FromToRotation(up, Vector3.up);
        int layer = plate.gameObject.layer;
        var picture = new GameObject("HundoBuddyShown") { layer = layer };
        Transform root = picture.transform;
        root.SetParent(plate, false);
        root.localRotation = turn;
        root.localScale = Vector3.one * size;
        float high = Mathf.Abs(Vector3.Dot(model.Size, up)) * size;
        root.localPosition = new Vector3(0f, high * 0.5f, 0f) - turn * (model.Middle * size);
        var drawn = new Renderer[model.Parts.Count];
        for (int i = 0; i < drawn.Length; i++)
        {
            drawn[i] = Draw(model.Parts[i], root, layer);
        }
        PlaceLight.FallOn(picture, drawn);
        return picture;
    }

    /// <summary>
    /// A picture in nobody's hand, around its own middle, with the flat side down. Null while the model is still loading, so
    /// ask again. It is as large as in a hand.
    /// </summary>
    /// <param name="half">From its middle down to that flat side, in metres.</param>
    public static GameObject Loose(TechType type, out float half)
    {
        half = 0f;
        if (!Ready(type, out Model model))
        {
            return null;
        }
        Vector3 real = model.Size;
        float longest = Mathf.Max(real.x, real.y, real.z), thin = HandReach.Thickness(real);
        if (longest <= 0f)
        {
            return null;
        }
        float size = Length(type, longest) / longest;
        half = thin * size * 0.5f;
        Vector3 flat = real.y <= thin ? Vector3.up : real.x <= thin ? Vector3.right : Vector3.forward;
        Quaternion turn = Quaternion.FromToRotation(flat, Vector3.up);
        var picture = new GameObject("HundoBuddyThrown");
        Transform inside = new GameObject("Model").transform;
        inside.SetParent(picture.transform, false);
        inside.localRotation = turn;
        inside.localScale = Vector3.one * size;
        inside.localPosition = turn * (model.Middle * -size);
        var drawn = new Renderer[model.Parts.Count];
        for (int i = 0; i < drawn.Length; i++)
        {
            drawn[i] = Draw(model.Parts[i], inside, picture.layer);
        }
        PlaceLight.FallOn(picture, drawn);
        return picture;
    }

    /// <summary>
    /// How long a picture is, in metres. Large things are drawn smaller than they are, or they hide the view. A bottle or a
    /// snack is as large as it really is, within what a hand can hold.
    /// </summary>
    internal static float Length(TechType type, float real) => type switch
    {
        TechType.CyclopsDecoy => 0.5f,
        TechType.PowerCell or TechType.PrecursorIonPowerCell => 0.36f,
        _ => Mathf.Clamp(real, 0.1f, 0.36f),
    };

    private static Renderer Draw(Part part, Transform root, int layer)
    {
        var drawn = new GameObject("Part") { layer = layer };
        Transform place = drawn.transform;
        place.SetParent(root, false);
        place.localPosition = part.Position;
        place.localRotation = part.Rotation;
        place.localScale = part.Scale;
        drawn.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
        MeshRenderer renderer = drawn.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = part.Materials;
        return renderer;
    }

    private static bool Ready(TechType type, out Model model)
    {
        if (!Models.TryGetValue(type, out model))
        {
            Models[type] = model = new Model();
            CoroutineHost.StartCoroutine(Load(type, model));
        }
        return model.Parts.Count > 0;
    }

    private static IEnumerator Load(TechType type, Model model)
    {
        CoroutineTask<GameObject> task = CraftData.GetPrefabForTechTypeAsync(type, verbose: false);
        yield return task;
        try
        {
            GameObject prefab = task.GetResult();
            if (prefab)
            {
                Learn(prefab.transform, model);
            }
        }
        catch (Exception e)
        {
            model.Parts.Clear();
            Plugin.LogOnce("hand-picture", $"Couldn't read what a {type} looks like, so your hand looks empty while it carries one: {e}");
        }
    }

    private static void Learn(Transform root, Model model)
    {
        LODGroup group = root.GetComponentInChildren<LODGroup>(true);
        Renderer[] nearest = group && group.lodCount > 0 ? group.GetLODs()[0].renderers : null;
        FPModel tool = root.GetComponentInChildren<FPModel>(true); // One model for your own hand, and one for everywhere else.
        Transform twin = tool && tool.viewModel && tool.propModel ? tool.viewModel.transform : null;
        Vector3 low = Vector3.one * float.MaxValue, high = -low;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            Mesh mesh = MeshOf(renderer, out Vector3 place, out Quaternion turn, out Vector3 scale);
            if (!renderer.enabled || !mesh || !Shown(renderer.transform, root)
                || (nearest != null && Array.IndexOf(nearest, renderer) < 0) || (twin && renderer.transform.IsChildOf(twin)))
            {
                continue;
            }
            var part = new Part
            {
                Mesh = mesh,
                Materials = renderer.sharedMaterials,
                Position = Quaternion.Inverse(root.rotation) * (place - root.position),
                Rotation = Quaternion.Inverse(root.rotation) * turn,
                Scale = scale,
            };
            model.Parts.Add(part);
            Bounds bounds = part.Mesh.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 way = new((corner & 1) * 2 - 1, (corner & 2) - 1, (corner >> 1 & 2) - 1);
                Vector3 at = part.Position + part.Rotation * Vector3.Scale(bounds.center + Vector3.Scale(bounds.extents, way), part.Scale);
                low = Vector3.Min(low, at);
                high = Vector3.Max(high, at);
            }
        }
        model.Middle = (low + high) * 0.5f;
        model.Size = high - low;
    }

    /// <summary>The mesh of a part and how it stands in the world. Null for sparks, trails and the like.</summary>
    private static Mesh MeshOf(Renderer renderer, out Vector3 place, out Quaternion turn, out Vector3 scale)
    {
        Transform part = renderer.transform;
        place = part.position;
        turn = part.rotation;
        scale = part.lossyScale;
        if (renderer is SkinnedMeshRenderer skinned)
        {
            // A fish hangs on its bones, and those say where it is and how large, not the part itself.
            Mesh mesh = skinned.sharedMesh;
            Matrix4x4[] atRest = mesh ? mesh.bindposes : null;
            Transform bone = skinned.bones.Length > 0 ? skinned.bones[0] : null;
            if (bone && atRest?.Length > 0)
            {
                Matrix4x4 whole = bone.localToWorldMatrix * atRest[0];
                place = whole.GetColumn(3);
                turn = whole.rotation;
                scale = whole.lossyScale;
            }
            return mesh;
        }
        return renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
    }

    /// <summary>Whether the model shows this part. The model itself may be switched off, as models are.</summary>
    private static bool Shown(Transform part, Transform root)
    {
        for (; part && part != root; part = part.parent)
        {
            if (!part.gameObject.activeSelf)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>The game may throw its models away between two sessions.</summary>
    public static void Reset() => Models.Clear();
}
