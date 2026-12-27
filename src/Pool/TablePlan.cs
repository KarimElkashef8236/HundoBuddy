using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>A pocket. The numbers of the pockets are the places in <see cref="TablePlan.Pockets"/>, the same as in the physics.</summary>
internal struct PocketPlan
{
    /// <summary>The middle of the opening between the two jaws. Whoever wants to pot a ball plays it here.</summary>
    public double MouthX, MouthY;
    /// <summary>Where a ball falls, and how wide that is.</summary>
    public double DropX, DropY, DropRadius;
    /// <summary>The way out of the table, with a length of one.</summary>
    public double AxisX, AxisY;
}

/// <summary>
/// The sizes of one table in metres, in its own axes: the middle of the cloth is 0, the balls are racked at +x, and the
/// first shot is played from -x. What the physics needs besides is in <see cref="TableBodies"/>, made from the same list.
/// </summary>
internal sealed class TablePlan
{
    public TableSize Kind { get; private set; }

    /// <summary>For the panel and the board.</summary>
    public string Name { get; private set; }

    /// <summary>What it is called in the list of the physics, and the name of its model.</summary>
    public string Body { get; private set; }
    public string Model { get; private set; }
    public BallSet Balls { get; private set; }

    /// <summary>The cloth between the noses of the cushions.</summary>
    public double Length { get; private set; }
    public double Width { get; private set; }

    /// <summary>From the floor to the cloth, and from the cloth to the top of the rail.</summary>
    public double BedHeight { get; private set; }
    public double RailTop { get; private set; }

    /// <summary>With the rails.</summary>
    public double OuterLength { get; private set; }
    public double OuterWidth { get; private set; }

    /// <summary>Of a ball.</summary>
    public double Radius { get; private set; }
    /// <summary>Of the cue that one plays with here. For the others see <see cref="LengthOf"/>.</summary>
    public double CueLength { get; private set; }

    /// <summary>The radius of the tip's round front.</summary>
    public double TipRadius { get; private set; }

    /// <summary>"Behind the line" is -x of this. Snooker's D has its middle on it, and a radius above 0.</summary>
    public double LineX { get; private set; }
    public double DRadius { get; private set; }

    /// <summary>A cue for jumps is as short as the rules allow, 40 inches, on every table.</summary>
    public double LengthOf(CueKind cue) => cue == CueKind.Jump ? JumpCue : CueLength;

    private const double JumpCue = 1.02;

    /// <summary>Whether that line is drawn on the cloth.</summary>
    public bool IsLineDrawn { get; private set; }

    /// <summary>On the long middle line. The foot spot is where the balls are racked.</summary>
    public double FootSpotX { get; private set; }
    public double HeadSpotX { get; private set; }

    /// <summary>The spots of snooker's colours, yellow first, as x and y. Empty on the other tables.</summary>
    public V3[] ColourSpots { get; private set; } = { };
    public PocketPlan[] Pockets { get; private set; } = { };

    /// <summary>Where the cue ball is put when it comes into the hand and nobody has moved it yet.</summary>
    public V3 CueBallStart => DRadius > 0 ? new V3(LineX, -0.5 * DRadius, 0) : new V3(LineX, 0, 0);

    /// <summary>Room for the reds, the colours and the cue ball, which a carom table with three balls doesn't have.</summary>
    public bool HasPockets => Pockets.Length > 0;

    private static readonly TablePlan[] All =
    {
        Pool(TableSize.Pool8, "8 ft table", "pool 8 ft", "pool8", 2.3368),
        Pool(TableSize.Pool9, "9 ft table", "pool", "pool9", 2.54),
        English(),
        Snooker(TableSize.Snooker9, "9 ft snooker table", "snooker 9 ft", "snooker9", 2.54, 1.27, -0.74573, 0.208643, 0.635, 1.039502),
        Snooker(TableSize.Snooker12, "12 ft snooker table", "snooker", "snooker12", 3.5687, 1.778, -1.04775, 0.2921, 0.892175, 1.4605),
        Carom(),
    };

    public static TablePlan Of(TableSize kind) => All[(int)kind];

    /// <summary>Whether a game can be played on a table: the balls of a snooker table are the wrong ones for 8-ball.</summary>
    public static bool Fits(PoolGame game, TableSize table) => game switch
    {
        PoolGame.Practice => true,
        PoolGame.Snooker => Of(table).Balls == BallSet.Snooker,
        PoolGame.Blackball => table == TableSize.English7,
        _ => Of(table).Balls == BallSet.Pool,
    };

    /// <summary>The table that a game begins on when nobody has chosen another.</summary>
    public static TableSize Usual(PoolGame game) => game switch
    {
        PoolGame.Snooker => TableSize.Snooker9,
        PoolGame.Blackball => TableSize.English7,
        _ => TableSize.Pool8,
    };

    private static TablePlan Pool(TableSize kind, string name, string body, string model, double length) => new()
    {
        Kind = kind, Name = name, Body = body, Model = model, Balls = BallSet.Pool,
        Length = length, Width = length / 2, BedHeight = 0.762, RailTop = 0.043, OuterLength = length + 0.3, OuterWidth = length / 2 + 0.3,
        Radius = 0.028575, CueLength = 1.4732, TipRadius = 0.0106,
        LineX = -length / 4, FootSpotX = length / 4, HeadSpotX = -length / 4,
        Pockets = Six(length, length / 2, 0.040972, 0.042499, 0.06, 0.0, 0.072492, 0.056),
    };

    private static TablePlan English() => new()
    {
        Kind = TableSize.English7, Name = "7 ft English table", Body = "english", Model = "english7", Balls = BallSet.Blackball,
        Length = 1.8288, Width = 0.9144, BedHeight = 0.79, RailTop = 0.045, OuterLength = 2.1408, OuterWidth = 1.2264,
        Radius = 0.0254, CueLength = 1.4478, TipRadius = 0.007,
        LineX = -0.54864, IsLineDrawn = true, FootSpotX = 0.4572, HeadSpotX = -0.54864,
        Pockets = Six(1.8288, 0.9144, 0.015237, 0.028533, 0.041, 0.0016, 0.061548, 0.041275),
    };

    private static TablePlan Snooker(TableSize kind, string name, string body, string model, double length, double width, double baulk,
        double d, double pink, double black) => new()
    {
        Kind = kind, Name = name, Body = body, Model = model, Balls = BallSet.Snooker,
        Length = length, Width = width, BedHeight = 0.8164, RailTop = 0.0476, OuterLength = length + 0.3, OuterWidth = width + 0.3,
        Radius = 0.02625, CueLength = 1.4478, TipRadius = 0.008,
        LineX = baulk, DRadius = d, IsLineDrawn = true, FootSpotX = pink, HeadSpotX = baulk,
        ColourSpots = new[]
        {
            new V3(baulk, -d, 0), new V3(baulk, d, 0), new V3(baulk, 0, 0), new V3(0, 0, 0), new V3(pink, 0, 0), new V3(black, 0, 0),
        },
        Pockets = Six(length, width, 0.015237, 0.028533, 0.041, 0.0016, 0.058548, 0.041275),
    };

    private static TablePlan Carom() => new()
    {
        Kind = TableSize.Carom10, Name = "10 ft carom table", Body = "carom", Model = "carom10", Balls = BallSet.Carom,
        Length = 2.84, Width = 1.42, BedHeight = 0.75, RailTop = 0.045, OuterLength = 3.19, OuterWidth = 1.77,
        Radius = 0.03075, CueLength = 1.42, TipRadius = 0.0095, LineX = -0.71, FootSpotX = 0.71, HeadSpotX = -0.71,
    };

    /// <param name="mouth">How far inside the corner of the noses the middle of a corner pocket's opening is, along x and y.</param>
    /// <param name="drop">How far outside of it the hole is.</param>
    private static PocketPlan[] Six(double length, double width, double mouth, double drop, double radius, double sideMouth, double sideDrop, double sideRadius)
    {
        var pockets = new PocketPlan[6];
        double x = length / 2, y = width / 2, slope = Math.Sqrt(0.5);
        for (int i = 0; i < 4; i++)
        {
            int along = i < 2 ? 1 : -1, across = i % 2 == 0 ? 1 : -1;
            pockets[i] = new PocketPlan
            {
                MouthX = along * (x - mouth), MouthY = across * (y - mouth), DropX = along * (x + drop), DropY = across * (y + drop),
                DropRadius = radius, AxisX = along * slope, AxisY = across * slope,
            };
        }
        for (int i = 4; i < 6; i++)
        {
            int across = i == 4 ? 1 : -1;
            pockets[i] = new PocketPlan
            {
                MouthY = across * (y - sideMouth), DropY = across * (y + sideDrop), DropRadius = sideRadius, AxisY = across,
            };
        }
        return pockets;
    }
}
