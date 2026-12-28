using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddyTests.Tennis;

/// <summary>
/// The modelled table and what stands around it: whether the files fit the numbers that the game is played with, whether the
/// net gives way and hides no more than the plain one, and whether frames, rods and stand have room wherever they are.
/// </summary>
internal static class CourtTests
{
    private static ModelFile _table, _court;

    public static void Run()
    {
        _table = ModelFile.Read(ModelStock.Load(TennisLook.TableModel));
        _court = ModelFile.Read(ModelStock.Load(TennisFrame.Model));
        Table();
        Net();
        Cover();
        Places();
        Sheets();
        Rods();
        Post();
        Room();
        Light();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("tennis court: " + name, ok, detail);

    private static bool Near(float a, float b, float by = 1e-4f) => Math.Abs(a - b) <= by;

    private static bool Near(Vector3 a, Vector3 b, float by = 2e-4f) => (a - b).magnitude <= by;

    private static bool Same(Quaternion a, Quaternion b) => Math.Abs(Quaternion.Dot(a, b)) > 0.999999f;

    private static ModelFile.Node Part(ModelFile file, string name) => file.Nodes.Single(node => node.Name == name);

    private static Vector3[] Points(ModelFile file, string name) => file.Shapes[Part(file, name).Shape].Places;

    private static float Number(Type type, string name) => (float)type.GetField(name, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);

    // ---------- The table ----------

    private static void Table()
    {
        string[] parts = { TennisLook.TablePart, TennisLook.NetPart, TennisLook.ShadePart };
        Check("table, net and shade hang on nothing else", parts.All(name => Part(_table, name) is var node && node.Parent < 0
            && node.Shape >= 0
            && Same(node.Turn, Quaternion.identity) && Near(node.Size, Vector3.one)));
        // The game moves the net's points in the axes of the table.
        Check("the net lies in the axes of the table, as the table does", Part(_table, TennisLook.NetPart).Place == Vector3.zero
            && Part(_table, TennisLook.TablePart).Place == Vector3.zero);

        Vector3[] all = Points(_table, TennisLook.TablePart), top = all.Where(at => Math.Abs(at.y) < 1e-4f).ToArray();
        float wide = top.Max(at => at.x) - top.Min(at => at.x), length = top.Max(at => at.z) - top.Min(at => at.z);
        // The rim is rounded, by less than 2 mm on each side.
        Check("its top is where the ball bounces", wide is > TennisPaint.Wide - 0.0045f and <= TennisPaint.Wide + 1e-4f
            && length is > TennisPaint.Long - 0.0045f and <= TennisPaint.Long + 1e-4f, $"{wide} x {length} m");
        Vector3[] slab = all.Where(at => at.y is > -0.02f and < 0.0005f && Math.Abs(at.z) > 0.2f).ToArray();
        Check("and as large as the rules want it", Near(slab.Max(at => at.x), TennisPaint.Wide / 2f, 3e-4f)
            && Near(slab.Min(at => at.x), -TennisPaint.Wide / 2f, 3e-4f)
            && Near(slab.Max(at => at.z), TennisPaint.Long / 2f, 3e-4f) && Near(slab.Min(at => at.z), -TennisPaint.Long / 2f, 3e-4f));
        Check("nothing stands on it but the net's posts", all.All(at => at.y < 0.0005f
            || Math.Abs(at.x) > TennisPaint.Wide / 2f - 0.06f && Math.Abs(at.z) < 0.08f));
        Check("its feet are on the floor", Near(all.Min(at => at.y), TennisShapes.FloorY, 0.002f));

        Vector3 down = Part(_table, TennisLook.ShadePart).Place;
        Vector3[] shade = Points(_table, TennisLook.ShadePart);
        Check("its shade is flat, and all of the table is above it", shade.All(at => Near(at.y, 0f)) && Near(down, new Vector3(0f, down.y, 0f))
            && shade.Max(at => at.x) > all.Max(at => at.x) && shade.Max(at => at.z) > all.Max(at => at.z));
        Shades(shade);
    }

    /// <summary>
    /// The shades of table and ball have to lie on what one sees as the floor, in all three surroundings: below it they are gone.
    /// </summary>
    private static void Shades(Vector3[] table)
    {
        ModelFile file = ModelFile.Read(ModelStock.Load("gamesroom"));
        ModelFile.Node floor = Part(file, "Floor");
        Vector3 middle = floor.Place + new Vector3(0f, TennisShapes.FloorY, 0f); // The room begins at its floor.
        Vector3[] room = file.Shapes[floor.Shape].Places.Select(at => at + middle).ToArray();
        int[][] sides = file.Shapes[floor.Shape].Parts;
        float highest = float.MinValue;
        int found = 0;
        for (int i = 0; i <= 8; i++)
        {
            for (int k = 0; k <= 8; k++)
            {
                float? here = TopOf(room, sides, Mathf.Lerp(table.Min(at => at.x), table.Max(at => at.x), i / 8f),
                    Mathf.Lerp(table.Min(at => at.z), table.Max(at => at.z), k / 8f));
                found += here == null ? 0 : 1;
                highest = Math.Max(highest, here ?? highest);
            }
        }
        // The hall's floor is that of the axes, and the ship's was measured under the table: 12 to 13 mm lower.
        foreach ((string where, float top, bool isInRoom) in new[] { ("in the games room", highest, true),
            ("in the dark hall", TennisShapes.HallFloor - HallRoom.Floor + TennisShapes.FloorY, false),
            ("in the ship", TennisShapes.FloorY - 0.012f, false) })
        {
            float over = table.Min(at => at.y) + TennisLook.ShadeAt(isInRoom).y - top;
            TennisLook.ShadeOf(new Vector3(1.5f, 0.3f, 0f), out Vector3 below, out _);
            float ball = CourtSums.OnFloor(below, isInRoom).y - top;
            Check("the table's shade can be seen " + where, over is > 0.002f and < 0.02f, $"{over * 1000f:0.0} mm over the floor");
            Check("and that of a ball beside the table " + where, ball is > 0.002f and < 0.02f, $"{ball * 1000f:0.0} mm");
        }
        Check("the games room has a floor everywhere below the table", found == 81 && highest > TennisShapes.FloorY + 0.005f,
            $"{found} places, {highest}");
    }

    /// <summary>The highest side over a place. Null when there is none.</summary>
    private static float? TopOf(Vector3[] places, int[][] sides, float x, float z)
    {
        float? top = null;
        foreach (int[] order in sides)
        {
            for (int i = 0; i < order.Length; i += 3)
            {
                if (Over(places[order[i]], places[order[i + 1]], places[order[i + 2]], x, z) is { } y && !(y <= top))
                {
                    top = y;
                }
            }
        }
        return top;
    }

    private static void Net()
    {
        Vector3[] still = Points(_table, TennisLook.NetPart), now = new Vector3[still.Length];
        Check("the net is as high and as wide as the one that the ball hits", Near(still.Max(at => at.y), TennisPaint.NetHeight, 3e-4f)
            && Near(still.Max(at => at.x), TennisShapes.NetHalf, 3e-4f) && Near(still.Min(at => at.x), -TennisShapes.NetHalf, 3e-4f)
                && still.All(at => Math.Abs(at.z) < 0.004f));
        Check("it has enough points to bend", still.Select(at => (int)Math.Round(at.x * 1000f)).Distinct().Count() > 30
            && still.Select(at => (int)Math.Round(at.y * 1000f)).Distinct().Count() > 5);

        TennisLook.Swing(still, now, 0.2f, 0f);
        Check("a net at rest is the one from the file", still.Zip(now, (a, b) => a == b).All(ok => ok));
        TennisLook.Swing(still, now, 0.2f, 0.03f);
        int most = Enumerable.Range(0, still.Length).OrderByDescending(i => now[i].z - still[i].z).First();
        float pushed = now[most].z - still[most].z;
        Check("it gives way by about 3 cm where it was hit", pushed is > 0.02f and < 0.035f && Math.Abs(still[most].x - 0.2f) < 0.03f,
            $"{pushed} m at {still[most]}");
        Check("and hardly at the posts, and never up or sideways", Enumerable.Range(0, still.Length).All(i => now[i].x == still[i].x
            && now[i].y == still[i].y
            && (Math.Abs(still[i].x) < 0.9f || Math.Abs(now[i].z - still[i].z) < 0.001f)));
        // Front and back of the band move together.
        var both = Enumerable.Range(0, still.Length).GroupBy(i => ((int)Math.Round(still[i].x * 2000f), (int)Math.Round(still[i].y * 10000f)))
            .Where(one => one.Max(i => still[i].z) - one.Min(i => still[i].z) > 0.001f).ToArray();
        Check("the band keeps its thickness", both.Length > 40 && both.All(one => Near(one.Max(i => now[i].z) - one.Min(i => now[i].z),
            one.Max(i => still[i].z) - one.Min(i => still[i].z), 2e-4f)), $"{both.Length} pairs");
    }

    /// <summary>How much of what is behind the net can't be seen: over the whole net, and over places as large as a ball.</summary>
    private static void Cover()
    {
        const int Rows = 1024;
        // The plain one: a picture as high as the net, one mesh wide.
        Color32[] plain = TennisPaint.Net();
        var before = new double[Rows];
        for (int y = 0; y < Rows; y++)
        {
            before[y] = Enumerable.Range(0, TennisPaint.NetWidth).Average(x => plain[y * TennisPaint.NetWidth + x].a / 255.0);
        }

        // The model: strings where its picture says so, and a band that nobody can look through.
        ModelFile.Node node = Part(_table, TennisLook.NetPart);
        ModelFile.Shape net = _table.Shapes[node.Shape];
        int strings = Array.FindIndex(node.Looks, look => _table.Looks[look].Kind == LookKind.Shade);
        Check("the strings are a look of their own, which is drawn after the ball", strings >= 0 && node.Looks.Length == 2);
        if (strings < 0)
        {
            return;
        }
        ModelPictures.Pixels picture = new ModelPictures().Unpack(_table, _table.Looks[node.Looks[strings]].Set + ".c");
        Vector3[] at = net.Parts[strings].Select(i => net.Places[i]).ToArray(), band = net.Parts[1 - strings].Select(i => net.Places[i]).ToArray();
        Vector2[] spots = net.Parts[strings].Select(i => net.Uvs[i]).ToArray();
        int low = Array.FindIndex(at, one => one.y == at.Min(a => a.y)), high = Array.FindIndex(at, one => one.y == at.Max(a => a.y));
        float bandFrom = band.Min(one => one.y);
        var after = new double[Rows];
        for (int y = 0; y < Rows; y++)
        {
            float up = (y + 0.5f) / Rows * TennisPaint.NetHeight;
            if (up >= bandFrom)
            {
                after[y] = 1.0;
            }
            else if (up >= at[low].y)
            {
                float v = spots[low].y + (spots[high].y - spots[low].y) * (up - at[low].y) / (at[high].y - at[low].y);
                int row = Math.Min((int)(v * picture.Height), picture.Height - 1);
                after[y] = Enumerable.Range(0, picture.Width).Average(x => picture.Bytes[(row * picture.Width + x) * 4] / 255.0);
            }
        }
        double was = before.Average(), now = after.Average();
        Check("the net hides no more than the plain one", now <= was + 0.005 && now > 0.1, $"{now:0.000}, was {was:0.000}");

        int ball = (int)Math.Round(2f * TennisShapes.BallRadius / TennisPaint.NetHeight * Rows);
        double worst = Enumerable.Range(0, Rows - ball).Max(y => after.Skip(y).Take(ball).Average() - before.Skip(y).Take(ball).Average());
        // Why 0.03: below its band the plain net of 0.7.0 hides 17 to 23 % of a ball, as its meshes happen to lie before it. So half of
        // that difference is lost in it. The table file of today comes to 0.029 and the next one to 0.005. If a later one comes over
        // the limit, its strings have become too thick: mend those, and leave the number.
        Check("nor anywhere behind it where a ball may be", worst < 0.03, $"{worst:0.000} more at the worst place");
    }

    // ---------- Frames and stand ----------

    /// <summary>The light on the parts was painted where they stand in the games room, so the file tells their places, too.</summary>
    private static void Places()
    {
        float up = Number(typeof(TennisBoard), "_up"), along = Number(typeof(TennisBoard), "_along"), lean = Number(typeof(TennisBoard), "_lean");
        CourtSums.Hanging hang = CourtSums.Hang(up, along, lean, isInRoom: true, isLowEnd: false);
        ModelFile.Node frame = Part(_court, "Frame"), rods = Part(_court, "Rods");
        Check("the frame is made for the place of the board", Near(frame.Place, new Vector3(0f, up, along))
            && Same(frame.Turn, CourtSums.Tilt(-lean)));
        Check("its rods go from the pins to the ceiling", Near(Part(_court, "Eyes").Place, hang.Pin)
            && Near(rods.Place, new Vector3(0f, hang.RodFrom, hang.Pin.z))
            && Near(rods.Size.y, hang.RodLong, 5e-4f)
                && Near(Part(_court, "Roses").Place, new Vector3(0f, hang.RodFrom + hang.RodLong, hang.Pin.z)),
                $"{hang.Pin} {hang.RodLong}");
        Vector3[] rod = Points(_court, "Rods"), tube = Points(_court, "Tube");
        Check("rods and tube are a metre long and can be stretched", Near(rod.Min(at => at.y), 0f) && Near(rod.Max(at => at.y), 1f)
            && Near(tube.Min(at => at.y), 0f) && Near(tube.Max(at => at.y), 1f));
        // The frame's lugs hold the pins.
        Check("the pins go through the frame", new[] { -1f, 1f }.All(side => Points(_court, "Frame").Any(at =>
            (at - new Vector3(side * CourtSums.Pin.x, CourtSums.Pin.y, CourtSums.Pin.z)).magnitude < 0.03f)));

        TennisPanelLayout.Stand(Side.A, true, out Vector3 place, out float leaning, out float turn);
        CourtSums.Post post = CourtSums.Stand(place, leaning, turn, TennisShapes.FloorY);
        ModelFile.Node tray = Part(_court, "Tray"), foot = Part(_court, "Foot");
        Quaternion around = StandSums.Turn(turn);
        Check("the tray is made for the place of the panel", Near(tray.Place, place)
            && Same(tray.Turn, around * CourtSums.Tilt(leaning)) && Near(Part(_court, "Below").Place, place));
        Check("the post stands under it", Near(Part(_court, "Fork").Place, post.Joint) && Same(Part(_court, "Fork").Turn, around)
            && Near(foot.Place, new Vector3(post.Joint.x, TennisShapes.FloorY, post.Joint.z))
            && Near(Part(_court, "Tube").Place, new Vector3(post.Joint.x, post.TubeFrom, post.Joint.z))
                && Near(Part(_court, "Tube").Size.y, post.TubeLong, 5e-4f), $"{post.Joint} {post.TubeLong}");
        Check("board and lectern can be made one by one", new[] { "Frame", "Rods", "Eyes", "Roses" }.All(name => _court.Nodes[Part(_court, name).Parent].Name == "Board")
            && new[] { "Tray", "Below", "Fork", "Tube", "Foot" }.All(name => _court.Nodes[Part(_court, name).Parent].Name == "Lectern"));
        Check("the same painted light goes with tennis and pool", _court.Looks.All(look => look.Light.Length > 0
            && look.Light.IndexOf('*') < 0 && _court.Find(look.Light + ".l") != null));
    }

    /// <summary>What is written has to be seen: nothing of the model may lie before a sheet, and something dark right behind it.</summary>
    private static void Sheets()
    {
        Check("nothing covers the score", IsFree("Frame", 0f, TennisBoardLayout.Width, TennisBoardLayout.Height));
        Check("nor the panel", IsFree("Tray", 0f, TennisPanelLayout.Width, TennisPanelLayout.Height)
            && IsFree("Below", 0f, TennisPanelLayout.Width, TennisPanelLayout.Height));
        TennisBoardLayout.Spot strip = TennisPanelLayout.Strip(0);
        Check("nor the strip below it", IsFree("Below", strip.Y, strip.Width, strip.Height)
            && IsFree("Tray", strip.Y, strip.Width, strip.Height));
        Check("each has a rim all round", HasRim("Frame", 0f, TennisBoardLayout.Width, TennisBoardLayout.Height)
            && HasRim("Tray", 0f, TennisPanelLayout.Width, TennisPanelLayout.Height)
            && HasRim("Below", strip.Y, strip.Width, strip.Height));
        // The second strip has the same frame, further down.
        float step = TennisPanelLayout.StripStep / 1000f, top = Points(_court, "Below").Where(at => at.z < 0.012f).Max(at => at.y), end = Points(_court, "Below").Where(at => at.z < 0.012f).Min(at => at.y);
        Check("the frames of the two strips don't meet", top - step < end && top - step > end - 0.004f, $"{top:0.0000} {end:0.0000}");
        // A finger that comes from below or from the side must not go through a thick frame.
        Check("the rims are flat", Points(_court, "Frame").Concat(Points(_court, "Tray")).Concat(Points(_court, "Below")).All(at => at.z > -0.008f));
    }

    private static bool IsFree(string part, float middle, float width, float height)
    {
        // No triangle that reaches into the sheet comes nearer than 2 mm behind it.
        ModelFile.Shape shape = _court.Shapes[Part(_court, part).Shape];
        float x = width / 2000f - 1e-4f, low = (middle - height / 2f) / 1000f + 1e-4f, high = (middle + height / 2f) / 1000f - 1e-4f;
        foreach (int[] order in shape.Parts)
        {
            for (int i = 0; i < order.Length; i += 3)
            {
                Vector3 a = shape.Places[order[i]], b = shape.Places[order[i + 1]], c = shape.Places[order[i + 2]];
                bool isBeside = Math.Max(a.x, Math.Max(b.x, c.x)) <= -x || Math.Min(a.x, Math.Min(b.x, c.x)) >= x
                    || Math.Max(a.y, Math.Max(b.y, c.y)) <= low || Math.Min(a.y, Math.Min(b.y, c.y)) >= high;
                if (!isBeside && Math.Min(a.z, Math.Min(b.z, c.z)) < 0.002f)
                {
                    return false;
                }
            }
        }
        return true;
    }

    private static bool HasRim(string part, float middle, float width, float height)
    {
        Vector3[] all = Points(_court, part).Where(at => at.z < 0f).ToArray();
        float x = width / 2000f, low = (middle - height / 2f) / 1000f, high = (middle + height / 2f) / 1000f;
        return all.Any(at => at.x > x) && all.Any(at => at.x < -x) && all.Any(at => at.y > high && at.y < high + 0.02f)
            && all.Any(at => at.y < low && at.y > low - 0.02f);
    }

    /// <summary>All points of one board's frame, rods and what holds them, in the axes of the table at the end where z is above 0.</summary>
    private static IEnumerable<(string Part, Vector3 At)> Hung(bool isInRoom, bool isLowEnd)
    {
        float up = Number(typeof(TennisBoard), "_up"), along = Number(typeof(TennisBoard), "_along"), lean = Number(typeof(TennisBoard), "_lean");
        CourtSums.Hanging hang = CourtSums.Hang(up, along, lean, isInRoom, isLowEnd);
        Quaternion turn = CourtSums.Tilt(-lean), slope = CourtSums.Tilt(hang.Slope);
        return Points(_court, "Frame").Select(at => ("Frame", new Vector3(0f, up, along) + turn * at))
            .Concat(Points(_court, "Eyes").Select(at => ("Eyes", hang.Pin + at)))
            .Concat(Points(_court, "Rods").Select(at => ("Rods", new Vector3(at.x, hang.RodFrom + at.y * hang.RodLong, hang.Pin.z + at.z))))
            .Concat(Points(_court, "Roses").Select(at => ("Roses", new Vector3(0f, hang.RodFrom + hang.RodLong, hang.Pin.z) + slope * at)));
    }

    private static void Rods()
    {
        foreach (bool isLow in new[] { true, false })
        {
            CourtSums.Hanging hang = CourtSums.Hang(1.62f, 2.55f, 12f, isInRoom: false, isLow);
            Vector3 end = new(0f, hang.RodFrom + hang.RodLong, hang.Pin.z), up = CourtSums.Tilt(hang.Slope) * Vector3.up;
            string where = isLow ? "at the low end of the ship" : "at its high end";
            // How far each point is below the ceiling. Measured in the ship: it is flat for 10 cm around the rods.
            float Below(Vector3 at) => Vector3.Dot(end - at, up);
            float nearest = Hung(false, isLow).Where(one => one.Part == "Frame").Min(one => Below(one.At));
            Check("the frame doesn't touch the hull " + where, nearest > 0.015f, $"{nearest * 1000f:0} mm");
            Check("nor does the joint of a rod " + where, Hung(false, isLow).Where(one => one.Part == "Eyes").All(one => Below(one.At) > 0f));
            // How high the hull is there, measured in the ship at 4 cm towards the table, at the rods, and 4 cm behind them.
            float[] hull = isLow ? new[] { 2.013f, 1.956f, 1.907f } : new[] { 2.610f, 2.588f, 2.567f };
            Check("the hull is where the numbers say " + where, hull.Select((high, i) => Below(new Vector3(0f, high, hang.Pin.z + 0.04f * (i - 1)))).All(off => Math.Abs(off) < 0.005f));
            Check("the rods reach the hull " + where, hang.RodLong > 0.01f
                && Hung(false, isLow).Where(one => one.Part == "Roses").Max(one => -Below(one.At)) is >= 0f and < 0.004f);
        }
        Check("in the games room everything hangs below the ceiling", Hung(true, false).All(one => one.At.y < 2.1425f)
            && Hung(true, false).Any(one => one.At.y > 2.139f));

        // Lamps and beams of the room: the model itself says where they are.
        ModelFile room = ModelFile.Read(ModelStock.Load("gamesroom"));
        ModelFile.Shape shell = room.Shapes[Part(room, "Shell").Shape];
        float ceiling = float.MaxValue;
        foreach (int[] order in shell.Parts)
        {
            for (int i = 0; i < order.Length; i += 3)
            {
                foreach (float x in new[] { -CourtSums.Pin.x, CourtSums.Pin.x })
                {
                    if (Over(shell.Places[order[i]], shell.Places[order[i + 1]], shell.Places[order[i + 2]], x, 2.5009f) is { } y && y > 2f)
                    {
                        ceiling = Math.Min(ceiling, y);
                    }
                }
            }
        }
        ceiling += TennisShapes.FloorY; // The room begins at its floor.
        CourtSums.Hanging inRoom = CourtSums.Hang(1.62f, 2.55f, 12f, isInRoom: true, isLowEnd: true);
        Check("the rods end at the ceiling of the games room", Near(inRoom.RodFrom + inRoom.RodLong, ceiling, 0.002f)
            && inRoom.Slope == 0f, $"{ceiling}");
    }

    /// <summary>How high a triangle is over a place on the floor. Null when it isn't there.</summary>
    private static float? Over(Vector3 a, Vector3 b, Vector3 c, float x, float z)
    {
        double det = (b.x - a.x) * (double)(c.z - a.z) - (c.x - a.x) * (double)(b.z - a.z);
        if (Math.Abs(det) < 1e-12)
        {
            return null;
        }
        double u = ((x - a.x) * (double)(c.z - a.z) - (c.x - a.x) * (double)(z - a.z)) / det, v = ((b.x - a.x) * (double)(z - a.z) - (x - a.x) * (double)(b.z - a.z)) / det;
        return u < 0 || v < 0 || u + v > 1 ? null : (float)(a.y + u * (b.y - a.y) + v * (c.y - a.y));
    }

    /// <summary>All points of the stand at one of its places.</summary>
    private static IEnumerable<(string Part, Vector3 At)> Standing(Side end, bool isLeft)
    {
        TennisPanelLayout.Stand(end, isLeft, out Vector3 place, out float lean, out float turn);
        CourtSums.Post post = CourtSums.Stand(place, lean, turn, TennisShapes.FloorY);
        Quaternion around = StandSums.Turn(turn), leaning = around * CourtSums.Tilt(lean);
        var lower = new Vector3(0f, -TennisPanelLayout.StripStep / 1000f, 0f);
        return Points(_court, "Tray").Concat(Points(_court, "Below")).Concat(Points(_court, "Below").Select(at => at + lower)).Select(at => ("Tray", place + leaning * at))
            .Concat(Points(_court, "Fork").Select(at => ("Fork", post.Joint + around * at)))
            .Concat(Points(_court, "Tube").Select(at => ("Tube", new Vector3(post.Joint.x, post.TubeFrom, post.Joint.z) + around * new Vector3(at.x, at.y * post.TubeLong, at.z))))
            .Concat(Points(_court, "Foot").Select(at => ("Foot", new Vector3(post.Joint.x, TennisShapes.FloorY, post.Joint.z) + around * at)));
    }

    private static void Post()
    {
        TennisPanelLayout.Stand(Side.A, true, out Vector3 place, out float lean, out float turn);
        float carpet = CourtSums.OnFloor(Vector3.zero, isInRoom: true).y;
        CourtSums.Post post = CourtSums.Stand(place, lean, turn, TennisShapes.FloorY), raised = CourtSums.Stand(place, lean, turn, TennisShapes.FloorY + carpet);
        Check("on a carpet the foot goes up and the head stays", Near(raised.Joint, post.Joint)
            && Near(raised.TubeFrom - post.TubeFrom, carpet) && CourtSums.OnFloor(Vector3.zero, isInRoom: false) == Vector3.zero
            && Near(raised.TubeFrom + raised.TubeLong, post.TubeFrom + post.TubeLong));
        Check("the tube ends in the neck of the head, and begins in the sleeve", Near(post.TubeFrom + post.TubeLong, post.Joint.y - CourtSums.Neck)
            && post.TubeFrom < TennisShapes.FloorY + CourtSums.Sleeve && post.TubeLong > 0.2f);
        Check("a panel that lies too low gets no post", !post.IsTooShort
            && CourtSums.Stand(new Vector3(0f, -0.35f, 0f), 50f, 0f, TennisShapes.FloorY).IsTooShort);
        // The pool's table is lower, and its panel may stand anywhere: the same sums have to do.
        CourtSums.Post other = CourtSums.Stand(new Vector3(1f, 0.2f, 0.5f), 40f, 135f, -0.80f);
        Vector3 behind = other.Joint - new Vector3(1f, 0.2f, 0.5f);
        Check("the post is behind the panel, whichever way that looks", behind.x > 0f && behind.z < 0f && behind.magnitude < 0.06f
            && Near(other.TubeFrom, -0.80f + CourtSums.Sleeve - 0.05f));

        Vector3[] foot = Points(_court, "Foot");
        Check("the foot reaches the ship's floor, which is 12 mm lower", foot.Min(at => at.y) is < -0.012f and > -0.016f);
        Check("nobody trips over it", foot.Where(at => at.y < 0.05f).All(at => at.y < 0.04f && new Vector2(at.x, at.z).magnitude < 0.14f));
    }

    /// <summary>In the dark hall, and beside table and player.</summary>
    private static void Room()
    {
        var all = new List<(string Part, Vector3 At)>();
        foreach (Side end in new[] { Side.A, Side.B })
        {
            all.AddRange(Standing(end, true));
            all.AddRange(Standing(end, false));
        }
        float fromTable = all.Min(one => Math.Max(Math.Abs(one.At.x) - TennisPaint.Wide / 2f, Math.Abs(one.At.z) - TennisPaint.Long / 2f));
        Check("the stand is clear of the table", fromTable > 0.02f, $"{fromTable} m");
        // Where you stand, and half a metre around it, up to the panel itself, which has always been there.
        float fromPlayer = all.Where(one => one.Part != "Tray").Min(one => new Vector2(one.At.x, Math.Abs(one.At.z) - 2.14f).magnitude);
        Check("and of the player's feet", fromPlayer > 0.8f, $"{fromPlayer} m");
        Check("nothing of it is higher than its tray", all.Where(one => one.Part != "Tray").Max(one => one.At.y) < all.Where(one => one.Part == "Tray").Max(one => one.At.y));

        // In the dark hall. The rods and their joints would go through its black ceiling, so they aren't shown there.
        foreach (bool isLow in new[] { true, false })
        {
            all.AddRange(Hung(false, isLow).Where(one => one.Part == "Frame").Select(one => (one.Part, new Vector3(one.At.x, one.At.y, isLow ? -one.At.z : one.At.z))));
        }
        bool fits = true;
        foreach ((string part, Vector3 at) in all)
        {
            float x = at.z - 0.05f, y = at.y - 0.05f, z = -at.x - 1.43f;
            float slope = Mathf.Clamp01((y - TennisShapes.HallEaves) / (TennisShapes.HallTop - TennisShapes.HallEaves));
            fits &= (part == "Foot" || y > TennisShapes.HallFloor) && y < TennisShapes.HallTop && z > TennisShapes.HallBack
                && z < TennisShapes.HallFront
                && x > Mathf.Lerp(TennisShapes.HallLeft, -TennisShapes.HallSlope, slope) + 0.01f
                    && x < Mathf.Lerp(TennisShapes.HallRight, TennisShapes.HallSlope, slope) - 0.01f;
        }
        Check("frames and stands have room in the dark hall", fits);
    }

    private static void Light()
    {
        float Share(Surroundings around, bool isRally) => CourtLight.ShareOf(around, 1f, isRally ? TennisPanel.DimTo : 1f);
        float full = Share(Surroundings.GamesRoom, false), rally = Share(Surroundings.GamesRoom, true);
        float dark = Share(Surroundings.DarkHall, false), darkest = Share(Surroundings.DarkHall, true);
        Check("frames and stand have all the light of a bright room between the rallies", full == 1f && Share(Surroundings.Cyclops, false) == 1f);
        // Measured on pictures of the hall in its own colours: the stand's foot against the floor has a contrast of 1.55 with all of the
        // light, 1.64 with 0.8 of it, 1.73 with 0.6 and 2.00 with 0.16. It is darker than the floor, so less light draws the eye to it.
        Check("a little less in a rally and in the dark hall, and never so little that they stand out", rally < full && dark < full
            && darkest < rally && darkest < dark && darkest > 0.65f, $"{rally} {dark} {darkest}");
        float half = CourtLight.ShareOf(Surroundings.GamesRoom, 1f, (1f + TennisPanel.DimTo) / 2f);
        Check("and it goes over smoothly", half < full && half > rally);
        Check("whoever looks on from the ship sees the rods and the ship's floor", CourtLight.HasCeiling && !CourtLight.IsInRoom
            && CourtLight.Around == Surroundings.Cyclops && CourtLight.Share == 1f);

        // From each of the surroundings to each other one, at 90 pictures a second, with the button pressed at any moment.
        float least = 1f, jump = 0f, lamps = 1f;
        var all = new[] { Surroundings.DarkHall, Surroundings.Cyclops, Surroundings.GamesRoom };
        foreach (Surroundings from in all)
        {
            foreach (Surroundings to in all)
            {
                foreach (int pressed in new[] { 20, 200 }) // While the first ones still come, and long after.
                {
                    var steps = new RoomSteps();
                    var hall = new HallFade();
                    steps.Start(from);
                    float before = -1f;
                    bool isUp = false;
                    for (int i = 0; i < 500; i++)
                    {
                        steps.Step(true, i < pressed ? from : to, false, hall.IsFull, hall.Share > 0f, true, false, 1f / 90f);
                        if (steps.IsHallUp != isUp)
                        {
                            isUp = steps.IsHallUp;
                            hall.Go(isUp, isUp ? 0.5f : 0.3f);
                        }
                        hall.Step(1f / 90f);
                        float share = CourtLight.ShareOf(steps.Around, steps.Level, 1f);
                        least = Math.Min(least, share);
                        lamps = Math.Min(lamps, steps.Level);
                        jump = Math.Max(jump, before < 0f ? 0f : Math.Abs(share - before));
                        before = share;
                    }
                }
            }
        }
        Check("they don't go dark with the lamps when the room is changed", lamps == 0f && Near(least, dark) && jump < 1f - dark + 1e-4f,
            $"lamps {lamps}, least {least}, jump {jump}");
    }
}
