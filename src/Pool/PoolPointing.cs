using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// What a cue points at that nobody plays with: a pocket for a bank shot, or a colour of snooker. Touching it with the tip
/// counts as well. Pure sums.
/// </summary>
internal static class PoolPointing
{
    private static double _near = 0.12;                    // Metres from the tip, whichever way the cue points.
    private static double _wide = 0.9781, _wideBall = 0.9877; // The cosines of 12 and 9 degrees.

    /// <summary>The pocket that is meant. 7 when it is none.</summary>
    public static byte Pocket(TablePlan table, V3 tip, V3 way)
    {
        byte best = 7;
        double most = _wide;
        for (int i = 0; i < table.Pockets.Length; i++)
        {
            See(new V3(table.Pockets[i].MouthX, table.Pockets[i].MouthY, 0), tip, way, (byte)i, ref most, ref best);
        }
        return best;
    }

    /// <summary>The colour that is meant. 0 when it is none.</summary>
    public static byte Colour(TablePlan table, PoolLayout layout, V3 tip, V3 way)
    {
        byte best = 0;
        double most = _wideBall;
        for (int i = PoolBalls.FirstColour; i < PoolBalls.Most; i++)
        {
            if (PoolBalls.Has(layout.On, i))
            {
                See(new V3(layout.XOf(i), layout.YOf(i), table.Radius), tip, way, (byte)i, ref most, ref best);
            }
        }
        return best;
    }

    private static void See(V3 thing, V3 tip, V3 way, byte number, ref double most, ref byte best)
    {
        V3 to = thing - tip;
        double away = to.Len, straight = V3.Dot(to, way) / Math.Max(1e-9, away * way.Len);
        straight = away < _near ? 2 - away / _near : straight; // What the tip is at wins over all that it points at.
        if (straight > most)
        {
            most = straight;
            best = number;
        }
    }
}
