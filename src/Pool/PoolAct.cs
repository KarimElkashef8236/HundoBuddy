using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

internal enum PoolActKind : byte { Shot, Choose, Lot, Next, GiveUp, Stalemate, Fix }

/// <summary>What may be chosen after a foul, a weak break or a push out.</summary>
[System.Flags]
internal enum PoolChoice : byte
{
    None = 0,
    /// <summary>I play from here. A shot says the same.</summary>
    Play = 1,
    /// <summary>You play from here.</summary>
    Again = 2,
    /// <summary>The balls go back and you play the same shot once more.</summary>
    Back = 4,
    /// <summary>A new rack, and I break it.</summary>
    RackForMe = 8,
    RackForYou = 16,
    /// <summary>The cue ball anywhere: six reds, after the fifth miss.</summary>
    Anywhere = 32,
}

/// <summary>"Wrong call?"</summary>
internal enum PoolFix : byte { WasGood, WasFoul, PlayAgain }

/// <summary>
/// Everything about one shot that the referee has to know. Made from the physics by <see cref="ShotLog"/> on the PC of
/// whoever struck, sent, and judged on both.
/// </summary>
internal struct PoolFacts
{
    /// <summary>What the cue ball touched first, one bit each. Two bits: both in the same moment.</summary>
    public uint First;
    /// <summary>Balls that touched a cushion or fell, balls that crossed the line of the break, and balls that are gone.</summary>
    public uint Driven, Over, Potted, Off;
    /// <summary>Potted so plainly that nobody had to say it.</summary>
    public uint Plain;
    /// <summary>The cue ball jumped over them, and that before or right after its first hit.</summary>
    public uint Jumped, JumpedEarly;
    /// <summary>Moved by the strike itself although it lay touching, and moved by a hand.</summary>
    public uint Moved, Touched;
    /// <summary>Three bits for each ball from 0 on: the pocket it fell into. See <see cref="PocketOf"/>.</summary>
    public ulong Pockets;
    public bool IsBehindLine, HasRailAfter, HasAnyRail, IsCueBallPotted, IsCueBallOff, IsDouble, IsPush, IsLate;
    public byte CueRailsAfter;

    /// <summary>What was said before the shot. Ball 0 and pocket 7: nothing.</summary>
    public byte CalledBall, CalledPocket;
    public bool IsSafety, IsPushOut;
    /// <summary>The colour that the cue pointed at, 0 for none.</summary>
    public byte Aim;

    /// <summary>How well a ball that is on could be hit before the shot, and the next one after it: 0 to 3, see <see cref="PoolSight"/>.</summary>
    public byte SightBefore, SightAfter;
    /// <summary>Balls that touched the cue ball before the shot, and after it.</summary>
    public uint TouchingBefore, TouchingAfter;
    /// <summary>The one ball that hides the ball on from the cue ball afterwards, 0 when it is none or several.</summary>
    public byte HiddenBy;
    /// <summary>Spots with a ball on them afterwards, before anything is put back: a bit for each of snooker's colours.</summary>
    public byte TakenSpots;
    /// <summary>Straight pool, for the fifteenth ball and the cue ball. See <see cref="NearRack"/>.</summary>
    public NearRack LastBallAt, CueBallAt;
    /// <summary>Speed pool: tenths of a second since the break.</summary>
    public ushort Clock;

    public int PocketOf(int ball) => (int)(Pockets >> (3 * ball) & 7);
}

/// <summary>Where a ball lies when the next fourteen balls of straight pool are racked.</summary>
internal enum NearRack : byte { Free, InTheRack, BehindTheLine, OnHeadSpot, Potted }

/// <summary>One thing that changes the match. Both PCs step through the same acts and so have the same match.</summary>
internal struct PoolAct
{
    public PoolActKind Kind;
    /// <summary>The winner of the coin, who gives up, or who says that a call was wrong.</summary>
    public Side Who;
    public PoolChoice Choice;
    public PoolFix Fix;
    /// <summary>The friend has said yes to it.</summary>
    public bool IsAgreed;
    public PoolFacts Facts;
}

/// <summary>Where a ball has to be put after a shot.</summary>
internal enum PoolSpot : byte
{
    Foot, Head, Centre, Yellow, Green, Brown, Blue, Pink, Black,
    /// <summary>As near to its own spot as it goes, because all of them are taken.</summary>
    NearOwn,
}

internal struct PoolSpotting
{
    public byte Ball;
    public PoolSpot Spot;
}

/// <summary>What has to happen with the whole table.</summary>
internal enum PoolRackWish : byte { None, Full, Fourteen, BallsBack }
