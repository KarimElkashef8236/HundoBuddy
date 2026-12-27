using System;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// Where the things around the balls are: the shadow below a ball, the tray for those that were potted, a ball that is
/// carried back, the rest, the chalk. In the axes of the table, metres. Plain numbers.
/// </summary>
internal static class PoolLookSums
{
    // Not constants, so they can be tried out while the game runs.
    private static double _shadowDark = 0.60, _shadowWide = 1.6, _shadowGone = 0.30;
    private static double _lift = 0.06;
    private static double _trayGap = 0.001, _traySlope = 0.05, _trayDark = 0.55, _shadeDeep = 0.36, _shadeOpen = 0.45;

    /// <summary>Over the cloth, so that flat things aren't mixed up with it.</summary>
    internal const double Over = 0.001;

    // ---------- Shadows ----------

    /// <summary>The shadow on the cloth below a ball. It gets wider and paler as the ball rises, and is gone with one that sinks.</summary>
    public static void Shadow(double z, double radius, out double wide, out double dark)
    {
        double high = z - radius;
        if (high < 0)
        {
            // Over the edge of a pocket there is less and less cloth below it.
            wide = _shadowWide * radius;
            dark = _shadowDark * Within(1.0 + 1.6 * high / radius);
            return;
        }
        double up = Within(1.0 - high / _shadowGone);
        wide = _shadowWide * radius * (1.0 + 2.0 * high);
        dark = _shadowDark * up * up;
    }

    private static double Within(double share) => share < 0 ? 0 : share > 1 ? 1 : share;

    /// <summary>From 0 to 1, slowly at both ends.</summary>
    public static double Eased(double share)
    {
        double s = Within(share);
        return s * s * (3.0 - 2.0 * s);
    }

    // ---------- A ball that is put back ----------

    /// <summary>Lifted, carried and set down: where it is after a part of the time.</summary>
    public static V3 Carried(V3 from, V3 to, double share)
    {
        double s = Within(share);
        V3 at = V3.Add(from, to - from, Eased(s));
        // Upwards it goes fast at first and lands softly.
        at.z = from.z + (to.z - from.z) * Eased(1.6 * s) + _lift * 4.0 * s * (1.0 - s);
        return at;
    }

    // ---------- The tray ----------

    /// <summary>
    /// How the shelf hangs that is modelled for this table (LIES in art/models/pooltables.py; a test compares the two).
    /// </summary>
    /// <param name="low">The lowest point of a ball on it, below the cloth.</param>
    /// <param name="beyond">From the table's outer edge to a ball's inner side. Below 0: that much of it lies under the rail.</param>
    /// <param name="slot">From the outer edge in to the dark slot in the frame, where the balls come out of it.</param>
    private static void Shelf(TablePlan table, out double low, out double beyond, out double slot) => (low, beyond, slot) = table.Balls switch
    {
        BallSet.Snooker => (0.120, -0.020, 0.1235),
        BallSet.Blackball => (0.104, -0.012, 0.0302),
        _ => (0.114, -0.012, 0.0205),
    };

    /// <summary>
    /// Where a potted ball lies: on the shelf under the rail at the foot. Every ball has a place of its own, so one sees at
    /// once which are missing: solids, the 8, stripes, or the reds and then the colours. False for the cue ball, and at a
    /// table without pockets.
    /// </summary>
    public static bool TryTray(TablePlan table, int ball, out V3 at)
    {
        at = default;
        if (!table.HasPockets || ball == PoolBalls.Cue || !PoolBalls.Has(PoolBallShape.BallsOf(table.Balls), ball))
        {
            return false;
        }
        double step = 2 * table.Radius + _trayGap, place = ball - 1;
        if (table.Balls == BallSet.Snooker)
        {
            place += ball >= PoolBalls.FirstColour ? 0.5 : 0;
        }
        else
        {
            place += ball > PoolBalls.Eight ? 1.0 : ball == PoolBalls.Eight ? 0.5 : 0;
        }
        Shelf(table, out double low, out double beyond, out _);
        at = new V3(table.OuterLength / 2 + beyond + table.Radius, step * place - TrayHalf(table) + table.Radius, table.Radius - low);
        return true;
    }

    /// <summary>From the middle of the tray to its first and last ball's outer side.</summary>
    public static double TrayHalf(TablePlan table)
    {
        double step = 2 * table.Radius + _trayGap, last = table.Balls == BallSet.Snooker ? 20.5 : 15.0;
        return (step * last + 2 * table.Radius) / 2;
    }

    /// <summary>How high the floor of the tray is where a ball touches it. From there it rises a little towards the frame.</summary>
    public static double TrayFloor(TablePlan table)
    {
        Shelf(table, out double low, out _, out _);
        return -low;
    }

    /// <summary>The same at any distance from the middle of the table.</summary>
    public static double TrayFloor(TablePlan table, double x)
    {
        Shelf(table, out double low, out double beyond, out _);
        return _traySlope * (table.OuterLength / 2 + beyond + table.Radius - x) - low;
    }

    public static double TrayFront(TablePlan table)
    {
        Shelf(table, out _, out double beyond, out _);
        return table.OuterLength / 2 + beyond + 2 * table.Radius;
    }

    /// <summary>The shadow around the place where a ball in the tray touches the floor.</summary>
    /// <param name="wide">Hardly wider than the ball: there is no lamp under the rail that could throw a longer one.</param>
    /// <param name="slope">How much the floor rises for each metre towards the frame.</param>
    public static void TrayShadow(double radius, out double wide, out double dark, out double slope)
    {
        wide = 1.05 * radius;
        dark = _trayDark;
        slope = _traySlope;
    }

    /// <summary>
    /// How much of the light on the table gets to the balls in the tray, in the shadow of the rail. At two tables the lamp
    /// shines past the rail onto the edge of the shelf, at the others it doesn't. It belongs to the light that is painted on
    /// the shelf (BACK and DEEP in art/models/pooltables.py): a test holds the two together.
    /// </summary>
    public static float TrayShade(TablePlan table) =>
        (float)(table.Kind is TableSize.English7 or TableSize.Snooker9 ? _shadeOpen : _shadeDeep);

    /// <summary>A ball on its way into its place: it comes out of the slot in the frame and rolls down to the edge of the shelf.</summary>
    /// <param name="rolled">Radians that it still has to turn.</param>
    public static V3 IntoTray(TablePlan table, V3 place, double share, out double rolled)
    {
        Shelf(table, out _, out double beyond, out double slot);
        double still = 1.0 - Within(share), left = still * still * (slot + beyond + 2 * table.Radius + 0.004);
        rolled = left / table.Radius;
        return new V3(place.x - left, place.y, place.z + _traySlope * left);
    }

    // ---------- Rest and chalk ----------

    private const double RestLong = 1.524, Aside = 0.16, CueThere = 0.0055;

    // How deep below the middle of its head a rest stands on the cloth, and how high over it the cue lies.
    private const double CrossFoot = 0.030, CrossGroove = 0.007, SpiderFoot = 0.071, SpiderGroove = 0.009;

    /// <summary>The cue goes over a ball: the cross is too low for it.</summary>
    public static bool NeedsSpider(double bridge) => bridge > 0.062;

    /// <summary>
    /// The rest: its head under the cue, its shaft beside it, over the cushion and out of the way of the cue hand.
    /// </summary>
    /// <param name="bridge">Where the cue lies on it.</param>
    /// <param name="way">Along the cue towards its tip.</param>
    /// <param name="isLeft">Whose left hand has the cue. His other one holds the end of the rest, so it lies on that side.</param>
    /// <param name="head">The middle of its head, and which way its shaft goes from there, with a length of one.</param>
    public static void Rest(V3 bridge, V3 way, TablePlan table, bool isSpider, bool isLeft, out V3 head, out V3 shaft)
    {
        double level = Math.Sqrt(way.x * way.x + way.y * way.y);
        double x = level > 1e-6 ? -way.x / level : -1, y = level > 1e-6 ? -way.y / level : 0;
        double cos = Math.Cos(Aside), sin = isLeft ? Math.Sin(Aside) : -Math.Sin(Aside);
        double sx = x * cos - y * sin, sy = x * sin + y * cos;
        double foot = isSpider ? SpiderFoot : CrossFoot, below = bridge.z - CueThere - (isSpider ? SpiderGroove : CrossGroove);
        // It stands on the cloth. A few millimetres of air under the cue are never seen, a rest that floats is.
        head = new V3(bridge.x, bridge.y, below < foot + 0.020 ? foot + 0.001 : below);
        // High enough where it goes over the rail. If the table ends behind its end, it lies on the cloth.
        double far = Math.Min(ToEdge(head.x, sx, table.Length / 2), ToEdge(head.y, sy, table.Width / 2));
        double rise = far < RestLong ? Math.Max(0, table.RailTop + 0.012 - head.z) / Math.Max(0.04, far) : -(head.z - 0.013) / RestLong;
        double length = Math.Sqrt(1 + rise * rise);
        shaft = new V3(sx / length, sy / length, rise / length);
    }

    private static double ToEdge(double at, double way, double half) => way > 1e-6 ? (half - at) / way : way < -1e-6 ? (half + at) / -way
        : double.PositiveInfinity;

    // ---------- The cue in the hands ----------

    /// <summary>How much thicker half of a cue gets in each metre from its tip.</summary>
    internal const float CueGrows = 0.0055f;

    // Metres from the tip, and half of the thickness there, of both kinds of models (art/models/cues.py).
    private static readonly float[] PoolCueAt = { 0f, 0.33f, 0.71f, 0.90f, 1.05f, 1.35f, 1.42f },
        PoolCueHalf = { 0.0065f, 0.0065f, 0.0106f, 0.0119f, 0.0134f, 0.0155f, 0.0157f };
    private static readonly float[] SnookerCueAt = { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1.0f, 1.25f, 1.4478f },
        SnookerCueHalf = { 0.0049f, 0.0062f, 0.0076f, 0.0090f, 0.0103f, 0.0119f, 0.0131f, 0.0145f };

    /// <summary>Half of the thickness of the cue that is drawn at a table.</summary>
    /// <param name="fromTip">Metres.</param>
    public static float CueHalf(TablePlan table, CueKind cue, double fromTip)
    {
        float at = (float)fromTip / PoolArt.CueStretch(table.Kind, cue);
        return PoolArt.IsThin(table, cue) ? Along(SnookerCueAt, SnookerCueHalf, at) : Along(PoolCueAt, PoolCueHalf, at);
    }

    private static float Along(float[] at, float[] value, float wanted)
    {
        for (int i = 1; i < at.Length; i++)
        {
            if (wanted < at[i])
            {
                return Mathf.Lerp(value[i - 1], value[i], (wanted - at[i - 1]) / (at[i] - at[i - 1]));
            }
        }
        return value[value.Length - 1];
    }

    /// <summary>
    /// How much flatter the bridge hand is than on the cloth, where the cue lies 45 mm high. On the frame it lies lower,
    /// and the fingers mustn't sink into the wood.
    /// </summary>
    public static float Flatter(float high) => Mathf.Clamp(high / TennisShapes.BridgeHigh, 0.5f, 1.15f);

    /// <summary>The chalk stands on the rail, at the head on the left, where nobody lies over it.</summary>
    public static V3 Chalk(TablePlan table) => new(-table.Length * 0.36, table.Width / 2 + 0.11, table.RailTop + 0.001);

    /// <summary>The tip is on the chalk.</summary>
    public static bool IsChalked(TablePlan table, V3 tip)
    {
        V3 off = tip - Chalk(table);
        return off.x * off.x + off.y * off.y < 0.025 * 0.025 && off.z > -0.005 && off.z < 0.045;
    }

    // ---------- The picture of the cue ball ----------

    /// <summary>To the right and up on a sheet that faces whoever looks this way.</summary>
    public static void Facing(Vector3 ahead, out Vector3 right, out Vector3 up)
    {
        right = Vector3.Cross(Vector3.up, ahead);
        // Right from above there is no such thing as up. Then the head of the table is.
        right = right.sqrMagnitude < 1e-6f * ahead.sqrMagnitude || ahead.sqrMagnitude < 1e-8f ? Vector3.forward : right.normalized;
        up = Vector3.Cross(ahead, right).normalized;
        up = up.sqrMagnitude < 0.5f ? Vector3.up : up;
    }

    internal const double DotAside = 0.12, DotRadius = 0.045;

    /// <summary>How the tip will meet the ball: well, close to slipping, or so far out that it slips.</summary>
    internal enum TipHold : byte { Good, Close, Slips }

    public static TipHold HoldOf(double fromMiddle) => fromMiddle >= 0.5 ? TipHold.Slips : fromMiddle >= 0.45 ? TipHold.Close : TipHold.Good;

    /// <summary>
    /// The disc beside the cue ball, on the right of whoever looks along the cue. If the line of a shot along the cushion
    /// leaves no room there, on the left.
    /// </summary>
    public static V3 DotPlace(V3 cueBall, V3 way, TablePlan table)
    {
        double level = Math.Max(1e-6, Math.Sqrt(way.x * way.x + way.y * way.y)), x = way.y / level, y = -way.x / level;
        V3 right = new(cueBall.x + DotAside * x, cueBall.y + DotAside * y, 0.075);
        bool isOut = Math.Abs(right.x) > table.Length / 2 || Math.Abs(right.y) > table.Width / 2;
        return isOut ? new V3(cueBall.x - DotAside * x, cueBall.y - DotAside * y, 0.075) : right;
    }

    /// <summary>Where the dot is on the disc, as shares of its radius. Never outside of it.</summary>
    /// <param name="reach">The radius of the ball and that of the tip: how far apart their middles are when they meet.</param>
    public static void Dot(double side, double high, double reach, out double x, out double y)
    {
        x = side / reach;
        y = high / reach;
        double far = Math.Sqrt(x * x + y * y);
        if (far > 0.95)
        {
            x *= 0.95 / far;
            y *= 0.95 / far;
        }
    }
}
