using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// The tip meets the cue ball again while it rolls: a push that goes on, a double hit, or a cue that is held still and
/// the ball runs against it. Whole numbers like <see cref="PoolStrike"/>, and like there whoever touches rounds first and
/// plays from the rounded numbers. The way of the cue is that of the strike.
///
/// The place isn't sent: the tip is put against the ball where the ball is at that moment of the film, and that is the
/// same on both PCs.
/// </summary>
internal struct PoolTouch
{
    public const int TimeBits = 13, SpeedBits = PoolStrike.SpeedBits, OffsetBits = PoolStrike.OffsetBits;

    /// <summary>Milliseconds since the start of the shot: up to 8.19 s.</summary>
    public const int Latest = (1 << TimeBits) - 1;

    /// <summary>
    /// Seconds between two touches of one push at least. After each the ball is a hair slower than the hand, so there
    /// could be one in every picture. With this distance the tip gets up to a tenth of a millimetre into the ball, and
    /// the next touch makes up for it when its speed is that of the hand plus this lag divided by these seconds.
    /// </summary>
    public const double Apart = 0.04;

    /// <summary>Milliseconds since the start of the shot, on the clock of <see cref="PoolRun.At"/>. The strike itself is at 4.</summary>
    public int Time;

    /// <summary>The tip's speed along the cue, in the steps of <see cref="PoolStrike.Speed"/>. 0: the cue is held still.</summary>
    public int Speed;

    /// <summary>How far the line of the cue passes the middle of the ball, as in <see cref="PoolStrike"/>.</summary>
    public int Side, High;

    /// <param name="seconds">Since the start of the shot, when the drawn tip met the drawn ball.</param>
    /// <param name="speed">m/s along the cue. One that is drawn back counts as held still.</param>
    /// <param name="side">Metres that the line of the cue passes the middle of the ball on its right.</param>
    /// <param name="high">The same above it.</param>
    public static PoolTouch Round(double seconds, double speed, double side, double high) => new()
    {
        Time = PoolStrike.Within(seconds * 1000.0, 0, Latest),
        Speed = PoolStrike.WholeSpeed(speed, 0),
        Side = PoolStrike.WholeOffset(side),
        High = PoolStrike.WholeOffset(high),
    };

    public double Seconds => Time / 1000.0;

    public double MetresPerSecond => PoolStrike.SpeedOf(Speed);

    public double SideMetres => PoolStrike.OffsetOf(Side);

    public double HighMetres => PoolStrike.OffsetOf(High);

    /// <summary>
    /// Which of two comes first. The film follows this order and not the one in which they arrived, so that both PCs get
    /// the same film. 0: the same touch, which has arrived twice.
    /// </summary>
    public readonly int CompareTo(in PoolTouch other) => Time != other.Time ? Time.CompareTo(other.Time)
        : Speed != other.Speed ? Speed.CompareTo(other.Speed) : Side != other.Side ? Side.CompareTo(other.Side) : High.CompareTo(other.High);
}
