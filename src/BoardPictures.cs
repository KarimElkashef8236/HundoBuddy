using System;
using System.Threading;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What can be drawn for the games. All of it is white, and gets its colour where it is used.</summary>
internal enum BoardPicture { Card, Bar, Hole, Disc, Ring, Cross, Rock, Paper, Scissors, Count }

/// <summary>
/// Draws the pieces and signs of the games, because HundoBuddy brings no pictures along.
///
/// Every shape is a sum: how far a point is outside its edge. Inside it is bright, right outside a glow fades away.
/// That gives edges as smooth as the picture is large, and mipmaps keep them quiet in a headset.
/// </summary>
internal static class BoardPictures
{
    private const int Size = 128;
    private const float Corner = 0.3f;  // Of a card, as a share of half the picture. Also the part that isn't stretched.
    private const float Between = 0.055f; // The dark line around a finger that lies in front of another.

    private static readonly Sprite[] Made = new Sprite[(int)BoardPicture.Count];
    private static readonly Color32[][] Drawn = new Color32[(int)BoardPicture.Count][];
    private static bool _asked;

    /// <summary>Draws them all on another thread, long before the first one is needed. Together they take a few frames' time.</summary>
    public static void Prepare()
    {
        if (_asked)
        {
            return;
        }
        _asked = true;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                for (int i = 0; i < Drawn.Length; i++)
                {
                    Volatile.Write(ref Drawn[i], Pixels((BoardPicture)i));
                }
            }
            catch (Exception)
            {
                // Then Get draws them itself.
            }
        });
    }

    private static Color32[] Pixels(BoardPicture picture)
    {
        byte[] alphas = Draw(picture, Size);
        var pixels = new Color32[alphas.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Color32(255, 255, 255, alphas[i]);
        }
        return pixels;
    }

    /// <summary>The picture, made when it is needed for the first time.</summary>
    public static Sprite Get(BoardPicture picture)
    {
        Sprite sprite = Made[(int)picture];
        if (sprite)
        {
            return sprite;
        }
        Color32[] pixels = Volatile.Read(ref Drawn[(int)picture]) ?? Pixels(picture);
        Drawn[(int)picture] = null;
        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true)
        {
            name = "HundoBuddy " + picture,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 4, // The board is mostly seen at a slant.
            hideFlags = HideFlags.HideAndDontSave,
        };
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        bool stretches = picture == BoardPicture.Card || picture == BoardPicture.Bar;
        float border = !stretches ? 0f : picture == BoardPicture.Bar ? Size * 0.5f - 1f : Size * 0.5f * (Corner + 0.12f);
        sprite = Sprite.Create(texture, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
            new Vector4(border, border, border, border));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        Made[(int)picture] = sprite;
        return sprite;
    }

    public static BoardPicture Of(HandSign sign) => sign switch
    {
        HandSign.Rock => BoardPicture.Rock,
        HandSign.Paper => BoardPicture.Paper,
        _ => BoardPicture.Scissors,
    };

    /// <summary>How solid each pixel is, row by row from the bottom left.</summary>
    internal static byte[] Draw(BoardPicture picture, int size)
    {
        var pixels = new byte[size * size];
        float pixel = 2f / size;
        for (int row = 0; row < size; row++)
        {
            for (int column = 0; column < size; column++)
            {
                float x = (column + 0.5f) * pixel - 1f, y = (row + 0.5f) * pixel - 1f;
                pixels[row * size + column] = (byte)Math.Round(255f * Mathf.Clamp01(Solid(picture, x, y, pixel)));
            }
        }
        return pixels;
    }

    private static float Solid(BoardPicture picture, float x, float y, float pixel)
    {
        float middle = Mathf.Sqrt(x * x + y * y);
        switch (picture)
        {
            case BoardPicture.Card:
                return Inside(Box(x, y, 0.94f, 0.94f, Corner), pixel);
            case BoardPicture.Bar:
                return Glow(middle - 0.3f, pixel, 0.7f);
            case BoardPicture.Hole:
                return Math.Max(Inside(Math.Abs(middle - 0.87f) - 0.035f, pixel), 0.16f * Inside(middle - 0.87f, pixel));
            case BoardPicture.Disc: // A rim, a groove, and a flat middle.
                return Math.Max(Glow(Math.Abs(middle - 0.68f) - 0.11f, pixel, 0.12f), 0.8f * Inside(middle - 0.47f, pixel));
            case BoardPicture.Ring:
                return Glow(Math.Abs(middle - 0.57f) - 0.12f, pixel, 0.2f);
            case BoardPicture.Cross:
                return Glow(Math.Min(Line(x, y, -0.52f, -0.52f, 0.52f, 0.52f), Line(x, y, -0.52f, 0.52f, 0.52f, -0.52f)) - 0.12f, pixel, 0.2f);
            case BoardPicture.Rock:
                return Rock(x, y, pixel);
            case BoardPicture.Paper:
                return Paper(x, y, pixel);
            case BoardPicture.Scissors:
                return Scissors(x, y, pixel);
            default:
                return 0f;
        }
    }

    // ---------- Hands ----------

    private static float Rock(float x, float y, float pixel)
    {
        float solid = Inside(Box(x - 0.02f, y + 0.32f, 0.52f, 0.42f, 0.2f), pixel);
        for (int finger = 0; finger < 4; finger++)
        {
            float at = -0.45f + finger * 0.31f, top = finger == 0 || finger == 3 ? 0.3f : 0.38f;
            solid = Over(solid, Line(x, y, at, -0.02f, at, top) - 0.155f, pixel);
        }
        return Over(solid, Line(x, y, -0.5f, -0.28f, 0.2f, -0.2f) - 0.15f, pixel);
    }

    private static float Paper(float x, float y, float pixel)
    {
        float solid = Inside(Box(x - 0.06f, y + 0.42f, 0.42f, 0.38f, 0.2f), pixel);
        solid = Math.Max(solid, Inside(Line(x, y, -0.2f, -0.12f, -0.36f, 0.5f) - 0.115f, pixel));
        solid = Math.Max(solid, Inside(Line(x, y, 0f, -0.1f, -0.06f, 0.74f) - 0.12f, pixel));
        solid = Math.Max(solid, Inside(Line(x, y, 0.2f, -0.1f, 0.25f, 0.68f) - 0.115f, pixel));
        solid = Math.Max(solid, Inside(Line(x, y, 0.38f, -0.2f, 0.55f, 0.44f) - 0.1f, pixel));
        return Math.Max(solid, Inside(Line(x, y, -0.2f, -0.55f, -0.68f, -0.12f) - 0.12f, pixel));
    }

    private static float Scissors(float x, float y, float pixel)
    {
        float solid = Inside(Box(x - 0.04f, y + 0.46f, 0.42f, 0.36f, 0.2f), pixel);
        solid = Math.Max(solid, Inside(Line(x, y, -0.16f, -0.2f, -0.42f, 0.7f) - 0.125f, pixel));
        solid = Math.Max(solid, Inside(Line(x, y, 0.04f, -0.2f, 0.26f, 0.72f) - 0.125f, pixel));
        solid = Over(solid, Line(x, y, 0.36f, -0.42f, 0.36f, -0.2f) - 0.115f, pixel);
        solid = Over(solid, Line(x, y, 0.12f, -0.46f, 0.12f, -0.22f) - 0.115f, pixel);
        return Over(solid, Line(x, y, -0.36f, -0.4f, 0.12f, -0.46f) - 0.12f, pixel);
    }

    // ---------- Shapes ----------

    /// <summary>1 inside, 0 outside, and in between for the one pixel on the edge.</summary>
    private static float Inside(float outside, float pixel) => Mathf.Clamp01(0.5f - outside / pixel);

    private static float Glow(float outside, float pixel, float width) =>
        Math.Max(Inside(outside, pixel), outside >= width ? 0f : 0.45f * (1f - outside / width) * (1f - outside / width));

    /// <summary>One more shape in front of the others, with a dark line around it.</summary>
    private static float Over(float solid, float outside, float pixel) =>
        Math.Max(solid * (1f - Inside(outside - Between, pixel)), Inside(outside, pixel));

    private static float Line(float x, float y, float fromX, float fromY, float toX, float toY)
    {
        float alongX = toX - fromX, alongY = toY - fromY;
        float share = Mathf.Clamp01(((x - fromX) * alongX + (y - fromY) * alongY) / (alongX * alongX + alongY * alongY));
        float offX = x - fromX - share * alongX, offY = y - fromY - share * alongY;
        return Mathf.Sqrt(offX * offX + offY * offY);
    }

    private static float Box(float x, float y, float halfWidth, float halfHeight, float corner)
    {
        float outX = Math.Abs(x) - halfWidth + corner, outY = Math.Abs(y) - halfHeight + corner;
        float farX = Math.Max(outX, 0f), farY = Math.Max(outY, 0f);
        return Mathf.Sqrt(farX * farX + farY * farY) + Math.Min(Math.Max(outX, outY), 0f) - corner;
    }
}
