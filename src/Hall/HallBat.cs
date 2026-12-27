using System;
using System.Collections.Generic;
using HundoBuddy.Art;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Halls;

/// <summary>
/// One modelled bat in the hall, with the two rubbers that its player has chosen. In the axes of TennisShapes.Bat, and just as
/// large. It never throws. When it says that it isn't there, draw the plain one.
/// </summary>
internal sealed class HallBat
{
    internal const string Model = "bat", RedPart = "Red", BlackPart = "Black", StripePart = "Stripe", StripeLook = "stripe";

    /// <summary>The model's words for the kinds of rubber, in the order of BatKind.</summary>
    internal static readonly string[] Kinds = { "AllRound", "Spinny", "Slow", "Pimples", "Anti" };

    private static readonly HookGuard Guard = new("the modelled bats in the hall");

    private static Mesh _stripe; // For all bats, and kept for good.

    private readonly Transform _parent;
    private readonly int _order;
    private readonly bool _followsLamps;
    private readonly CourtShade _shade = new();
    private readonly Material[] _stripes = new Material[2]; // On the red side and on the black one.
    private ModelThing _thing;
    private HallLight _light;
    private Rubbers? _bat;
    private bool _isShown;

    /// <param name="followsLamps">As for HallGlove. Without it the bat always has all of the light.</param>
    public HallBat(Transform parent, int order, bool followsLamps = false)
    {
        _parent = parent;
        _order = order;
        _followsLamps = followsLamps;
    }

    public static void Want() => ModelStock.Want(Model);

    /// <summary>In every picture: this bat, there, in the parent's axes.</summary>
    /// <param name="lit">How much of the light falls on it. Less than 1 for a bat that is lost at the moment.</param>
    /// <returns>False when there is nothing to see of it.</returns>
    public bool Show(in Rubbers bat, Vector3 at, Quaternion way, HallLight light, float lit = 1f)
    {
        if (light == null || !_parent || !Guard.On || !ModelStock.IsReady(Model))
        {
            Hide();
            return false;
        }
        try
        {
            if (_thing == null || !_thing.Root || !ReferenceEquals(light, _light))
            {
                Make(light);
            }
            if (!(_bat is { } worn && worn.Red == bat.Red && worn.Black == bat.Black))
            {
                Wear(bat);
            }
            _shade.Lay(_thing.Renderers, _followsLamps ? lit * light.Level : lit);
            if (!_isShown)
            {
                _isShown = true;
                _thing.Root.gameObject.SetActive(true);
            }
            _thing.Root.localPosition = at;
            _thing.Root.localRotation = way;
            return true;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            Remove();
            return false;
        }
    }

    public void Hide()
    {
        if (_isShown && _thing != null && _thing.Root)
        {
            _thing.Root.gameObject.SetActive(false);
        }
        _isShown = false;
    }

    public void Remove()
    {
        Hide();
        _thing?.Remove();
        _thing = null;
        for (int side = 0; side < _stripes.Length; side++)
        {
            if (_stripes[side])
            {
                _light.Forget(_stripes[side]);
            }
            _stripes[side] = null;
        }
        _light = null;
        _bat = null;
    }

    private void Make(HallLight light)
    {
        Remove();
        _light = light;
        _thing = ModelStock.MakeInHall(Model, _parent, light, _order);
        _thing.Root.gameObject.SetActive(false);
        _shade.Forget();
        Transform stripe = _thing.Find(StripePart);
        if (stripe)
        {
            // Looks of its own: the players may have different rubbers, and so may the two sides. The stripe says which.
            for (int side = 0; side < _stripes.Length; side++)
            {
                _stripes[side] = ModelStock.LookInHall(Model, StripeLook, light, _order);
            }
            stripe.GetComponent<MeshFilter>().sharedMesh = _stripe ? _stripe : _stripe = InTwo(ModelStock.FileOf(Model));
            stripe.GetComponent<Renderer>().sharedMaterials = _stripes;
        }
    }

    /// <summary>The model has one stripe around the handle. Here each half of it can have its own colour.</summary>
    private static Mesh InTwo(ModelFile file)
    {
        ModelFile.Shape shape = file.Shapes[Array.Find(file.Nodes, node => node.Name == StripePart).Shape];
        var mesh = new Mesh
        {
            name = "HundoBuddy stripes", hideFlags = HideFlags.HideAndDontSave,
            vertices = shape.Places, normals = shape.Normals, tangents = shape.Tangents, uv = shape.Uvs, subMeshCount = 2,
        };
        int[][] sides = Sides(file);
        for (int side = 0; side < sides.Length; side++)
        {
            mesh.SetTriangles(sides[side], side);
        }
        mesh.UploadMeshData(true);
        return mesh;
    }

    /// <summary>The triangles of the stripe that belong to the red side, and those that belong to the black one.</summary>
    internal static int[][] Sides(ModelFile file)
    {
        ModelFile.Node node = Array.Find(file.Nodes, one => one.Name == StripePart);
        ModelFile.Shape shape = file.Shapes[node.Shape];
        var sides = new[] { new List<int>(), new List<int>() };
        foreach (int[] part in shape.Parts)
        {
            for (int i = 0; i < part.Length; i += 3)
            {
                Vector3 middle = node.Place + node.Turn * Vector3.Scale(node.Size, shape.Places[part[i]] + shape.Places[part[i + 1]] + shape.Places[part[i + 2]]) / 3f;
                sides[middle.z > 0f ? 0 : 1].AddRange(new[] { part[i], part[i + 1], part[i + 2] });
            }
        }
        return Array.ConvertAll(sides, side => side.ToArray());
    }

    /// <summary>What the two stripes say, in the order of <see cref="Sides"/>.</summary>
    internal static Color StripeOf(in Rubbers bat, int side) => TennisShapes.StripeOf(side == 0 ? bat.Red : bat.Black);

    private void Wear(in Rubbers bat)
    {
        for (int kind = 0; kind < Kinds.Length; kind++)
        {
            Switch(RedPart + Kinds[kind], kind == (int)bat.Red);
            Switch(BlackPart + Kinds[kind], kind == (int)bat.Black);
        }
        for (int side = 0; side < _stripes.Length; side++)
        {
            if (_stripes[side])
            {
                _stripes[side].color = StripeOf(bat, side);
            }
        }
        _bat = bat;
    }

    private void Switch(string part, bool isOn)
    {
        Transform found = _thing.Find(part) ?? throw new InvalidOperationException($"There is no {part}.");
        found.gameObject.SetActive(isOn);
    }
}
