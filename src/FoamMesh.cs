using System;
using System.Collections.Generic;
using HundoBuddy.Art;
using UnityEngine;
using Random = System.Random;

namespace HundoBuddy;

/// <summary>
/// The shapes and the look of foam, out of nothing but coloured corners: a flat splash of bubbles for your own view, made
/// here, and three soft lumps for a friend's body (see Figures). Until those have been read, a simpler lump is made here.
/// They use Unity's plain look, which the game has loaded anyway and which SubmersedVR's pointer is drawn with, so it is
/// known to come out right for both eyes.
/// </summary>
internal static class FoamMesh
{
    private const int Corners = 14, Rings = 6;

    private static readonly Mesh[] Splashes = new Mesh[3];
    private static readonly string[] LumpNames = { Figures.Foam + 1, Figures.Foam + 2, Figures.Foam + 3 };
    private static Mesh _lump;
    private static Material _clear, _solid;

    /// <summary>A flat splash with a radius of about 1, soft at the edges.</summary>
    public static Mesh Splash(int which)
    {
        ref Mesh mesh = ref Splashes[which % Splashes.Length];
        if (!mesh)
        {
            mesh = MakeSplash(new Random(11 + which));
        }
        return mesh;
    }

    /// <summary>A lump of bubbles with a radius of about 1. It is lighter on top, because its look knows no light.</summary>
    public static Mesh Lump(int which)
    {
        Mesh soft = Figures.AreReady ? ModelStock.ShapeOf(Figures.Model, LumpNames[which % LumpNames.Length]) : null;
        if (soft)
        {
            return soft;
        }
        if (!_lump)
        {
            _lump = MakeLump(new Random(5));
        }
        return _lump;
    }

    /// <summary>For the splashes: see-through, but hidden by whatever is nearer, such as your hand.</summary>
    public static Material Clear
    {
        get
        {
            if (!_clear)
            {
                _clear = Plain();
                _clear.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _clear.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _clear.SetInt("_ZWrite", 0);
                _clear.renderQueue = 3900;
            }
            return _clear;
        }
    }

    /// <summary>For the lumps.</summary>
    public static Material Solid
    {
        get
        {
            if (!_solid)
            {
                _solid = Plain();
                _solid.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                _solid.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                _solid.SetInt("_ZWrite", 1);
                _solid.renderQueue = 2000;
            }
            return _solid;
        }
    }

    private static Material Plain()
    {
        Material plain = Markers.SolidMaterial(Color.white);
        plain.hideFlags = HideFlags.HideAndDontSave; // Or the game clears it away with the next world.
        plain.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
        plain.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
        return plain;
    }

    /// <summary>One piece of foam in the scene. It throws no shadow and takes none.</summary>
    public static MeshRenderer Piece(string name, Mesh mesh, Material look, Transform parent)
    {
        var piece = new GameObject(name);
        piece.transform.SetParent(parent, false);
        piece.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = piece.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = look;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    // ---------- Shapes ----------

    private static Mesh MakeSplash(Random random)
    {
        var points = new List<Vector3>();
        var colors = new List<Color>();
        var faces = new List<int>();
        for (int i = 0; i < 24; i++)
        {
            float far = 0.68f * (float)Math.Sqrt(random.NextDouble()), turn = 6.283f * (float)random.NextDouble();
            float size = Mathf.Lerp(0.42f, 0.16f, far / 0.68f) * (0.7f + 0.5f * (float)random.NextDouble());
            float white = 0.9f + 0.1f * (float)random.NextDouble();
            AddDisc(points, colors, faces, new Vector3(far * Mathf.Cos(turn), far * Mathf.Sin(turn), 0f), size, white);
        }
        return Finish("HundoBuddy foam splash", points, colors, faces);
    }

    // Lightest in the middle, a slightly darker rim, and then it fades out: that is what makes it look like a bubble.
    private static void AddDisc(List<Vector3> points, List<Color> colors, List<int> faces, Vector3 middle, float size, float white)
    {
        int first = points.Count;
        points.Add(middle);
        colors.Add(new Color(white, white, white, 0.92f));
        for (int i = 0; i < Corners; i++)
        {
            float turn = 6.2832f * i / Corners;
            var way = new Vector3(Mathf.Cos(turn), Mathf.Sin(turn), 0f);
            points.Add(middle + way * (size * 0.82f));
            colors.Add(new Color(white * 0.84f, white * 0.89f, white * 0.93f, 0.85f));
            points.Add(middle + way * size);
            colors.Add(new Color(white * 0.8f, white * 0.86f, white * 0.92f, 0f));
        }
        for (int i = 0; i < Corners; i++)
        {
            int inner = first + 1 + i * 2, next = first + 1 + (i + 1) % Corners * 2;
            faces.AddRange(new[] { first, next, inner, inner, next, inner + 1, inner + 1, next, next + 1 });
        }
    }

    private static Mesh MakeLump(Random random)
    {
        var points = new List<Vector3>();
        var colors = new List<Color>();
        var faces = new List<int>();
        for (int i = 0; i < 9; i++)
        {
            float turn = 6.283f * (float)random.NextDouble(), up = 1.2f * (float)random.NextDouble() - 0.6f;
            float far = i == 0 ? 0f : 0.55f;
            var middle = new Vector3(far * Mathf.Cos(turn), up * far, far * Mathf.Sin(turn));
            AddBall(points, colors, faces, middle, i == 0 ? 0.62f : 0.3f + 0.2f * (float)random.NextDouble());
        }
        return Finish("HundoBuddy foam lump", points, colors, faces);
    }

    private static void AddBall(List<Vector3> points, List<Color> colors, List<int> faces, Vector3 middle, float size)
    {
        int first = points.Count;
        for (int ring = 0; ring <= Rings; ring++)
        {
            float tilt = Mathf.PI * ring / Rings;
            for (int i = 0; i <= Corners; i++)
            {
                float turn = 6.2832f * i / Corners;
                var way = new Vector3(Mathf.Sin(tilt) * Mathf.Cos(turn), Mathf.Cos(tilt), Mathf.Sin(tilt) * Mathf.Sin(turn));
                points.Add(middle + way * size);
                float light = Mathf.Lerp(0.62f, 1f, way.y * 0.5f + 0.5f);
                colors.Add(new Color(light * 0.96f, light * 0.98f, light));
                if (ring < Rings && i < Corners)
                {
                    int at = first + ring * (Corners + 1) + i, below = at + Corners + 1;
                    faces.AddRange(new[] { at, at + 1, below, below, at + 1, below + 1 });
                }
            }
        }
    }

    private static Mesh Finish(string name, List<Vector3> points, List<Color> colors, List<int> faces)
    {
        var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
        mesh.SetVertices(points);
        mesh.SetColors(colors);
        mesh.SetTriangles(faces, 0);
        mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        return mesh;
    }

    /// <summary>
    /// How bright white things are where you are, 0 to 1. The plain look knows no light, so without this foam would shine
    /// like a lamp at night and in the deep.
    /// </summary>
    public static float LightHere()
    {
        Player player = Player.main;
        if (!player)
        {
            return 1f;
        }
        SubRoot place = player.currentSub;
        if (place)
        {
            return place.powerRelay && place.powerRelay.GetPowerStatus() != PowerSystem.Status.Offline ? 0.75f : 0.25f;
        }
        if (player.currentEscapePod)
        {
            return 0.75f;
        }
        float day = DayNightCycle.main ? DayNightCycle.main.GetLocalLightScalar() : 1f;
        return FoamRules.LightInWater(day, -player.transform.position.y);
    }
}
