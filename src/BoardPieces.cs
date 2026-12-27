using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The real board or frame on a table, and its pieces: crosses and rings from their trays, or discs that fall through the
/// frame and roll home when the slide opens. BoardView shows the same game with flat pictures until this one is ready.
///
/// All pieces are one mesh. A piece that moves only rewrites its own corners, and while nothing moves nothing is done. Where
/// each of them is, PieceSet says.
/// </summary>
internal sealed class BoardPieces
{
    private const string Model = "boardgames";
    private const int Calm = 0, Won = 1, Lost = 2, LookCount = 3;

    /// <summary>The shapes that are put together here, read on another thread.</summary>
    private sealed class Shapes
    {
        public ModelFile.Shape Cells;          // All holes of the frame as one.
        public ModelFile.Shape[] Marks, Discs; // For each side.
    }

    // Not constants, so they can be tried out while the game runs.
    private static float _wonGlow = 4.5f, _wonBeats = 2.5f, _lostGlow = 0.35f, _lostColour = 0.34f, _slideWay = 0.024f;
    private static float _together = 0.03f; // A disc returning home follows the one before. Clicks nearer than this are one.

    private static readonly int GlowStrength = Shader.PropertyToID("_GlowStrength"), GlowStrengthNight = Shader.PropertyToID("_GlowStrengthNight");
    private static Task<Shapes> _reading;
    private static Mesh _cells;
    private static Material _won, _lost;
    private static bool _isBroken; // Told once. It won't get better, and every board would try again in every frame.

    private readonly Transform _root, _slide;
    private readonly Vector3 _slideHome;
    private readonly ModelFile.Shape[] _shapes; // For each side.
    private readonly int[] _corners;            // The first corner of each piece in the mesh.
    private readonly Mesh _mesh;
    private readonly Vector3[] _places, _normals;
    private readonly List<int>[] _triangles = { new(), new(), new() };
    private ulong _line;
    private float _nextClick;
    private bool _looksDue, _isSliding;

    /// <summary>Which piece lies where, and which one is in your hand.</summary>
    public readonly PieceSet Set;

    /// <summary>Has everything read ahead of time. Asking again costs nothing.</summary>
    public static void Want()
    {
        ModelStock.Want(Model);
        _reading ??= Task.Run(Read);
    }

    /// <summary>Null as long as it isn't ready, or when there is nothing to put up.</summary>
    /// <param name="root">The middle of the board on the table.</param>
    public static BoardPieces Make(BoardGame game, Transform root)
    {
        if (_isBroken || BoardPoses.PerSide(game) == 0)
        {
            return null;
        }
        Want();
        if (!_reading.IsCompleted || !ModelStock.IsReady(Model))
        {
            return null;
        }
        int others = root.childCount;
        try
        {
            return new BoardPieces(game, root, _reading.Result);
        }
        catch (Exception e)
        {
            _isBroken = true;
            for (int i = root.childCount - 1; i >= others; i--)
            {
                UnityEngine.Object.Destroy(root.GetChild(i).gameObject); // Half a board.
            }
            Plugin.Log.LogWarning($"The pieces for the tables can't be shown, so the games are drawn flat. {e.GetBaseException()}");
            return null;
        }
    }

    private BoardPieces(BoardGame game, Transform root, Shapes shapes)
    {
        Set = new PieceSet(game);
        ModelThing thing = ModelStock.Make(Model, root, game == BoardGame.Four ? "Rack" : "Squares");
        _root = thing.Root;
        _slide = thing.Find("Slide");
        _slideHome = _slide ? _slide.localPosition : Vector3.zero;
        Material plain = thing.Renderers[0].sharedMaterial;
        var drawn = new List<Renderer>(thing.Renderers);
        if (game == BoardGame.Four)
        {
            _cells = _cells ? _cells : ToMesh(shapes.Cells);
            drawn.Add(Draw("Cells", _cells, plain));
        }
        if (!_won)
        {
            _won = Like(plain, _wonGlow, 1f);
            _lost = Like(plain, _lostGlow, _lostColour);
        }
        _shapes = game == BoardGame.Four ? shapes.Discs : shapes.Marks;
        _corners = new int[Set.Count];
        int corners = 0;
        for (int i = 0; i < _corners.Length; i++)
        {
            _corners[i] = corners;
            corners += ShapeOf(i).Places.Length;
        }
        _places = new Vector3[corners];
        _normals = new Vector3[corners];
        var tangents = new Vector4[corners]; // They stay as they are: nothing on the pieces has a relief.
        var uvs = new Vector2[corners];
        for (int i = 0; i < _corners.Length; i++)
        {
            ShapeOf(i).Tangents.CopyTo(tangents, _corners[i]);
            ShapeOf(i).Uvs.CopyTo(uvs, _corners[i]);
        }
        WriteMoved();
        _mesh = new Mesh { name = "HundoBuddy pieces" };
        _mesh.MarkDynamic();
        _mesh.vertices = _places;
        _mesh.normals = _normals;
        _mesh.tangents = tangents;
        _mesh.uv = uvs;
        _mesh.subMeshCount = LookCount;
        SetLooks();
        _mesh.bounds = new Bounds(Vector3.up * 0.2f, Vector3.one * 2.4f); // Also what a hand carries about.
        drawn.Add(Draw("Pieces", _mesh, plain, _won, _lost));
        PlaceLight.FallOn(_root.gameObject, drawn.ToArray());
    }

    /// <summary>The mesh isn't thrown away with the table by itself.</summary>
    public void Remove()
    {
        if (_mesh)
        {
            UnityEngine.Object.Destroy(_mesh);
        }
    }

    private ModelFile.Shape ShapeOf(int piece) => _shapes[Set.SideOf(piece)];

    private Renderer Draw(string name, Mesh mesh, params Material[] looks)
    {
        var made = new GameObject(name);
        made.transform.SetParent(_root, false);
        made.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = made.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = looks;
        return renderer;
    }

    private static Material Like(Material plain, float glow, float colour)
    {
        var made = new Material(plain) { hideFlags = HideFlags.HideAndDontSave, color = new Color(colour, colour, colour) };
        Shine(made, glow);
        return made;
    }

    private static void Shine(Material look, float glow)
    {
        look.SetFloat(GlowStrength, glow);
        look.SetFloat(GlowStrengthNight, glow);
    }

    // ---------- What is seen ----------

    /// <summary>Moves the pieces to where a newer version of the game has them.</summary>
    /// <param name="line">The places of a finished line, or 0.</param>
    /// <param name="animate">False when somebody only now sees the board: then everything is in its place at once.</param>
    public void Show(BoardState state, ulong line, bool animate, float now)
    {
        if (Set.Show(state, animate, now))
        {
            BoardFeel.SlideOpens(_root);
        }
        _isSliding = _slide;
        _line = line;
        _looksDue = true;
        if (!animate)
        {
            Tick(now);
        }
    }

    /// <summary>Call it every frame.</summary>
    public void Tick(float now)
    {
        int landed = Set.Tick(now);
        if (landed != PieceSet.None && now >= _nextClick)
        {
            _nextClick = now + _together;
            BoardFeel.Lands(_root, _root.TransformPoint(Set.PoseOf(landed).Place), Set.PlaceOf(landed) != PieceSet.None);
        }
        if (_isSliding)
        {
            float open = Set.SlideOpen(now);
            _isSliding = open > 0f || Set.IsMoving;
            _slide.localPosition = _slideHome + Vector3.forward * (_slideWay * open);
        }
        if (WriteMoved())
        {
            _mesh.vertices = _places;
            _mesh.normals = _normals;
        }
        if (_looksDue && Set.IsTimeFor(_line))
        {
            SetLooks();
        }
        if (_line != 0)
        {
            Shine(_won, _wonGlow + _wonBeats * Mathf.Sin(now * 6f));
        }
    }

    private bool WriteMoved()
    {
        bool any = false;
        for (int i = 0; i < _corners.Length; i++)
        {
            if (Set.HasChanged(i))
            {
                any = true;
                PieceShapes.Write(ShapeOf(i).Places, ShapeOf(i).Normals, Set.PoseOf(i), _places, _normals, _corners[i]);
            }
        }
        return any;
    }

    /// <summary>The finished line shines, and the other pieces on the board step back.</summary>
    private void SetLooks()
    {
        _looksDue = false;
        foreach (List<int> triangles in _triangles)
        {
            triangles.Clear();
        }
        for (int i = 0; i < _corners.Length; i++)
        {
            int place = Set.PlaceOf(i), look = _line == 0 || place == PieceSet.None ? Calm : Stones.Has(_line, place) ? Won : Lost;
            foreach (int corner in ShapeOf(i).Parts[0])
            {
                _triangles[look].Add(_corners[i] + corner);
            }
        }
        for (int look = 0; look < LookCount; look++)
        {
            _mesh.SetTriangles(_triangles[look], look, false);
        }
    }

    // ---------- Shapes ----------

    private static Shapes Read()
    {
        ModelFile file = ModelFile.Read(ModelStock.Load(Model));
        ModelFile.Shape Of(string name) => file.Shapes[Array.Find(file.Nodes, node => node.Name == name).Shape];
        return new Shapes { Cells = PieceShapes.Frame(Of("Cell")), Marks = new[] { Of("Cross"), Of("Ring") }, Discs = new[] { Of("Disc1"), Of("Disc2") } };
    }

    private static Mesh ToMesh(ModelFile.Shape shape)
    {
        var mesh = new Mesh
        {
            name = "HundoBuddy " + shape.Name, hideFlags = HideFlags.HideAndDontSave, vertices = shape.Places, normals = shape.Normals,
            tangents = shape.Tangents, uv = shape.Uvs, triangles = shape.Parts[0], // This works out the bounds, too.
        };
        mesh.UploadMeshData(true);
        return mesh;
    }
}

/// <summary>Puts shapes together, corner by corner. Pure sums.</summary>
internal static class PieceShapes
{
    /// <summary>The corners of a shape, moved and turned. By hand, because for a frame full of discs every multiplication counts.</summary>
    public static void Write(Vector3[] places, Vector3[] normals, PiecePose pose, Vector3[] toPlaces, Vector3[] toNormals, int at)
    {
        Quaternion q = pose.Turn;
        Vector3 p = pose.Place;
        float x2 = q.x * 2f, y2 = q.y * 2f, z2 = q.z * 2f;
        float xx = q.x * x2, yy = q.y * y2, zz = q.z * z2, xy = q.x * y2, xz = q.x * z2, yz = q.y * z2, wx = q.w * x2, wy = q.w * y2, wz = q.w * z2;
        float a = 1f - yy - zz, b = xy - wz, c = xz + wy, d = xy + wz, e = 1f - xx - zz, f = yz - wx, g = xz - wy, h = yz + wx, k = 1f - xx - yy;
        for (int i = 0; i < places.Length; i++, at++)
        {
            Vector3 v = places[i], n = normals[i];
            toPlaces[at] = new Vector3(a * v.x + b * v.y + c * v.z + p.x, d * v.x + e * v.y + f * v.z + p.y, g * v.x + h * v.y + k * v.z + p.z);
            toNormals[at] = new Vector3(a * n.x + b * n.y + c * n.z, d * n.x + e * n.y + f * n.z, g * n.x + h * n.y + k * n.z);
        }
    }

    /// <summary>One hole of the frame, 42 times.</summary>
    public static ModelFile.Shape Frame(ModelFile.Shape one)
    {
        const int count = FourInARow.Columns * FourInARow.Rows;
        int corners = one.Places.Length, triangles = one.Parts[0].Length;
        var all = new ModelFile.Shape
        {
            Name = "cells", Places = new Vector3[count * corners], Normals = new Vector3[count * corners], Tangents = new Vector4[count * corners],
            Uvs = new Vector2[count * corners], Parts = new[] { new int[count * triangles] },
        };
        for (int i = 0; i < count; i++)
        {
            int place = FourInARow.Place(i / FourInARow.Rows, i % FourInARow.Rows);
            Write(one.Places, one.Normals, BoardPoses.OnBoard(BoardGame.Four, place), all.Places, all.Normals, i * corners);
            one.Tangents.CopyTo(all.Tangents, i * corners);
            one.Uvs.CopyTo(all.Uvs, i * corners);
            for (int k = 0; k < triangles; k++)
            {
                all.Parts[0][i * triangles + k] = i * corners + one.Parts[0][k];
            }
        }
        return all;
    }
}
