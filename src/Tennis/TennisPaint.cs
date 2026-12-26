using System;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// The two textures at the table, painted in code: the table's top with its lines, and the net.
/// Plain numbers only, so they are painted on another thread and can be looked at in a test.
/// </summary>
internal static class TennisPaint
{
    /// <summary>The top of a table, and how high the net is above it. Metres.</summary>
    internal const float Long = 2.74f, Wide = 1.525f, NetHeight = 0.1525f;

    internal const int TopWidth = 2048, TopHeight = 1140, NetWidth = 64, NetRows = 1024;

    /// <summary>One mesh of the net is this wide. The texture shows one and is repeated.</summary>
    internal const float Cell = 0.0125f;

    internal const float Band = 0.015f;

    private const float RimLine = 0.020f, MiddleLine = 0.003f;

    private static readonly Color Top = new(0.062f, 0.245f, 0.325f), Line = new(0.89f, 0.93f, 0.94f);
    private static readonly Color Thread = new(0.46f, 0.57f, 0.61f), Tape = new(0.90f, 0.93f, 0.94f);

    /// <summary>The top. Its width goes along the table, from A's end to B's.</summary>
    public static Color32[] TableTop()
    {
        var pixels = new Color32[TopWidth * TopHeight];
        float size = Long / TopWidth, high = Wide / TopHeight;
        var lineAt = new float[TopWidth];
        var lightAt = new float[TopWidth];
        for (int x = 0; x < TopWidth; x++)
        {
            float along = (x + 0.5f) * size;
            float fromEnd = Math.Min(along, Long - along), fromNet = Math.Abs(along - Long / 2f);
            lineAt[x] = Cover(RimLine - fromEnd, size);
            // Calm and even, only a little darker towards the ends. Close to the net lies a soft shade of it.
            float share = fromNet / (Long / 2f);
            lightAt[x] = (1.06f - 0.16f * share * share) * (1f - 0.30f * (float)Math.Exp(-fromNet / 0.018f));
        }
        uint chance = 2463534242;
        for (int y = 0; y < TopHeight; y++)
        {
            float across = (y + 0.5f) * high;
            float fromSide = Math.Min(across, Wide - across), fromMiddle = Math.Abs(across - Wide / 2f);
            float line = Math.Max(Cover(RimLine - fromSide, high), Cover(MiddleLine / 2f - fromMiddle, high));
            float share = fromMiddle / (Wide / 2f), light = 1f - 0.10f * share * share;
            for (int x = 0; x < TopWidth; x++)
            {
                chance ^= chance << 13;
                chance ^= chance >> 17;
                chance ^= chance << 5;
                // The grain is so fine that you hardly see it, but without it the soft shades would show steps.
                float grain = ((chance & 1023) - 511.5f) * (1f / 511.5f);
                float cover = Math.Max(line, lineAt[x]), shade = light * lightAt[x] * (1f + 0.035f * grain) * 255f;
                float white = (0.96f + 0.04f * light) * (1f + 0.008f * grain) * 255f;
                pixels[y * TopWidth + x] = new Color32(
                    Byte(Top.r * shade + (Line.r * white - Top.r * shade) * cover + 0.5f * grain),
                    Byte(Top.g * shade + (Line.g * white - Top.g * shade) * cover),
                    Byte(Top.b * shade + (Line.b * white - Top.b * shade) * cover), 255);
            }
        }
        return pixels;
    }

    /// <summary>One mesh of the net in width, all of it in height: a cord below, threads, and the white band on top.</summary>
    public static Color32[] Net()
    {
        var pixels = new Color32[NetWidth * NetRows];
        const float Thick = 0.0014f, Cord = 0.0022f;
        float size = Cell / NetWidth, high = NetHeight / NetRows;
        for (int y = 0; y < NetRows; y++)
        {
            float up = (y + 0.5f) * high, toBand = NetHeight - Band - up;
            float band = Cover(-toBand, high);
            // The rows of meshes hang down from the band, so the last one below may be cut off.
            float row = toBand - (float)Math.Floor(toBand / Cell) * Cell;
            float across = Math.Max(Cover(Thick / 2f - Math.Min(row, Cell - row), high), Cover(Cord - up, high));
            // The band is folded over: a little darker at its lower edge, with a seam.
            float fold = Math.Min(Math.Max(-toBand / Band, 0f), 1f);
            float light = 0.80f + 0.20f * Math.Min(1f, fold * 3f) - 0.10f * (float)Math.Exp(-Square((fold - 0.16f) / 0.03f));
            for (int x = 0; x < NetWidth; x++)
            {
                float along = (x + 0.5f) * size;
                float thread = Math.Max(across, Cover(Thick / 2f - Math.Min(along, Cell - along), size));
                float alpha = Math.Max(band, thread * 0.85f);
                pixels[y * NetWidth + x] = new Color32(
                    Byte((Thread.r + (Tape.r * light - Thread.r) * band) * 255f),
                    Byte((Thread.g + (Tape.g * light - Thread.g) * band) * 255f),
                    Byte((Thread.b + (Tape.b * light - Thread.b) * band) * 255f), Byte(alpha * 255f));
            }
        }
        return pixels;
    }

    /// <summary>A white disc or ring with a smooth edge.</summary>
    /// <param name="hole">How much of its width is empty in the middle, 0 to 1.</param>
    public static Color32[] Disc(int size, float hole)
    {
        var pixels = new Color32[size * size];
        float middle = size / 2f, radius = middle - 1f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - middle, dy = y + 0.5f - middle, from = (float)Math.Sqrt(dx * dx + dy * dy);
                float alpha = Math.Min(Cover(radius - from, 1f), hole > 0f ? Cover(from - hole * radius, 1f) : 1f);
                pixels[y * size + x] = new Color32(255, 255, 255, Byte(alpha * 255f));
            }
        }
        return pixels;
    }

    /// <summary>How much of a pixel is covered, when its middle is this deep inside a line.</summary>
    private static float Cover(float inside, float pixel) => Math.Min(Math.Max(inside / pixel + 0.5f, 0f), 1f);

    private static float Square(float a) => a * a;

    private static byte Byte(float value) => (byte)Math.Min(Math.Max(value + 0.5f, 0f), 255f);
}
