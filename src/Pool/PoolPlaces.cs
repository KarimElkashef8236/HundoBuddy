using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// Where balls are put between two shots: in a rack, back on a spot, or the cue ball where it may lie. Both PCs do this
/// for themselves when somebody chooses something, so it has to give the same bits: only + - * / and roots.
/// </summary>
internal static class PoolPlaces
{
    // Metres. A place counts although it is rounded.
    private const double Rounded = 0.0001;

    // The grid on which a free place for the cue ball is looked for.
    private const double Grid = 0.02;

    /// <summary>What a match is racked from the first time. Both PCs know it, so no message is needed.</summary>
    public static int Seed(byte number, in PoolRules rules)
    {
        uint hash = (2166136261 ^ number) * 16777619;
        hash = (hash ^ (uint)rules.Game ^ (uint)rules.Table << 4 ^ (uint)rules.Reds << 7) * 16777619;
        return (int)((hash ^ hash >> 13) >> 1);
    }

    /// <summary>All balls of a game on their places.</summary>
    /// <param name="game">Practice: the balls that belong to this table.</param>
    public static void Rack(PoolGame game, TablePlan table, int reds, int seed, PoolLayout to)
    {
        if (table.Balls == BallSet.Carom)
        {
            to.Clear(); // Three balls, as three-cushion begins.
            to.Put(1, table.FootSpotX, 0);
            to.Put(2, table.HeadSpotX, 0);
            to.Put(PoolBalls.Cue, table.HeadSpotX, 0.1825);
            return;
        }
        game = game != PoolGame.Practice ? game : table.Balls == BallSet.Snooker ? PoolGame.Snooker
            : table.Balls == BallSet.Blackball ? PoolGame.Blackball : PoolGame.EightBall;
        PoolRacks.Set(game, table, reds is 6 or 10 ? reds : 15, new Random(seed), to);
    }

    /// <summary>Whether a ball may be put here: on the cloth, where the rules allow it, and touching no other one.</summary>
    public static bool MayLie(TablePlan table, PoolLayout layout, int ball, CueBallHand hand, double x, double y)
    {
        double wide = 0.5 * table.Width - table.Radius + Rounded, far = 0.5 * table.Length - table.Radius + Rounded;
        if (hand == CueBallHand.No || !(Math.Abs(x) <= far && Math.Abs(y) <= wide)
            || layout.Nearest(x, y, PoolBalls.Bit(ball), out _) < 2 * table.Radius - Rounded)
        {
            return false;
        }
        double behind = x - table.LineX;
        return hand == CueBallHand.Anywhere
            || (behind <= Rounded && (table.DRadius <= 0 || Math.Sqrt(behind * behind + y * y) <= table.DRadius + Rounded));
    }

    /// <summary>
    /// The cue ball that has fallen, for whoever has it in the hand now: where a rack begins, or as near to that as there
    /// is room. So it is always seen, and "Line up" has something to line up to.
    /// </summary>
    public static void PutCue(TablePlan table, PoolLayout layout, CueBallHand hand)
    {
        V3 start = table.CueBallStart;
        CueBallHand where = hand == CueBallHand.Anywhere ? hand : CueBallHand.Line;
        double least = double.MaxValue, bestX = start.x, bestY = start.y;
        if (!MayLie(table, layout, PoolBalls.Cue, where, start.x, start.y))
        {
            for (double x = start.x; x > -0.5 * table.Length; x -= Grid)
            {
                for (double y = -0.5 * table.Width; y < 0.5 * table.Width; y += Grid)
                {
                    double dx = x - start.x, dy = y - start.y, square = dx * dx + dy * dy;
                    if (square < least && MayLie(table, layout, PoolBalls.Cue, where, x, y))
                    {
                        least = square;
                        bestX = x;
                        bestY = y;
                    }
                }
            }
        }
        layout.Put(PoolBalls.Cue, bestX, bestY);
    }

    /// <summary>A ball goes back on a spot, or as near to it as there is room: towards the foot cushion first (rules.md 4.4).</summary>
    public static void PutBack(TablePlan table, PoolLayout layout, PoolSpotting spotting)
    {
        int ball = spotting.Ball;
        int colour = spotting.Spot == PoolSpot.NearOwn ? ball - PoolBalls.FirstColour : spotting.Spot - PoolSpot.Yellow;
        V3 spot = colour >= 0 && colour < table.ColourSpots.Length ? table.ColourSpots[colour]
            : new V3(spotting.Spot == PoolSpot.Head ? table.HeadSpotX : spotting.Spot == PoolSpot.Centre ? 0 : table.FootSpotX, 0, 0);
        layout.Take(ball);
        double air = table.Balls == BallSet.Snooker ? PoolSight.SnookerAir : PoolSight.PoolAir;
        layout.Put(ball, PoolSight.SpotPlace(spot.x, spot.y, layout, ball, table, air), spot.y);
    }
}
