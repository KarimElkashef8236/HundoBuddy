using HundoBuddy.Halls;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// What the computer makes of the game: at whom its drone looks, and for how long it is happy or sad after a shot. It only
/// watches the match, and what it feels changes nothing about how it plays. Pure.
/// </summary>
internal sealed class RobotFace
{
    private static double _feels = 2.5, _feelsLong = 6; // Seconds: after a shot, and after a rack.

    private PoolMatch _match;
    private Side _striker;   // Whose turn it was when the balls lay still for the last time.
    private bool _wasRest, _wasSafety, _wasBreak;
    private double _until = double.NegativeInfinity;
    private DroneMood _mood;

    public DroneMood Mood { get; private set; }

    /// <summary>At you. Otherwise at the cue ball.</summary>
    public bool LooksAtYou { get; private set; }

    /// <summary>One picture, after the match has gone on to it.</summary>
    /// <param name="side">The computer's.</param>
    /// <param name="isAsking">It would like to play from where you stand, or to get past you.</param>
    public void Step(PoolMatch match, Side side, bool isAsking, double shown)
    {
        PoolSituation now = match.Now;
        bool isRest = match.Moment == PoolMoment.Rest, isRun = match.Moment is PoolMoment.Shot or PoolMoment.Waits;
        if (!ReferenceEquals(match, _match))
        {
            _match = match;
            _until = double.NegativeInfinity;
            _striker = Side.None;
        }
        else if (!isRun && !_wasRest && _striker != Side.None)
        {
            // The balls lie still, and the referee has spoken. Only once for each shot.
            _mood = Feel(now, side, _striker, _wasSafety, _wasBreak);
            _until = shown + (now.Phase is PoolPhase.Over or PoolPhase.Match ? _feelsLong : _feels);
            _striker = Side.None;
        }
        if (isRest)
        {
            (_striker, _wasSafety, _wasBreak) = (now.Turn, match.IsSafety, now.Phase == PoolPhase.Break);
        }
        _wasRest = !isRun;
        Mood = shown < _until ? _mood : DroneMood.Calm;
        LooksAtYou = !isRun && (isAsking || now.Turn != side || now.Phase is PoolPhase.Over or PoolPhase.Match);
    }

    /// <summary>What a shot was for the computer.</summary>
    internal static DroneMood Feel(in PoolSituation now, Side side, Side striker, bool wasSafety, bool wasBreak)
    {
        if (now.Phase is PoolPhase.Over or PoolPhase.Match)
        {
            return now.Winner == side ? DroneMood.Happy : now.Winner == Side.None ? DroneMood.Calm : DroneMood.Sad;
        }
        if (striker == side)
        {
            // Nobody has to be sad about a break or a safety after which it is your turn, unless it was a foul.
            bool isFoul = now.Turn != side && (now.Hand != CueBallHand.No || now.IsFree);
            return now.Turn == side ? DroneMood.Happy : (wasSafety || wasBreak) && !isFoul ? DroneMood.Calm : DroneMood.Sad;
        }
        return now.Turn == side && (now.Hand != CueBallHand.No || now.IsFree) ? DroneMood.Happy : DroneMood.Calm;
    }
}
