using System;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>What a cue does to the cue ball beside its middle, against what was measured with real ones, and what the chalk does.</summary>
internal static class PoolCueTests
{
    private const double Robot = 6.7; // m/s, the 15 mph at which real cues are measured.

    public static void Run()
    {
        Squirt();
        Chalk();
    }

    /// <summary>Strikes a level cue ball beside its middle.</summary>
    /// <param name="side">Where the tip touches the ball, as a part of its radius to the right. The tip is round, so its middle is further out.</param>
    /// <returns>How far the ball leaves the line of the cue, in degrees. Positive: to the side away from the tip.</returns>
    private static double Strike(TableSize table, CueKind cue, double speed, double side, double friction, out bool isMiscue, out PoolBall ball)
    {
        TableBody body = TableBodies.Of(table, ClothSpeed.Normal);
        ball = new PoolBall { Id = 0, z = body.R };
        var stick = new CueStick(8);
        PoolStrike.Round(new V3(1, 0, 0), speed, side * (body.R + CueKinds.Of(table, cue).TipRadius), 0, cue, false, friction).ToStick(stick, table, body, ball);
        var sim = new PoolSim(body);
        sim.Start(new[] { ball }, stick);
        while (sim.Tick < 12 && sim.Step())
        {
        }
        isMiscue = stick.Miscue;
        return Math.Atan2(ball.vy, ball.vx) * 180 / Math.PI;
    }

    private static double Mean(TableSize table, CueKind cue, double speed, double side)
    {
        double right = Strike(table, cue, speed, side, CueKinds.Fresh, out _, out _), left = Strike(table, cue, speed, -side, CueKinds.Fresh, out _, out _);
        return Math.Abs(right + left) > 0.02 ? double.NaN : (right - left) / 2;
    }

    private static void Squirt()
    {
        foreach ((TableSize table, CueKind cue, double wanted) in new[]
        {
            (TableSize.Pool8, CueKind.Usual, 1.84), (TableSize.Pool8, CueKind.LowSquirt, 1.33), (TableSize.Pool8, CueKind.Break, 2.20),
        })
        {
            double got = Mean(table, cue, Robot, 0.315), twice = Mean(table, cue, Robot, 0.16) / got, slow = Mean(table, cue, 1.0, 0.315) / got;
            Check($"pool: a {cue} cue pushes the ball aside as a robot measured it", Math.Abs(got - wanted) < 0.12, $"{got:0.00} degrees, wanted {wanted:0.00}");
            Check($"pool: half as far beside the middle is half of it, and a slow stroke is like a hard one ({cue})", twice is > 0.4 and < 0.6
                && slow is > 0.85 and < 1.15, $"{twice:0.00} {slow:0.00}");
        }
        double snooker = Mean(TableSize.Snooker12, CueKind.Usual, Robot, 0.315), english = Mean(TableSize.English7, CueKind.Usual, Robot, 0.315),
            carom = Mean(TableSize.Carom10, CueKind.Usual, Robot, 0.315);
        Check("pool: the thin cues for snooker and English pool push less than the one for pool, and all do", snooker is > 0.8 and < 2 && english is > 0.8 and < 2
            && carom is > 0.8 and < 2, $"snooker {snooker:0.00}, English {english:0.00}, carom {carom:0.00}");
    }

    private static double SlipsAt(double friction)
    {
        for (double side = 0.30; side < 0.70; side += 0.01)
        {
            Strike(TableSize.Pool8, CueKind.Usual, 3, side, friction, out bool isMiscue, out _);
            if (isMiscue)
            {
                return side;
            }
        }
        return 9;
    }

    private static void Chalk()
    {
        double fresh = SlipsAt(CueKinds.Fresh), bare = SlipsAt(0.42);
        Check("pool: with fresh chalk the tip slips from about half the radius", fresh is > 0.49 and < 0.58, $"{fresh:0.00}");
        Check("pool: without chalk it slips much sooner", bare is > 0.36 and < 0.44, $"{bare:0.00}");
        PoolStrike plain = PoolStrike.Round(new V3(1, 0.3, -0.1), 3, 0.005, 0.004, CueKind.Usual, false),
            same = PoolStrike.Round(new V3(1, 0.3, -0.1), 3, 0.005, 0.004, CueKind.Usual, false, 0.60), none = PoolStrike.Round(new V3(1, 0, 0), 3, 0, 0, CueKind.Usual, false, -5);
        Check("pool: a shot says how much chalk is gone, and fresh is nothing", plain.Worn == 0 && same.Worn == 0 && plain.Friction == CueKinds.Fresh
            && none.Worn == (1 << PoolStrike.WornBits) - 1 && none.Friction > 0.3);
        bool isExact = true;
        for (int i = 0; i <= 8; i++)
        {
            double friction = 0.60 - 0.18 * i / 8;
            isExact &= Math.Abs(PoolStrike.Round(new V3(1, 0, 0), 3, 0, 0, CueKind.Usual, false, friction).Friction - friction) <= 0.001 + 1e-9;
        }
        Check("pool: and the friend's PC gets it to a thousandth", isExact);
        // In the middle of the ball chalk makes no difference.
        Strike(TableSize.Pool8, CueKind.Usual, 3, 0, CueKinds.Fresh, out _, out PoolBall one);
        Strike(TableSize.Pool8, CueKind.Usual, 3, 0, 0.42, out bool isBad, out PoolBall two);
        Check("pool: a stroke through the middle needs no chalk", !isBad && one.vx == two.vx && two.vy == 0);
    }
}
