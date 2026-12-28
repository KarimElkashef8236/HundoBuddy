namespace HundoBuddy.Pool;

/// <summary>
/// How far the table goes to bring your hands and the cue together. Calm: only what you ask for with the trigger, and the
/// cue rests on a hand that is right under it. Strong: as it was in 0.9.0. Off: as calm, and the cue never leaves the hand
/// that has it before you pull the trigger.
/// </summary>
internal enum HandMagnet : byte { Calm, Strong, Off }

/// <summary>
/// The numbers behind <see cref="HandMagnet"/>, in metres and seconds.
///
/// In 0.9.0 the cue swung onto a free hand half a metre beside it, the bridge fell onto the cloth from any height and slid
/// to the ball, a rest came that nobody had asked for, and closing the hand round the cue froze it. After an evening the
/// players said that the hand magnetizes way too much. So the calm hand is drawn where the real one is, and whatever has to
/// move goes slowly.
/// </summary>
internal sealed class MagnetNumbers
{
    // Not constants, so they can be tried out while the game runs.
    public static readonly MagnetNumbers Strong = new()
    {
        LiesInBoth = true, Beside = 0.50, BesideOff = 0.60, Furthest = 1.10, Slide = 0.15, Plant = 0.10, Away = 0.40, BallFrom = 0.16, BallTo = 0.20,
    };

    public static readonly MagnetNumbers Calm = CalmOnes(true), Off = CalmOnes(false);

    /// <summary>Nothing happens to a hand by itself. The other numbers only say how much.</summary>
    public bool IsCalm;

    /// <summary>The cue lies on the bridge hand before the bridge stands: when that hand is so near the cue, and until it is so far.</summary>
    public bool LiesInBoth;
    public double Beside, BesideOff;
    /// <summary>From the fist to that hand, at most.</summary>
    public double Furthest;
    /// <summary>It has to be there for so long, and away for so long.</summary>
    public double ComesAfter, LeavesAfter;
    /// <summary>How long the cue takes from one hand to both and back, and onto the bridge.</summary>
    public double Slide, Plant;

    /// <summary>The bridge stands when the hand has to go down no further than this to lie on the cloth or on the rail.</summary>
    public double High = double.PositiveInfinity;
    /// <summary>The trigger counts after so long, and is let go after so long: a finger that only rests on it does neither.</summary>
    public double PulledFor, OpenFor;
    /// <summary>The bridge goes when the real hand is so far from where it was put, or the real fist from the one on the cue.</summary>
    public double Away, FistAway = double.PositiveInfinity;
    /// <summary>And when the controller that holds it is out of sight for longer than this.</summary>
    public double Unseen;

    /// <summary>A hand that carries a ball is drawn at the ball from the first distance on, and until the second one.</summary>
    public double BallFrom, BallTo;

    public static MagnetNumbers Of(HandMagnet magnet) => magnet switch { HandMagnet.Strong => Strong, HandMagnet.Off => Off, _ => Calm };

    private static MagnetNumbers CalmOnes(bool liesInBoth) => new()
    {
        IsCalm = true, LiesInBoth = liesInBoth, Beside = 0.08, BesideOff = 0.14, Furthest = 0.90, ComesAfter = 0.15, LeavesAfter = 0.05,
        Slide = 0.30, Plant = 0.30, High = 0.15, PulledFor = 0.06, OpenFor = 0.06, Away = 0.18, FistAway = 0.18, Unseen = 1.5,
        BallFrom = 0.06, BallTo = 0.10,
    };
}

/// <summary>What is said about a bridge that doesn't stand. What to do, not what is wrong.</summary>
internal static class BridgeWords
{
    public static string Of(BridgeRefusal why) => why switch
    {
        BridgeRefusal.NotOver => "Put your hand over the table, then pull the trigger.",
        BridgeRefusal.TooHigh => "Put your hand down on the cloth.",
        BridgeRefusal.TooLow => "Your hand is under the cloth. Lift it a little.",
        BridgeRefusal.AtBall => "Put your hand a little further from the cue ball.",
        BridgeRefusal.BeforeBall => "Put your hand behind the cue ball.",
        BridgeRefusal.FistNear => "Hold the cue further back.",
        _ => null,
    };

    /// <summary>For <see cref="HandHint"/>, which counts how often each was shown.</summary>
    public static string Key(BridgeRefusal why) => why switch
    {
        BridgeRefusal.NotOver => "pool-not-over",
        BridgeRefusal.TooHigh => "pool-too-high",
        BridgeRefusal.TooLow => "pool-too-low",
        BridgeRefusal.AtBall => "pool-at-ball",
        BridgeRefusal.BeforeBall => "pool-before-ball",
        _ => "pool-fist-near",
    };

    public static string Of(HandMagnet magnet) => magnet switch
    {
        HandMagnet.Strong => "Hand magnet: strong. The cue comes to your hand.",
        HandMagnet.Off => "Hand magnet: off. The trigger puts the cue on your hand.",
        _ => "Hand magnet: calm.",
    };
}
