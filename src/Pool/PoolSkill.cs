using System;

namespace HundoBuddy.Pool;

/// <summary>
/// How good a computer player is: how far its strikes are off, and how much it thinks. The errors are one standard
/// deviation of a bell curve, and they come on top of a shot that is worked out exactly.
/// </summary>
internal sealed class PoolSkill
{
    // Radians that the other ball is thrown by side spin when the tip meets the cue ball one metre beside its middle.
    private const double SpinThrow = 12.0;

    /// <summary>Of the way of the other ball, in radians, whatever the distance: side spin throws it.</summary>
    public double Throw { get; private set; }

    /// <summary>Of the direction in radians, of the speed as a part of it, and of the tip's place in metres.</summary>
    public double Turn { get; private set; }

    public double Speed { get; private set; }

    public double Offset { get; private set; }

    /// <summary>It thinks of the next ball, and plays safe when that is better.</summary>
    public bool LooksAhead { get; private set; }

    public bool PlaysSafe { get; private set; }

    /// <summary>The speed of the tip at a break, in m/s.</summary>
    public double Break { get; private set; }

    private static readonly PoolSkill[] All =
    {
        Make(0.80, 0.12, 0.0025, 5.0, false, false),
        Make(0.34, 0.07, 0.0015, 6.0, true, false),
        Make(0.185, 0.04, 0.0008, 7.0, true, true),
    };

    public static PoolSkill Of(PoolLevel level) => All[(int)level];

    private static PoolSkill Make(double degrees, double speed, double offset, double hardest, bool looksAhead, bool playsSafe)
    {
        return new PoolSkill
        {
            Turn = degrees * Math.PI / 180, Speed = speed, Offset = offset, Break = hardest, LooksAhead = looksAhead, PlaysSafe = playsSafe,
            Throw = SpinThrow * offset,
        };
    }

    /// <summary>
    /// Of the direction in which the cue ball really goes, in radians: a tip beside the middle sends it aside (squirt), and
    /// more so the heavier the end of the cue is.
    /// </summary>
    public double Way(TableBody body, double endMass)
    {
        double aside = 2.5 * Offset / (body.R * (3.5 + body.m / endMass));
        return Math.Sqrt(Turn * Turn + aside * aside);
    }
}
