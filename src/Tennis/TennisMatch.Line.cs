using System;
using System.Globalization;

namespace HundoBuddy.Tennis;

/// <summary>What happens when the line is cut, and when a match goes on that was begun earlier.</summary>
internal sealed partial class TennisMatch
{
    private const double WaitingAfter = 3.0, CutAfter = 8.0;
    private const double OwnSleep = 1.0;       // Seconds without a frame or a tick. Then it was me who wasn't there.
    private const double FramesStopped = 0.25; // Seconds.
    private const byte FirstPause = 40, ConnectionPause = 41, LastPause = 44;
    private const string SheetVersion = "1";

    private struct Wish
    {
        public AskKind What;
        public byte Why;
        public FixTo Fix;
    }

    private double _now = double.NaN, _heardAt;
    private bool _wasCut;         // He was silent for so long that both send what they have.
    private bool _looksAtRally;   // As soon as both have the same, a rally that is still open is stopped.
    private bool _waitsForSheet;  // I begin with an old match, and don't know yet whether his is longer.
    private bool _isTakenOver;    // The match came from a sheet, with pauses in it that I may know nothing of.
    private readonly Wish[] _early = new Wish[12]; // Asked while waiting for his sheet. One for each kind, and for each pause.
    private int _earlyCount;
    private int _myPauses;        // Reasons that hold right now, one bit each.

    private bool IsWaiting => _now - _heardAt >= WaitingAfter;

    private void SetClock(double now)
    {
        if (double.IsNaN(_now))
        {
            _heardAt = _nextBeat = now;
            _now = now;
        }
        else if (now > _now)
        {
            _heardAt += now - _now > OwnSleep ? now - _now : 0.0;
            _now = now;
        }
    }

    private void HearFriend()
    {
        if (IsWaiting)
        {
            _wasCut = _looksAtRally = true;
        }
        _heardAt = _now;
    }

    /// <summary>Several times a second. Keeps the match going when no picture is drawn, for example with the headset off.</summary>
    public void Poll(double now)
    {
        SetClock(now);
        if (!(now - _input.Now < FramesStopped))
        {
            DoBusiness();
        }
        KeepInTouch();
    }

    // ---------- The whole match ----------

    /// <summary>For the friend, and for the file.</summary>
    public string ToSheet() => SheetStart + _chain.ToSheet();

    private string SheetStart => SheetVersion + "|" + MatchId.ToString(CultureInfo.InvariantCulture) + "|";

    private bool TryOpenSheet(string text, out string sheet)
    {
        string start = SheetStart;
        bool isMine = text != null && text.StartsWith(start, StringComparison.Ordinal);
        sheet = isMine ? text.Substring(start.Length) : null;
        return isMine;
    }

    /// <summary>
    /// Goes on with a match that was kept. Until the friend has sent what he has, nothing is said and nothing is taken:
    /// his can be longer, and a number must never be given twice.
    /// </summary>
    /// <param name="sheet">From ToSheet. Null when only the friend has one: then this waits for it.</param>
    /// <returns>Whether there is something to go on with.</returns>
    public bool GoOnFrom(string sheet)
    {
        _waitsForSheet = true;
        if (!TryOpenSheet(sheet, out string mine) || !_chain.TakeSheet(mine, false))
        {
            return false;
        }
        TakeOver();
        return true;
    }

    /// <summary>The match is another one than a moment ago.</summary>
    private void TakeOver()
    {
        _phase = Truth.Phase;
        _tripOf = 0;
        _hasHisHand = false;
        _holdFrom = _nextAt = double.IsNaN(_now) ? double.NegativeInfinity : _now + TennisNumbers.AfterLet;
        KeepScore();
        _lastCall = Truth.LastCall;
        // A ball that is in the air has to be judged by somebody. If that is me, it starts now, much too late.
        _hasNewBall = ChainRules.IsRally(_phase) && _chain.HasWord;
        _isOldNews = true;
        _newHit = _chain.LastHit;
        _newAlong = 0.0;
        _isTakenOver = true;
    }

    /// <summary>Both have the same now, or he gets mine and has it in a moment.</summary>
    private void BeInStep()
    {
        bool isNew = _isTakenOver, looks = _looksAtRally || _waitsForSheet;
        _isTakenOver = _looksAtRally = _waitsForSheet = false;
        if (looks && ChainRules.IsRally(Truth.Phase))
        {
            // Nobody has seen how this rally went on. It is a let, and goes on when both are ready.
            Ask(AskKind.Pause, ConnectionPause);
            Ask(AskKind.Clear, ConnectionPause);
        }
        if (isNew)
        {
            ClearOldPauses();
        }
        for (int i = 0; i < _earlyCount; i++)
        {
            Ask(_early[i].What, _early[i].Why, _early[i].Fix);
        }
        _earlyCount = 0;
    }

    /// <summary>
    /// Keeps a wish until his sheet has come. A newer one takes the place of the older one about the same thing. If all were
    /// kept, they would be too many when the line hangs for a while, and if the end of an alarm were left out, its pause
    /// would never end.
    /// </summary>
    private void AskLater(in Wish wish)
    {
        int left = 0;
        for (int i = 0; i < _earlyCount; i++)
        {
            Wish old = _early[i];
            bool isSame = IsAboutPause(old) && IsAboutPause(wish) ? old.Why == wish.Why : old.What == wish.What;
            bool isForgotten = old.What == AskKind.Ready && wish.What == AskKind.Pause; // As the match does it.
            if (!isSame && !isForgotten)
            {
                _early[left++] = old;
            }
        }
        _earlyCount = left;
        if (_earlyCount < _early.Length)
        {
            _early[_earlyCount++] = wish;
        }
    }

    private static bool IsAboutPause(in Wish wish) => wish.What is AskKind.Pause or AskKind.Clear;

    /// <summary>
    /// A pause for a reason of mine that isn't so, for example from another day, would never end. The match can be in one, or
    /// the wish for it is still open and somebody makes a rule of it in a moment.
    /// </summary>
    private void ClearOldPauses()
    {
        for (byte why = FirstPause; why <= LastPause; why++)
        {
            if ((_myPauses & BitOf(why)) == 0 && (Truth.Phase == Phase.Paused || _chain.WantsPause(why)))
            {
                Ask(AskKind.Clear, why);
            }
        }
    }

    private static int BitOf(byte why) => why >= FirstPause && why <= LastPause ? 1 << (why - FirstPause) : 0;
}
