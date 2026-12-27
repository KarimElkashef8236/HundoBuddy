using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// Where everything is on a board, in millimetres from its middle, and where the boards hang. Plain numbers, so they can be
/// tested and drawn.
/// </summary>
internal static class PoolBoardLayout
{
    internal const float Width = 1300f, Height = 830f, Line = 5f;

    // The left one of a pair. The right one is its mirror image. Capitals are about 0.7 of a letter's size. Nothing is smaller
    // than 88: in the hall one reads this from the other end of the table, 6 m away, with the eyes of a headset.
    internal static readonly TennisBoardLayout.Spot Name = new(-325f, 350f, 520f, 106f, 96f);
    internal static readonly TennisBoardLayout.Spot Turn = new(-613f, 350f, 42f, 42f);
    internal static readonly TennisBoardLayout.Spot Group = new(-325f, 252f, 620f, 88f, 88f);

    internal static readonly TennisBoardLayout.Spot Score = new(0f, 122f, 1240f, 170f, 200f);
    internal static readonly TennisBoardLayout.Spot ScoreWord = new(0f, -9f, 760f, 90f, 88f);
    internal static readonly TennisBoardLayout.Spot Clock = new(510f, -9f, 230f, 90f, 88f);

    // These two may be long, and then they are written in two lines.
    internal static readonly TennisBoardLayout.Spot Main = new(0f, -140f, 1240f, 168f, 100f);
    internal static readonly TennisBoardLayout.Spot Small = new(0f, -316f, 1240f, 180f, 88f);

    /// <summary>The red band of an alarm, over both lines.</summary>
    internal static readonly TennisBoardLayout.Spot Alarm = new(0f, -231f, 1290f, 356f, 150f);

    // Not constants, so they can be tried out while the game runs. Metres from the middle of the cloth. On the wall the
    // height is that over the floor: over the panelling, and so low that one looks at it under the lamp.
    private static double _wallX = 3.66, _wallY = 1.75, _wallUp = 1.445;
    private static double _aboardX = 2.00, _aboardY = 1.10, _aboardUp = 1.67;
    private static float _aboardScale = 0.77f, _aboardLean = 12f;

    /// <summary>
    /// In the hall one hangs on the wall behind each end of the table, beside its middle, at the height of the eyes. Whoever
    /// breaks sees it straight ahead, between the lamp and the table. In the Cyclops there is no wall for them, but no lamp
    /// either: they hang at opposite corners of the table over everybody's head and look at its middle.
    /// </summary>
    /// <param name="isAboard">One plays in the Cyclops, whose hull comes down to the ends of the table on a slope.</param>
    /// <param name="yaw">Degrees round the upright: where one looks who reads it.</param>
    public static V3 Place(TablePlan table, int board, bool isAboard, out float yaw)
    {
        double side = board == 0 ? 1 : -1;
        if (!isAboard)
        {
            yaw = (float)(side * 90);
            return new V3(side * _wallX, side * _wallY, _wallUp - table.BedHeight);
        }
        double x = side * _aboardX, y = side * _aboardY;
        yaw = (float)(Math.Atan2(x, y) * 180 / Math.PI);
        return new V3(x, y, _aboardUp);
    }

    /// <summary>Metres for each millimetre of it. In the ship one is nearer, and there is less room.</summary>
    public static float Scale(bool isAboard) => 0.001f * (isAboard ? _aboardScale : 1f);

    /// <summary>Degrees that a board leans to its reader.</summary>
    public static float Lean(bool isAboard) => isAboard ? _aboardLean : 0f;

    // ---------- The view from above ----------

    /// <summary>The small table on the panel, in millimetres. As long as the panel is wide.</summary>
    internal const float AboveWidth = 340f, AboveHeight = 190f, AboveEdge = 17f;

    /// <summary>The bar right over the panel that says how much chalk is left on the tip, in the same millimetres.</summary>
    internal const float ChalkWidth = 340f, ChalkHeight = 14f, ChalkEdge = 3f;

    // Millimetres from the panel's upper edge to what hangs over it. The panel has a frame.
    private const float OverPanel = 16f, Between = 6f;

    /// <summary>Metres from the middle of the panel up to the middle of the bar, in the plane of the panel.</summary>
    public const float ChalkUp = 0.001f * (TennisPanelLayout.Height / 2f + OverPanel + ChalkHeight / 2f);

    /// <summary>The same for the view from above. The bar for the chalk lies between it and the panel.</summary>
    public static float AboveUp(bool hasChalk) =>
        0.001f * (TennisPanelLayout.Height / 2f + OverPanel + (hasChalk ? ChalkHeight + Between : 0f) + AboveHeight / 2f);

    /// <summary>How long the blue part of it is, and where its middle is: it gets shorter from the right.</summary>
    /// <param name="left">0 to 1.</param>
    public static float Chalk(double left, out float middle)
    {
        const float Most = ChalkWidth - 2 * ChalkEdge;
        float wide = (float)(Most * Math.Max(0.0, Math.Min(1.0, left)));
        middle = 0.5f * (wide - Most);
        return wide;
    }

    /// <summary>How many millimetres a metre of the table is on it.</summary>
    public static double AboveScale(TablePlan table) =>
        Math.Min((AboveWidth - 2 * AboveEdge) / table.Length, (AboveHeight - 2 * AboveEdge) / table.Width);

    /// <summary>
    /// Where a ball is on it. The head of the table is on the left: as one sees it who stands at its long side on the right
    /// of whoever breaks.
    /// </summary>
    public static void Above(TablePlan table, V3 at, out float x, out float y)
    {
        double scale = AboveScale(table);
        x = (float)(at.x * scale);
        y = (float)(at.y * scale);
    }

    /// <summary>A little larger than they are, or nobody would tell them apart.</summary>
    public static float AboveBall(TablePlan table) => (float)Math.Max(9.0, 2.0 * table.Radius * AboveScale(table) * 1.25);
}
