using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.
using PlayMode = HundoBuddy.Tennis.PlayMode;

/// <summary>
/// Everything that somebody may do with the ball before the serve. Whatever it is, it must never cost a point, and a ball
/// that didn't come up out of the palm must never be a serve.
/// </summary>
internal static class OwnBallTests
{
    /// <summary>The red side up.</summary>
    private static readonly Rot Level = Rot.FromVector(new V3(0, -Math.PI / 2, 0));

    private enum Act { Wander, LetGo, ThrowDown, Bounce, Swing, Call, Grab, TurnOver, Hide, DropAndHit, Count }

    /// <summary>Plays about with the ball at A's end, one thing after the other. Never throws it up.</summary>
    private sealed class Idler
    {
        private const double Calm = 0.45; // m/s: slower than any toss.
        private readonly Random _random;
        private Act _act = Act.Wander;
        private double _next, _began, _swingAt, _hidden, _droppedAt = double.NegativeInfinity;
        private V3 _palm = new(-1.5, 0.0, 0.35), _goal = new(-1.5, 0.0, 0.35), _bat = new(-1.7, 0.1, 0.1), _aim, _way;
        private Rot _tilt = Rot.None;
        private bool _wasPlay;
        private int _touches;

        /// <summary>Balls that were let go and struck before they had touched anything else.</summary>
        public int Dropped;
        public readonly int[] Done = new int[(int)Act.Count];
        public bool IsStrict;

        /// <summary>Has just been at it: the next thing may begin in the picture of the stroke.</summary>
        public bool IsHittingDropped(double shown) => shown - _droppedAt < 0.1;

        public Idler(int seed) => _random = new Random(seed);

        public void Play(TwoPcs.Pc pc)
        {
            double dt = Math.Min(0.05, Math.Max(0.0, pc.Shown - pc.ShownBefore)), since = pc.Shown - _began;
            Picture seen = pc.Picture;
            bool isFlying = seen.HasBall && !seen.IsBallHeld;
            _touches = isFlying ? _touches + pc.News.Count(news => news.Kind is NewsKind.MyStroke or NewsKind.TableBounce or NewsKind.FloorBounce) : 0;
            _wasPlay = isFlying && (_touches > 0 || IsStrict);
            Dropped += _act == Act.DropAndHit && Math.Abs(pc.Shown - _swingAt) < 0.12 && pc.News.Any(news => news.Kind == NewsKind.MyStroke) ? 1 : 0;
            if (pc.Shown >= _next)
            {
                Choose(pc.Shown, seen);
                since = 0.0;
            }
            _droppedAt = _act == Act.DropAndHit ? pc.Shown : _droppedAt;
            V3 palmBefore = _palm;
            bool isClosed = false, isGripping = false;
            _palm = Toward(_palm, _goal, Calm * dt);
            V3 up = new V3(0, 0, 1);
            switch (_act)
            {
                case Act.ThrowDown:
                    isClosed = since < 0.15;
                    _palm = since is > 0.05 and < 0.20 ? V3.Add(palmBefore, new V3(0.3, 0, -3.0), dt) : palmBefore;
                    up = new V3(0, 0, -1);
                    break;
                case Act.LetGo:
                case Act.DropAndHit:
                    isClosed = since < 0.1;
                    _palm = palmBefore;
                    up = new V3(0, 0, -1);
                    break;
                case Act.Call:
                    isClosed = since is > 0.05 and < 0.3;
                    break;
                case Act.Grab:
                    // Goes where the ball is and closes when it is there.
                    _palm = isFlying ? Toward(palmBefore, seen.Ball, 4.0 * dt) : palmBefore;
                    isGripping = isFlying && (seen.Ball - _palm).Len < 0.08;
                    up = isFlying ? new V3(0, 0, -1) : up;
                    break;
            }
            Rot way = _tilt.After(Level);
            bool isUnder = _act is Act.LetGo or Act.Bounce or Act.Wander && isFlying;
            if (_act == Act.Swing && _wasPlay && double.IsNaN(_swingAt))
            {
                _swingAt = pc.Shown + 0.12;
                _aim = V3.Add(V3.Add(seen.Ball, seen.BallSpeed, 0.12), new V3(0, 0, -0.5 * Ball.G), 0.12 * 0.12);
                double aside = Between(_random, -0.6, 0.6), rise = Between(_random, -0.3, 0.6), speed = Between(_random, 2.0, 9.0);
                _way = new V3(1.0, aside, rise) * (speed / new V3(1.0, aside, rise).Len);
            }
            if (_act == Act.DropAndHit && double.IsNaN(_swingAt))
            {
                // Lets go and moves the bat into its way at once, with a face that is open or closed by up to 20 degrees. That is
                // slower than any swing, but for the strict rules, by which one never serves like this.
                double fall = Between(_random, 0.05, 0.35);
                _swingAt = pc.Shown + 0.1 + Math.Sqrt(2.0 * fall / Ball.G);
                _aim = _palm + new V3(-Swing.Reach, 0, -TennisNumbers.PalmToBall - fall);
                _way = new V3(Between(_random, 0.2, IsStrict ? 5.0 : 1.9), Between(_random, -0.5, 0.5), Between(_random, -0.5, 0.5));
                _tilt = Rot.FromVector(new V3(0, Between(_random, -0.35, 0.35), 0));
            }
            if (_act == Act.DropAndHit && Math.Abs(pc.Shown - _swingAt) < 0.12)
            {
                _bat = V3.Add(_aim, _way, pc.Shown - _swingAt);
                way = _tilt;
            }
            else if (_act == Act.Swing && !double.IsNaN(_swingAt) && Math.Abs(pc.Shown - _swingAt) < 0.12)
            {
                _bat = V3.Add(_aim, _way, pc.Shown - _swingAt);
                way = Rot.FromVector(new V3(0, 0, Math.Atan2(_way.y, _way.x)));
            }
            else if (_act == Act.TurnOver)
            {
                way = Rot.FromVector(new V3(Math.PI * Math.Min(1.0, since / 0.4), 0, 0)).After(Level);
            }
            else if (isUnder && isFlying)
            {
                // Below the ball, and up a little when it comes.
                double height = seen.Ball.z - _bat.z;
                bool isPushing = _act == Act.Bounce && seen.BallSpeed.z < 0.0 && height < 0.12;
                double high = Math.Max(-0.3, Math.Min(0.4, _bat.z + (isPushing ? 1.2 : -0.3) * dt));
                _bat = Toward(_bat, new V3(seen.Ball.x + seen.BallSpeed.x * dt, seen.Ball.y + seen.BallSpeed.y * dt, _bat.z), 1.5 * dt);
                _bat = new V3(_bat.x, _bat.y, high);
            }
            else if (!seen.IsBallHeld || _act == Act.Wander)
            {
                _bat = Toward(_bat, new V3(_palm.x, _palm.y, _palm.z - 0.25), 0.6 * dt);
            }
            pc.Input.Bat = new RawBat { Place = _bat, Way = way, IsValid = _act != Act.Hide || since > _hidden };
            pc.Input.Hand = new FreeHand
            {
                Palm = _palm, Up = up, Speed = dt > 0.0 ? (_palm - palmBefore) * (1.0 / dt) : default, IsTracked = true, IsClosed = isClosed, IsGripping = isGripping,
            };
            pc.Input.BatTrigger = _act == Act.Wander && _random.Next(400) == 0;
        }

        private void Choose(double shown, in Picture seen)
        {
            _act = (Act)_random.Next((int)Act.Count);
            Done[(int)_act]++;
            _began = shown;
            _next = shown + Between(_random, 0.3, 1.6) * (_act is Act.LetGo or Act.Bounce ? 2.0 : 1.0);
            _swingAt = double.NaN;
            _hidden = Between(_random, 0.02, 0.6);
            _goal = new V3(Between(_random, -1.9, -0.9), Between(_random, -0.6, 0.6), Between(_random, 0.1, 0.6));
            _tilt = Rot.FromVector(new V3(Between(_random, -0.12, 0.12), Between(_random, -0.12, 0.12), 0));
        }

        private static V3 Toward(V3 from, V3 to, double most)
        {
            V3 way = to - from;
            return way.Len <= most ? to : V3.Add(from, way, most / way.Len);
        }
    }

    public static void Run()
    {
        IsNeverAServe();
        FallsPastTheBat();
        SoftServes();
        ComesBack();
        IsCaughtInFreePlay();
    }

    private static void IsNeverAServe()
    {
        int wanted = TableTennisTests.IsLong ? 10000 : 1200, acts = 0, strokes = 0, hard = 0, lying = 0, taken = 0, table = 0, dropped = 0, soft = 0;
        var done = new int[(int)Act.Count];
        string wrong = null;
        for (int seed = 0; acts < wanted && wrong == null; seed++)
        {
            var idler = new Idler(seed) { IsStrict = seed % 3 == 2 };
            var rules = new MatchRules { Mode = PlayMode.Match, BestOf = 3, Serve = (ServeRules)(seed % 3), First = Side.A, ChangeEnds = true };
            int said = 0;
            bool isServed = false;
            var game = new TwoPcs(new Setting
            {
                Line = new LineKind { Ping = 0.06, Jitter = 0.004, Loss = seed % 2 * 0.03 }, RateA = 72 + 18 * (seed % 4), RateB = 90, Apart = 50, Seed = seed, Rules = rules,
                LevelA = RobotLevel.Club, LevelB = RobotLevel.Club, Help = (HelpLevel)(seed / 3 % 3),
            })
            {
                OnInput = pc =>
                {
                    if (pc.Me == Side.A)
                    {
                        idler.Play(pc);
                    }
                },
            };
            game.OnSaid = (pc, parcel) => said += pc == game.A && parcel.Type is PeerEvents.TennisHit or PeerEvents.TennisSpin ? 1 : 0;
            game.OnFrame = (pc, _) =>
            {
                IReferee truth = pc.Match.Truth;
                // By the easy rules alone, a ball that was dropped and that the bat sends over the net as a good serve is one. See SoftServes.
                if (!isServed && rules.Serve == ServeRules.Easy && pc == game.A && said > 0 && truth.Phase == Phase.Served && idler.IsHittingDropped(pc.Shown))
                {
                    isServed = true;
                    soft++;
                }
                if (isServed)
                {
                    return;
                }
                bool isChanged = truth.Phase != Phase.Hold || truth.Score.A + truth.Score.B > 0 || truth.IsSecondServe || truth.LastCall.Verdict != Verdict.None;
                if (wrong == null && (isChanged || said > 0))
                {
                    wrong = $"{game.Setting}: {truth.Phase}, {truth.Score.A}:{truth.Score.B}, {said} strokes, {truth.LastCall.Verdict} {truth.LastCall.Why}";
                }
                if (pc == game.A)
                {
                    strokes += pc.News.Count(news => news.Kind == NewsKind.MyStroke);
                    hard += pc.News.Count(news => news.Kind == NewsKind.MyStroke && news.Strength > 2.0);
                    table += pc.News.Count(news => news.Kind == NewsKind.TableBounce);
                    taken += pc.News.Count(news => news.Kind == NewsKind.BallTaken);
                    V3 on = pc.Picture.MyBat.Way.Back().Turn(pc.Picture.Ball - pc.Picture.MyBat.Place);
                    lying += pc.Picture.IsBallHeld && Math.Abs(on.x - Swing.Reach) < 0.001 ? 1 : 0;
                }
            };
            game.Run(60.0);
            dropped += idler.Dropped;
            for (int i = 0; i < done.Length; i++)
            {
                done[i] += idler.Done[i];
                acts += idler.Done[i];
            }
        }
        Check("tennis own ball: whatever one does with the ball before the serve, it is no serve and costs nothing", wrong == null, wrong ?? $"{acts} things, {soft} of them a soft serve by the easy rules");
        Check("tennis own ball: and it was struck, laid on the bat, bounced on the table and caught many times",
            strokes > acts / 4 && hard > acts / 40 && lying > acts / 2 && table > acts / 4 && taken > acts / 4 && dropped > acts / 60,
            $"{strokes} times struck, {hard} of them hard, {lying} pictures on the bat, {table} times on the table, "
                + $"{taken} times taken, {dropped} times struck as soon as it was let go");
    }

    /// <summary>
    /// The hand opens twice, the ball falls, and the bat is moved into its way, with its face open or closed. Slower than a
    /// swing that is play by all rules, and neither a call nor a point. With a real swing it is a serve by easy rules, by the
    /// normal ones it has to be tossed higher, and by strict ones it is always play.
    /// </summary>
    private static void FallsPastTheBat()
    {
        int games = 0, struck = 0, slow = 0, swung = 0, easy = 0, normal = 0, strict = 0;
        string wrong = "";
        foreach (ServeRules rules in new[] { ServeRules.Easy, ServeRules.Normal, ServeRules.Strict })
        {
            foreach (double speed in new[] { 0.1, 0.8, 1.5, 3.0 })
            {
                foreach (double degrees in new[] { -20.0, 0.0, 9.0, 20.0 })
                {
                    double start = double.NaN;
                    bool isStruck = false;
                    var said = new List<Call>();
                    var palm = new V3(-1.5, 0.0, 0.5);
                    var tilt = Rot.FromVector(new V3(0, -degrees * Math.PI / 180.0, 0));
                    double fall = Math.Sqrt(2.0 * (palm.z - TennisNumbers.PalmToBall - 0.2) / Ball.G);
                    var game = new TwoPcs(new Setting
                    {
                        Line = new LineKind { Ping = 0.06, Jitter = 0.002 }, RateA = 90, RateB = 90, Apart = 50, Seed = games++,
                        Rules = new MatchRules { Mode = PlayMode.Match, BestOf = 3, Serve = rules, First = Side.A }, LevelA = RobotLevel.Club, LevelB = RobotLevel.Club,
                    })
                    {
                        OnInput = pc =>
                        {
                            if (pc.Me != Side.A)
                            {
                                return;
                            }
                            start = double.IsNaN(start) ? pc.Shown : start;
                            double since = pc.Shown - start - 1.0;
                            since -= since > 1.6 ? 2.2 : 0.0;
                            pc.Input.Bat = new RawBat { Place = new V3(palm.x - Swing.Reach + speed * Math.Min(0.1, since - fall), 0.0, 0.2), Way = tilt, IsValid = true };
                            pc.Input.Hand = new FreeHand
                            {
                                Palm = since < 0.05 ? palm : palm + new V3(0, 1, 0), Up = new V3(0, 0, -1), IsTracked = true, IsClosed = since < 0.0,
                            };
                        },
                    };
                    game.OnFrame = (pc, _) =>
                    {
                        isStruck |= pc == game.A && pc.News.Any(news => news.Kind == NewsKind.MyStroke);
                        said.AddRange(pc == game.A ? pc.News.Where(news => news.Kind == NewsKind.Call).Select(news => news.Call) : new Call[0]);
                    };
                    game.Run(5.5);
                    struck += isStruck ? 1 : 0;
                    IReferee truth = game.A.Match.Truth;
                    bool isQuiet = said.Count == 0 && truth.Phase == Phase.Hold, hasPoint = said.Any(call => call.Verdict == Verdict.Point);
                    if (speed < TennisNumbers.RealSwing || rules == ServeRules.Strict)
                    {
                        slow += isQuiet ? 0 : 1;
                        wrong += isQuiet ? "" : $"{rules}, {speed} m/s, {degrees} degrees: {(said.Count > 0 ? $"{said[0].Verdict} {said[0].Why}" : $"{truth.Phase}")}; ";
                        strict += rules == ServeRules.Strict ? 1 : 0;
                        continue;
                    }
                    swung += degrees < 10.0 ? 1 : 0; // Wide open the ball goes up more than forward, which is play as well.
                    easy += rules == ServeRules.Easy && degrees < 10.0 && !isQuiet ? 1 : 0;
                    normal += rules == ServeRules.Normal && degrees < 10.0 && !hasPoint && said.Any(call => call.Verdict == Verdict.Again) ? 1 : 0;
                }
            }
        }
        Check("tennis own ball: one that is only dropped and touches the bat is no serve and costs nothing, however the bat is tilted", struck == games && slow == 0 && strict == 16,
            $"{struck} of {games} touched it, {slow} taken for a serve. {wrong}");
        Check("tennis own ball: struck with a real swing it is a serve by easy rules, and has to be tossed higher by normal ones", easy == 3 && normal == 3 && swung == 6,
            $"{easy} and {normal} of 3");
    }

    /// <summary>
    /// A soft serve from a dropped ball. By easy rules it counts if it bounces on both sides as it should, and one that wouldn't
    /// is only play and costs nothing. By normal ones it is always play.
    /// </summary>
    private static void SoftServes()
    {
        int games = 0, good = 0, counted = 0, bad = 0, wrong = 0;
        string told = "";
        foreach (ServeRules rules in new[] { ServeRules.Easy, ServeRules.Normal })
        {
            foreach (double speed in TableTennisTests.IsLong ? new[] { 1.0, 1.2, 1.4, 1.6, 1.8, 1.95 } : new[] { 1.4, 1.95 })
            {
                foreach ((double from, double up) in new[] { (0.12, 0.0), (0.12, 1.0), (0.2, -0.5), (0.2, 0.5), (0.3, 0.0), (0.3, -0.5) })
                {
                    foreach (double degrees in new[] { -15.0, -8.0, 0.0, 8.0 })
                    {
                        double start = double.NaN;
                        bool isStruck = false, isRally = false;
                        var bounces = new List<double>();
                        int calls = 0;
                        var palm = new V3(-1.35, 0.0, from + 0.3);
                        var tilt = Rot.FromVector(new V3(0, -degrees * Math.PI / 180.0, 0));
                        double fall = Math.Sqrt(2.0 * (palm.z - TennisNumbers.PalmToBall - from) / Ball.G);
                        var game = new TwoPcs(new Setting
                        {
                            Line = new LineKind { Ping = 0.06, Jitter = 0.002 }, RateA = 90, RateB = 90, Apart = 50, Seed = games++,
                            Rules = new MatchRules { Mode = PlayMode.Match, BestOf = 3, Serve = rules, First = Side.A }, LevelA = RobotLevel.Club, LevelB = RobotLevel.Club,
                        })
                        {
                            OnInput = pc =>
                            {
                                if (pc.Me != Side.A)
                                {
                                    return;
                                }
                                start = double.IsNaN(start) ? pc.Shown : start;
                                double since = pc.Shown - start - 1.0, moved = Math.Max(-0.15, Math.Min(0.1, since - fall));
                                pc.Input.Bat = new RawBat { Place = new V3(palm.x - Swing.Reach + speed * moved, 0.0, from + up * moved), Way = tilt, IsValid = true };
                                pc.Input.Hand = new FreeHand
                                {
                                    Palm = since < 0.05 ? palm : palm + new V3(0, 1, 0), Up = new V3(0, 0, -1), IsTracked = true, IsClosed = since < 0.0,
                                };
                            },
                        };
                        game.OnFrame = (pc, _) =>
                        {
                            if (pc != game.A)
                            {
                                return;
                            }
                            foreach (News news in pc.News)
                            {
                                isStruck |= news.Kind == NewsKind.MyStroke;
                                calls += news.Kind == NewsKind.Call ? 1 : 0;
                                if (news.Kind == NewsKind.TableBounce && isStruck)
                                {
                                    bounces.Add(news.Place.x);
                                }
                            }
                            isRally |= isStruck && pc.Match.Truth.Phase != Phase.Hold;
                        };
                        game.Run(2.6);
                        bool isGood = rules == ServeRules.Easy && bounces.Count >= 2 && bounces[0] < 0.0 && bounces[1] > 0.0;
                        good += isGood ? 1 : 0;
                        counted += isGood && isRally ? 1 : 0;
                        bad += isGood ? 0 : 1;
                        bool isWrong = isGood != isRally || (!isGood && calls > 0) || !isStruck; // With the net it is a serve, too: one more try.
                        wrong += isWrong ? 1 : 0;
                        told += isWrong ? $"{rules}, {speed} m/s, {up} up, {degrees} degrees: {from} high, {(isRally ? "a serve" : "play")}, {calls} calls, bounces {string.Join(" ", bounces.Take(3).Select(x => x.ToString("F2")))}; " : "";
                    }
                }
            }
        }
        Check("tennis own ball: a soft serve from a dropped ball counts by easy rules when it is good, and costs nothing when it isn't", wrong == 0 && good > 5 && bad > 20,
            $"{counted} of {good} good ones counted, {bad} were only play. {told}");
    }

    /// <summary>Thrown down on the table, and the hand closes round it when it comes up again: with the trigger or with the grip.</summary>
    private static void ComesBack()
    {
        int games = 0, back = 0, missed = 0, far = 0;
        double latest = 0.0;
        foreach (double rate in new[] { 72.0, 90.0, 120.0 })
        {
            for (int kind = 0; kind < 6; kind++)
            {
                bool isGrip = kind % 2 == 0, isFar = kind >= 4;
                var home = new V3(-1.0, 0.1 * kind, 0.35);
                double start = double.NaN, heldAt = double.NaN, closedAt = double.NaN;
                V3 palm = home;
                games++;
                var game = new TwoPcs(new Setting
                {
                    Line = new LineKind { Ping = 0.06, Jitter = 0.002 }, RateA = rate, RateB = 90, Apart = 50, Seed = kind,
                    Rules = new MatchRules { Mode = PlayMode.Match, BestOf = 3, Serve = ServeRules.Normal, First = Side.A }, LevelA = RobotLevel.Club, LevelB = RobotLevel.Club,
                })
                {
                    OnInput = pc =>
                    {
                        if (pc.Me != Side.A)
                        {
                            return;
                        }
                        start = double.IsNaN(start) ? pc.Shown : start;
                        double since = pc.Shown - start - 1.0, dt = pc.Shown - pc.ShownBefore;
                        V3 before = palm;
                        Picture seen = pc.Picture;
                        bool isComing = since > 0.1 && seen.HasBall && !seen.IsBallHeld && seen.BallSpeed.z > 0.0, isClosing = false;
                        palm = since is > 0.0 and < 0.1 ? V3.Add(palm, new V3(0, 0, -2.5), dt) : palm;
                        palm = since > 0.12 ? home + new V3(0, 0.5, 0) : palm;
                        if (isComing && seen.Ball.z > 0.12)
                        {
                            palm = seen.Ball + new V3(0, isFar ? 0.18 : 0.06, 0); // Six centimetres beside it, or well beside it.
                            isClosing = true;
                            closedAt = double.IsNaN(closedAt) ? pc.Shown : closedAt;
                        }
                        pc.Input.Bat = new RawBat { Place = new V3(-1.8, -0.8, 0.2), Way = Level, IsValid = true };
                        pc.Input.Hand = new FreeHand
                        {
                            Palm = palm, Up = new V3(0, 0, -1), Speed = dt > 0.0 ? (palm - before) * (1.0 / dt) : default, IsTracked = true,
                            IsClosed = since < 0.06 || (isClosing && !isGrip && !isFar), IsGripping = isClosing && (isGrip || isFar),
                        };
                    },
                };
                game.OnFrame = (pc, _) =>
                {
                    bool isIn = pc == game.A && pc.Picture.IsBallHeld && !double.IsNaN(closedAt);
                    heldAt = isIn && double.IsNaN(heldAt) ? pc.Shown : heldAt;
                };
                game.Run(1.75);
                far += isFar ? 1 : 0;
                back += !isFar && heldAt - closedAt < 0.05 ? 1 : 0;
                missed += isFar && double.IsNaN(heldAt) ? 1 : 0;
                latest = isFar ? latest : Math.Max(latest, heldAt - closedAt);
            }
        }
        Check("tennis own ball: thrown on the table it is back when the hand closes near it, and not when that is well beside it",
            back == games - far && missed == far, $"{back} of {games - far} back, {latest * 1000:F0} ms at the latest; {missed} of {far} not");
    }

    /// <summary>In free play the hand may catch what the friend has struck. Then the ball is mine, on both PCs.</summary>
    private static void IsCaughtInFreePlay()
    {
        int caught = 0, agreed = 0, wentOn = 0, games = TableTennisTests.IsLong ? 60 : 12;
        for (int seed = 0; seed < games; seed++)
        {
            double at = double.NaN;
            bool isMine = false;
            int strokes = 0;
            var game = new TwoPcs(new Setting
            {
                Line = new LineKind { Ping = 0.02 + 0.02 * (seed % 5), Jitter = 0.003, Loss = 0.02 }, RateA = 72 + 18 * (seed % 4), RateB = 90, Apart = 50, Seed = seed,
                Rules = new MatchRules { Mode = PlayMode.Free, First = Side.B }, LevelA = RobotLevel.Club, LevelB = RobotLevel.Club,
            })
            {
                OnInput = pc =>
                {
                    if (pc.Me != Side.A || !double.IsNaN(at))
                    {
                        return;
                    }
                    Picture seen = pc.Picture;
                    bool isHis = pc.Match.Truth.LastHitter == Side.B && seen.HasBall && !seen.IsBallHeld;
                    bool isComing = isHis && seen.Ball.x < -0.9 && seen.BallSpeed.x < 0.0;
                    pc.Input.Bat = new RawBat { Place = new V3(-1.8, 1.4, 0.2), Way = Level, IsValid = true };
                    pc.Input.Hand = new FreeHand { Palm = isComing ? seen.Ball : new V3(-1.8, 0, 0.3), Up = new V3(0, 0, 1), IsTracked = true, IsGripping = isComing };
                },
            };
            game.OnFrame = (pc, other) =>
            {
                bool isTaken = pc.Picture.IsBallHeld && pc.News.Any(news => news.Kind == NewsKind.BallTaken);
                if (pc == game.A && double.IsNaN(at) && isTaken && pc.Match.Truth.Phase == Phase.Hold && game.Time > 11.0)
                {
                    at = game.Time;
                }
                IReferee his = pc.Match.Truth, mine = other.Match.Truth;
                bool isLater = game.Time > at + 0.3;
                isMine |= isLater && pc == game.B && his.Phase == Phase.Hold && his.Word == Side.A && mine.Word == Side.A;
                strokes += isLater && pc == game.A ? pc.News.Count(news => news.Kind == NewsKind.MyStroke) : 0;
            };
            game.Run(25.0);
            caught += double.IsNaN(at) ? 0 : 1;
            agreed += isMine ? 1 : 0;
            wentOn += strokes > 0 ? 1 : 0;
        }
        Check("tennis own ball: in free play the hand catches the friend's ball, both PCs say whose it is, and play goes on", caught == games && agreed == games && wentOn == games,
            $"{caught} caught, {agreed} agreed, {wentOn} went on, of {games}");
    }
}
