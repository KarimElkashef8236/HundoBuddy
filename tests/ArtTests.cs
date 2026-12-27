using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HundoBuddy;
using HundoBuddy.Art;
using HundoBuddy.Pool;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>The models that come with the plugin, and what packs their pictures for the graphics card.</summary>
internal static class ArtTests
{
    public static void Run()
    {
        Blocks();
        Looks();
        Files();
        Damaged();
        LooksOfParts();
        InsideOut();
    }

    // ---------- Packing ----------

    private static void Blocks()
    {
        Check("a picture of 8 x 8 takes 4 + 1 + 1 + 1 blocks", BlockPacker.LengthOf(8, 8, 8) == 7 * 8);
        Check("a picture of 16 x 4 takes 4 + 2 + 1 + 1 + 1 blocks", BlockPacker.LengthOf(16, 4, 16) == 9 * 16);
        var packer = new BlockPacker();
        byte[] soft = Picture(64, 64, (x, y) => new Color32((byte)(x * 4), (byte)(255 - x * 4), (byte)(y * 2 + 40), (byte)(y * 4)));
        Check("soft colours come out as they went in", Error(Unpack(packer.Pack(soft, 64, 64, BlockPacker.Kind.Colour), 64, 64, BlockPacker.Kind.Colour), soft, 3) < 3.0);
        byte[] both = Unpack(packer.Pack(soft, 64, 64, BlockPacker.Kind.ColourAndAlpha), 64, 64, BlockPacker.Kind.ColourAndAlpha);
        Check("so do they with alpha", Error(both, soft, 3) < 3.0 && Error(both, soft, 1, 3) < 1.0);
        byte[] two = Unpack(packer.Pack(soft, 64, 64, BlockPacker.Kind.TwoNumbers), 64, 64, BlockPacker.Kind.TwoNumbers);
        Check("and two numbers", Error(two, soft, 1, 0) < 1.0 && Error(two, soft, 1, 1) < 1.0);
        byte[] hard = Picture(32, 32, (x, y) => (x / 2 + y / 3) % 2 == 0 ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0));
        both = Unpack(packer.Pack(hard, 32, 32, BlockPacker.Kind.ColourAndAlpha), 32, 32, BlockPacker.Kind.ColourAndAlpha);
        Check("black on white stays black on white", Error(both, hard, 4) < 1.0);
        byte[] plain = Picture(4, 4, (_, _) => new Color32(90, 160, 30, 200));
        both = Unpack(packer.Pack(plain, 4, 4, BlockPacker.Kind.ColourAndAlpha), 4, 4, BlockPacker.Kind.ColourAndAlpha);
        Check("one colour everywhere is that colour", Error(both, plain, 4) < 4.0);
        byte[] small = Picture(2, 1, (x, _) => new Color32((byte)(x * 255), 0, 0, 255));
        Check("a picture smaller than a block works", Error(Unpack(packer.Pack(small, 2, 1, BlockPacker.Kind.Colour), 2, 1, BlockPacker.Kind.Colour), small, 3) < 1.0);
        var random = new System.Random(4);
        byte[] noise = Picture(32, 32, (_, _) => new Color32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)));
        both = Unpack(packer.Pack(noise, 32, 32, BlockPacker.Kind.ColourAndAlpha), 32, 32, BlockPacker.Kind.ColourAndAlpha);
        Check("noise keeps its brightness", Math.Abs(Mean(both, 32 * 32, 0) - Mean(noise, 32 * 32, 0)) < 6 && Error(both, noise, 1, 3) < 14.0);
    }

    private static byte[] Picture(int width, int height, Func<int, int, Color32> at)
    {
        var made = new byte[JpegReader.LengthOf(width, height)];
        for (int i = 0; i < width * height; i++)
        {
            Color32 c = at(i % width, i / width);
            made[i * 4] = c.r;
            made[i * 4 + 1] = c.g;
            made[i * 4 + 2] = c.b;
            made[i * 4 + 3] = c.a;
        }
        JpegReader.Shrink(made, width, height);
        return made;
    }

    private static double Mean(byte[] pixels, int count, int which) => Enumerable.Range(0, count).Average(i => pixels[i * 4 + which]);

    // The usual distance between two pictures, over some of the four numbers of each pixel.
    private static double Error(byte[] a, byte[] b, int numbers, int first = 0)
    {
        double sum = 0;
        int count = 0;
        for (int i = 0; i < a.Length; i += 4)
        {
            for (int k = first; k < first + numbers; k++, count++)
            {
                sum += (a[i + k] - b[i + k]) * (double)(a[i + k] - b[i + k]);
            }
        }
        return Math.Sqrt(sum / count);
    }

    // What a graphics card makes of the largest size, written from the description of the format and not from the packer.
    private static byte[] Unpack(byte[] packed, int width, int height, BlockPacker.Kind kind)
    {
        var made = new byte[width * height * 4];
        int at = 0;
        for (int by = 0; by < height; by += 4)
        {
            for (int bx = 0; bx < width; bx += 4)
            {
                var pixels = new int[16, 4];
                if (kind == BlockPacker.Kind.TwoNumbers)
                {
                    Numbers(packed, at, pixels, 0);
                    Numbers(packed, at + 8, pixels, 1);
                    at += 16;
                }
                else
                {
                    if (kind == BlockPacker.Kind.ColourAndAlpha)
                    {
                        Numbers(packed, at, pixels, 3);
                        at += 8;
                    }
                    Colours(packed, at, pixels, kind == BlockPacker.Kind.Colour);
                    at += 8;
                }
                for (int i = 0; i < 16; i++)
                {
                    int x = bx + i % 4, y = by + i / 4;
                    for (int k = 0; x < width && y < height && k < 4; k++)
                    {
                        made[(y * width + x) * 4 + k] = (byte)pixels[i, k];
                    }
                }
            }
        }
        return made;
    }

    private static void Colours(byte[] packed, int at, int[,] pixels, bool mayHaveThree)
    {
        int first = BitConverter.ToUInt16(packed, at), second = BitConverter.ToUInt16(packed, at + 2);
        uint picks = BitConverter.ToUInt32(packed, at + 4);
        int[] a = { (first >> 11) * 255 / 31, ((first >> 5) & 63) * 255 / 63, (first & 31) * 255 / 31 };
        int[] b = { (second >> 11) * 255 / 31, ((second >> 5) & 63) * 255 / 63, (second & 31) * 255 / 31 };
        for (int i = 0; i < 16; i++)
        {
            int pick = (int)(picks >> (2 * i)) & 3;
            for (int k = 0; k < 3; k++)
            {
                pixels[i, k] = pick == 0 ? a[k] : pick == 1 ? b[k]
                    : first > second || !mayHaveThree ? (pick == 2 ? (2 * a[k] + b[k]) / 3 : (a[k] + 2 * b[k]) / 3)
                    : pick == 2 ? (a[k] + b[k]) / 2 : 0;
            }
        }
    }

    private static void Numbers(byte[] packed, int at, int[,] pixels, int which)
    {
        int a = packed[at], b = packed[at + 1];
        ulong picks = BitConverter.ToUInt64(packed, at) >> 16;
        for (int i = 0; i < 16; i++)
        {
            int pick = (int)(picks >> (3 * i)) & 7;
            pixels[i, which] = pick == 0 ? a : pick == 1 ? b : a > b ? ((8 - pick) * a + (pick - 1) * b) / 7
                : pick == 6 ? 0 : pick == 7 ? 255 : ((6 - pick) * a + (pick - 1) * b) / 5;
        }
    }

    // ---------- From Blender's pictures to the game's ----------

    private static void Looks()
    {
        Check("a mirror is as sharp as it gets, chalk isn't sharp at all", ModelPictures.Gloss(0f) == 255 && ModelPictures.Gloss(1f) == 0);
        bool falls = true;
        for (int i = 1; i <= 100; i++)
        {
            falls &= ModelPictures.Gloss(i / 100f) <= ModelPictures.Gloss((i - 1) / 100f);
        }
        Check("the rougher, the less sharp", falls);
        // The game's shader: steps of blur = 7 - (_Shininess - 1) * (1 - (1 - gloss)^2), sharpness = 2 ^ (8 - steps).
        double g = ModelPictures.Gloss(0.4f) / 255.0, sharpness = Math.Pow(2, 1 + (ModelPictures.Sharpest - 1) * (1 - (1 - g) * (1 - g))), wanted = 2 / Math.Pow(0.4, 4) - 2;
        Check("its shader makes the right sharpness of it", Math.Abs(sharpness - wanted) < wanted * 0.05);

        var pictures = new ModelPictures();
        ModelPictures.Pixels Plain(byte r, byte gr, byte b, int size) => new() { Width = size, Height = size, Bytes = Picture(size, size, (_, _) => new Color32(r, gr, b, 255)) };
        byte[] Shown(PackedPicture picture) => Unpack(picture.Bytes, picture.Width, picture.Height, picture.Kind);
        bool Near(byte[] have, params int[] want) => want.Select((w, k) => Math.Abs(have[k] - w) <= 9).All(ok => ok);

        PackedPicture mirrored = pictures.Mirrored(Plain(200, 150, 60, 8), Plain(255, 0, 255, 4), 1f);
        Check("metal mirrors in its own colour", mirrored.Width == 4 && Near(Shown(mirrored), 200, 150, 60, 255));
        Check("and scatters a little of it", Near(Shown(pictures.Scattered(Plain(200, 150, 60, 8), Plain(255, 0, 255, 4), 1f)), 95, 70, 25));
        Check("paint mirrors a little, without colour", Near(Shown(pictures.Mirrored(Plain(200, 20, 20, 8), Plain(0, 255, 255, 4), 1f)), 56, 56, 56, 0));
        Check("and scatters its colour", Near(Shown(pictures.Scattered(Plain(200, 20, 20, 8), Plain(0, 255, 255, 4), 1f)), 200, 20, 20));
        Check("hollows are darker", Shown(pictures.Scattered(Plain(200, 200, 200, 8), Plain(0, 128, 0, 4), 0.6f))[0] is > 125 and < 140);
        Check("as much as the look says", Near(Shown(pictures.Scattered(Plain(200, 200, 200, 8), Plain(0, 128, 0, 4), 0f)), 200, 200, 200));
        byte[] relief = Shown(pictures.Relief(Plain(40, 220, 128, 8)));
        Check("relief lies in alpha and green, where Unity looks for it", Near(relief, 255, 220, 255, 40));
    }

    // ---------- The models themselves ----------

    /// <summary>How the names of the lights of the games room start. They aren't models.</summary>
    internal const string LightStart = "light-";

    internal static string[] Names() => typeof(ModelStock).Assembly.GetManifestResourceNames()
        .Where(name => name.EndsWith(".hba")).Select(name => name.Substring("HundoBuddy.".Length, name.Length - "HundoBuddy..hba".Length)).ToArray();

    private static void Files()
    {
        string[] names = Names();
        Check("the plugin brings its models along", Array.IndexOf(names, LeverLook.Model) >= 0);
        long all = 0;
        foreach (string name in names)
        {
            byte[] data = ModelStock.Load(name);
            all += data.Length;
            if (name.StartsWith(LightStart))
            {
                continue;
            }
            ModelFile file = ModelFile.Read(data);
            Check($"{name}: has shapes and parts", file.Shapes.Length > 0 && file.Nodes.Length > 0);
            Check($"{name}: every shape is whole", file.Shapes.All(shape => shape.Places.Length > 0 && shape.Parts.All(part => part.Length > 0 && part.Length % 3 == 0)));
            Check($"{name}: normals and tangents are directions, square to each other", file.Shapes.All(Square));
            Check($"{name}: triangles face the way their normals do", file.Shapes.All(FacesOut));
            Check($"{name}: parents come first", file.Nodes.Select((node, i) => node.Parent < i).All(ok => ok));
            Check($"{name}: every part has a look for each piece", file.Nodes.All(node => node.Shape < 0
                || node.Shape < file.Shapes.Length && node.Looks.Length == file.Shapes[node.Shape].Parts.Length && node.Looks.All(look => look < file.Looks.Length)));
            var reader = new JpegReader();
            Check($"{name}: every picture can be read", file.Pictures.All(picture =>
                reader.Read(data.Skip(picture.At).Take(picture.Length).ToArray(), 4096) && reader.Width == picture.Width && reader.Height == picture.Height));
            Check($"{name}: every look has its pictures", file.Looks.All(look => look.Set == "" || file.Find(look.Set + ".c") != null));
            Check($"{name}: what is lit in Blender has its light in at least one mood", file.Looks.All(look => look.Light == "" || file.Pictures.Any(picture =>
                picture.Name.EndsWith(".l") && picture.Name.StartsWith(look.Light.Split('*')[0]))));
            Check($"{name}: and a place in that picture", file.Nodes.All(node => node.Shape < 0 || node.Looks.All(look => file.Looks[look].Light == "") || Within(file.Shapes[node.Shape].LightUvs)));
        }
        Check($"all models together stay small enough for the updater ({all / 1024} KB)", all < 13 * 1024 * 1024);

        ModelFile lever = ModelFile.Read(ModelStock.Load(LeverLook.Model));
        ModelFile.Node arm = lever.Nodes.Single(node => node.Name == "Lever"), light = lever.Nodes.Single(node => node.Name == "Light");
        Check("the lever turns around the pivot", arm.Place.magnitude < 0.001f && light.Place.magnitude < 0.001f);
        ModelFile.Shape blade = lever.Shapes[lever.Nodes.Single(node => node.Name == "Arm").Shape];
        float top = blade.Low.y + blade.Size.y, middle = LeverLook.Grip.Middle.y;
        Check("its grip is where the hand looks for it", Math.Abs(middle - LeverRules.Arm) < 0.03f && top - middle > 0.05f && top - middle < 0.09f, $"top {top}, middle {middle}");
    }

    private static bool Within(Vector2[] places) => places != null && places.All(at => at.x is > -0.001f and < 1.001f && at.y is > -0.001f and < 1.001f);

    private static bool Square(ModelFile.Shape shape)
    {
        for (int i = 0; i < shape.Places.Length; i++)
        {
            Vector4 t = shape.Tangents[i];
            var along = new Vector3(t.x, t.y, t.z);
            if (Math.Abs(shape.Normals[i].magnitude - 1f) > 0.001f || Math.Abs(along.magnitude - 1f) > 0.001f || Math.Abs(Vector3.Dot(along, shape.Normals[i])) > 0.05f)
            {
                return false;
            }
        }
        return true;
    }

    // Unity draws a triangle from the side from which its corners go round clockwise.
    private static bool FacesOut(ModelFile.Shape shape)
    {
        int right = 0, wrong = 0;
        foreach (int[] part in shape.Parts)
        {
            for (int i = 0; i < part.Length; i += 3)
            {
                Vector3 a = shape.Places[part[i]], b = shape.Places[part[i + 1]], c = shape.Places[part[i + 2]];
                Vector3 side = Vector3.Cross(b - a, c - a), normal = shape.Normals[part[i]] + shape.Normals[part[i + 1]] + shape.Normals[part[i + 2]];
                if (side.sqrMagnitude < 1e-16f)
                {
                    continue;
                }
                if (Vector3.Dot(side, normal) > 0f)
                {
                    right++;
                }
                else
                {
                    wrong++;
                }
            }
        }
        return wrong * 200 <= right;
    }

    /// <summary>Only the looks of a part are made for it. One that is missing would be drawn in pink, or not at all.</summary>
    private static void LooksOfParts()
    {
        ModelFile file = ModelFile.Read(ModelStock.Load(PoolArt.Tables));
        string wrong = null;
        int most = 0;
        foreach (ModelFile.Node root in file.Nodes.Where(node => node.Parent < 0))
        {
            int[] looks = ModelThing.LooksOf(file, root.Name);
            most = Math.Max(most, looks.Length);
            wrong ??= !new HashSet<int>(looks).SetEquals(PoolModel.Of(file, root.Name).Looks) || looks.Distinct().Count() != looks.Length ? root.Name : null;
        }
        Check("a part of a model gets the looks that it has, and no others", wrong == null && most is > 5 and < 20, wrong ?? $"at most {most} of {file.Looks.Length}");
        var used = new HashSet<int>(file.Nodes.Where(node => node.Shape >= 0).SelectMany(node => node.Looks));
        Check("a whole model gets all of them", used.SetEquals(ModelThing.LooksOf(file, null)));
        Check("a part that isn't there needs none", ModelThing.LooksOf(file, "no such thing").Length == 0);
    }

    // ---------- Nothing inside out ----------

    // The game draws a face only from its front. Blender's pictures show both sides, so a cue that was inside out looked right there, and in the
    // game one looked into a hollow one. Here every thing is looked at from 26 sides, and the nearest face has to be a front.
    // These parts may show some of their backs. Share: percent of all the pictures of their thing. Turned: so many of their pieces show more
    // back than front. A new model that is meant to be hollow gets its line here, with the reason why nobody sees it. A line whose part has
    // been closed has to go.
    private static readonly (string Model, string Parts, double Share, int Turned, string Why)[] Hollows =
    {
        ("outfit", "Lamp0 Lamp1 Lamp2 Lamp3 Lamp4", 50, 0, "sit on the hull, open to it"),
        ("outfit", "TowEye", 41, 1, "lies on the hull"),
        ("outfit", "Gauge", 25, 0, "its back is in the panel"),
        ("outfit", "WheelHub", 11.5, 0, "the axle goes into the hatch"),
        ("outfit", "WheelQuarter", 6.5, 0, "its ends are in the next quarter"),
        ("outfit", "Rail", 9, 0, "its feet are in the hull"),
        ("grabhandle", "Bar", 9.7, 0, "its feet are in the wall"),
        ("bunkplate", "LampOn LampOff", 40, 0, "lie on the plate"),
        ("bat", "RedPimples BlackPimples", 44, 1, "sheets of rubber, their backs lie on the blade"),
        ("bat", "RedPimplesField BlackPimplesField", 1.3, 9, "the pimples stand on the sheet"),
        ("bat", "RedAllRound BlackAllRound", 0.32, 0, "the rubber's back lies on the blade"),
        ("bat", "Handle", 2.7, 0, "its upper end lies on the blade"),
        ("bat", "Stripe Blade", 0.28, 0, "hairlines at the handle"),
        ("boardgames", "Squares", 44, 3, "lie on the board"),
        ("boardgames", "Cell", 36, 2, "a hole of the rack: its walls look into it, the next cells close it around"),
        ("court", "Foot", 17, 1, "stands on the floor"),
        ("court", "Roses", 0.32, 0, "are on the ceiling"),
        ("clamps", "LampHolds LampMoves", 30, 0, "sit on the beam"),
        ("clamps", "Tube1 Tube2 Tube3 FarTube1 FarTube2 FarTube3", 11, 0, "each one slides in the next"),
        ("clamps", "FarRamRod", 10.2, 0, "its end is in the ram"),
        ("clamps", "RamBody RamRod", 2.2, 0, "their ends are in one another"),
        ("clamps", "Mount FarMount", 1.3, 0, "their backs lie on the hull"),
        ("trainers", "MachineShade", 28, 1, "the shade on the floor"),
        ("trainers", "DroneRod", 15, 0, "slides in the tube"),
        ("trainers", "DroneTube", 3.5, 0, "the rod slides in it, and its other end is where one holds it"),
        ("trainers", "DroneGlow DroneGlowRight", 0.23, 0, "haze that ends in nothing"),
        ("smallparts", "Burner Embers Water", 14.5, 2, "their backs lie on the machine"),
        ("mothgrip", "Sleeve", 3.3, 0, "is filled by the game's own rim"),
        ("cockpitbox", "MothArm", 2.9, 0, "its flange lies on the wall"),
        ("gameswall", "DoorSign Board", 2, 1, "their backs lie on the wall"),
        ("lever", "Column", 0.6, 0, "from below one sees past the skirt into the drum"),
        ("pooltables", "Lamp3_Rose LampLong_Rose", 1.25, 0, "are on the ceiling"),
        ("pooltables", "carom_10ft_HalfA carom_10ft_HalfB", 0.28, 0, "from below, under the slate"),
        ("pooltables", "pool_9ft_HalfA pool_9ft_HalfB pool_8ft_HalfA pool_8ft_HalfB", 0.06, 3, "the pockets' linings look into them, seen from below"),
        ("pooltables", "snooker_12ft_HalfA snooker_12ft_HalfB snooker_9ft_HalfA snooker_9ft_HalfB", 0.08, 3, "the same"),
        ("tennistable", "Table Net", 0.19, 0, "hairlines from below, and at the net's cord"),
        ("gamesroom", "Pieces", 0.03, 1, "a leaf from its edge"),
    };

    private const double Usual = 0.12; // Percent: feet from below, cuffs and hairlines between two parts.

    private static void InsideOut()
    {
        string[] names = Names().Where(name => !name.StartsWith(LightStart)).ToArray();
        var found = new List<BackSeen>[names.Length];
        Parallel.For(0, names.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            ModelFile file = ModelFile.Read(ModelStock.Load(names[i]));
            found[i] = Enumerable.Range(0, file.Nodes.Length).Where(node => file.Nodes[node].Parent < 0)
                .SelectMany(root => new ThingSeen(file, root).Backs(names[i])).OrderByDescending(seen => seen.Share).ToList();
        });
        for (int i = 0; i < names.Length; i++)
        {
            string[] wrong = found[i].Where(seen =>
            {
                var may = Hollows.FirstOrDefault(h => h.Model == seen.Model && Array.IndexOf(h.Parts.Split(' '), seen.Part) >= 0);
                return seen.Share > (may.Model == null ? Usual : may.Share) || seen.Turned > may.Turned;
            }).Select(seen => $"{seen.Part} {seen.Share:F2} %, {seen.Turned} turned, {seen.Where}").ToArray();
            Check($"nothing of {names[i]} is inside out or open to where one can look", wrong.Length == 0, string.Join("; ", wrong.Take(5)));
        }
        string[] closed = Hollows.SelectMany(h => h.Parts.Split(' ').Select(part => (h.Model, Part: part)))
            .Where(p => !found.Any(all => all.Any(seen => seen.Model == p.Model && seen.Part == p.Part))).Select(p => p.Model + "/" + p.Part).ToArray();
        Check("the known hollows are all still there", closed.Length == 0, string.Join(" ", closed));
    }

    /// <summary>What of a model shows its back, for one whose parts have been moved to where they can be, too.</summary>
    internal static string[] BacksOf(string model, ModelFile file) => Enumerable.Range(0, file.Nodes.Length).Where(node => file.Nodes[node].Parent < 0)
        .SelectMany(root => new ThingSeen(file, root).Backs(model)).Where(seen => seen.Share > Usual || seen.Turned > 0)
        .Select(seen => $"{seen.Part} {seen.Share:F2} %, {seen.Turned} turned, {seen.Where}").ToArray();

    private sealed class BackSeen
    {
        public string Model, Part, Where;
        public double Share;
        public int Turned; // So many of its pieces show more of their backs than of their fronts.
    }

    /// <summary>One thing of a model with all its parts in their places, looked at from many sides.</summary>
    private sealed class ThingSeen
    {
        private const float Same = 0.0009f; // Two sheets nearer together than this are one with two sides, such as a leaf.

        private readonly ModelFile _file;
        private readonly List<Vector3> _corners = new(); // Three for each triangle.
        private readonly List<int> _nodes = new(), _pieces = new();
        private Vector3 _low = new(9e9f, 9e9f, 9e9f), _high = new(-9e9f, -9e9f, -9e9f);
        private int _pieceCount;

        public ThingSeen(ModelFile file, int root)
        {
            _file = file;
            for (int i = 0; i < file.Nodes.Length; i++)
            {
                if (file.Nodes[i].Shape >= 0 && RootOf(i) == root)
                {
                    Add(i);
                }
            }
        }

        private int RootOf(int node) => _file.Nodes[node].Parent < 0 ? node : RootOf(_file.Nodes[node].Parent);

        private Vector3 InPlace(int node, Vector3 at)
        {
            for (; node >= 0; node = _file.Nodes[node].Parent)
            {
                ModelFile.Node n = _file.Nodes[node];
                at = n.Place + n.Turn * new Vector3(at.x * n.Size.x, at.y * n.Size.y, at.z * n.Size.z);
            }
            return at;
        }

        private void Add(int node)
        {
            ModelFile.Shape shape = _file.Shapes[_file.Nodes[node].Shape];
            Vector3[] places = shape.Places.Select(at => InPlace(node, at)).ToArray();
            bool mirrored = false;
            for (int n = node; n >= 0; n = _file.Nodes[n].Parent)
            {
                mirrored ^= _file.Nodes[n].Size.x * _file.Nodes[n].Size.y * _file.Nodes[n].Size.z < 0f;
            }
            int[] pieces = Pieces(shape);
            for (int part = 0, all = 0; part < shape.Parts.Length; part++)
            {
                int[] t = shape.Parts[part];
                bool bothSides = _file.Looks[_file.Nodes[node].Looks[part]].Kind == LookKind.Shade;
                for (int i = 0; i < t.Length; i += 3, all++)
                {
                    if (bothSides)
                    {
                        continue;
                    }
                    _corners.Add(places[t[i]]);
                    _corners.Add(places[t[mirrored ? i + 2 : i + 1]]);
                    _corners.Add(places[t[mirrored ? i + 1 : i + 2]]);
                    _nodes.Add(node);
                    _pieces.Add(_pieceCount + pieces[all]);
                    for (int k = 0; k < 3; k++)
                    {
                        _low = Vector3.Min(_low, places[t[i + k]]);
                        _high = Vector3.Max(_high, places[t[i + k]]);
                    }
                }
            }
            _pieceCount += pieces.Max() + 1;
        }

        // Triangles that share a corner belong to one piece. Gives the number of its piece for each triangle.
        private static int[] Pieces(ModelFile.Shape shape)
        {
            var first = new Dictionary<(int, int, int), int>();
            int[] same = shape.Places.Select((at, i) =>
            {
                var key = ((int)Math.Round(at.x * 5e4), (int)Math.Round(at.y * 5e4), (int)Math.Round(at.z * 5e4));
                return first.TryGetValue(key, out int have) ? have : first[key] = i;
            }).ToArray();
            int Top(int i)
            {
                while (same[i] != i)
                {
                    i = same[i] = same[same[i]];
                }
                return i;
            }
            int[] corners = shape.Parts.SelectMany(part => part).ToArray();
            for (int i = 0; i < corners.Length; i += 3)
            {
                same[Top(corners[i + 1])] = Top(corners[i]);
                same[Top(corners[i + 2])] = Top(corners[i]);
            }
            var numbers = new Dictionary<int, int>();
            return Enumerable.Range(0, corners.Length / 3).Select(i =>
            {
                int top = Top(corners[i * 3]);
                return numbers.TryGetValue(top, out int number) ? number : numbers[top] = numbers.Count;
            }).ToArray();
        }

        /// <summary>For each part of it: how much of the thing's pictures from all sides shows a back of that part.</summary>
        public IEnumerable<BackSeen> Backs(string model)
        {
            if (_nodes.Count == 0)
            {
                yield break;
            }
            int shown = 0;
            var backs = new int[_file.Nodes.Length];
            var sides = new Vector3[_file.Nodes.Length];
            var fronts = new int[_pieceCount];
            var turned = new int[_pieceCount];
            bool room = (_high - _low).y > 2.5f && (_high - _low).x > 4f;
            foreach (Vector3 way in Ways())
            {
                foreach (float along in room ? new[] { -1.8f, 0f, 1.8f } : new[] { 0f })
                {
                    Look(way, room ? new Vector3(0f, 1.3f, along) : (Vector3?)null, ref shown, backs, sides, fronts, turned);
                }
            }
            var pieceNode = new int[_pieceCount];
            for (int i = 0; i < _pieces.Count; i++)
            {
                pieceNode[_pieces[i]] = _nodes[i];
            }
            for (int node = 0; node < backs.Length; node++)
            {
                int[] wrong = Enumerable.Range(0, _pieceCount).Where(p => pieceNode[p] == node && turned[p] > 8 && turned[p] > fronts[p]).ToArray();
                if (backs[node] > 0)
                {
                    yield return new BackSeen
                    {
                        Model = model,
                        Part = _file.Nodes[node].Name,
                        Share = 100.0 * backs[node] / shown,
                        Turned = wrong.Length,
                        Where = $"from {sides[node] / backs[node]}" + (wrong.Length > 0 ? ", pieces at " + string.Join(" ", wrong.Take(4).Select(MiddleOf)) : ""),
                    };
                }
            }
        }

        private Vector3 MiddleOf(int piece)
        {
            var low = new Vector3(9e9f, 9e9f, 9e9f);
            Vector3 high = -low;
            for (int i = 0; i < _corners.Count; i++)
            {
                if (_pieces[i / 3] == piece)
                {
                    low = Vector3.Min(low, _corners[i]);
                    high = Vector3.Max(high, _corners[i]);
                }
            }
            return (low + high) / 2f;
        }

        private static IEnumerable<Vector3> Ways()
        {
            for (int i = 0; i < 27; i++)
            {
                if (i != 13)
                {
                    yield return new Vector3(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1).normalized;
                }
            }
        }

        // Draws the thing from one side without any perspective. way: from it to the eye. from: where the eyes are if they stand in it, up to 1.2 m around.
        private void Look(Vector3 way, Vector3? from, ref int shown, int[] backs, Vector3[] sides, int[] fronts, int[] turned)
        {
            Vector3 size = _high - _low;
            Vector3 across = size.x >= size.y && size.x >= size.z ? new Vector3(1f, 0f, 0f) : size.y >= size.z ? new Vector3(0f, 1f, 0f) : new Vector3(0f, 0f, 1f);
            if (Math.Abs(Vector3.Dot(across, way)) > 0.95f)
            {
                across = new Vector3(across.y, across.z, across.x);
            }
            across = (across - way * Vector3.Dot(across, way)).normalized;
            Vector3 up = Vector3.Cross(way, across);
            int count = _corners.Count;
            var x = new float[count];
            var y = new float[count];
            var near = new float[count];
            float left = float.MaxValue, right = float.MinValue, low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                x[i] = Vector3.Dot(_corners[i], across);
                y[i] = Vector3.Dot(_corners[i], up);
                near[i] = Vector3.Dot(_corners[i], way);
                left = Math.Min(left, x[i]);
                right = Math.Max(right, x[i]);
                low = Math.Min(low, y[i]);
                high = Math.Max(high, y[i]);
            }
            float start = float.MaxValue;
            if (from is { } eye)
            {
                (left, right) = (Vector3.Dot(eye, across) - 1.2f, Vector3.Dot(eye, across) + 1.2f);
                (low, high) = (Vector3.Dot(eye, up) - 1.2f, Vector3.Dot(eye, up) + 1.2f);
                start = Vector3.Dot(eye, way);
            }
            float pixel = Math.Max(Math.Max(right - left, high - low) / 200f, 0.0001f);
            int wide = Math.Max(24, (int)((right - left) / pixel)), tall = Math.Max(24, (int)((high - low) / pixel));
            float perX = wide / Math.Max(right - left, 1e-6f), perY = tall / Math.Max(high - low, 1e-6f);
            var front = new float[wide * tall];
            var back = new float[wide * tall];
            var frontOf = new int[wide * tall];
            var backOf = new int[wide * tall];
            for (int i = 0; i < front.Length; i++)
            {
                front[i] = back[i] = float.MinValue;
            }
            for (int t = 0; t < _nodes.Count; t++)
            {
                int a = t * 3, b = a + 1, c = a + 2;
                float ax = (x[a] - left) * perX - 0.5f, ay = (y[a] - low) * perY - 0.5f, bx = (x[b] - left) * perX - 0.5f, by = (y[b] - low) * perY - 0.5f,
                    cx = (x[c] - left) * perX - 0.5f, cy = (y[c] - low) * perY - 0.5f;
                float area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
                if (Math.Abs(area) < 1e-6f)
                {
                    continue;
                }
                bool isFront = area > 0f;
                float[] depth = isFront ? front : back;
                int[] of = isFront ? frontOf : backOf;
                int x0 = Math.Max(0, (int)Math.Ceiling(Math.Min(ax, Math.Min(bx, cx)))), x1 = Math.Min(wide - 1, (int)Math.Floor(Math.Max(ax, Math.Max(bx, cx))));
                int y0 = Math.Max(0, (int)Math.Ceiling(Math.Min(ay, Math.Min(by, cy)))), y1 = Math.Min(tall - 1, (int)Math.Floor(Math.Max(ay, Math.Max(by, cy))));
                for (int py = y0; py <= y1; py++)
                {
                    for (int px = x0; px <= x1; px++)
                    {
                        float u = ((bx - px) * (cy - py) - (by - py) * (cx - px)) / area, v = ((cx - px) * (ay - py) - (cy - py) * (ax - px)) / area, w = 1f - u - v;
                        if (u < -1e-4f || v < -1e-4f || w < -1e-4f)
                        {
                            continue;
                        }
                        float z = u * near[a] + v * near[b] + w * near[c];
                        int at = py * wide + px;
                        if (z > depth[at] && z < start)
                        {
                            depth[at] = z;
                            of[at] = t;
                        }
                    }
                }
            }
            for (int i = 0; i < front.Length; i++)
            {
                if (front[i] == float.MinValue && back[i] == float.MinValue)
                {
                    continue;
                }
                shown++;
                if (back[i] > front[i] + Same)
                {
                    backs[_nodes[backOf[i]]]++;
                    sides[_nodes[backOf[i]]] += way;
                    turned[_pieces[backOf[i]]]++;
                }
                else if (front[i] > float.MinValue)
                {
                    fronts[_pieces[frontOf[i]]]++;
                }
            }
        }
    }

    private static void Damaged()
    {
        byte[] good = ModelStock.Load(LeverLook.Model);
        bool Refused(byte[] data)
        {
            try
            {
                ModelFile.Read(data);
                return false;
            }
            catch (InvalidDataException)
            {
                return true;
            }
        }
        Check("an empty file is refused", Refused(new byte[0]) && Refused(null));
        Check("something else is refused", Refused(Enumerable.Repeat((byte)65, 4000).ToArray()));
        Check("half a file is refused", Refused(good.Take(4000).ToArray()));
        var wrong = (byte[])good.Clone();
        wrong[8] ^= 0xFF;
        wrong[11] = 0x7F;
        Check("a wrong length is refused", Refused(wrong));
        Check("a model that isn't there says so", Throws<FileNotFoundException>(() => ModelStock.Load("nothing")));
    }

    private static bool Throws<T>(Action action) where T : Exception
    {
        try
        {
            action();
            return false;
        }
        catch (T)
        {
            return true;
        }
    }
}
