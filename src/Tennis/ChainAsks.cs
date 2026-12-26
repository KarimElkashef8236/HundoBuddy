namespace HundoBuddy.Tennis;

/// <summary>
/// Wishes: a pause, a wrong call, the ball. An ask changes nothing. Both PCs remember it until a rule answers it, and
/// whoever has the word, or gets it with the next hit, makes that rule. So it doesn't matter whose turn it is when
/// somebody presses a button, or what is on its way at that moment.
///
/// Some asks end by themselves, on both PCs at the same message: a wish for the ball with the next hit, and a wrong call
/// with the next hit or the next result. Whoever presses it means the one that the board shows at that moment.
/// </summary>
internal sealed partial class TennisChain
{
    private const byte MenuPause = 42, TimeOut = 44;
    private const byte MyOwn = 0, HisQuestion = 1; // Why of a Withdraw
    private const int Repeats = 10;                // Signs of life that say a Withdraw once more.

    // My last Withdraw of each kind, and how often it is still said. It leaves nothing open here that would be said again by
    // itself. When it got lost with the line, the friend's PC waited for an answer for ever, and nobody could serve.
    private readonly AskMessage[] _withdrawn = new AskMessage[2];
    private readonly int[] _withdrawnLeft = new int[2];

    private Side Friend => Sides.Other(_me);

    /// <summary>The whole of what I asked last, ready to be sent.</summary>
    public AskMessage LastAsk { get; private set; }

    /// <summary>
    /// A wish of mine. It is remembered here; the caller sends LastAsk. The same wish again keeps its number, and may be
    /// sent again without harm. Agree answers what FriendWants shows. Withdraw takes back my own wrong call; with why = 1,
    /// or when I have none, it is a no to the friend's.
    /// </summary>
    /// <returns>Its number, or 0 when there is nothing to ask.</returns>
    public byte Ask(AskKind what, byte why, FixTo fix)
    {
        LastAsk = default;
        if (what is AskKind.Agree or AskKind.Withdraw)
        {
            return Answer(what, why);
        }
        int same = SameWish(what, why, fix);
        if (same >= 0)
        {
            LastAsk = _asks[same].Ask;
        }
        else if (what != AskKind.None)
        {
            LastAsk = new AskMessage { What = what, Why = why, Fix = fix, About = Codec.NumberOf(Count), Number = Numbers(_me).Next() };
            Remember(_me, LastAsk, Count);
        }
        return LastAsk.Number;
    }

    private byte Answer(AskKind what, byte why)
    {
        int mine = what == AskKind.Withdraw && why != HisQuestion ? LastOf(_me, AskKind.Fix) : -1;
        int index = mine >= 0 ? mine : QuestionOfFriend();
        if (index < 0)
        {
            return 0;
        }
        byte number = Numbers(_me).Next();
        LastAsk = new AskMessage { What = what, Why = what == AskKind.Withdraw && mine < 0 ? HisQuestion : MyOwn, About = _asks[index].Ask.Number, Number = number };
        if (what == AskKind.Agree)
        {
            _asks[index].IsAgreed = true;
            _asks[index].AgreeNumber = number;
        }
        else
        {
            Close(index);
            _withdrawn[LastAsk.Why] = LastAsk;
            _withdrawnLeft[LastAsk.Why] = Repeats;
        }
        return number;
    }

    /// <summary>From the friend. One that comes twice, or after it was answered, changes nothing.</summary>
    public void TakeAsk(in AskMessage ask)
    {
        ChainAskNumbers his = Numbers(Friend);
        if (ask.Number == 0 || his.IsDone(ask.Number) || Find(Friend, ask.Number) >= 0)
        {
            return;
        }
        his.Saw(ask.Number);
        int seen = ask.About == 0 ? 0 : Count + AwayFrom(ask.About);
        if (ask.What == AskKind.Agree)
        {
            his.SetDone(ask.Number);
            int index = Find(_me, ask.About);
            if (index >= 0 && _asks[index].Ask.What == AskKind.Fix)
            {
                _asks[index].IsAgreed = true;
            }
        }
        else if (ask.What == AskKind.Withdraw)
        {
            his.SetDone(ask.Number);
            Side whose = ask.Why == HisQuestion ? _me : Friend;
            Numbers(whose).SetDone(ask.About);
            Close(Find(whose, ask.About));
        }
        else if (IsTooOld(ask.What, seen) || IsEnded(Friend, ask))
        {
            his.SetDone(ask.Number);
        }
        else
        {
            Remember(Friend, ask, seen);
        }
    }

    /// <summary>
    /// The next open ask that I may rule on now, as a finished rule. In a rally a menu and a time-out wait, so that nobody
    /// saves a lost ball with them. What needs the other's yes waits for that.
    /// </summary>
    public bool TryRuleAsk(out RuleMessage rule)
    {
        rule = default;
        if (!HasWord || _askCount == 0)
        {
            return false;
        }
        bool isRally = ChainRules.IsRally(Truth.Phase), mustEnd = MustEndFirst(out _);
        for (int i = 0; i < _askCount; i++)
        {
            ref OpenAsk open = ref _asks[i];
            bool waits = open.Ask.What switch
            {
                AskKind.Pause => IsOverAgain(i) || mustEnd || (isRally && IsPatient(open.Ask.Why)),
                AskKind.Stop => mustEnd,
                AskKind.Fix => isRally || NeedsYes(i),
                AskKind.TakeBall => isRally,
                _ => false,
            };
            if (!waits)
            {
                rule = new RuleMessage
                {
                    What = RuleOf(open.Ask.What), Who = open.By, Why = open.Ask.Why, Fix = open.Ask.Fix, IsAgreed = open.IsAgreed,
                    AskBy = open.By, AskNumber = open.Ask.Number,
                };
                return true;
            }
        }
        return false;
    }

    /// <summary>A wrong call of the friend that needs my yes, and doesn't have it yet.</summary>
    public bool FriendWants(out AskMessage ask)
    {
        int index = QuestionOfFriend();
        ask = index >= 0 ? _asks[index].Ask : default;
        return index >= 0;
    }

    /// <summary>I have asked for a pause for this reason, and nobody has made a rule of it yet.</summary>
    public bool WantsPause(byte why)
    {
        for (int i = 0; i < _askCount; i++)
        {
            if (_asks[i].By == _me && _asks[i].Ask.What == AskKind.Pause && _asks[i].Ask.Why == why)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A wrong call is open, whoever asked. Then nobody is ready to serve.</summary>
    public bool IsFixOpen => IsFixOpenOf(Side.A) || IsFixOpenOf(Side.B);

    /// <summary>This side's wrong call is open: agreed to or not, nobody has ruled on it, refused it or taken it back.</summary>
    public bool IsFixOpenOf(Side by) => LastOf(by, AskKind.Fix) >= 0;

    /// <summary>
    /// The friend struck a ball that is no good, and now somebody wants a pause or stops. The point isn't saved by that: the
    /// END that the card stands for goes out first.
    /// </summary>
    public bool MustEndFirst(out EndMessage end)
    {
        end = default;
        if (_lastHit.Card < 2 || !HasWord || !ChainRules.IsRally(Truth.Phase) || Truth.Rules.Mode != PlayMode.Match || !IsRallyInDanger())
        {
            return false;
        }
        _try.CopyFrom(Truth);
        _events.Clear();
        ChainRules.CardEvents(_lastHit.Card, _lastHit.Launch.Kind == HitKind.Serve, _lastHit.Launch.By, _events);
        for (int i = 0; i < _events.Count; i++)
        {
            if (_try.Step(_events[i]).Verdict != Verdict.None)
            {
                Flight flight = FlightOfLastHit();
                flight.At(flight.CardTime, out V3 where, out _, out _);
                end = new EndMessage { Passed = (byte)i, Fact = _events[i].Kind, Who = _events[i].Who, Where = where };
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// My wishes that are still open and what I took back or refused lately, one after the other, to send them once more with
    /// a beat. The friend ignores what he knows already.
    /// </summary>
    /// <param name="next">Start with 0 and hand it back.</param>
    public bool TryOpenAsk(ref int next, out AskMessage ask)
    {
        while (next < _askCount)
        {
            ref OpenAsk open = ref _asks[next++];
            if (open.By == _me)
            {
                ask = open.Ask;
                return true;
            }
            if (open.AgreeNumber != 0)
            {
                ask = new AskMessage { What = AskKind.Agree, Number = open.AgreeNumber, About = open.Ask.Number };
                return true;
            }
        }
        while (next < _askCount + _withdrawn.Length)
        {
            int kind = next++ - _askCount;
            if (_withdrawnLeft[kind] > 0)
            {
                _withdrawnLeft[kind]--;
                ask = _withdrawn[kind];
                return true;
            }
        }
        ask = default;
        return false;
    }

    // ---------- What a message does to the asks ----------

    private void SettleAsks(in ChainLink link, Call call)
    {
        if (link.Kind == LinkKind.Rule && link.Rule.AskBy != Side.None)
        {
            Settle(link.Rule.AskBy, link.Rule.AskNumber, link.Rule);
        }
        bool isHit = link.Kind == LinkKind.Hit;
        if (isHit || call.Verdict is not (Verdict.None or Verdict.NotNow or Verdict.Again))
        {
            _newsAt = Count;
            _hitAt = isHit ? Count : _hitAt;
            DropOld();
        }
    }

    private void Settle(Side by, byte number, in RuleMessage rule)
    {
        ChainAskNumbers numbers = Numbers(by);
        numbers.SetDone(number);
        if (rule.What is RuleKind.Clear or RuleKind.Fix)
        {
            // A pause is over, and with it every one that was asked for that reason before. Or a wrong call is answered, and
            // whoever pressed twice meant the second one.
            AskKind ended = rule.What == RuleKind.Clear ? AskKind.Pause : AskKind.Fix;
            byte subject = rule.What == RuleKind.Clear ? rule.Why : (byte)0;
            numbers.SetOverUntil(subject, number);
            for (int i = _askCount - 1; i >= 0; i--)
            {
                AskMessage ask = _asks[i].Ask;
                if (_asks[i].By == by && ask.What == ended && SubjectOf(ask) == subject && numbers.IsOver(subject, ask.Number))
                {
                    Close(i);
                }
            }
        }
        Close(Find(by, number));
    }

    /// <summary>
    /// A rule about a newer one of the same subject has ended it. It can come after that: by itself, or in a sheet that is
    /// older than the rule. A pause that is remembered then would have nobody left who ends it.
    /// </summary>
    private bool IsEnded(Side by, in AskMessage ask) =>
        ask.What is AskKind.Pause or AskKind.Fix && Numbers(by).IsOver(SubjectOf(ask), ask.Number);

    private static byte SubjectOf(in AskMessage ask) => ask.What == AskKind.Pause ? ask.Why : (byte)0;

    private bool IsTooOld(AskKind what, int seen) => what switch
    {
        AskKind.Fix => seen < _newsAt,
        AskKind.TakeBall => seen < _hitAt,
        _ => false,
    };

    private void DropOld()
    {
        for (int i = _askCount - 1; i >= 0; i--)
        {
            if (IsTooOld(_asks[i].Ask.What, _asks[i].Seen))
            {
                Close(i);
            }
        }
    }
}
