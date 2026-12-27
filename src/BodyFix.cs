using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace HundoBuddy;

/// <summary>
/// Nitrox builds each remote player by cloning the local player's body. Under SubmersedVR that body
/// has been rewired for VR: the hand bones are moved out from under the elbows, and VR scripts are
/// attached. This builds a clean copy for remote players:
///   - the copy is made inside an inactive holder, so none of the copied scripts ever wake up,
///   - the arm bones get their original, pre-VR layout back (see BoneSnapshot),
///   - VR scripts, cameras and audio listeners are removed, since they only belong on the local player,
///   - the PDA is put away, in case yours is open,
///   - it doesn't vanish when you open the game's menu, as your own body does.
/// </summary>
internal static class BodyFix
{
    // Matches PlayerEquipmentConstants.ITEM_ATTACH_POINT_GAME_OBJECT_NAME in Nitrox 1.8.1.
    private const string AttachPath = "export_skeleton/head_rig/neck/chest/clav_R/clav_R_aim/shoulder_R/elbow_R/hand_R/attach1";
    private static readonly HashSet<string> VrAssemblies = new() { "SubmersedVR", "SteamVR", "SteamVR_Actions" };

    /// <summary>
    /// Whether remote avatars have arms the IK can pose, so other players' VR hands can be shown on them.
    /// Null until the first remote body has been built this game.
    /// </summary>
    public static bool? RemoteArmsUsable { get; private set; }

    public static bool CreateBodyPrototype_Prefix(object __instance, ref GameObject __result)
    {
        GameObject holder = null;
        GameObject clone = null;
        try
        {
            GameObject body = LocalBody(__instance);
            Transform parent = MultiplayerMain();

            // Children of an inactive object get no Awake or OnEnable when instantiated.
            holder = new GameObject("HundoBuddyPrototypeHolder");
            holder.SetActive(false);

            clone = CloneWithVisibleHead(body, holder.transform);
            clone.name = "RemotePlayerPrototype";

            Transform view = clone.transform.Find("player_view")
                             ?? throw new InvalidOperationException("the cloned body has no player_view");

            BoneSnapshot.Restore(view);

            // SubmersedVR turns the local arm IK off; the copy inherits that. Turn it back on for avatars whose
            // arms really are back in shape, so Nitrox's vehicle and chair hand placement works and remote VR
            // hands can be shown. With no hand targets the game keeps its weight at 0, so it costs nothing.
            var ik = view.GetComponent<RootMotion.FinalIK.FullBodyBipedIK>();
            bool armsUsable = ArmGeometry.BothIntact(ik, out string problem);
            RemoteArmsUsable = armsUsable;
            if (armsUsable)
            {
                ik.enabled = true;
            }
            else if (Hooks.SubmersedVr)
            {
                Plugin.Log.LogWarning($"Remote avatars' arms couldn't be put back in shape ({problem}), so they keep their normal animation and other players' VR hands won't be shown.");
            }
            ClearHeldItems(EnsureAttachPoint(view));
            StripVrComponents(clone);

            Finish(clone, holder, parent);
            __result = clone;
            return false;
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"Could not build the remote player body; trying a simpler copy. {e}");
            if (clone != null)
            {
                UnityEngine.Object.DestroyImmediate(clone);
            }
            if (holder != null)
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
            RemoteArmsUsable = false;
            return SimpleCopy(__instance, ref __result);
        }
    }

    /// <summary>
    /// Last resort. Nitrox's own version can't work on a body SubmersedVR has rewired: its held-item lookup
    /// fails, the failure is cached, and no other player would ever appear. This makes a plain copy that only
    /// gets what Nitrox needs (the held-item attach point) and loses the VR scripts. Its arms may look wrong.
    /// </summary>
    private static bool SimpleCopy(object localPlayer, ref GameObject result)
    {
        GameObject holder = null;
        try
        {
            GameObject body = LocalBody(localPlayer);
            holder = new GameObject("HundoBuddyPrototypeHolder");
            holder.SetActive(false);

            GameObject clone;
            try
            {
                clone = CloneWithVisibleHead(body, holder.transform);
            }
            catch (Exception)
            {
                clone = UnityEngine.Object.Instantiate(body, holder.transform, false);
            }
            clone.name = "RemotePlayerPrototype";

            Transform view = clone.transform.Find("player_view");
            if (view)
            {
                ClearHeldItems(EnsureAttachPoint(view));
            }
            StripVrComponents(clone);

            Transform parent = null;
            try
            {
                parent = MultiplayerMain();
            }
            catch (Exception)
            {
                // A scene-root prototype works too; it is only ever copied.
            }
            Finish(clone, holder, parent);
            result = clone;
            Plugin.Log.LogWarning("Built a simpler remote player body. Other players will be there, but their arms may look wrong.");
            return false;
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"The simpler remote player body failed too; leaving it to Nitrox. {e}");
            if (holder != null)
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
            return true;
        }
    }

    private static GameObject LocalBody(object localPlayer) =>
        (GameObject)AccessTools.Property(localPlayer.GetType(), "Body").GetValue(localPlayer)
        ?? throw new InvalidOperationException("the local player has no body yet");

    private static Transform MultiplayerMain()
    {
        Type multiplayer = Hooks.FindType("NitroxClient", "NitroxClient.MonoBehaviours.Multiplayer")
                           ?? throw new InvalidOperationException("Nitrox's Multiplayer type wasn't found");
        var main = (Component)AccessTools.Field(multiplayer, "Main").GetValue(null);
        return main ? main.transform : throw new InvalidOperationException("Nitrox's Multiplayer.Main isn't set");
    }

    /// <summary>Nitrox expects the prototype inactive under Multiplayer.Main, as its own version leaves it.</summary>
    private static void Finish(GameObject clone, GameObject holder, Transform parent)
    {
        RemotePda.HideOn(clone);
        // In VR the game's menu hides your own body and all that carries this mark, for its picture of a saved game. On the
        // copy it made every friend vanish as soon as you opened the menu.
        foreach (HideForScreenshots mark in clone.GetComponentsInChildren<HideForScreenshots>(true))
        {
            UnityEngine.Object.DestroyImmediate(mark);
        }
        clone.SetActive(false);
        clone.transform.SetParent(parent, false);
        UnityEngine.Object.Destroy(holder);
    }

    private static GameObject CloneWithVisibleHead(GameObject body, Transform parent)
    {
        // The local player's head only casts shadows. Remote players need a visible one.
        Renderer head = body.GetComponentInParent<Player>().head;
        ShadowCastingMode original = head.shadowCastingMode;
        head.shadowCastingMode = ShadowCastingMode.On;
        try
        {
            return UnityEngine.Object.Instantiate(body, parent, false);
        }
        finally
        {
            head.shadowCastingMode = original;
        }
    }

    /// <summary>Walks the expected path, creating whatever is still missing, so Nitrox's later lookups succeed.</summary>
    private static Transform EnsureAttachPoint(Transform view)
    {
        Transform current = view;
        foreach (string segment in AttachPath.Split('/'))
        {
            Transform next = current.Find(segment);
            if (next == null)
            {
                Plugin.Log.LogWarning($"Remote body is missing '{segment}' under '{current.name}'; creating it. Held items may show in the wrong place.");
                next = new GameObject(segment).transform;
                next.SetParent(current, false);
            }
            current = next;
        }
        return current;
    }

    private static void ClearHeldItems(Transform attachPoint)
    {
        // Collected first: destroying while iterating a Transform skips children.
        var doomed = new List<GameObject>();
        foreach (Transform child in attachPoint)
        {
            if (!child.name.Contains("attach1_"))
            {
                doomed.Add(child.gameObject);
            }
        }
        doomed.ForEach(UnityEngine.Object.DestroyImmediate);
    }

    private static void StripVrComponents(GameObject clone)
    {
        int removed = 0;
        // Reverse order, so components that others depend on are removed after their dependents.
        Component[] components = clone.GetComponentsInChildren<Component>(true);
        for (int i = components.Length - 1; i >= 0; i--)
        {
            Component component = components[i];
            if (component == null)
            {
                continue;
            }

            string assembly = component.GetType().Assembly.GetName().Name;
            if (VrAssemblies.Contains(assembly) || component is Camera || component is AudioListener)
            {
                UnityEngine.Object.DestroyImmediate(component);
                removed++;
            }
        }
        Plugin.Log.LogInfo($"Built the remote player body without {removed} VR or camera component(s).");
    }
}
