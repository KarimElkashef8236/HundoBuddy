using System;
using System.IO;

namespace HundoBuddy;

/// <summary>
/// Unpacks a JPEG away from the game's own thread, ready for the graphics card.
///
/// Unity can only unpack one on the game's own thread. A picture of 1024 x 576 takes longer there than a whole frame may
/// in VR, so every picture that arrives would be felt as a stutter. This does the slow part on another thread, with
/// all the smaller sizes the graphics card wants. What is left for the game's thread is handing the finished bytes over.
///
/// It also decides what counts as a picture. A friend's picture comes from outside, and this is plain C# code: whatever
/// is wrong with the bytes, the worst that happens is that they are turned down. It only knows the simple kind of JPEG
/// that Unity writes (baseline, 8 bits, grey or colour). Anything else is turned down as well.
///
/// The memory is kept and used again, so an object of this class is for one picture at a time.
/// </summary>
internal sealed class JpegReader
{
    private const int MostTables = 4, QuickBits = 9;

    /// <summary>One of the colours: brightness, blueness or redness.</summary>
    private sealed class Part
    {
        public int Id, Wide, High, Scale, FirstCodes, OtherCodes, Last, Stride;
        public byte[] Plane = new byte[0];
    }

    /// <summary>A table of codes of 1 to 16 bits, each of which stands for one byte.</summary>
    private sealed class Codes
    {
        private readonly byte[] _quickLength = new byte[1 << QuickBits], _quickValue = new byte[1 << QuickBits];
        private readonly int[] _end = new int[17], _shift = new int[17];
        private readonly byte[] _values = new byte[256];

        public bool IsSet { get; private set; }

        public void Forget() => IsSet = false;

        public void Set(byte[] data, int at, int count)
        {
            Array.Clear(_quickLength, 0, _quickLength.Length);
            Buffer.BlockCopy(data, at + 16, _values, 0, count);
            int code = 0, index = 0;
            for (int bits = 1; bits <= 16; bits++, code <<= 1)
            {
                int here = data[at + bits - 1];
                _shift[bits] = index - code;
                if (code + here > 1 << bits)
                {
                    throw Broken();
                }
                for (int i = 0; i < here; i++, code++, index++)
                {
                    for (int rest = 0; bits <= QuickBits && rest < 1 << (QuickBits - bits); rest++)
                    {
                        int quick = (code << (QuickBits - bits)) | rest;
                        _quickLength[quick] = (byte)bits;
                        _quickValue[quick] = _values[index];
                    }
                }
                _end[bits] = code;
            }
            IsSet = true;
        }

        /// <summary>Reads the code at the start of the next 16 bits.</summary>
        public int Find(int next16, out int bits)
        {
            int quick = next16 >> (16 - QuickBits);
            bits = _quickLength[quick];
            if (bits > 0)
            {
                return _quickValue[quick];
            }
            for (bits = QuickBits + 1; bits <= 16; bits++)
            {
                int code = next16 >> (16 - bits);
                if (code < _end[bits])
                {
                    return _values[(code + _shift[bits]) & 255];
                }
            }
            throw Broken();
        }
    }

    // The order in which the 64 numbers of a block are stored: from the coarse ones to the fine ones, in a zigzag.
    private static readonly byte[] ZigZag =
    {
        0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5, 12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51, 58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
    };

    // Half the cosine of 1/16, 2/16 ... of half a turn.
    private static readonly float C1 = Wave(1), C2 = Wave(2), C3 = Wave(3), C4 = Wave(4), C5 = Wave(5), C6 = Wave(6), C7 = Wave(7);

    private readonly float[][] _scales = new float[MostTables][];
    private readonly Codes[] _first = NewCodes(), _other = NewCodes();
    private readonly Part[] _allParts = { new(), new(), new() };
    private readonly float[] _block = new float[64];

    private byte[] _data;
    private int _at, _parts, _restartEvery, _across, _down;
    private uint _hold;     // Bits that were read ahead. The next one is the highest of the lowest _bits.
    private int _bits, _madeUp;
    private bool _atMarker;

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>
    /// Four bytes a pixel, red first, the bottom row first, as Unity's RGBA32. The picture comes first, then the same at
    /// half the size and so on down to one pixel.
    /// </summary>
    public byte[] Pixels { get; private set; } = new byte[0];

    /// <summary>Unpacks a picture. False when it isn't one, isn't whole, or a side is longer than this.</summary>
    public bool Read(byte[] jpeg, int longestSide)
    {
        try
        {
            _data = jpeg;
            Unpack(longestSide);
            return true;
        }
        catch (Exception e) when (e is InvalidDataException || e is IndexOutOfRangeException || e is ArgumentException)
        {
            return false;
        }
        finally
        {
            _data = null;
        }
    }

    private static Exception Broken() => new InvalidDataException();

    private static Codes[] NewCodes() => new Codes[] { new(), new(), new(), new() };

    private static float Wave(int part) => (float)(Math.Cos(part * Math.PI / 16) / 2);

    private static void Need(bool ok)
    {
        if (!ok)
        {
            throw Broken();
        }
    }

    // ---------- The parts of the file ----------

    private void Unpack(int longestSide)
    {
        Need(_data != null && _data.Length > 4 && _data[0] == 0xFF && _data[1] == 0xD8);
        _at = 2;
        _parts = 0;
        _restartEvery = 0;
        for (int i = 0; i < MostTables; i++)
        {
            _scales[i] = null;
            _first[i].Forget();
            _other[i].Forget();
        }
        while (true)
        {
            Need(_data[_at++] == 0xFF);
            while (_data[_at] == 0xFF)
            {
                _at++;
            }
            int kind = _data[_at++];
            int end = _at + Two(_at);
            Need(end >= _at + 2 && end <= _data.Length);
            _at += 2;
            switch (kind)
            {
                case 0xC0: // Baseline.
                case 0xC1: // The same, with more tables.
                    ReadSize(end, longestSide);
                    break;
                case 0xC4:
                    ReadCodes(end);
                    break;
                case 0xDB:
                    ReadScales(end);
                    break;
                case 0xDD:
                    _restartEvery = Two(_at);
                    break;
                case 0xDA:
                    ReadScanHeader(end);
                    _at = end;
                    ReadScan();
                    Colour();
                    Shrink(Pixels, Width, Height);
                    return;
                default:
                    // Notes about the picture are skipped. Other ways of packing it aren't known here.
                    Need((kind >= 0xE0 && kind <= 0xEF) || kind == 0xFE);
                    break;
            }
            _at = end;
        }
    }

    private int Two(int at) => (_data[at] << 8) | _data[at + 1];

    private void ReadSize(int end, int longestSide)
    {
        Need(_parts == 0 && _data[_at] == 8);
        Height = Two(_at + 1);
        Width = Two(_at + 3);
        int parts = _data[_at + 5];
        Need(Height > 0 && Width > 0 && Height <= longestSide && Width <= longestSide);
        Need((parts == 1 || parts == 3) && end - _at >= 6 + 3 * parts);
        int widest = 1, highest = 1;
        for (int i = 0; i < parts; i++)
        {
            Part part = _allParts[i];
            int at = _at + 6 + 3 * i;
            part.Id = _data[at];
            part.Wide = parts == 1 ? 1 : _data[at + 1] >> 4;
            part.High = parts == 1 ? 1 : _data[at + 1] & 15;
            part.Scale = _data[at + 2];
            Need(part.Wide >= 1 && part.Wide <= 4 && part.High >= 1 && part.High <= 4 && part.Scale < MostTables);
            widest = Math.Max(widest, part.Wide);
            highest = Math.Max(highest, part.High);
        }
        _across = (Width + 8 * widest - 1) / (8 * widest);
        _down = (Height + 8 * highest - 1) / (8 * highest);
        for (int i = 0; i < parts; i++)
        {
            Part part = _allParts[i];
            Need(widest % part.Wide == 0 && highest % part.High == 0);
            part.Stride = _across * part.Wide * 8;
            part.Plane = Room(part.Plane, part.Stride * _down * part.High * 8);
        }
        _parts = parts;
    }

    private static byte[] Room(byte[] have, int size) => have.Length >= size ? have : new byte[size];

    private void ReadScales(int end)
    {
        while (_at < end)
        {
            int which = _data[_at++], wide = which >> 4;
            which &= 15;
            Need(which < MostTables && wide <= 1 && _at + 64 * (wide + 1) <= end);
            var scales = new float[64];
            for (int i = 0; i < 64; i++, _at += wide + 1)
            {
                scales[i] = wide == 1 ? Two(_at) : _data[_at];
            }
            _scales[which] = scales;
        }
    }

    private void ReadCodes(int end)
    {
        while (_at < end)
        {
            int which = _data[_at++], other = which >> 4, count = 0;
            which &= 15;
            Need(which < MostTables && other <= 1 && _at + 16 <= end);
            for (int i = 0; i < 16; i++)
            {
                count += _data[_at + i];
            }
            Need(count <= 256 && _at + 16 + count <= end);
            (other == 1 ? _other : _first)[which].Set(_data, _at, count);
            _at += 16 + count;
        }
    }

    // Only pictures that have all colours together in one go.
    private void ReadScanHeader(int end)
    {
        Need(_parts > 0 && _data[_at] == _parts && end - _at >= 4 + 2 * _parts);
        for (int i = 0; i < _parts; i++)
        {
            Part part = _allParts[i];
            int tables = _data[_at + 2 + 2 * i];
            part.FirstCodes = tables >> 4;
            part.OtherCodes = tables & 15;
            Need(_data[_at + 1 + 2 * i] == part.Id && part.FirstCodes < MostTables && part.OtherCodes < MostTables
                 && _first[part.FirstCodes].IsSet && _other[part.OtherCodes].IsSet && _scales[part.Scale] != null);
        }
        int rest = _at + 1 + 2 * _parts;
        Need(_data[rest] == 0 && _data[rest + 1] == 63 && _data[rest + 2] == 0);
    }

    // ---------- The picture's data ----------

    private void ReadScan()
    {
        Begin();
        int restart = 0;
        for (int i = 0, all = _across * _down; i < all; i++)
        {
            if (_restartEvery > 0 && i > 0 && i % _restartEvery == 0)
            {
                Need(_bits - _madeUp < 8); // Only the end of the last byte may be left over.
                while (_data[_at] == 0xFF && _data[_at + 1] == 0xFF)
                {
                    _at++;
                }
                Need(_data[_at] == 0xFF && _data[_at + 1] == 0xD0 + restart);
                _at += 2;
                restart = (restart + 1) & 7;
                Begin();
            }
            for (int p = 0; p < _parts; p++)
            {
                Part part = _allParts[p];
                for (int y = 0; y < part.High; y++)
                {
                    for (int x = 0; x < part.Wide; x++)
                    {
                        int column = i % _across * part.Wide + x, row = i / _across * part.High + y;
                        ReadBlock(part);
                        Need(_madeUp <= _bits); // Otherwise the data ended before the picture did.
                        Draw(part.Plane, row * 8 * part.Stride + column * 8, part.Stride);
                    }
                }
            }
        }
    }

    private void Begin()
    {
        _hold = 0;
        _bits = 0;
        _madeUp = 0;
        _atMarker = false;
        foreach (Part part in _allParts)
        {
            part.Last = 0;
        }
    }

    // Reads ahead until there are at least 25 bits. The data ends at the first marker. After it come made-up zeros.
    private void Fill()
    {
        while (_bits <= 24)
        {
            int next = 0;
            if (!_atMarker && _at < _data.Length && _data[_at] != 0xFF)
            {
                next = _data[_at++];
            }
            else if (!_atMarker && _at + 1 < _data.Length && _data[_at + 1] == 0)
            {
                next = 0xFF; // Written as FF 00, so that it isn't taken for a marker.
                _at += 2;
            }
            else
            {
                _atMarker = true;
                _madeUp += 8;
            }
            _hold = (_hold << 8) | (uint)next;
            _bits += 8;
        }
    }

    private int Code(Codes codes)
    {
        Fill();
        int value = codes.Find((int)(_hold >> (_bits - 16)) & 0xFFFF, out int bits);
        _bits -= bits;
        return value;
    }

    // A number of so many bits. Those that start with 0 are the negative ones.
    private int Number(int bits)
    {
        if (bits == 0)
        {
            return 0;
        }
        Fill();
        _bits -= bits;
        int value = (int)(_hold >> _bits) & ((1 << bits) - 1);
        return value >> (bits - 1) == 0 ? value - (1 << bits) + 1 : value;
    }

    private void ReadBlock(Part part)
    {
        Array.Clear(_block, 0, 64);
        float[] scales = _scales[part.Scale];
        int bits = Code(_first[part.FirstCodes]);
        Need(bits <= 11);
        part.Last += Number(bits);
        _block[0] = part.Last * scales[0];
        Codes codes = _other[part.OtherCodes];
        for (int i = 1; i < 64; i++)
        {
            int value = Code(codes), skip = value >> 4;
            bits = value & 15;
            if (bits == 0)
            {
                if (skip < 15)
                {
                    return; // The rest is zero.
                }
                i += 15;
                continue;
            }
            i += skip;
            Need(i < 64 && bits <= 10);
            _block[ZigZag[i]] = Number(bits) * scales[i];
        }
    }

    // ---------- From waves to pixels ----------

    // First down each of the eight columns, then along each row.
    private void Draw(byte[] plane, int at, int stride)
    {
        float[] b = _block;
        for (int x = 0; x < 8; x++)
        {
            Waves(b, x, 8);
        }
        for (int y = 0; y < 8; y++, at += stride)
        {
            Waves(b, y * 8, 1);
            for (int x = 0; x < 8; x++)
            {
                float value = b[y * 8 + x] + 128.5f;
                plane[at + x] = value <= 0f ? (byte)0 : value >= 255f ? (byte)255 : (byte)value;
            }
        }
    }

    // Adds up eight waves at eight places. The left and right half of each wave are the same, or the same with the sign
    // turned round, which saves half the work.
    private static void Waves(float[] b, int o, int step)
    {
        float v0 = b[o], v1 = b[o + step], v2 = b[o + 2 * step], v3 = b[o + 3 * step];
        float v4 = b[o + 4 * step], v5 = b[o + 5 * step], v6 = b[o + 6 * step], v7 = b[o + 7 * step];
        float sum = (v0 + v4) * C4, difference = (v0 - v4) * C4;
        float outer = v2 * C2 + v6 * C6, inner = v2 * C6 - v6 * C2;
        float even0 = sum + outer, even1 = difference + inner, even2 = difference - inner, even3 = sum - outer;
        float odd0 = v1 * C1 + v3 * C3 + v5 * C5 + v7 * C7;
        float odd1 = v1 * C3 - v3 * C7 - v5 * C1 - v7 * C5;
        float odd2 = v1 * C5 - v3 * C1 + v5 * C7 + v7 * C3;
        float odd3 = v1 * C7 - v3 * C5 + v5 * C3 - v7 * C1;
        b[o] = even0 + odd0;
        b[o + step] = even1 + odd1;
        b[o + 2 * step] = even2 + odd2;
        b[o + 3 * step] = even3 + odd3;
        b[o + 4 * step] = even3 - odd3;
        b[o + 5 * step] = even2 - odd2;
        b[o + 6 * step] = even1 - odd1;
        b[o + 7 * step] = even0 - odd0;
    }

    private void Colour()
    {
        int length = LengthOf(Width, Height);
        if (Pixels.Length != length)
        {
            Pixels = new byte[length];
        }
        Part grey = _allParts[0], blue = _allParts[1], red = _allParts[2];
        int widest = 1, highest = 1;
        for (int i = 0; i < _parts; i++)
        {
            widest = Math.Max(widest, _allParts[i].Wide);
            highest = Math.Max(highest, _allParts[i].High);
        }
        for (int y = 0; y < Height; y++)
        {
            int to = (Height - 1 - y) * Width * 4;
            int greyRow = y * grey.High / highest * grey.Stride;
            int blueRow = _parts == 1 ? 0 : y * blue.High / highest * blue.Stride;
            int redRow = _parts == 1 ? 0 : y * red.High / highest * red.Stride;
            for (int x = 0; x < Width; x++, to += 4)
            {
                int light = grey.Plane[greyRow + x * grey.Wide / widest];
                int b = 0, r = 0;
                if (_parts == 3)
                {
                    b = blue.Plane[blueRow + x * blue.Wide / widest] - 128;
                    r = red.Plane[redRow + x * red.Wide / widest] - 128;
                }
                // The usual weights for a JPEG, times 65536.
                Pixels[to] = Byte(light + ((91881 * r + 32768) >> 16));
                Pixels[to + 1] = Byte(light - ((22554 * b + 46802 * r + 32768) >> 16));
                Pixels[to + 2] = Byte(light + ((116130 * b + 32768) >> 16));
                Pixels[to + 3] = 255;
            }
        }
    }

    private static byte Byte(int value) => value < 0 ? (byte)0 : value > 255 ? (byte)255 : (byte)value;

    /// <summary>How many bytes a picture takes with all its smaller sizes.</summary>
    internal static int LengthOf(int width, int height)
    {
        int length = width * height * 4;
        while (width > 1 || height > 1)
        {
            width = Math.Max(1, width / 2);
            height = Math.Max(1, height / 2);
            length += width * height * 4;
        }
        return length;
    }

    /// <summary>Fills in all the smaller sizes behind the first one. Each pixel of the next one is the middle of four.</summary>
    internal static void Shrink(byte[] pixels, int width, int height)
    {
        int from = 0;
        while (width > 1 || height > 1)
        {
            int w = Math.Max(1, width / 2), h = Math.Max(1, height / 2), to = from + width * height * 4;
            int right = width > 1 ? 4 : 0, up = height > 1 ? width * 4 : 0, at = to;
            for (int y = 0; y < h; y++)
            {
                int row = from + y * 2 * width * 4;
                for (int x = 0; x < w; x++, row += 8)
                {
                    for (int c = 0; c < 4; c++, at++)
                    {
                        int sum = pixels[row + c] + pixels[row + right + c] + pixels[row + up + c] + pixels[row + up + right + c];
                        pixels[at] = (byte)((sum + 2) >> 2);
                    }
                }
            }
            from = to;
            width = w;
            height = h;
        }
    }
}
