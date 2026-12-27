using System;

namespace HundoBuddy.Pool;

/// <summary>What the cues weigh and how springy their tips are.</summary>
internal static class CueKinds
{
    /// <summary>The friction of a tip with fresh chalk on the ball.</summary>
    public const double Fresh = 0.60;

    /// <summary>One line of the list. See <see cref="CueStick"/> for what the numbers are.</summary>
    internal readonly struct Numbers
    {
        public readonly double Mass, EndMass, Bounce, Seconds, TipRadius, TipHalf;

        public Numbers(double mass, double endMass, double bounce, double seconds, double tipRadius, double tipHalf)
        {
            Mass = mass;
            EndMass = endMass;
            Bounce = bounce;
            Seconds = seconds;
            TipRadius = tipRadius;
            TipHalf = tipHalf;
        }
    }

    // The second number says how far the cue ball is pushed aside when it is struck beside its middle. The first four are
    // fitted to what a robot measured with real cues at 15 mph (drdavepoolinfo.com/faq/squirt/published-data): ordinary
    // shafts about 1.9 degrees, those with little squirt 1.3 to 1.5, cues for the break up to 2.3.
    private static readonly Numbers Pool = new(0.54, 0.0058, 0.73, 0.0012, 0.0106, 0.0064);
    private static readonly Numbers LowSquirt = new(0.54, 0.0041, 0.73, 0.0012, 0.0095, 0.0060);
    private static readonly Numbers Break = new(0.54, 0.0074, 0.85, 0.0008, 0.0120, 0.0065);
    private static readonly Numbers Jump = new(0.25, 0.0074, 0.85, 0.0008, 0.0106, 0.0065);
    private static readonly Numbers Snooker = new(0.50, 0.0033, 0.73, 0.0012, 0.0080, 0.0048);
    private static readonly Numbers English = new(0.51, 0.0030, 0.73, 0.0012, 0.0070, 0.0043);
    private static readonly Numbers Carom = new(0.51, 0.0048, 0.75, 0.0011, 0.0095, 0.0056);

    /// <summary>The cues for breaks and jumps are the same on every table.</summary>
    public static Numbers Of(TableSize table, CueKind cue) => cue switch
    {
        CueKind.Break => Break,
        CueKind.Jump => Jump,
        CueKind.LowSquirt => LowSquirt,
        _ => TablePlan.Of(table).Balls switch
        {
            BallSet.Snooker => Snooker,
            BallSet.Blackball => English,
            BallSet.Carom => Carom,
            _ => Pool,
        },
    };

    /// <param name="friction">Of the tip on the ball: <see cref="Fresh"/>, or less with the chalk worn off.</param>
    public static void Set(CueStick stick, in Numbers of, TableBody body, double friction = Fresh) =>
        stick.Kind(body, of.Mass, of.EndMass, of.Bounce, of.Seconds, of.TipRadius, of.TipHalf, friction);
}
