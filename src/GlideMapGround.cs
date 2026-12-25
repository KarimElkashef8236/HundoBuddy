using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace HundoBuddy;

/// <summary>
/// The sea floor on the Seaglide's map in VR.
///
/// The game has all of its ground as small ready-made models, which are there whatever part of the world is loaded. Its
/// own code for them throws every piece away when you put the Seaglide away, looks for new ones only once a second, and
/// never looks further down than 150 metres. So over deep water, and for a while after each draw, the map was empty.
/// This keeps the pieces for a minute, loads the nearest first, and goes down until it finds the ground under you.
///
/// The glowing look draws the front and the back of every hill, one through the other. So each piece is drawn twice:
/// first a copy that shows nothing and only counts as solid, then the glowing one, of which now only the front is left.
/// The copy must end where the glow has faded out, or it would cut holes. So it has only the triangles you can see, and
/// is brought up to date as you swim.
/// </summary>
internal static class GlideMapGround
{
    private sealed class Piece
    {
        public Int3 Chunk;
        public GameObject Shown;
        public MeshFilter Shape;
        public AsyncOperationHandle<Mesh> Loaded;
        public readonly List<Vector3> Corners = new();
        public readonly List<ushort> Triangles = new();
        public Mesh Solid;
        public MeshRenderer SolidShown;
        public Vector3 SolidMiddle, SolidUp; // What the solid copy was made for.
        public float SolidSight, SolidCeiling;
        public bool HasSolid;
    }

    private const float ChunkUnits = GlideMapRules.ChunkSize / GlideMapRules.MetresPerUnit;
    private const int LooksPerStep = 4; // Many pieces have no file: open water. Asking for one takes next to no time.
    private const int AtOnce = 3;

    // Can be changed while the game runs, to try things out.
    private static float _keepFor = 60f;                       // Seconds after the map was last seen.
    private static float _loadMargin = 24f, _dropMargin = 72f; // Metres beyond the rim.
    private static int _mostPieces = 70;
    private static float _stepEvery = 0.1f;                    // Seconds. Every frame until the first round is complete.
    private static float _solidTo = 0.93f;                     // The glow is still clear here, as a part of the radius.
    private static float _renewAfter = 1.5f;                   // Metres you swim until a piece's solid copy is made again.
    private static bool _solid = true;

    private static readonly Dictionary<Int3, Piece> Pieces = new(Int3.equalityComparer);
    private static readonly List<Piece> InOrder = new(); // The same ones, to go through them by number.
    private static readonly HashSet<Int3> NoGround = new(Int3.equalityComparer);
    private static readonly Stack<Piece> Spare = new();
    private static readonly List<KeyValuePair<Int3, AsyncOperationHandle<Mesh>>> Loading = new();
    private static bool[] _seen = new bool[4096];
    private static ushort[] _kept = new ushort[16384];
    private static Transform _sheet;
    private static Material _look, _onlySolid;
    private static float _nextStep, _lastWanted;
    private static int _nextRenewal;

    /// <summary>Whether everything that can be seen now has been there at least once since the map was opened.</summary>
    public static bool Complete { get; private set; }

    /// <param name="sheet">What the pieces hang on.</param>
    /// <param name="onlySolid">Draws nothing but hides what is behind it. Null when there is no such thing.</param>
    public static void Begin(Transform sheet, Material look, Material onlySolid)
    {
        PutAway();
        _sheet = sheet;
        _look = look;
        _onlySolid = onlySolid;
    }

    /// <summary>One small step at a time: a piece asked for, taken in or dropped.</summary>
    /// <param name="wanted">Whether the map is on. When it isn't, nothing is loaded, and after a while everything goes.</param>
    /// <param name="you">Where you are, in metres from where the ground's own measure starts.</param>
    /// <param name="middle">The middle of the map, in the same measure.</param>
    public static void Tick(bool wanted, Vector3 you, Vector3 middle, float sight)
    {
        float now = Time.unscaledTime;
        if (!_sheet)
        {
            PutAway(); // The world it was in is gone.
            return;
        }
        if (wanted)
        {
            _lastWanted = now;
        }
        else
        {
            Complete = false;
        }
        if (now < _nextStep && (Complete || !wanted))
        {
            return;
        }
        _nextStep = now + _stepEvery;
        if (TakeIn())
        {
            return;
        }
        if (!wanted)
        {
            if (now - _lastWanted > _keepFor && InOrder.Count > 0)
            {
                Drop(InOrder.Count - 1);
            }
            return;
        }
        ShowNear(middle, sight);
        DropFar(you, middle, sight);
        bool all = !Load(you, middle, sight);
        Complete |= all && Loading.Count == 0;
    }

    // ---------- Loading ----------

    /// <returns>True while there is something left to load.</returns>
    private static bool Load(Vector3 you, Vector3 middle, float sight)
    {
        for (int look = 0; look < LooksPerStep; look++)
        {
            if (!FindNext(you, middle, sight, out Int3 chunk))
            {
                return false;
            }
            if (Loading.Count >= AtOnce || Pieces.Count >= _mostPieces)
            {
                return Pieces.Count < _mostPieces;
            }
            string file = $"WorldMeshes/Mini2/Chunk-{chunk.x}-{chunk.y}-{chunk.z}.asset";
            if (AddressablesUtility.Exists<Mesh>(file))
            {
                Loading.Add(new KeyValuePair<Int3, AsyncOperationHandle<Mesh>>(chunk, AddressablesUtility.LoadAsync<Mesh>(file)));
                return true;
            }
            NoGround.Add(chunk);
        }
        return true;
    }

    private static bool IsMissing(Int3 chunk)
    {
        if (Pieces.ContainsKey(chunk) || NoGround.Contains(chunk))
        {
            return false;
        }
        for (int i = 0; i < Loading.Count; i++)
        {
            if (Loading[i].Key == chunk)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>The piece that is needed most: the ground under you first, because the map's middle depends on it.</summary>
    private static bool FindNext(Vector3 you, Vector3 middle, float sight, out Int3 next)
    {
        if (IsUnderYou(you, out next))
        {
            return true;
        }
        float least = float.PositiveInfinity, along = sight + _loadMargin, upDown = sight * GlideMapRules.UpDown + _loadMargin;
        int lastX = GlideMapRules.ChunkAt(middle.x + along), lastY = GlideMapRules.ChunkAt(middle.y + upDown),
            lastZ = GlideMapRules.ChunkAt(middle.z + along);
        for (int x = GlideMapRules.ChunkAt(middle.x - along); x <= lastX; x++)
        {
            for (int y = GlideMapRules.ChunkAt(middle.y - upDown); y <= lastY; y++)
            {
                for (int z = GlideMapRules.ChunkAt(middle.z - along); z <= lastZ; z++)
                {
                    var chunk = new Int3(x, y, z);
                    float far = GlideMapRules.Gap(middle.x, x) + GlideMapRules.Gap(middle.y, y) + GlideMapRules.Gap(middle.z, z);
                    if (far < least && GlideMapRules.InSight(middle, chunk, sight, _loadMargin) && IsMissing(chunk))
                    {
                        least = far;
                        next = chunk;
                    }
                }
            }
        }
        return !float.IsPositiveInfinity(least);
    }

    /// <summary>Goes down from where you are, piece by piece, until there is ground.</summary>
    /// <returns>True with the next piece to load. False when the ground was found, is on its way, or isn't there.</returns>
    private static bool IsUnderYou(Vector3 you, out Int3 next)
    {
        int x = GlideMapRules.ChunkAt(you.x), z = GlideMapRules.ChunkAt(you.z);
        for (int y = GlideMapRules.ChunkAt(you.y); y >= 0; y--)
        {
            next = new Int3(x, y, z);
            if (Pieces.TryGetValue(next, out Piece piece))
            {
                float ground = float.NegativeInfinity;
                bool roof = false;
                Under(piece, you, ref ground, ref roof);
                if (!float.IsNegativeInfinity(ground))
                {
                    break;
                }
            }
            else if (!NoGround.Contains(next))
            {
                return IsMissing(next);
            }
        }
        next = Int3.zero;
        return false;
    }

    /// <summary>Takes in one piece that has arrived.</summary>
    private static bool TakeIn()
    {
        for (int i = 0; i < Loading.Count; i++)
        {
            Int3 chunk = Loading[i].Key;
            AsyncOperationHandle<Mesh> load = Loading[i].Value;
            if (load.IsValid() && !load.IsDone)
            {
                continue;
            }
            Loading.RemoveAt(i);
            if (!load.IsValid())
            {
                return true; // The game has thrown everything away, as it does on the way to the main menu.
            }
            if (load.Status != AsyncOperationStatus.Succeeded || !load.Result)
            {
                NoGround.Add(chunk); // Or it would be tried for ever.
                AddressablesUtility.QueueRelease(ref load);
                return true;
            }
            Piece piece = Spare.Count > 0 ? Spare.Pop() : NewPiece();
            piece.Chunk = chunk;
            piece.Loaded = load;
            Pieces[chunk] = piece; // First, so that it is given back even if the rest fails.
            InOrder.Add(piece);
            Fill(piece, load.Result);
            return true;
        }
        return false;
    }

    private static void Fill(Piece piece, Mesh mesh)
    {
        piece.HasSolid = false;
        piece.SolidShown.enabled = false;
        piece.Shape.sharedMesh = mesh;
        piece.Shown.transform.localPosition = piece.Chunk.ToVector3() * ChunkUnits;
        piece.Shown.SetActive(false); // Until it is in sight.
        piece.Corners.Clear();
        piece.Triangles.Clear();
        if (!mesh.isReadable)
        {
            return;
        }
        mesh.GetVertices(piece.Corners);
        mesh.GetTriangles(piece.Triangles, 0);
        piece.Solid.Clear();
        piece.Solid.SetVertices(piece.Corners);
    }

    private static Piece NewPiece()
    {
        var shown = new GameObject("Piece");
        shown.SetActive(false);
        shown.transform.SetParent(_sheet, false);
        var piece = new Piece { Shown = shown, Shape = shown.AddComponent<MeshFilter>() };
        Plain(shown.AddComponent<MeshRenderer>(), _look);
        var solid = new GameObject("Solid");
        solid.transform.SetParent(shown.transform, false);
        piece.Solid = new Mesh { name = "HundoBuddyGround" };
        piece.Solid.MarkDynamic();
        solid.AddComponent<MeshFilter>().sharedMesh = piece.Solid;
        piece.SolidShown = solid.AddComponent<MeshRenderer>();
        Plain(piece.SolidShown, _onlySolid);
        piece.SolidShown.enabled = false;
        return piece;
    }

    internal static void Plain(MeshRenderer renderer, Material material)
    {
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    // ---------- Showing and dropping ----------

    /// <summary>What lies wholly past the rim isn't drawn, because every piece is drawn for both eyes.</summary>
    private static void ShowNear(Vector3 middle, float sight)
    {
        for (int i = 0; i < InOrder.Count; i++)
        {
            Piece piece = InOrder[i];
            bool near = GlideMapRules.InSight(middle, piece.Chunk, sight, 4f);
            if (piece.Shown.activeSelf != near)
            {
                piece.Shown.SetActive(near);
            }
        }
    }

    /// <summary>Drops one piece that is well out of sight. Those between you and the ground under you stay.</summary>
    private static void DropFar(Vector3 you, Vector3 middle, float sight)
    {
        int x = GlideMapRules.ChunkAt(you.x), y = GlideMapRules.ChunkAt(you.y), z = GlideMapRules.ChunkAt(you.z);
        for (int i = 0; i < InOrder.Count; i++)
        {
            Int3 chunk = InOrder[i].Chunk;
            if (!GlideMapRules.InSight(middle, chunk, sight, _dropMargin) && !(chunk.x == x && chunk.z == z && chunk.y <= y))
            {
                Drop(i);
                return;
            }
        }
    }

    private static void Drop(int index)
    {
        Piece piece = InOrder[index];
        InOrder.RemoveAt(index);
        Pieces.Remove(piece.Chunk);
        piece.Shown.SetActive(false);
        piece.Shape.sharedMesh = null;
        AddressablesUtility.QueueRelease(ref piece.Loaded);
        Spare.Push(piece);
    }

    /// <summary>Takes all ground away and gives its files back.</summary>
    public static void PutAway()
    {
        foreach (Piece piece in InOrder)
        {
            AddressablesUtility.QueueRelease(ref piece.Loaded);
            Spare.Push(piece);
        }
        foreach (Piece piece in Spare)
        {
            if (piece.Solid) Object.Destroy(piece.Solid); // The rest goes with the sheet.
            if (piece.Shown) Object.Destroy(piece.Shown);
        }
        for (int i = 0; i < Loading.Count; i++)
        {
            // Giving it back before it has arrived is allowed: it then goes as soon as it does.
            AsyncOperationHandle<Mesh> load = Loading[i].Value;
            AddressablesUtility.QueueRelease(ref load);
        }
        Loading.Clear();
        InOrder.Clear();
        Pieces.Clear();
        Spare.Clear();
        Complete = false;
    }

    public static void Reset()
    {
        PutAway();
        NoGround.Clear();
        _sheet = null;
    }

    // ---------- Solid ----------

    /// <summary>Brings the solid copy of the next piece that needs it up to date. A few hundredths of a millisecond each.</summary>
    /// <param name="up">Straight up in the world, as seen on the tilted disc.</param>
    /// <param name="ceiling">Metres above the middle. In a cave, the rock over you mustn't hide the ground.</param>
    public static void Renew(Vector3 middle, Vector3 up, float sight, float ceiling)
    {
        bool on = _solid && _onlySolid;
        float clear = sight * _solidTo;
        for (int tries = 0; tries < InOrder.Count; tries++)
        {
            _nextRenewal = (_nextRenewal + 1) % InOrder.Count;
            Piece piece = InOrder[_nextRenewal];
            if (!piece.Shown.activeSelf || piece.Triangles.Count == 0)
            {
                continue;
            }
            if (!on)
            {
                piece.SolidShown.enabled = piece.HasSolid = false;
                continue;
            }
            if (piece.HasSolid && (piece.SolidMiddle - middle).sqrMagnitude < _renewAfter * _renewAfter
                && Vector3.Dot(piece.SolidUp, up) > 0.9995f && Mathf.Abs(piece.SolidSight - clear) < 1f && Mathf.Abs(piece.SolidCeiling - ceiling) < 2f)
            {
                continue;
            }
            MakeSolid(piece, middle, up, clear, ceiling);
            return;
        }
    }

    private static void MakeSolid(Piece piece, Vector3 middle, Vector3 up, float clear, float ceiling)
    {
        if (_seen.Length < piece.Corners.Count)
        {
            _seen = new bool[piece.Corners.Count * 2];
        }
        if (_kept.Length < piece.Triangles.Count)
        {
            _kept = new ushort[piece.Triangles.Count * 2];
        }
        Vector3 offset = piece.Chunk.ToVector3() * GlideMapRules.ChunkSize - middle;
        int kept = GlideMapRules.KeepVisible(piece.Corners, piece.Triangles, offset, up, clear, ceiling, _seen, _kept);
        if (kept > 0)
        {
            piece.Solid.SetTriangles(_kept, 0, kept, 0, false);
            piece.Solid.bounds = new Bounds(Vector3.one * (ChunkUnits * 0.5f), Vector3.one * ChunkUnits);
        }
        piece.SolidShown.enabled = kept > 0;
        piece.SolidMiddle = middle;
        piece.SolidUp = up;
        piece.SolidSight = clear;
        piece.SolidCeiling = ceiling;
        piece.HasSolid = true;
    }

    // ---------- How deep it is ----------

    /// <summary>The height of the ground straight under a point, as far as its pieces are loaded.</summary>
    /// <param name="at">In metres from where the ground's own measure starts, as is the answer.</param>
    /// <param name="roof">Whether there is ground over it as well.</param>
    public static bool Under(Vector3 at, out float ground, out bool roof)
    {
        ground = float.NegativeInfinity;
        roof = false;
        int x = GlideMapRules.ChunkAt(at.x), z = GlideMapRules.ChunkAt(at.z), from = GlideMapRules.ChunkAt(at.y);
        for (int y = from + 1; y >= 0; y--)
        {
            if (!Pieces.TryGetValue(new Int3(x, y, z), out Piece piece))
            {
                continue;
            }
            Under(piece, at, ref ground, ref roof);
            if (!float.IsNegativeInfinity(ground))
            {
                return true;
            }
        }
        return false;
    }

    private static void Under(Piece piece, Vector3 at, ref float ground, ref bool roof)
    {
        Vector3 start = piece.Chunk.ToVector3() * GlideMapRules.ChunkSize;
        float found = float.NegativeInfinity;
        GlideMapRules.Under(piece.Corners, piece.Triangles, (at - start) / GlideMapRules.MetresPerUnit, ref found, ref roof);
        if (!float.IsNegativeInfinity(found))
        {
            ground = Mathf.Max(ground, found * GlideMapRules.MetresPerUnit + start.y);
        }
    }
}
