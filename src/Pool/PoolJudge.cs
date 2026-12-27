using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

internal enum PoolPhase : byte
{
    /// <summary>A coin is thrown by the PC that has the word.</summary>
    Lot,
    Break, Shot,
    /// <summary>Somebody has to choose. A shot means "play".</summary>
    Choice,
    /// <summary>The rack is won. "Next rack".</summary>
    Over,
    /// <summary>The match is won.</summary>
    Match,
}

internal enum BallGroup : byte { None, Low, High }

/// <summary>
/// How the match stands, for everybody who isn't the referee: the board, the panel, "Line up", the hands and the
/// computer player.
/// </summary>
internal struct PoolSituation
{
    public PoolGame Game;
    public PoolPhase Phase;
    /// <summary>Whoever strikes or chooses next, and whoever broke this rack.</summary>
    public Side Turn, Breaker;
    /// <summary>Of the rack, or of the match in <see cref="PoolPhase.Match"/>.</summary>
    public Side Winner;
    public CueBallHand Hand;
    /// <summary>Balls that are in the game, and those that may be hit first now. One bit each.</summary>
    public uint Left, On;
    /// <summary>Of player A. The other one has the other group.</summary>
    public BallGroup Group;
    public PoolChoice Choices;
    /// <summary>9-ball and 10-ball, right after the break.</summary>
    public bool MayPushOut;
    /// <summary>A free ball or a free shot.</summary>
    public bool IsFree;
    /// <summary>A pot that isn't plain only counts when its pocket was pointed at. A colour of snooker may be named.</summary>
    public bool NeedsCall, MayNameColour;
    /// <summary>One more miss, or one more foul in a row, costs the rack.</summary>
    public bool IsWarned;
    public int PointsA, PointsB, RacksA, RacksB, FoulsA, FoulsB, LivesA, LivesB;
    /// <summary>Points or balls in this visit to the table.</summary>
    public int Run;
    /// <summary>Speed pool: tenths of a second. -1: hasn't played yet.</summary>
    public int TimeA, TimeB;

    public readonly BallGroup GroupOf(Side side) => side == Side.A || Group == BallGroup.None ? Group
        : Group == BallGroup.Low ? BallGroup.High : BallGroup.Low;
}

/// <summary>
/// What decides about a match: the referee of the rules, or nobody at all while you practise. It never sees a clock, a
/// throw of the dice or a setting, so two PCs that feed it the same acts have the same match. The loser of a mistake here
/// is always one of two friends, so every branch has a case in the tests.
/// </summary>
internal abstract class PoolJudge
{
    protected PoolJudge(in PoolRules rules)
    {
        Rules = rules;
    }

    public PoolRules Rules { get; private protected set; }

    public abstract PoolSituation Now { get; }

    /// <summary>What the last act has to say on the board, the fouls first: numbers of <see cref="PoolCodes"/>.</summary>
    public readonly List<byte> Say = new(8);

    /// <summary>Balls that have to be put somewhere now, in this order, and what happens to the whole table.</summary>
    public readonly List<PoolSpotting> Spots = new(8);

    public PoolRackWish Rack { get; protected set; }

    /// <summary>One act. What makes no sense now changes nothing and says so (81, "Not now").</summary>
    public abstract void Step(in PoolAct act);

    /// <summary>Becomes the same as another one of the same kind. For trying an act out, and for "Wrong call?".</summary>
    public abstract void CopyFrom(PoolJudge other);

    /// <summary>Differs when the two PCs have a different match. Doesn't count Say, Spots and Rack.</summary>
    public abstract int Check();

    /// <summary>All of it, for a friend who comes back in the middle.</summary>
    public abstract void Write(BitBook to);

    /// <summary>False when it makes no sense. Then nothing has changed.</summary>
    public abstract bool TryRead(BitBook from);
}
