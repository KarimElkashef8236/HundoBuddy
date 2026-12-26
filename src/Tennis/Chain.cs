using System.Collections.Generic;

namespace HundoBuddy.Tennis;

internal enum LinkKind : byte { Hit, End, Rule }

/// <summary>One message that changes the match. Only the one of its kind is filled in.</summary>
internal struct ChainLink
{
    public LinkKind Kind;
    public HitMessage Hit;
    public EndMessage End;
    public RuleMessage Rule;
}

/// <summary>Early: kept until the one before it is there. Trouble: the two PCs don't have the same match any more.</summary>
internal enum Arrival : byte { Applied, Known, Early, Trouble }

/// <summary>
/// Everything that ever changed the match, one after the other and with a number each. The referee called Truth has been
/// told all of it, and nothing else.
///
/// At any moment exactly one PC has the word, and only that one may add the next message. So both PCs have the same
/// messages in the same order, whatever is lost, doubled, late or pressed at the same moment, and with them the same
/// score. Anything else that somebody wants is an ask (see ChainAsks). What can't be healed by waiting is healed by a
/// sheet with the whole match (see ChainSheet).
/// </summary>
internal sealed partial class TennisChain
{
    private const double LongestGap = 1.0;
    private const int MostHeld = 8, MostReports = 20;

    private readonly Side _me;
    private readonly IReferee _try;         // To look what a message would do.
    private readonly List<RefereeEvent> _events = new(16);
    private readonly ChainLink[] _held = new ChainLink[MostHeld];
    private readonly int[] _heldCount = new int[MostHeld]; // 0: free.
    private ChainLink _mine;
    private int _mineCount;                 // Which one that is.
    private Side _lastBy;                   // Who sent the last one. None when it came with a sheet.
    private int _ahead;                     // The highest one that is known to exist.
    private double _aheadSince;
    private bool _isTroubled;
    private int _reports;
    private HitMessage _lastHit;
    private Flight _spare;

    public TennisChain(IReferee truth, Side me)
    {
        Truth = truth;
        _me = me;
        _try = truth.Clone();
    }

    public IReferee Truth { get; }

    /// <summary>All messages so far. Their number in a message is Codec.NumberOf(Count).</summary>
    public int Count { get; private set; }

    /// <summary>I may add the next message. Not while the two matches differ: then the sheets come first.</summary>
    public bool HasWord => Truth.Word == _me && !_isTroubled;

    public HitMessage LastHit => _lastHit;

    /// <summary>The flight of LastHit, to be set by whoever works it out. Without it, or with another one, it is worked out here when it is needed.</summary>
    public Flight LastFlight { get; set; }

    /// <summary>What went wrong last, for the log. Null when nothing ever did.</summary>
    public string Problem { get; private set; }

    /// <summary>
    /// My own change. Fills in number, checksum and call, and rounds everything as the friend will read it, so this is
    /// what has to be sent. False, and nothing is changed, when it can't be: without the word, or when it makes no sense now.
    /// </summary>
    public bool Commit(ref ChainLink link)
    {
        if (!HasWord)
        {
            return Refuse(link, "without the word");
        }
        if (link.Kind == LinkKind.Hit && link.Hit.Launch.By != _me)
        {
            return Refuse(link, "of somebody else");
        }
        ChainLink sent = link;
        if (!Round(ref sent, Codec.NumberOf(Count + 1)))
        {
            return Refuse(link, "with values that can't be sent");
        }
        _try.CopyFrom(Truth);
        if (!Tell(sent, _try, out Call call))
        {
            return Refuse(link, "at the wrong moment");
        }
        Truth.CopyFrom(_try);
        // The world's time is only for the end of a match.
        if (sent.Kind == LinkKind.End)
        {
            sent.End.Call = call;
            sent.End.Checksum = ChecksumNow();
            sent.End.WorldSeconds = Truth.Score.IsOver ? sent.End.WorldSeconds : 0;
        }
        else if (sent.Kind == LinkKind.Rule)
        {
            sent.Rule.Checksum = ChecksumNow();
            sent.Rule.WorldSeconds = Truth.Score.IsOver || sent.Rule.What == RuleKind.Stop ? sent.Rule.WorldSeconds : 0;
        }
        Added(sent, _me, call);
        _mine = link = sent;
        _mineCount = Count;
        return true;
    }

    /// <summary>
    /// From the friend, in whatever order and however often it comes. One that leads to another result here than with him
    /// isn't applied: then his match is the longer one, and his sheet counts.
    /// </summary>
    /// <param name="now">Any clock in seconds, always the same one.</param>
    public Arrival Take(in ChainLink link, double now)
    {
        int away = AwayFrom(NumberIn(link));
        if (away <= 0)
        {
            if (away == 0 && Count > 0 && _lastBy == _me)
            {
                return Trouble($"Both have sent a message {Count}.");
            }
            return Arrival.Known;
        }
        if (away > 1)
        {
            Hold(link, Count + away);
            SeenUpTo(Count + away, now);
            return Arrival.Early;
        }
        if (Truth.Word == _me)
        {
            return Trouble($"Message {Count + 1} came from the friend, but it was my turn.");
        }
        _try.CopyFrom(Truth);
        if (!Tell(link, _try, out Call call))
        {
            return Trouble($"Message {Count + 1} makes no sense here.");
        }
        if (!IsSame(link, call, _try.Checksum() & Codec.ChecksumMask))
        {
            return Trouble($"Message {Count + 1} has another result here.");
        }
        Truth.CopyFrom(_try);
        Added(link, Friend, call);
        _aheadSince = now;
        _owesSheet = false; // He couldn't have sent it without all of mine.
        return Arrival.Applied;
    }

    /// <summary>One that came too early and fits now. It still has to be taken.</summary>
    public bool TryNextHeld(out ChainLink link)
    {
        for (int i = 0; i < MostHeld; i++)
        {
            if (_heldCount[i] == Count + 1)
            {
                link = _held[i];
                _heldCount[i] = 0;
                return true;
            }
        }
        link = default;
        return false;
    }

    /// <summary>My last message, for the copies in the stream, until a newer one is applied.</summary>
    public bool TryCopy(out ChainLink link)
    {
        bool isNewest = Count > 0 && _mineCount == Count;
        link = isNewest ? _mine : default;
        return isNewest;
    }

    private uint ChecksumNow() => Truth.Checksum() & Codec.ChecksumMask;

    private static byte NumberIn(in ChainLink link) => link.Kind switch
    {
        LinkKind.Hit => link.Hit.N,
        LinkKind.End => link.End.N,
        _ => link.Rule.N,
    };

    /// <summary>How many messages after the last one this number is. Below 0 for the old ones.</summary>
    private int AwayFrom(byte n)
    {
        int away = ((n - Count) % 255 + 255) % 255;
        return away > 127 ? away - 255 : away;
    }

    /// <summary>Numbers it, and packs and unpacks it, so that both PCs go on with the same numbers.</summary>
    private bool Round(ref ChainLink link, byte n)
    {
        switch (link.Kind)
        {
            case LinkKind.Hit:
                link.Hit.N = n;
                return Codec.TryRead(n, Codec.Pack(link.Hit, 0), 0, _me, out link.Hit);
            case LinkKind.End:
                link.End.N = n;
                link.End.Call = default;
                return Codec.TryRead(Codec.Pack(link.End, 0), 0, out link.End);
            default:
                link.Rule.N = n;
                return Codec.TryRead(Codec.Pack(link.Rule, 0), 0, out link.Rule);
        }
    }

    /// <summary>Tells a referee what the message says. False when it doesn't fit into this moment of the match.</summary>
    private bool Tell(in ChainLink link, IReferee referee, out Call call)
    {
        Phase before = referee.Phase;
        Side word = referee.Word;
        call = default;
        if (link.Kind == LinkKind.Hit && link.Hit.Launch.By != word)
        {
            return false;
        }
        bool looksAtFlight = link.Kind == LinkKind.Hit && referee.Rules.Mode == PlayMode.Free && ChainRules.IsRally(before);
        ChainRules.Expand(link, referee, _lastHit, looksAtFlight ? FlightOfLastHit() : null, _events);
        int calls = 0;
        for (int i = 0; i < _events.Count; i++)
        {
            Call said = referee.Step(_events[i]);
            if (said.Verdict != Verdict.None)
            {
                call = calls++ == 0 ? said : call;
            }
        }
        switch (link.Kind)
        {
            case LinkKind.Hit: // The ball flies on, struck by him.
                return calls == 0 && referee.Phase is Phase.Served or Phase.Fly && referee.LastHitter == word;
            case LinkKind.End:
                return calls == 1 && !ChainRules.IsRally(referee.Phase) && ChainRules.IsRally(before) != link.End.IsTossed;
            default:
                return link.Rule.What switch
                {
                    RuleKind.Next => before == Phase.Called,
                    RuleKind.Again => before == Phase.Hold && calls == 1 && referee.Phase == Phase.Hold,
                    _ => calls <= 1,
                };
        }
    }

    private static bool IsSame(in ChainLink link, Call call, uint checksum) => link.Kind switch
    {
        LinkKind.Hit => true, // It has no room for a checksum. The next one tells.
        LinkKind.End => link.End.Checksum == checksum && link.End.Call.Verdict == call.Verdict && link.End.Call.For == call.For && link.End.Call.Why == call.Why,
        _ => link.Rule.Checksum == checksum,
    };

    private void Added(in ChainLink link, Side by, Call call)
    {
        Count++;
        _lastBy = by;
        if (link.Kind == LinkKind.Hit)
        {
            _lastHit = link.Hit;
        }
        SettleAsks(link, call);
    }

    private Flight FlightOfLastHit()
    {
        if (LastFlight != null && IsSameStart(LastFlight.Start, _lastHit.Launch))
        {
            return LastFlight;
        }
        _spare ??= new Flight();
        if (!IsSameStart(_spare.Start, _lastHit.Launch))
        {
            _spare.Compute(_lastHit.Launch);
        }
        return _spare;
    }

    private static bool IsSameStart(in Launch a, in Launch b) => a.By == b.By && a.Kind == b.Kind && IsSame(a.P, b.P) && IsSame(a.V, b.V) && IsSame(a.W, b.W);

    private static bool IsSame(V3 a, V3 b) => a.x == b.x && a.y == b.y && a.z == b.z;

    // ---------- Gaps and trouble ----------

    private void Hold(in ChainLink link, int count)
    {
        int free = -1;
        for (int i = 0; i < MostHeld; i++)
        {
            if (_heldCount[i] == count)
            {
                return;
            }
            free = _heldCount[i] <= Count ? i : free;
        }
        if (free >= 0)
        {
            _held[free] = link;
            _heldCount[free] = count;
        }
    }

    private void SeenUpTo(int count, double now)
    {
        if (_ahead <= Count)
        {
            _aheadSince = now;
        }
        _ahead = count > _ahead ? count : _ahead;
    }

    private Arrival Trouble(string problem)
    {
        _isTroubled = true;
        Report(problem);
        return Arrival.Trouble;
    }

    private bool Refuse(in ChainLink link, string why)
    {
        string what = link.Kind == LinkKind.Rule ? link.Rule.What.ToString() : link.Kind.ToString();
        Report($"Wanted to send {what} {why}, in {Truth.Phase} after message {Count}.");
        return false;
    }

    /// <summary>None of this should ever happen, so it goes to the log.</summary>
    private void Report(string problem)
    {
        Problem = problem;
        if (_reports++ < MostReports && Plugin.Log != null)
        {
            Plugin.LogOnce("tennis-chain-" + problem, "Table tennis: " + problem);
        }
    }
}
