using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// A plain table, for as long as its model isn't there, or if it never comes. Its cushions, jaws and holes are those of
/// the physics, so a ball never touches something that one doesn't see. In the axes of PoolRoot: x to the foot, y up from
/// the cloth, z to the left.
/// </summary>
internal static class PoolTableShape
{
    private static readonly Color Wood = Of(0x5A3420), WoodSide = Of(0x3E2316), Leather = Of(0x1C1613), Inlay = Of(0xE9DFC4), Line = Of(0xE8E6DA);

    // How far the frame reaches below the cloth, how wide the leather around a hole is, and how deep a pocket.
    private const float Apron = -0.135f, Collar = 0.016f, Bag = -0.27f, Flat = 0.0006f;

    // How far its lower part goes in towards the floor.
    private const float SkirtIn = 0.02f;

    // How deep a cushion is where there are no jaws that say it: on a carom table.
    private const float Rubber = 0.045f;
    private const int Sectors = 32;

    private static Color Of(int seen) => new Color32((byte)(seen >> 16), (byte)(seen >> 8), (byte)seen, 255);

    /// <summary>As one sees it. The same cloths as in the models.</summary>
    internal static Color Cloth(TableSize table) => table switch
    {
        TableSize.Pool9 => new Color(0.13f, 0.46f, 0.68f),
        TableSize.English7 => new Color(0.17f, 0.32f, 0.68f),
        TableSize.Snooker9 or TableSize.Snooker12 => new Color(0.12f, 0.48f, 0.25f),
        TableSize.Carom10 => new Color(0.12f, 0.40f, 0.66f),
        _ => new Color(0.10f, 0.47f, 0.50f),
    };

    /// <param name="body">Where the noses of its cushions are.</param>
    public static TennisShape Table(TablePlan table, TableBody body)
    {
        var shape = new TennisShape { Dark = 0.30f };
        Color cloth = Cloth(table.Kind);
        float x = (float)table.OuterLength / 2, z = (float)table.OuterWidth / 2, top = (float)table.RailTop;
        Holes(table, out float[] alongs, out float[] acrosses);
        // The cloth goes on below the cushions and the frame, so there is no gap anywhere.
        for (int i = 0; i < alongs.Length - 1; i++)
        {
            for (int k = 0; k < acrosses.Length - 1; k++)
            {
                var cell = new Rect(alongs[i], acrosses[k], alongs[i + 1] - alongs[i], acrosses[k + 1] - acrosses[k]);
                int hole = HoleIn(table, cell);
                if (hole < 0)
                {
                    Level(shape, cell, 0f, cloth);
                }
                else
                {
                    Around(shape, table.Pockets[hole], cell, 0f, 0f, cloth, cloth, (_, _) => true);
                }
            }
        }
        List<List<Vector2>> cushions = Cushions(body);
        foreach (List<Vector2> cushion in cushions)
        {
            Cushion(shape, cushion, (float)body.h, top, cloth, !table.HasPockets);
        }
        Frame(shape, table, cushions, x, z, top);
        foreach (PocketPlan pocket in table.Pockets)
        {
            Pocket(shape, pocket);
        }
        Skirt(shape, x, z, top, table.HasPockets ? 0.04f : SkirtIn);
        Legs(shape, table, x, z);
        Sights(shape, table, top);
        Lines(shape, table);
        return shape;
    }

    // ---------- Flat parts ----------

    private static void Level(TennisShape shape, Rect at, float y, Color seen) => shape.Side(new Vector3(at.xMin, y, at.yMin),
        new Vector3(at.xMin, y, at.yMax),
        new Vector3(at.xMax, y, at.yMax), new Vector3(at.xMax, y, at.yMin), seen);

    // Cuts the table into cells, so that each hole has one of its own.
    private static void Holes(TablePlan table, out float[] alongs, out float[] acrosses)
    {
        float x = (float)table.OuterLength / 2 - 0.004f, z = (float)table.OuterWidth / 2 - 0.004f;
        if (!table.HasPockets)
        {
            alongs = new[] { -x, x };
            acrosses = new[] { -z, z };
            return;
        }
        const float Room = 0.02f;
        PocketPlan corner = table.Pockets[0], side = table.Pockets[4];
        float cx = (float)(corner.DropX - corner.DropRadius) - Room, cz = (float)(corner.DropY - corner.DropRadius) - Room,
            sx = (float)side.DropRadius + Room;
        alongs = new[] { -x, -cx, -sx, sx, cx, x };
        acrosses = new[] { -z, -cz, cz, z };
    }

    private static int HoleIn(TablePlan table, Rect cell) =>
        Array.FindIndex(table.Pockets, pocket => cell.Contains(new Vector2((float)pocket.DropX, (float)pocket.DropY)));

    /// <summary>A flat piece with a round hole in it.</summary>
    /// <param name="collar">A ring of another colour around the hole, this wide.</param>
    /// <param name="wants">Whether it is there in this direction from the hole, as x and y with a length of one.</param>
    private static void Around(TennisShape shape, in PocketPlan pocket, Rect cell, float y, float collar, Color seen, Color ring, Func<float,
        float, bool> wants)
    {
        float hx = (float)pocket.DropX, hz = (float)pocket.DropY, radius = (float)pocket.DropRadius;
        var ways = new List<double>();
        for (int i = 0; i < Sectors; i++)
        {
            ways.Add(2 * Math.PI * i / Sectors);
        }
        // Its own corners, too, or they would be cut off.
        foreach (float cx in new[] { cell.xMin, cell.xMax })
        {
            foreach (float cz in new[] { cell.yMin, cell.yMax })
            {
                double way = Math.Atan2(cz - hz, cx - hx);
                ways.Add(way < 0 ? way + 2 * Math.PI : way);
            }
        }
        ways.Sort();
        for (int i = 0; i < ways.Count; i++)
        {
            double from = ways[i], to = i + 1 < ways.Count ? ways[i + 1] : ways[0] + 2 * Math.PI, middle = 0.5 * (from + to);
            if (to - from < 1e-6 || !wants((float)Math.Cos(middle), (float)Math.Sin(middle)))
            {
                continue;
            }
            Vector3 At(double way, float far)
            {
                float cos = (float)Math.Cos(way), sin = (float)Math.Sin(way);
                float edge = Math.Min(Reach(hx, cos, cell.xMin, cell.xMax), Reach(hz, sin, cell.yMin, cell.yMax));
                float r = far < 0 ? Math.Max(edge, radius) : Math.Min(far, Math.Max(edge, radius));
                return new Vector3(hx + cos * r, y, hz + sin * r);
            }
            if (collar > 0f)
            {
                shape.Side(At(from, radius), At(to, radius), At(to, radius + collar), At(from, radius + collar), ring);
            }
            shape.Side(At(from, radius + collar), At(to, radius + collar), At(to, -1f), At(from, -1f), seen);
        }
    }

    // From a place inside of these two limits, how far it is to them.
    private static float Reach(float at, float way, float low, float high) => way > 1e-6f ? (high - at) / way : way < -1e-6f ? (low - at) / way
        : float.MaxValue;

    // ---------- Cushions ----------

    /// <summary>The noses as lines from one jaw to the next, with the cloth on the left of whoever walks along them.</summary>
    internal static List<List<Vector2>> Cushions(TableBody body)
    {
        var pieces = new List<List<Vector2>>();
        foreach (double[] seg in body.Segs)
        {
            pieces.Add(new List<Vector2> { new((float)seg[0], (float)seg[1]), new((float)seg[2], (float)seg[3]) });
        }
        foreach (double[] arc in body.Arcs)
        {
            const int Steps = 6;
            // The rubber is inside of the circle, so the cloth is on the left when one walks against the clock's opposite.
            double from = Math.Atan2(arc[6], arc[5]), to = Math.Atan2(arc[4], arc[3]);
            to += to > from ? -2 * Math.PI : 0;
            var line = new List<Vector2>();
            for (int i = 0; i <= Steps; i++)
            {
                double way = from + (to - from) * i / Steps;
                line.Add(new Vector2((float)(arc[0] + arc[2] * Math.Cos(way)), (float)(arc[1] + arc[2] * Math.Sin(way))));
            }
            pieces.Add(line);
        }
        // Joined where one begins at the end of another. Without pockets that would be one that goes all the way round.
        for (int i = 0; i < pieces.Count && body.Arcs.Length > 0; i++)
        {
            for (int k = 0; k < pieces.Count; k++)
            {
                if (k != i && (pieces[k][0] - pieces[i][pieces[i].Count - 1]).sqrMagnitude < 1e-8f)
                {
                    pieces[i].AddRange(pieces[k].GetRange(1, pieces[k].Count - 1));
                    pieces.RemoveAt(k);
                    i = -1;
                    break;
                }
            }
        }
        return pieces;
    }

    /// <summary>Which side of the table a cushion is on, as the way out of the table.</summary>
    internal static Vector2 OutOf(List<Vector2> cushion)
    {
        // The longest piece of it is its nose along the table.
        Vector2 best = Vector2.zero;
        for (int i = 0; i < cushion.Count - 1; i++)
        {
            Vector2 piece = cushion[i + 1] - cushion[i];
            best = piece.sqrMagnitude > best.sqrMagnitude ? piece : best;
        }
        best = best.normalized;
        return new Vector2(best.y, -best.x);
    }

    private static float Back(List<Vector2> cushion, Vector2 way)
    {
        float back = 0f;
        foreach (Vector2 at in cushion)
        {
            back = Math.Max(back, Vector2.Dot(at, way));
        }
        return back;
    }

    /// <param name="hasCorners">It meets the next one in the corner of the table, where both are cut at 45 degrees.</param>
    private static void Cushion(TennisShape shape, List<Vector2> cushion, float nose, float top, Color cloth, bool hasCorners)
    {
        const float Lip = 0.004f, Under = 0.012f;
        Vector2 way = OutOf(cushion);
        // A carom table has no jaws that say how deep the rubber is.
        float front = Vector2.Dot(cushion[0], way), back = Math.Max(Back(cushion, way), front + Rubber);
        for (int i = 0; i < cushion.Count - 1; i++)
        {
            Vector2 a = cushion[i], b = cushion[i + 1], along = (b - a).normalized;
            var into = new Vector2(along.y, -along.x);
            Vector2 intoA = hasCorners ? into - along : into, intoB = hasCorners ? into + along : into;
            Vector3 At(Vector2 at, float y) => new(at.x, y, at.y);
            Vector2 ToBack(Vector2 at) => at + way * Math.Max(0f, back - Vector2.Dot(at, way));
            // From the cloth up to the nose, over its small edge, and on to the frame.
            shape.Side(At(b + intoB * Under, 0f), At(b, nose), At(a, nose), At(a + intoA * Under, 0f), Dim(cloth, 0.75f));
            shape.Side(At(b, nose), At(b + intoB * 0.002f, nose + Lip), At(a + intoA * 0.002f, nose + Lip), At(a, nose), cloth);
            Vector2 backA = hasCorners ? a + intoA * Rubber : ToBack(a), backB = hasCorners ? b + intoB * Rubber : ToBack(b);
            shape.Side(At(b + intoB * 0.002f, nose + Lip), At(backB, top), At(backA, top), At(a + intoA * 0.002f, nose + Lip), cloth);
        }
    }

    private static Color Dim(Color seen, float share) => new(seen.r * share, seen.g * share, seen.b * share, 1f);

    // ---------- The frame ----------

    private static void Frame(TennisShape shape, TablePlan table, List<List<Vector2>> cushions, float x, float z, float top)
    {
        foreach (List<Vector2> cushion in cushions)
        {
            Vector2 way = OutOf(cushion);
            float front = Vector2.Dot(cushion[0], way), back = Math.Max(Back(cushion, way), front + Rubber);
            Vector2 a = cushion[0], b = cushion[cushion.Count - 1];
            float outer = Math.Abs(way.x) > 0.5f ? x : z;
            if (!table.HasPockets)
            {
                // The long ones reach to the corners.
                bool isLong = Math.Abs(way.y) > 0.5f;
                a = isLong ? new Vector2(Math.Sign(a.x) * x, a.y) : new Vector2(a.x, Math.Sign(a.y) * (float)(table.Width / 2 + Rubber));
                b = isLong ? new Vector2(Math.Sign(b.x) * x, b.y) : new Vector2(b.x, Math.Sign(b.y) * (float)(table.Width / 2 + Rubber));
            }
            Vector2 In(Vector2 at) => at + way * (back - Vector2.Dot(at, way));
            Vector2 Out(Vector2 at) => at + way * (outer - Vector2.Dot(at, way));
            Vector3 At(Vector2 at) => new(at.x, top, at.y);
            shape.Side(At(In(b)), At(Out(b)), At(Out(a)), At(In(a)), Wood);
        }
        // Around the pockets, except where they are open to the cloth.
        for (int i = 0; i < table.Pockets.Length; i++)
        {
            PocketPlan pocket = table.Pockets[i];
            FindJaws(pocket, cushions, out Vector2 one, out Vector2 two);
            Rect cell = i < 4
                ? Rect.MinMaxRect(Math.Min(pocket.DropX > 0 ? Math.Min(one.x, two.x) : -x, x), pocket.DropY > 0 ? Math.Min(one.y, two.y) : -z,
                    pocket.DropX > 0 ? x : Math.Max(one.x, two.x), pocket.DropY > 0 ? z : Math.Max(one.y, two.y))
                : Rect.MinMaxRect(Math.Min(one.x, two.x), pocket.DropY > 0 ? one.y : -z, Math.Max(one.x, two.x), pocket.DropY > 0 ? z : one.y);
            var drop = new Vector2((float)pocket.DropX, (float)pocket.DropY);
            Vector2 first = one - drop, second = two - drop, open = new Vector2(-(float)pocket.AxisX, -(float)pocket.AxisY);
            float limit = 0.5f * (Vector2.Dot(first.normalized, open) + Vector2.Dot(second.normalized, open));
            Around(shape, pocket, cell, top, Collar, Wood, Leather, (cos, sin) => cos * open.x + sin * open.y < limit);
            // The wall of the hole above the cloth.
            for (int k = 0; k < Sectors; k++)
            {
                double from = 2 * Math.PI * k / Sectors, to = 2 * Math.PI * (k + 1) / Sectors, middle = 0.5 * (from + to);
                if (Math.Cos(middle) * open.x + Math.Sin(middle) * open.y >= limit)
                {
                    continue;
                }
                Wall(shape, drop, (float)pocket.DropRadius, from, to, top, 0f, Leather, true);
            }
        }
    }

    /// <summary>The ends of the two cushions beside a pocket.</summary>
    internal static void FindJaws(in PocketPlan pocket, List<List<Vector2>> cushions, out Vector2 one, out Vector2 two)
    {
        var drop = new Vector2((float)pocket.DropX, (float)pocket.DropY);
        one = two = Vector2.zero;
        float best = float.MaxValue, second = float.MaxValue;
        foreach (List<Vector2> cushion in cushions)
        {
            for (int end = 0; end < 2; end++)
            {
                Vector2 at = cushion[end == 0 ? 0 : cushion.Count - 1];
                float far = (at - drop).sqrMagnitude;
                if (far < best)
                {
                    (second, two) = (best, one);
                    (best, one) = (far, at);
                }
                else if (far < second)
                {
                    (second, two) = (far, at);
                }
            }
        }
    }

    // A piece of a tube, seen from the inside or from the outside.
    private static void Wall(TennisShape shape, Vector2 middle, float radius, double from, double to, float high, float low, Color seen,
        bool isInside)
    {
        Vector3 At(double way, float y) => new(middle.x + radius * (float)Math.Cos(way), y, middle.y + radius * (float)Math.Sin(way));
        (from, to) = isInside ? (from, to) : (to, from);
        shape.Side(At(from, low), At(from, high), At(to, high), At(to, low), seen);
    }

    private static void Pocket(TennisShape shape, in PocketPlan pocket)
    {
        var drop = new Vector2((float)pocket.DropX, (float)pocket.DropY);
        float radius = (float)pocket.DropRadius;
        for (int k = 0; k < Sectors; k++)
        {
            double from = 2 * Math.PI * k / Sectors, to = 2 * Math.PI * (k + 1) / Sectors;
            Wall(shape, drop, radius, from, to, 0f, -0.05f, Leather, true);
            Wall(shape, drop, radius, from, to, -0.05f, Bag, Color.black, true);
            Wall(shape, drop, radius + 0.005f, from, to, -0.01f, Bag, Leather, false);
        }
        Vector3 bottom = new(drop.x, Bag, drop.y);
        Color dark = TennisShape.Lit(Color.black);
        shape.Disc(bottom + Vector3.up * 0.002f, Sectors, new[] { radius }, new[] { dark, dark });
        shape.Turned(bottom, bottom + Vector3.down * 0.03f, Sectors, new[] { 0f, 0.6f, 1f }, new[] { radius + 0.005f, radius * 0.75f, 0f },
            new[] { Leather, Leather, Leather });
    }

    /// <param name="atFoot">How far it goes in at the foot: balls lie in front of it there. See Tray().</param>
    private static void Skirt(TennisShape shape, float x, float z, float top, float atFoot)
    {
        const float In = SkirtIn;
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 At(float along, float y, float across) => new(side * along, y, side * across);
            // Its lower edge at the end that this side starts at, and at the other one.
            float near = x - (side > 0 ? atFoot : In), far = -x + (side > 0 ? In : atFoot);
            // A straight board, and one that goes in below it.
            shape.Side(At(x, 0f, -z), At(x, top, -z), At(x, top, z), At(x, 0f, z), Wood);
            shape.Side(At(near, Apron, -z + In), At(x, 0f, -z), At(x, 0f, z), At(near, Apron, z - In), WoodSide);
            shape.Side(At(x, 0f, z), At(x, top, z), At(-x, top, z), At(-x, 0f, z), Wood);
            shape.Side(At(near, Apron, z - In), At(x, 0f, z), At(-x, 0f, z), At(far, Apron, z - In), WoodSide);
        }
        shape.Side(new Vector3(-x + In, Apron, z - In), new Vector3(-x + In, Apron, -z + In),
            new Vector3(x - atFoot, Apron, -z + In), new Vector3(x - atFoot, Apron, z - In), Leather);
    }

    private static void Legs(TennisShape shape, TablePlan table, float x, float z)
    {
        int pairs = table.Kind == TableSize.Snooker12 ? 4 : table.Kind == TableSize.Snooker9 ? 3 : 2;
        float floor = -(float)table.BedHeight, atX = x - 0.28f, atZ = z - 0.22f; // Clear of the pockets.
        for (int pair = 0; pair < pairs; pair++)
        {
            float along = -atX + 2f * atX * pair / (pairs - 1);
            foreach (int side in new[] { -1, 1 })
            {
                var foot = new Vector3(along, floor, side * atZ);
                shape.Box(new Vector3(along, Apron - 0.06f, side * atZ), new Vector3(0.13f, 0.14f, 0.13f), WoodSide);
                shape.Turned(new Vector3(along, Apron - 0.12f, side * atZ), foot, 20, new[] { 0f, 0.05f, 0.12f, 0.45f, 0.86f, 0.90f, 0.94f, 1f },
                    new[] { 0.060f, 0.066f, 0.046f, 0.062f, 0.036f, 0.052f, 0.052f, 0.044f },
                        new[] { Wood, Wood, WoodSide, Wood, WoodSide, Wood, Wood, WoodSide });
            }
        }
    }

    // ---------- What is painted on it ----------

    // The small marks on the frame that one aims by.
    private static void Sights(TennisShape shape, TablePlan table, float top)
    {
        if (table.Balls is BallSet.Snooker or BallSet.Blackball)
        {
            return;
        }
        const float Half = 0.006f;
        float outX = (float)(table.OuterLength + table.Length) / 4 + 0.02f, outZ = (float)(table.OuterWidth + table.Width) / 4 + 0.02f;
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 1; i < 8; i++)
            {
                if (i != 4 || !table.HasPockets)
                {
                    Sight(shape, (float)table.Length * (i / 8f - 0.5f), side * outZ, top);
                }
            }
            for (int i = 1; i < 4; i++)
            {
                Sight(shape, side * outX, (float)table.Width * (i / 4f - 0.5f), top);
            }
        }
        static void Sight(TennisShape shape, float x, float z, float top) => shape.Side(new Vector3(x - Half, top + Flat, z),
            new Vector3(x, top + Flat, z + Half),
            new Vector3(x + Half, top + Flat, z), new Vector3(x, top + Flat, z - Half), Inlay);
    }

    private static void Lines(TennisShape shape, TablePlan table)
    {
        const float Thin = 0.0016f, Spot = 0.005f;
        float line = (float)table.LineX, half = (float)table.Width / 2;
        if (table.IsLineDrawn)
        {
            Level(shape, Rect.MinMaxRect(line - Thin, -half, line + Thin, half), Flat, Line);
        }
        if (table.DRadius > 0)
        {
            const int Steps = 40;
            float radius = (float)table.DRadius;
            for (int i = 0; i < Steps; i++)
            {
                Vector3 At(int step, float r)
                {
                    double way = Math.PI * (0.5 + (double)step / Steps);
                    return new Vector3(line + r * (float)Math.Cos(way), Flat, r * (float)Math.Sin(way));
                }
                shape.Side(At(i, radius - Thin), At(i + 1, radius - Thin), At(i + 1, radius + Thin), At(i, radius + Thin), Line);
            }
        }
        Color light = TennisShape.Lit(Line);
        void Mark(double x, double y) => shape.Disc(new Vector3((float)x, 1.5f * Flat, (float)y), 16, new[] { Spot }, new[] { light, light });
        foreach (V3 spot in table.ColourSpots)
        {
            Mark(spot.x, spot.y);
        }
        if (table.ColourSpots.Length == 0)
        {
            Mark(table.FootSpotX, 0);
            Mark(table.HeadSpotX, 0);
        }
    }

    // ---------- Things beside the table ----------

    /// <summary>The tray for the potted balls, below the frame at the foot, until its model is there. See PoolLookSums.TryTray.</summary>
    public static TennisShape Tray(TablePlan table)
    {
        var shape = new TennisShape { Dark = 0.35f };
        const float Thick = 0.008f, Lip = 0.020f, Pile = 0.0004f; // The shadows of the balls lie just over the cloth.
        // The cloth rises towards the frame, as at the model. The wood below it is level and as low as its front edge.
        float back = (float)table.OuterLength / 2 - 0.042f, front = (float)PoolLookSums.TrayFront(table) + 0.004f,
            floor = (float)PoolLookSums.TrayFloor(table, front), high = (float)PoolLookSums.TrayFloor(table, back);
        float half = (float)PoolLookSums.TrayHalf(table) + 0.004f, middle = 0.5f * (back + front);
        shape.Box(new Vector3(middle, floor - Thick / 2, 0f), new Vector3(front - back, Thick, 2 * half + 2 * Thick), WoodSide);
        shape.Box(new Vector3(front + Thick / 2, floor - Thick + (Lip + Thick) / 2, 0f), new Vector3(Thick, Lip + Thick, 2 * half + 2 * Thick), Wood);
        foreach (int side in new[] { -1, 1 })
        {
            shape.Box(new Vector3(middle, floor + 0.012f, side * (half + Thick / 2)), new Vector3(front - back, 0.040f, Thick), Wood);
        }
        // Cloth below them, so that they don't seem to lie on wood.
        shape.Side(new Vector3(back, high + Pile, -half), new Vector3(back, high + Pile, half), new Vector3(front, floor + Pile, half),
            new Vector3(front, floor + Pile, -half), Cloth(table.Kind));
        return shape;
    }

    /// <summary>A lamp over the table: a brass bar with three shades, lit below.</summary>
    public static TennisShape Lamp(TablePlan table)
    {
        var shape = new TennisShape { Dark = 0.45f };
        const float Low = 1.05f;
        Color brass = Of(0xB08A3E), shade = Of(0x1F5A3C), glow = Of(0xFFF1CF);
        float step = (float)table.Length * 0.27f;
        shape.Rod(new Vector3(-step - 0.18f, Low + 0.24f, 0f), new Vector3(step + 0.18f, Low + 0.24f, 0f), 0.011f, 0.011f, 10, brass);
        for (int i = -1; i <= 1; i++)
        {
            var foot = new Vector3(i * step, Low, 0f);
            shape.Turned(foot + Vector3.up * 0.24f, foot, 28, new[] { 0f, 0.10f, 0.30f, 0.80f, 1f }, new[] { 0.012f, 0.030f, 0.055f, 0.150f, 0.165f },
                new[] { brass, brass, shade, shade, brass });
            shape.Turned(foot, foot + Vector3.up * 0.10f, 28, new[] { 0f, 1f }, new[] { 0.163f, 0.03f }, new[] { glow, glow });
            shape.Ball(foot + Vector3.up * 0.035f, Vector3.one * 0.034f, 8, 12, glow, _ => TennisShape.Lit(glow));
            shape.Rod(foot + Vector3.up * 0.24f, foot + Vector3.up * 0.80f, 0.004f, 0.004f, 6, brass);
        }
        return shape;
    }

    /// <summary>A cue: the front of its tip at 0, the butt towards +z.</summary>
    /// <param name="isFriends">In the friend's colour: blue-green in place of dark red.</param>
    public static TennisShape Cue(TablePlan table, CueKind cue, bool isFriends)
    {
        var shape = new TennisShape { Dark = 0.35f };
        float length = (float)table.LengthOf(cue), tip = PoolArt.IsThin(table, cue) ? 0.0048f : 0.0064f;
        Color leather = Of(0x2E5E86), ferrule = Of(0xEDE7D6), shaft = Of(0xD9B889), wrap = Of(0x26211F), mine = isFriends ? Of(0x17616B) : Of(0x6E1A20),
            butt = cue == CueKind.Break ? wrap : mine, brass = Of(0xB08A3E);
        if (cue == CueKind.Jump)
        {
            shape.Turned(Vector3.zero, Vector3.forward * length, 16, Array.ConvertAll(new[] { 0f, 0.002f, 0.006f, 0.006f, 0.026f, 0.026f, 0.74f, 0.74f, 0.752f,
                0.752f, 0.79f, 0.79f, 1.01f, 1.01f, length, length }, one => one / length), new[] { 0f, tip * 0.75f, tip, tip, tip, tip, 0.0108f, 0.0112f,
                0.0112f, 0.0110f, 0.0113f, 0.0115f, 0.0127f, 0.0129f, 0.0129f, 0f }, new[] { leather, leather, leather, ferrule, ferrule, shaft, shaft,
                brass, brass, mine, mine, wrap, wrap, mine, mine, mine });
            return shape;
        }
        float[] at = { 0f, 0.002f, 0.006f, 0.006f, 0.026f, 0.026f, 0.74f, 0.74f, 0.752f, 0.752f, 0.98f, 0.98f, 1.22f, 1.22f, length - 0.02f,
            length - 0.02f, length, length };
        float[] wide = { 0f, tip * 0.75f, tip, tip, tip, tip, 0.0108f, 0.0112f, 0.0112f, 0.0110f, 0.0125f, 0.0128f, 0.0138f, 0.0136f, 0.0145f,
            0.0147f, 0.0147f, 0f };
        Color[] seen = { leather, leather, leather, ferrule, ferrule, shaft, shaft, brass, brass, butt, butt, wrap, wrap, butt, butt, wrap,
            wrap, wrap };
        shape.Turned(Vector3.zero, Vector3.forward * length, 16, Array.ConvertAll(at, one => one / length), wide, seen);
        return shape;
    }

    /// <summary>The rest: the middle of its head at 0, the shaft towards +z. The cue lies 7 mm over the middle, on the spider 9.</summary>
    /// <param name="isSpider">The one on high legs, for a cue that goes over other balls.</param>
    public static TennisShape Rest(bool isSpider)
    {
        var shape = new TennisShape { Dark = 0.40f };
        Color brass = Of(0xB9923F), shaft = Of(0xC79F68), wrap = Of(0x26211F);
        const float Thick = 0.0045f;
        void Bar(float x1, float y1, float x2, float y2) => shape.Rod(new Vector3(x1, y1, 0f), new Vector3(x2, y2, 0f), Thick, Thick, 8, brass);
        if (isSpider)
        {
            // An arch on two legs, and three teeth between which the cue lies.
            Bar(-0.047f, -0.0665f, -0.030f, 0f);
            Bar(0.047f, -0.0665f, 0.030f, 0f);
            Bar(-0.030f, 0f, 0.030f, 0f);
            foreach (float x in new[] { -0.045f, -0.015f, 0.015f, 0.045f })
            {
                Bar(x * 0.7f, 0f, x, 0.018f);
            }
        }
        else
        {
            // Two crossed bars: the cue lies between the upper arms.
            Bar(-0.0255f, -0.0255f, 0.0255f, 0.0255f);
            Bar(-0.0255f, 0.0255f, 0.0255f, -0.0255f);
        }
        shape.Turned(Vector3.zero, Vector3.forward * 1.524f, 14, new[] { 0f, 0.05f, 0.05f, 0.70f, 0.70f, 1f, 1f },
            new[] { 0.0085f, 0.0085f, 0.0075f, 0.0100f, 0.0112f, 0.0120f, 0f }, new[] { brass, brass, shaft, shaft, wrap, wrap, wrap });
        return shape;
    }

    /// <summary>The wooden frame around a rack: the point's ball at 0 on the cloth, the rows towards +x.</summary>
    public static TennisShape Rack(TablePlan table, bool isDiamond)
    {
        var shape = new TennisShape { Dark = 0.40f };
        const float Thick = 0.0065f;
        float r = (float)table.Radius, step = 2f * r, row = step * 0.8660254f;
        Vector2[] corners = isDiamond
            ? new[] { Vector2.zero, new Vector2(2f * row, -step), new Vector2(4f * row, 0f), new Vector2(2f * row, step) }
            : new[] { Vector2.zero, new Vector2(4f * row, -2f * step), new Vector2(4f * row, 2f * step) };
        Vector2 middle = isDiamond ? new Vector2(2f * row, 0f) : new Vector2(8f / 3f * row, 0f);
        var outer = new Vector3[corners.Length];
        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 after = (corners[(i + 1) % corners.Length] - corners[i]).normalized;
            // Moved out until both sides are free of the balls.
            Vector2 way = (corners[i] - middle).normalized;
            var side = new Vector2(after.y, -after.x);
            float share = Math.Abs(Vector2.Dot(way, side));
            Vector2 at = corners[i] + way * ((r + Thick + 0.0015f) / Math.Max(0.2f, share));
            outer[i] = new Vector3(at.x, 0f, at.y);
        }
        for (int i = 0; i < outer.Length; i++)
        {
            Vector3 a = outer[i], b = outer[(i + 1) % outer.Length];
            foreach (float up in new[] { 0.007f, 0.0185f, 0.030f })
            {
                shape.Rod(a + Vector3.up * up, b + Vector3.up * up, Thick, Thick, 8, Wood);
            }
        }
        return shape;
    }

    /// <summary>A cube of chalk that stands on y = 0, used on top.</summary>
    public static TennisShape Chalk()
    {
        var shape = new TennisShape { Dark = 0.45f };
        Color blue = Of(0x3E7FB4), paper = Of(0x1F3F63);
        shape.Box(new Vector3(0f, 0.009f, 0f), new Vector3(0.022f, 0.018f, 0.022f), paper);
        shape.Box(new Vector3(0f, 0.0195f, 0f), new Vector3(0.0216f, 0.004f, 0.0216f), blue);
        Color light = TennisShape.Lit(blue, 0.6f), rim = TennisShape.Lit(blue, 0.9f);
        shape.Disc(new Vector3(0f, 0.0217f, 0f), 14, new[] { 0.0065f, 0.009f }, new[] { light, light, rim });
        return shape;
    }
}
