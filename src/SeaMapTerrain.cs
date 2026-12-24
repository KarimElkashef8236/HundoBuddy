using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.ResourceManagement.AsyncOperations;
using UWE;

namespace HundoBuddy;

/// <summary>
/// The sea floor and the cliffs around the ship, as a glowing model on the sonar map.
///
/// The game has all of its ground as small ready-made models, for the hologram on the Seaglide. They come from its own
/// files, so they are there whatever part of the world is loaded. The Seaglide's own code for them isn't used: it loads as
/// much as it can at a time and draws everything around itself, while the middle of this map is the ship, not the map.
///
/// The work is spread out: ten times a second at most one thing happens, which is to ask for a piece, to show one, or to
/// drop one. New pieces arrive outside of what is visible, so you don't see them come. Nothing is loaded or drawn
/// unless you are aboard and near the map. When you walk away, the pieces are kept for a minute, then dropped one by one.
///
/// If the ground can't be shown, the rest of the map works without it.
/// </summary>
internal static class SeaMapTerrain
{
    private sealed class Piece
    {
        public GameObject Shown;
        public MeshFilter Shape;
        public AsyncOperationHandle<Mesh> Loaded;
    }

    private const float ShowWithin = 6f, HideBeyond = 7f; // Metres from your eyes to the map.
    private const float KeepFor = 60f;                    // Seconds.
    private const int LooksPerStep = 4;                   // Many pieces have no file: open water. Asking for one takes next to no time.
    private const string ShaderName = "FX/WBOIT-HoloMap";

    // How it looks and how it loads. Not constants, so they can be changed while the game runs to try things out: they are
    // read again at every step. The scale is in SeaMap.
    private static bool _drawn = true;
    private static float _fadeRadius = 0.65f;     // Metres on the map until it has faded out. Clear of the pilot's hands.
    private static float _fadeSharpness = 8f;     // The fading takes one metre divided by this.
    private static float _fadeCentreBelow = 0.1f; // Metres below the ship, because there is more to see down there.
    private static float _heightOffset = 0f;      // Metres to lift the ground by. Anything but 0 is no longer true to the blips.
    private static float _growSpeed = 0.4f;       // Metres per second by which it spreads from the middle when it comes on.
    private static Color _color = new(0.2f, 0.52f, 0.78f, 0.78f); // The last number is how solid it is.
    private static float _colorStrength = 2.2f;    // The Seaglide has 4, too bright beside the pilot at night.
    private static float _wireframeIntensity = 0.5f, _wireframeDensity = 0.5f, _wireframeWidth = 1.08f; // Lines of equal depth.
    private static float _scanIntensity = 0.1f;   // The ring that runs outwards.
    private static float _noiseIntensity = 0.1f;
    private static float _loadMargin = 24f, _dropMargin = 56f; // Metres of sea beyond what is visible.
    private static int _mostPieces = 40;
    private static float _stepEvery = 0.1f;

    private static readonly int WireframeIntensity = Shader.PropertyToID("_WireframeIntensity");
    private static readonly int WireframeDensity = Shader.PropertyToID("_WireframeDensity");
    private static readonly int WireframeWidth = Shader.PropertyToID("_WireframeWidth");
    private static readonly int ScanIntensity = Shader.PropertyToID("_ScanIntensity");
    private static readonly int NoiseIntensity = Shader.PropertyToID("_NoiseIntensity");

    private static readonly Dictionary<Int3, Piece> Pieces = new(Int3.equalityComparer);
    private static readonly HashSet<Int3> NoGround = new(Int3.equalityComparer); // Open water, or nothing but rock.
    private static readonly Stack<Piece> Spare = new();
    private static readonly Queue<AsyncOperationHandle<Mesh>> Dropped = new();

    private static GameObject _root;
    private static Transform _sheet; // All pieces hang on it. Only this one moves.
    private static Material _look;   // Our own copy. The Seaglide keeps its own.
    private static Material _seaglides;
    private static bool _fetching, _noLook;
    private static bool _loading;
    private static Int3 _loadingChunk;
    private static AsyncOperationHandle<Mesh> _load;
    private static float _nextStep, _awaySince, _reach;

    // ---------- Every frame ----------

    public static void Tick()
    {
        float now = Time.unscaledTime;
        bool wanted = _drawn && !_noLook && SeaMap.Enabled && SeaMap.Display && Land();
        if (!wanted || !IsOn(SeaMap.Display))
        {
            PutAway();
        }
        if (wanted && SeaMap.EyesAway <= (IsShown ? HideBeyond : ShowWithin))
        {
            _awaySince = now;
            if (HasLook())
            {
                Show();
            }
        }
        else if (IsShown)
        {
            _root.SetActive(false);
        }
        if (now < _nextStep)
        {
            return;
        }
        _nextStep = now + _stepEvery;
        Step(now);
    }

    private static bool IsShown => _root && _root.activeSelf;

    /// <summary>Whether what there is hangs on this map, and not on that of a ship you were in before.</summary>
    private static bool IsOn(CyclopsSonarDisplay map) => _root && _root.transform.parent == map.transform;

    /// <summary>What the ground's own measure starts from, or null while there is no world.</summary>
    private static Transform Land() =>
        LargeWorldStreamer.main && LargeWorldStreamer.main.land ? LargeWorldStreamer.main.land.transform : null;

    private static void Show()
    {
        if (!_root)
        {
            _root = new GameObject("HundoBuddySeaMap");
            _root.SetActive(false);
            _root.transform.SetParent(SeaMap.Display.transform, false);
            _sheet = new GameObject("Ground").transform;
            _sheet.SetParent(_root.transform, false);
        }
        if (!_root.activeSelf)
        {
            _reach = 0f;
            _root.SetActive(true);
        }
        if (Pieces.Count > 0)
        {
            _reach = Mathf.MoveTowards(_reach, _fadeRadius, Time.unscaledDeltaTime * _growSpeed);
        }
    }

    /// <summary>After the ship has moved: the ground stays level and in its place in the sea, whatever the ship does.</summary>
    public static void Late()
    {
        Transform land = Land();
        if (!IsShown || !SeaMap.Display || !land || !_look)
        {
            return;
        }
        float scale = SeaMap.Scale;
        Vector3 middle = SeaMap.Display.transform.position;
        _root.transform.SetPositionAndRotation(middle + Vector3.up * _heightOffset, land.rotation);
        _sheet.localScale = Vector3.one * (scale * SeaMapRules.MetresPerUnit);
        _sheet.localPosition = land.InverseTransformPoint(SeaMap.Ship.transform.position) * -scale;
        _look.SetVector(ShaderPropertyID._MapCenterWorldPos, middle + Vector3.down * _fadeCentreBelow);
        _look.SetFloat(ShaderPropertyID._FadeRadius, _reach);
    }

    // ---------- One step at a time ----------

    private static void Step(float now)
    {
        if (_loading && (!_load.IsValid() || _load.IsDone))
        {
            Arrived();
            return;
        }
        if (Dropped.Count > 0)
        {
            AsyncOperationHandle<Mesh> dropped = Dropped.Dequeue();
            AddressablesUtility.QueueRelease(ref dropped);
            return;
        }
        if (!_root)
        {
            return;
        }
        if (!IsShown)
        {
            if (now - _awaySince > KeepFor)
            {
                DropOne(null);
            }
            return;
        }
        ApplyLook();
        Vector3 middle = Middle();
        if (!DropOne(middle) && !_loading && Pieces.Count < _mostPieces)
        {
            LoadNearest(middle);
        }
    }

    /// <summary>The middle of what is visible, in the ground's own measure.</summary>
    private static Vector3 Middle() =>
        Land().InverseTransformPoint(SeaMap.Ship.transform.position)
        + Vector3.down * (_fadeCentreBelow / Mathf.Max(SeaMap.Scale, 0.0001f));

    /// <summary>How far you can see on the map, in metres of sea.</summary>
    private static float Sight => _fadeRadius / Mathf.Max(SeaMap.Scale, 0.0001f);

    private static void LoadNearest(Vector3 middle)
    {
        for (int look = 0; look < LooksPerStep; look++)
        {
            if (!FindNearest(middle, out Int3 chunk))
            {
                return;
            }
            string file = $"WorldMeshes/Mini2/Chunk-{chunk.x}-{chunk.y}-{chunk.z}.asset";
            if (AddressablesUtility.Exists<Mesh>(file))
            {
                _load = AddressablesUtility.LoadAsync<Mesh>(file);
                _loadingChunk = chunk;
                _loading = true;
                return;
            }
            NoGround.Add(chunk);
        }
    }

    /// <summary>The nearest piece that is needed and isn't there yet.</summary>
    private static bool FindNearest(Vector3 middle, out Int3 nearest)
    {
        nearest = Int3.zero;
        float least = float.PositiveInfinity, along = Sight + _loadMargin, upDown = Sight * 0.5f + _loadMargin;
        for (int x = SeaMapRules.ChunkAt(middle.x - along); x <= SeaMapRules.ChunkAt(middle.x + along); x++)
        {
            for (int y = SeaMapRules.ChunkAt(middle.y - upDown); y <= SeaMapRules.ChunkAt(middle.y + upDown); y++)
            {
                for (int z = SeaMapRules.ChunkAt(middle.z - along); z <= SeaMapRules.ChunkAt(middle.z + along); z++)
                {
                    var chunk = new Int3(x, y, z);
                    if (Pieces.ContainsKey(chunk) || NoGround.Contains(chunk)
                        || !SeaMapRules.InSight(middle, chunk, Sight, _loadMargin))
                    {
                        continue;
                    }
                    SeaMapRules.Gap(middle, chunk, out float far, out float deep);
                    if (far + deep < least)
                    {
                        least = far + deep;
                        nearest = chunk;
                    }
                }
            }
        }
        return !float.IsPositiveInfinity(least);
    }

    private static void Arrived()
    {
        _loading = false;
        AsyncOperationHandle<Mesh> load = _load;
        _load = default;
        if (!load.IsValid())
        {
            return; // The game has thrown everything away, as it does on the way to the main menu.
        }
        bool good = load.Status == AsyncOperationStatus.Succeeded && load.Result;
        if (!good)
        {
            NoGround.Add(_loadingChunk); // Or it would be tried for ever.
        }
        if (!good || !_root || !_look || Pieces.ContainsKey(_loadingChunk))
        {
            AddressablesUtility.QueueRelease(ref load);
            return;
        }
        Piece piece = Spare.Count > 0 ? Spare.Pop() : NewPiece();
        piece.Loaded = load;
        piece.Shape.sharedMesh = load.Result;
        piece.Shown.transform.localPosition = _loadingChunk.ToVector3() * (SeaMapRules.ChunkSize / SeaMapRules.MetresPerUnit);
        piece.Shown.SetActive(true);
        Pieces[_loadingChunk] = piece;
    }

    private static Piece NewPiece()
    {
        var shown = new GameObject("Piece");
        shown.SetActive(false);
        shown.transform.SetParent(_sheet, false);
        var piece = new Piece { Shown = shown, Shape = shown.AddComponent<MeshFilter>() };
        MeshRenderer renderer = shown.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = _look;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return piece;
    }

    /// <param name="middle">Only a piece well away from here goes. Null: any piece.</param>
    private static bool DropOne(Vector3? middle)
    {
        foreach (KeyValuePair<Int3, Piece> known in Pieces)
        {
            if (middle != null && SeaMapRules.InSight(middle.Value, known.Key, Sight, _dropMargin))
            {
                continue;
            }
            Piece piece = known.Value;
            Pieces.Remove(known.Key); // Leaves the loop right after.
            piece.Shown.SetActive(false);
            piece.Shape.sharedMesh = null;
            AddressablesUtility.QueueRelease(ref piece.Loaded);
            Spare.Push(piece);
            return true;
        }
        return false;
    }

    /// <summary>Takes the ground off the map at once. Its files are given back one by one, in the steps that follow.</summary>
    private static void PutAway()
    {
        if (_root is null)
        {
            return;
        }
        foreach (Piece piece in Pieces.Values)
        {
            Dropped.Enqueue(piece.Loaded);
        }
        Pieces.Clear();
        Spare.Clear(); // They go with the root.
        if (_root)
        {
            UnityEngine.Object.Destroy(_root);
        }
        _root = null;
        _sheet = null;
    }

    public static void Reset()
    {
        PutAway();
        while (Dropped.Count > 0)
        {
            AsyncOperationHandle<Mesh> dropped = Dropped.Dequeue();
            AddressablesUtility.QueueRelease(ref dropped);
        }
        if (_loading)
        {
            // Giving it back before it has arrived is allowed: it then goes as soon as it does.
            AddressablesUtility.QueueRelease(ref _load);
            _loading = false;
        }
        if (_look)
        {
            UnityEngine.Object.Destroy(_look);
        }
        _look = _seaglides = null;
        _noLook = false;
        _fetching = false; // On the way to the main menu the game ends the fetching without a word.
        NoGround.Clear();
    }

    // ---------- The look ----------

    private static void ApplyLook()
    {
        if (!_look)
        {
            return;
        }
        _look.SetColor(ShaderPropertyID._Color, _color);
        _look.SetColor(ShaderPropertyID._ColorStrength, new Color(_colorStrength, _colorStrength, _colorStrength, 1f));
        _look.SetFloat(ShaderPropertyID._FadeSharpness, _fadeSharpness);
        _look.SetFloat(WireframeIntensity, _wireframeIntensity);
        _look.SetFloat(WireframeDensity, _wireframeDensity);
        _look.SetFloat(WireframeWidth, _wireframeWidth);
        _look.SetFloat(ScanIntensity, _scanIntensity);
        _look.SetFloat(NoiseIntensity, _noiseIntensity);
    }

    /// <summary>Whether the glowing look is there. Fetches it from the Seaglide the first time it is needed.</summary>
    private static bool HasLook()
    {
        if (_look)
        {
            return true;
        }
        if (_seaglides)
        {
            _look = new Material(_seaglides) { hideFlags = HideFlags.HideAndDontSave }; // Or the game clears it away.
            ApplyLook();
            return true;
        }
        if (!_fetching)
        {
            _fetching = true;
            CoroutineHost.StartCoroutine(Fetch());
        }
        return false;
    }

    private static IEnumerator Fetch()
    {
        CoroutineTask<GameObject> seaglide = CraftData.GetPrefabForTechTypeAsync(TechType.Seaglide, false);
        yield return seaglide;
        _fetching = false;
        try
        {
            GameObject prefab = seaglide.GetResult();
            VehicleInterface_MapController map = prefab ? prefab.GetComponentInChildren<VehicleInterface_MapController>(true) : null;
            MiniWorld world = map && map.interfacePrefab ? map.interfacePrefab.GetComponentInChildren<MiniWorld>(true) : null;
            Material look = world ? world.hologramMaterial : null;
            if (look && look.shader && look.shader.name == ShaderName)
            {
                _seaglides = look;
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("sea-map-look", $"Reading the Seaglide's map failed: {e}");
        }
        if (!_seaglides)
        {
            _noLook = true;
            Plugin.LogOnce("sea-map-no-look", "The Seaglide's glowing map wasn't found the way HundoBuddy expects, "
                + "so the sea map has no ground. The rest of it works.");
        }
    }
}
