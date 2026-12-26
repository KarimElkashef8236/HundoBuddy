using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// Pauses, and going on after them: wishes that stay until the match has followed them. The match forgets that you are
/// ready with every new pause of either of you, and nobody would know why nothing happens then. So it is said again as
/// long as the break lasts. No game objects.
/// </summary>
internal sealed class TennisWishes
{
    private const byte FirstPause = 40, LastPause = 45;

    private static double _readyAgain = 3; // Seconds.

    private readonly Action<AskKind, byte> _ask;
    private double _nextReady;
    private int _pauses; // Mine that are open, one bit for each reason.

    /// <param name="ask">Tells the match, with the reason of a pause.</param>
    public TennisWishes(Action<AskKind, byte> ask) => _ask = ask;

    /// <summary>A pause of mine is open.</summary>
    public bool IsPaused => _pauses != 0;

    /// <summary>
    /// "Ready" was pressed in this break. Also while a pause of mine is still open, such as an alarm: the match goes on when
    /// that is over, and until then the panel has to show that the press has counted.
    /// </summary>
    public bool HasSaidReady { get; private set; }

    public void Clear()
    {
        HasSaidReady = false;
        _pauses = 0;
        _nextReady = 0;
    }

    /// <summary>Several times a second.</summary>
    /// <param name="isFree">Without a score nobody has to press anything, nor in a pause that began with the last point.</param>
    public void Poll(Phase phase, bool isFree, double now)
    {
        if (!TennisPages.IsBreak(phase))
        {
            HasSaidReady = false;
            _nextReady = 0;
        }
        else if ((HasSaidReady || isFree) && !IsPaused && now >= _nextReady)
        {
            _nextReady = now + _readyAgain;
            _ask(AskKind.Ready, 0);
        }
    }

    /// <summary>The button "Ready". It ends the time-out, too, if that was mine.</summary>
    public void SayReady(Phase phase)
    {
        Want(TennisPause.TimeOut, false, phase);
        HasSaidReady = true;
        _nextReady = 0;
    }

    /// <summary>
    /// Whether I need a pause for this reason. Say it as often as you like: it is asked for once, and taken back once. Not
    /// when the match is over: there is nothing left to stop, and both would have to press "Ready" before one of them could
    /// press "Play again".
    /// </summary>
    public void Want(byte why, bool isPause, Phase phase)
    {
        if (why < FirstPause || why > LastPause)
        {
            return;
        }
        isPause &= phase != Phase.Over;
        int bit = 1 << (why - FirstPause);
        if ((_pauses & bit) != 0 == isPause)
        {
            return;
        }
        _nextReady = 0;
        if (isPause)
        {
            _pauses |= bit;
            HasSaidReady = false;
        }
        else
        {
            _pauses &= ~bit;
        }
        _ask(isPause ? AskKind.Pause : AskKind.Clear, why);
    }
}

/// <summary>The reasons for a pause, as the referee numbers them.</summary>
internal static class TennisPause
{
    public const byte Headset = 40, Connection = 41, Away = 42, Ship = 43, TimeOut = 44;
}
