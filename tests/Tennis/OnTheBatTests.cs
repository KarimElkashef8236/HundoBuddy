using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using PlayMode = HundoBuddy.Tennis.PlayMode; // Other parts of the game have one, too.

/// <summary>
/// The first thing that anybody does with a bat in the hand: bounce the ball on it. The ball may never fall through the bat,
/// however low it hops, wherever one stands.
/// </summary>
internal static class OnTheBatTests
{
    /// <summary>
    /// Lets the ball fall on the bat, goes after it with the bat, a tenth of a second late and with a hand that isn't quite
    /// calm, and tilts the bat so that the ball comes back to where it began.
    /// </summary>
    private sealed class Person
    {
        private const double HoldsFor = 1.0, Late = 0.1, Steer = 0.3, MostTilt = 0.2, Unrest = Math.PI / 180.0;

        private readonly V3 _home;
        private readonly double _lift, _drop;
        private readonly Random _random;
        private V3 _tremble, _tilt;
        private RawBat _seen;
        private double _last = double.NaN, _start;
        private bool _hasLetGo; // The hand is gone in the next picture, or it would catch the ball at once.

        /// <param name="home">Where the blade is.</param>
        /// <param name="lift">m/s, how fast the bat goes up to meet the ball.</param>
        /// <param name="drop">Metres, from where the ball falls the first time.</param>
        public Person(V3 home, double lift, double drop, int seed)
        {
            _home = Bat = home;
            _lift = lift;
            _drop = drop;
            _random = new Random(seed);
        }

        public V3 Bat;

        /// <summary>The controller is lost for 60 ms again and again.</summary>
        public bool Blinks;

        public void Step(in Picture seen, double shown, ref FrameInput input)
        {
            _start = double.IsNaN(_last) ? shown : _start;
            double dt = double.IsNaN(_last) ? 0.01 : shown - _last;
            _last = shown;
            V3 ball = seen.Ball, speed = seen.BallSpeed, tilt = default;
            bool isMeeting = false;
            if (seen.HasBall && !seen.IsBallHeld)
            {
                double above = ball.z - _home.z - Swing.Reach, due = (speed.z + Math.Sqrt(speed.z * speed.z + 19.62 * Math.Max(0.0, above))) / 9.81;
                double part = 1.0 - Math.Exp(-dt / Late), ahead = Math.Min(due, 0.25);
                Bat.x += (ball.x + speed.x * ahead - Bat.x) * part;
                Bat.y += (ball.y + speed.y * ahead - Bat.y) * part;
                isMeeting = due < 0.06 || speed.z > 0.0 && above < 0.02;
                tilt = new V3(Steer * (speed.y + ball.y - _home.y), -Steer * (speed.x + ball.x - _home.x), 0);
                tilt *= Math.Min(1.0, MostTilt / Math.Max(1e-9, tilt.Len));
            }
            Bat.z += dt * (isMeeting ? _lift : (_home.z - Bat.z) / 0.08);
            _tilt = V3.Add(_tilt, tilt - _tilt, dt / Late);
            _tremble = V3.Add(_tremble * (1.0 - dt / 0.3), new V3(Arm.Normal(_random), Arm.Normal(_random), 0), Unrest * Math.Sqrt(2.0 * dt / 0.3));
            input.Bat = new RawBat { Place = Bat, Way = Rot.FromVector(_tilt + _tremble).After(Rot.FromVector(new V3(0, -Math.PI / 2, 0))), IsValid = true };
            if (Blinks && shown % 0.7 < 0.06)
            {
                input.Bat = _seen;
                input.Bat.IsValid = false;
            }
            _seen = input.Bat;
            input.Hand = new FreeHand
            {
                Palm = Bat + (_hasLetGo ? new V3(0, 1.0, -0.6) : new V3(0, 0, _drop + Swing.Reach - TennisNumbers.PalmToBall)),
                Up = new V3(0, 0, 1), IsTracked = true, IsClosed = shown < _start + HoldsFor,
            };
            _hasLetGo = !input.Hand.IsClosed;
            input.IsReady = true;
        }
    }

    public static void Run()
    {
        InTheWarmUp();
        AtTheMachine();
    }

    private static void InTheWarmUp()
    {
        const double Seconds = 8.0;
        int games = 0, lost = 0, through = 0, fewest = 999, elsewhere = 0, places = 0, atRest = 0;
        string worst = "";
        FieldInfo mine = Places("_myPlaces"), his = Places("_hisPlaces");
        foreach (V3 home in new[] { new V3(-1.9, 0.2, 0.2), new V3(-1.0, -0.3, 0.3), new V3(-0.7, 1.2, 0.1) }) // Behind the table, over it and beside it.
        {
            foreach (double lift in new[] { 0.0, 0.08, 0.25 })
            {
                foreach (double drop in new[] { 0.05, 0.10, 0.25 })
                {
                    games++;
                    var game = new TwoPcs(new Setting
                    {
                        Line = new LineKind { Ping = 0.06, Jitter = 0.0016 }, RateA = games % 2 == 0 ? 72 : 90, RateB = 90, Apart = 123.4, Seed = games,
                        Rules = new MatchRules { Mode = PlayMode.Free, First = Side.A }, LevelA = RobotLevel.Club, LevelB = RobotLevel.Club,
                    });
                    var person = new Person(home, lift, drop, games) { Blinks = games % 3 == 0 };
                    int hits = 0, lying = 0;
                    bool isLost = false, isThrough = false;
                    game.OnInput = pc =>
                    {
                        if (pc == game.A)
                        {
                            person.Step(pc.Picture, pc.Shown, ref pc.Input);
                        }
                        else
                        {
                            pc.Input.Bat.Place = new V3(3.4, 2.6, 0);
                        }
                    };
                    game.OnFrame = (pc, _) =>
                    {
                        V3 off = pc.Picture.Ball - person.Bat;
                        if (pc != game.A)
                        {
                            // The friend sees it as well, some way above the bat.
                            elsewhere += hits > 3 && !isLost && !(pc.Picture.HasBall && off.z > -0.02 && off.z < 0.5 && Math.Abs(off.x) + Math.Abs(off.y) < 0.4) ? 1 : 0;
                            return;
                        }
                        hits += pc.News.Count(news => news.Kind == NewsKind.MyStroke);
                        lying += hits > 0 && pc.Picture.IsBallHeld ? 1 : 0;
                        if (!isLost && hits > 0 && off.z < -0.02)
                        {
                            isLost = true;
                            isThrough = Math.Abs(off.x) < 0.07 && Math.Abs(off.y) < 0.07;
                        }
                    };
                    game.Run(Seconds + 1.0, () => isLost);
                    lost += isLost ? 1 : 0;
                    through += isThrough ? 1 : 0;
                    // On a bat that is only held it comes to rest, as it does on a real one.
                    atRest += lift == 0.0 && lying > 45 ? 1 : 0;
                    worst = lift > 0.0 && hits < fewest ? $"lifted with {lift} m/s from {drop * 100:F0} cm at {home.x}, {home.y}" : worst;
                    fewest = lift > 0.0 ? Math.Min(fewest, hits) : fewest;
                    places += ((Middle)mine.GetValue(game.A.Match)).Count + ((Middle)his.GetValue(game.B.Match)).Count;
                }
            }
        }
        Check("tennis on the bat: in the warm-up the ball bounces on one's own bat for as long as one likes", lost == 0 && fewest >= 14,
            $"{lost} of {games} lost, {through} of them through the bat; at least {fewest} hits in {Seconds:F0} s, {worst}");
        Check("tennis on the bat: when the bat is only held, it comes to rest there", atRest == 9, $"{atRest} of 9");
        Check("tennis on the bat: and the friend sees it there", elsewhere == 0, $"{elsewhere} pictures");
        Check("tennis on the bat: where one does that says nothing about where one strikes a ball that comes", places == 0, $"{places}");
    }

    private static FieldInfo Places(string name) => typeof(TennisMatch).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);

    /// <summary>A flat bat stops the ball that comes and stays below it until the next one is thrown.</summary>
    private static void AtTheMachine()
    {
        const double Frame = 1.0 / 90.0, Height = 0.15, Longer = 12.0;
        var machine = new Machine(MachineProgram.Easy, Side.A, HelpLevel.Off, BatKind.AllRound, 1);
        var hits = new List<int>();
        int hitsNow = 0;
        double shown = 10.0, lastBall = double.NaN, lastHit = 0.0, tipped = 0.0, hopped = 0.0;
        RawBat seenBat = default;
        while (!(shown > lastBall + Longer))
        {
            shown += Frame;
            // Then somebody opens the menu and nothing new is thrown, so the last ball hops lower and lower and lies down.
            lastBall = double.IsNaN(lastBall) && machine.Fed == 8 ? shown : lastBall;
            Picture seen = machine.Picture;
            V3 next = V3.Add(seen.Ball, seen.BallSpeed, Frame);
            bool isMine = seen.HasBall && !seen.IsBallHeld && (hitsNow > 0 || seen.Ball.x < -1.2 && seen.BallSpeed.z < 0.0);
            bool isLost = shown > lastBall + 2.0 && shown % 0.7 < 0.06;
            // While a ball lies on the bat no other comes. So it is tipped off, but not the last one.
            hopped = Math.Abs(seen.Ball.z - Height - Swing.Reach) < 0.0001 ? hopped : shown;
            tipped = double.IsNaN(lastBall) && shown > hopped + 0.1 ? shown : tipped;
            seenBat = isLost ? seenBat : new RawBat
            {
                Place = isMine && shown >= tipped + 0.3 ? new V3(next.x, next.y, Height) : new V3(-1.8, 0, -0.5),
                Way = Rot.FromVector(new V3(shown < tipped + 0.3 ? 1.5 : 0.0, 0, 0)).After(Rot.FromVector(new V3(0, -Math.PI / 2, 0))),
            };
            seenBat.IsValid = !isLost;
            machine.Frame(new FrameInput { Now = shown, Shown = shown, Rate = 90, IsReady = double.IsNaN(lastBall), Bat = seenBat });
            while (machine.TryNews(out News news))
            {
                hitsNow += news.Kind == NewsKind.MyStroke ? 1 : 0;
                lastHit = news.Kind == NewsKind.MyStroke ? news.At : lastHit;
                if (news.Kind == NewsKind.FriendStroke && machine.Fed > 1)
                {
                    hits.Add(hitsNow);
                    hitsNow = 0;
                }
            }
        }
        Check("tennis on the bat: a ball of the machine can be struck again and again", hits.Min() >= 4, string.Join(", ", hits));
        double above = machine.Picture.Ball.z - Height;
        Check("tennis on the bat: the last one comes to rest and stays, also when the controller is lost for a moment", hitsNow < 30 && Math.Abs(above - Swing.Reach) < 0.001,
            $"{hitsNow} hits, the last one {shown - lastHit:F1} s before the end, {above * 1000:F0} mm above the middle of the blade");
    }
}
