using System;
using System.Collections;
using UnityEngine;
using UWE;

namespace HundoBuddy;

/// <summary>
/// A flashlight that is only a picture and a light, for places the game can't put the real one: your left hand, a
/// shoulder, and the same on a friend.
///
/// The real one never leaves the bag. A second real one would be an item of its own, and Nitrox would tell everyone
/// about it. So only what is seen is copied from the game's own model: the body and its lamps, without the code that
/// makes it a tool.
/// </summary>
internal sealed class TorchPicture
{
    /// <summary>Where the light comes out, in the flashlight's own directions. It shines straight ahead.</summary>
    public static readonly Vector3 Lens = new(0f, 0.16f, 0.16f);

    private static GameObject _model; // Switched off, so nothing in it ever wakes up.
    private static bool _loading, _failed;

    private readonly GameObject _root, _lamps;
    private readonly Renderer[] _beams; // The haze in front of the lens.

    private TorchPicture(GameObject root, GameObject lamps)
    {
        _root = root;
        _lamps = lamps;
        _beams = lamps.GetComponentsInChildren<Renderer>(true);
    }

    /// <summary>Whether Make works. Without a picture nobody should put the real one away.</summary>
    public static bool IsLoaded => _model;

    /// <summary>Loads the model, so that it is there when somebody needs it.</summary>
    public static void Prepare()
    {
        if (!_model && !_loading && !_failed)
        {
            _loading = true;
            CoroutineHost.StartCoroutine(Load());
        }
    }

    private static IEnumerator Load()
    {
        CoroutineTask<GameObject> task = CraftData.GetPrefabForTechTypeAsync(TechType.Flashlight, verbose: false);
        yield return task;
        _loading = false;
        try
        {
            GameObject prefab = task.GetResult();
            FlashLight torch = prefab ? prefab.GetComponent<FlashLight>() : null;
            Animator body = prefab ? prefab.GetComponentInChildren<Animator>(true) : null;
            if (!torch || !body || body.gameObject == prefab)
            {
                _failed = true;
                Plugin.Log.LogWarning("The flashlight looks different in this version of the game, "
                    + "so it can't sit in your left hand or on your shoulder.");
                yield break;
            }
            var model = new GameObject("HundoBuddyTorchModel") { hideFlags = HideFlags.HideAndDontSave };
            model.SetActive(false);
            Copy(body.gameObject, prefab.transform, model.transform, "Body");
            Copy(torch.toggleLights.lightsParent, prefab.transform, model.transform, "Lamps").SetActive(false);
            _model = model;
        }
        catch (Exception e)
        {
            _failed = true;
            Plugin.LogOnce("torch-picture",
                $"Couldn't copy what a flashlight looks like, so it can't sit in your left hand or on your shoulder: {e}");
        }
    }

    private static GameObject Copy(GameObject part, Transform prefab, Transform model, string name)
    {
        GameObject copy = UnityEngine.Object.Instantiate(part, model, false);
        copy.name = name;
        Quaternion toRoot = Quaternion.Inverse(prefab.rotation);
        copy.transform.localPosition = toRoot * (part.transform.position - prefab.position);
        copy.transform.localRotation = toRoot * part.transform.rotation;
        foreach (MonoBehaviour code in copy.GetComponentsInChildren<MonoBehaviour>(true))
        {
            // These three only say how the light is drawn: its haze, in which order, and its shadows for the chosen quality.
            if (code is not (VFXVolumetricLight or ZsortOffset or LightShadowQuality))
            {
                UnityEngine.Object.DestroyImmediate(code);
            }
        }
        foreach (Collider solid in copy.GetComponentsInChildren<Collider>(true))
        {
            UnityEngine.Object.DestroyImmediate(solid);
        }
        return copy;
    }

    /// <summary>Null while the model is still loading, so ask again.</summary>
    /// <param name="parent">It goes with this, also when that is destroyed.</param>
    public static TorchPicture Make(Transform parent)
    {
        if (!_model)
        {
            Prepare();
            return null;
        }
        GameObject root = UnityEngine.Object.Instantiate(_model, parent, false);
        root.name = "HundoBuddyTorch";
        root.hideFlags = HideFlags.None;
        int layer = LayerMask.NameToLayer("Viewmodel"); // Where the game draws your tools, and Nitrox your friends'.
        Transform body = root.transform.Find("Body");
        Renderer[] drawn = body.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in drawn)
        {
            renderer.gameObject.layer = layer;
            if (renderer is SkinnedMeshRenderer skin)
            {
                skin.updateWhenOffscreen = true; // Or it disappears at the edge of the view.
            }
        }
        root.SetActive(true);
        root.AddComponent<SkyApplier>().renderers = drawn; // The ship's own light falls on it.
        return new TorchPicture(root, root.transform.Find("Lamps").gameObject);
    }

    /// <summary>Whether it is still there. It goes when the hand or the avatar it hangs on is destroyed.</summary>
    public bool IsThere => _root;

    /// <summary>Hangs it on something, at a place in metres and in that thing's own directions.</summary>
    public void Hang(Transform parent, Vector3 place, Quaternion turn)
    {
        Transform root = _root.transform;
        if (root.parent != parent)
        {
            root.SetParent(parent, false);
        }
        float scale = Mathf.Max(0.001f, parent.lossyScale.x);
        root.localScale = Vector3.one / scale;
        root.localPosition = place / scale;
        root.localRotation = turn;
    }

    /// <summary>Puts it so that the lens is at this place in the world, shining this way.</summary>
    public void Aim(Transform parent, Vector3 lens, Quaternion turn)
    {
        Quaternion toParent = Quaternion.Inverse(parent.rotation);
        Hang(parent, toParent * (lens - turn * Lens - parent.position), toParent * turn);
    }

    /// <param name="beam">Whether the haze of the light is seen. Not when it starts right beside your eyes.</param>
    public void Show(bool visible, bool lit, bool beam)
    {
        if (_root.activeSelf != visible)
        {
            _root.SetActive(visible);
        }
        if (_lamps.activeSelf != lit)
        {
            _lamps.SetActive(lit);
        }
        foreach (Renderer haze in _beams)
        {
            if (haze && haze.enabled != beam)
            {
                haze.enabled = beam;
            }
        }
    }

    /// <summary>The session ended, and the game may have stopped a model that was still loading.</summary>
    public static void Reset() => _loading = false;

    public void Remove()
    {
        if (_root)
        {
            UnityEngine.Object.Destroy(_root);
        }
    }
}
