using System;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase;
using PlayMode = HundoBuddy.Tennis.PlayMode;

/// <summary>
/// A table with two players and the real referee, serve, bat path, hit test, stroke and flight, but without messages: what
/// a TennisMatch does with one ball, in one piece. So the computer player can be tried out by itself.
///
/// A seat without a robot has a person of numbers: he gets back as many balls as he is told to, with a beginner's ball.
/// </summary>
internal sealed class RobotTable
{
    internal sealed class Seat
    {
        public Side Me;
        public Robot Robot;
        public BatKind Bat;
        public Random Random;
        public double Returns;             // Share of the balls that a person of numbers gets back.
        public readonly BatTrack Track = new();
        public readonly Swing Swing = new();
        public Serve Serve;
        public BatPose Pose;
        public FrameInput Input;
        public double StrikesAt;           // Of a person of numbers. NaN: not this one.
        public int Balls, Strokes, Good, Serves, GoodServes, Faults, Rims, Won, NoIdea;
        public double FastestForward, FastestBat, FastestKmh;
    }

    public readonly Seat A, B;
    public readonly Referee Truth;
    public readonly double Frame;
    public double Time;
    public int Rallies, Strokes, LongestRally, Lets;
    public readonly int[] Reasons = new int[64];

    /// <summary>Is told who won a point.</summary>
    public Action<Side> OnPoint;

    private readonly Flight _one = new(), _two = new();
    private readonly double _holdFor;
    private Flight _ball;
    private double _zero, _since;
    private int _told, _rally;
    private bool _isTaken;
    private Phase _phase;

    public RobotTable(Robot a, Robot b, int seed, double rate = 90, PlayMode mode = PlayMode.Match, ServeRules serve = ServeRules.Normal, byte bestOf = 3)
    {
        Truth = new Referee(new MatchRules { Mode = mode, Serve = serve, BestOf = bestOf, ChangeEnds = true, First = Side.A });
        Frame = 1.0 / rate;
        A = Sit(Side.A, a, serve, seed);
        B = Sit(Side.B, b, serve, seed + 1);
        _holdFor = 0.8;
        _phase = Truth.Phase;
    }

    private static Seat Sit(Side side, Robot robot, ServeRules rules, int seed) => new Seat
    {
        Me = side, Robot = robot, Bat = robot?.Bat ?? BatKind.AllRound, Serve = new Serve(rules, side, HelpLevel.Off), Random = new Random(seed), Returns = 0.5,
    };

    public Seat Of(Side side) => side == Side.A ? A : B;

    public Flight Flying => _ball;
    public double Zero => _zero;

    public void Step()
    {
        Time += Frame;
        Play(A);
        Play(B);
        if (Truth.Phase != _phase)
        {
            _phase = Truth.Phase;
            _since = Time;
        }
        if (_phase == Phase.Called && Time - _since > 1.2)
        {
            Tell(new RefereeEvent { Kind = Fact.Next, Who = Truth.Word });
        }
        else if (_phase is Phase.Interval or Phase.Ends)
        {
            Tell(new RefereeEvent { Kind = Fact.Ready, Who = Side.A });
            Tell(new RefereeEvent { Kind = Fact.Ready, Who = Side.B });
        }
    }

    /// <summary>Until so many rallies are over, or the match is, or nothing has happened for a long time.</summary>
    /// <returns>False when it got stuck.</returns>
    public bool PlayRallies(int count)
    {
        int until = Rallies + count, before = -1;
        double last = Time;
        while (Rallies < until && Truth.Phase != Phase.Over)
        {
            Step();
            int now = Rallies + A.Strokes + B.Strokes;
            if (now != before)
            {
                before = now;
                last = Time;
            }
            if (Time - last > 60.0)
            {
                return false;
            }
        }
        return true;
    }

    private static bool IsRally(Phase phase) => phase is Phase.Served or Phase.Cross or Phase.In or Phase.Fly;

    private Call Tell(in RefereeEvent e)
    {
        Call call = Truth.Step(e);
        if (call.Verdict is Verdict.Point or Verdict.Let or Verdict.RallyOver)
        {
            Rallies++;
            Strokes += _rally;
            LongestRally = Math.Max(LongestRally, _rally);
            Lets += call.Verdict == Verdict.Let ? 1 : 0;
            Reasons[call.Why]++;
            _rally = 0;
            _isTaken = true;
            if (call.Verdict == Verdict.Point)
            {
                Of(call.For).Won++;
                OnPoint?.Invoke(call.For);
            }
        }
        else if (call.Verdict == Verdict.Again)
        {
            _isTaken = true;
            _rally = 0;
        }
        return call;
    }

    private void Play(Seat seat)
    {
        bool mayServe = Truth.Phase == Phase.Hold && Truth.Word == seat.Me && Time - _since > _holdFor;
        bool isMine = _ball != null && !_isTaken && _ball.Start.By != seat.Me && IsRally(Truth.Phase);
        if (seat.Robot == null)
        {
            Pretend(seat, mayServe, isMine);
            return;
        }
        Seat other = Of(Sides.Other(seat.Me));
        bool isHolder = Truth.Phase == Phase.Hold && Truth.Word == seat.Me;
        Serve held = isHolder ? seat.Serve : other.Serve;
        var view = new RobotView
        {
            Me = seat.Me, Word = Truth.Word, Phase = Truth.Phase, IsSecondServe = Truth.IsSecondServe, Incoming = isMine ? _ball : null, IncomingZero = _zero,
            HasBall = held.State != BallHand.None, IsBallHeld = held.State == BallHand.InHand, Ball = held.Ball, HasFriendBat = true, FriendBat = other.Pose.Place,
        };
        if (held.State == BallHand.Tossed)
        {
            held.Toss.At(Time - Frame - held.TossZero, out view.Ball, out view.BallSpeed, out _);
        }
        seat.Robot.Play(view, Time - 0.02, Time, (int)Math.Round(1.0 / Frame), out seat.Input);

        if (seat.Input.IsNewPath)
        {
            seat.Track.Restart();
            seat.Swing.Restart();
        }
        seat.Track.Take(Time, seat.Input.Bat, out seat.Pose, out bool isNewPath);
        if (isNewPath)
        {
            seat.Swing.Restart();
        }
        seat.Serve.Allow(mayServe && (other.Robot == null || other.Input.IsReady));
        seat.Serve.Step(Time, seat.Input.Hand, seat.Pose, seat.Input.BatTrigger);
        seat.Swing.Push(Time, ref seat.Pose, seat.Track.IsUnsure);
        seat.FastestBat = Math.Max(seat.FastestBat, seat.Pose.Speed.Len);
        bool isTossed = seat.Serve.State == BallHand.Tossed;
        Contact contact = default;
        bool isStruck = seat.Track.MayStrike && (isTossed ? seat.Swing.Find(seat.Serve.Toss, seat.Serve.TossZero, TennisNumbers.Rim(HelpLevel.Off), TennisNumbers.Lean(HelpLevel.Off), out contact)
            : isMine && seat.Swing.Find(_ball, _zero, TennisNumbers.Rim(HelpLevel.Off), TennisNumbers.Lean(HelpLevel.Off), out contact)) && seat.Track.GiveArmSpeed(ref contact);
        if (isTossed)
        {
            ServeWith(seat, isStruck, contact);
            return;
        }
        if (!isMine)
        {
            return;
        }
        Watch(isStruck ? contact.BallTime : Time - _zero);
        if (isStruck && !_isTaken && Stroke.Strike(contact, seat.Bat, seat.Me, HitKind.Return, HelpLevel.Off, out Launch launch, out StrokeFacts facts)
            && (!seat.Swing.IsGuessed || facts.Card <= 1))
        {
            Fly(seat, contact, launch, facts);
        }
    }

    private void ServeWith(Seat seat, bool isStruck, in Contact contact)
    {
        if (isStruck && Stroke.Strike(contact, seat.Bat, seat.Me, HitKind.Serve, HelpLevel.Off, out Launch launch, out StrokeFacts facts))
        {
            byte why = seat.Serve.Breach(contact);
            seat.Serve.Struck();
            Tell(new RefereeEvent { Kind = Fact.Toss, Who = seat.Me });
            if (why != 0)
            {
                seat.Faults++;
                Tell(new RefereeEvent { Kind = Fact.Hit, Who = seat.Me, Why = why });
                return;
            }
            Fly(seat, contact, launch, facts);
            return;
        }
        seat.Serve.Catch(Time, seat.Input.Hand, seat.Pose);
        if (seat.Serve.TakeEnd(out byte end) && end != 0)
        {
            seat.Faults++;
            Tell(new RefereeEvent { Kind = Fact.Toss, Who = seat.Me });
            Tell(new RefereeEvent { Kind = Fact.Floor, Who = seat.Me, Why = end });
        }
    }

    private void Fly(Seat seat, in Contact contact, in Launch launch, in StrokeFacts facts)
    {
        bool isServe = launch.Kind == HitKind.Serve;
        double early = 0.0;
        bool wouldLand = false;
        if (!isServe && _ball != null)
        {
            wouldLand = !double.IsNaN(_ball.Lands) && _ball.Lands > contact.BallTime;
            early = wouldLand ? 1000.0 * (_ball.Lands - contact.BallTime) : 0.0;
        }
        Tell(new RefereeEvent
        {
            Kind = Fact.Hit, Who = seat.Me, Kmh = (int)Math.Round(launch.V.Len * 3.6), GoesOver = facts.Card <= 1, WouldLand = wouldLand, EarlyMs = early,
            IsOverTable = Math.Abs(contact.Ball.x) <= Ball.HalfLength && Math.Abs(contact.Ball.y) <= Ball.HalfWidth,
        });
        if (!IsRally(Truth.Phase))
        {
            seat.Faults++;
            return;
        }
        _rally++;
        seat.Strokes++;
        bool isGood = facts.Card == 0 || (facts.Card == 1 && !isServe);
        seat.Good += isGood ? 1 : 0;
        seat.Serves += isServe ? 1 : 0;
        seat.GoodServes += isServe && isGood ? 1 : 0;
        seat.Rims += contact.IsRim ? 1 : 0;
        seat.FastestForward = Math.Max(seat.FastestForward, Math.Abs(launch.V.x));
        seat.FastestKmh = Math.Max(seat.FastestKmh, launch.V.Len * 3.6);
        Start(launch, contact.Shown);
    }

    private void Start(in Launch launch, double zero)
    {
        _ball = _ball == _one ? _two : _one;
        _ball.Compute(launch);
        _zero = zero;
        _told = 0;
        _isTaken = false;
        Seat other = Of(Sides.Other(launch.By));
        other.Balls++;
        other.StrikesAt = double.NaN;
        if (other.Robot == null && _ball.Card <= 1 && other.Random.NextDouble() < other.Returns)
        {
            double time = _ball.PassesAt(0.15);
            other.StrikesAt = double.IsNaN(time) ? _ball.Lands + 0.15 : time;
        }
    }

    // The ball's own events up to a moment. The one who has to play it hears of them first.
    private void Watch(double until)
    {
        while (_told < _ball.EventCount && !_isTaken && _ball.Event(_told).Time <= until)
        {
            FlightEvent e = _ball.Event(_told++);
            Fact kind = e.What switch
            {
                Mark.Court => Fact.Court, Mark.Net => Fact.Net, Mark.Side => Fact.TableSide, Mark.Past => Fact.Past, _ => Fact.Floor,
            };
            if (Truth.Rules.Mode == PlayMode.Free && e.What == Mark.Wall)
            {
                continue;
            }
            Side who = kind == Fact.Floor ? e.Place.x < 0.0 ? Side.A : Side.B : e.On;
            Tell(new RefereeEvent { Kind = kind, Who = who });
        }
        if (!_isTaken && until > 5.0)
        {
            Tell(new RefereeEvent { Kind = Fact.Floor, Who = Truth.Turn });
        }
    }

    // ---------- A person of numbers ----------

    private void Pretend(Seat seat, bool mayServe, bool isMine)
    {
        seat.Pose.Place = new V3(Sides.Sign(seat.Me) * 1.8, 0, 0.2);
        if (mayServe && Time - _since > _holdFor + 0.8)
        {
            RobotServe serve = RobotServe.Of(RobotLevel.Friendly)[seat.Random.Next(2)];
            serve = serve.At(Sides.Sign(seat.Me), Between(seat.Random, -0.2, 0.2), Between(seat.Random, -0.05, 0.05));
            var launch = new Launch { P = serve.From, V = serve.Speed, W = serve.Spin, By = seat.Me, Kind = HitKind.Serve };
            Tell(new RefereeEvent { Kind = Fact.Toss, Who = seat.Me });
            Fly(seat, new Contact { Shown = Time, Ball = launch.P }, launch, new StrokeFacts { Card = Flight.CardOf(launch, out _) });
            return;
        }
        if (!isMine)
        {
            return;
        }
        double now = Time - _zero;
        bool strikes = now >= seat.StrikesAt;
        Watch(strikes ? seat.StrikesAt : now);
        if (!strikes || _isTaken)
        {
            return;
        }
        double time = seat.StrikesAt, way = -Sides.Sign(seat.Me);
        _ball.At(time, out V3 p, out _, out _);
        seat.StrikesAt = double.NaN;
        for (int i = 0; i < 40; i++)
        {
            var spin = new V3(0, way * Between(seat.Random, -5, 12) * 2.0 * Math.PI, 0);
            double up = Between(seat.Random, 1.2, 3.0) + (p.z < 0.1 ? 0.8 : 0.0);
            if (Aim.Solve(p, spin, up, way * Between(seat.Random, 0.4, 1.2), Between(seat.Random, -0.5, 0.5), out V3 speed) && Math.Abs(speed.x) < 8.0)
            {
                var launch = new Launch { P = p, V = speed, W = spin, By = seat.Me };
                byte card = Flight.CardOf(launch, out _);
                if (card == 0)
                {
                    Fly(seat, new Contact { Shown = _zero + time, BallTime = time, Ball = p }, launch, new StrokeFacts { Card = card });
                    return;
                }
            }
        }
        seat.NoIdea++;
    }
}
