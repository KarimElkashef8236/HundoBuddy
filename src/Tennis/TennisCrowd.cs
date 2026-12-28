using System;

namespace HundoBuddy.Tennis;

/// <summary>The way to everybody who looks on.</summary>
internal interface ISeenLink
{
    /// <summary>Arrives for sure, and in order.</summary>
    /// <param name="isUrgent">A ball was struck. Send it now, and don't wait for more.</param>
    void Event(SeenKind kind, in Seven floats, bool isUrgent);

    /// <summary>May get lost.</summary>
    /// <param name="hasBat">My own bat, too. In a match with a friend it is on its way already, see TennisMatch.</param>
    void Stream(double head, bool hasBat, in Seven bat, bool hasOther, in Seven other, in Seven ball);
}

/// <summary>
/// Shows a friend what I play, whoever is at the other end: the computer, the ball machine or somebody else.
///
/// Against the computer nothing at all leaves this PC, and in a match with a friend the messages are for him alone. So
/// whoever looks on gets what I see: each ball once, with the numbers from which its whole way can be worked out, and sixty
/// times a second how far it is on that way. He flies the same ball, so it doesn't jump, and it bounces where mine does.
/// The bats and the score are those of my picture, too.
///
/// It takes and never gives: the match doesn't know that somebody looks on. No game objects.
/// </summary>
internal sealed class TennisCrowd
{
    // Seconds.
    private const double TellAgain = 2.0, PlayStream = 1.0 / 60.0, RestStream = 1.0 / 20.0, EarlyEnough = 0.002, SamePlace = 0.01;
    private const double Bounciness = 1.8; // A stroke changes the ball's speed by about so many times what it was struck with.

    private readonly ISeenLink _link;
    private object _of; // The match or the machine that was seen last.
    private byte _number, _n, _sequence;
    private SeenGame _game;
    private SeenScore _score;
    private SeenFeed _feed;
    private int _gamesTold;
    private readonly byte[] _points = new byte[2 * SeenGames.Most];
    private Launch _ball;
    private V3 _speedBefore;
    private double _ballTime, _nextAll, _nextStream;
    private bool _isOn;

    public TennisCrowd(ISeenLink link) => _link = link;

    /// <summary>Nobody looks on any more. The next one is told everything.</summary>
    public void Rest() => _isOn = false;

    /// <summary>Once for each picture, right after it was drawn, as long as somebody looks on.</summary>
    /// <param name="about">Who is at the other end, and the room around me. The rest of it is filled in here.</param>
    /// <param name="isNew">Somebody has just come who knows nothing yet, or has missed something.</param>
    public void Frame(TennisGame game, in FrameInput input, in Picture picture, SeenGame about, bool isNew)
    {
        Machine feeder = game.Feeder;
        object of = (object)feeder ?? game.Match;
        if (of == null)
        {
            return;
        }
        bool isAll = isNew || !_isOn || !(input.Now < _nextAll) || !ReferenceEquals(of, _of);
        if (!ReferenceEquals(of, _of))
        {
            _of = of;
            _number++;
            _gamesTold = 0;
        }
        _isOn = true;
        _nextAll = isAll ? input.Now + TellAgain : _nextAll;

        // The match with a friend sends my bat to everybody, and so it has the round of that match.
        bool isSent = game.Match != null && game.Kind is GameKind.WarmUp or GameKind.Points;
        about.Number = _number;
        about.Kind = feeder != null ? GameKind.Machine : game.Kind;
        about.Level = game.Level;
        about.Program = game.Program;
        about.Side = game.Me;
        about.BatRound = (byte)((isSent ? game.Match.Round : _number) & 3);
        TellGame(in about, isAll);
        TellScore(game, isAll);
        TellFeed(feeder, isAll);
        BallMessage ball = See(game, feeder, in input, in picture, isAll, out bool isStruck);
        _speedBefore = picture.BallSpeed;
        Send(game, in input, in picture, in ball, isSent, isStruck);
    }

    private void TellGame(in SeenGame game, bool isAll)
    {
        if (isAll || !game.Equals(_game))
        {
            _game = game;
            _link.Event(SeenKind.Game, Codec.Pack(game), false);
        }
    }

    private void TellScore(TennisGame game, bool isAll)
    {
        IReferee truth = game.Match?.Truth;
        if (truth == null)
        {
            return; // The ball machine counts by itself, see TellFeed.
        }
        var score = new SeenScore
        {
            Rules = truth.Rules, Phase = truth.Phase, Score = truth.Score, AreEndsChanged = truth.AreEndsChanged, IsSecondServe = truth.IsSecondServe,
            Strokes = truth.Strokes, LastHitter = truth.LastHitter, LastCall = truth.LastCall,
            Kmh = (int)Math.Round(game.StrokeSpeed * 3.6), Turns = (int)Math.Round(game.StrokeTurns),
        };
        // The games come first: with a score that begins a new one, the board says how the last one ended.
        int count = truth.Games?.Count ?? 0;
        if (isAll || count != _gamesTold)
        {
            _gamesTold = count;
            _link.Event(SeenKind.Games, Codec.Pack(GamesOf(truth)), false);
        }
        if (isAll || !score.Equals(_score))
        {
            _score = score;
            _link.Event(SeenKind.Score, Codec.Pack(score), false);
        }
    }

    private SeenGames GamesOf(IReferee truth)
    {
        var games = new SeenGames { Points = _points };
        for (int i = 0; truth.Games != null && i < truth.Games.Count && i < SeenGames.Most; i++)
        {
            string[] points = truth.Games[i].Split(':');
            byte.TryParse(points[0], out _points[2 * i]);
            byte.TryParse(points[points.Length - 1], out _points[2 * i + 1]);
            games.Count = i + 1;
        }
        return games;
    }

    private void TellFeed(Machine machine, bool isAll)
    {
        if (machine == null)
        {
            return;
        }
        var feed = new SeenFeed
        {
            Fed = machine.Fed, Landed = machine.Landed, IsOver = machine.IsOver, HasNext = machine.HasNext, IsEndless = machine.IsEndless,
            Next = machine.NextBall.V, NextAt = Codec.StampOf(machine.NextAt), HasThrown = machine.Fed > 0,
            ThrownAt = machine.Fed > 0 ? Codec.StampOf(machine.ThrownAt) : 0,
        };
        // The next ball may be put off with every picture, so that alone isn't news.
        if (isAll || !feed.Equals(_feed))
        {
            _feed = feed;
            _link.Event(SeenKind.Feed, Codec.Pack(feed), false);
        }
    }

    /// <summary>The ball in this picture. A new one is told at once: whoever looks on needs it before the packets that speak of it.</summary>
    private BallMessage See(TennisGame game, Machine feeder, in FrameInput input, in Picture picture, bool isAll, out bool isStruck)
    {
        isStruck = false;
        Flight flight = null;
        double time = 0.0, impact = 0.0;
        bool isOthers = false;
        BallState state = !picture.HasBall ? BallState.None
            : feeder == null ? game.Match.SeeBall(out flight, out time, out impact, out isOthers)
            : feeder.TryFlight(out flight, out time) ? BallState.Flying : BallState.Held;
        var ball = new BallMessage { State = state, IsOthers = isOthers, Place = picture.Ball, Speed = picture.BallSpeed };
        if (state == BallState.Flying)
        {
            Launch start = flight.Start;
            isStruck = _n == 0 || !IsSame(in start, in _ball) || time < _ballTime - SamePlace;
            if (isStruck)
            {
                _n = (byte)(_n % 255 + 1);
                _ball = start;
            }
            _ballTime = time;
            if (isStruck || isAll)
            {
                bool isMine = start.By == game.Me;
                BatPose bat = isMine ? picture.MyBat : picture.FriendBat;
                double hard = impact > 0.0 ? impact : feeder != null && !isMine ? start.V.Len : (start.V - _speedBefore).Len / Bounciness;
                _link.Event(SeenKind.Ball, Codec.Pack(new SeenBall
                {
                    N = _n, Launch = start, Impact = hard, IsBlack = V3.Dot(bat.Way.Turn(new V3(1, 0, 0)), start.V) < 0.0,
                }), isStruck);
            }
            ball.N = _n;
            ball.Time = time;
            return ball;
        }
        if (feeder != null)
        {
            ball.IsOthers = picture.IsBallHeld; // In its mouth. One that lies on my bat isn't held.
        }
        else if (state != BallState.None)
        {
            ball.HasPalm = isOthers ? picture.HasFriendPalm : input.Hand.IsTracked;
            ball.Palm = isOthers ? picture.FriendPalm : input.Hand.Palm;
        }
        return ball;
    }

    private static bool IsSame(in Launch a, in Launch b) =>
        a.By == b.By && (a.P - b.P).Len == 0.0 && (a.V - b.V).Len == 0.0 && (a.W - b.W).Len == 0.0;

    private void Send(TennisGame game, in FrameInput input, in Picture picture, in BallMessage ball, bool isSent, bool isHurry)
    {
        double period = ball.State is BallState.None or BallState.Held && !TennisPages.IsRally(game.Phase) && game.Feeder == null ? RestStream : PlayStream;
        _nextStream = Math.Min(_nextStream, input.Shown + period);
        if (!isHurry && input.Shown < _nextStream - EarlyEnough)
        {
            return;
        }
        _nextStream = Math.Max(_nextStream + period, input.Shown);
        var head = new StreamHead { Stamp = Codec.StampOf(input.Shown) };
        Seven mine = default, others = default;
        if (!isSent)
        {
            mine = Codec.Pack(new BatMessage
            {
                Pose = picture.MyBat, IsTracked = input.Bat.IsValid, IsReady = input.IsReady, IsLeft = input.IsLeft, IsPen = input.IsPen, Bat = game.Bat,
                Sequence = _sequence++,
            }, _number);
        }
        if (picture.HasFriendBat)
        {
            others = Codec.Pack(new BatMessage
            {
                Pose = picture.FriendBat, IsTracked = picture.IsFriendFresh, IsLeft = picture.IsFriendLeft, IsPen = picture.IsFriendPen,
                Bat = picture.FriendBatKind, Sequence = _sequence,
            }, _number);
        }
        _link.Stream(head.Pack(), !isSent, mine, picture.HasFriendBat, others, Codec.Pack(ball, (byte)(_number & 3)));
    }
}
