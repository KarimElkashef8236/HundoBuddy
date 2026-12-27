using System;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// The shape of a ball, and where each ball lies in the one picture that all of them share (art/models/ballpaint.py paints
/// it and says the same sums). A ball's axes as in Unity: its number looks along +z, and the top of the number is at +y.
/// The two halves share a piece of the picture: the back is the front, turned half round x, so there is a number on both.
///
/// Pure numbers, for balls that a model has painted and for plain ones that have to do until it is loaded.
/// </summary>
internal sealed class PoolBallShape
{
    /// <summary>Where a ball is in the picture, as shares of it.</summary>
    internal readonly struct Cell
    {
        public readonly float U, V, R;

        public Cell(double u, double v, double r)
        {
            U = (float)(u / Size);
            V = (float)(v / Size);
            R = (float)(r / Size);
        }
    }

    private const int Rings = 14, Sectors = 48;
    private const double Size = 2048, Room = 237, Large = 226, Small = 32;

    /// <summary>As shares of the radius: half of the stripe, the white disc with the number, and the ink on it.</summary>
    private const float Stripe = 0.56f, Disc = 0.345f, Ink = 0.17f;

    /// <summary>The numbers of the pictures: 1 to 15 are the balls of pool.</summary>
    internal const int CueBall = 0, CaromWhite = 16, CaromYellow = 17, White = 18, EnglishRed = 19, EnglishYellow = 20, EnglishBlack = 21,
        Red = 22, Yellow = 23, Green = 24, Brown = 25, Blue = 26, Pink = 27, Black = 28, CaromRed = 29, Pictures = 30;

    private static readonly Color Ivory = Of(0xF2ECDB), Dark = Of(0x121215), Dot = Of(0xB3151F);

    private static readonly Color[] Colours =
    {
        Of(0xF4F0E4), Of(0xEFB310), Of(0x17388F), Of(0xC41A25), Of(0x46257A), Of(0xE8641A), Of(0x0D6237), Of(0x6B1A26), Of(0x111114),
        Of(0xEFB310), Of(0x17388F), Of(0xC41A25), Of(0x46257A), Of(0xE8641A), Of(0x0D6237), Of(0x6B1A26), // The same again, as stripes.
        Of(0xF4F0E4), Of(0xEDC01A), Of(0xF4F0E4), Of(0xBB1826), Of(0xF0B818), Of(0x121214),
        Of(0xA00E19), Of(0xEDC01A), Of(0x07573A), Of(0x693415), Of(0x1857A6), Of(0xE88A9F), Of(0x0E0E11), Of(0xB4121C),
    };

    private readonly int _picture;

    public readonly Vector3[] Places, Normals;
    public readonly Vector4[] Tangents;
    public readonly Vector2[] Uvs;
    public readonly Color[] Paint;
    public readonly int[] Order;

    private static Color Of(int seen) => new Color32((byte)(seen >> 16), (byte)(seen >> 8), (byte)seen, 255);

    /// <summary>The colour that one would call it by, as one sees it.</summary>
    public static Color ColourOf(int picture) => Colours[picture];

    public static bool IsStriped(int picture) => picture is >= 9 and <= 15;

    /// <summary>Whether one can see it turn. One of a single colour looks the same from all sides.</summary>
    public static bool HasMarks(int picture) => picture <= 15;

    /// <summary>
    /// Which picture a ball has. The cue ball always has its red dots: on a white one nobody sees which way it spins, and
    /// that is half of the game.
    /// </summary>
    public static int PictureOf(BallSet set, int ball) => set switch
    {
        BallSet.Blackball => ball == PoolBalls.Cue ? CueBall : ball < PoolBalls.Eight ? EnglishRed : ball == PoolBalls.Eight ? PoolBalls.Eight
            : EnglishYellow,
        BallSet.Snooker => ball == PoolBalls.Cue ? CueBall : ball < PoolBalls.FirstColour ? Red : Yellow + (ball - PoolBalls.FirstColour),
        BallSet.Carom => ball == 0 ? CaromWhite : ball == 1 ? CaromYellow : CaromRed,
        _ => ball,
    };

    /// <summary>The balls that a set has, one bit each.</summary>
    public static uint BallsOf(BallSet set) => set switch
    {
        BallSet.Snooker => PoolBalls.Bit(PoolBalls.Cue) | PoolBalls.Reds | PoolBalls.Colours,
        BallSet.Carom => 7,
        _ => 0xFFFF,
    };

    public static Cell CellOf(int picture)
    {
        const double Step = (Size - 2 * Room) / 3, Rise = (Size - 2 * Room) / 4;
        if (picture < White)
        {
            // Rows of 4, 3, 4, 3 and 4. The cue ball comes after the fifteen.
            int left = picture == CueBall ? 15 : picture < CaromWhite ? picture - 1 : picture, row = 0;
            for (; left >= (row % 2 == 0 ? 4 : 3); row++)
            {
                left -= row % 2 == 0 ? 4 : 3;
            }
            return new Cell(Room + (left + (row % 2 == 0 ? 0 : 0.5)) * Step, Size - Room - row * Rise, Large);
        }
        // Those of one colour are small and lie at both ends of the short rows.
        int small = picture - White, side = small / 3 % 2;
        return new Cell(side == 0 ? 100 : Size - 100, Size - Room - (1 + 2 * (small / 6)) * Rise + (1 - small % 3) * 104, Small);
    }

    /// <summary>Where a point of a ball is in the picture. A point on the edge between the halves belongs to both.</summary>
    /// <param name="way">From the middle of the ball, one long, in its own axes.</param>
    internal static Vector2 SpotOf(in Cell cell, Vector3 way, bool isBack)
    {
        float y = isBack ? -way.y : way.y, z = isBack ? -way.z : way.z, share = cell.R / Mathf.Sqrt(1f + Mathf.Max(0f, z));
        return new Vector2(cell.U - way.x * share, cell.V + y * share);
    }

    /// <summary>The colour of a point as one sees it, without the picture.</summary>
    internal static Color PaintAt(int picture, Vector3 way)
    {
        Color own = Colours[picture];
        if (picture == CueBall)
        {
            float far = Mathf.Max(Math.Abs(way.x), Mathf.Max(Math.Abs(way.y), Math.Abs(way.z)));
            return far > 0.985f ? Dot : own; // Six dots, a little larger than the painted ones, because there are few corners.
        }
        if (picture is < 1 or > 15)
        {
            return own;
        }
        float aside = way.x * way.x + way.y * way.y;
        return aside < Ink * Ink ? Dark : aside < Disc * Disc || IsStriped(picture) && Math.Abs(way.y) > Stripe ? Ivory : own;
    }

    /// <param name="radius">In metres.</param>
    public PoolBallShape(int picture, float radius)
    {
        const int Wide = Sectors + 1, Half = (Rings + 1) * Wide;
        _picture = picture;
        Places = new Vector3[2 * Half];
        Normals = new Vector3[2 * Half];
        Tangents = new Vector4[2 * Half];
        Uvs = new Vector2[2 * Half];
        Paint = new Color[2 * Half];
        Order = new int[2 * Rings * Sectors * 6];
        Cell cell = CellOf(picture);
        int at = 0, next = 0;
        for (int half = 0; half < 2; half++)
        {
            int start = at;
            for (int ring = 0; ring <= Rings; ring++)
            {
                double down = Math.PI / 2 * ring / Rings;
                for (int sector = 0; sector <= Sectors; sector++, at++)
                {
                    double around = 2 * Math.PI * sector / Sectors;
                    var way = new Vector3((float)(-Math.Sin(down) * Math.Cos(around)), (float)(Math.Sin(down) * Math.Sin(around)),
                        (float)Math.Cos(down));
                    var right = new Vector3((float)(-Math.Cos(down) * Math.Cos(around)), (float)(Math.Cos(down) * Math.Sin(around)),
                        (float)-Math.Sin(down));
                    if (half == 1)
                    {
                        way = new Vector3(way.x, -way.y, -way.z);
                        right = new Vector3(right.x, -right.y, -right.z);
                    }
                    Places[at] = way * radius;
                    Normals[at] = way;
                    Tangents[at] = new Vector4(right.x, right.y, right.z, 1f);
                    Uvs[at] = SpotOf(cell, way, half == 1);
                    Paint[at] = PaintAt(picture, way);
                }
            }
            for (int ring = 0; ring < Rings; ring++)
            {
                for (int sector = 0; sector < Sectors; sector++)
                {
                    int a = start + ring * Wide + sector, b = a + Wide;
                    // The first ring is a point, so one of its two triangles has no size and is harmless.
                    Order[next++] = a;
                    Order[next++] = b + 1;
                    Order[next++] = b;
                    Order[next++] = a;
                    Order[next++] = a + 1;
                    Order[next++] = b + 1;
                }
            }
        }
    }

    public Mesh ToMesh(string name, bool isPainted)
    {
        var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = Places;
        if (isPainted)
        {
            mesh.normals = Normals;
            mesh.tangents = Tangents;
            mesh.uv = Uvs;
        }
        else
        {
            mesh.colors = PlainColours();
        }
        mesh.triangles = Order;
        return mesh;
    }

    /// <summary>
    /// For a ball without a picture, as amounts of light. If one can see it turn, its light and shadow are in the shell
    /// around it. If not, they are in it, and then it is never turned.
    /// </summary>
    internal Color[] PlainColours()
    {
        var light = new Color[Paint.Length];
        for (int i = 0; i < light.Length; i++)
        {
            light[i] = TennisShape.Lit(Paint[i]);
            if (!HasMarks(_picture))
            {
                Color shell = ShellAt(Normals[i]);
                light[i] = Color.Lerp(light[i], new Color(shell.r, shell.g, shell.b, 1f), shell.a);
            }
        }
        return light;
    }

    // How dark the plain ball gets below, and the glint of the lamp above it.
    private const float Darkest = 0.62f, Glint = 0.94f, GlintSoft = 0.05f;

    /// <summary>
    /// Light and shadow for a plain ball, as a shell around it that never turns: the light stays above while the ball
    /// rolls. Black or white, and how much of it.
    /// </summary>
    internal static Color ShellAt(Vector3 way)
    {
        float glint = Mathf.Clamp01((way.y - Glint) / GlintSoft);
        if (glint > 0f)
        {
            return new Color(1f, 1f, 1f, 0.75f * glint);
        }
        float dark = Mathf.Clamp01(0.5f - 0.5f * way.y);
        return new Color(0f, 0f, 0f, Darkest * dark * dark * (3f - 2f * dark));
    }

    public static TennisShape Shell(float radius)
    {
        var shape = new TennisShape();
        shape.Ball(Vector3.zero, Vector3.one * (radius * 1.004f), 24, 32, Color.white, ShellAt);
        return shape;
    }
}
