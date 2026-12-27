using System;
using System.Collections.Generic;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HundoBuddy.Tennis;

/// <summary>
/// The table from the art folder. It takes the place of the plain one in one picture, as soon as it is there, and gives it
/// back when something is wrong with it: a match never waits for it. It stands in the light of the hall, so it is made anew
/// when the surroundings are changed, also in the middle of a rally.
/// </summary>
internal static partial class TennisLook
{
    internal const string TableModel = "tennistable", TablePart = "Table", NetPart = "Net", ShadePart = "Shade_tt";
    private const int TableOrder = 2960, FloorShadeOrder = 2991, StringsOrder = 3001; // Shades and strings come one later.

    // The net's strings. Their picture only says how much they cover, so the colour comes from here. Dark, because a net in
    // front of a ball may take light from it but must not shine itself, and a little blue, or it looks like a hole. In the
    // dark hall that would be dark on dark beside the table.
    private static Color _strings = new(0.08f, 0.12f, 0.17f), _stringsInDark = new(0.32f, 0.40f, 0.47f);

    private static readonly HookGuard TableGuard = new("the modelled tennis table");

    private static FineTable _fine;
    private static NetPoints _fineNet;
    private static bool _isTableWrong; // Not again before the next table is built.

    /// <summary>All that is made for one light.</summary>
    private sealed class FineTable
    {
        public readonly List<Material> Looks = new(); // Its own ones. The table's belong to the stock.
        public readonly List<Material> Strings = new();
        public HallLight Light;
        public GameObject Thing;
        public Transform Shade; // On the floor below it.

        public void Drop()
        {
            if (Thing)
            {
                Thing.SetActive(false); // Unity only takes it away at the end of the frame.
                Object.Destroy(Thing);
            }
            foreach (Material look in Looks)
            {
                Light.Forget(look);
            }
            Looks.Clear();
        }
    }

    /// <summary>A net that gives way: where its points are when it hangs still, and where they are now.</summary>
    private sealed class NetPoints
    {
        public Mesh Mesh;
        public Vector3[] Still, Now;

        public void Rest() => Mesh.SetVertices(Still);
    }

    /// <summary>Has all models of the table made ready. Costs nothing when they are.</summary>
    public static void WantModels()
    {
        ModelStock.Want(TableModel);
        ModelStock.Want(TennisFrame.Model);
    }

    /// <summary>In every picture: the modelled table in the light of this moment, or else the plain one.</summary>
    private static void Dress()
    {
        if (!_root || !_isShown)
        {
            return;
        }
        try
        {
            HallLight light = _isTableWrong || !TableGuard.On ? null : CourtLight.Now(_root.parent.parent);
            if (light == null || !ModelStock.IsReady(TableModel))
            {
                Undress();
            }
            else
            {
                if (_fine == null || !_fine.Thing || !ReferenceEquals(_fine.Light, light))
                {
                    // First the new one, so that there is always one to see.
                    FineTable made = MakeFine(light);
                    _fine?.Drop();
                    _fine = made;
                    ShowPlain(false);
                    UseNet(_fineNet);
                }
                Settle();
            }
        }
        catch (Exception e)
        {
            _isTableWrong = true;
            TableGuard.Failed(e);
            Undress();
        }
    }

    /// <summary>The plain table again.</summary>
    private static void Undress()
    {
        FineTable old = _fine;
        _fine = null;
        ShowPlain(true);
        UseNet(_plainNet);
        old?.Drop();
    }

    private static void ShowPlain(bool isShown)
    {
        _legs?.Show(isShown);
        _top?.Show(isShown);
        _net?.Show(isShown);
    }

    private static FineTable MakeFine(HallLight light)
    {
        var made = new FineTable { Light = light, Thing = Made.Thing("Fine", _root) };
        try
        {
            ModelFile file = ModelStock.FileOf(TableModel);
            Renderer[] table = ModelStock.MakeInHall(TableModel, made.Thing.transform, light, TableOrder, TablePart).Renderers;
            if (table.Length == 0)
            {
                throw new InvalidOperationException("It has no table.");
            }
            _fineNet ??= OwnNet(file.Shapes[PartOf(file, NetPart).Shape]);
            Renderer net = Add(made, file, NetPart, _fineNet.Mesh, StringsOrder);
            made.Shade = Add(made, file, ShadePart, ModelStock.ShapeOf(TableModel, ShadePart), FloorShadeOrder).transform;
            // Always all of the light: a ball may be in the air while the lamps of the games room go up or down.
            HallLight.Give(net, 1f);
            foreach (Renderer one in table)
            {
                HallLight.Give(one, 1f);
            }
            return made;
        }
        catch
        {
            made.Drop();
            throw;
        }
    }

    private static ModelFile.Node PartOf(ModelFile file, string name) =>
        Array.Find(file.Nodes, node => node.Name == name && node.Shape >= 0) ?? throw new InvalidOperationException($"It has no {name}.");

    /// <summary>A part with looks of its own: solid ones are drawn with the table, the others come as late as they have to.</summary>
    private static Renderer Add(FineTable made, ModelFile file, string name, Mesh mesh, int order)
    {
        ModelFile.Node node = PartOf(file, name);
        var looks = new Material[node.Looks.Length];
        for (int i = 0; i < looks.Length; i++)
        {
            ModelFile.Look look = file.Looks[node.Looks[i]];
            bool isShade = look.Kind == LookKind.Shade;
            looks[i] = ModelStock.LookInHall(TableModel, look.Name, made.Light, isShade ? order : TableOrder);
            made.Looks.Add(looks[i]);
            if (isShade && name == NetPart)
            {
                looks[i].SetVector("_TextureSampleAdd", new Vector4(1f, 1f, 1f, 0f)); // The black of the picture becomes white, and then the colour.
                made.Strings.Add(looks[i]);
            }
        }
        var thing = new GameObject("HundoBuddyTennis" + name);
        thing.transform.SetParent(made.Thing.transform, false);
        thing.transform.localPosition = node.Place;
        thing.transform.localRotation = node.Turn;
        thing.transform.localScale = node.Size;
        thing.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = thing.AddComponent<MeshRenderer>();
        GlideMapGround.Plain(renderer, looks[0]);
        renderer.sharedMaterials = looks;
        return renderer;
    }

    /// <summary>What depends on the room around it: the colour of the strings, and how high its shade lies.</summary>
    private static void Settle()
    {
        Color strings = CourtLight.Around == Surroundings.DarkHall ? _stringsInDark : _strings;
        foreach (Material look in _fine.Strings)
        {
            if (look.color != strings)
            {
                look.color = strings;
            }
        }
        Vector3 below = ShadeAt(CourtLight.IsInRoom);
        if (_fine.Shade.localPosition != below)
        {
            _fine.Shade.localPosition = below;
        }
    }

    /// <summary>Where the table's shade lies: 3 mm over what one sees as the floor. How high it is in the file doesn't matter.</summary>
    internal static Vector3 ShadeAt(bool isInRoom) => CourtSums.OnFloor(new Vector3(0f, TennisShapes.FloorY + 0.003f, 0f), isInRoom);

    // ---------- The net ----------

    /// <summary>The model's net with points that can be moved. Those in the stock can't, and belong to everybody.</summary>
    private static NetPoints OwnNet(ModelFile.Shape shape)
    {
        var white = new Color32[shape.Places.Length];
        for (int i = 0; i < white.Length; i++)
        {
            white[i] = new Color32(255, 255, 255, 255);
        }
        Mesh mesh = Made.Keep(new Mesh { name = "HundoBuddyTennisFineNet" });
        mesh.MarkDynamic();
        mesh.vertices = shape.Places;
        mesh.normals = shape.Normals;
        mesh.tangents = shape.Tangents;
        mesh.uv = shape.Uvs;
        if (shape.LightUvs != null)
        {
            mesh.uv2 = shape.LightUvs;
        }
        mesh.colors32 = white;
        mesh.subMeshCount = shape.Parts.Length;
        for (int i = 0; i < shape.Parts.Length; i++)
        {
            mesh.SetTriangles(shape.Parts[i], i, false);
        }
        mesh.bounds = NetBounds;
        return new NetPoints { Mesh = mesh, Still = shape.Places, Now = (Vector3[])shape.Places.Clone() };
    }

    /// <summary>From now on this one swings. It hangs still at first, and goes on with a swing in the next picture.</summary>
    private static void UseNet(NetPoints net)
    {
        if (ReferenceEquals(_swings, net))
        {
            return;
        }
        _swings = net;
        net?.Rest();
    }
}
