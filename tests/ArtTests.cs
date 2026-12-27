using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
