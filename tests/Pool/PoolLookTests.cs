using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HundoBuddy;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using HundoBuddyTests.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>What can be proved about the drawing without the game: shapes, places, pictures, and how often something is drawn.</summary>
internal static class PoolLookTests
{
    private static readonly TablePlan[] Tables = ((TableSize[])Enum.GetValues(typeof(TableSize))).Select(TablePlan.Of).ToArray();

    public static void Run()
    {
        Pictures();
        BallShapes();
        Shadows();
        Carrying();
        Tray();
        Shelf();
        ShelfMade();
        ShelfLight();
        EnglishBox();
        RestAndChalk();
        TipDot();
        Quads();
        Marks();
        TableShapes();
        CueAndRack();
        Hands();
        Board();
        Friend();
        Merging();
        Kept();
        Wanted();
        InPlace();
        Knocks();
        Strikes();
        Budget();
    }

    private static void None(string name, ref string wrong, string seen = "")
    {
        Check("pool look: " + name, wrong == null, wrong ?? seen);
        wrong = null;
    }

    // ---------- Balls ----------

    private static void Pictures()
    {
        string wrong = null;
        foreach (TablePlan table in Tables)
        {
            uint there = PoolBallShape.BallsOf(table.Balls);
            int wanted = table.Balls switch { BallSet.Carom => 3, BallSet.Snooker => 22, _ => 16 };
            wrong ??= PoolBalls.Count(there) != wanted ? $"{table.Name}: {PoolBalls.Count(there)} balls" : null;
            for (int ball = 0; ball < PoolBalls.Most; ball++)
            {
                int picture = PoolBalls.Has(there, ball) ? PoolBallShape.PictureOf(table.Balls, ball) : 0;
                wrong ??= picture is < 0 or >= PoolBallShape.Pictures ? $"{table.Name}: ball {ball} has picture {picture}" : null;
            }
        }
        None("every ball of every table has a picture", ref wrong);
        Check("pool look: the numbers of pool are their own pictures", Enumerable.Range(1,
            15).All(ball => PoolBallShape.PictureOf(BallSet.Pool, ball) == ball));
        Check("pool look: seven reds, a black 8 and seven yellows at blackball",
            Enumerable.Range(1, 7).All(ball => PoolBallShape.PictureOf(BallSet.Blackball, ball) == PoolBallShape.EnglishRed)
            && PoolBallShape.PictureOf(BallSet.Blackball, 8) == 8 && Enumerable.Range(9,
                7).All(ball => PoolBallShape.PictureOf(BallSet.Blackball, ball) == PoolBallShape.EnglishYellow));
        Check("pool look: snooker's colours in their order", PoolBallShape.PictureOf(BallSet.Snooker, PoolBalls.Yellow) == PoolBallShape.Yellow
            && PoolBallShape.PictureOf(BallSet.Snooker, PoolBalls.Green) == PoolBallShape.Green
                && PoolBallShape.PictureOf(BallSet.Snooker, PoolBalls.Brown) == PoolBallShape.Brown
            && PoolBallShape.PictureOf(BallSet.Snooker, PoolBalls.Blue) == PoolBallShape.Blue
                && PoolBallShape.PictureOf(BallSet.Snooker, PoolBalls.Pink) == PoolBallShape.Pink
            && PoolBallShape.PictureOf(BallSet.Snooker, PoolBalls.Black) == PoolBallShape.Black);
        Check("pool look: one sees every cue ball spin", new[] { BallSet.Pool, BallSet.Blackball,
            BallSet.Snooker }.All(set => PoolBallShape.HasMarks(PoolBallShape.PictureOf(set, 0))));

        // The same numbers as in art/models/ballpaint.py: the 1 at the upper left, the 5 in the second row, half a step in.
        PoolBallShape.Cell one = PoolBallShape.CellOf(1), five = PoolBallShape.CellOf(5), cue = PoolBallShape.CellOf(0),
            white = PoolBallShape.CellOf(PoolBallShape.White),
            last = PoolBallShape.CellOf(PoolBallShape.CaromRed);
        const double Step = (2048 - 474) / 3.0, Rise = (2048 - 474) / 4.0;
        bool Is(PoolBallShape.Cell cell, double x, double y, double r) => Math.Abs(cell.U * 2048 - x) < 0.01
            && Math.Abs(cell.V * 2048 - y) < 0.01 && Math.Abs(cell.R * 2048 - r) < 0.01;
        Check("pool look: the cells of the picture are where it was painted", Is(one, 237, 1811, 226) && Is(five, 237 + 0.5 * Step, 1811 - Rise, 226)
            && Is(cue, 237 + 1.0 * Step, 237, 226) && Is(white, 100, 1811 - Rise + 104, 32) && Is(last, 1948, 1811 - 3 * Rise - 104, 32),
            $"1 {one.U * 2048} {one.V * 2048}, 5 {five.U * 2048} {five.V * 2048}, cue {cue.U * 2048} {cue.V * 2048}, white {white.U * 2048} {white.V * 2048}, red {last.U * 2048} {last.V * 2048}");
        wrong = null;
        for (int i = 0; i < PoolBallShape.Pictures; i++)
        {
            PoolBallShape.Cell a = PoolBallShape.CellOf(i);
            wrong ??= a.U < a.R || a.V < a.R || a.U > 1 - a.R || a.V > 1 - a.R ? $"{i} hangs over the edge" : null;
            for (int k = 0; k < i; k++)
            {
                PoolBallShape.Cell b = PoolBallShape.CellOf(k);
                float far = Mathf.Sqrt((a.U - b.U) * (a.U - b.U) + (a.V - b.V) * (a.V - b.V));
                wrong ??= far < a.R + b.R ? $"{i} and {k} overlap" : null;
            }
        }
        None("no two balls share a part of the picture", ref wrong);
    }

    private static void BallShapes()
    {
        string wrong = null;
        foreach (int picture in new[] { 0, 9, PoolBallShape.Red })
        {
            var ball = new PoolBallShape(picture, 0.03f);
            PoolBallShape.Cell cell = PoolBallShape.CellOf(picture);
            for (int i = 0; i < ball.Places.Length; i++)
            {
                wrong ??= Math.Abs(ball.Places[i].magnitude - 0.03f) > 1e-6 ? "a corner isn't on the ball" : null;
                wrong ??= Math.Abs(Vector3.Dot(ball.Normals[i], ball.Tangents[i])) > 1e-5 ? "a tangent isn't flat" : null;
                float u = ball.Uvs[i].x - cell.U, v = ball.Uvs[i].y - cell.V;
                wrong ??= u * u + v * v > cell.R * cell.R * 1.0001f ? $"{picture}: a corner is painted by another ball" : null;
            }
            wrong ??= Outside(ball.Places, ball.Order, Vector3.zero);
        }
        None("balls are round, painted from their own cell, and seen from outside", ref wrong);

        // The number is right in the middle of its cell, looks along +z, isn't mirrored and stands upright.
        PoolBallShape.Cell eight = PoolBallShape.CellOf(8);
        Vector2 middle = PoolBallShape.SpotOf(eight, new Vector3(0f, 0f, 1f), false),
            top = PoolBallShape.SpotOf(eight, new Vector3(0f, 0.2f, 0.98f), false),
            left = PoolBallShape.SpotOf(eight, new Vector3(0.2f, 0f, 0.98f), false),
                back = PoolBallShape.SpotOf(eight, new Vector3(0f, 0f, -1f), true);
        Check("pool look: the 8 stands upright and isn't mirrored", Math.Abs(middle.x - eight.U) < 1e-6 && top.y > middle.y && left.x < middle.x
            && Math.Abs(back.x - eight.U) < 1e-6);
        Vector2 front = PoolBallShape.SpotOf(eight, new Vector3(1f, 0f, 0f), false),
            behind = PoolBallShape.SpotOf(eight, new Vector3(1f, 0f, 0f), true);
        Check("pool look: both halves meet at the same colour", Math.Abs(front.x - behind.x) < 1e-6
            && Math.Abs((front.x - eight.U) / eight.R + 1f) < 1e-5);

        Check("pool look: a stripe is white at the top, a solid one isn't", PoolBallShape.PaintAt(9, new Vector3(0.6f, 0.8f, 0f)).b > 0.8f
            && PoolBallShape.PaintAt(9, new Vector3(1f, 0f, 0f)).b < 0.2f
            && PoolBallShape.PaintAt(1, new Vector3(0.6f, 0.8f, 0f)).b < 0.2f && PoolBallShape.PaintAt(1, new Vector3(0.25f, 0f, 0.97f)).b > 0.8f);
        Color above = PoolBallShape.ShellAt(Vector3.up), below = PoolBallShape.ShellAt(Vector3.down), side = PoolBallShape.ShellAt(Vector3.right);
        Check("pool look: a plain ball has its glint above and is dark below", above.r > 0.9f && above.a > 0.5f && below.r < 0.1f
            && below.a > 0.5f && side.a < below.a && side.a > 0f);
        var plain = new PoolBallShape(PoolBallShape.Red, 0.026f);
        Color[] light = plain.PlainColours();
        int up = Array.FindIndex(plain.Normals, way => way.y > 0.99f), down = Array.FindIndex(plain.Normals, way => way.y < -0.99f);
        Check("pool look: a plain red ball has light and shadow of its own", light[up].g > light[down].g + 0.2f && light[down].a == 1f,
            $"{light[up]} {light[down]}");
    }

    // Every side is seen from outside: the way round of its corners like a clock.
    private static string Outside(IList<Vector3> corners, IList<int> order, Vector3 middle)
    {
        for (int i = 0; i < order.Count; i += 3)
        {
            Vector3 a = corners[order[i]], b = corners[order[i + 1]], c = corners[order[i + 2]], way = Vector3.Cross(b - a, c - a);
            if (way.sqrMagnitude > 1e-16f && Vector3.Dot(way, (a + b + c) / 3f - middle) <= 0f)
            {
                return $"triangle {i / 3} is seen from inside";
            }
        }
        return null;
    }

    // ---------- Places ----------

    private static void Shadows()
    {
        const double R = 0.028575;
        PoolLookSums.Shadow(R, R, out double wide, out double dark);
        Check("pool look: the shadow of a ball on the cloth", Math.Abs(wide - 1.6 * R) < 1e-9 && Math.Abs(dark - 0.6) < 1e-9);
        double lastWide = wide, lastDark = dark;
        bool isGood = true;
        for (double high = 0.01; high <= 0.4; high += 0.01)
        {
            PoolLookSums.Shadow(R + high, R, out double w, out double d);
            isGood &= w > lastWide && d <= lastDark && d >= 0;
            (lastWide, lastDark) = (w, d);
        }
        Check("pool look: it grows and fades as the ball rises", isGood && lastDark == 0);
        PoolLookSums.Shadow(R - 0.01, R, out _, out double sinking);
        PoolLookSums.Shadow(-0.05, R, out _, out double sunk);
        Check("pool look: and goes with a ball that sinks", sinking < 0.6 && sinking > 0 && sunk == 0, $"{sinking:0.00}");
    }

    private static void Carrying()
    {
        V3 from = new(1, 0.4, -0.08), to = new(-0.5, 0.1, 0.0286);
        V3 first = PoolLookSums.Carried(from, to, 0), last = PoolLookSums.Carried(from, to, 1);
        Check("pool look: a carried ball starts where it was and ends where it belongs", (first - from).Len < 1e-9 && (last - to).Len < 1e-9);
        double highest = 0, step = 0;
        V3 before = first;
        for (int i = 1; i <= 100; i++)
        {
            V3 at = PoolLookSums.Carried(from, to, i / 100.0);
            highest = Math.Max(highest, at.z);
            step = Math.Max(step, (at - before).Len);
            before = at;
        }
        Check("pool look: it is lifted over the others on the way, without a jump", highest > to.z + 0.0525 && highest < 0.15 && step < 0.035,
            $"{highest:0.000} m, {step:0.000} m at most in one step");
    }

    private static void Tray()
    {
        string wrong = null;
        foreach (TablePlan table in Tables)
        {
            var places = new List<V3>();
            for (int ball = 0; ball < PoolBalls.Most; ball++)
            {
                bool isIn = PoolLookSums.TryTray(table, ball, out V3 at);
                bool isWanted = table.HasPockets && ball != 0 && PoolBalls.Has(PoolBallShape.BallsOf(table.Balls), ball);
                wrong ??= isIn != isWanted ? $"{table.Name}: ball {ball} has {(isIn ? "a" : "no")} place" : null;
                if (!isIn)
                {
                    continue;
                }
                wrong ??= places.Any(other => (other - at).Len < 2 * table.Radius) ? $"{table.Name}: ball {ball} lies in another one" : null;
                // Its middle is in front of the rail, so that whoever stands there sees it from above. The frame: see Shelf().
                wrong ??= at.x < table.OuterLength / 2 ? $"{table.Name}: ball {ball} hides under the rail" : null;
                wrong ??= at.x + table.Radius > table.OuterLength / 2 + 0.05 ? $"{table.Name}: ball {ball} is in the way of the player" : null;
                wrong ??= Math.Abs(at.y) + table.Radius > table.OuterWidth / 2 ? $"{table.Name}: ball {ball} lies beside the table" : null;
                wrong ??= at.z + table.Radius > 0 || at.z < -0.2 ? $"{table.Name}: ball {ball} is at {at.z:0.000}" : null;
                wrong ??= Math.Abs(at.z - table.Radius - PoolLookSums.TrayFloor(table)) > 1e-9 ? $"{table.Name}: ball {ball} floats" : null;
                wrong ??= Math.Abs(at.y) + table.Radius > PoolLookSums.TrayHalf(table) + 1e-9
                    ? $"{table.Name}: ball {ball} is outside of the tray" : null;
                V3 end = PoolLookSums.IntoTray(table, at, 1, out double left), start = PoolLookSums.IntoTray(table, at, 0, out double turns);
                wrong ??= (end - at).Len > 1e-9 || left != 0 ? $"{table.Name}: ball {ball} doesn't get to its place" : null;
                wrong ??= start.x + table.Radius > table.OuterLength / 2 ? $"{table.Name}: ball {ball} comes out of nothing" : null;
                wrong ??= Math.Abs(turns * table.Radius - (at.x - start.x)) > 1e-9 ? $"{table.Name}: ball {ball} slides instead of rolling" : null;
                places.Add(at);
            }
        }
        None("every potted ball has a place of its own in the tray", ref wrong);
    }

    /// <summary>
    /// The shelf in the packed model has to carry the balls exactly where the game puts them: none in the wood, none in the
    /// air, their numbers free, and nothing in the way when they roll there out of the slot in the frame.
    /// </summary>
    private static void Shelf()
    {
        if (!TryModel(PoolArt.Tables, out ModelFile file))
        {
            return;
        }
        string wrong = null;
        foreach (TablePlan table in Tables)
        {
            PoolModel shelf = PoolModel.Of(file, PoolArt.KeyOf(table.Kind), PoolArt.IsTray),
                body = PoolModel.Of(file, PoolArt.KeyOf(table.Kind), PoolArt.IsBody);
            wrong ??= (shelf != null) != table.HasPockets ? $"{table.Name} has {(shelf == null ? "no" : "a")} shelf" : null;
            if (shelf == null)
            {
                continue;
            }
            // The dark slot in the frame is a sheet that the balls come through. Everything else is solid.
            List<Vector3[]> slot = Slot(file, shelf, table), solid = Triangles(file, shelf, look => !look.StartsWith("dark")),
                frame = Triangles(file, body, _ => true);
            frame.RemoveAll(t => t.All(at => at.x < table.OuterLength / 2 - 0.25)); // No ball gets there.
            float r = (float)table.Radius, edge = (float)table.OuterLength / 2, half = (float)PoolLookSums.TrayHalf(table),
                floor = (float)PoolLookSums.TrayFloor(table);
            wrong ??= slot.Count == 0 ? $"{table.Name}: no slot" : null;
            float slotOut = slot.SelectMany(t => t).Max(at => at.x), slotIn = slot.SelectMany(t => t).Min(at => at.x),
                reach = solid.SelectMany(t => t).Max(at => at.x) - edge;
            wrong ??= reach > 0.055f ? $"{table.Name}: the shelf stands {reach * 1000:0} mm out into the player's way" : null;
            double deepest = 0, highest = 0, lip = 0;
            for (int ball = 1; ball < PoolBalls.Most; ball++)
            {
                if (!PoolLookSums.TryTray(table, ball, out V3 place))
                {
                    continue;
                }
                Vector3 at = PoolAxes.ToUnity(place);
                float gap = solid.Min(t => (Nearest(at, t) - at).magnitude) - r;
                deepest = Math.Min(deepest, gap);
                highest = Math.Max(highest, gap);
                // What it lies on is below it, not only somewhere beside it.
                Vector3 lowest = at + Vector3.down * r;
                float under = solid.Min(t => (Nearest(lowest, t) - lowest).magnitude);
                wrong ??= under > 0.0005f ? $"{table.Name}: ball {ball} misses the floor of the channel by {under * 1000:0.00} mm" : null;
                wrong ??= frame.Any(t => (Nearest(at, t) - at).magnitude < r) ? $"{table.Name}: ball {ball} lies in the frame" : null;
                lip = Math.Max(lip, solid.SelectMany(t => Cut(t, 2, at.z)).Where(on => on.x > at.x + 0.5f * r).Max(on => on.y) - floor);
                // On its way it touches nothing but the floor, and the frame only behind the slot.
                for (int step = 0; step <= 12; step++)
                {
                    Vector3 on = PoolAxes.ToUnity(PoolLookSums.IntoTray(table, place, step / 12.0, out _));
                    wrong ??= step == 0 && on.x + r > slotIn ? $"{table.Name}: ball {ball} is seen before it comes out" : null;
                    wrong ??= solid.Any(t => (Nearest(on, t) - on).magnitude < r - 0.0005f)
                        ? $"{table.Name}: ball {ball} rolls through the shelf" : null;
                    wrong ??= frame.Select(t => Nearest(on, t)).Any(hit => (hit - on).magnitude < r && !IsBehind(hit, slot))
                        ? $"{table.Name}: ball {ball} rolls through the frame" : null;
                }
            }
            wrong ??= deepest < -0.0005 || highest > 0.0005
                ? $"{table.Name}: balls are {-deepest * 1000:0.00} mm in the shelf and up to {highest * 1000:0.00} over it" : null;
            wrong ??= lip > 0.8 * r ? $"{table.Name}: its front is {lip * 1000:0} mm high and hides the numbers" : null;
            wrong ??= slotOut > edge ? $"{table.Name}: the slot isn't under the rail" : null;
            float most = solid.SelectMany(t => t).Max(at => Mathf.Abs(at.z));
            wrong ??= most < half || most > half + 0.012f ? $"{table.Name}: {2 * half:0.000} m of balls on a shelf of {2 * most:0.000}" : null;
        }
        None("the shelf of the model carries the potted balls", ref wrong);
    }

    /// <summary>
    /// How it is made: of the table's own wood, metal and cloth, with an end on both sides, on brackets that reach the frame.
    /// It goes into the table only where nobody sees it, and stays away from its nets and legs.
    /// </summary>
    private static void ShelfMade()
    {
        if (!TryModel(PoolArt.Tables, out ModelFile file))
        {
            return;
        }
        string wrong = null;
        foreach (TablePlan table in Tables.Where(table => table.HasPockets))
        {
            string key = PoolArt.KeyOf(table.Kind), name = table.Name;
            PoolModel shelf = PoolModel.Of(file, key, PoolArt.IsTray), body = PoolModel.Of(file, key, PoolArt.IsBody);
            if (shelf == null)
            {
                continue; // See Shelf().
            }
            (string ofWood, string ofMetal, string ofCloth) = table.Kind switch
            {
                TableSize.Pool9 => ("lacquer@", "satin@", "clothblue@"),
                TableSize.Pool8 => ("espresso@", "satin@", "clothteal@"),
                TableSize.English7 => ("walnut@", "satin@", "clothroyal@"),
                _ => ("mahogany@", "brass@", "baize@"),
            };
            string[] wanted = { ofWood, ofMetal, ofCloth, "dark@" }, looks = Array.ConvertAll(shelf.Looks, look => file.Looks[look].Name),
                looksOfTable = Array.ConvertAll(body.Looks, look => file.Looks[look].Name);
            wrong ??= looks.Length != 4 || !wanted.All(look => looks.Any(has => has.StartsWith(look))
                && looksOfTable.Any(has => has.StartsWith(look)))
                ? $"{name}: its shelf is made of {string.Join(", ", looks)}" : null;
            List<Vector3[]> wood = Triangles(file, shelf, look => look.StartsWith(ofWood)),
                metal = Triangles(file, shelf, look => look.StartsWith(ofMetal)),
                cloth = Triangles(file, shelf, look => look.StartsWith(ofCloth)),
                slot = Slot(file, shelf, table), frame = Triangles(file, body, _ => true);
            if (wrong != null || wood.Count == 0 || metal.Count == 0 || cloth.Count == 0 || slot.Count == 0)
            {
                wrong ??= $"{name}: a part of its shelf is missing";
                break;
            }
            float r = (float)table.Radius, half = (float)PoolLookSums.TrayHalf(table), floor = (float)PoolLookSums.TrayFloor(table),
                front = (float)PoolLookSums.TrayFront(table), under = front - r, slotIn = slot.SelectMany(t => t).Min(at => at.x);
            frame.RemoveAll(t => t.All(at => at.x < table.OuterLength / 2 - 0.25));

            // Every ball lies on cloth.
            for (int ball = 1; ball < PoolBalls.Most; ball++)
            {
                if (PoolLookSums.TryTray(table, ball, out V3 place))
                {
                    Vector3 lowest = PoolAxes.ToUnity(place) + Vector3.down * r;
                    float toCloth = cloth.Min(t => (Nearest(lowest, t) - lowest).magnitude),
                        toRest = wood.Concat(metal).Min(t => (Nearest(lowest, t) - lowest).magnitude);
                    wrong ??= toCloth > toRest ? $"{name}: ball {ball} doesn't lie on cloth" : null;
                }
            }

            // At both ends metal holds the last ball: higher than its middle, or as high as the rail in front of the balls.
            List<List<Vector3[]>> pieces = Pieces(metal), ends = new();
            float least = table.Balls == BallSet.Snooker
                ? metal.SelectMany(t => t.Where(at => at.x > front - 0.01f && Mathf.Abs(at.z) < half)).Max(at => at.y) - 0.0005f : floor + r;
            foreach (int side in new[] { -1, 1 })
            {
                List<List<Vector3[]>> there = pieces.FindAll(piece => piece.All(t => t.All(at => side * at.z > half - 0.004f)));
                ends.AddRange(there);
                List<Vector3> over = there.SelectMany(piece => piece).SelectMany(t => Cut(t, 0, under)).ToList();
                float high = over.Count == 0 ? float.NegativeInfinity : over.Max(on => on.y),
                    far = over.Count == 0 ? 0f : over.Max(on => side * on.z);
                wrong ??= high < least || far < half ? $"{name}: the end at {side} is {(high - floor) * 1000:0} mm high" : null;
            }

            // The wood goes from inside of the frame to under the balls' front, without a gap.
            for (int i = 0; i <= 60; i++)
            {
                float z = 0.999f * half * (i / 30f - 1f);
                List<Vector3> on = wood.SelectMany(t => Cut(t, 2, z)).ToList();
                wrong ??= on.Count == 0 || on.Max(at => at.x) < front || on.Min(at => at.x) > slotIn
                    || on.Max(at => at.y) - on.Min(at => at.y) < 0.010f
                    ? $"{name}: there is no wood at {z:0.000}" : null;
            }

            // What hangs below: brackets, each with a plate on the frame. Below the English one the flap, too.
            List<List<Vector3[]>> hanging = pieces.FindAll(piece => piece.All(t => t.All(at => at.y < floor - 0.002f)));
            int arms = 0;
            foreach (List<Vector3[]> piece in hanging)
            {
                Bounds(piece.SelectMany(t => t), out Vector3 low, out Vector3 high);
                float lowest = table.Kind == TableSize.English7 ? 0.160f : 0.085f;
                wrong ??= low.y < floor - lowest ? $"{name}: something hangs {(floor - low.y) * 1000:0} mm below its shelf" : null;
                if (high.y - low.y < 0.030f)
                {
                    continue; // A screw, a lock.
                }
                foreach (Vector3 at in piece.SelectMany(t => t).Where(at => at.x < low.x + 0.0002f).Distinct())
                {
                    float skin = Hits(frame, new Vector3(0f, at.y, at.z), Vector3.right).DefaultIfEmpty(-1f).Max();
                    wrong ??= at.x > skin + 0.001f
                        ? $"{name}: a bracket at {at.z:0.000} ends {(at.x - skin) * 1000:0.0} mm in front of the frame" : null;
                }
                if (high.x - low.x > 0.05f)
                {
                    arms++;
                    Vector3 top = piece.SelectMany(t => t).OrderByDescending(at => at.y).ThenByDescending(at => at.x).First();
                    float board = Hits(wood, new Vector3(top.x, floor - 0.3f, 0.5f * (low.z + high.z)), Vector3.up)
                        .DefaultIfEmpty(9f).Min() + floor - 0.3f;
                    wrong ??= top.y < board - 0.001f ? $"{name}: a bracket ends {(board - top.y) * 1000:0.0} mm below the shelf" : null;
                }
            }
            wrong ??= arms != (table.Kind == TableSize.English7 ? 2 : 3) ? $"{name}: {arms} brackets" : null;

            // The rest may go through the skin of the table only behind the slot.
            var hidden = new HashSet<Vector3[]>(hanging.Concat(ends).SelectMany(piece => piece));
            foreach (Vector3[] t in wood.Concat(cloth).Concat(metal).Where(t => !hidden.Contains(t)))
            {
                Bounds(t, out Vector3 low, out Vector3 high);
                foreach (Vector3[] other in frame.Where(other => Meet(other, low, high, 0f)))
                {
                    foreach (Vector3 at in Crossings(t, other).Concat(Crossings(other, t)))
                    {
                        wrong ??= !IsBehind(at, slot) ? $"{name}: the shelf cuts the table at {at * 1000}" : null;
                    }
                }
            }
            List<Vector3[]> away = Triangles(file, PoolModel.Of(file, key,
                    node => node.StartsWith(key + "_Leg") || node.StartsWith(key + "_Net")), _ => true),
                all = wood.Concat(metal).Concat(cloth).ToList();
            float apart = Math.Min(Apart(all, away, 0.03f), Apart(away, all, 0.03f));
            wrong ??= apart < 0.020f ? $"{name}: only {apart * 1000:0} mm from its shelf to a net or a leg" : null;
        }
        None("the shelf is made of what the table is made of, and is fixed to it", ref wrong);
    }

    /// <summary>
    /// The balls get their light from the game, the shelf has its own in a picture. The two have to fit: bright balls in a black
    /// channel seem to glow.
    /// </summary>
    private static void ShelfLight()
    {
        if (!TryModel(PoolArt.Tables, out ModelFile file))
        {
            return;
        }
        string wrong = null, seen = "";
        foreach (TablePlan table in Tables.Where(table => table.HasPockets))
        {
            PoolModel shelf = PoolModel.Of(file, PoolArt.KeyOf(table.Kind), PoolArt.IsTray);
            if (shelf == null)
            {
                continue;
            }
            Predicate<string> isCloth = look => look.StartsWith("cloth") || look.StartsWith("baize");
            string light = Array.ConvertAll(shelf.Looks, look => file.Looks[look]).First(look => isCloth(look.Name)).Light;
            ModelFile.Picture picture = file.Find(light.Replace("*", table.Balls == BallSet.Snooker ? "snooker" : "pool") + ".l");
            var reader = new JpegReader();
            if (picture == null || !reader.Read(file.Data.Skip(picture.At).Take(picture.Length).ToArray(), 4096))
            {
                wrong ??= $"{table.Name}: no light on its shelf";
                continue;
            }
            List<Vector3[]> cloth = Triangles(file, shelf, isCloth),
                onPicture = Corners(file, shelf, isCloth, Array.ConvertAll(shelf.LightUvs, at => (Vector3)at));
            float r = (float)table.Radius, share = PoolLookSums.TrayShade(table);
            var times = new List<float>();
            for (int ball = 1; ball < PoolBalls.Most; ball++)
            {
                if (!PoolLookSums.TryTray(table, ball, out V3 place))
                {
                    continue;
                }
                float sum = 0f;
                int count = 0;
                for (int step = -4; step <= 4; step++)
                {
                    Vector3 from = PoolAxes.ToUnity(place) + Vector3.right * (0.6f * r * step / 4f); // Farther out the lip throws its shadow.
                    for (int i = 0; i < cloth.Count; i++)
                    {
                        if (!float.IsNaN(Through(from, Vector3.down, cloth[i], out float u, out float v)))
                        {
                            Vector3 at = onPicture[i][0] + (onPicture[i][1] - onPicture[i][0]) * u + (onPicture[i][2] - onPicture[i][0]) * v;
                            int x = Mathf.Clamp((int)(at.x * reader.Width), 0, reader.Width - 1),
                                y = Mathf.Clamp((int)(at.y * reader.Height), 0, reader.Height - 1);
                            double grey = reader.Pixels[4 * (y * reader.Width + x)] / 255.0;
                            sum += (float)(grey <= 0.04045 ? grey / 12.92 : Math.Pow((grey + 0.055) / 1.055, 2.4));
                            count++;
                            break;
                        }
                    }
                }
                wrong ??= count < 5 ? $"{table.Name}: hardly any cloth below ball {ball}" : null;
                times.Add(share * count / sum);
            }
            string all = $"{table.Name}: {times.Average():0.0} times, {times.Min():0.0} to {times.Max():0.0}";
            seen += (seen == "" ? "" : ", ") + all;
            // Beside the two ends the shelf is a little darker.
            wrong ??= !(times.Average() < 5f && times.Max() < 6.5f && times.Min() > 1.5f)
                ? $"the balls have more light than their shelf, {all}" : null;
        }
        None("the balls on the shelf have light that fits that of the shelf", ref wrong, seen);
    }

    /// <summary>
    /// The English box is dark inside, and that mustn't show at its corners. Its opening for the balls is closed at the end
    /// with the shelf, and open at the other one, where they come back.
    /// </summary>
    private static void EnglishBox()
    {
        if (!TryModel(PoolArt.Tables, out ModelFile file))
        {
            return;
        }
        TablePlan table = TablePlan.Of(TableSize.English7);
        string key = PoolArt.KeyOf(table.Kind), wrong = null;
        PoolModel body = PoolModel.Of(file, key, PoolArt.IsBody), shelf = PoolModel.Of(file, key, PoolArt.IsTray);
        float x = (float)table.OuterLength / 2, z = (float)table.OuterWidth / 2;
        bool IsAtFoot(Vector3[] t) => t.Any(at => at.x > x - 0.25f);
        List<Vector3[]> dark = Triangles(file, body, look => look.StartsWith("dark")).FindAll(IsAtFoot),
            wood = Triangles(file, body, look => look.StartsWith("walnut")).FindAll(IsAtFoot),
            rest = Triangles(file, body, look => !look.StartsWith("dark") && !look.StartsWith("walnut")).FindAll(IsAtFoot);
        int looked = 0, bad = 0;
        foreach (int side in new[] { -1, 1 })
        {
            for (int up = 0; up <= 50; up += 25)
            {
                for (int around = 5; around <= 85; around += 5)
                {
                    double a = around * Math.PI / 180, e = up * Math.PI / 180;
                    Vector3 way = new((float)(Math.Cos(a) * Math.Cos(e)), (float)Math.Sin(e), (float)(side * Math.Sin(a) * Math.Cos(e)));
                    for (float y = -0.20f; y < -0.10f; y += 0.004f)
                    {
                        Vector3 from = new Vector3(x - 0.05f, y, side * (z - 0.05f)) + way * 0.5f;
                        float toDark = Hits(dark, from, -way).DefaultIfEmpty(9f).Min();
                        looked++;
                        // Into a pocket one may see it. But then the outer side of the box isn't right behind it.
                        if (toDark < 9f && toDark < Hits(rest, from, -way).DefaultIfEmpty(9f).Min()
                            && toDark < Hits(wood, from, -way).DefaultIfEmpty(9f).Min())
                        {
                            bad += wood.Any(t => Vector3.Dot(Vector3.Cross(t[1] - t[0], t[2] - t[0]), way) > 0f
                                && Through(from, -way, t, out _, out _) is float behind && behind > toDark && behind < toDark + 0.1f) ? 1 : 0;
                        }
                    }
                }
            }
        }
        wrong ??= bad > 0 ? $"its dark inside shows at the corners, in {bad} of {looked} looks" : null;
        List<Vector3[]> whole = Triangles(file, body, _ => true), flap = Triangles(file, shelf, _ => true);
        foreach (float y in new[] { -0.245f, -0.215f, -0.185f })
        {
            for (float at = -0.12f; at < 0.125f; at += 0.04f)
            {
                float toTable = Hits(whole, new Vector3(x + 0.5f, y, at), Vector3.left).DefaultIfEmpty(9f).Min(),
                    toFlap = Hits(flap, new Vector3(x + 0.5f, y, at), Vector3.left).DefaultIfEmpty(9f).Min(),
                    atHead = Hits(whole, new Vector3(-x - 0.5f, y, at), Vector3.right).DefaultIfEmpty(9f).Min();
                wrong ??= toFlap > toTable || toFlap > 0.57f ? $"its opening at the foot isn't closed at {y:0.000} {at:0.000}" : null;
                wrong ??= atHead < 0.58f ? $"its opening at the head is closed at {y:0.000} {at:0.000}" : null;
            }
        }
        None("the box of the English table is closed at its corners and at the foot", ref wrong);
    }

    // The sheet that the balls come through. The lock of the English table's flap is dark, too, but far below it.
    private static List<Vector3[]> Slot(ModelFile file, PoolModel shelf, TablePlan table) => Triangles(file, shelf, look => look.StartsWith("dark"))
        .FindAll(t => t.All(at => at.y > PoolLookSums.TrayFloor(table) - 0.05));

    // Where the edges of a triangle go through a plane across an axis. A long moulding has corners at its ends only.
    private static IEnumerable<Vector3> Cut(Vector3[] t, int axis, float at)
    {
        for (int i = 0; i < 3; i++)
        {
            Vector3 a = t[i], b = t[(i + 1) % 3];
            if ((a[axis] - at) * (b[axis] - at) < 0f)
            {
                yield return a + (b - a) * ((at - a[axis]) / (b[axis] - a[axis]));
            }
        }
    }

    /// <summary>How far a line goes until it meets a triangle, as a multiple of its way. NaN: it passes it.</summary>
    /// <param name="u">Where on it: this much from its first corner to the second one, and v to the third.</param>
    private static float Through(Vector3 from, Vector3 way, Vector3[] t, out float u, out float v)
    {
        Vector3 ab = t[1] - t[0], ac = t[2] - t[0], across = Vector3.Cross(way, ac), off = from - t[0], turned = Vector3.Cross(off, ab);
        float size = Vector3.Dot(ab, across);
        u = Vector3.Dot(off, across) / size;
        v = Vector3.Dot(way, turned) / size;
        return Math.Abs(size) > 1e-14f && u >= -1e-5f && v >= -1e-5f && u + v <= 1.00001f ? Vector3.Dot(ac, turned) / size : float.NaN;
    }

    private static IEnumerable<float> Hits(List<Vector3[]> triangles, Vector3 from, Vector3 way) =>
        triangles.Select(t => Through(from, way, t, out _, out _)).Where(far => far >= 0f);

    // Where the edges of one triangle go through another one.
    private static IEnumerable<Vector3> Crossings(Vector3[] edges, Vector3[] t)
    {
        for (int i = 0; i < 3; i++)
        {
            Vector3 a = edges[i], way = edges[(i + 1) % 3] - a;
            float far = Through(a, way, t, out _, out _);
            if (far is >= 0f and <= 1f)
            {
                yield return a + way * far;
            }
        }
    }

    private static bool Meet(Vector3[] t, Vector3 low, Vector3 high, float room)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            if (Math.Max(t[0][axis], Math.Max(t[1][axis], t[2][axis])) < low[axis] - room
                || Math.Min(t[0][axis], Math.Min(t[1][axis], t[2][axis])) > high[axis] + room)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>From places along the edges of some triangles to the nearest one of others. Not more than the last number.</summary>
    private static float Apart(List<Vector3[]> from, List<Vector3[]> to, float most)
    {
        Bounds(from.SelectMany(t => t), out Vector3 low, out Vector3 high);
        List<Vector3[]> near = to.FindAll(t => Meet(t, low, high, most));
        float apart = most;
        foreach (Vector3[] t in from)
        {
            Bounds(t, out low, out high);
            List<Vector3[]> there = near.FindAll(other => Meet(other, low, high, most));
            for (int i = 0; i < 3 && there.Count > 0; i++)
            {
                Vector3 a = t[i], b = t[(i + 1) % 3];
                int steps = (int)((b - a).magnitude / 0.01f) + 1;
                for (int k = 0; k < steps; k++)
                {
                    Vector3 at = a + (b - a) * ((float)k / steps);
                    apart = Math.Min(apart, there.Min(other => (Nearest(at, other) - at).magnitude));
                }
            }
        }
        return apart;
    }

    /// <summary>Triangles that hang together, because they share corners.</summary>
    private static List<List<Vector3[]>> Pieces(List<Vector3[]> triangles)
    {
        var numbers = new Dictionary<Vector3, int>();
        var next = new List<int>();
        int First(int i)
        {
            while (next[i] != i)
            {
                i = next[i];
            }
            return i;
        }
        int Of(Vector3 corner)
        {
            if (!numbers.TryGetValue(corner, out int i))
            {
                numbers.Add(corner, i = next.Count);
                next.Add(i);
            }
            return First(i);
        }
        foreach (Vector3[] t in triangles)
        {
            int first = Of(t[0]);
            next[Of(t[1])] = first;
            next[Of(t[2])] = first;
        }
        return triangles.GroupBy(t => Of(t[0])).Select(piece => piece.ToList()).ToList();
    }

    // Behind the sheet that stands for the slot, or in it.
    private static bool IsBehind(Vector3 at, List<Vector3[]> slot)
    {
        Vector3 low = slot.SelectMany(t => t).OrderBy(corner => corner.y).First(), high = slot.SelectMany(t => t).OrderBy(corner => corner.y).Last();
        float share = Mathf.Clamp01((at.y - low.y) / (high.y - low.y));
        return at.x <= low.x + (high.x - low.x) * share + 0.0005f;
    }

    /// <summary>The triangles with some of the looks, in the axes of our table as Unity has them.</summary>
    private static List<Vector3[]> Triangles(ModelFile file, PoolModel model, Predicate<string> wants)
    {
        Matrix4x4 way = PoolModel.Way(Vector3.zero, PoolArt.Turned, Vector3.one);
        return Corners(file, model, wants, Array.ConvertAll(model.Places, at => way.MultiplyPoint3x4(at)));
    }

    /// <summary>Something that each corner has, by triangles.</summary>
    private static List<Vector3[]> Corners(ModelFile file, PoolModel model, Predicate<string> wants, Vector3[] each)
    {
        var made = new List<Vector3[]>();
        for (int part = 0; part < model.Parts.Length; part++)
        {
            if (wants(file.Looks[model.Looks[part]].Name))
            {
                int[] order = model.Parts[part];
                for (int i = 0; i < order.Length; i += 3)
                {
                    made.Add(new[] { each[order[i]], each[order[i + 1]], each[order[i + 2]] });
                }
            }
        }
        return made;
    }

    /// <summary>The place on a triangle that is nearest to another one.</summary>
    private static Vector3 Nearest(Vector3 p, Vector3[] t)
    {
        Vector3 a = t[0], b = t[1], c = t[2], ab = b - a, ac = c - a, ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0)
        {
            return a;
        }
        Vector3 bp = p - b, cp = p - c;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp), d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d3 >= 0 && d4 <= d3)
        {
            return b;
        }
        if (d6 >= 0 && d5 <= d6)
        {
            return c;
        }
        float vc = d1 * d4 - d3 * d2, vb = d5 * d2 - d1 * d6, va = d3 * d6 - d5 * d4;
        if (vc <= 0 && d1 >= 0 && d3 <= 0)
        {
            return a + ab * (d1 / (d1 - d3));
        }
        if (vb <= 0 && d2 >= 0 && d6 <= 0)
        {
            return a + ac * (d2 / (d2 - d6));
        }
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
        {
            return b + (c - b) * ((d4 - d3) / (d4 - d3 + d5 - d6));
        }
        float all = va + vb + vc;
        return all > 1e-18f ? a + ab * (vb / all) + ac * (vc / all) : a;
    }

    private static void RestAndChalk()
    {
        string wrong = null;
        double nearest = 1;
        var chance = new System.Random(4711);
        foreach (TablePlan table in Tables)
        {
            for (int i = 0; i < 2000; i++)
            {
                double around = chance.NextDouble() * 2 * Math.PI, down = 0.02 + 0.10 * chance.NextDouble();
                var way = new V3(Math.Cos(around) * Math.Cos(down), Math.Sin(around) * Math.Cos(down), -Math.Sin(down));
                var bridge = new V3((chance.NextDouble() - 0.5) * (table.Length - 0.1), (chance.NextDouble() - 0.5) * (table.Width - 0.1), 0.037
                    + 0.06 * chance.NextDouble());
                bool isSpider = PoolLookSums.NeedsSpider(bridge.z);
                bool isLeft = i % 2 == 0;
                PoolLookSums.Rest(bridge, way, table, isSpider, isLeft, out V3 head, out V3 shaft);
                double foot = head.z - (isSpider ? 0.071 : 0.030);
                wrong ??= foot < 0 || foot > 0.012 && isSpider == false && bridge.z < 0.05
                    ? $"{table.Name}: the rest stands {foot:0.000} over the cloth with the cue at {bridge.z:0.000}" : null;
                wrong ??= Math.Abs(shaft.Len - 1) > 1e-9 ? "its way isn't one long" : null;
                wrong ??= V3.Dot(shaft, way) > -0.85 ? "it points away from the player" : null;
                // Along its whole length: over the cloth, and over the frame where there is one.
                for (double far = 0.05; far <= 1.524; far += 0.02)
                {
                    V3 at = V3.Add(head, shaft, far);
                    double ground = Math.Abs(at.x) > table.Length / 2 || Math.Abs(at.y) > table.Width / 2 ? table.RailTop : 0;
                    bool isOverTable = Math.Abs(at.x) < table.OuterLength / 2 && Math.Abs(at.y) < table.OuterWidth / 2;
                    nearest = isOverTable ? Math.Min(nearest, at.z - 0.0085 - ground) : nearest;
                }
                V3 hand = V3.Add(bridge, way, -1.0), shaftThere = V3.Add(head, shaft, 1.0);
                double aside = Math.Sqrt((hand.x - shaftThere.x) * (hand.x - shaftThere.x) + (hand.y - shaftThere.y) * (hand.y - shaftThere.y));
                // Seen from above, along the cue: the other hand of somebody whose right one has the cue is on the left.
                double left = way.x * (shaftThere.y - hand.y) - way.y * (shaftThere.x - hand.x);
                wrong ??= left > 0 == isLeft ? "its end isn't on the side of the free hand" : null;
                wrong ??= aside < 0.10 ? $"it is only {aside:0.00} m beside the cue hand" : null;
            }
        }
        None("the rest stands on the cloth and lies beside the cue hand", ref wrong);
        Check("pool look: its shaft goes over the frame and not through it", nearest > -0.0055, $"{nearest * 1000:0.0} mm at the nearest");

        foreach (TablePlan table in Tables)
        {
            V3 at = PoolLookSums.Chalk(table);
            wrong ??= Math.Abs(at.y) > table.OuterWidth / 2 - 0.012 || Math.Abs(at.y) < table.Width / 2 + 0.05
                ? $"{table.Name}: the chalk isn't on the frame" : null;
            wrong ??= table.Pockets.Any(pocket => Math.Sqrt((pocket.DropX - at.x) * (pocket.DropX - at.x)
                + (pocket.DropY - at.y) * (pocket.DropY - at.y)) < pocket.DropRadius + 0.05)
                ? $"{table.Name}: the chalk falls into a pocket" : null;
            wrong ??= !PoolLookSums.IsChalked(table, V3.Add(at, new V3(0, 0, 1), 0.022))
                || PoolLookSums.IsChalked(table, V3.Add(at, new V3(0, 0, 1), 0.10))
                || PoolLookSums.IsChalked(table, V3.Add(at, new V3(1, 0, 0), 0.06)) ? $"{table.Name}: the tip isn't chalked where the chalk is"
                    : null;
        }
        None("the chalk stands on the frame, and works there only", ref wrong);
    }

    private static void TipDot()
    {
        TablePlan table = TablePlan.Of(TableSize.Pool8);
        V3 ball = new(0, 0, table.Radius), way = new(1, 0, 0);
        V3 at = PoolLookSums.DotPlace(ball, way, table);
        Check("pool look: the picture of the cue ball is on the right of who looks along the cue", Math.Abs(at.y + 0.12) < 1e-9
            && Math.Abs(at.x) < 1e-9);
        V3 along = PoolLookSums.DotPlace(new V3(0, -table.Width / 2 + table.Radius, 0), way, table);
        Check("pool look: at the right cushion on the left, or it would be in the frame", along.y > -table.Width / 2 + 0.1);
        Check("pool look: orange from 0.45 of the radius on, red from 0.5", PoolLookSums.HoldOf(0.44) == PoolLookSums.TipHold.Good
            && PoolLookSums.HoldOf(0.46) == PoolLookSums.TipHold.Close
            && PoolLookSums.HoldOf(0.51) == PoolLookSums.TipHold.Slips);
        PoolLookSums.Dot(0.01, -0.02, 0.028575, out double x, out double y);
        PoolLookSums.Dot(0.05, 0.05, 0.028575, out double farX, out double farY);
        Check("pool look: the dot is where the tip points, and never beside the ball", x > 0.3 && y < -0.6
            && Math.Sqrt(farX * farX + farY * farY) < 0.951 && Math.Abs(farX - farY) < 1e-9);
        string wrong = null;
        var chance = new System.Random(99);
        for (int i = 0; i < 1000; i++)
        {
            var ahead = new Vector3((float)chance.NextDouble() - 0.5f, (float)chance.NextDouble() - 1f, (float)chance.NextDouble() - 0.5f);
            PoolLookSums.Facing(ahead, out Vector3 right, out Vector3 up);
            wrong ??= Math.Abs(right.magnitude - 1f) > 1e-4 || Math.Abs(up.magnitude - 1f) > 1e-4 || Math.Abs(Vector3.Dot(right, ahead)) > 1e-4
                || Math.Abs(Vector3.Dot(up, ahead)) > 1e-4
                || Math.Abs(right.y) > 1e-5 || up.y < 0f || Vector3.Dot(Vector3.Cross(up, ahead), right) <= 0f ? $"for {ahead}" : null;
        }
        PoolLookSums.Facing(Vector3.down, out Vector3 r, out Vector3 u);
        wrong ??= Math.Abs(r.magnitude - 1f) > 1e-4 || Math.Abs(u.magnitude - 1f) > 1e-4 ? "straight down" : null;
        PoolLookSums.Facing(Vector3.zero, out r, out u);
        wrong ??= Math.Abs(r.magnitude - 1f) > 1e-4 || Math.Abs(u.magnitude - 1f) > 1e-4 ? "nowhere" : null;
        None("a sheet that faces the eyes is upright and not mirrored", ref wrong);
    }

    // ---------- Flat marks ----------

    private static void Quads()
    {
        var quads = new PoolQuads(4);
        quads.Flat(1, new V3(0.5, 0.2, 0.001), 0.05, PoolMark.Soft, Color.white);
        quads.Strip(2, new V3(0, 0, 0.001), new V3(1, 0, 0.001), 0.004, Color.white);
        Check("pool look: marks are seen from above", Up(quads, 1) && Up(quads, 2));
        float wide = quads.Corners[8].z - quads.Corners[9].z;
        Check("pool look: a line is as wide as it should be", Math.Abs(Math.Abs(wide) - 0.004f) < 1e-6 && quads.Corners[10].x == 1f);
        quads.IsNew = false;
        quads.Strip(2, new V3(0, 0, 0.001), new V3(1, 0, 0.001), 0.004, Color.white);
        quads.Off(3);
        Check("pool look: the same mark again is nothing new", !quads.IsNew);
        quads.Strip(2, new V3(0, 0, 0.001), new V3(1, 0, 0.001), 0.004, Color.red);
        Check("pool look: another colour is", quads.IsNew);
        quads.Strip(2, new V3(1, 0, 0), new V3(1, 0, 0), 0.004, Color.white);
        Check("pool look: a line without a length isn't drawn", !quads.IsOn(2) && quads.Corners[8] == Vector3.zero
            && quads.Corners[11] == Vector3.zero);

        Color32[] paper = PoolQuads.Paint();
        int width = PoolQuads.Kinds * PoolQuads.CellEdge;
        byte At(PoolMark mark, float across, float up) => paper[(int)((0.5f + up * 0.4375f) * (PoolQuads.CellEdge - 1)) * width
            + (int)mark * PoolQuads.CellEdge + (int)((0.5f + across * 0.4375f) * (PoolQuads.CellEdge - 1))].a;
        string wrong = null;
        for (int y = 0; y < PoolQuads.CellEdge; y++)
        {
            for (int kind = 0; kind < 4; kind++)
            {
                wrong ??= paper[y * width + kind * PoolQuads.CellEdge].a > 0 || paper[y * width + (kind + 1) * PoolQuads.CellEdge - 1].a > 0
                    ? $"{(PoolMark)kind} reaches its neighbour" : null;
            }
        }
        None("no mark reaches into the next one in the picture", ref wrong);
        Check("pool look: soft in the middle and gone at the rim, a disc, two rings", At(PoolMark.Soft, 0f, 0f) == 255
            && At(PoolMark.Soft, 0.5f, 0f) is > 60 and < 250 && At(PoolMark.Soft, 0.99f, 0f) < 8
            && At(PoolMark.Disc, 0.95f, 0f) == 255 && At(PoolMark.Ring, 0f, 0f) == 0 && At(PoolMark.Ring, 0.9f, 0f) == 255
                && At(PoolMark.Ring, 0.7f, 0f) == 0 && At(PoolMark.Thin, 0.88f, 0f) == 0);
    }

    private static bool Up(PoolQuads quads, int quad)
    {
        Vector3 a = quads.Corners[4 * quad], b = quads.Corners[4 * quad + 1], c = quads.Corners[4 * quad + 2];
        return Vector3.Cross(b - a, c - a).y > 0f;
    }

    private static void Marks()
    {
        TablePlan table = TablePlan.Of(TableSize.Pool8);
        var marks = new PoolMarks();
        for (int i = 0; i < PoolBalls.Most; i++)
        {
            marks.Shadow(table, i, new V3(0.1 * i - 1, 0.05 * i - 0.5, table.Radius), true);
        }
        Check("pool look: every ball has its shadow just over the cloth", Enumerable.Range(0,
            PoolBalls.Most).All(i => marks.Cloth.IsOn(PoolMarks.Shadows + i)
            && Math.Abs(marks.Cloth.Corners[4 * (PoolMarks.Shadows + i)].y - 0.001f) < 1e-6));
        marks.Shadow(table, 3, new V3(table.Length / 2 + 0.08, 0, table.RailTop + table.Radius), true);
        Check("pool look: on the frame its shadow is on the frame", Math.Abs(marks.Cloth.Corners[4 * (PoolMarks.Shadows
            + 3)].y - table.RailTop - 0.001f) < 1e-6);
        marks.Shadow(table, 3, new V3(table.OuterLength / 2 + 0.3, 0, 0.2), true);
        Check("pool look: beside the table it is too high for one", !marks.Cloth.IsOn(PoolMarks.Shadows + 3));
        PocketPlan pocket = table.Pockets[0];
        marks.Shadow(table, 4, new V3(pocket.DropX, pocket.DropY, -0.06), true);
        Check("pool look: a ball in the pocket has none", !marks.Cloth.IsOn(PoolMarks.Shadows + 4));
        PoolLookSums.TryTray(table, 5, out V3 onShelf);
        marks.TrayShadow(table, 5, onShelf);
        Vector3[] under = marks.Cloth.Corners.Skip(4 * (PoolMarks.Shadows + 5)).Take(4).ToArray();
        float mean = under.Average(corner => corner.y) - (float)PoolLookSums.TrayFloor(table);
        Check("pool look: one on the shelf has a small dark one there, falling to the front like the floor", marks.Cloth.IsOn(PoolMarks.Shadows + 5)
            && mean > 0.0003f && mean < 0.001f && Math.Abs(under[0].y - under[3].y - 0.05f * (under[3].x - under[0].x)) < 1e-5f
            && Math.Abs(under.Average(corner => corner.x) - (float)onShelf.x) < 1e-5f && marks.Cloth.Colors[4 * (PoolMarks.Shadows + 5)].a > 0.3f,
            $"{mean * 1000:0.00} mm over the floor");

        // A hand and a cue: the lower, the darker, and none beside the table.
        float Dark(int quad) => marks.Cloth.IsOn(quad) ? marks.Cloth.Colors[4 * quad].a : 0f;
        marks.HandShade(table, 0, new V3(-0.5, 0, 0.05), new V3(-0.4, 0, 0.04), true);
        marks.HandShade(table, 1, new V3(-0.5, 0, 0.15), new V3(-0.4, 0, 0.60), true);
        Check("pool look: a hand on the cloth has a shadow, a higher one a paler one", Dark(PoolMarks.HandShades) > 0.3f && Dark(PoolMarks.HandShades + 1) > 0.3f
            && Dark(PoolMarks.HandShades + 2) is > 0.02f and < 0.15f && Dark(PoolMarks.HandShades + 3) == 0f);
        V3 down = new(1, 0, -0.1);
        marks.CueShade(table, 0, new V3(0.2, 0, 0.02), down * (1 / down.Len), true);
        marks.CueShade(table, 1, new V3(table.OuterLength / 2 + 1.5, 0, 0.02), down * (1 / down.Len), true);
        Check("pool look: the shadow of a cue is darkest at its tip", Enumerable.Range(1, PoolMarks.ShadesOfCue - 1).All(i => Dark(PoolMarks.CueShades + i) <= Dark(PoolMarks.CueShades + i - 1))
            && Dark(PoolMarks.CueShades) > 0.15f, $"{Dark(PoolMarks.CueShades):0.00}");
        Check("pool look: beside the table it has none", Enumerable.Range(0, PoolMarks.ShadesOfCue).All(i => !marks.Cloth.IsOn(PoolMarks.CueShades + PoolMarks.ShadesOfCue + i)));
        marks.HandShade(table, 0, default, default, false);
        marks.CueShade(table, 0, default, default, false);
        Check("pool look: and what isn't there has none", !marks.Cloth.IsOn(PoolMarks.HandShades) && !marks.Cloth.IsOn(PoolMarks.CueShades));

        var ways = new PoolAids();
        for (int i = 0; i < PoolAids.Points; i++)
        {
            ways.BallWay[i] = new V3(0.5 + 0.03 * i, 0.1, 0);
            ways.CueWay[i] = new V3(0.5, 0.1 + 0.02 * i, 0);
        }
        var picture = new AimPicture { IsThere = true, From = new V3(0, 0, 0), To = new V3(0.5, 0.1, 0), Ball = 3, BallPoints = 16, CuePoints = 6 };
        marks.Aim(picture, ways, table.Radius);
        Vector3 start = marks.Cloth.Corners[4 * PoolMarks.AimLine],
            ring = marks.Cloth.Corners[4 * PoolMarks.EndRing] - marks.Cloth.Corners[4 * PoolMarks.EndRing + 2];
        Check("pool look: the line begins at the edge of the cue ball and ends with a ring of a ball's size",
            Math.Abs(start.magnitude - table.Radius) < 0.003
            && Math.Abs(Math.Abs(ring.x) - 2 * table.Radius) < 1e-5);
        Check("pool look: as many pieces of the ways as there are points", Enumerable.Range(0, 15).All(i => marks.Cloth.IsOn(PoolMarks.BallWay + i)
            && marks.Cloth.IsOn(PoolMarks.CueWay + i) == i < 5));
        Color good = marks.Cloth.Colors[4 * PoolMarks.EndRing];
        picture.IsWrongBall = true;
        marks.Aim(picture, ways, table.Radius);
        Color bad = marks.Cloth.Colors[4 * PoolMarks.EndRing];
        Check("pool look: red for a ball that isn't on", bad.r > 0.5f && bad.g < 0.1f && good.g > 0.7f);
        double garbage = FlightTests.Allocates(() =>
        {
            picture.To.x = picture.To.x > 0.6 ? 0.5 : picture.To.x + 0.001;
            marks.Aim(picture, ways, table.Radius);
            marks.Shadow(table, 1, new V3(picture.To.x, 0, table.Radius), true);
            marks.HandShade(table, 0, new V3(picture.To.x, 0, 0.05), new V3(picture.To.x, 0, 0.05), true);
            marks.CueShade(table, 0, new V3(picture.To.x, 0, 0.05), new V3(1, 0, 0), true);
            marks.Pocket(table, 4, 0.5f);
            marks.Dot(Vector3.up, Vector3.right, Vector3.up, 0.01, 0.01, table.Radius, PoolLookSums.TipHold.Good, 1f);
            marks.Puff(Vector3.up, 0.2f, Vector3.right, Vector3.up);
            marks.Warn(new V3(0, 0, 0), 0.7f);
            marks.Head(Vector3.up, Vector3.right, Vector3.up, true);
        });
        Check("pool look: marks make no garbage", garbage < 0.5, $"{garbage:0.0} bytes");
        picture.IsThere = false;
        marks.Aim(picture, ways, table.Radius);
        Check("pool look: and all of the aiming goes at once", Enumerable.Range(PoolMarks.AimGround,
            PoolMarks.FriendGround - PoolMarks.AimGround).All(i => !marks.Cloth.IsOn(i)));
        marks.Pocket(table, 7, 0f);
        marks.Puff(default, 5f, Vector3.right, Vector3.up);
        marks.Warn(default, 0f);
        marks.Head(default, default, default, false);
        marks.NoDot();
        Check("pool look: nothing in the air is left", Enumerable.Range(0, PoolMarks.InAir).All(i => !marks.Air.IsOn(i))
            && !marks.Cloth.IsOn(PoolMarks.PocketGlow) && !marks.Cloth.IsOn(PoolMarks.PocketRing));
    }

    // ---------- The plain table ----------

    /// <summary>
    /// How high that is what one sees from above at a place. NaN: nothing. Sides that look down aren't drawn, so one looks
    /// through them.
    /// </summary>
    /// <param name="isOpen">There is one of them over it: something has a hole that shows its inside.</param>
    private static float FromAbove(TennisShape shape, float x, float z, out bool isOpen)
    {
        float seen = float.NaN, unseen = float.NaN;
        for (int i = 0; i < shape.Order.Count; i += 3)
        {
            Vector3 a = shape.Corners[shape.Order[i]], b = shape.Corners[shape.Order[i + 1]], c = shape.Corners[shape.Order[i + 2]];
            float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
            if (Math.Abs(area) < 1e-10f)
            {
                continue;
            }
            float u = ((b.x - x) * (c.z - z) - (c.x - x) * (b.z - z)) / area, v = ((c.x - x) * (a.z - z) - (a.x - x) * (c.z - z)) / area,
                w = 1f - u - v;
            if (u < -1e-5f || v < -1e-5f || w < -1e-5f)
            {
                continue;
            }
            float high = u * a.y + v * b.y + w * c.y;
            if (Vector3.Cross(b - a, c - a).y > 0f)
            {
                seen = float.IsNaN(seen) || high > seen ? high : seen;
            }
            else
            {
                unseen = float.IsNaN(unseen) || high > unseen ? high : unseen;
            }
        }
        isOpen = !float.IsNaN(unseen) && !(seen > unseen - 1e-4f);
        return seen;
    }

    private static void TableShapes()
    {
        var chance = new System.Random(2024);
        foreach (TablePlan table in Tables)
        {
            TableBody body = TableBodies.Of(table.Kind, ClothSpeed.Normal);
            TennisShape shape = PoolTableShape.Table(table, body);
            string wrong = shape.Order.Count / 3 > 12000 ? $"{shape.Order.Count / 3} triangles"
                : shape.Corners.Any(at => float.IsNaN(at.x + at.y + at.z)) ? "a corner is nowhere" : null;
            for (int i = 0; i < 260; i++)
            {
                float x = (float)((chance.NextDouble() - 0.5) * (table.OuterLength - 0.004)),
                    z = (float)((chance.NextDouble() - 0.5) * (table.OuterWidth - 0.004));
                float high = FromAbove(shape, x, z, out bool isOpen);
                double toHole = table.Pockets.Length == 0 ? 1 : table.Pockets.Min(pocket => Math.Sqrt((pocket.DropX - x) * (pocket.DropX - x)
                    + (pocket.DropY - z) * (pocket.DropY - z)) - pocket.DropRadius);
                bool isPlay = Math.Abs(x) < table.Length / 2 - 0.002 && Math.Abs(z) < table.Width / 2 - 0.002;
                wrong ??= float.IsNaN(high) ? $"nothing at {x:0.000} {z:0.000}" : isOpen && toHole > 0.002
                    ? $"one looks into it at {x:0.000} {z:0.000}" : null;
                wrong ??= toHole < -0.002 && high > -0.2f
                    ? $"the pocket is closed at {x:0.000} {z:0.000}, {toHole * 1000:0.0} mm in, {high * 1000:0.0} mm high" : null;
                wrong ??= isPlay && toHole > 0.002 && Math.Abs(high) > 0.002f ? $"the cloth is {high:0.000} high at {x:0.000} {z:0.000}" : null;
                wrong ??= toHole > 0.002 && (high < -0.001f || high > table.RailTop + 0.002) ? $"{high:0.000} high at {x:0.000} {z:0.000}" : null;
            }
            foreach (PocketPlan pocket in table.Pockets)
            {
                for (int i = 0; i < 24; i++)
                {
                    double way = 2 * Math.PI * i / 24, far = pocket.DropRadius * (i % 3 + 0.5) / 3; // The rubber may hang over its rim.
                    float high = FromAbove(shape, (float)(pocket.DropX + far * Math.Cos(way)), (float)(pocket.DropY + far * Math.Sin(way)), out _);
                    wrong ??= high > -0.25f || float.IsNaN(high)
                        ? $"something is {high * 1000:0} mm high in the pocket at {pocket.DropX:0.000} {pocket.DropY:0.000}" : null;
                }
            }
            // Right behind each nose there is rubber or wood, right in front of it there is none.
            foreach (double[] seg in body.Segs)
            {
                float mx = (float)(seg[0] + seg[2]) / 2, mz = (float)(seg[1] + seg[3]) / 2;
                Vector2 along = new Vector2((float)(seg[2] - seg[0]), (float)(seg[3] - seg[1])).normalized;
                float behind = FromAbove(shape, mx + 0.004f * along.y, mz - 0.004f * along.x, out _),
                    before = FromAbove(shape, mx - 0.004f * along.y, mz + 0.004f * along.x, out _);
                wrong ??= behind < body.h - 0.001 || before > 0.002f
                    ? $"the nose at {mx:0.000} {mz:0.000} isn't where the balls feel it: {before:0.000} before, {behind:0.000} behind" : null;
            }
            float lowest = shape.Corners.Min(at => at.y);
            wrong ??= Math.Abs(lowest + table.BedHeight) > 0.002 ? $"its legs end at {lowest:0.000}" : null;
            wrong ??= shape.Corners.Any(at => Math.Abs(at.x) > table.OuterLength / 2 + 0.001 || Math.Abs(at.z) > table.OuterWidth / 2 + 0.001)
                ? "it is larger than its plan" : null;
            None($"the plain {table.Name} is closed, open at its pockets, and has its noses where the physics has them", ref wrong);

            List<List<Vector2>> cushions = PoolTableShape.Cushions(body);
            int wanted = table.HasPockets ? 6 : 4;
            Check($"pool look: {table.Name} has {wanted} cushions", cushions.Count == wanted, $"{cushions.Count}");
            if (table.HasPockets)
            {
                TennisShape tray = PoolTableShape.Tray(table);
                PoolLookSums.TryTray(table, 1, out V3 first);
                float floor = FromAbove(tray, (float)first.x, (float)first.y, out bool isHollow);
                Check($"pool look: a ball in the tray of the {table.Name} lies on something", !isHollow
                    && Math.Abs(floor - (first.z - table.Radius)) < 0.001, $"{floor:0.000}");
                PoolLookSums.TrayShadow(table.Radius, out double wide, out _, out double slope);
                double least = new[] { -0.9, 0.0, 0.9 }.Min(share => first.z - table.Radius + 0.6 * PoolLookSums.Over - share * wide * slope
                    - FromAbove(tray, (float)(first.x + share * wide), (float)first.y, out _));
                Check("pool look: and its shadow lies on the cloth there", least > 0.0001 && least < 0.001, $"{least * 1000:0.00} mm");
                double toTable = 1, toTray = 1;
                List<Vector3[]> plain = Sides(shape).FindAll(t => t.Any(at => at.x > table.OuterLength / 2 - 0.2)), shelf = Sides(tray);
                for (int ball = 1; ball < PoolBalls.Most; ball++)
                {
                    if (PoolLookSums.TryTray(table, ball, out V3 place))
                    {
                        Vector3 at = PoolAxes.ToUnity(place);
                        toTable = Math.Min(toTable, plain.Min(t => (Nearest(at, t) - at).magnitude) - table.Radius);
                        toTray = Math.Min(toTray, shelf.Min(t => (Nearest(at, t) - at).magnitude) - table.Radius);
                    }
                }
                Check($"pool look: none of them lies in the wood of the plain {table.Name}", toTable > 0 && toTray > -0.001,
                    $"{toTable * 1000:0.0} mm to the table, {toTray * 1000:0.0} to the tray");
            }
        }
        Check("pool look: only pockets make a tray", !PoolLookSums.TryTray(TablePlan.Of(TableSize.Carom10), 1, out _));
    }

    private static List<Vector3[]> Sides(TennisShape shape) => Enumerable.Range(0, shape.Order.Count / 3)
        .Select(i => new[] { shape.Corners[shape.Order[3 * i]], shape.Corners[shape.Order[3 * i + 1]],
            shape.Corners[shape.Order[3 * i + 2]] }).ToList();

    // Places all along the edges of its triangles, 4 mm apart: a long rod only has corners at its ends.
    private static List<Vector3> Skin(TennisShape shape)
    {
        var skin = new List<Vector3>();
        for (int i = 0; i < shape.Order.Count; i++)
        {
            Vector3 a = shape.Corners[shape.Order[i]], b = shape.Corners[shape.Order[i % 3 == 2 ? i - 2 : i + 1]];
            int steps = (int)((b - a).magnitude / 0.004f) + 1;
            for (int k = 0; k < steps; k++)
            {
                skin.Add(Vector3.Lerp(a, b, (float)k / steps));
            }
        }
        return skin;
    }

    private static void CueAndRack()
    {
        string wrong = null;
        foreach (TablePlan table in Tables)
        {
            foreach (CueKind kind in PoolArt.Held)
            {
                TennisShape cue = PoolTableShape.Cue(table, kind, false);
                wrong ??= Math.Abs(cue.Corners.Min(at => at.z)) > 1e-5 || Math.Abs(cue.Corners.Max(at => at.z) - table.LengthOf(kind)) > 1e-4
                    ? $"{table.Name}: the {kind} cue isn't as long as it should be" : null;
                wrong ??= cue.Corners.Any(at => at.x * at.x + at.y * at.y > 0.016f * 0.016f) ? $"{table.Name}: the {kind} cue is too thick" : null;
            }
            foreach (bool isDiamond in new[] { false, true })
            {
                TennisShape rack = PoolTableShape.Rack(table, isDiamond);
                double step = 2 * table.Radius, row = step * Math.Sqrt(0.75), nearest = 1;
                List<Vector3> skin = Skin(rack);
                for (int i = 0; i < 5; i++)
                {
                    int inRow = isDiamond && i > 2 ? 5 - i : i + 1;
                    for (int k = 0; k < inRow; k++)
                    {
                        var ball = new Vector3((float)(i * row), (float)table.Radius, (float)((k - (inRow - 1) / 2.0) * step));
                        nearest = Math.Min(nearest, skin.Min(at => (at - ball).magnitude) - table.Radius);
                    }
                }
                wrong ??= nearest < 0 || nearest > 0.006
                    ? $"{table.Name}: the rack is {nearest * 1000:0.0} mm from its balls{(isDiamond ? ", diamond" : "")}" : null;
                wrong ??= rack.Corners.Min(at => at.y) < 0f ? $"{table.Name}: the rack is in the cloth" : null;
            }
        }
        None("cues are as long as the physics thinks, and racks go around the balls", ref wrong);
        TennisShape chalk = PoolTableShape.Chalk();
        Check("pool look: the chalk stands", Math.Abs(chalk.Corners.Min(at => at.y)) < 1e-6 && chalk.Corners.Max(at => at.y) < 0.024f);
    }

    // ---------- Hands ----------

    private static void Hands()
    {
        TennisShape bridge = TennisShapes.Bridge(), fist = TennisShapes.CueFist();
        float lowest = bridge.Corners.Min(at => at.y);
        Check("pool look: the bridge hand lies on the cloth and not in it", lowest > -TennisShapes.BridgeHigh - 0.001f
            && lowest < -TennisShapes.BridgeHigh + 0.004f, $"{lowest * 1000:0.0} mm");
        float Free(TennisShape hand, float from, float to) => hand.Corners.Where(at => at.z > from
            && at.z < to).Min(at => Mathf.Sqrt(at.x * at.x + at.y * at.y));
        float cue = Free(bridge, -0.12f, 0.12f);
        Check("pool look: the cue goes over the bridge hand and not through it", cue > 0.0062f && cue < 0.012f, $"{cue * 1000:0.0} mm");
        Check("pool look: thumb and finger are on both sides of it", bridge.Corners.Any(at => at.x < -0.008f && at.y > -0.010f && at.z > -0.03f)
            && bridge.Corners.Any(at => at.x > 0.008f && at.y > -0.010f && at.z > -0.03f));
        Check("pool look: the fingers of the bridge point to the ball", bridge.Corners.Max(at => at.z) is > 0.06f and < 0.10f
            && bridge.Corners.Min(at => at.z) < -0.10f);
        float butt = Free(fist, -0.05f, 0.05f);
        Check("pool look: the fist is closed around the butt", butt > 0.0110f && butt < 0.0160f, $"{butt * 1000:0.0} mm");
        Check("pool look: with fingers below it and on both sides", fist.Corners.Any(at => at.y < -0.02f)
            && fist.Corners.Any(at => at.x < -0.02f && Math.Abs(at.y) < 0.01f) && fist.Corners.Any(at => at.x > 0.02f && Math.Abs(at.y) < 0.01f));
        Check("pool look: and the arm above", fist.Corners.Max(at => at.y) > 0.09f && fist.Corners.Min(at => at.y) > -0.04f);
        Check("pool look: on the frame the hand is flatter, but still a hand", Math.Abs(PoolLookSums.Flatter(0.045f) - 1f) < 1e-6
            && Math.Abs(PoolLookSums.Flatter(0.025f) - 25f / 45f) < 1e-5
            && PoolLookSums.Flatter(0.002f) == 0.5f && PoolLookSums.Flatter(0.2f) < 1.2f);
    }

    // ---------- Board ----------

    private static void Board()
    {
        TennisBoardLayout.Spot Mirror(TennisBoardLayout.Spot spot) => new(-spot.X, spot.Y, spot.Width, spot.Height, spot.Letters);
        var spots = new List<(string Name, TennisBoardLayout.Spot Spot)>
        {
            ("name", PoolBoardLayout.Name), ("other name", Mirror(PoolBoardLayout.Name)), ("turn", PoolBoardLayout.Turn),
                ("other turn", Mirror(PoolBoardLayout.Turn)),
            ("group", PoolBoardLayout.Group), ("other group", Mirror(PoolBoardLayout.Group)),
            ("clock", PoolBoardLayout.Clock), ("score", PoolBoardLayout.Score), ("score word", PoolBoardLayout.ScoreWord),
                ("main", PoolBoardLayout.Main), ("small", PoolBoardLayout.Small),
        };
        string wrong = null;
        for (int i = 0; i < spots.Count; i++)
        {
            TennisBoardLayout.Spot a = spots[i].Spot;
            wrong ??= Math.Abs(a.X) + a.Width / 2 > PoolBoardLayout.Width / 2 || Math.Abs(a.Y) + a.Height / 2 > PoolBoardLayout.Height / 2
                ? spots[i].Name + " hangs over the edge" : null;
            for (int k = 0; k < i; k++)
            {
                TennisBoardLayout.Spot b = spots[k].Spot;
                wrong ??= Math.Abs(a.X - b.X) < (a.Width + b.Width) / 2 && Math.Abs(a.Y - b.Y) < (a.Height + b.Height) / 2
                    ? $"{spots[i].Name} covers {spots[k].Name}" : null;
            }
        }
        None("nothing on the board covers anything else", ref wrong);
        TennisBoardLayout.Spot alarm = PoolBoardLayout.Alarm;
        Check("pool look: an alarm covers both lines", new[] { PoolBoardLayout.Main, PoolBoardLayout.Small }.All(line => line.Y
            + line.Letters / 2 < alarm.Y + alarm.Height / 2 && line.Y - line.Letters / 2 > alarm.Y - alarm.Height / 2));
        foreach (TablePlan table in Tables)
        {
            foreach (bool isAboard in new[] { false, true })
            {
                V3 a = PoolBoardLayout.Place(table, 0, isAboard, out float yawA), b = PoolBoardLayout.Place(table, 1, isAboard, out float yawB);
                wrong ??= (a + b).x != 0 || (a + b).y != 0 ? $"{table.Name}: they don't hang opposite of each other" : null;
                wrong ??= OutOfRoom(table, a, yawA, isAboard) ?? OutOfRoom(table, b, yawB, isAboard);
            }
        }
        None("both boards hang in the room and look at the table", ref wrong);
        Sights(spots.Select(spot => spot.Spot.Letters).Where(letters => letters > 0).Min());

        foreach (TablePlan table in Tables)
        {
            float ball = PoolBoardLayout.AboveBall(table);
            foreach (PocketPlan pocket in table.Pockets)
            {
                PoolBoardLayout.Above(table, new V3(pocket.DropX, pocket.DropY, 0), out float x, out float y);
                wrong ??= Math.Abs(x) + 0.55f * ball > PoolBoardLayout.AboveWidth / 2 || Math.Abs(y)
                    + 0.55f * ball > PoolBoardLayout.AboveHeight / 2 ? $"{table.Name}: a pocket hangs over the edge" : null;
            }
            PoolBoardLayout.Above(table, new V3(table.Length / 2, table.Width / 2, 0), out float cornerX, out float cornerY);
            wrong ??= Math.Abs(cornerX / cornerY - table.Length / table.Width) > 0.01 ? $"{table.Name}: it is out of shape" : null;
        }
        None("the view from above has the whole table on it", ref wrong);
        float full = PoolBoardLayout.Chalk(1.0, out float fullAt), some = PoolBoardLayout.Chalk(0.25, out float someAt),
            none = PoolBoardLayout.Chalk(-3.0, out _);
        Check("pool look: the chalk gets less from the right", full == 334f && fullAt == 0f && Math.Abs(some - 83.5f) < 0.01f
            && Math.Abs(someAt - some / 2 - (fullAt - full / 2)) < 0.01f && none == 0f);
        const float Edge = 0.001f * TennisPanelLayout.Height / 2f, Bar = 0.0005f * PoolBoardLayout.ChalkHeight, Seen = 0.0005f * PoolBoardLayout.AboveHeight;
        Check("pool look: what hangs over the panel hides none of its buttons, and not each other",
            PoolBoardLayout.ChalkUp - Bar > Edge + 0.012f && PoolBoardLayout.AboveUp(hasChalk: false) - Seen > Edge + 0.012f
            && PoolBoardLayout.AboveUp(hasChalk: true) - Seen > PoolBoardLayout.ChalkUp + Bar);
        Check("pool look: how long he thinks", PoolWords.Clock(65) == "1:05" && PoolWords.Clock(600) == "10:00" && PoolWords.Clock(119) == "1:59");
    }

    /// <summary>
    /// Lines of sight to every part of a board, for all tables and rooms, from both ends and both long sides, for people who
    /// sit or stand, near the table or a step away from it.
    /// </summary>
    /// <param name="letters">The smallest ones on the board.</param>
    private static void Sights(float letters)
    {
        string hidden = null, small = null;
        double least = 9, aslant = 0;
        int count = 0;
        foreach (TablePlan table in Tables)
        {
            foreach (Surroundings room in Enum.GetValues(typeof(Surroundings)))
            {
                bool isAboard = room == Surroundings.Cyclops;
                (double lampX, double lampY) = PoolLook.LampOver(table, !isAboard);
                double outX = table.OuterLength / 2, outY = table.OuterWidth / 2;
                for (int end = 0; end < 4; end++)
                {
                    // Where one looks who faces the table from there: head, foot and both long sides.
                    double faceX = end == 0 ? 1 : end == 1 ? -1 : 0, faceY = end == 2 ? 1 : end == 3 ? -1 : 0;
                    foreach (double height in new[] { 1.15, 1.25, 1.55, 1.75 })
                    {
                        foreach (double away in new[] { 0.3, 0.55, 0.8 })
                        {
                            foreach (double along in end < 2 ? new[] { -0.4, 0, 0.4 } : new[] { -0.4 * table.Length, 0, 0.4 * table.Length })
                            {
                                double x = end < 2 ? -faceX * (outX + away) : along, y = end < 2 ? along : -faceY * (outY + away);
                                if (isAboard && Math.Abs(x) < 0.85 && y > 1.40)
                                {
                                    continue; // There stands the ship's launcher.
                                }
                                var eyes = new V3(x, y, height - table.BedHeight);
                                double best = 0, bestAslant = 0;
                                for (int board = 0; board < 2; board++)
                                {
                                    V3 at = PoolBoardLayout.Place(table, board, isAboard, out float yaw), way = at - eyes;
                                    double far = way.Len, flat = Math.Sqrt(way.x * way.x + way.y * way.y), turn = yaw * Math.PI / 180;
                                    // From the ends it has to be in front. At a long side it is enough to turn one's head to it.
                                    if ((way.x * faceX + way.y * faceY) / flat < (end < 2 ? 0.7 : -0.3) || !IsSeen(eyes, at, turn, isAboard, lampX, lampY))
                                    {
                                        continue;
                                    }
                                    double straight = (way.x * Math.Sin(turn) + way.y * Math.Cos(turn)) / far;
                                    if (straight < 0.5)
                                    {
                                        continue; // Nobody reads that from the side.
                                    }
                                    double angle = 0.7 * letters * PoolBoardLayout.Scale(isAboard) / far * straight * 180 / Math.PI;
                                    (best, bestAslant) = angle > best ? (angle, Math.Acos(straight) * 180 / Math.PI) : (best, bestAslant);
                                }
                                count++;
                                hidden ??= best == 0 ? $"{table.Name}, {room}, end {end}, eyes at {x:0.00} {y:0.00}, {height:0.00} m high" : null;
                                small ??= best is > 0 and < 0.48 ? $"{table.Name}, {room}, end {end}, eyes at {x:0.00} {y:0.00}: {best:0.00} degrees" : null;
                                least = Math.Min(least, best);
                                aslant = Math.Max(aslant, bestAslant);
                            }
                        }
                    }
                }
            }
        }
        Check("pool look: from everywhere one sees a whole board, past the lamp", hidden == null, hidden ?? $"{count} places");
        // Half a degree is about 11 points of a headset for a capital. A step behind the end of the longest table it is a little less.
        Check("pool look: and can read its smallest words", small == null, small ?? $"at least {least:0.00} degrees high, {aslant:0} degrees from the side");
    }

    /// <summary>Whether nothing is between these eyes and any part of the board: the lamp, or in the ship the launcher.</summary>
    private static bool IsSeen(V3 eyes, V3 at, double turn, bool isAboard, double lampX, double lampY)
    {
        double scale = PoolBoardLayout.Scale(isAboard), lean = PoolBoardLayout.Lean(isAboard) * Math.PI / 180;
        for (int i = 0; i < 35; i++)
        {
            double side = (i % 7 / 6.0 - 0.5) * PoolBoardLayout.Width * scale, up = (i / 7 / 4.0 - 0.5) * PoolBoardLayout.Height * scale;
            double ahead = -up * Math.Sin(lean);
            var point = new V3(at.x + side * Math.Cos(turn) + ahead * Math.Sin(turn), at.y - side * Math.Sin(turn) + ahead * Math.Cos(turn),
                at.z + up * Math.Cos(lean));
            for (double share = 0; share < 1; share += 0.004)
            {
                V3 there = V3.Add(eyes, point - eyes, share);
                bool isLamp = lampX > 0 && Math.Abs(there.x) < lampX && Math.Abs(there.y) < lampY && there.z is > 1.05 and < 2.15;
                bool isLauncher = isAboard && Math.Abs(there.x) < 0.85 && there.y > 1.50;
                if (isLamp || isLauncher)
                {
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>All four corners of a board have to be in the ship, or in the large hall and in the games room.</summary>
    private static string OutOfRoom(TablePlan table, V3 at, float yaw, bool isAboard)
    {
        double turn = yaw * Math.PI / 180, lean = PoolBoardLayout.Lean(isAboard) * Math.PI / 180, lookX = Math.Sin(turn), lookY = Math.Cos(turn);
        // In the hall it hangs flat on the wall at the end of the table.
        if (isAboard ? Math.Abs(lookX * at.y - lookY * at.x) > 1e-3 || lookX * at.x + lookY * at.y <= 0 : Math.Abs(lookY) > 1e-6 || lookX * at.x <= 0)
        {
            return $"{table.Name}: a board doesn't look at the table";
        }
        TennisShapes.HallSize hall = isAboard ? TennisShapes.ShipsHall : HallArea.LargeHall;
        for (int corner = 0; corner < 4; corner++)
        {
            // To its own right, and up: it leans to the reader, so the upper edge is nearer to him.
            double side = (corner % 2 == 0 ? -0.5 : 0.5) * PoolBoardLayout.Width * PoolBoardLayout.Scale(isAboard),
                up = (corner < 2 ? -0.5 : 0.5) * PoolBoardLayout.Height * PoolBoardLayout.Scale(isAboard);
            double ahead = -up * Math.Sin(lean);
            double x = HallRoom.MiddleX + at.x + side * lookY + ahead * lookX, z = HallRoom.MiddleZ + at.y - side * lookX + ahead * lookY;
            double y = HallRoom.Floor + table.BedHeight + at.z + up * Math.Cos(lean);
            double share = Math.Max(0, (y - TennisShapes.HallEaves) / (TennisShapes.HallTop - TennisShapes.HallEaves));
            double left = hall.Left + share * (-hall.Slope - hall.Left), right = hall.Right - share * (hall.Right - hall.Slope);
            if (x < left + 0.02 || x > right - 0.02 || z < hall.Back + 0.02 || z > hall.Front - 0.02 || !isAboard && y > HallRoom.Top - 0.1)
            {
                return $"{table.Name}: a board is in the wall{(isAboard ? " of the ship" : "")}: {x:0.00} of {left:0.00} to {right:0.00}, {z:0.00}, {y:0.00} high";
            }
            if (y < HallRoom.Floor + (isAboard ? 2.0 : 1.02))
            {
                return $"{table.Name}: {(isAboard ? "one runs into a board" : "a board covers the panelling")}, {y - HallRoom.Floor:0.00} m over the floor";
            }
            // On the wall of the games room it is between the beam beside the door and the lamps in the corner, as measured there.
            if (!isAboard && (Math.Abs(at.y) - PoolBoardLayout.Width / 2000 < 1.06 || Math.Abs(at.y) + PoolBoardLayout.Width / 2000 > 2.48 || Math.Abs(at.x) < 3.62))
            {
                return $"{table.Name}: a board isn't in its field of the wall";
            }
        }
        return null;
    }

    // ---------- The friend ----------

    private static void Friend()
    {
        string wrong = null;
        var chance = new System.Random(31);
        for (int i = 0; i < 400; i++)
        {
            double around = chance.NextDouble() * 2 * Math.PI, down = chance.NextDouble() * 1.2;
            var cue = new CueMessage { Tip = new V3(chance.NextDouble(), 0.2, 0.03),
                Way = new V3(Math.Cos(around) * Math.Cos(down), Math.Sin(around) * Math.Cos(down), -Math.Sin(down)), Fist = 1.2,
                IsLeft = i % 2 == 0 };
            PoolFriendSums.Wrist(cue, out Vector3 wrist, out Vector3 fingers, out Vector3 palm);
            Vector3 way = PoolAxes.ToUnity(cue.Way), fist = PoolAxes.ToUnity(V3.Add(cue.Tip, cue.Way, -1.2)), off = wrist - fist;
            wrong ??= Math.Abs(fingers.magnitude - 1f) > 1e-4 || Math.Abs(palm.magnitude - 1f) > 1e-4
                || Math.Abs(Vector3.Dot(fingers, palm)) > 1e-4 ? "his hand is bent" : null;
            wrong ??= Math.Abs(Vector3.Dot(fingers, way)) > 1e-4 ? "his fingers don't go around the cue" : null;
            wrong ??= Math.Abs(off.magnitude - 0.0734f) > 0.0005f || Math.Abs(Vector3.Dot(off, way)) > 1e-4
                ? $"his wrist is {off.magnitude:0.000} m from the cue" : null;
            wrong ??= off.y <= 0f ? "his arm comes from below" : null;
            // The palm looks inwards: to the left on a right hand.
            Vector3 left = Vector3.Cross(way, Vector3.up);
            wrong ??= Vector3.Dot(palm, left) > 0f == cue.IsLeft ? "his palm is on the wrong side" : null;
        }
        None("the friend's hand is around his cue", ref wrong);

        var hands = new HandsMessage { Bridge = new V3(0.2, 0.1, 0.045) };
        Vector3 under = PoolFriendSums.Palm(new CueMessage { Way = new V3(0, 1, -0.1), State = CueState.Planted }, hands);
        hands.HoldsBall = true;
        Check("pool look: his other hand is below the cue, and right where the ball is when he holds it",
            (under - new Vector3(0.2f, 0.017f, 0.05f)).magnitude < 1e-5
            && (PoolFriendSums.Palm(new CueMessage { Way = new V3(0, 1, 0) }, hands) - new Vector3(0.2f, 0.045f, 0.1f)).magnitude < 1e-6, $"{under}");

        V3 from = new(-0.5, 0, 0), to = new(0.8, 0, 0);
        Check("pool look: in my way: right behind the ball I aim at, and beside me",
            PoolFriendSums.IsInTheWay(new V3(1.2, 0.3, 0), from, to, false) && PoolFriendSums.IsInTheWay(new V3(-1.9, 0.5, 0), from, to, false));
        Check("pool look: not in my way: at the other side, behind my back", !PoolFriendSums.IsInTheWay(new V3(0, 0.9, 0), from, to, false)
            && !PoolFriendSums.IsInTheWay(new V3(-2.7, 0, 0), from, to, false));
        Check("pool look: at the edge of it he doesn't flicker", !PoolFriendSums.IsInTheWay(new V3(0, 0.65, 0), from, to, false)
            && PoolFriendSums.IsInTheWay(new V3(0, 0.65, 0), from, to, true)
            && !PoolFriendSums.IsInTheWay(new V3(0, 0.85, 0), from, to, true));
        Check("pool look: without a line nobody is hidden", !PoolFriendSums.IsInTheWay(from, from, from, false));
    }

    // ---------- Models as one piece ----------

    private static void Merging()
    {
        ModelFile file = ModelFile.Read(ModelStock.Load("lever"));
        int root = Enumerable.Range(0, file.Nodes.Length).First(i => file.Nodes[i].Parent < 0 && file.Nodes.Count(node => node.Parent == i) > 0);
        PoolModel all = PoolModel.Of(file, file.Nodes[root].Name);
        var isPart = new bool[file.Nodes.Length];
        int corners = 0, triangles = 0;
        var looks = new HashSet<int>();
        for (int i = 0; i < file.Nodes.Length; i++)
        {
            ModelFile.Node node = file.Nodes[i];
            isPart[i] = i == root || node.Parent >= 0 && isPart[node.Parent];
            if (isPart[i] && node.Shape >= 0)
            {
                corners += file.Shapes[node.Shape].Places.Length;
                triangles += file.Shapes[node.Shape].Parts.Sum(part => part.Length) / 3;
                looks.UnionWith(node.Looks);
            }
        }
        Check("pool look: a model in one piece has everything of it", all.Places.Length == corners
            && all.Parts.Sum(part => part.Length) / 3 == triangles && all.Parts.Length == looks.Count,
            $"{corners} corners, {triangles} triangles, {looks.Count} looks");
        Check("pool look: and every look is found again", looks.SetEquals(all.Looks));
        Check("pool look: every triangle has its corners", all.Parts.All(part => part.All(corner => corner >= 0 && corner < corners)));
        Check("pool look: a part that isn't there gives nothing", PoolModel.Of(file, "no such thing") == null
            && PoolModel.Of(file, file.Nodes[root].Name, _ => false) == null);

        // One part moved, turned a quarter round y and made twice as large, with another one that hangs on it.
        ModelFile.Node lever = file.Nodes.First(node => node.Name == "Lever"), arm = file.Nodes.First(node => node.Name == "Arm");
        lever.Place = new Vector3(1f, 2f, 3f);
        lever.Turn = PoolArt.Turned;
        lever.Size = Vector3.one * 2f;
        PoolModel moved = PoolModel.Of(file, file.Nodes[root].Name, node => node == "Arm");
        ModelFile.Shape still = file.Shapes[arm.Shape];
        double off = 0;
        for (int i = 0; i < still.Places.Length; i++)
        {
            Vector3 p = still.Places[i], n = still.Normals[i];
            off = Math.Max(off, (moved.Places[i] - new Vector3(1f + 2f * p.z, 2f + 2f * p.y, 3f - 2f * p.x)).magnitude);
            off = Math.Max(off, (moved.Normals[i] - new Vector3(n.z, n.y, -n.x).normalized).magnitude);
        }
        Check("pool look: what hangs on a moved part moves with it", moved.Places.Length == still.Places.Length && off < 1e-4, $"{off:0.00000}");

        Matrix4x4 way = PoolModel.Way(new Vector3(1f, 2f, 3f), PoolArt.Turned, Vector3.one * 2f);
        Vector3 at = way.MultiplyPoint3x4(new Vector3(0f, 0f, 1f));
        Check("pool look: the length of a model, along z, becomes the length of our table, along x",
            (at - new Vector3(3f, 2f, 3f)).magnitude < 1e-5, $"{at}");
        Vector3 shine = PoolArt.FromMiddle(new V3(1.0, 0.5, 0.06));
        Check("pool look: lamps are mirrored from where the ball lies, in the axes of the models",
            (shine - new Vector3(-0.5f, 0f, 1f)).magnitude < 1e-6, $"{shine}");
        Vector3 back = PoolModel.Way(Vector3.zero, PoolArt.Turned, Vector3.one).MultiplyPoint3x4(shine);
        Check("pool look: which is the same place on the table", (back - PoolAxes.ToUnity(new V3(1.0, 0.5, 0.0))).magnitude < 1e-5, $"{back}");
    }

    /// <summary>What was put together for one visit is there for the next one, and its file is read once.</summary>
    private static void Kept()
    {
        ModelFile file = ModelFile.Read(ModelStock.Load("lever"));
        string part = file.Nodes[0].Name;
        var read = new TaskCompletionSource<ModelFile>();
        int asked = 0;
        Task<ModelFile> source = read.Task;
        var merges = new PoolMerges(_ =>
        {
            asked++;
            return source;
        });
        Task<PoolModel> first = merges.Of("a", part, null, ""), other = merges.Of("a", part, _ => false, "nothing");
        Check("pool look: a model is put together as soon as its file is read", !first.IsCompleted && merges.Done == 0);
        read.SetResult(file);
        Check("pool look: and whoever waits for it hears of each piece", first.Wait(5000) && first.Result != null && other.Wait(5000)
            && other.Result == null && SpinWait.SpinUntil(() => merges.Done == 2, 5000), $"{merges.Done}");
        merges.ForgetFailed();
        Check("pool look: at the next visit all of it is there at once", ReferenceEquals(merges.Of("a", part, null, ""), first)
            && ReferenceEquals(merges.Of("a", part, _ => false, "nothing"), other) && asked == 2 && first.IsCompleted);

        source = Task.FromException<ModelFile>(new InvalidOperationException("no memory left"));
        Task<PoolModel> bad = merges.Of("b", part, null, "");
        bool isBad = SpinWait.SpinUntil(() => merges.Done == 3, 5000) && bad.IsFaulted;
        Check("pool look: one that went wrong isn't begun again in each picture", isBad && ReferenceEquals(merges.Of("b", part, null, ""), bad));
        source = read.Task;
        merges.ForgetFailed();
        Task<PoolModel> again = merges.Of("b", part, null, "");
        Check("pool look: but at the next visit", Task.WaitAny(new Task[] { again }, 5000) == 0 && !again.IsFaulted && again.Result != null);
    }

    /// <summary>What is prepared at the wall has the names that the table asks for later, or it would come too late.</summary>
    private static void Wanted()
    {
        string wrong = null, all = null;
        foreach (TablePlan table in Tables)
        {
            var pieces = PoolArt.PiecesOf(table.Kind).ToArray();
            wrong ??= pieces.Select(piece => piece.Model + piece.Part + piece.Word).Distinct().Count() != pieces.Length
                ? $"{table.Name}: two pieces have the same name" : null;
            foreach ((string model, string part, Predicate<string> wants, string word) in pieces)
            {
                if (TryModel(model, out ModelFile file))
                {
                    wrong ??= PoolModel.Of(file, part, wants) == null ? $"{table.Name}: there is no {part} {word}" : null;
                }
            }
            bool Has(string part) => pieces.Any(piece => piece.Part == part);
            all ??= PoolArt.Held.Any(cue => !Has(PoolArt.CueOf(table.Kind, cue, false)) || !Has(PoolArt.CueOf(table.Kind, cue, true))) || !Has(PoolArt.LampOf(table.Kind))
                || table.HasPockets && !(Has(PoolArt.RackOf(table, PoolGame.EightBall)) && Has(PoolArt.RackOf(table, PoolGame.NineBall)))
                ? $"{table.Name} lacks something" : null;
        }
        None("everything that is prepared for a table is in the models", ref wrong);
        None("and all cues, the lamp and the frames for both racks are prepared", ref all);
    }

    /// <summary>A model that comes a second later has to be where the plain shape was, as large, and the same way round.</summary>
    private static void InPlace()
    {
        string wrong = null;
        // The corners of the plain racks are sharp, those of the models are round.
        var pieces = new List<(string File, string Name, TennisShape Plain, bool IsTurned, float Off, float Stretch)>
        {
            (PoolArt.Cues, "RestCross", PoolTableShape.Rest(false), false, 0.02f, 1f),
                (PoolArt.Cues, "RestSpider", PoolTableShape.Rest(true), false, 0.03f, 1f),
            (PoolArt.Cues, "Chalk", PoolTableShape.Chalk(), false, 0.004f, 1f),
        };
        foreach (TablePlan table in Tables)
        {
            foreach (CueKind cue in PoolArt.Held)
            {
                float stretch = PoolArt.CueStretch(table.Kind, cue);
                pieces.Add((PoolArt.Cues, PoolArt.CueOf(table.Kind, cue, false), PoolTableShape.Cue(table, cue, false), false, 0.004f, stretch));
                pieces.Add((PoolArt.Cues, PoolArt.CueOf(table.Kind, cue, true), PoolTableShape.Cue(table, cue, true), false, 0.004f, stretch));
            }
            if (table.HasPockets)
            {
                pieces.Add((PoolArt.Balls, PoolArt.RackOf(table, PoolGame.EightBall), PoolTableShape.Rack(table, false), true, 0.045f, 1f));
            }
        }
        pieces.Add((PoolArt.Balls, PoolArt.RackOf(TablePlan.Of(TableSize.Pool9), PoolGame.NineBall),
            PoolTableShape.Rack(TablePlan.Of(TableSize.Pool9), true), true, 0.045f, 1f));
        foreach ((string from, string name, TennisShape plain, bool isTurned, float off, float stretch) in pieces)
        {
            if (!TryModel(from, out ModelFile file))
            {
                continue;
            }
            PoolModel model = PoolModel.Of(file, name);
            if (model == null)
            {
                wrong ??= $"there is no {name}";
                continue;
            }
            Matrix4x4 way = PoolModel.Way(Vector3.zero, isTurned ? PoolArt.Turned : new Quaternion(0f, 0f, 0f, 1f), new Vector3(1f, 1f, stretch));
            Bounds(model.Places.Select(at => way.MultiplyPoint3x4(at)), out Vector3 low, out Vector3 high);
            Bounds(plain.Corners, out Vector3 plainLow, out Vector3 plainHigh);
            wrong ??= Most(low - plainLow) > off || Most(high - plainHigh) > off
                ? $"{name} is from {low * 1000} to {high * 1000} mm, the plain one from {plainLow * 1000} to {plainHigh * 1000}" : null;
        }
        None("models are where the plain shapes were", ref wrong);
    }

    private static float Most(Vector3 off) => Math.Max(Math.Abs(off.x), Math.Max(Math.Abs(off.y), Math.Abs(off.z)));

    private static void Bounds(IEnumerable<Vector3> places, out Vector3 low, out Vector3 high)
    {
        low = Vector3.one * 1e9f;
        high = -low;
        foreach (Vector3 at in places)
        {
            low = new Vector3(Math.Min(low.x, at.x), Math.Min(low.y, at.y), Math.Min(low.z, at.z));
            high = new Vector3(Math.Max(high.x, at.x), Math.Max(high.y, at.y), Math.Max(high.z, at.z));
        }
    }

    /// <summary>The models are made by others and come later. As soon as they are in the plugin, they are measured, too.</summary>
    private static bool TryModel(string name, out ModelFile file)
    {
        file = Array.IndexOf(typeof(ModelStock).Assembly.GetManifestResourceNames(), $"HundoBuddy.{name}.hba") >= 0
            ? ModelFile.Read(ModelStock.Load(name)) : null;
        return file != null;
    }

    // ---------- Sounds of our own ----------

    private static void Knocks()
    {
        byte[][] all = PoolKnocks.MakeAll();
        string wrong = all.Length != PoolKnocks.Count ? "not all are made" : null;
        for (int i = 0; i < all.Length; i++)
        {
            double most = 0, sum = 0;
            for (int k = 0; k + 1 < all[i].Length; k += 2)
            {
                double one = BitConverter.ToInt16(all[i], k) / 32768.0;
                most = Math.Max(most, Math.Abs(one));
                sum += one * one;
            }
            double end = Math.Abs(BitConverter.ToInt16(all[i], all[i].Length - 2) / 32768.0),
                begin = Math.Abs(BitConverter.ToInt16(all[i], 0) / 32768.0);
            wrong ??= most > 0.95 ? $"{i} is too loud: {most:0.00}" : most < 0.2 || Math.Sqrt(sum / (all[i].Length / 2)) < 0.004
                ? $"{i} isn't heard" : null;
            wrong ??= end > 0.01 || begin > 0.05 ? $"{i} begins or ends with a click" : null;
            wrong ??= all[i].Length / 2.0 / PoolBank.Rate is < 0.1 or > 0.7 ? $"{i} is too short or too long" : null;
        }
        None("our own knocks are heard and don't click", ref wrong);
        foreach (PoolTone tone in Enum.GetValues(typeof(PoolTone)))
        {
            bool isRecorded = tone is PoolTone.Chalk or PoolTone.CueIn or PoolTone.CueOut or PoolTone.None;
            int ways = (PoolKnocks.Of(tone) >= 0 ? 1 : 0) + (PoolSpeaker.NoteOf(tone) != null ? 1 : 0) + (isRecorded ? 1 : 0);
            wrong ??= ways != 1 ? $"{tone} comes from {ways} places" : null;
        }
        None("every tone has one source", ref wrong);
        float usual = (float)PoolBank.Loud(2.0);
        Check("pool look: as loud as the recipe says", Math.Abs(PoolSpeaker.Volume(0.4f, usual, 2.0, false) - 0.4f) < 1e-6
            && Math.Abs(PoolSpeaker.Volume(0.4f, 0f, 2.0, false) - 0.4f) < 1e-6);
        Check("pool look: louder for those that were left out, by 3 dB at most",
            Math.Abs(PoolSpeaker.Volume(0.4f, usual * 1.2f, 2.0, false) - 0.48f) < 1e-5 && PoolSpeaker.Volume(0.4f, usual * 9f, 2.0, false) < 0.57f);
        Check("pool look: a hard landing is louder than a soft one", PoolSpeaker.Volume(1f, 0f, 3.0, true) > PoolSpeaker.Volume(1f, 0f, 0.3,
            true) && PoolSpeaker.Volume(0.3f, 0f, 0.0, true) == 0.3f);
    }

    /// <summary>The sound of a strike is ordered before it comes. It must come once: not twice, not never, and not after he stopped.</summary>
    private static void Strikes()
    {
        const double Mixer = 0.064, Picture = 1.0 / 90;
        var order = new StrikeOrder();
        var chance = new System.Random(5);
        int given = 0;
        void Go(double at, double trembles)
        {
            for (double now = at - 0.15; now < at; now += Picture)
            {
                double when = at + trembles * (chance.NextDouble() - 0.5);
                if (order.IsNew(when, false, now, Mixer))
                {
                    order.Give(when, false);
                    given++;
                }
            }
        }
        Go(1.0, 0.002);
        Check("pool look: a strike that comes as expected is ordered once", given == 1, $"{given}");
        Check("pool look: and not heard again when it has come", order.Is(1.003, false) && !order.IsGiven && !order.Is(1.003, false));
        given = 0;
        Go(3.0, 0.03);
        Check("pool look: a hand that changes its mind orders it anew", given is > 2 and < 14, $"{given}");
        Check("pool look: a tip that slips is heard slipping", !order.Is(3.0, true));
        order = default;
        order.Give(5.0, false);
        Check("pool look: too late to change what is being mixed", !order.IsNew(5.02, false, 4.99, Mixer)
            && order.IsNew(5.02, false, 4.90, Mixer) && order.IsNew(5.0, true, 4.90, Mixer));
        Check("pool look: one that never came is forgotten", order.IsNew(9.0, false, 8.9, Mixer) && !order.Is(9.0, false));
    }

    // ---------- How often something is drawn ----------

    private static void Budget()
    {
        bool isIn = TryModel(PoolArt.Tables, out ModelFile file);
        string wrong = null, worst = "";
        int most = 0;
        foreach (TablePlan table in Tables)
        {
            int body = 6, lines = 3, lamp = 4, tray = 4; // What the models of December have at most.
            if (isIn)
            {
                PoolModel whole = PoolModel.Of(file, PoolArt.KeyOf(table.Kind), PoolArt.IsBody),
                    hanging = PoolModel.Of(file, PoolArt.LampOf(table.Kind));
                PoolGame game = table.Balls switch { BallSet.Snooker => PoolGame.Snooker, BallSet.Blackball => PoolGame.Blackball,
                    BallSet.Carom => PoolGame.Practice, _ => PoolGame.Straight };
                PoolModel marks = PoolModel.Of(file, PoolArt.KeyOf(table.Kind), node => PoolArt.IsMark(node, game));
                wrong ??= whole == null || hanging == null || marks == null
                    ? $"{table.Name} has no {(whole == null ? "model" : hanging == null ? "lamp" : "lines")}" : null;
                if (whole == null || hanging == null || marks == null)
                {
                    continue;
                }
                PoolModel shelf = PoolModel.Of(file, PoolArt.KeyOf(table.Kind), PoolArt.IsTray);
                (body, lines, lamp, tray) = (whole.Looks.Length, marks.Looks.Length, hanging.Looks.Length, shelf?.Looks.Length ?? 0);
                int seen = TrianglesOf(PoolModel.Of(file, PoolArt.KeyOf(table.Kind))), more = shelf == null ? 0 : TrianglesOf(shelf);
                wrong ??= seen > 26_300 || more > 1_200 ? $"the {table.Name} has {seen} triangles, {more} of them on its shelf" : null;
                float along = whole.Places.Max(at => at.z) - whole.Places.Min(at => at.z),
                    across = whole.Places.Max(at => at.x) - whole.Places.Min(at => at.x), low = whole.Places.Min(at => at.y);
                wrong ??= Math.Abs(along - table.OuterLength) > 0.05 || Math.Abs(across - table.OuterWidth) > 0.05
                    ? $"the model of the {table.Name} is {along:0.000} x {across:0.000}" : null;
                wrong ??= Math.Abs(low + table.BedHeight) > 0.01 ? $"the model of the {table.Name} stands {low:0.000} below its cloth" : null;
            }
            // Balls, chalk, two flat sheets, two cues, two rests, two hands, the frame of a rack, the two boards
            // with letters, dots and paper, the view from above, the bar of chalk.
            int all = body + lines + lamp + tray + PoolBalls.Count(PoolBallShape.BallsOf(table.Balls)) + 1 + 2 + 2 + 2 + 2 + 2 * 3 + 3 + 1;
            worst = all > most ? $"{all} at the {table.Name}: {body} table, {lines} lines, {lamp} lamp, {tray} shelf" : worst;
            most = Math.Max(most, all);
        }
        None("the models have the parts and the sizes that we ask for", ref wrong);
        Check("pool look: at most 60 draw calls for the pool", most <= 60, worst + (isIn ? "" : ", by the plan"));
    }

    private static int TrianglesOf(PoolModel model) => model.Parts.Sum(part => part.Length) / 3;
}
