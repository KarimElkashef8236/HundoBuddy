using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using HundoBuddy.Art;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>The light of the games room: the file it comes in, what each ball mirrors, and light painted onto things.</summary>
internal static class HallLightTests
{
    public static void Run()
    {
        Reading();
        Skewed();
        Painted();
        Shades();
        ReadBefore();
        Check("the same lamps paint the same light wherever the table stands", HallLight.PaintedBy("pool") == "pool"
            && HallLight.PaintedBy("pool-dark") == "pool" && HallLight.PaintedBy("tennis-ship") == "tennis");
    }

    /// <summary>A small light: every side has its own colour, and the smaller sizes are darker.</summary>
    private static byte[] Made(int edge, Func<int, int, byte> channel, byte size = 136)
    {
        int pixels = 0;
        for (int e = edge; e > 0; e >>= 1)
        {
            pixels += 6 * e * e;
        }
        var raw = new byte[pixels * 4];
        for (int c = 0; c < 4; c++)
        {
            for (int i = 0, e = edge; e > 0; e >>= 1)
            {
                for (int side = 0; side < 6; side++)
                {
                    for (int k = 0; k < e * e; k++, i++)
                    {
                        raw[c * pixels + i] = c == 3 ? size : channel(c, side);
                    }
                }
            }
        }
        var packed = new MemoryStream();
        using (var pack = new DeflateStream(packed, CompressionLevel.Optimal, true))
        {
            pack.Write(raw, 0, raw.Length);
        }
        var file = new MemoryStream();
        var writer = new BinaryWriter(file);
        writer.Write(new[] { 'H', 'B', 'S', '1' });
        writer.Write(edge);
        for (int i = 0; i < 30; i++)
        {
            writer.Write((float)i);
        }
        writer.Write((int)packed.Length);
        writer.Write(packed.ToArray());
        return file.ToArray();
    }

    private static bool Refused(byte[] data)
    {
        try
        {
            HallSky.Read(data);
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    private static void Reading()
    {
        byte[] data = Made(8, (c, side) => (byte)(c == 0 ? side * 10 : c == 1 ? 7 : 200));
        HallSky sky = HallSky.Read(data);
        Check("a light has all its sizes", sky.Edge == 8 && sky.Pictures.Length == 4 && sky.Pictures[0][5].Length == 64 && sky.Pictures[3][0].Length == 1);
        Check("and its sides in order", Enumerable.Range(0, 6).All(side => sky.Pictures.All(size => size[side].All(c => c.r == side * 10 && c.g == 7 && c.b == 200))));
        Check("its first numbers are the colour of the lamps, then nine for each side", sky.Tint == new Vector3(0, 1, 2) && sky.Sides[0] == new Vector3(3, 4, 5) && sky.Sides[8] == new Vector3(27, 28, 29));
        Check("a lamp can be much brighter than white", HallSky.Read(Made(2, (_, _) => 255, 140)).Pictures[0][0][0].r == 255 * 16);
        Check("a broken light is refused", Refused(null) && Refused(new byte[3]) && Refused(data.Take(data.Length - 20).ToArray()) && Refused(Made(8, (_, _) => 1).Select((b, i) => i == 4 ? (byte)7 : b).ToArray()));
    }

    /// <summary>A light that will be needed soon is read on another thread, and whoever needs it always gets it.</summary>
    private static void ReadBefore()
    {
        byte[] data = Made(4, (c, side) => (byte)(c * 40 + side));
        using var gate = new ManualResetEventSlim(true);
        int read = 0, here = Thread.CurrentThread.ManagedThreadId;
        var readers = new ConcurrentQueue<int>();
        bool isBroken = false;
        var skies = new HallSkies(name =>
        {
            readers.Enqueue(Thread.CurrentThread.ManagedThreadId);
            Interlocked.Increment(ref read);
            gate.Wait(5000);
            return Volatile.Read(ref isBroken) ? throw new FileNotFoundException(name) : HallSky.Read(data);
        });
        bool Comes(string name) => SpinWait.SpinUntil(() => skies.IsRead(name), 5000);
        bool IsWhole(HallSky sky) => sky?.Pictures != null && sky.Edge == 4;

        skies.Want("a");
        skies.Want("a");
        Check("a light that is wanted is read once, on another thread", Comes("a") && read == 1 && readers.All(thread => thread != here));
        Check("and whoever needs it has nothing left to read", IsWhole(skies.Take("a")) && read == 1);
        skies.Want("a");
        Check("one that has been used isn't read again beforehand", skies.IsRead("a") && read == 1);
        Check("but it can be had again", IsWhole(skies.Take("a")) && read == 2);

        Check("without a word before it is read when it is needed", IsWhole(skies.Take("b")) && read == 3);
        skies.Want("b");
        Check("and then nobody wants it any more", skies.IsRead("b") && read == 3);

        gate.Reset();
        skies.Want("c");
        Check("one can ask whether it is there without waiting", !skies.IsRead("c"));
        SpinWait.SpinUntil(() => Volatile.Read(ref read) == 4, 5000);
        var soon = new Timer(_ => gate.Set(), null, 50, Timeout.Infinite);
        Check("whoever comes too early waits for the rest of it, and it isn't read twice", IsWhole(skies.Take("c")) && read == 4);
        soon.Dispose();

        isBroken = true;
        skies.Want("d");
        Check("one that can't be read keeps nobody waiting", Comes("d"));
        isBroken = false;
        Check("and it is tried once more when it is needed", IsWhole(skies.Take("d")) && read == 6);
        isBroken = true;
        skies.Want("e");
        bool isTold = false;
        try
        {
            skies.Take("e");
        }
        catch (FileNotFoundException)
        {
            isTold = true;
        }
        Check("a light that isn't there says so", isTold);
    }

    // The shader turns a direction with the rows of the matrix.
    private static Vector3 Looked(Matrix4x4 m, Vector3 d) => new(
        m.m00 * d.x + m.m10 * d.y + m.m20 * d.z, m.m01 * d.x + m.m11 * d.y + m.m21 * d.z, m.m02 * d.x + m.m12 * d.y + m.m22 * d.z);

    private static void Skewed()
    {
        const float high = 1.05f;
        var lamps = new[] { new Vector3(0f, high, 0f), new Vector3(0.2f, high, 0.7f), new Vector3(-0.1f, high, -0.9f) };
        bool isRight = true;
        foreach (Vector3 ball in new[] { Vector3.zero, new Vector3(0.5f, 0f, 1.1f), new Vector3(-0.8f, 0f, -1.7f), new Vector3(0.3f, 0.2f, 0.4f) })
        {
            Matrix4x4 skew = HallLight.Skew(ball, high);
            foreach (Vector3 lamp in lamps)
            {
                // The ball sees the lamp there; the picture was taken from the middle and holds it here.
                Vector3 found = Looked(skew, lamp - ball).normalized;
                Vector3 there = new Vector3(lamp.x, high - ball.y, lamp.z).normalized;
                isRight &= (found - there).magnitude < 1e-5f;
            }
        }
        Check("a ball mirrors every lamp where it hangs, wherever the ball lies", isRight);
        Check("straight to the side nothing changes", (Looked(HallLight.Skew(new Vector3(1f, 0f, 1f), high), Vector3.right) - Vector3.right).magnitude < 1e-6f);
        Check("a ball that flies up to the lamps gives no wild numbers", Math.Abs(HallLight.Skew(new Vector3(1f, high, 0f), high).m10) <= 10.01f);
    }

    private static ModelPictures.Pixels Grey(int size, Func<int, int, byte> at)
    {
        var made = new ModelPictures.Pixels { Width = size, Height = size, Bytes = new byte[JpegLength(size)] };
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int i = (y * size + x) * 4;
                made.Bytes[i] = made.Bytes[i + 1] = made.Bytes[i + 2] = at(x, y);
                made.Bytes[i + 3] = 255;
            }
        }
        return made;
    }

    private static int JpegLength(int size) => HundoBuddy.JpegReader.LengthOf(size, size);

    private static void Painted()
    {
        var pictures = new ModelPictures();
        PackedPicture made = pictures.Light(Grey(8, (x, _) => (byte)(x * 20)), Grey(4, (x, y) => (byte)(x * 10 + y)));
        Check("painted light keeps how bright it is in red", made.IsWhole && made.Bytes[4 * 5] == 100);
        Check("and takes how open a place is from the smaller picture", made.Bytes[(6 * 8 + 5) * 4 + 1] == 23);
        Check("without that picture both are the same", pictures.Light(Grey(8, (x, _) => (byte)(x * 20)), null).Bytes[4 * 5 + 1] == 100);
        Check("pictures of other shapes don't go together", Fails(() => pictures.Light(Grey(8, (_, _) => 1), Grey(3, (_, _) => 1))));
    }

    private static bool Fails(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    private static void Shades()
    {
        foreach (string name in ArtTests.Names().Where(name => name.StartsWith(ArtTests.LightStart)))
        {
            HallSky sky = HallSky.Read(ModelStock.Load(name));
            Check($"{name}: bright, but not blinding", sky.Pictures[0].SelectMany(side => side).Max(c => Math.Max(c.r, Math.Max(c.g, c.b))) is > 0.3f and < 500f);
            bool isLit = true;
            foreach (Vector3 way in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back, new Vector3(0.577f, 0.577f, 0.577f), new Vector3(0.577f, -0.577f, -0.577f) })
            {
                Vector3 light = From(sky.Sides, way);
                isLit &= light.x >= 0f && light.y >= 0f && light.z >= 0f && light.x < 3f;
            }
            Check($"{name}: light from every side, and nowhere less than none", isLit);
        }
    }

    // As the shader puts the nine numbers together.
    private static Vector3 From(Vector3[] s, Vector3 n) => s[0] + s[1] * n.y + s[2] * n.z + s[3] * n.x + s[4] * (n.x * n.y) + s[5] * (n.y * n.z) + s[7] * (n.x * n.z)
        + s[6] * (3f * n.z * n.z - 1f) + s[8] * (n.x * n.x - n.y * n.y);
}
