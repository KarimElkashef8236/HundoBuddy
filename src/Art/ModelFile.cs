using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

namespace HundoBuddy.Art;

/// <summary>How the light falls on something.</summary>
internal enum LookKind : byte
{
    /// <summary>Lit by the place it stands in, like the game's own things.</summary>
    Lit = 0,
    /// <summary>Shines by itself, and what is behind it shows through.</summary>
    Shines = 1,
    /// <summary>Clear, with reflections.</summary>
    Glass = 2,
    /// <summary>Its picture holds the finished light: rooms that were lit in Blender.</summary>
    Finished = 3,
    /// <summary>Only darkens what lies under it, as much as its picture says: the shadow of a table on the floor.</summary>
    Shade = 4,
}

/// <summary>
/// One model from the art folder, unpacked: shapes, how they hang together, and pictures that are still packed. Written by
/// art/kit/pack.py. Pure, so it can be read on any thread and in the tests.
/// </summary>
internal sealed class ModelFile
{
    /// <summary>A picture, still a JPEG, somewhere in <see cref="Data"/>.</summary>
    internal sealed class Picture
    {
        public string Name;
        public int Width, Height, At, Length;
    }

    internal sealed class Look
    {
        public string Name, Set;
        public LookKind Kind;
        public Color Color;
        /// <summary>Factors: reflections, relief, glow. Hollows: how much darker the picture's hollows make it.</summary>
        public float Shine, Bumps, Glow, Hollows;
        public bool HasHoles;
        /// <summary>
        /// The picture of the light that falls on it, laid over it with the second set of coordinates. Empty: none. A star
        /// in it stands for the name of the light, so that one room can be lit in several ways.
        /// </summary>
        public string Light = "";
        /// <summary>What it mirrors where it isn't metal, how much of that only shows at its rim, and how sharp it gets at most.</summary>
        public float Mirrors = ModelPictures.Plain, Rim = 0.2f, Sharpest = ModelPictures.Sharpest;
    }

    internal sealed class Shape
    {
        public string Name;
        public Vector3 Low, Size;
        public Vector3[] Places, Normals;
        public Vector4[] Tangents;
        public Vector2[] Uvs;
        public Vector2[] LightUvs; // Or null.
        public Color32[] Tints; // Or null.
        public int[][] Parts;   // Triangles, one list for each look of the node that shows it.
    }

    internal sealed class Node
    {
        public string Name;
        public int Parent, Shape;
        public Vector3 Place, Size;
        public Quaternion Turn;
        public int[] Looks;
    }

    private const int HeadAt = 12, Most = 64 * 1024 * 1024;

    public byte[] Data { get; private set; }
    public Picture[] Pictures { get; private set; }
    public Look[] Looks { get; private set; }
    public Shape[] Shapes { get; private set; }
    public Node[] Nodes { get; private set; }

    public Picture Find(string name) => Array.Find(Pictures, picture => picture.Name == name);

    /// <summary>Throws InvalidDataException when it isn't such a file.</summary>
    public static ModelFile Read(byte[] data)
    {
        string mark = data == null || data.Length < HeadAt ? "" : Encoding.ASCII.GetString(data, 0, 4);
        if (mark != "HBA1" && mark != "HBA2")
        {
            throw new InvalidDataException("Not a model of HundoBuddy.");
        }
        int packed = BitConverter.ToInt32(data, 4), length = BitConverter.ToInt32(data, 8);
        if (packed < 0 || packed > data.Length - HeadAt || length < 0 || length > Most)
        {
            throw new InvalidDataException("A model of HundoBuddy is damaged.");
        }
        var head = new byte[length];
        using (var unpack = new DeflateStream(new MemoryStream(data, HeadAt, packed), CompressionMode.Decompress))
        {
            for (int have = 0, got; have < length; have += got)
            {
                got = unpack.Read(head, have, length - have);
                if (got == 0)
                {
                    throw new InvalidDataException("A model of HundoBuddy ends too early.");
                }
            }
        }
        var file = new ModelFile { Data = data };
        file.ReadHead(new Reader(head), HeadAt + packed, mark == "HBA2");
        return file;
    }

    /// <param name="hasLight">Written since rooms and tables have a light of their own.</param>
    private void ReadHead(Reader head, int picturesAt, bool hasLight)
    {
        Pictures = new Picture[head.Byte()];
        for (int i = 0; i < Pictures.Length; i++)
        {
            Pictures[i] = new Picture { Name = head.Text(), Width = head.Short(), Height = head.Short(), At = picturesAt + head.Int(), Length = head.Int() };
        }
        Looks = new Look[head.Byte()];
        for (int i = 0; i < Looks.Length; i++)
        {
            Looks[i] = new Look
            {
                Name = head.Text(), Kind = (LookKind)head.Byte(), Set = head.Text(),
                Color = new Color(head.Float(), head.Float(), head.Float(), head.Float()),
                Shine = head.Float(), Bumps = head.Float(), Glow = head.Float(), Hollows = head.Float(), HasHoles = head.Byte() != 0,
            };
            if (hasLight)
            {
                Looks[i].Light = head.Text();
                Looks[i].Mirrors = head.Float();
                Looks[i].Rim = head.Float();
                Looks[i].Sharpest = head.Float();
            }
        }
        Shapes = new Shape[head.Short()];
        for (int i = 0; i < Shapes.Length; i++)
        {
            Shapes[i] = ReadShape(head, i > 0 ? Shapes[i - 1] : null);
        }
        Nodes = new Node[head.Short()];
        for (int i = 0; i < Nodes.Length; i++)
        {
            var node = new Node { Name = head.Text(), Parent = (short)head.Short(), Place = head.Vector() };
            node.Turn = new Quaternion(head.Float(), head.Float(), head.Float(), head.Float());
            node.Size = head.Vector();
            node.Shape = (short)head.Short();
            node.Looks = new int[head.Byte()];
            for (int k = 0; k < node.Looks.Length; k++)
            {
                node.Looks[k] = head.Byte();
            }
            Nodes[i] = node;
        }
    }

    /// <param name="before">The shape before it. The same thing in another pose shares its picture coordinates and its triangles.</param>
    private static Shape ReadShape(Reader head, Shape before)
    {
        var shape = new Shape { Name = head.Text() };
        int count = head.Int(), kind = head.Byte();
        shape.Low = head.Vector();
        shape.Size = head.Vector();
        var uvLow = new Vector2(head.Float(), head.Float());
        var uvSize = new Vector2(head.Float(), head.Float());
        bool isLit = (kind & 4) != 0, isAlike = (kind & 8) != 0;
        if (isAlike && (before == null || before.Places.Length != count))
        {
            throw new InvalidDataException("A shape in a model of HundoBuddy has lost the one it was made from.");
        }
        Vector2 lightLow = isLit ? new Vector2(head.Float(), head.Float()) : default, lightSize = isLit ? new Vector2(head.Float(), head.Float()) : default;
        ushort[] x = head.Column(count), y = head.Column(count), z = head.Column(count);
        ushort[] u = isAlike ? null : head.Column(count), v = isAlike ? null : head.Column(count);
        ushort[] lightU = isLit ? head.Column(count) : null, lightV = isLit ? head.Column(count) : null;
        ushort[] normalX = head.Column(count), normalY = head.Column(count), tangentX = head.Column(count), tangentY = head.Column(count);
        int signs = head.Skip(count), tints = (kind & 1) != 0 ? head.Skip(count * 4) : -1;
        shape.Places = new Vector3[count];
        shape.Normals = new Vector3[count];
        shape.Tangents = new Vector4[count];
        shape.Uvs = isAlike ? before.Uvs : new Vector2[count];
        shape.LightUvs = isLit ? new Vector2[count] : null;
        shape.Tints = tints >= 0 ? new Color32[count] : null;
        for (int i = 0; i < count; i++)
        {
            shape.Places[i] = new Vector3(shape.Low.x + shape.Size.x * x[i] / 65535f, shape.Low.y + shape.Size.y * y[i] / 65535f, shape.Low.z + shape.Size.z * z[i] / 65535f);
            if (!isAlike)
            {
                shape.Uvs[i] = new Vector2(uvLow.x + uvSize.x * u[i] / 65535f, uvLow.y + uvSize.y * v[i] / 65535f);
            }
            if (isLit)
            {
                shape.LightUvs[i] = new Vector2(lightLow.x + lightSize.x * lightU[i] / 65535f, lightLow.y + lightSize.y * lightV[i] / 65535f);
            }
            shape.Normals[i] = Direction((short)normalX[i], (short)normalY[i]);
            Vector3 along = Direction((short)tangentX[i], (short)tangentY[i]);
            shape.Tangents[i] = new Vector4(along.x, along.y, along.z, head.Data[signs + i] != 0 ? 1f : -1f);
            if (tints >= 0)
            {
                byte[] raw = head.Data;
                shape.Tints[i] = new Color32(raw[tints + i], raw[tints + count + i], raw[tints + 2 * count + i], raw[tints + 3 * count + i]);
            }
        }
        if (isAlike)
        {
            shape.Parts = before.Parts;
            return shape;
        }
        shape.Parts = new int[head.Byte()][];
        for (int i = 0; i < shape.Parts.Length; i++)
        {
            shape.Parts[i] = head.Triangles(count);
        }
        return shape;
    }

    /// <summary>A direction that was folded into two numbers: the eight sides of an octahedron laid flat.</summary>
    internal static Vector3 Direction(short a, short b)
    {
        float x = a / 32767f, y = b / 32767f, z = 1f - Math.Abs(x) - Math.Abs(y);
        if (z < 0f)
        {
            float kept = x;
            x = (1f - Math.Abs(y)) * (kept >= 0f ? 1f : -1f);
            y = (1f - Math.Abs(kept)) * (y >= 0f ? 1f : -1f);
        }
        float length = (float)Math.Sqrt(x * x + y * y + z * z);
        return new Vector3(x / length, y / length, z / length);
    }

    /// <summary>Reads the unpacked head from front to back.</summary>
    private sealed class Reader
    {
        public readonly byte[] Data;
        private int _at;

        public Reader(byte[] data) => Data = data;

        public int Skip(int count)
        {
            int at = _at;
            if (count < 0 || count > Data.Length - at)
            {
                throw new InvalidDataException("A model of HundoBuddy ends too early.");
            }
            _at += count;
            return at;
        }

        public int Byte() => Data[Skip(1)];

        public int Short()
        {
            int at = Skip(2);
            return Data[at] | (Data[at + 1] << 8);
        }

        public int Int() => BitConverter.ToInt32(Data, Skip(4));

        public float Float() => BitConverter.ToSingle(Data, Skip(4));

        public Vector3 Vector() => new(Float(), Float(), Float());

        public string Text()
        {
            int length = Byte();
            return Encoding.UTF8.GetString(Data, Skip(length), length);
        }

        /// <summary>Numbers of 16 bits, each as the step from the one before: first all low bytes, then all high ones.</summary>
        public ushort[] Column(int count)
        {
            int low = Skip(count), high = Skip(count);
            var made = new ushort[count];
            ushort last = 0;
            for (int i = 0; i < count; i++)
            {
                last += (ushort)(Data[low + i] | (Data[high + i] << 8));
                made[i] = last;
            }
            return made;
        }

        public int[] Triangles(int corners)
        {
            int count = Int(), a = Skip(count), b = Skip(count), c = Skip(count), d = Skip(count), last = 0;
            var made = new int[count];
            for (int i = 0; i < count; i++)
            {
                uint step = Data[a + i] | ((uint)Data[b + i] << 8) | ((uint)Data[c + i] << 16) | ((uint)Data[d + i] << 24);
                last += (int)(step >> 1) ^ -(int)(step & 1);
                if (last < 0 || last >= corners)
                {
                    throw new InvalidDataException("A model of HundoBuddy points to a corner that isn't there.");
                }
                made[i] = last;
            }
            return made;
        }
    }
}
