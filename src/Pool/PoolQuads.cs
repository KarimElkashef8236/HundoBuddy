using System;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>What a flat mark looks like. One small picture has all of them side by side.</summary>
internal enum PoolMark : byte
{
    /// <summary>A shadow: dark in the middle, soft towards its rim.</summary>
    Soft,
    /// <summary>A disc with a clean edge, a ring, a thin ring, and a line with soft sides.</summary>
    Disc, Ring, Thin, Line,
}

/// <summary>
/// Many flat marks that are drawn at once: shadows, lines, rings. Each has a fixed place in the list, so whoever draws
/// changes only his own. Later ones cover earlier ones. The arrays are made once.
/// </summary>
internal sealed class PoolQuads
{
    internal const int Kinds = 5, CellEdge = 128;

    // The hole of a ring, as a share of its radius.
    internal const float RingHole = 0.80f, ThinHole = 0.93f;

    // Free room around each mark in its cell, as a share of the cell: the smaller versions of the picture mix neighbours.
    private const float Margin = 0.0625f;

    public readonly Vector3[] Corners;
    public readonly Color[] Colors;
    public readonly Vector2[] Spots;
    public readonly int[] Order;
    private readonly bool[] _isOn;
    private readonly PoolMark[] _marks;

    public PoolQuads(int count)
    {
        Corners = new Vector3[4 * count];
        Colors = new Color[4 * count];
        Spots = new Vector2[4 * count];
        Order = new int[6 * count];
        _isOn = new bool[count];
        _marks = new PoolMark[count];
        for (int i = 0; i < count; i++)
        {
            for (int k = 0; k < 6; k++)
            {
                Order[6 * i + k] = 4 * i + (k < 3 ? k : k == 3 ? 0 : k - 2); // 0 1 2 and 0 2 3.
            }
        }
    }

    public int Count => _isOn.Length;

    /// <summary>Something has changed since this was last set to false.</summary>
    public bool IsNew { get; set; } = true;

    public bool IsOn(int quad) => _isOn[quad];

    public void Off(int quad)
    {
        if (!_isOn[quad])
        {
            return;
        }
        _isOn[quad] = false;
        IsNew = true;
        for (int i = 4 * quad; i < 4 * quad + 4; i++)
        {
            Corners[i] = Vector3.zero; // Without any size it isn't drawn.
        }
    }

    public void Off(int from, int count)
    {
        for (int i = from; i < from + count; i++)
        {
            Off(i);
        }
    }

    /// <summary>A mark between four corners: lower left, upper left, upper right, lower right.</summary>
    /// <param name="light">As an amount of light, see TennisShape.Lit.</param>
    public void Set(int quad, Vector3 a, Vector3 b, Vector3 c, Vector3 d, PoolMark mark, Color light)
    {
        int at = 4 * quad;
        if (_isOn[quad] && _marks[quad] == mark && Corners[at] == a && Corners[at + 1] == b && Corners[at + 2] == c && Corners[at + 3] == d
            && Colors[at] == light)
        {
            return; // Nothing has moved, so nothing is sent to the graphics card.
        }
        _marks[quad] = mark;
        Corners[at] = a;
        Corners[at + 1] = b;
        Corners[at + 2] = c;
        Corners[at + 3] = d;
        Colors[at] = Colors[at + 1] = Colors[at + 2] = Colors[at + 3] = light;
        float left = ((int)mark + Margin) / Kinds, right = ((int)mark + 1f - Margin) / Kinds, low = Margin, high = 1f - Margin;
        if (mark == PoolMark.Line)
        {
            left = right = ((int)mark + 0.5f) / Kinds; // It is the same all along.
        }
        Spots[at] = new Vector2(left, low);
        Spots[at + 1] = new Vector2(left, high);
        Spots[at + 2] = new Vector2(right, high);
        Spots[at + 3] = new Vector2(right, low);
        _isOn[quad] = true;
        IsNew = true;
    }

    /// <summary>Round and flat over the cloth, in the axes of the table.</summary>
    public void Flat(int quad, V3 at, double radius, PoolMark mark, Color light)
    {
        Vector3 middle = PoolAxes.ToUnity(at);
        float r = (float)radius;
        Set(quad, middle + new Vector3(-r, 0f, -r), middle + new Vector3(-r, 0f, r), middle + new Vector3(r, 0f, r), middle
            + new Vector3(r, 0f, -r), mark, light);
    }

    /// <summary>A line over the cloth. One without a length isn't drawn.</summary>
    public void Strip(int quad, V3 from, V3 to, double width, Color light)
    {
        double x = to.x - from.x, y = to.y - from.y, length = Math.Sqrt(x * x + y * y);
        if (!(length > 1e-4))
        {
            Off(quad);
            return;
        }
        var aside = PoolAxes.ToUnity(new V3(-y, x, 0) * (0.5 * width / length));
        Vector3 a = PoolAxes.ToUnity(from), b = PoolAxes.ToUnity(to);
        Set(quad, a - aside, a + aside, b + aside, b - aside, PoolMark.Line, light);
    }

    /// <summary>Round, facing somebody.</summary>
    /// <param name="right">Half as wide as it is, and the same for <paramref name="up"/>.</param>
    public void Facing(int quad, Vector3 middle, Vector3 right, Vector3 up, PoolMark mark, Color light) =>
        Set(quad, middle - right - up, middle - right + up, middle + right + up, middle + right - up, mark, light);

    // ---------- The picture ----------

    /// <summary>White, and how much of it. The marks stand side by side in the order of <see cref="PoolMark"/>.</summary>
    internal static Color32[] Paint()
    {
        var pixels = new Color32[Kinds * CellEdge * CellEdge];
        const float Reach = CellEdge * (0.5f - Margin); // From the middle of a cell to the edge of a mark.
        for (int y = 0; y < CellEdge; y++)
        {
            for (int x = 0; x < Kinds * CellEdge; x++)
            {
                float across = x % CellEdge + 0.5f - CellEdge / 2f, up = y + 0.5f - CellEdge / 2f;
                float far = Mathf.Sqrt(across * across + up * up), share = far / Reach;
                float all = (PoolMark)(x / CellEdge) switch
                {
                    PoolMark.Soft => Softly(1f - share),
                    PoolMark.Disc => Reach - far,
                    PoolMark.Ring => Mathf.Min(Reach - far, far - RingHole * Reach),
                    PoolMark.Thin => Mathf.Min(Reach - far, far - ThinHole * Reach),
                    _ => (Reach - Math.Abs(up)) / 8f,
                };
                pixels[y * Kinds * CellEdge + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(all)));
            }
        }
        return pixels;
    }

    private static float Softly(float inwards)
    {
        float share = Mathf.Clamp01(inwards * 1.35f);
        return share * share * (3f - 2f * share);
    }
}
