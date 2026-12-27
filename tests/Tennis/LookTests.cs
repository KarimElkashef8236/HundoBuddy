using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddyTests.Tennis;

/// <summary>What one sees and hears at the table: shapes, textures, sounds, layouts and words.</summary>
internal static class LookTests
{
    public static void Run()
    {
        Shapes();
        Sizes();
        Hall();
        Textures();
        Ball();
        Glow();
        Hands();
        Quiet();
        SoundTests.Run();
        PanelTests.Run();
        CourtTests.Run();
        LookPictures.Write();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("tennis look: " + name, ok, detail);

    private static bool Near(float a, float b, float by = 1e-4f) => Math.Abs(a - b) <= by;

    // ---------- Shapes ----------

    private static void Shapes()
    {
        var all = new Dictionary<string, TennisShape>
        {
            ["table"] = TennisShapes.Table(), ["top"] = TennisShapes.TableTop(), ["net"] = TennisShapes.Net(), ["ball"] = TennisShapes.Ball(),
            ["marks"] = TennisShapes.Marks(), ["rings"] = TennisShapes.Rings(), ["shade"] = TennisShapes.Shade(), ["hall"] = TennisShapes.Hall(),
            ["bat glove"] = TennisShapes.BatGlove(),
        };
        foreach (BatKind kind in Enum.GetValues(typeof(BatKind)))
        {
            all["bat " + kind] = TennisShapes.Bat(kind);
        }
        foreach (TennisShapes.Grip grip in Enum.GetValues(typeof(TennisShapes.Grip)))
        {
            all["glove " + grip] = TennisShapes.Glove(grip);
        }
        string broken = string.Join(", ", all.Where(one => !IsSound(one.Value)).Select(one => one.Key));
        Check("every shape is whole", broken.Length == 0, broken);

        string[] solid = { "ball", "marks", "bat glove", "bat AllRound", "bat Spinny", "bat Slow", "bat LongPimples", "bat Anti", "glove Open", "glove Closed", "glove Points" };
        // The hollow end of a sleeve faces in, that is 1 % of a glove. A single finger the wrong way round would be 5 %.
        string inside = string.Join(", ", solid.Where(name => Outward(all[name]) < (name.Contains("glove") ? 0.98 : 1.0)).Select(name => $"{name} {Outward(all[name]):0.00}"));
        Check("every side faces out", inside.Length == 0, inside);
        var mirrored = new TennisShape();
        mirrored.Add(TennisShapes.Glove(TennisShapes.Grip.Open), isMirrored: true);
        Check("also those of the left hand", Outward(mirrored) > 0.98 && mirrored.Corners.Count == all["glove Open"].Corners.Count);
        foreach (string name in new[] { "top", "shade" })
        {
            Check($"{name} is seen from above", Normals(all[name]).All(way => way.y > 0f));
        }
        int corners = all.Values.Sum(shape => shape.Corners.Count);
        Check("all of it together is small", corners < 30000 && all["hall"].Corners.Count < 8000, $"{corners} corners");
    }

    private static bool IsSound(TennisShape shape)
    {
        bool ok = shape.Corners.Count == shape.Colors.Count && shape.Order.Count % 3 == 0 && shape.Order.Count > 0
            && (shape.Spots.Count == 0 || shape.Spots.Count == shape.Corners.Count)
            && shape.Order.All(index => index >= 0 && index < shape.Corners.Count);
        foreach (Vector3 at in shape.Corners)
        {
            ok &= Math.Abs(at.x) < 10f && Math.Abs(at.y) < 10f && Math.Abs(at.z) < 10f; // Also false for what isn't a number.
        }
        foreach (Color color in shape.Colors)
        {
            ok &= color.r is >= 0f and <= 1.2f && color.g is >= 0f and <= 1.2f && color.b is >= 0f and <= 1.2f && color.a is >= 0f and <= 1f;
        }
        return ok;
    }

    private static IEnumerable<Vector3> Normals(TennisShape shape)
    {
        for (int i = 0; i < shape.Order.Count; i += 3)
        {
            Vector3 a = shape.Corners[shape.Order[i]];
            yield return Vector3.Cross(shape.Corners[shape.Order[i + 1]] - a, shape.Corners[shape.Order[i + 2]] - a);
        }
    }

    /// <summary>The share of triangles that face away from the middle of the piece they belong to.</summary>
    private static double Outward(TennisShape shape)
    {
        var known = new Dictionary<(int, int, int), int>();
        var joined = new List<int>();
        int Root(int i)
        {
            while (joined[i] != i)
            {
                i = joined[i];
            }
            return i;
        }
        var index = new int[shape.Corners.Count];
        for (int i = 0; i < index.Length; i++)
        {
            Vector3 at = shape.Corners[i];
            var key = ((int)Math.Round(at.x * 1e6), (int)Math.Round(at.y * 1e6), (int)Math.Round(at.z * 1e6));
            if (!known.TryGetValue(key, out index[i]))
            {
                known[key] = index[i] = joined.Count;
                joined.Add(index[i]);
            }
        }
        for (int i = 0; i < shape.Order.Count; i++)
        {
            joined[Root(index[shape.Order[i]])] = Root(index[shape.Order[i - i % 3]]);
        }
        var middles = new Dictionary<int, (Vector3 Sum, int Count)>();
        for (int i = 0; i < index.Length; i++)
        {
            middles.TryGetValue(Root(index[i]), out (Vector3 Sum, int Count) one);
            middles[Root(index[i])] = (one.Sum + shape.Corners[i], one.Count + 1);
        }
        int all = 0, outward = 0, at3 = 0;
        foreach (Vector3 way in Normals(shape))
        {
            Vector3 a = shape.Corners[shape.Order[at3]], b = shape.Corners[shape.Order[at3 + 1]], c = shape.Corners[shape.Order[at3 + 2]];
            (Vector3 sum, int count) = middles[Root(index[shape.Order[at3]])];
            at3 += 3;
            if (way.sqrMagnitude < 1e-22f)
            {
                continue; // The tip of a rod: two corners in one place.
            }
            all++;
            outward += Vector3.Dot(way, (a + b + c) / 3f - sum / count) > 0f ? 1 : 0;
        }
        return (double)outward / all;
    }

    private static (Vector3 Low, Vector3 High) Bounds(TennisShape shape)
    {
        Vector3 low = shape.Corners[0], high = low;
        foreach (Vector3 at in shape.Corners)
        {
            low = Vector3.Min(low, at);
            high = Vector3.Max(high, at);
        }
        return (low, high);
    }

    private static void Sizes()
    {
        (Vector3 low, Vector3 high) = Bounds(TennisShapes.TableTop());
        Check("the top is 2.74 x 1.525 m", Near(high.z - low.z, 2.74f) && Near(high.x - low.x, 1.525f) && Near(high.y, 0f) && Near(low.y, 0f));
        (low, high) = Bounds(TennisShapes.Table());
        Check("the table stands on the floor", low.y >= -0.7601f && low.y < -0.755f && high.y < 0.16f, $"{low.y:0.000} to {high.y:0.000}");
        bool isBelow = TennisShapes.Table().Corners.All(at => at.y < -0.0005f || Math.Abs(at.x) > 0.9f);
        Check("nothing but the posts reaches above the top", isBelow);
        (low, high) = Bounds(TennisShapes.Net());
        Check("the net is 15.25 cm high and 1.83 m wide", Near(low.y, 0f) && Near(high.y, 0.1525f) && Near(high.x, 0.915f) && Near(low.x, -0.915f));
        (low, high) = Bounds(TennisShapes.Ball());
        Check("the ball is 40 mm wide", Near(high.x - low.x, 0.04f, 3e-4f) && Near(high.y - low.y, 0.04f));

        Vector2[] edge = TennisShapes.BladeEdge();
        float wide = edge.Max(at => at.x) - edge.Min(at => at.x), tall = edge.Max(at => at.y) - edge.Min(at => at.y);
        Check("the blade is 150 x 158 mm, around its middle",
            Near(wide, 0.150f, 5e-4f) && Near(tall, 0.158f, 5e-4f) && Near(edge.Max(at => at.y), 0.079f, 3e-4f), $"{wide:0.0000} x {tall:0.0000}");
        TennisShape bat = TennisShapes.Bat(BatKind.AllRound);
        (low, high) = Bounds(bat);
        Check("the bat is a bat", Near(low.y, -TennisShapes.HandleEnd) && high.z < 0.013f && low.z > -0.013f);
        Color red = Hit(bat, new Vector3(0f, 0.02f, 1f), Vector3.back), black = Hit(bat, new Vector3(0f, 0.02f, -1f), Vector3.forward);
        Check("red is on the side of +z, black on the other", red.r > 4f * red.b && Math.Abs(black.r - black.b) < 0.02f && black.r < 0.05f, $"{red} {black}");
    }

    /// <summary>The colour that a ray sees first, only from a side's front.</summary>
    private static Color Hit(TennisShape shape, Vector3 from, Vector3 way)
    {
        float nearest = float.MaxValue;
        Color color = default;
        for (int i = 0; i < shape.Order.Count; i += 3)
        {
            Vector3 a = shape.Corners[shape.Order[i]], b = shape.Corners[shape.Order[i + 1]], c = shape.Corners[shape.Order[i + 2]];
            Vector3 normal = Vector3.Cross(b - a, c - a);
            float facing = Vector3.Dot(normal, way);
            if (facing >= -1e-12f)
            {
                continue;
            }
            float far = Vector3.Dot(a - from, normal) / facing;
            Vector3 at = from + way * far;
            bool isIn = Vector3.Dot(Vector3.Cross(b - a, at - a), normal) >= 0f && Vector3.Dot(Vector3.Cross(c - b, at - b), normal) >= 0f
                && Vector3.Dot(Vector3.Cross(a - c, at - c), normal) >= 0f;
            if (isIn && far > 0f && far < nearest)
            {
                nearest = far;
                color = shape.Colors[shape.Order[i]];
            }
        }
        color.a = nearest;
        return color;
    }

    private static void Hall()
    {
        TennisShape hall = TennisShapes.Hall();
        var eyes = new[] { new Vector3(-2.2f, 0.8f, -1.4f), new Vector3(2.1f, 0.8f, -1.4f), new Vector3(0.3f, 0.1f, -3.2f) };
        var random = new System.Random(5);
        int holes = 0, far = 0;
        for (int i = 0; i < 240; i++)
        {
            Vector3 way = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f).normalized;
            float hit = Hit(hall, eyes[i % eyes.Length], way).a;
            holes += hit == float.MaxValue ? 1 : 0;
            far += hit is > 7f and < float.MaxValue ? 1 : 0;
        }
        Check("the hall is closed, seen from inside", holes == 0 && far == 0, $"{holes} holes");
        Check("its walls are dark and nearly even", hall.Colors.All(color => color.a == 1f) && !hall.Corners.Where((at, i) =>
            hall.Colors[i].maxColorComponent > (at.y > TennisShapes.HallFloor + 0.01f ? 0.045f : 0.16f)).Any());

        // What stands in it, in the ship's axes. The table's x is the ship's -z, its z the ship's x.
        Vector3 InShip(Vector3 at) => new(at.z - 0.05f, at.y - 0.05f, -at.x - 1.43f);
        bool fits = true;
        foreach (Vector3 corner in BoardCorners().Concat(PanelTests.Corners()).Concat(TennisShapes.Table().Corners))
        {
            Vector3 at = InShip(corner);
            float slope = Mathf.Clamp01((at.y - TennisShapes.HallEaves) / (TennisShapes.HallTop - TennisShapes.HallEaves));
            fits &= at.y >= TennisShapes.HallFloor && at.y < TennisShapes.HallTop && at.z > TennisShapes.HallBack && at.z < TennisShapes.HallFront
                && at.x > Mathf.Lerp(TennisShapes.HallLeft, -TennisShapes.HallSlope, slope) + 0.02f
                && at.x < Mathf.Lerp(TennisShapes.HallRight, TennisShapes.HallSlope, slope) - 0.02f;
        }
        Check("table, boards and panel have room in it", fits);
    }

    private static IEnumerable<Vector3> BoardCorners()
    {
        double lean = 12 * Math.PI / 180;
        foreach (int end in new[] { -1, 1 })
        {
            foreach (int up in new[] { -1, 1 })
            {
                float high = up * TennisBoardLayout.Height / 2000f;
                yield return new Vector3(TennisBoardLayout.Width / 2000f, 1.62f + high * (float)Math.Cos(lean), end * (2.55f - high * (float)Math.Sin(lean)));
                yield return new Vector3(-TennisBoardLayout.Width / 2000f, 1.62f + high * (float)Math.Cos(lean), end * (2.55f - high * (float)Math.Sin(lean)));
            }
        }
    }

    // ---------- Textures ----------

    private static void Textures()
    {
        Color32[] top = TennisPaint.TableTop();
        bool IsWhite(double along, double across)
        {
            Color32 at = top[(int)(across / 1.525 * TennisPaint.TopHeight) * TennisPaint.TopWidth + (int)(along / 2.74 * TennisPaint.TopWidth)];
            return at.r > 200 && at.g > 200 && at.b > 200;
        }
        Check("lines of 20 mm all around", IsWhite(0.001, 0.7) && IsWhite(0.018, 0.7) && !IsWhite(0.022, 0.7) && IsWhite(2.739, 0.7) && IsWhite(1.0, 0.001)
            && IsWhite(1.0, 0.018) && !IsWhite(1.0, 0.022) && IsWhite(1.0, 1.524) && !IsWhite(1.0, 1.502));
        Check("a thin one along the middle, none under the net", IsWhite(0.6, 0.7625) && !IsWhite(0.6, 0.7655) && !IsWhite(0.6, 0.7595) && !IsWhite(1.37, 0.4));
        Color32 blue = top[300 * TennisPaint.TopWidth + 500];
        Check("the rest is dark blue-green", blue.b > blue.g && blue.g > 2 * blue.r && blue.b < 110, $"{blue.r} {blue.g} {blue.b}");
        Check("nothing in it can be seen through", top.All(pixel => pixel.a == 255));

        Color32[] net = TennisPaint.Net();
        byte Solid(int x, double up) => net[(int)(up / 0.1525 * TennisPaint.NetRows) * TennisPaint.NetWidth + x].a;
        Check("the net has a band of 15 mm on top", Solid(32, 0.151) == 255 && Solid(32, 0.139) == 255 && Solid(32, 0.135) == 0);
        int open = net.Count(pixel => pixel.a < 20);
        Check("and is mostly holes", open > net.Length * 0.60 && open < net.Length * 0.80, $"{100.0 * open / net.Length:0} % open");
    }

    // ---------- The ball ----------

    private static void Ball()
    {
        // A quarter turn around y takes z to x.
        Quaternion turned = Quaternion.identity;
        for (int i = 0; i < 90; i++)
        {
            turned = TennisLook.Spun(turned, new Vector3(0f, (float)Math.PI / 2f, 0f), 1f / 90f);
        }
        Vector3 at = turned * Vector3.forward;
        Check("marks turn by the real spin", (at - Vector3.right).magnitude < 1e-3f, at.ToString("0.000"));
        for (int i = 0; i < 100000; i++)
        {
            turned = TennisLook.Spun(turned, new Vector3(60f, -31f, 12f), 0.011f);
        }
        float size = turned.x * turned.x + turned.y * turned.y + turned.z * turned.z + turned.w * turned.w;
        Check("and never grow", Near(size, 1f, 1e-3f), $"{size:0.00000}");
        Check("a still ball keeps its marks still", TennisLook.Spun(turned, Vector3.zero, 0.01f) == turned);

        // Flying along z, a topspin moves the top of the ball ahead: around x.
        Check("topspin and backspin", TennisLook.Over(new Vector3(0f, 1f, 5f), new Vector3(20f * 2f * Mathf.PI, 0f, 0f)) is > 19.9f and < 20.1f
            && TennisLook.Over(new Vector3(0f, 1f, -5f), new Vector3(20f * 2f * Mathf.PI, 0f, 0f)) < -19.9f
            && TennisLook.Over(new Vector3(0f, 1f, 5f), new Vector3(0f, 100f, 0f)) == 0f && TennisLook.Over(Vector3.zero, Vector3.one) == 0f);

        bool onTable = TennisLook.ShadeOf(new Vector3(0.5f, 0.4f, 1.2f), out Vector3 below, out float up);
        Check("its shade is on the table", onTable && Near(up, 0.4f) && below.y is > 0f and < 0.005f && Near(below.x, 0.5f));
        onTable = TennisLook.ShadeOf(new Vector3(0.8f, 0.4f, 1.2f), out below, out up);
        Check("or on the floor beside it", !onTable && Near(up, 1.16f) && below.y is > -0.76f and < -0.75f);
        Check("or under it", !TennisLook.ShadeOf(new Vector3(0f, -0.3f, 0f), out _, out up) && Near(up, 0.46f));

        float most = 0f, end = 0f;
        for (float time = 0f; time < 0.4f; time += 0.001f)
        {
            most = Math.Max(most, TennisShapes.Swing(time));
            end = time >= 0.3f ? Math.Max(end, Math.Abs(TennisShapes.Swing(time))) : end;
        }
        Check("the net swings out once and is still after 0.3 s", most is > 0.98f and <= 1f && end == 0f && TennisShapes.Swing(-1f) == 0f);
        float peak = 0f;
        for (float height = 0f; height <= 1f; height += 0.02f)
        {
            peak = Math.Max(peak, TennisShapes.Bulge(0f, height));
        }
        Check("most in its middle, not at all at the table", peak is > 0.8f and < 1.05f && TennisShapes.Bulge(0f, 0f) == 0f && TennisShapes.Bulge(0.6f, 0.5f) < 0.01f, $"{peak:0.00}");
    }

    private static void Glow()
    {
        var glow = new TennisGlow();
        var eyes = new Vector3(0.1f, 0.8f, -2.1f);
        int[] order = TennisGlow.Order();
        Check("the glow's triangles use its corners", order.All(index => index is >= 0 and < TennisGlow.Corners) && order.Distinct().Count() == TennisGlow.Corners);

        double time = 0;
        Vector3 At(double t) => new(0.2f, 0.3f + 0.5f * (float)Math.Sin(3 * t), (float)(1.3 - 6 * t));
        for (; time < 0.3; time += 0.011)
        {
            glow.Step(At(time), time, eyes, 0f);
        }
        time -= 0.011;
        int first = 2 * TennisGlow.Around, last = TennisGlow.Corners - 2;
        Vector3 head = (glow.Places[first] + glow.Places[first + 1]) / 2f, tail = (glow.Places[last] + glow.Places[last + 1]) / 2f;
        Check("the trail begins at the ball and ends where it was 0.1 s ago", (head - At(time)).magnitude < 1e-4f && (tail - At(time - 0.1)).magnitude < 3e-3f,
            $"{(tail - At(time - 0.1)).magnitude:0.0000}");
        Check("half as wide as the ball, and gone at its end", Near((glow.Places[first] - glow.Places[first + 1]).magnitude, 0.02f)
            && Near(glow.Colors[first].a, 0.35f) && Near(glow.Colors[last].a, 0f));
        Check("white without spin", glow.Colors[first].r == 1f && glow.Colors[first].b == 1f);
        for (int i = 0; i < 20; i++)
        {
            time += 0.011;
            glow.Step(At(time), time, eyes, 45f);
        }
        Check("a hint of orange with much topspin", glow.Colors[first].b < 0.8f && glow.Colors[first].r == 1f);
        glow.Step(new Vector3(0f, 0.3f, -1.5f), time + 0.011, eyes, 0f);
        Check("no trail when the ball is put somewhere else", (glow.Places[last] - new Vector3(0f, 0.3f, -1.5f)).magnitude < 0.02f);

        // Straight at the eyes, standing still, right in the eyes, twice the same moment, and time going back.
        bool ok = true;
        var odd = new (Vector3 At, double Time)[] { (eyes, 1), (eyes, 1), (Vector3.zero, 1.01), (Vector3.zero, 1.02), (Vector3.zero, 0.5), (Vector3.up * 0.001f, 0.51) };
        foreach ((Vector3 place, double moment) in odd)
        {
            glow.Step(place, moment, eyes, -30f);
            ok &= glow.Places.All(corner => corner.magnitude < 5f);
        }
        Check("nothing odd breaks it", ok);

        int collected = GC.CollectionCount(0);
        for (int i = 0; i < 20000; i++)
        {
            glow.Step(At(i * 0.0001), 10 + i * 0.011, eyes, i % 60 - 30f);
        }
        Check("and it leaves no garbage", GC.CollectionCount(0) == collected);
    }

    // ---------- Hands ----------

    private static void Hands()
    {
        // Seen from above: a palm that faces up, fingers ahead. The tip is a little towards the thumb: right on the right hand.
        Vector3 tip = TennisShapes.PointTip;
        Vector3 right = TennisLook.Fingers(Vector3.up, new Vector3(tip.x, tip.y, tip.z), true, Vector3.back);
        Vector3 left = TennisLook.Fingers(Vector3.up, new Vector3(-tip.x, tip.y, tip.z), false, Vector3.back);
        Check("the fingers point ahead", (right - Vector3.forward).magnitude < 1e-3f && (left - Vector3.forward).magnitude < 1e-3f, $"{right} {left}");
        Check("and keep their way when nothing tells it", TennisLook.Fingers(Vector3.up, Vector3.up, true, Vector3.left) == Vector3.left);
        (_, Vector3 high) = Bounds(TennisShapes.Glove(TennisShapes.Grip.Points));
        Check("the finger that points ends at its tip", Near(high.z, tip.z, 2.5e-3f), $"{high.z:0.0000}");
        TennisShape glove = TennisShapes.BatGlove(), bat = TennisShapes.Bat(BatKind.AllRound);
        (Vector3 low, _) = Bounds(glove);
        Check("the hand leaves the blade free", glove.Corners.Count(at => at.y > -0.02f) == 0 && low.y < -0.13f);
        Check("the ball lies free in the open palm", TennisShapes.Glove(TennisShapes.Grip.Open).Corners.All(at => (at - new Vector3(0f, 0.035f, 0f)).magnitude > 0.0195f));
        Check("and in the closed one", TennisShapes.Glove(TennisShapes.Grip.Closed).Corners.All(at => (at - new Vector3(0f, 0.035f, 0f)).magnitude > 0.0195f));
        Check("the handle goes through the fist", bat.Corners.Any(at => at.y < low.y - 0.0f) || bat.Corners.Any(at => at.y < -0.15f));
    }

    // ---------- What the hall leaves out ----------

    private static void Quiet()
    {
        var fade = new HallFade();
        fade.Go(true, 0.5f);
        fade.Step(0.2f);
        bool ok = !fade.IsFull && !fade.HidesRoom && Near(fade.Share, 0.4f);
        fade.Step(0.1f);
        ok &= !fade.IsFull && fade.HidesRoom;
        fade.Step(5f);
        ok &= fade.IsFull && fade.Solid == 1f;
        Check("the hall fades in", ok);
        fade.Go(false, 0.3f);
        ok = !fade.IsFull && fade.HidesRoom && fade.Share == 1f;
        fade.Step(0.2f);
        ok &= !fade.HidesRoom && fade.Share > 0f;
        fade.Step(1f);
        Check("nothing is left out from the first moment of the fade out", ok && fade.Share == 0f);
        fade.Go(true, 0f);
        ok = fade.IsFull;
        fade.Go(false, 0f);
        Check("at once when it has to be", ok && fade.Share == 0f && !fade.IsFull);

        bool same = true;
        foreach (bool found in new[] { true, false })
        {
            var one = new GameSwitch();
            one.Take(found, wish: found);
            one.Hold(false, out bool isAgain);
            same &= !isAgain && one.Give(wish: found) == found;
        }
        Check("a switch of the game comes back as it was found", same);
        var water = new GameSwitch();
        water.Take(false, wish: true);
        water.Hold(false, out _);
        Check("also when somebody else had switched it off", !water.Give(wish: true));
        water.Take(false, wish: true);
        water.Hold(true, out _);
        Check("but not when the game has switched it on since", water.Give(wish: true));
        water.Take(false, wish: false);
        water.Hold(true, out bool again); // Somebody came up from an alien base.
        water.Hold(false, out bool once);
        Check("and as the game wants it, when that changed meanwhile", again && !once && water.Give(wish: true));
        water.Take(true, wish: true);
        Check("on or off", !water.Give(wish: false));

        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        Check("the game still has what the hall holds on to", typeof(WaterscapeVolumeOnCamera).GetMethod("OnPreCull", Hidden) != null
            && typeof(WaterscapeVolumeOnCamera).GetField("camera", Hidden)?.FieldType == typeof(Camera)
            && typeof(WaterSurfaceOnCamera).GetField("didRenderThisFrame", Hidden)?.FieldType == typeof(bool));
    }
}
