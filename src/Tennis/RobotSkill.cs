using System;

namespace HundoBuddy.Tennis;

/// <summary>How well a computer player plays, and what it likes to play.</summary>
internal sealed class RobotSkill
{
    // Its mistakes, as one standard deviation: degrees of the face in both directions, share of the bat's speed, and share
    // of the ball's spin that it reads wrong.
    public double Face, Speed, Misread;

    // What it plays: topspin (turns a second), upward speed (m/s), and its fastest ball forward (m/s).
    public double LeastTop, MostTop, LeastUp, MostUp, Fastest;

    // Sidespin at most (turns a second).
    public double Side;

    // How fast it runs (m/s), how far behind the end line it meets the ball, and how high it reaches for one.
    public double Runs, Nearest, Farthest, Highest;

    // Higher balls than this are smashed. Never, when it is higher than it reaches.
    public double SmashFrom = 9.0;

    public BatKind Bat;

    // Tried out with RobotTests: each strength wins about three rallies of four against the one below. The friendly one has
    // the mistakes with which a player who gets half of the balls back wins half of the points, somewhere above Errors 2.
    private static readonly RobotSkill Friendly = new RobotSkill
    {
        Face = 5.2, Speed = 0.15, Misread = 0.35, LeastTop = 3, MostTop = 12, LeastUp = 2.2, MostUp = 2.6, Fastest = 7.0,
        Runs = 2.5, Nearest = 0.20, Farthest = 0.35, Highest = 0.45,
    };
    private static readonly RobotSkill Club = new RobotSkill
    {
        Face = 2.0, Speed = 0.07, Misread = 0.18, LeastTop = 10, MostTop = 30, LeastUp = 1.4, MostUp = 2.0, Fastest = 9.5, Side = 4,
        Runs = 4.0, Nearest = 0.15, Farthest = 0.35, Highest = 0.55, SmashFrom = 0.38,
    };
    private static readonly RobotSkill Strong = new RobotSkill
    {
        Face = 1.1, Speed = 0.04, Misread = 0.08, LeastTop = 20, MostTop = 50, LeastUp = 0.8, MostUp = 1.5, Fastest = 13.0, Side = 10,
        Runs = 6.0, Nearest = 0.10, Farthest = 0.25, Highest = 0.80, SmashFrom = 0.30, Bat = BatKind.Spinny,
    };

    public static RobotSkill Of(RobotLevel level) => level == RobotLevel.Strong ? Strong : level == RobotLevel.Club ? Club : Friendly;
}

/// <summary>A serve that goes in: where the ball is struck on its way down, and what it does then. For the player at x below 0.</summary>
internal struct RobotServe
{
    public V3 From, Speed, Spin;

    // Turns a second.
    private RobotServe(double y, double z, double vx, double vy, double vz, double top, double side)
    {
        From = new V3(-1.55, y, z);
        Speed = new V3(vx, vy, vz);
        Spin = new V3(0, top, side) * (2.0 * Math.PI);
    }

    // For whoever has just taken a bat: slow, long, without spin, and the first one bounces up to the belt. The short ones
    // that the others play have to be fetched from over the table, and that is the last thing one learns.
    private static readonly RobotServe High = new(-0.10, 0.30, 5.76, 0.10, -3.89, 0, 0), Flat = new(-0.10, 0.30, 5.10, 0.05, -0.28, 0, 0);

    // Found with design_rally.py.
    private static readonly RobotServe ShortBack = new(0.03, 0.18, 5.73, -0.23, -1.40, -45, 0), ShortDead = new(0.15, 0.18, 5.64, 0.37, -2.00, -5, 0),
        LongTop = new(-0.28, 0.18, 8.14, -0.32, -2.14, 35, 0), LongFast = new(0.11, 0.18, 9.29, -0.58, -1.69, 12, 0),
        SideLeft = new(-0.17, 0.18, 6.94, -0.15, -1.88, 10, 45), SideRight = new(-0.46, 0.18, 6.80, 1.05, -2.08, 10, -45),
        SideBack = new(-0.17, 0.18, 6.34, 0.87, -1.28, -30, 35);

    private static readonly RobotServe[] Easy = { High, Flat }, Club = { ShortDead, ShortBack, LongTop, SideLeft },
        Strong = { ShortDead, ShortBack, LongTop, LongFast, SideLeft, SideRight, SideBack };

    /// <summary>The first one is the safest.</summary>
    public static RobotServe[] Of(RobotLevel level) => level == RobotLevel.Strong ? Strong : level == RobotLevel.Club ? Club : Easy;

    /// <summary>For the player at the given end, a bit further to one side and turned to one side (radians).</summary>
    public RobotServe At(double end, double aside, double turned)
    {
        double sine = Math.Sin(turned), cosine = Math.Cos(turned);
        var speed = new V3(Speed.x * cosine - Speed.y * sine, Speed.x * sine + Speed.y * cosine, Speed.z);
        return new RobotServe
        {
            From = new V3(-end * From.x, -end * (From.y + aside), From.z),
            Speed = new V3(-end * speed.x, -end * speed.y, speed.z),
            Spin = new V3(0, -end * Spin.y, Spin.z),
        };
    }
}
