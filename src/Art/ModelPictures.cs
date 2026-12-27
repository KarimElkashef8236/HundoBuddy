using System;
using System.IO;

namespace HundoBuddy.Art;

/// <summary>One picture, packed for the graphics card.</summary>
internal sealed class PackedPicture
{
    public int Width, Height;
    public BlockPacker.Kind Kind;
    /// <summary>Four plain bytes a pixel instead of blocks.</summary>
    public bool IsWhole;
    /// <summary>Whether its numbers are colours as a screen shows them. Relief and shine aren't.</summary>
    public bool IsScreenColour;
    public byte[] Bytes;
}

/// <summary>
/// Turns the pictures that were made in Blender (colour, metal, roughness, hollows, relief) into those that the game's own
/// shader wants: what it scatters, what it mirrors with how sharp that is, and relief. For one thread at a time, and never
/// the game's own: a large picture takes a good part of a second.
/// </summary>
internal sealed class ModelPictures
{
    /// <summary>What everything that isn't metal mirrors when looked at straight on.</summary>
    internal const float Plain = 0.04f;

    /// <summary>
    /// How much of its colour metal scatters all the same. Real metal scatters nothing, but it needs bright surroundings to
    /// mirror, and the pictures of its surroundings that the game has are dark. With much more, brass looks like cream.
    /// </summary>
    private const float MetalScatters = 0.2f;

    /// <summary>What the shader's _Shininess is set to. Most of the game's things lie between 6 and 7.</summary>
    internal const float Sharpest = 6.5f;

    private static readonly float[] Linear = new float[256];
    private static readonly byte[] Screen = new byte[4097];

    private readonly JpegReader _reader = new();
    private readonly BlockPacker _packer = new();

    static ModelPictures()
    {
        for (int i = 0; i < 256; i++)
        {
            double v = i / 255.0;
            Linear[i] = (float)(v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4));
        }
        for (int i = 0; i <= 4096; i++)
        {
            double v = i / 4096.0;
            Screen[i] = (byte)(255.0 * (v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055) + 0.5);
        }
    }

    /// <summary>A picture as plain pixels, four bytes each, from the bottom row up.</summary>
    internal sealed class Pixels
    {
        public int Width, Height;
        public byte[] Bytes;
    }

    public Pixels Unpack(ModelFile file, string name)
    {
        ModelFile.Picture picture = file.Find(name);
        if (picture == null)
        {
            return null;
        }
        if (picture.At < 0 || picture.Length < 0 || picture.At > file.Data.Length - picture.Length)
        {
            throw new InvalidDataException("A picture of a model lies outside its file.");
        }
        var jpeg = new byte[picture.Length];
        Buffer.BlockCopy(file.Data, picture.At, jpeg, 0, jpeg.Length);
        if (!_reader.Read(jpeg, Math.Max(picture.Width, picture.Height)))
        {
            throw new InvalidDataException("A picture of a model can't be read: " + name);
        }
        var pixels = new byte[JpegReader.LengthOf(_reader.Width, _reader.Height)]; // With room for the smaller sizes.
        Buffer.BlockCopy(_reader.Pixels, 0, pixels, 0, pixels.Length);
        return new Pixels { Width = _reader.Width, Height = _reader.Height, Bytes = pixels };
    }

    /// <summary>What it scatters: the colour, only a little of it where it is metal, and darker in the hollows.</summary>
    public PackedPicture Scattered(Pixels colour, Pixels data, float hollows)
    {
        byte[] made = colour.Bytes;
        for (int y = 0, at = 0; data != null && y < colour.Height; y++)
        {
            for (int x = 0; x < colour.Width; x++, at += 4)
            {
                Sample(data, x, y, colour.Width, colour.Height, out float metal, out _, out float open);
                float share = (1f - metal * (1f - MetalScatters)) * (1f - hollows * (1f - open));
                made[at] = ToScreen(Linear[made[at]] * share);
                made[at + 1] = ToScreen(Linear[made[at + 1]] * share);
                made[at + 2] = ToScreen(Linear[made[at + 2]] * share);
            }
        }
        return Pack(made, colour.Width, colour.Height, BlockPacker.Kind.Colour, true);
    }

    /// <summary>What it mirrors, as large as the data picture, and in alpha how sharply.</summary>
    /// <param name="colour">As it came out of the file, before <see cref="Scattered"/> changed it.</param>
    /// <param name="plain">What it mirrors where it isn't metal.</param>
    /// <param name="sharpest">What the shader's _Shininess will be.</param>
    public PackedPicture Mirrored(Pixels colour, Pixels data, float hollows, float plain = Plain, float sharpest = Sharpest)
    {
        var made = new byte[JpegReader.LengthOf(data.Width, data.Height)];
        int stepX = Math.Max(1, colour.Width / data.Width), stepY = Math.Max(1, colour.Height / data.Height);
        for (int y = 0, at = 0; y < data.Height; y++)
        {
            for (int x = 0; x < data.Width; x++, at += 4)
            {
                float r = 0, g = 0, b = 0;
                for (int k = 0; k < stepX * stepY; k++)
                {
                    int from = ((y * stepY + k / stepX) * colour.Width + x * stepX + k % stepX) * 4;
                    r += Linear[colour.Bytes[from]];
                    g += Linear[colour.Bytes[from + 1]];
                    b += Linear[colour.Bytes[from + 2]];
                }
                float metal = data.Bytes[at] / 255f, share = metal / (stepX * stepY), rest = plain * (1f - metal);
                float open = 1f - hollows * (1f - data.Bytes[at + 2] / 255f);
                made[at] = ToScreen((rest + r * share) * open);
                made[at + 1] = ToScreen((rest + g * share) * open);
                made[at + 2] = ToScreen((rest + b * share) * open);
                made[at + 3] = Gloss(data.Bytes[at + 1] / 255f, sharpest);
            }
        }
        return Pack(made, data.Width, data.Height, BlockPacker.Kind.ColourAndAlpha, true);
    }

    /// <summary>Relief, the way Unity keeps it: sideways in alpha and upwards in green, which are kept the finest.</summary>
    public PackedPicture Relief(Pixels relief)
    {
        byte[] made = relief.Bytes;
        for (int at = 0, end = relief.Width * relief.Height * 4; at < end; at += 4)
        {
            made[at + 3] = made[at];
            made[at] = 255;
            made[at + 2] = 255;
        }
        return Pack(made, relief.Width, relief.Height, BlockPacker.Kind.ColourAndAlpha, false);
    }

    /// <summary>A picture that is shown as it is: glow, or light that was worked out beforehand.</summary>
    public PackedPicture AsItIs(Pixels picture) => Pack(picture.Bytes, picture.Width, picture.Height, BlockPacker.Kind.Colour, true);

    /// <summary>
    /// The light that falls on something: in red on what it scatters, in green on what it mirrors. Not packed any smaller,
    /// because soft light over a large smooth cloth would show steps.
    /// </summary>
    /// <param name="open">How open each place is, half as wide or as wide. What lies deep in a corner mirrors nothing. Null: green is as red.</param>
    public PackedPicture Light(Pixels picture, Pixels open)
    {
        if (open != null)
        {
            int step = picture.Width / open.Width;
            if (step is not (1 or 2) || open.Width * step != picture.Width || open.Height * step != picture.Height)
            {
                throw new InvalidDataException("Two pictures of light don't fit together.");
            }
            for (int y = 0, at = 0; y < picture.Height; y++)
            {
                for (int x = 0; x < picture.Width; x++, at += 4)
                {
                    picture.Bytes[at + 1] = open.Bytes[(y / step * open.Width + x / step) * 4];
                }
            }
        }
        JpegReader.Shrink(picture.Bytes, picture.Width, picture.Height);
        return new PackedPicture { Width = picture.Width, Height = picture.Height, IsWhole = true, IsScreenColour = true, Bytes = picture.Bytes };
    }

    /// <summary>Shade over something: black, and in alpha how much of it.</summary>
    public PackedPicture Shade(Pixels picture)
    {
        byte[] made = picture.Bytes;
        for (int at = 0, end = picture.Width * picture.Height * 4; at < end; at += 4)
        {
            made[at + 3] = made[at];
            made[at] = made[at + 1] = made[at + 2] = 0;
        }
        return Pack(made, picture.Width, picture.Height, BlockPacker.Kind.ColourAndAlpha, true);
    }

    /// <summary>
    /// How sharply the game's shader has to mirror for this roughness. It counts in steps of blur from 7 down to 0, each of
    /// which doubles the sharpness, and squares the number from the picture first.
    /// </summary>
    internal static byte Gloss(float roughness, float sharpest = Sharpest)
    {
        double a = Math.Max(roughness * roughness, 0.01), sharpness = 2 / (a * a) - 2;
        double steps = sharpness <= 2 ? 0 : Math.Min((Math.Log(sharpness, 2) - 1) / (sharpest - 1), 1);
        return (byte)((1 - Math.Sqrt(1 - steps)) * 255 + 0.5);
    }

    private PackedPicture Pack(byte[] pixels, int width, int height, BlockPacker.Kind kind, bool isScreenColour)
    {
        JpegReader.Shrink(pixels, width, height);
        return new PackedPicture { Width = width, Height = height, Kind = kind, IsScreenColour = isScreenColour, Bytes = _packer.Pack(pixels, width, height, kind) };
    }

    private static byte ToScreen(float v) => Screen[v >= 1f ? 4096 : v <= 0f ? 0 : (int)(v * 4096f + 0.5f)];

    // The data picture is smaller than the colours. Between its pixels it has to change smoothly.
    private static void Sample(Pixels data, int x, int y, int width, int height, out float metal, out float rough, out float open)
    {
        float u = Math.Max(0f, (x + 0.5f) * data.Width / width - 0.5f), v = Math.Max(0f, (y + 0.5f) * data.Height / height - 0.5f);
        int x0 = (int)u, y0 = (int)v, x1 = Math.Min(x0 + 1, data.Width - 1), y1 = Math.Min(y0 + 1, data.Height - 1);
        float right = u - x0, up = v - y0;
        float a = (1f - right) * (1f - up) / 255f, b = right * (1f - up) / 255f, c = (1f - right) * up / 255f, d = right * up / 255f;
        byte[] raw = data.Bytes;
        int p = (y0 * data.Width + x0) * 4, q = (y0 * data.Width + x1) * 4, r = (y1 * data.Width + x0) * 4, s = (y1 * data.Width + x1) * 4;
        metal = raw[p] * a + raw[q] * b + raw[r] * c + raw[s] * d;
        rough = raw[p + 1] * a + raw[q + 1] * b + raw[r + 1] * c + raw[s + 1] * d;
        open = raw[p + 2] * a + raw[q + 2] * b + raw[r + 2] * c + raw[s + 2] * d;
    }
}
