using System;
using System.Collections.Generic;

namespace HundoBuddy.Tennis;

/// <summary>All that the ball machine shows of itself.</summary>
internal interface IMachineFace
{
    Side Me { get; }
    V3 Mouth { get; }
    Launch NextBall { get; }
    double NextAt { get; }
    double ThrownAt { get; }
    bool HasNext { get; }
    bool IsEndless { get; }
    int Fed { get; }
}

/// <summary>What one sees of a game that somebody else plays, in one picture.</summary>
internal struct SeenPicture
{
    /// <summary>As he sees it himself: "my" bat is his, and "the friend" is whoever is at the other end.</summary>
    public Picture Picture;

    /// <summary>His bat has come at all. And something has come in the last half second.</summary>
    public bool HasBat, IsFresh;
    public Rubbers Bat;
    public bool IsLeft, IsPen;

    /// <summary>His free hand below the ball.</summary>
    public bool HasPalm;
    public V3 Palm;
}

/// <summary>
/// A game of table tennis on the PC of somebody who only looks on. See TennisCrowd for what comes in.
///
/// Everything is drawn for one moment, a little in the past: then the packets around that moment are there, and the ball
/// never has to be guessed. A ball that flies is worked out here from the numbers of its stroke, exactly as the player's PC
/// does it, and the packets only say how far on its way it is. They also bring the place where he sees it. The two hardly
/// ever differ, and when they do, his counts: so a ball whose numbers aren't there yet, because I came in the middle of the
/// rally, is seen as well.
/// No game objects.
/// </summary>
internal sealed class TennisOnlooker : IMachineFace
{
    // Seconds.
    private const double Remembers = 0.25, NewClock = 1.0, LongGap = 0.12, TooOld = 0.15, GuessesFor = 0.3, LongPast = 0.05;
    private const double GoneAfter = 3.0, WaitingAfter = 3.0;
    private const double Quiet = 0.15;   // Metres a second. A softer bounce isn't heard.
    private const double Leap = 0.5;     // Metres. Two balls in hands that are further apart than this aren't the same one.
    private const double Falls = 9.81;
    private const int Knots = 24, Balls = 4, MostNews = 64;

    // How far in the past the picture is, on top of the way through the line. Not a constant, so it can be tried out.
    private static double _behind = 0.045;

    private struct Knot
    {
        public uint Stamp;
        public BallMessage Ball;
    }

    private readonly FriendTime _clock = new(), _hisTime = new(), _otherTime = new();
    private readonly Knot[] _knots = new Knot[Knots]; // The oldest first.
    private readonly Flight[] _flights = new Flight[Balls];
    private readonly SeenBall[] _balls = new SeenBall[Balls];
    private readonly Queue<News> _news = new();
    private readonly Queue<Side> _by = new();
    private int _count, _nextBall;
    private SeenGame _game;
    private SeenFeed _feed;
    private bool _hasGame, _hasScore;
    private BatMessage _his, _other;
    private double _hisAt = double.NegativeInfinity, _otherAt = double.NegativeInfinity;
    private double _shown;

    private byte _voice;                 // The ball whose bounces are told, or 0.
    private int _nextTouch;

    /// <summary>What is played there. Kind None as long as nothing has come.</summary>
    public SeenGame Game => _hasGame ? _game : default;

    public SeenReferee Referee { get; } = new();
    public SeenFeed Feed => _feed;

    /// <summary>The hub's time when something came last.</summary>
    public double HeardAt { get; private set; } = double.NegativeInfinity;

    /// <summary>There is everything that is needed to draw it.</summary>
    public bool IsThere => _hasGame && _clock.HasOffset;

    /// <summary>Something that only comes once is missing here, so it has to be asked for.</summary>
    public bool IsLacking => !_hasGame || (Game.Kind != GameKind.Machine && !_hasScore);

    /// <summary>The player's own time of the picture that was given last, as a stamp of his. For tests: only there can the two be compared.</summary>
    internal uint SeenStamp { get; private set; }

    /// <summary>For the computer's mood: who won the last point, and the shown moment of the call.</summary>
    public Side LastPointTo { get; private set; }
    public double LastPointAt { get; private set; } = double.NegativeInfinity;

    public Rubbers BatOf(Side side) => side == _game.Side ? _his.Bat : _other.Bat;

    // ---------- The ball machine ----------

    public Side Me => _game.Side;
    public V3 Mouth => Machine.MouthFor(_game.Side);
    public Launch NextBall => new() { P = Mouth, V = _feed.Next };
    public double NextAt => _clock.Mine(_feed.NextAt, _shown) + _behind;
    public double ThrownAt => _feed.HasThrown ? _clock.Mine(_feed.ThrownAt, _shown) + _behind : double.NegativeInfinity;
    public bool HasNext => _feed.HasNext;
    public bool IsEndless => _feed.IsEndless;
    public int Fed => _feed.Fed;

    // ---------- Hearing ----------

    /// <summary>What comes for sure and in order.</summary>
    public void OnEvent(SeenKind kind, in Seven floats, double now)
    {
        switch (kind)
        {
            case SeenKind.Game when Codec.TryRead(floats, out SeenGame game):
                HeardAt = now;
                if (!_hasGame || game.Number != _game.Number || game.Kind != _game.Kind)
                {
                    BeginAnew();
                }
                _hasGame = true;
                _game = game;
                break;
            case SeenKind.Ball when Codec.TryRead(floats, out SeenBall ball):
                HeardAt = now;
                Learn(in ball);
                break;
            case SeenKind.Games when Codec.TryRead(floats, out SeenGames games):
                HeardAt = now;
                Referee.Take(in games);
                break;
            case SeenKind.Score when Codec.TryRead(floats, out SeenScore score):
                HeardAt = now;
                Take(in score);
                break;
            case SeenKind.Feed when Codec.TryRead(floats, out SeenFeed feed):
                HeardAt = now;
                _feed = feed;
                break;
        }
    }

    private void BeginAnew()
    {
        Referee.Clear();
        _hasScore = false;
        _feed = default;
        LastPointAt = double.NegativeInfinity;
    }

    private void Learn(in SeenBall ball)
    {
        if (FlightOf(ball.N) is Flight known && known.Start.By == ball.Launch.By && (known.Start.P - ball.Launch.P).Len == 0.0
            && (known.Start.V - ball.Launch.V).Len == 0.0)
        {
            return;
        }
        Flight flight = _flights[_nextBall] ??= new Flight();
        flight.Compute(ball.Launch);
        _balls[_nextBall] = ball;
        _nextBall = (_nextBall + 1) % Balls;
    }

    private int IndexOf(byte n)
    {
        for (int i = 0; i < Balls && n != 0; i++)
        {
            if (_balls[i].N == n)
            {
                return i;
            }
        }
        return -1;
    }

    private Flight FlightOf(byte n)
    {
        int index = IndexOf(n);
        return index >= 0 ? _flights[index] : null;
    }

    /// <summary>The score as his referee has it. What has changed since the last one is what one hears.</summary>
    private void Take(in SeenScore score)
    {
        bool isFirst = !_hasScore;
        Phase before = Referee.Phase;
        ScoreNow old = Referee.Score;
        bool wereChanged = Referee.AreEndsChanged;
        Referee.Take(in score);
        _hasScore = true;
        if (isFirst)
        {
            return; // I have only just come. All of this was long ago.
        }
        if (score.Phase == Phase.Called && before != Phase.Called)
        {
            Tell(NewsKind.Call, score.LastCall);
            if (score.LastCall.Verdict == Verdict.Point)
            {
                LastPointTo = score.LastCall.For;
                LastPointAt = _shown;
            }
        }
        if (score.Score.IsOver && !old.IsOver)
        {
            Tell(NewsKind.MatchEnd, new Call { For = score.Score.Winner });
        }
        else if (score.Score.GamesA + score.Score.GamesB > old.GamesA + old.GamesB)
        {
            Tell(NewsKind.GameEnd, new Call { For = score.Score.GamesA > old.GamesA ? Side.A : Side.B });
        }
        if (score.AreEndsChanged != wereChanged)
        {
            Tell(NewsKind.EndsChange, default);
        }
    }

    /// <summary>A packet that may get lost: his bat, the other one's, and what the ball does.</summary>
    /// <param name="hasBat">His bat may come alone, with the messages of his match with somebody else.</param>
    /// <param name="shown">The moment for which the next picture is drawn, about.</param>
    public void OnStream(double head, bool hasBat, in Seven bat, bool hasOther, in Seven other, bool hasBall, in Seven ball, double shown)
    {
        if (!_hasGame || !StreamHead.TryRead(head, out StreamHead read))
        {
            return;
        }
        read.N = 0; // That is for whoever plays against him.
        byte round = (byte)(_game.Number & 3);
        if (hasBat && Codec.TryRead(bat, _game.BatRound, out BatMessage his))
        {
            _hisTime.Take(shown, read, his);
            _his = his;
            _hisAt = shown;
        }
        if (hasOther && Codec.TryRead(other, round, out BatMessage theirs))
        {
            _otherTime.Take(shown, read, theirs);
            _other = theirs;
            _otherAt = shown;
        }
        if (hasBall && Codec.TryRead(ball, round, out BallMessage seen))
        {
            HeardAt = shown;
            _clock.Take(shown, read, default);
            Push(read.Stamp, in seen);
        }
    }

    private void Push(uint stamp, in BallMessage ball)
    {
        double since = _count == 0 ? 0.0 : Codec.Since(stamp, _knots[_count - 1].Stamp);
        if (since < -NewClock)
        {
            _count = 0;
        }
        int at = _count;
        while (at > 0 && Codec.Since(stamp, _knots[at - 1].Stamp) < 0.0)
        {
            at--; // It comes after a newer one. In its place it still helps.
        }
        if (at > 0 && _knots[at - 1].Stamp == stamp)
        {
            return;
        }
        if (_count == Knots)
        {
            if (at == 0)
            {
                return;
            }
            Array.Copy(_knots, 1, _knots, 0, at - 1);
            at--;
        }
        else
        {
            Array.Copy(_knots, at, _knots, at + 1, _count - at);
            _count++;
        }
        _knots[at] = new Knot { Stamp = stamp, Ball = ball };
    }

    // ---------- Each picture ----------

    /// <summary>Once for each picture, just before it is drawn. False as long as there is nothing to be seen.</summary>
    public bool Frame(double shown, out SeenPicture seen)
    {
        _shown = shown;
        seen = default;
        if (!IsThere)
        {
            return false;
        }
        double moment = shown - _behind;
        SeenStamp = _count == 0 ? 0 : (_knots[_count - 1].Stamp + Codec.StampOf(moment - TimeOf(in _knots[_count - 1]))) & Codec.StampMask;
        seen.HasBat = shown - _hisAt < GoneAfter && _hisTime.TryPose(moment + ApartFrom(_hisTime), out seen.Picture.MyBat, out seen.IsFresh);
        seen.Picture.MyBatSolid = _his.IsTracked && seen.IsFresh ? 1.0 : 0.5;
        seen.Bat = _his.Bat;
        seen.IsLeft = _his.IsLeft;
        seen.IsPen = _his.IsPen;
        seen.Picture.HasFriendBat = shown - _otherAt < GoneAfter
            && _otherTime.TryPose(moment + ApartFrom(_otherTime), out seen.Picture.FriendBat, out seen.Picture.IsFriendFresh);
        seen.Picture.IsFriendFresh &= _other.IsTracked;
        seen.Picture.FriendBatKind = _other.Bat;
        seen.Picture.IsFriendLeft = _other.IsLeft;
        seen.Picture.IsFriendPen = _other.IsPen;
        seen.Picture.IsWaiting = shown - HeardAt > WaitingAfter;
        FindBall(moment, ref seen);
        TellAhead(moment);
        return true;
    }

    /// <summary>Where the other end's bat will be so much later than in the last picture, for whoever has to fly there in time.</summary>
    public bool TryOther(double ahead, out BatPose pose) => _otherTime.TryPose(_shown - _behind + ahead + ApartFrom(_otherTime), out pose, out _);

    /// <summary>
    /// The three kinds of packet are each timed by their own arrivals, and so each has a slightly different idea of when he
    /// drew his picture. A thousandth of a second is a centimetre for a bat, so all of them go by the ball's.
    /// </summary>
    private double ApartFrom(FriendTime time)
    {
        uint stamp = _count == 0 ? 0 : _knots[_count - 1].Stamp;
        return time.HasOffset ? time.Mine(stamp, _shown) - _clock.Mine(stamp, _shown) : 0.0;
    }

    private double TimeOf(in Knot knot) => _clock.Mine(knot.Stamp, _shown);

    private void FindBall(double moment, ref SeenPicture seen)
    {
        int next = _count;
        while (next > 0 && TimeOf(in _knots[next - 1]) > moment)
        {
            next--;
        }
        if (_count == 0 || next == 0)
        {
            return; // A ball from later than this picture.
        }
        ref Knot older = ref _knots[next - 1];
        double since = moment - TimeOf(in older);
        BallMessage at = older.Ball;
        if (next < _count)
        {
            ref Knot newer = ref _knots[next];
            double whole = TimeOf(in newer) - TimeOf(in older);
            // A new ball began between the two: it is there from its first moment on, and not only from the next packet on.
            if (newer.Ball.State == BallState.Flying && (at.State != BallState.Flying || at.N != newer.Ball.N))
            {
                double before = TimeOf(in newer) - moment;
                if (newer.Ball.Time >= before && whole < Remembers + newer.Ball.Time)
                {
                    at = newer.Ball;
                    since = -before;
                }
            }
            else if (whole > 0.0 && whole < LongGap && IsSameBall(in at, in newer.Ball))
            {
                Between(in at, in newer.Ball, whole, since / whole, ref seen);
                return;
            }
        }
        Ahead(in at, since, ref seen);
    }

    private static bool IsSameBall(in BallMessage a, in BallMessage b) => a.State == b.State
        && (a.State == BallState.Flying ? a.N == b.N : a.State != BallState.None && a.IsOthers == b.IsOthers && (a.Place - b.Place).Len < Leap);

    private void Between(in BallMessage a, in BallMessage b, double whole, double u, ref SeenPicture seen)
    {
        Flight flight = a.State == BallState.Flying ? FlightOf(a.N) : null;
        if (flight != null)
        {
            double time = a.Time + (b.Time - a.Time) * u;
            V3 off = V3.Add(OffIn(flight, in a) * (1.0 - u), OffIn(flight, in b), u);
            flight.At(time, out V3 place, out V3 speed, out V3 spin);
            Put(ref seen, in a, place + off, speed, spin);
        }
        else
        {
            // A cubic through both places with both speeds. For a ball that falls that is the very curve.
            double v = 1.0 - u;
            V3 way = b.Place - a.Place;
            V3 place = a.Place + way * (u * u * (3.0 - 2.0 * u)) + a.Speed * (u * v * v * whole) - b.Speed * (u * u * v * whole);
            V3 speed = way * (6.0 * u * v / whole) + a.Speed * (v * (1.0 - 3.0 * u)) + b.Speed * (u * (3.0 * u - 2.0));
            Put(ref seen, in a, place, speed, default);
        }
        if (a.HasPalm && b.HasPalm && a.State != BallState.Flying)
        {
            PutPalm(ref seen, in a, V3.Add(a.Palm, b.Palm - a.Palm, u));
        }
    }

    /// <summary>On from one packet, for as long as no newer one is there. Also a little back from it, to where its ball began.</summary>
    private void Ahead(in BallMessage ball, double since, ref SeenPicture seen)
    {
        if (ball.State == BallState.None)
        {
            return;
        }
        Flight flight = ball.State == BallState.Flying ? FlightOf(ball.N) : null;
        if (flight != null)
        {
            flight.At(Math.Max(0.0, ball.Time + since), out V3 place, out V3 speed, out V3 spin);
            Put(ref seen, in ball, place + OffIn(flight, in ball), speed, spin);
            return;
        }
        double time = Math.Min(since, ball.State == BallState.Held ? TennisNumbers.ShowAhead : GuessesFor), falls = ball.State == BallState.Held ? 0.0 : Falls;
        V3 at = V3.Add(ball.Place, ball.Speed, time);
        at.z = Math.Max(at.z - 0.5 * falls * time * time, Ball.FloorHeight + Ball.R);
        V3 now = since > time ? default : ball.Speed;
        now.z -= since > time ? 0.0 : falls * time;
        Put(ref seen, in ball, at, now, default);
        if (ball.HasPalm)
        {
            PutPalm(ref seen, in ball, ball.Palm);
        }
    }

    /// <summary>
    /// How far he saw the ball beside the way that is worked out here. When a stroke came late he slides the ball onto its new
    /// way, and so do I with this.
    /// </summary>
    private static V3 OffIn(Flight flight, in BallMessage ball)
    {
        flight.At(ball.Time, out V3 place, out _, out _);
        return ball.Place - place;
    }

    private static void Put(ref SeenPicture seen, in BallMessage ball, V3 place, V3 speed, V3 spin)
    {
        seen.Picture.HasBall = true;
        seen.Picture.IsBallHeld = ball.State == BallState.Held;
        seen.Picture.Ball = place;
        seen.Picture.BallSpeed = speed;
        seen.Picture.BallSpin = spin;
    }

    private static void PutPalm(ref SeenPicture seen, in BallMessage ball, V3 palm)
    {
        if (ball.IsOthers)
        {
            seen.Picture.HasFriendPalm = true;
            seen.Picture.FriendPalm = palm;
        }
        else
        {
            seen.HasPalm = true;
            seen.Palm = palm;
        }
    }

    // ---------- What is heard ----------

    /// <summary>
    /// Strokes and bounces, a little before they are seen: a sound takes its time to come out. The newest packet knows more
    /// than the picture shows, and that is just enough to hear a stroke in time.
    /// </summary>
    private void TellAhead(double moment)
    {
        if (_count == 0 || _knots[_count - 1].Ball.State != BallState.Flying)
        {
            return;
        }
        ref Knot newest = ref _knots[_count - 1];
        int index = IndexOf(newest.Ball.N);
        if (index < 0)
        {
            return; // Its numbers aren't here yet.
        }
        Flight flight = _flights[index];
        double zero = TimeOf(in newest) - newest.Ball.Time;
        if (_voice != newest.Ball.N)
        {
            _voice = newest.Ball.N;
            _nextTouch = 0;
            ref SeenBall ball = ref _balls[index];
            if (zero > moment - TooOld)
            {
                Tell(new News
                {
                    Kind = NewsKind.FriendStroke, At = zero + _behind, Place = ball.Launch.P, Strength = ball.Impact, IsBlack = ball.IsBlack,
                    Turns = ball.Launch.W.Len / (2.0 * Math.PI),
                }, ball.Launch.By);
            }
        }
        while (_nextTouch < flight.EventCount && flight.Event(_nextTouch).Time <= moment + TennisNumbers.BounceAhead - zero)
        {
            FlightEvent touch = flight.Event(_nextTouch++);
            if (touch.What == Mark.Past || touch.Impact < Quiet || zero + touch.Time < moment - LongPast)
            {
                continue;
            }
            Tell(new News
            {
                Kind = touch.What switch
                {
                    Mark.Court => touch.IsEdge ? NewsKind.EdgeBounce : NewsKind.TableBounce,
                    Mark.Side => NewsKind.EdgeBounce,
                    Mark.Net => NewsKind.NetTouch,
                    _ => NewsKind.FloorBounce,
                },
                At = zero + touch.Time + _behind, Place = touch.Place, Strength = touch.Impact,
            }, Side.None);
        }
    }

    private void Tell(NewsKind kind, Call call) => Tell(new News { Kind = kind, At = _shown, Call = call }, Side.None);

    private void Tell(in News news, Side by)
    {
        if (_news.Count >= MostNews)
        {
            _news.Dequeue(); // Nobody listens.
            _by.Dequeue();
        }
        _news.Enqueue(news);
        _by.Enqueue(by);
    }

    /// <param name="by">Who struck the ball, for the sound of his bat. None: nobody.</param>
    public bool TryNews(out News news, out Side by)
    {
        bool any = _news.Count > 0;
        news = any ? _news.Dequeue() : default;
        by = any ? _by.Dequeue() : Side.None;
        return any;
    }
}
