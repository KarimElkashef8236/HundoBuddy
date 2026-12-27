using System;

namespace HundoBuddy.Art;

/// <summary>
/// Packs pictures the way graphics cards keep them: blocks of 4 x 4 pixels in 8 or 16 bytes (BC1, BC3 and BC5; Unity calls
/// the first two DXT1 and DXT5). That takes a quarter to an eighth of the memory, which a card that also streams to a headset
/// can use well. Unity could do it, too, but only on the game's own thread, where it would be felt.
///
/// An object of this class is for one thread at a time.
/// </summary>
internal sealed class BlockPacker
{
    private readonly float[] _r = new float[16], _g = new float[16], _b = new float[16];
    private readonly int[] _pick = new int[16], _best = new int[16];

    /// <summary>Bytes of a picture with all its smaller sizes down to one pixel.</summary>
    public static int LengthOf(int width, int height, int blockBytes)
    {
        int sum = 0;
        while (true)
        {
            sum += (width + 3) / 4 * ((height + 3) / 4) * blockBytes;
            if (width == 1 && height == 1)
            {
                return sum;
            }
            width = Math.Max(1, width / 2);
            height = Math.Max(1, height / 2);
        }
    }

    /// <summary>What goes into the blocks.</summary>
    internal enum Kind
    {
        Colour,         // BC1, 8 bytes.
        ColourAndAlpha, // BC3, 16 bytes.
        TwoNumbers,     // BC5, 16 bytes: red and green, each as fine as alpha.
    }

    public static int BlockBytes(Kind kind) => kind == Kind.Colour ? 8 : 16;

    /// <param name="pixels">Four bytes a pixel, the picture first and then each time half the size, down to one pixel.</param>
    public byte[] Pack(byte[] pixels, int width, int height, Kind kind)
    {
        int size = BlockBytes(kind), from = 0, to = 0;
        var packed = new byte[LengthOf(width, height, size)];
        while (true)
        {
            for (int y = 0; y < height; y += 4)
            {
                for (int x = 0; x < width; x += 4, to += size)
                {
                    if (kind == Kind.TwoNumbers)
                    {
                        Number(pixels, from, width, height, x, y, 0, packed, to);
                        Number(pixels, from, width, height, x, y, 1, packed, to + 8);
                        continue;
                    }
                    if (kind == Kind.ColourAndAlpha)
                    {
                        Number(pixels, from, width, height, x, y, 3, packed, to);
                    }
                    Load(pixels, from, width, height, x, y);
                    Colours(packed, kind == Kind.ColourAndAlpha ? to + 8 : to);
                }
            }
            if (width == 1 && height == 1)
            {
                return packed;
            }
            from += width * height * 4;
            width = Math.Max(1, width / 2);
            height = Math.Max(1, height / 2);
        }
    }

    // The 16 pixels of a block. At the rim of a picture smaller than a block the last ones count again.
    private void Load(byte[] pixels, int from, int width, int height, int x, int y)
    {
        for (int k = 0, dy = 0; dy < 4; dy++)
        {
            int row = from + Math.Min(y + dy, height - 1) * width * 4;
            for (int dx = 0; dx < 4; dx++, k++)
            {
                int at = row + Math.Min(x + dx, width - 1) * 4;
                _r[k] = pixels[at];
                _g[k] = pixels[at + 1];
                _b[k] = pixels[at + 2];
            }
        }
    }

    // Two colours, and for each pixel which of four steps between them it is.
    private void Colours(byte[] packed, int to)
    {
        float mr = 0, mg = 0, mb = 0;
        for (int i = 0; i < 16; i++)
        {
            mr += _r[i];
            mg += _g[i];
            mb += _b[i];
        }
        mr /= 16;
        mg /= 16;
        mb /= 16;
        // The line through the colours along which they differ most.
        float rr = 0, rg = 0, rb = 0, gg = 0, gb = 0, bb = 0;
        for (int i = 0; i < 16; i++)
        {
            float r = _r[i] - mr, g = _g[i] - mg, b = _b[i] - mb;
            rr += r * r;
            rg += r * g;
            rb += r * b;
            gg += g * g;
            gb += g * b;
            bb += b * b;
        }
        float ax = rr, ay = rg, az = rb;
        if (gg > rr && gg >= bb)
        {
            ax = rg;
            ay = gg;
            az = gb;
        }
        else if (bb > rr && bb > gg)
        {
            ax = rb;
            ay = gb;
            az = bb;
        }
        for (int k = 0; k < 4; k++)
        {
            float nx = rr * ax + rg * ay + rb * az, ny = rg * ax + gg * ay + gb * az, nz = rb * ax + gb * ay + bb * az;
            float most = Math.Max(Math.Abs(nx), Math.Max(Math.Abs(ny), Math.Abs(nz)));
            if (most < 1e-6f)
            {
                break;
            }
            ax = nx / most;
            ay = ny / most;
            az = nz / most;
        }
        float length = ax * ax + ay * ay + az * az, low = 0, high = 0;
        if (length > 1e-9f)
        {
            for (int i = 0; i < 16; i++)
            {
                float t = ((_r[i] - mr) * ax + (_g[i] - mg) * ay + (_b[i] - mb) * az) / length;
                low = Math.Min(low, t);
                high = Math.Max(high, t);
            }
        }
        // A little inside the outermost ones, which are rarely hit exactly anyway.
        float inset = (high - low) / 32f;
        low += inset;
        high -= inset;
        int first = Pack565(mr + ax * high, mg + ay * high, mb + az * high), second = Pack565(mr + ax * low, mg + ay * low, mb + az * low);
        float error = Pick(first, second);
        Array.Copy(_pick, _best, 16);
        if (first != second && Better(out int newFirst, out int newSecond) && (newFirst != first || newSecond != second))
        {
            float now = Pick(newFirst, newSecond);
            if (now < error)
            {
                first = newFirst;
                second = newSecond;
                Array.Copy(_pick, _best, 16);
            }
        }
        Write(packed, to, first, second);
    }

    private static readonly float[] ShareOfFirst = { 1f, 0f, 2f / 3f, 1f / 3f };

    // The two colours that fit the picked steps best.
    private bool Better(out int first, out int second)
    {
        float aa = 0, ab = 0, bb = 0, ar = 0, ag = 0, ab2 = 0, br = 0, bg = 0, bb2 = 0;
        for (int i = 0; i < 16; i++)
        {
            float a = ShareOfFirst[_best[i]], b = 1f - a;
            aa += a * a;
            ab += a * b;
            bb += b * b;
            ar += a * _r[i];
            ag += a * _g[i];
            ab2 += a * _b[i];
            br += b * _r[i];
            bg += b * _g[i];
            bb2 += b * _b[i];
        }
        float det = aa * bb - ab * ab;
        first = second = 0;
        if (Math.Abs(det) < 1e-4f)
        {
            return false;
        }
        first = Pack565((ar * bb - br * ab) / det, (ag * bb - bg * ab) / det, (ab2 * bb - bb2 * ab) / det);
        second = Pack565((br * aa - ar * ab) / det, (bg * aa - ag * ab) / det, (bb2 * aa - ab2 * ab) / det);
        return true;
    }

    // Picks the nearest of the four steps for each pixel. Returns how wrong that is.
    private float Pick(int first, int second)
    {
        Unpack565(first, out float r0, out float g0, out float b0);
        Unpack565(second, out float r1, out float g1, out float b1);
        float dr = r0 - r1, dg = g0 - g1, db = b0 - b1, length = dr * dr + dg * dg + db * db, error = 0;
        for (int i = 0; i < 16; i++)
        {
            float r = _r[i] - r1, g = _g[i] - g1, b = _b[i] - b1;
            float t = length > 0f ? (r * dr + g * dg + b * db) / length : 0f;
            int step = t >= 5f / 6f ? 3 : t >= 0.5f ? 2 : t >= 1f / 6f ? 1 : 0; // Thirds of the way from the second to the first.
            float part = step / 3f;
            r -= dr * part;
            g -= dg * part;
            b -= db * part;
            error += r * r + g * g + b * b;
            _pick[i] = step == 3 ? 0 : step == 0 ? 1 : step == 2 ? 2 : 3;
        }
        return error;
    }

    private void Write(byte[] packed, int to, int first, int second)
    {
        // The larger number has to come first, or the card takes it for the kind with three steps.
        bool isTurned = first < second;
        if (isTurned)
        {
            (first, second) = (second, first);
        }
        uint picks = 0;
        for (int i = 15; i >= 0; i--)
        {
            int pick = first == second ? 0 : isTurned ? _best[i] ^ 1 : _best[i];
            picks = (picks << 2) | (uint)pick;
        }
        packed[to] = (byte)first;
        packed[to + 1] = (byte)(first >> 8);
        packed[to + 2] = (byte)second;
        packed[to + 3] = (byte)(second >> 8);
        packed[to + 4] = (byte)picks;
        packed[to + 5] = (byte)(picks >> 8);
        packed[to + 6] = (byte)(picks >> 16);
        packed[to + 7] = (byte)(picks >> 24);
    }

    private static int Pack565(float r, float g, float b) => (Part(r, 31) << 11) | (Part(g, 63) << 5) | Part(b, 31);

    private static int Part(float v, int most)
    {
        int n = (int)(v * most / 255f + 0.5f);
        return n < 0 ? 0 : n > most ? most : n;
    }

    internal static void Unpack565(int c, out float r, out float g, out float b)
    {
        int x = (c >> 11) & 31, y = (c >> 5) & 63, z = c & 31;
        r = (x << 3) | (x >> 2);
        g = (y << 2) | (y >> 4);
        b = (z << 3) | (z >> 2);
    }

    // One number a pixel: the largest, the smallest, and six steps between them.
    private static void Number(byte[] pixels, int from, int width, int height, int x, int y, int which, byte[] packed, int to)
    {
        int low = 255, high = 0;
        for (int dy = 0; dy < 4; dy++)
        {
            int row = from + Math.Min(y + dy, height - 1) * width * 4 + which;
            for (int dx = 0; dx < 4; dx++)
            {
                int v = pixels[row + Math.Min(x + dx, width - 1) * 4];
                low = Math.Min(low, v);
                high = Math.Max(high, v);
            }
        }
        packed[to] = (byte)high;
        packed[to + 1] = (byte)low;
        int span = high - low;
        ulong picks = 0;
        if (span > 0)
        {
            for (int k = 0; k < 16; k++)
            {
                int v = pixels[from + (Math.Min(y + k / 4, height - 1) * width + Math.Min(x + k % 4, width - 1)) * 4 + which];
                int step = ((high - v) * 14 + span) / (2 * span); // 0: the largest. 7: the smallest.
                int code = step == 0 ? 0 : step == 7 ? 1 : step + 1;
                picks |= (ulong)code << (3 * k);
            }
        }
        for (int i = 0; i < 6; i++)
        {
            packed[to + 2 + i] = (byte)(picks >> (8 * i));
        }
    }
}
