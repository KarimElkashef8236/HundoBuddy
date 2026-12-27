using System;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// Everything flat: on the cloth the shadows, the lines and the rings, and in the air the picture of the cue ball with the
/// dot, the chalk dust, and the rings around a hand or a head. Two sheets, so two draw calls for all of it.
/// </summary>
internal sealed class PoolMarks
{
    /// <summary>Of how many pieces the shadow of a hand and that of a cue are. There are two of each, mine first.</summary>
    internal const int ShadesOfHand = 2, ShadesOfCue = 8;

    // Which mark is whose. On the cloth, from the lowest to the uppermost.
    internal const int Floor = 0, Shadows = 1, HandShades = Shadows + PoolBalls.Most, CueShades = HandShades + 2 * ShadesOfHand,
        PocketGlow = CueShades + 2 * ShadesOfCue, PocketRing = PocketGlow + 1, AimGround = PocketRing + 1,
        AimLine = AimGround + 1,
        BallWay = AimLine + 1, CueWay = BallWay + PoolAids.Points - 1, EndGround = CueWay + PoolAids.Points - 1, EndRing = EndGround + 1,
        FriendGround = EndRing + 1, FriendLine = FriendGround + 1, OnCloth = FriendLine + 1;

    // In the air.
    internal const int DotGround = 0, DotBall = 1, DotLimit = 2, DotUpright = 3, DotLevel = 4, DotTip = 5, Dust = 6, DustGrains = 10,
        WarnGlow = Dust + DustGrains,
        WarnRing = WarnGlow + 1, HeadRing = WarnRing + 1, InAir = HeadRing + 1;

    private static readonly Color Dark = new(0.02f, 0.04f, 0.05f), Bright = new(0.96f, 0.97f, 0.92f), Wrong = new(0.95f, 0.16f, 0.12f),
        Close = new(1f, 0.56f, 0.10f),
        Good = new(0.16f, 0.44f, 0.86f), Gold = new(1f, 0.80f, 0.32f), Friend = new(0.40f, 0.88f, 0.86f), Ball = new(0.95f, 0.94f, 0.88f),
            Blue = new(0.42f, 0.66f, 0.90f);

    // Not constants, so they can be tried out while the game runs. Metres, seconds.
    private static float _lineWide = 0.004f, _groundWide = 0.010f, _wayWide = 0.0035f, _dustFor = 0.9f;

    public readonly PoolQuads Cloth = new(OnCloth), Air = new(InAir);

    // ---------- On the cloth ----------

    /// <summary>What lies under a place: the cloth, the frame, or the floor.</summary>
    internal static double Ground(TablePlan table, double x, double y)
    {
        double outX = Math.Abs(x), outY = Math.Abs(y);
        return outX > table.OuterLength / 2 || outY > table.OuterWidth / 2 ? 0.013 - table.BedHeight
            : outX > table.Length / 2 + 0.045 || outY > table.Width / 2 + 0.045 ? table.RailTop : 0;
    }

    /// <param name="isThere">It is drawn, and it isn't in the tray. For those see <see cref="TrayShadow"/>.</param>
    public void Shadow(TablePlan table, int ball, V3 at, bool isThere)
    {
        if (!isThere)
        {
            Cloth.Off(Shadows + ball);
            return;
        }
        double ground = Ground(table, at.x, at.y);
        PoolLookSums.Shadow(at.z - ground, table.Radius, out double wide, out double dark);
        if (dark < 0.01)
        {
            Cloth.Off(Shadows + ball);
            return;
        }
        Cloth.Flat(Shadows + ball, new V3(at.x, at.y, ground + PoolLookSums.Over), wide, PoolMark.Soft, new Color(0f, 0f, 0f, (float)dark));
    }

    /// <summary>A ball on the shelf at the foot of the table: dark where it lies, on the floor that falls towards the front.</summary>
    public void TrayShadow(TablePlan table, int ball, V3 at)
    {
        PoolLookSums.TrayShadow(table.Radius, out double wide, out double dark, out double slope);
        Vector3 under = PoolAxes.ToUnity(new V3(at.x, at.y, at.z - table.Radius + 0.6 * PoolLookSums.Over));
        float r = (float)wide, up = (float)(slope * wide);
        Cloth.Set(Shadows + ball, under + new Vector3(-r, up, -r), under + new Vector3(-r, up, r), under + new Vector3(r, -up, r),
            under + new Vector3(r, -up, -r), PoolMark.Soft, new Color(0f, 0f, 0f, (float)dark));
    }

    // Metres of cue for each piece of its shadow, and how high something is that has none any more.
    private static float _shadePiece = 0.13f, _handGone = 0.20f, _cueGone = 0.16f, _handDark = 0.42f, _cueDark = 0.34f;

    /// <summary>The soft shadow of a hand under its palm and under its fingers, so that one sees how high it is over the cloth.</summary>
    /// <param name="who">0: mine. 1: the friend's.</param>
    public void HandShade(TablePlan table, int who, V3 palm, V3 fingers, bool isThere)
    {
        Shade(table, HandShades + who * ShadesOfHand, palm, 0.062, isThere);
        Shade(table, HandShades + who * ShadesOfHand + 1, fingers, 0.052, isThere);
    }

    private void Shade(TablePlan table, int quad, V3 at, double wide, bool isThere)
    {
        double ground = Ground(table, at.x, at.y), high = at.z - ground - 0.03; // The skin is about so far below the middle of a hand.
        float dark = isThere && ground >= 0 ? _handDark * Fades(high, _handGone) : 0f;
        if (dark < 0.01f)
        {
            Cloth.Off(quad);
            return;
        }
        Cloth.Flat(quad, new V3(at.x, at.y, ground + PoolLookSums.Over), wide * (1 + 3 * Math.Max(0, high)), PoolMark.Soft, new Color(0f, 0f, 0f, dark));
    }

    /// <summary>The narrow shadow of a cue on the cloth and on the frame, paler where it is higher.</summary>
    /// <param name="tip">The front of it.</param>
    /// <param name="way">Along it to the tip.</param>
    public void CueShade(TablePlan table, int who, V3 tip, V3 way, bool isThere)
    {
        for (int i = 0; i < ShadesOfCue; i++)
        {
            int quad = CueShades + who * ShadesOfCue + i;
            V3 from = V3.Add(tip, way, -_shadePiece * i), to = V3.Add(from, way, -_shadePiece), middle = (from + to) * 0.5;
            double ground = Ground(table, middle.x, middle.y), high = middle.z - ground;
            // A piece that lies across the edge of the cushion would be in the air at one end.
            bool isFlat = isThere && ground >= 0 && Ground(table, from.x, from.y) == ground && Ground(table, to.x, to.y) == ground;
            float dark = isFlat ? _cueDark * Fades(high, _cueGone) : 0f;
            if (dark < 0.01f)
            {
                Cloth.Off(quad);
                continue;
            }
            from.z = to.z = ground + PoolLookSums.Over;
            Cloth.Strip(quad, from, to, 0.022 + 0.12 * Math.Max(0, high), new Color(0f, 0f, 0f, dark));
        }
    }

    private static float Fades(double high, float gone)
    {
        float share = Mathf.Clamp01(1f - (float)high / gone);
        return share * share;
    }

    /// <summary>The soft shade of a plain table. A model brings its own.</summary>
    public void TableShade(TablePlan table, bool isThere)
    {
        if (!isThere)
        {
            Cloth.Off(Floor);
            return;
        }
        float x = (float)table.OuterLength * 0.5f + 0.45f, z = (float)table.OuterWidth * 0.5f + 0.45f, y = 0.008f - (float)table.BedHeight;
        Cloth.Set(Floor, new Vector3(-x, y, -z), new Vector3(-x, y, z), new Vector3(x, y, z), new Vector3(x, y, -z), PoolMark.Soft,
            new Color(0f, 0f, 0f, 0.62f));
    }

    private static Color Light(Color seen, float solid)
    {
        Color light = TennisShape.Lit(seen);
        light.a = solid;
        return light;
    }

    /// <summary>The aiming line with the ring at its end, and the ways of the balls after that.</summary>
    public void Aim(in AimPicture picture, PoolAids ways, double radius)
    {
        if (!picture.IsThere)
        {
            Cloth.Off(AimGround, FriendGround - AimGround);
            return;
        }
        V3 from = On(picture.From, 1), to = On(picture.To, 1);
        V3 way = to - from;
        double length = way.Len;
        Color seen = picture.IsWrongBall ? Wrong : Bright;
        // It begins at the edge of the cue ball and ends at the ring.
        if (length > 2.0 * radius)
        {
            V3 a = V3.Add(from, way, radius / length), b = V3.Add(to, way, -radius / length);
            Cloth.Strip(AimGround, a, b, _groundWide, Light(Dark, 0.50f));
            Cloth.Strip(AimLine, a, b, _lineWide, Light(seen, 0.90f));
        }
        else
        {
            Cloth.Off(AimGround, 2);
        }
        // The dark one is a little larger on both sides, so that the ring is seen on any cloth.
        Cloth.Flat(EndGround, to, radius * 1.08, PoolMark.Ring, Light(Dark, 0.45f));
        Cloth.Flat(EndRing, V3.Add(to, new V3(0, 0, 1), 0.0002), radius, PoolMark.Thin, Light(seen, 0.95f));
        Way(BallWay, ways?.BallWay, picture.BallPoints, Gold);
        Way(CueWay, ways?.CueWay, picture.CuePoints, Bright);
    }

    private static V3 On(V3 at, int layer) => new(at.x, at.y, PoolLookSums.Over + 0.0002 * layer);

    // A way gets paler towards its end: the further away, the less it is sure.
    private void Way(int first, V3[] points, int count, Color seen)
    {
        for (int i = 0; i < PoolAids.Points - 1; i++)
        {
            if (points == null || i + 1 >= count)
            {
                Cloth.Off(first + i);
                continue;
            }
            Cloth.Strip(first + i, On(points[i], 2), On(points[i + 1], 2), _wayWide, Light(seen, 0.85f * (1f - 0.75f * i / (PoolAids.Points - 1f))));
        }
    }

    public void Friends(V3 from, V3 to, bool isThere)
    {
        if (!isThere)
        {
            Cloth.Off(FriendGround, 2);
            return;
        }
        Cloth.Strip(FriendGround, On(from, 1), On(to, 1), _groundWide, Light(Dark, 0.40f));
        Cloth.Strip(FriendLine, On(from, 2), On(to, 2), _lineWide, Light(Friend, 0.85f));
    }

    /// <summary>A ring of light around a pocket, and some of it on the cloth before it.</summary>
    /// <param name="pocket">7, or any that the table doesn't have: none.</param>
    /// <param name="pulse">0 to 1, for a light that slowly breathes.</param>
    public void Pocket(TablePlan table, int pocket, float pulse)
    {
        if (pocket < 0 || pocket >= table.Pockets.Length)
        {
            Cloth.Off(PocketGlow, 2);
            return;
        }
        PocketPlan at = table.Pockets[pocket];
        double ring = (at.DropRadius + 0.012) / PoolQuads.RingHole;
        Cloth.Flat(PocketGlow, new V3(at.MouthX, at.MouthY, PoolLookSums.Over), 2.2 * at.DropRadius, PoolMark.Soft,
            Light(Gold, 0.30f + 0.15f * pulse));
        Cloth.Flat(PocketRing, new V3(at.DropX, at.DropY, table.RailTop + 0.004), ring, PoolMark.Ring, Light(Gold, 0.75f + 0.25f * pulse));
    }

    // ---------- In the air ----------

    /// <summary>The cue ball as one sees it over the cue, with a ring at half of it, and a dot where the tip will touch it.</summary>
    /// <param name="middle">All of it in the axes of the root, as Unity has them.</param>
    /// <param name="right">One long. The same for up.</param>
    /// <param name="reach">From the middle of the ball to the middle of the round tip that touches it: where both meet is on this line.</param>
    /// <param name="hold">With less chalk the same place is closer to slipping.</param>
    public void Dot(Vector3 middle, Vector3 right, Vector3 up, double side, double high, double reach, PoolLookSums.TipHold hold, float solid)
    {
        const float R = (float)PoolLookSums.DotRadius;
        PoolLookSums.Dot(side, high, reach, out double x, out double y);
        Air.Facing(DotGround, middle, right * (R + 0.007f), up * (R + 0.007f), PoolMark.Disc, Light(Dark, 0.88f));
        Air.Facing(DotBall, middle, right * R, up * R, PoolMark.Disc, Light(Ball, 1f));
        Air.Facing(DotLimit, middle, right * (0.5f * R), up * (0.5f * R), PoolMark.Thin, Light(Close, 0.9f));
        // Two fine lines through the middle: too low and too high are told apart by a hair.
        Color hair = Light(Dark, 0.35f);
        Air.Set(DotUpright, middle - up * R + right * 0.0007f, middle - up * R - right * 0.0007f, middle + up * R - right * 0.0007f, middle
            + up * R + right * 0.0007f, PoolMark.Line, hair);
        Air.Set(DotLevel, middle - right * R - up * 0.0007f, middle - right * R + up * 0.0007f, middle + right * R + up * 0.0007f, middle
            + right * R - up * 0.0007f, PoolMark.Line, hair);
        Color seen = hold switch { PoolLookSums.TipHold.Good => Good, PoolLookSums.TipHold.Close => Close, _ => Wrong };
        Vector3 dot = middle + right * ((float)x * R) + up * ((float)y * R);
        const float Size = 0.0068f;
        Air.Facing(DotTip, dot, right * Size, up * Size, PoolMark.Disc, Light(seen, solid));
    }

    public void NoDot() => Air.Off(DotGround, DotTip + 1);

    /// <summary>A puff of blue dust from the chalk.</summary>
    /// <param name="age">Seconds since the tip was on it.</param>
    public void Puff(Vector3 from, float age, Vector3 right, Vector3 up)
    {
        if (age < 0f || age >= _dustFor)
        {
            Air.Off(Dust, DustGrains);
            return;
        }
        float share = age / _dustFor, fade = (1f - share) * (1f - share);
        for (int i = 0; i < DustGrains; i++)
        {
            // Always the same ten ways, spread evenly round.
            double around = 2.399963 * i;
            float far = (0.010f + 0.0035f * i) * (1f - (1f - share) * (1f - share));
            Vector3 at = from + new Vector3((float)Math.Cos(around) * far, 0.010f + 0.6f * far - 0.05f * share * share,
                (float)Math.Sin(around) * far);
            float size = 0.006f + 0.012f * share;
            Air.Facing(Dust + i, at, right * size, up * size, PoolMark.Soft, Light(Blue, 0.40f * fade));
        }
    }

    public void Warn(V3 at, float strength)
    {
        if (strength < 0.01f)
        {
            Air.Off(WarnGlow, 2);
            return;
        }
        strength = Mathf.Clamp01(strength);
        Air.Flat(WarnGlow, at, 0.24, PoolMark.Soft, Light(Wrong, 0.45f * strength));
        Air.Flat(WarnRing, V3.Add(at, new V3(0, 0, 1), 0.002), 0.15, PoolMark.Ring, Light(Wrong, strength));
    }

    /// <summary>Where the friend's head is while he himself isn't drawn there.</summary>
    public void Head(Vector3 at, Vector3 right, Vector3 up, bool isThere)
    {
        if (!isThere)
        {
            Air.Off(HeadRing);
            return;
        }
        const float Half = 0.12f;
        Air.Facing(HeadRing, at, right * Half, up * Half, PoolMark.Thin, Light(Friend, 0.7f));
    }
}
