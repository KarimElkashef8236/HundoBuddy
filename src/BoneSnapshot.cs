using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Saves the local player's arm bones and body renderers before SubmersedVR changes them, so remote avatars,
/// which Nitrox copies from the local body, can be put back to normal.
///
/// For VR, SubmersedVR moves each hand from under its elbow to under its shoulder, and every frame puts the
/// elbow on the hand and scales it to zero (VRHands.cs). It also hides the local body and vest meshes so you
/// don't see your own torso. A copy of that body has collapsed forearms and an invisible torso. The snapshot
/// is taken in ArmsController.Start, before SubmersedVR's own Start postfix runs.
/// </summary>
internal static class BoneSnapshot
{
    private struct Pose
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Scale;

        public static Pose Of(Transform t) => new() { Position = t.localPosition, Rotation = t.localRotation, Scale = t.localScale };

        public void ApplyTo(Transform t)
        {
            t.localPosition = Position;
            t.localRotation = Rotation;
            t.localScale = Scale;
        }
    }

    private static readonly Pose[] Elbow = new Pose[2];
    private static readonly Pose[] Hand = new Pose[2];
    private static readonly bool[] Captured = new bool[2];
    private static readonly string[] Sides = { "L", "R" };
    private static readonly Dictionary<string, bool> RendererEnabled = new();

    private static Transform Shoulder(Transform view, string side) =>
        view.Find($"export_skeleton/head_rig/neck/chest/clav_{side}/clav_{side}_aim/shoulder_{side}");

    /// <summary>Whether a side's arm bones were saved, so its arm can be solved on remote avatars. 0 = left.</summary>
    public static bool HasSide(int side) => Captured[side];

    /// <summary>Call on the local player's player_view, before SubmersedVR touches it.</summary>
    public static void Capture(Transform view)
    {
        for (int i = 0; i < 2; i++)
        {
            string side = Sides[i];
            Transform elbow = Shoulder(view, side)?.Find($"elbow_{side}");
            Transform hand = elbow ? elbow.Find($"hand_{side}") : null;
            if (elbow && hand && elbow.localScale.sqrMagnitude > 0.01f)
            {
                Elbow[i] = Pose.Of(elbow);
                Hand[i] = Pose.Of(hand);
                Captured[i] = true;
            }
        }

        RendererEnabled.Clear();
        foreach (SkinnedMeshRenderer renderer in view.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            RendererEnabled[PathFrom(view, renderer.transform)] = renderer.enabled;
        }
        Plugin.Verbose($"Saved the local arm bones (left: {Captured[0]}, right: {Captured[1]}) and {RendererEnabled.Count} body meshes.");
    }

    private static string PathFrom(Transform root, Transform t)
    {
        var parts = new List<string>();
        for (Transform cur = t; cur && cur != root; cur = cur.parent)
        {
            parts.Add(cur.name);
        }
        parts.Reverse();
        return string.Join("/", parts);
    }

    /// <summary>Gives a copied body normal arms: hands back under the elbows, original elbow and hand poses.</summary>
    public static void Restore(Transform view)
    {
        for (int i = 0; i < 2; i++)
        {
            string side = Sides[i];
            Transform shoulder = Shoulder(view, side);
            Transform elbow = shoulder ? shoulder.Find($"elbow_{side}") : null;
            if (!elbow)
            {
                continue;
            }
            Transform hand = shoulder.Find($"hand_{side}") ?? elbow.Find($"hand_{side}");
            if (!hand)
            {
                continue;
            }

            if (Captured[i])
            {
                Elbow[i].ApplyTo(elbow);
                if (hand.parent != elbow)
                {
                    hand.SetParent(elbow, false);
                }
                Hand[i].ApplyTo(hand);
            }
            else
            {
                // No snapshot (shouldn't happen): at least undo the zero scale and the re-parenting.
                if (elbow.localScale.sqrMagnitude < 0.01f)
                {
                    elbow.localScale = Vector3.one;
                }
                if (hand.parent != elbow)
                {
                    hand.SetParent(elbow, true);
                }
            }
        }

        // Turn the body and vest meshes back on (or off) exactly as they were before SubmersedVR hid them.
        int restored = 0;
        foreach (SkinnedMeshRenderer renderer in view.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (RendererEnabled.TryGetValue(PathFrom(view, renderer.transform), out bool enabled) && renderer.enabled != enabled)
            {
                renderer.enabled = enabled;
                restored++;
            }
        }
        Plugin.Verbose($"Restored the remote body's arm bones (left {Captured[0]}, right {Captured[1]}) and {restored} hidden mesh(es).");
    }
}
