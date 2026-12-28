using System;
using System.Collections.Generic;
using System.Diagnostics;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// Everything that is drawn at the pool table: the table, the balls, both cues, the rest, and the lines on the cloth.
/// Called once for each picture, from the same numbers that decide the game. Nothing here is asked back.
///
/// Drawn in this order: tables 2960, balls, cues and hands 2966, the room 2972, and then what is flat on the cloth: it
/// needs the cloth behind it, and on the floor also the floor. What hangs in the air comes last, at 3003.
/// </summary>
internal static partial class PoolLook
{
    private const int AirOrder = 3003;

    // After the hub, which draws at 100: by then everything of this picture has been told.
    private const int AfterAll = 200;

    // Seconds between two tries to get a model, while none has been finished since.
    private const float AskEvery = 0.4f;

    // Seconds of one picture after which the next model has to wait for the next picture. A model that was seen before is
    // there at once, so then all of them come in the first one. One that is new may take a few milliseconds by itself.
    private const double AsksFor = 0.002;

    private static readonly HookGuard Guard = new("drawing the pool table");

    /// <summary>What stays, and what belongs to one table and goes with it.</summary>
    private static readonly TennisMade Made = new(), OfTable = new();

    /// <summary>What is the same at every visit, and takes a while to make: the picture of the marks and the painted balls.
    /// It is never dropped.</summary>
    private static readonly TennisMade Kept = new();
    private static Texture2D _paper;

    private static readonly List<PoolThing> Things = new();
    private static readonly PoolMarks Marks = new();
    private static Transform _root;
    private static TablePlan _table;
    private static PoolThing _body, _lines, _lamp, _tray, _chalk;
    private static Sheet _clothSheet, _airSheet;
    private static bool _isAboard, _isHooked;
    private static int _light, _finished;
    private static float _askedAt;
    private static PoolGame _game;

    /// <summary>A list of marks as one mesh. Its arrays are always the same ones.</summary>
    private sealed class Sheet
    {
        private readonly PoolQuads _quads;
        private readonly Mesh _mesh;

        public Sheet(string name, PoolQuads quads, Material look)
        {
            _quads = quads;
            _mesh = Made.Keep(new Mesh { name = "HundoBuddyPool" + name });
            _mesh.MarkDynamic();
            GameObject thing = Made.Thing("Pool" + name, _root);
            thing.AddComponent<MeshFilter>().sharedMesh = _mesh;
            GlideMapGround.Plain(thing.AddComponent<MeshRenderer>(), look);
            quads.Off(0, quads.Count);
            quads.IsNew = true;
            _mesh.vertices = quads.Corners;
            _mesh.triangles = quads.Order;
        }

        public void Send()
        {
            if (!_quads.IsNew)
            {
                return;
            }
            _quads.IsNew = false;
            _mesh.vertices = _quads.Corners;
            _mesh.colors = _quads.Colors;
            _mesh.uv = _quads.Spots;
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 12f); // Wherever its marks are, it is never left out.
        }
    }

    // ---------- Building ----------

    /// <summary>The table with its lamp and what lies on it, for whoever plays and whoever looks on from the ship.</summary>
    public static void Build(Transform root, TablePlan table)
    {
        if (_root && _root.parent == root)
        {
            _isAboard = false;
            _root.gameObject.SetActive(true);
            Change(table);
            return;
        }
        Clear();
        try
        {
            _root = Made.Thing("PoolLook", root).transform;
            _root.gameObject.AddComponent<PoolOwnHands>();
            if (!_paper)
            {
                _paper = Kept.Texture("HundoBuddyPoolMarks", PoolQuads.Kinds * PoolQuads.CellEdge, PoolQuads.CellEdge, PoolQuads.Paint(),
                    TextureWrapMode.Clamp);
            }
            _clothSheet = new Sheet("Marks", Marks.Cloth, Made.Textured(PoolArt.MarkOrder, _paper));
            _airSheet = new Sheet("Air", Marks.Air, Made.Textured(AirOrder, _paper));
            BuildHands();
            Change(table);
            Application.onBeforeRender += Finish;
            _isHooked = true;
        }
        catch (Exception e)
        {
            Clear();
            Plugin.LogOnce("pool-look", $"The pool table can't be drawn, so there is none to see. {e}");
        }
    }

    /// <summary>Another table in place of this one. The balls and cues that belong to it come with it.</summary>
    public static void Change(TablePlan table)
    {
        if (!_root || ReferenceEquals(table, _table))
        {
            return;
        }
        DropTable();
        _table = table;
        PoolArt.Want(table.Kind);
        string key = PoolArt.KeyOf(table.Kind);
        _body = Add("Table", PoolTableShape.Table(table, TableBodies.Of(table.Kind, default)), PoolArt.TableOrder,
            place => Turned(PoolArt.MakeMerged(PoolArt.Tables, key, place, PoolArt.TableOrder, PoolArt.IsBody)));
        _lamp = Add("Lamp", PoolTableShape.Lamp(table), PoolArt.TableOrder,
            place => Turned(PoolArt.MakeMerged(PoolArt.Tables, PoolArt.LampOf(table.Kind), place, PoolArt.TableOrder)));
        _tray = !table.HasPockets ? null : Add("Tray", PoolTableShape.Tray(table), PoolArt.TableOrder,
            place => Turned(PoolArt.MakeMerged(PoolArt.Tables, key, place, PoolArt.TableOrder, PoolArt.IsTray, PoolArt.TrayWord)));
        _chalk = Add("Chalk", PoolTableShape.Chalk(), PoolArt.LooseOrder, place => PoolArt.MakeMerged(PoolArt.Cues, "Chalk", place,
            PoolArt.LooseOrder));
        _chalk.Put(PoolAxes.ToUnity(PoolLookSums.Chalk(table)), Quaternion.Euler(0f, 24f, 0f));
        AddLines();
        BuildBalls();
        BuildCues();
        BuildRacks();
        Marks.Cloth.Off(0, Marks.Cloth.Count);
        Marks.Air.Off(0, Marks.Air.Count);
        _askedAt = 0f;
    }

    /// <summary>The game that is played now: some lines on the cloth belong to one of them only. Every picture.</summary>
    internal static void For(PoolGame game)
    {
        if (_game == game)
        {
            return;
        }
        _game = game;
        if (_root && _table != null)
        {
            Remove(ref _lines);
            AddLines();
            _askedAt = 0f;
        }
    }

    private static void AddLines()
    {
        PoolGame game = _game;
        string key = PoolArt.KeyOf(_table.Kind), word = PoolArt.LinesWord(game);
        _lines = Add("Lines", null, PoolArt.MarkOrder,
            place => Turned(PoolArt.MakeMerged(PoolArt.Tables, key, place, PoolArt.MarkOrder, node => PoolArt.IsMark(node, game), word)));
    }

    private static PoolThing Add(string name, TennisShape plain, int order, Func<Transform, GameObject> maker)
    {
        var thing = new PoolThing(OfTable, name, _root, plain, order, maker);
        if (maker != null)
        {
            Things.Add(thing);
        }
        return thing;
    }

    // The models lie with the length of the table along z, and we have it along x.
    private static GameObject Turned(GameObject model)
    {
        if (model)
        {
            model.transform.localRotation = PoolArt.Turned;
        }
        return model;
    }

    private static void Remove(ref PoolThing thing)
    {
        if (thing != null)
        {
            Things.Remove(thing);
            if (thing.Place)
            {
                UnityEngine.Object.Destroy(thing.Place.gameObject);
            }
        }
        thing = null;
    }

    /// <summary>For somebody who has no cue. In the ship it stands without its lamp, which would hang in the ceiling.</summary>
    /// <param name="isInHall">He has the hall around him, as whoever plays.</param>
    public static void ShowSeen(bool isInHall)
    {
        if (_root)
        {
            _isAboard = !isInHall;
            _root.gameObject.SetActive(true);
        }
    }

    private static void DropTable()
    {
        OfTable.Drop();
        Things.Clear();
        ForgetBalls();
        ForgetCues();
        _body = _lines = _lamp = _tray = _chalk = null;
        _table = null;
    }

    public static void Clear()
    {
        if (_isHooked)
        {
            Application.onBeforeRender -= Finish;
            _isHooked = false;
        }
        PoolOwnHands.Give();
        DropTable();
        Made.Drop();
        ForgetHands();
        ForgetDrone();
        PoolArt.Clear();
        _root = null;
        _clothSheet = _airSheet = null;
        _isAboard = false;
        _light = 0;
    }

    // ---------- One picture ----------

    /// <summary>The axes that everything is told in. Null when there is no table.</summary>
    internal static Transform Root => _root;

    internal static TablePlan Table => _table;

    /// <summary>The ship stands around the table, whether I play here or only look on. HallRoom doesn't know of the second.</summary>
    internal static bool IsInShip => _isAboard || HallRoom.Around == Surroundings.Cyclops;

    private static bool MayDraw => _root && _table != null && Guard.On;

    /// <summary>After everybody has said what there is to see.</summary>
    [BeforeRenderOrder(AfterAll)]
    private static void Finish()
    {
        if (!MayDraw || !_root.gameObject.activeInHierarchy)
        {
            return;
        }
        try
        {
            DrawNotedHands();
            if (PoolArt.Tick(_root.rotation, _table, _isAboard))
            {
                _light++;
                _askedAt = 0f;
            }
            _lamp.Show(!_isAboard && PoolArt.HasLamp);
            Ask();
            if (!_arePainted && !_arePlain)
            {
                PlainBalls();
            }
            Marks.TableShade(_table, !_body.IsModel);
            DrawEffects();
            _clothSheet.Send();
            _airSheet.Send();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // The balls, the table itself and then everything else, as they were added.
    private static void Ask()
    {
        float now = Time.unscaledTime;
        int finished = PoolArt.Finished;
        if (now - _askedAt < AskEvery && finished == _finished)
        {
            return;
        }
        _finished = finished;
        _askedAt = 0f; // On with it in the next picture, unless all of them have had their turn in this one.
        long until = Stopwatch.GetTimestamp() + (long)(AsksFor * Stopwatch.Frequency);
        if (TryPaintBalls() && Stopwatch.GetTimestamp() > until)
        {
            return;
        }
        foreach (PoolThing thing in Things)
        {
            if (thing.Light != _light && thing.TryModel())
            {
                thing.Light = _light;
                if (Stopwatch.GetTimestamp() > until)
                {
                    return;
                }
            }
        }
        _askedAt = now; // Nothing more to be had for now.
    }
}
