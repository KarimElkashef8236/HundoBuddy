using System;

namespace HundoBuddy.Tennis;

/// <summary>Everything between the rallies: wishes, calls, and what goes on by itself.</summary>
internal sealed partial class TennisMatch
{
    private const int MostRules = 8;             // In one frame.
    private const double LongestToss = 2.0;      // Seconds.
    private const double ReadyInVain = 2.5;      // Seconds. If a pause still goes on then, I look whether it is my fault.
    private const uint MostWorldSeconds = 0xFFFFFF;

    private Phase _phase;                        // After the last message.
    // When it goes on after a call, and from when on a ball may be in a hand.
    private double _nextAt = double.NegativeInfinity, _holdFrom = double.NegativeInfinity;

    private double _readySince = double.NaN;     // I have said it in this pause, for the first time then.
    private int _games;
    private bool _isOver, _areEndsChanged;
    private Call _lastCall;
    private byte _questionTold;

    /// <summary>
    /// A wish of the player on this PC: a button, or an alarm. It is remembered until it is answered, so it needs to be said
    /// once only. Whoever has the word makes a rule of it.
    /// </summary>
    public void Ask(AskKind what, byte why = 0, FixTo fix = FixTo.Let)
    {
        if (what is AskKind.Pause)
        {
            _myPauses |= BitOf(why);
        }
        else if (what is AskKind.Clear)
        {
            _myPauses &= ~BitOf(why);
        }
        else if (what is AskKind.Ready && _phase == Phase.Paused)
        {
            _readySince = double.IsNaN(_readySince) ? _now : _readySince;
            if (_now - _readySince > ReadyInVain)
            {
                _readySince = double.PositiveInfinity; // Once is enough.
                ClearOldPauses();
            }
        }
        if (_waitsForSheet)
        {
            AskLater(new Wish { What = what, Why = why, Fix = fix });
        }
        else if (_chain.Ask(what, why, fix) != 0)
        {
            SendAsk(_chain.LastAsk);
        }
    }

    /// <summary>My own wrong call is still open: nobody has ruled on it, refused it or taken it back.</summary>
    public bool IsMyFixOpen => _chain.IsFixOpenOf(Me);

    /// <summary>A wrong call of the friend that needs my yes and doesn't have it yet.</summary>
    public bool FriendWants(out FixTo fix)
    {
        bool isOpen = _chain.FriendWants(out AskMessage ask);
        fix = ask.Fix;
        return isOpen;
    }

    /// <summary>The answer to what FriendWants shows.</summary>
    public void AgreeToFriend(bool yes)
    {
        const byte HisQuestion = 1;
        Ask(yes ? AskKind.Agree : AskKind.Withdraw, HisQuestion);
    }

    /// <summary>What I have to do as the one with the word, whatever the ball does.</summary>
    private void DoBusiness()
    {
        // Nobody's wish takes a ball away that was just thrown up for a serve. But when no pictures are drawn any more it never comes
        // down, and then the break that a headset asks for when it is taken off would never begin.
        bool isInAir = _serve.State == BallHand.Tossed && !_serve.IsPlay && _now - _input.Now < FramesStopped && _shown - _serve.TossZero < LongestToss;
        if (_waitsForSheet || (isInAir && HasWord && _phase == Phase.Hold))
        {
            return;
        }
        for (int i = 0; i < MostRules; i++)
        {
            if (_chain.MustEndFirst(out EndMessage end))
            {
                if (!SayEnd(end))
                {
                    break;
                }
            }
            else if (!_chain.TryRuleAsk(out RuleMessage rule) || !SayRule(rule))
            {
                break;
            }
        }
        if (HasWord && _phase == Phase.Called && _now >= _nextAt && !IsWaiting)
        {
            SayRule(new RuleMessage { What = RuleKind.Next, Who = Me });
        }
    }

    private uint WorldSeconds => (uint)Math.Max(0.0, Math.Min(MostWorldSeconds, _input.WorldSeconds));

    private bool SayRule(RuleMessage rule)
    {
        rule.WorldSeconds = WorldSeconds;
        var link = new ChainLink { Kind = LinkKind.Rule, Rule = rule };
        return Say(ref link);
    }

    private bool SayEnd(EndMessage end)
    {
        end.WorldSeconds = WorldSeconds;
        var link = new ChainLink { Kind = LinkKind.End, End = end };
        return Say(ref link);
    }

    // ---------- After a message ----------

    /// <summary>A message of the chain has just changed the match, mine or his.</summary>
    private void Applied(in ChainLink link)
    {
        Phase before = _phase;
        _phase = Truth.Phase;
        _readySince = _phase == Phase.Paused ? _readySince : double.NaN;
        _hasHisHand = false;
        Verdict verdict = VerdictOf(link, before);
        if (verdict != Verdict.None)
        {
            Tell(new News { Kind = NewsKind.Call, At = _now + _lead, Call = Truth.LastCall });
        }
        TellResults();
        if (_phase == Phase.Called)
        {
            _nextAt = _now + (verdict is Verdict.Point or Verdict.Warning ? TennisNumbers.AfterPoint : TennisNumbers.AfterLet);
        }
        else if (verdict is Verdict.Again or Verdict.RallyOver)
        {
            _holdFrom = _now + TennisNumbers.AfterLet;
        }
        else if (before != Phase.Hold)
        {
            _holdFrom = _now;
        }
    }

    /// <summary>What the board has to tell about this message, or None.</summary>
    private Verdict VerdictOf(in ChainLink link, Phase before)
    {
        bool isCall = link.Kind == LinkKind.End || (link.Kind == LinkKind.Rule && link.Rule.What switch
        {
            RuleKind.Again or RuleKind.Stop => true,
            RuleKind.Fix => !IsSame(Truth.LastCall, _lastCall) || (_phase == Phase.Called && before != Phase.Called),
            RuleKind.Pause => ChainRules.IsRally(before),
            _ => false,
        });
        _lastCall = Truth.LastCall;
        return isCall ? _lastCall.Verdict : Verdict.None;
    }

    private static bool IsSame(in Call a, in Call b) => a.Verdict == b.Verdict && a.For == b.For && a.Why == b.Why;

    private void TellResults()
    {
        ScoreNow score = Truth.Score;
        int games = score.GamesA + score.GamesB;
        if (score.IsOver && !_isOver)
        {
            Tell(NewsKind.MatchEnd, score.Winner);
        }
        else if (games > _games)
        {
            Tell(NewsKind.GameEnd, Truth.LastCall.For);
        }
        if (Truth.AreEndsChanged != _areEndsChanged)
        {
            Tell(NewsKind.EndsChange, Side.None);
        }
        KeepScore();
    }

    private void KeepScore()
    {
        ScoreNow score = Truth.Score;
        _games = score.GamesA + score.GamesB;
        _isOver = score.IsOver;
        _areEndsChanged = Truth.AreEndsChanged;
    }

    /// <summary>A wrong call that he wants changed, and that needs my yes. Told once.</summary>
    private void TellQuestion()
    {
        if (!_chain.FriendWants(out AskMessage ask))
        {
            _questionTold = 0;
            return;
        }
        if (ask.Number != _questionTold)
        {
            _questionTold = ask.Number;
            Tell(NewsKind.FriendAsks, ask.Fix == FixTo.A ? Side.A : ask.Fix == FixTo.B ? Side.B : Side.None);
        }
    }
}
