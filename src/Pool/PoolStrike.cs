using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// A strike as whole numbers, small enough for one event. Whoever strikes rounds first and plays from the rounded
/// numbers, as the friend's PC does. The way back from them uses only + - * / and a root: sine and cosine aren't the same
/// on every PC, and one wrong bit in the first ball is another table ten contacts later.
/// </summary>
internal struct PoolStrike
{
    public const int WayBits = 18, SpeedBits = 14, LiftBits = 10, OffsetBits = 10, WornBits = 7;
    /// <summary>m/s. Nobody strikes harder with this, and one step is 0.7 mm/s.</summary>
    public const double Fastest = 12.0;
    /// <summary>Steps of the offset in a metre: 0.06 mm, up to 31 mm from the middle of the ball.</summary>
    public const int OffsetSteps = 16384;

    private const double WornStep = 0.002; // Of friction.

    private const int Quarter = 1 << (WayBits - 2), MostSpeed = (1 << SpeedBits) - 1, MostLift = (1 << LiftBits) - 1;
    private const int MostOffset = (1 << (OffsetBits - 1)) - 1;

    /// <summary>Seconds from the start of the shot to the moment in which the tip meets the ball.</summary>
    public const double TouchAt = 0.004;

    // Seconds that the stick goes on after that, at an even speed: longer than the longest touch. With the second touch it is
    // longer still and can catch a cue ball that is held up by the ball in front of it.
    private const double After = 0.006, AfterSecond = 0.016;

    // Metres. The tip has to be outside of the ball before it pushes, see CueStick, and not by the last digit.
    private const double Beside = 1e-7;

    /// <summary>Which way over the cloth: once round is 2^18, 0 along +x, a quarter along +y. Not an angle, see <see cref="Way"/>.</summary>
    public int Around;
    /// <summary>The tip's speed at the touch.</summary>
    public int Speed;
    /// <summary>How far the butt is raised: 0 level, almost upright at the most, so that a way over the cloth is left.</summary>
    public int Lift;
    /// <summary>How far the line of the cue passes the middle of the ball, to the right and above, across the cue.</summary>
    public int Side, High;
    /// <summary>How much of the tip's friction is gone with the chalk. 0: fresh, as it always is unless a player wants chalk to count.</summary>
    public int Worn;
    public CueKind Cue;
    /// <summary>A second touch counts, as on a real table. Without it the stick goes through after the first one.</summary>
    public bool HasSecondTouch;

    /// <param name="way">Along the cue towards its tip, of any length.</param>
    /// <param name="speed">m/s along the cue.</param>
    /// <param name="side">Metres that the line of the cue passes the middle of the ball on its right.</param>
    /// <param name="high">The same above it.</param>
    /// <param name="friction">Of the tip, see <see cref="CueKinds.Fresh"/>.</param>
    public static PoolStrike Round(V3 way, double speed, double side, double high, CueKind cue, bool hasSecondTouch, double friction = CueKinds.Fresh)
    {
        double flat = Math.Abs(way.x) + Math.Abs(way.y), level = Math.Sqrt(way.x * way.x + way.y * way.y), down = Math.Max(0.0, -way.z);
        double part = flat > 0 ? Math.Abs(way.y) / flat : 0;
        double turns = way.x >= 0 ? (way.y >= 0 ? part : 4 - part) : way.y >= 0 ? 2 - part : 2 + part;
        return new PoolStrike
        {
            Around = (int)Math.Floor(turns * Quarter + 0.5) & (4 * Quarter - 1),
            Speed = WholeSpeed(speed, 1),
            Lift = Within(level + down > 0 ? down / (level + down) * MostLift : 0, 0, MostLift - 1),
            Side = WholeOffset(side),
            High = WholeOffset(high),
            Worn = Within((CueKinds.Fresh - friction) / WornStep, 0, (1 << WornBits) - 1),
            Cue = cue,
            HasSecondTouch = hasSecondTouch,
        };
    }

    public double MetresPerSecond => SpeedOf(Speed);

    public double SideMetres => OffsetOf(Side);

    public double HighMetres => OffsetOf(High);

    /// <summary>Of the tip on the ball.</summary>
    public double Friction => CueKinds.Fresh - WornStep * Worn;

    /// <summary>Along the cue towards its tip, with a length of one. The same bits on every PC.</summary>
    public V3 Way
    {
        get
        {
            Level(out double x, out double y);
            Raise(out double level, out double down);
            return new V3(level * x, level * y, -down);
        }
    }

    /// <summary>Over the cloth: the way the cue ball leaves without side spin.</summary>
    public void Level(out double x, out double y)
    {
        int quarter = Around / Quarter;
        double part = (double)(Around % Quarter) / Quarter, one = 1.0 - part, length = Math.Sqrt(one * one + part * part);
        one /= length;
        part /= length;
        x = quarter == 0 ? one : quarter == 1 ? -part : quarter == 2 ? -one : part;
        y = quarter == 0 ? part : quarter == 1 ? one : quarter == 2 ? -part : -one;
    }

    private void Raise(out double level, out double down)
    {
        double part = (double)Lift / MostLift, one = 1.0 - part, length = Math.Sqrt(one * one + part * part);
        level = one / length;
        down = part / length;
    }

    /// <summary>The way of the stick for the physics. It touches the ball 4 ms after the start.</summary>
    /// <param name="ball">The cue ball, at rest.</param>
    public void ToStick(CueStick stick, TableSize table, TableBody body, PoolBall ball) =>
        Lay(stick, table, body, ball, MetresPerSecond, SideMetres, HighMetres, 0, TouchAt, HasSecondTouch ? AfterSecond : After);

    /// <summary>
    /// The same for a further touch: the tip stands right at the ball at that moment, wherever the ball is then, and goes
    /// on from there at an even speed, or stays there.
    /// </summary>
    public void ToStick(CueStick stick, TableSize table, TableBody body, PoolBall ball, in PoolTouch touch) =>
        Lay(stick, table, body, ball, touch.MetresPerSecond, touch.SideMetres, touch.HighMetres, touch.Time * PoolSim.TickTime, 0, After);

    /// <param name="start">Seconds since the start of the shot.</param>
    /// <param name="until">Seconds from then on until the tip is at the ball.</param>
    /// <param name="after">Seconds that it goes on after that.</param>
    private void Lay(CueStick stick, TableSize table, TableBody body, PoolBall ball, double speed, double side, double high, double start,
        double until, double after)
    {
        CueKinds.Set(stick, CueKinds.Of(table, Cue), body, Friction);
        stick.Clear();
        stick.Ball = PoolBalls.Cue;
        Level(out double x, out double y);
        Raise(out double level, out double down);
        double dx = level * x, dy = level * y, dz = -down, topX = down * x, topY = down * y, reach = body.R + stick.rt;
        // The front of the tip along the cue, from the middle of the ball, when the two meet.
        double from = stick.rt - Math.Sqrt(Math.Max(0.0, reach * reach - side * side - high * high)) - (until > 0 ? 0 : Beside);
        double end = until + after;
        for (int i = 0; i < 4; i++)
        {
            double time = end * i / 3, along = from + speed * (time - until);
            stick.Sample(start + time, ball.x + dx * along + y * side + topX * high, ball.y + dy * along - x * side + topY * high,
                ball.z + dz * along + level * high, dx, dy, dz);
        }
    }

    // ---------- Steps, the same for a strike and a touch ----------

    internal static int WholeSpeed(double speed, int least) => Within(speed / Fastest * MostSpeed, least, MostSpeed);

    internal static double SpeedOf(int steps) => Fastest * steps / MostSpeed;

    internal static int WholeOffset(double metres) => Within(metres * OffsetSteps, -MostOffset, MostOffset);

    internal static double OffsetOf(int steps) => (double)steps / OffsetSteps;

    internal static int Within(double value, int lowest, int highest)
    {
        double whole = Math.Floor(value + 0.5);
        return whole >= highest ? highest : whole > lowest ? (int)whole : lowest;
    }
}
