using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// A cue can't lie inside a rail, the cloth or a ball. It is lifted at the butt until it is free, never pushed to a side:
/// the line that you aim along stays yours.
/// </summary>
internal static class CueClearance
{
    // Metres. The hand's bridge over the cloth and over the top of a rail, and how far from the nose of the cushion the
    // hand begins to climb onto it.
    private static double _overCloth = 0.045, _overRail = 0.025, _climb = 0.08;
    private static double _air = 0.002;       // Between the cue and what it passes.
    private static double _steepest = 3.0;    // The tangent of 72 degrees. Nobody strikes from higher up.
    private static double _highest = 0.30;    // The part of the radius over the middle of the cue ball where it may point then.
    private static double _fingers = 0.03;    // What a hand on the cloth can rise by itself.

    // Half of the cue's thickness at the tip, and what it grows by in each metre behind it.
    private const double Thin = 0.0065, Grows = 0.0055;

    /// <summary>How high the front of the tip is when the cue lies on the cloth there.</summary>
    public const double OnCloth = Thin + 0.0005;

    /// <summary>The lowest way of the cue that is free.</summary>
    /// <param name="over">The point on the bridge that it turns about.</param>
    /// <param name="way">Along the cue towards its tip, length one.</param>
    /// <param name="ahead">Metres of the cue in front of the bridge, and behind it.</param>
    /// <param name="cueBallCounts">False for the last centimetres of a stroke, which end at that ball.</param>
    public static V3 Lift(CueScene scene, V3 over, V3 way, double ahead, double behind, bool cueBallCounts)
    {
        double level = Math.Sqrt(way.x * way.x + way.y * way.y);
        if (level < 1e-6)
        {
            return way;
        }
        double x = way.x / level, y = way.y / level, slope = Math.Max(0, -way.z / level); // The butt is never the lower end.
        slope = Math.Max(slope, OverRail(scene.Table, over, x, y, ahead, behind));
        PoolLayout layout = scene.Layout;
        double radius = scene.Table.Radius;
        for (int i = 0; i < PoolBalls.Most; i++)
        {
            if (!PoolBalls.Has(layout.On, i) || (i == PoolBalls.Cue && !cueBallCounts))
            {
                continue;
            }
            double dx = over.x - layout.XOf(i), dy = over.y - layout.YOf(i), back = dx * x + dy * y;
            double thick = Thickness(ahead + Math.Max(0, back)) + _air;
            if (back > 0 && back < behind + radius && TryOver(over.z - radius, back, dx * y - dy * x, radius + thick, out double least))
            {
                slope = Math.Max(slope, least);
            }
        }
        return Sloped(x, y, Math.Min(slope, _steepest));
    }

    /// <summary>
    /// A ball between the bridge and the cue ball: the bridge has to get higher, so that the cue passes over that ball and
    /// still comes down on the cue ball. The cue gets steeper with it, as on every table.
    /// </summary>
    /// <param name="ahead">Metres over the cloth from the bridge to where the tip meets the cue ball.</param>
    /// <returns>Metres that the bridge has to rise. 0 and the same way when nothing lies there.</returns>
    public static double Rise(CueScene scene, V3 over, ref V3 way, double ahead)
    {
        double level = Math.Sqrt(way.x * way.x + way.y * way.y);
        if (level < 1e-6)
        {
            return 0;
        }
        PoolLayout layout = scene.Layout;
        double x = way.x / level, y = way.y / level, slope = Math.Max(0, -way.z / level), radius = scene.Table.Radius, height = 0;
        for (int turn = 0; turn < 2; turn++) // The first turn finds how steep it has to be, the second one how high.
        {
            for (int i = 1; i < PoolBalls.Most; i++)
            {
                double dx = layout.XOf(i) - over.x, dy = layout.YOf(i) - over.y, front = dx * x + dy * y, aside = dx * y - dy * x;
                double reach = radius + Thickness(ahead - front) + _air;
                if (!PoolBalls.Has(layout.On, i) || front <= 0 || front >= ahead || Math.Abs(aside) >= reach)
                {
                    continue;
                }
                if (turn == 0)
                {
                    // The line has to be so far over the middle of that ball, and may be a little over the middle of the cue
                    // ball. Both middles are equally high, so what lies between the two gives the angle. Below 0: it is only
                    // grazed, and passed without getting any steeper.
                    double around = Math.Sqrt(reach * reach - aside * aside), sine = (around - _highest * radius) / (ahead + radius - front);
                    double least = sine <= 0 ? 0 : sine < 0.99 ? sine / Math.Sqrt(1 - sine * sine) : _steepest;
                    slope = Math.Min(Math.Max(slope, least), _steepest);
                }
                else
                {
                    double around = Math.Sqrt(reach * reach - aside * aside);
                    height = Math.Max(height, radius + around * Math.Sqrt(1 + slope * slope) + slope * front);
                }
            }
        }
        if (height <= over.z)
        {
            return 0;
        }
        way = Sloped(x, y, slope);
        return height - over.z;
    }

    /// <summary>
    /// The same for the rail and the balls behind the bridge, but the tip stays where it points: the fingers rise a little,
    /// as on a real table. If only the butt was lifted, the tip would sink, and nobody could play high near a rail.
    /// </summary>
    /// <param name="ahead">Metres over the cloth from the bridge to where the tip meets the cue ball.</param>
    /// <param name="behind">Metres of the cue behind the bridge.</param>
    /// <returns>Metres that the bridge has to rise.</returns>
    public static double Raise(CueScene scene, V3 over, ref V3 way, double ahead, double behind)
    {
        double level = Math.Sqrt(way.x * way.x + way.y * way.y);
        if (level < 1e-6 || ahead <= 0.01)
        {
            way = Lift(scene, over, way, Math.Max(0, ahead), behind, false);
            return 0;
        }
        way = way.z > 0 ? Sloped(way.x / level, way.y / level, 0) : way;
        level = Math.Sqrt(way.x * way.x + way.y * way.y);
        V3 tip = V3.Add(over, way, ahead / level), free = Lift(scene, tip, way, 0, behind + ahead / level, false);
        double steep = -free.z / Math.Sqrt(free.x * free.x + free.y * free.y);
        double rise = Math.Max(0, Math.Min(_fingers, tip.z + steep * ahead - over.z));
        over.z += rise;
        way = Lift(scene, over, Sloped(way.x / level, way.y / level, (over.z - tip.z) / ahead), ahead, behind, false);
        return rise;
    }

    /// <summary>How high the bridge has to be over a place, so that a hand fits there: on the cloth 45 mm, on the rail above its top.</summary>
    public static double BridgeHeight(CueScene scene, double x, double y)
    {
        TablePlan table = scene.Table;
        double toNose = Math.Min(0.5 * table.Length - Math.Abs(x), 0.5 * table.Width - Math.Abs(y));
        double onRail = Math.Max(0, Math.Min(1, 1 - toNose / _climb));
        double height = _overCloth + (table.RailTop + _overRail - _overCloth) * onRail;
        // Fingers can't lie inside a ball, but they can stand over it.
        return scene.Layout.Nearest(x, y, 0, out _) < table.Radius + 0.02 ? Math.Max(height, 2 * table.Radius + 0.015) : height;
    }

    private static double Thickness(double fromTip) => Thin + Grows * Math.Max(0, fromTip);

    private static V3 Sloped(double x, double y, double slope)
    {
        double level = 1 / Math.Sqrt(1 + slope * slope);
        return new V3(x * level, y * level, -slope * level);
    }

    /// <summary>
    /// How steep a line has to rise from a point to pass over a round thing.
    /// </summary>
    /// <param name="height">Of the point over the middle of the thing.</param>
    /// <param name="away">Over the ground, along the line, to its middle.</param>
    /// <param name="aside">How far the line passes beside the middle.</param>
    /// <returns>False when it passes by, or the point is over the thing already.</returns>
    private static bool TryOver(double height, double away, double aside, double reach, out double slope)
    {
        slope = 0;
        double square = reach * reach - aside * aside;
        if (square <= 0)
        {
            return false;
        }
        double around = Math.Sqrt(square), under = away * away - square;
        if (under <= 1e-9)
        {
            slope = _steepest; // The point itself is above or inside of the thing.
            return height < around;
        }
        slope = Math.Min(_steepest, (around * Math.Sqrt(Math.Max(0, away * away + height * height - square)) - height * away) / under);
        return slope > 0;
    }

    /// <summary>How steep the cue has to be to pass over the rail behind the bridge, and over the one behind that.</summary>
    private static double OverRail(TablePlan table, V3 over, double x, double y, double ahead, double behind)
    {
        // Backwards along the cue: from where to where it is over the whole table, and over the cloth.
        Within(over.x, -x, 0.5 * table.OuterLength, over.y, -y, 0.5 * table.OuterWidth, out double outerIn, out double outerOut);
        Within(over.x, -x, 0.5 * table.Length, over.y, -y, 0.5 * table.Width, out double innerIn, out double innerOut);
        double slope = 0;
        if (innerIn >= innerOut)
        {
            return Part(outerIn, outerOut);
        }
        return Math.Max(Part(outerIn, innerIn), Part(innerOut, outerOut));

        double Part(double from, double to)
        {
            from = Math.Max(from, 0);
            to = Math.Min(to, behind);
            if (to > from)
            {
                // The rail is flat and the cue straight, so the two ends are enough. At the hand itself nothing can be done.
                slope = from > 0.005 ? Math.Max(slope, (table.RailTop + Thickness(ahead + from) + _air - over.z) / from) : slope;
                slope = Math.Max(slope, (table.RailTop + Thickness(ahead + to) + _air - over.z) / to);
            }
            return slope;
        }
    }

    /// <summary>Between which distances along a line its points are inside a box. First over last when they never are.</summary>
    private static void Within(double x, double wayX, double halfX, double y, double wayY, double halfY, out double first, out double last)
    {
        first = double.NegativeInfinity;
        last = double.PositiveInfinity;
        Slab(x, wayX, halfX, ref first, ref last);
        Slab(y, wayY, halfY, ref first, ref last);
    }

    private static void Slab(double at, double way, double half, ref double first, ref double last)
    {
        if (Math.Abs(way) < 1e-9)
        {
            if (Math.Abs(at) > half)
            {
                last = double.NegativeInfinity;
            }
            return;
        }
        double one = (-half - at) / way, two = (half - at) / way;
        first = Math.Max(first, Math.Min(one, two));
        last = Math.Min(last, Math.Max(one, two));
    }
}
