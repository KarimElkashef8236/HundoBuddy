using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace HundoBuddy.Art;

/// <summary>
/// The recorded sounds from the art folder, unpacked. Written by art/kit/sounds.py, which also says what is where in the
/// file. Pure, so it can be read on any thread and in the tests.
/// </summary>
internal sealed class SoundFile
{
    /// <summary>One sound in a few versions, one ear each, from -1 to 1, at <see cref="Rate"/>.</summary>
    internal sealed class Kind
    {
        public string Name;
        public float Near; // Metres. Up to here it isn't quieter.
        public float[][] Versions;
    }

    internal const int Rate = 48000;
    private const int Block = 64, MostSamples = 10 * Rate;

    public Kind[] Kinds;

    /// <summary>The one inside this plugin.</summary>
    public static SoundFile Load()
    {
        using Stream stream = typeof(SoundFile).Assembly.GetManifestResourceStream("HundoBuddy.sounds.hbs");
        if (stream == null)
        {
            throw new FileNotFoundException("the sounds aren't part of this HundoBuddy.");
        }
        return Read(stream);
    }

    public static SoundFile Read(Stream stream)
    {
        var mark = new byte[4];
        Fill(stream, mark);
        if (Encoding.ASCII.GetString(mark) != "HBS1")
        {
            throw new InvalidDataException("this isn't a file with sounds.");
        }
        using var unpacked = new DeflateStream(stream, CompressionMode.Decompress);
        using var read = new BinaryReader(unpacked, Encoding.ASCII);
        var file = new SoundFile { Kinds = new Kind[read.ReadByte()] };
        var isHalf = new bool[file.Kinds.Length];
        var checks = new uint[file.Kinds.Length][];
        for (int i = 0; i < file.Kinds.Length; i++)
        {
            var kind = new Kind { Name = Encoding.ASCII.GetString(read.ReadBytes(read.ReadByte())) };
            isHalf[i] = read.ReadByte() == 24;
            kind.Near = read.ReadByte() / 10f;
            kind.Versions = new float[read.ReadByte()][];
            checks[i] = new uint[kind.Versions.Length];
            for (int k = 0; k < kind.Versions.Length; k++)
            {
                uint length = read.ReadUInt32();
                if (length == 0 || length > MostSamples)
                {
                    throw new InvalidDataException($"the sound {kind.Name} can't be that long.");
                }
                kind.Versions[k] = new float[length];
                checks[i][k] = read.ReadUInt32();
            }
            file.Kinds[i] = kind;
        }
        for (int i = 0; i < file.Kinds.Length; i++)
        {
            Kind kind = file.Kinds[i];
            for (int k = 0; k < kind.Versions.Length; k++)
            {
                if (Unpack(unpacked, kind.Versions[k]) != checks[i][k])
                {
                    throw new InvalidDataException($"the sound {kind.Name} is damaged.");
                }
                kind.Versions[k] = isHalf[i] ? Doubled(kind.Versions[k]) : kind.Versions[k];
            }
        }
        return file;
    }

    /// <summary>A kind by its name, or null.</summary>
    public Kind Find(string name) => Array.Find(Kinds, kind => kind.Name == name);

    /// <summary>
    /// Each sample is what the last ones let one expect, plus so many steps. How large a step is and how it is expected
    /// is said once for every 64 of them, so quiet parts are as clean as loud ones.
    /// </summary>
    /// <returns>A sum over all samples, to compare with that of whoever packed them.</returns>
    private static uint Unpack(Stream from, float[] samples)
    {
        int blocks = (samples.Length + Block - 1) / Block, last = 0, before = 0;
        var heads = new byte[blocks];
        var body = new byte[blocks * Block];
        Fill(from, heads);
        Fill(from, body);
        uint sum = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            int head = heads[i / Block], order = head >> 6, step = StepOf(head & 63);
            int expected = order == 0 ? 0 : order == 1 ? last : 2 * last - before;
            int value = Math.Max(short.MinValue, Math.Min(short.MaxValue, expected + (sbyte)body[i] * step));
            before = last;
            last = value;
            samples[i] = value / 32767f;
            sum = unchecked(sum * 31 + (ushort)value);
        }
        return sum;
    }

    /// <summary>1, 1, 2, 3, 4, 6, 8, 12 and so on.</summary>
    private static int StepOf(int index) => ((2 + (index & 1)) << (index >> 1)) / 2;

    private static void Fill(Stream from, byte[] all)
    {
        for (int have = 0, got; have < all.Length; have += got)
        {
            got = from.Read(all, have, all.Length - have);
            if (got == 0)
            {
                throw new EndOfStreamException("it ends too early.");
            }
        }
    }

    private const int Reach = 16;
    private static readonly double[] Between = MakeBetween();

    /// <summary>
    /// Twice as many samples a second. The mixer would only draw straight lines between them, which adds a hiss that the
    /// recording doesn't have.
    /// </summary>
    internal static float[] Doubled(float[] samples)
    {
        var made = new float[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            double middle = 0;
            for (int k = 0; k < Reach; k++)
            {
                double left = i - k >= 0 ? samples[i - k] : 0, right = i + 1 + k < samples.Length ? samples[i + 1 + k] : 0;
                middle += Between[k] * (left + right);
            }
            made[2 * i] = samples[i];
            made[2 * i + 1] = i == samples.Length - 1 ? 0f : (float)middle; // It has to end in silence.
        }
        return made;
    }

    private static double[] MakeBetween()
    {
        var made = new double[Reach];
        for (int k = 0; k < Reach; k++)
        {
            double away = k + 0.5, fades = Math.Cos(Math.PI * away / (2 * Reach + 1));
            made[k] = Math.Sin(Math.PI * away) / (Math.PI * away) * fades * fades;
        }
        return made;
    }
}
