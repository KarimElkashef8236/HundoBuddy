using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// A match on one PC. It takes what the player's hands do and what the friend's PC says, and gives back a picture, news and
/// messages. It knows no game object, no network and no clock, so two of them can play each other in a test, and a robot can
/// play one.
///
/// Three rules keep the two PCs together. What changed the match is a message of the chain, and only the PC with the word
/// can add one. A ball that was struck is worked out whole on both PCs from the numbers that were sent, so nobody sends
/// where it is. And whoever has to strike the ball judges it: my own bat and the ball that comes to me are never late and
/// never bent, all that hides the delay is done to the ball that flies away.
///
/// This file: one frame, in its order. The rest is in the files named after it.
/// </summary>
internal sealed partial class TennisMatch : IMatchState
{
    /// <summary>Seconds. After a longer frame nobody knows which way the bat took.</summary>
    private const double LongFrame = 0.1;

    private readonly ITennisLink _link;
    private readonly HelpLevel _help;
    private readonly Rubbers _bat;
    private readonly Side _friend;
    private readonly TennisChain _chain;
    private readonly BatTrack _track = new();
    private readonly Swing _swing = new();
    private readonly FriendTime _friendTime = new();

    private FrameInput _input;
    private double _shown = double.NaN, _shownBefore, _lead;
    private double _longFrameAt = double.NegativeInfinity;
    private BatPose _myBat;
    private bool _isReady;

    /// <param name="round">Tells the matches of an evening apart. Both PCs have to have the same.</param>
    /// <param name="help">For my own strokes, as my bat.</param>
    public TennisMatch(uint matchId, byte round, Side me, in MatchRules rules, HelpLevel help, Rubbers bat, ITennisLink link)
    {
        MatchId = matchId;
        Round = round;
        Me = me;
        _friend = Sides.Other(me);
        _help = help;
        _bat = bat;
        _link = link;
        var truth = new Referee(rules);
        _chain = new TennisChain(truth, me);
        _preview = truth.Clone();
        _look = truth.Clone();
        _serve = new Serve(truth.Rules.Serve, me, help);
        _phase = truth.Phase;
    }

    public uint MatchId { get; }
    public byte Round { get; }

    /// <summary>Messages of the chain, for the records.</summary>
    public int Count => _chain.Count;
    public Side Me { get; }

    /// <summary>
    /// The friend's version knows two rubbers and the pen grip. As long as nobody says so he is only told of a bat that 0.7.0
    /// can draw: that one drops the whole message otherwise, and then nobody could serve. It plays as it is.
    /// </summary>
    public bool IsFriendNew { get; set; }

    /// <summary>For my own strokes.</summary>
    public HelpLevel Help => _help;

    /// <summary>What both PCs agree on. For the board, the records and the panel.</summary>
    public IReferee Truth => _chain.Truth;
    public Picture Picture => _picture;

    /// <summary>The friend's ball that I have to play, or null.</summary>
    public Flight Incoming => IsMyTurn && !IsLastHitMine ? _in : null;
    public double IncomingZero => _inZero;

    private bool IsFree => Truth.Rules.Mode == PlayMode.Free;

    /// <summary>I may change the match. Never while it isn't known yet what the friend has of it.</summary>
    private bool HasWord => !_waitsForSheet && _chain.HasWord;

    /// <summary>Once for each picture, just before it is drawn.</summary>
    public void Frame(in FrameInput input)
    {
        bool isLong = !(input.Shown - _shown <= LongFrame);
        _longFrameAt = isLong ? input.Shown : _longFrameAt;
        if (input.IsLeft != _input.IsLeft)
        {
            _serve.OtherHand();
        }
        _input = input;
        _shownBefore = isLong ? input.Shown : _shown; // After a long one there is nothing that it has to go on from.
        _shown = input.Shown;
        _lead = input.Shown - input.Now;
        SetClock(input.Now);

        MoveBat(input.IsNewPath || isLong);
        _isReady = input.IsReady && _track.MayStrike && !_waitsForSheet && !_chain.IsFixOpen;
        MeasureTrip();
        StartBall();
        HoldBall();
        WatchBall();
        if (!StrikeBall())
        {
            CatchBall();
            JudgeBall();
        }
        DoBusiness();
        KeepInTouch();
        SendStream();
        Draw();
    }

    private void MoveBat(bool isNewPath)
    {
        if (isNewPath)
        {
            _track.Restart();
            _swing.Restart();
        }
        _track.Take(_shown, _input.Bat, out _myBat, out bool hasJumped);
        if (hasJumped)
        {
            _swing.Restart();
        }
        if (isNewPath || hasJumped)
        {
            _serve.Bat.Restart();
        }
        _swing.Push(_shown, ref _myBat, _track.IsUnsure);
        _serve.Bat.See(_shown, _myBat, !_track.IsUnsure && !_track.IsSliding, !_track.MayStrike);
    }

    // ---------- News ----------

    private readonly News[] _news = new News[64];
    private int _firstNews, _newsCount;

    /// <summary>What there is to hear, feel and show since it was asked last, the oldest first.</summary>
    public bool TryNews(out News news)
    {
        if (_newsCount == 0)
        {
            news = default;
            return false;
        }
        news = _news[_firstNews];
        _firstNews = (_firstNews + 1) % _news.Length;
        _newsCount--;
        return true;
    }

    private void Tell(in News news)
    {
        if (_newsCount == _news.Length)
        {
            _firstNews = (_firstNews + 1) % _news.Length; // Nobody listens. The oldest one is worth the least.
            _newsCount--;
        }
        _news[(_firstNews + _newsCount++) % _news.Length] = news;
    }

    private void Tell(NewsKind kind, Side who) => Tell(new News { Kind = kind, At = _now + _lead, Call = new Call { For = who } });
}
