using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// The balls and cues of a friend, for somebody in the ship who has no cue himself. He sees what the friend's PC shows: a
/// strike comes over and is computed here once more, as in a match, and everything else comes as a whole match whenever
/// the balls lie still. So it doesn't matter whether the friend practises, plays the computer or plays somebody else.
///
/// All of it is asked for. Every few seconds, and when something has come, I say that I look on and what I have, and the
/// friend's PC sends it again until I have it. When I say nothing any more it sends nothing. Nothing that is done here can
/// change his match.
///
/// Pure. The evening (PoolEvening.Crowd.cs) says when somebody looks on.
/// </summary>
internal sealed class PoolOnlooker : IPoolLine
{
    // Seconds until I say again that I look on: usually, and while I have nothing yet.
    private static double _sayEvery = 3, _askEvery = 1;
    private static double _saysFor = 3.5; // The referee's words, as on the players' board.

    // The first letter of a sheet for me. The second one says whose balls he practises with.
    private const int IsB = 1, HasComputer = 2, HasStruckB = 4, First = 'a', Letters = 8;

    private static readonly byte[] Nothing = { };

    private readonly PoolTalk _talk;
    private readonly PoolKit _kit;
    private readonly FriendCue _cue = new(), _otherCue = new();
    private readonly Queue<PoolNews> _news = new();
    private readonly List<byte> _said = new(8);
    private double _nextWord, _saidUntil = double.NegativeInfinity;
    private int _saidVersion;
    private Side _end, _striker;

    public PoolOnlooker(PoolTalk talk, PoolKit kit)
    {
        _talk = talk;
        _kit = kit;
    }

    public bool IsLooking { get; private set; }

    /// <summary>Whose balls I see.</summary>
    public ushort Player { get; private set; }

    /// <summary>What he plays. Null until something of it has come.</summary>
    public PoolMatch Match { get; private set; }

    /// <summary>The other side is the computer's.</summary>
    public bool IsAgainstComputer { get; private set; }

    /// <summary>The game that he played last. The lines on his cloth and the rack are of that one while he practises.</summary>
    public PoolGame LastGame { get; private set; }

    /// <summary>His cue and hands, and the other cue at his table. Null: it isn't he whom I look at.</summary>
    public FriendCue CueOf(ushort player) => IsLooking && player == Player ? _cue : null;

    public FriendCue OtherCueOf(ushort player) => IsLooking && player == Player ? _otherCue : null;

    // ---------- On the PC of whoever plays ----------

    /// <summary>How his match stands, for <see cref="IPoolCrowd.Lies"/>.</summary>
    public static string Write(PoolMatch match, bool isAgainstComputer, PoolGame lastGame)
    {
        int first = (match.Me == Side.B ? IsB : 0) | (isAgainstComputer ? HasComputer : 0) | (match.Striker == Side.B ? HasStruckB : 0);
        return $"{(char)(First + first)}{(char)(First + (int)lastGame)}{PoolSheet.Whole(match)}";
    }

    // ---------- On mine ----------

    /// <summary>Every frame while I can see him play.</summary>
    /// <param name="end">The cue that he has.</param>
    public void Look(ushort player, Side end, double now)
    {
        if (!IsLooking || player != Player || end != _end)
        {
            Away();
            IsLooking = true;
            Player = player;
            _end = end;
            _nextWord = now;
        }
        int version = Match == null ? -1 : Match.Version;
        bool isNews = version != _saidVersion && Match?.Moment is PoolMoment.Rest or PoolMoment.Settle;
        if (now >= _nextWord || isNews)
        {
            _nextWord = now + (Match == null ? _askEvery : _sayEvery);
            _saidVersion = version;
            _talk.SayLooksOn(end, Match?.Number ?? 0, Match?.Kept ?? 0);
        }
    }

    /// <summary>I have taken a cue or gone away, or he has. Safe at any time.</summary>
    public void Away()
    {
        IsLooking = false;
        Drop();
        _cue.Clear();
        _otherCue.Clear();
    }

    private void Drop()
    {
        Match = null;
        IsAgainstComputer = false;
        _news.Clear();
        _said.Clear();
        _saidUntil = double.NegativeInfinity;
    }

    /// <summary>The event PoolSeen: a strike, or how often the tip has met the ball again.</summary>
    public void Hear(ushort sender, byte data, in Seven floats, double shown)
    {
        if (!IsLooking || sender != Player || Match == null)
        {
            return;
        }
        if (data == 0 && PoolCodec.TryRead(floats, out StrikeMessage strike, PeerEvents.PoolSeen))
        {
            Match.Hear(strike, _cue.SeenAt(strike.At, shown));
        }
        else if (PoolCodec.TryRead(data, floats, out TouchMessage touches, PeerEvents.PoolSeen))
        {
            Match.Hear(touches);
        }
    }

    public void HearSheet(ushort sender, string text)
    {
        bool isLong = text is { Length: > 2 };
        int first = isLong ? text[0] - First : -1, last = isLong ? text[1] - First : -1;
        if (!IsLooking || sender != Player || first is < 0 or >= Letters || last is < 0 or >= (int)PoolGame.Practice)
        {
            return;
        }
        string whole = text.Substring(2);
        if (!PoolSheet.TryHead(whole, out byte number, out PoolRules rules))
        {
            return;
        }
        Side me = (first & IsB) != 0 ? Side.A : Side.B; // He is always the other one.
        if (Match == null || Match.Number != number || Match.Me != me || !Match.Rules.Equals(rules))
        {
            Drop();
            var match = new PoolMatch(number, me, PoolMatch.Nobody, rules, Side.A, 0, this, _kit);
            match.JoinLate();
            Match = match;
        }
        _striker = (first & HasStruckB) != 0 ? Side.B : Side.A;
        IsAgainstComputer = (first & HasComputer) != 0;
        LastGame = (PoolGame)last;
        Match.HearSheet(whole);
        if (Match.IsEmpty)
        {
            Drop(); // It made no sense.
        }
    }

    /// <summary>One picture.</summary>
    public void Play(double shown)
    {
        Match.Step(shown);
        while (Match.TryNews(out PoolNews news))
        {
            if (news.Kind == PoolNewsKind.Struck)
            {
                _saidUntil = double.NegativeInfinity;
            }
            else if (news.Kind == PoolNewsKind.Called)
            {
                _said.Clear();
                _said.AddRange(Match.Judge.Say);
                _saidUntil = shown + _saysFor;
            }
            if (_news.Count < 64)
            {
                _news.Enqueue(news);
            }
        }
    }

    /// <summary>For the sounds, as <see cref="PoolMatch.TryNews"/>.</summary>
    public bool TryNews(out PoolNews news)
    {
        bool any = _news.Count > 0;
        news = any ? _news.Dequeue() : default;
        return any;
    }

    /// <summary>What the players read, and below it what I can do.</summary>
    /// <param name="his">The name of whom I look at.</param>
    /// <param name="other">Of whoever plays against him.</param>
    public PoolWords.Lines Board(double shown, string his, string other, string hint)
    {
        if (Match.Rules.Game == PoolGame.Practice)
        {
            return new PoolWords.Lines { Main = PoolWords.Short(his) + " practises", Small = hint };
        }
        bool isSaid = shown < _saidUntil, isB = Match.Me == Side.A;
        PoolWords.Lines lines = PoolWords.Say(Match.Now, isSaid ? _said : Nothing, _striker, Match.Rules, isB ? other : his, isB ? his : other);
        lines.Small = isSaid ? lines.Small : hint;
        return lines;
    }

    // ---------- What a match says to the friend ----------

    // Mine has nothing to say to him. Only when it notices that something is missing it asks, and then I say what I have.
    void IPoolLine.Act(in ActMessage message) => _nextWord = 0;

    void IPoolLine.Strike(in StrikeMessage message)
    {
    }

    void IPoolLine.Touches(in TouchMessage message)
    {
    }

    void IPoolLine.Beat(in PoolBeat message)
    {
    }

    void IPoolLine.Sheet(string text)
    {
    }
}
