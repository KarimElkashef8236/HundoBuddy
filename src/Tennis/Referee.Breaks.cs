namespace HundoBuddy.Tennis;

/// <summary>What happens between the rallies: breaks, pauses, wrong calls and the end.</summary>
internal sealed partial class Referee
{
    private bool IsReady(Side who) => who == Side.A ? _now.IsReadyA : _now.IsReadyB;

    private bool IsWarned(Side who) => who == Side.A ? _now.IsWarnedA : _now.IsWarnedB;

    private void SetReady(Side who, bool isReady)
    {
        _now.IsReadyA = who == Side.A ? isReady : _now.IsReadyA;
        _now.IsReadyB = who == Side.B ? isReady : _now.IsReadyB;
    }

    /// <summary>Where it goes on after a call.</summary>
    private void Follow()
    {
        bool isGameWon = _now.Result != Side.None && _points.IsNewGame;
        Hold();
        if (Score.IsOver)
        {
            _now.Phase = Phase.Over;
        }
        else if (isGameWon || Score.AreEndsChanged != _now.AreEndsChanged)
        {
            _now.Phase = isGameWon ? Phase.Interval : Phase.Ends;
            _now.IsReadyA = _now.IsReadyB = false;
        }
    }

    /// <summary>Leaves a pause, a break or a change of ends once nothing is in the way and both have said that they are ready.</summary>
    private void GoOn()
    {
        if (_now.Pauses != 0 || !_now.IsReadyA || !_now.IsReadyB || _now.Phase is not (Phase.Paused or Phase.Interval or Phase.Ends))
        {
            return;
        }
        if (_now.LastCall.Verdict == Verdict.None)
        {
            _now.LastCall = default; // It was only about the pause.
        }
        if (_now.Phase == Phase.Paused && _now.Back == Phase.Over)
        {
            _now.Phase = Phase.Over;
            return;
        }
        Hold();
        _now.AreEndsChanged = Score.AreEndsChanged; // The players change ends here, if they have to.
    }

    // ---------- Pauses ----------

    /// <summary>One bit for each side, or for nobody, and each reason. A reason that isn't known has the last one.</summary>
    private static int PauseBit(Side who, byte why)
    {
        const int Reasons = 6;
        int reason = why < FirstPause || why > TimeOut ? Reasons - 1 : why - FirstPause;
        return 1 << (int)who * Reasons + reason;
    }

    private Call Pause(in RefereeEvent e)
    {
        if (IsRally && e.Why is Away or TimeOut)
        {
            return Refuse(e.Who, NotNow); // Nobody saves a lost ball by opening the menu.
        }
        int pause = PauseBit(e.Who, e.Why);
        Call call = default;
        if (_now.Phase == Phase.Paused)
        {
            _now.Pauses |= pause;
        }
        else
        {
            if (IsRally || _now.Phase == Phase.Toss)
            {
                call = End(Side.None, e.Why);
                Hold();
            }
            else
            {
                if (_now.Phase == Phase.Called)
                {
                    Follow(); // The point that was just called counts.
                }
                Say(Verdict.None, e.Who, e.Why);
            }
            Phase back = _now.Phase;
            Hold();
            _now.Phase = Phase.Paused;
            _now.Back = back;
            _now.Pauses = pause;
        }
        _now.IsReadyA = _now.IsReadyB = false;
        return call;
    }

    private static Call Refuse(Side who, byte why) => new() { Verdict = Verdict.NotNow, For = who, Why = why };

    // ---------- Wrong calls, and the end ----------

    /// <summary>
    /// The last rally shall be a let, A's or B's, or one more point back is taken off. Whoever asks for something that is worse
    /// for himself than what was called needs nobody's consent.
    /// </summary>
    private Call Fix(in RefereeEvent e)
    {
        if (IsRally || _now.Phase == Phase.Toss || _now.WasStopped || _now.Rallies == 0 || Rules.Mode != PlayMode.Match)
        {
            return Refuse(e.Who, NotNow);
        }
        bool isBack = e.Fix == FixTo.OneMoreBack;
        Side wanted = e.Fix == FixTo.A ? Side.A : e.Fix == FixTo.B ? Side.B : Side.None;
        if (isBack ? _points.Count == 0 : wanted == _now.Result)
        {
            return Refuse(e.Who, NothingToChange);
        }
        if (!e.IsAgreed && (isBack || GoodFor(e.Who, wanted) > GoodFor(e.Who, _now.Result)))
        {
            return Refuse(e.Who, NeedsConsent);
        }
        if (isBack || _now.Result != Side.None)
        {
            _points.DropLast();
        }
        if (wanted != Side.None)
        {
            _points.Add(wanted);
        }
        _now.Result = wanted;
        bool isPaused = _now.Phase == Phase.Paused;
        if (isPaused)
        {
            State paused = _now;
            Follow();
            paused.Back = _now.Phase;
            _now = paused;
        }
        else
        {
            Hold();
            _now.Phase = Phase.Called;
        }
        return Say(Verdict.Fixed, wanted, Corrected);
    }

    private static int GoodFor(Side who, Side winner) => winner == who ? 2 : winner == Side.None ? 1 : 0;

    private Call Stop()
    {
        if (IsRally || _now.Phase == Phase.Toss)
        {
            End(Side.None, Stopped);
        }
        Hold();
        _now.Phase = Phase.Over;
        _now.WasStopped = !Score.IsOver;
        _now.Pauses = 0;
        return Say(Verdict.Stopped, Side.None, Stopped);
    }
}
