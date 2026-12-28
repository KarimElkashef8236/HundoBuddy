using System;
using System.Linq;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase;
using PlayMode = HundoBuddy.Tennis.PlayMode;

/// <summary>The bat goes to the other hand when somebody wants that, and never by itself.</summary>
internal static class OtherHandTests
{
    public static void Run()
    {
        Takes();
        TakesNothing();
        Remembers();
        BallStays();
        InAMatch();
        BallInHandWaits();
    }

    /// <summary>One free hand that comes to a handle, picture by picture.</summary>
    private sealed class Visitor
    {
        public readonly OtherHandTake Hand = new();
        public Func<double, double> Away = _ => 0.05, Speed = _ => 0.1;
        public Func<double, bool> IsClosed = _ => false, IsSeen = _ => true, MayTake = _ => true;
        public double Rate = 90, Shakes;
        public int Taken, Ticks;
        public double TakenAt = double.NaN;

        /// <summary>It was far away before, and open.</summary>
        public Visitor() => Hand.Restart();

        public Visitor Play(double seconds, int seed = 1)
        {
            var random = new Random(seed);
            for (int i = 0; i < 5; i++)
            {
                Hand.Step(-1 + i / Rate, 1f, 0f, false, true);
            }
            for (double time = 0; time < seconds; time += 1 / Rate)
            {
                bool isSeen = IsSeen(time);
                double away = Away(time) + Shakes * (2 * random.NextDouble() - 1);
                HandWish wish = Hand.Step(time, isSeen ? (float)away : float.NaN, (float)Speed(time), isSeen && IsClosed(time), MayTake(time));
                Taken += wish == HandWish.Takes ? 1 : 0;
                Ticks += wish == HandWish.InReach ? 1 : 0;
                TakenAt = wish == HandWish.Takes && double.IsNaN(TakenAt) ? time : TakenAt;
            }
            return this;
        }
    }

    // Comes within 0.12 m after half a second and stays at 0.06 m.
    private static double Comes(double time) => Math.Max(0.06, 0.12 + (0.5 - time) * 0.8);

    private static void Takes()
    {
        int all = 0, once = 0, ticked = 0;
        double latest = 0;
        foreach (double rate in new[] { 30.0, 45, 72, 90, 120 })
        {
            foreach (double closes in new[] { 0.32, 0.4, 0.5, 0.6, 1.0, 3.0 })
            {
                Visitor one = new Visitor { Rate = rate, Shakes = 0.01, Away = Comes, Speed = _ => 0.6, IsClosed = time => time >= closes }.Play(6, (int)rate);
                all++;
                once += one.Taken == 1 ? 1 : 0;
                ticked += closes < 0.7 || one.Ticks == 1 ? 1 : 0;
                latest = Math.Max(latest, one.TakenAt - Math.Max(closes, 0.5));
            }
        }
        Check("tennis, other hand: it takes the bat once, a little early or late, shaking, at 30 pictures a second", once == all, $"{once} of {all}");
        Check("tennis, other hand: and feels before that it is in reach", ticked == all, $"{ticked} of {all}");
        Check("tennis, other hand: it takes it soon after it has closed", latest < 0.25, $"{latest:0.00} s");
    }

    private static void TakesNothing()
    {
        int Count(Visitor one) => one.Play(6).Taken;
        Check("tennis, other hand: not when it came with a fist", Count(new Visitor { Away = Comes, IsClosed = _ => true }) == 0);
        Check("tennis, other hand: not from 10 cm further away", Count(new Visitor { Away = _ => 0.22, Shakes = 0.03, IsClosed = time => time > 1 }) == 0);
        Check("tennis, other hand: not with a short squeeze", Count(new Visitor { IsClosed = time => time % 1 is > 0.5 and < 0.6 }) == 0);
        Check("tennis, other hand: not in a stroke with both hands", Count(new Visitor { Speed = _ => 3, IsClosed = time => time > 1 }) == 0);
        Check("tennis, other hand: not while it does something else", Count(new Visitor { IsClosed = time => time > 1, MayTake = _ => false }) == 0);
        Check("tennis, other hand: not when a closed hand was out of sight for a moment",
            Count(new Visitor { Away = Comes, IsClosed = _ => true, IsSeen = time => time % 1 > 0.3 }) == 0);

        // The hands have changed: the one that gave the bat away holds on, opens, closes again, all without going away.
        var gave = new Visitor { IsClosed = time => time % 1 < 0.6 };
        gave.Play(0.01);
        gave.Hand.Restart();
        int back = 0;
        for (double time = 0; time < 5; time += 1 / 72.0)
        {
            back += gave.Hand.Step(time, 0.07f, 0.1f, time % 1 < 0.6, true) == HandWish.Takes ? 1 : 0;
        }
        Check("tennis, other hand: the hand that has given it away doesn't take it back without going away", back == 0, $"{back} times");
        int ticks = new Visitor { Away = _ => 0.12, Shakes = 0.015 }.Play(20).Ticks;
        Check("tennis, other hand: one that stays at the edge isn't told again and again", ticks == 1, $"{ticks} times");
    }

    private static void Remembers()
    {
        Check("tennis, other hand: at first the hand that takes the bat has it", PlayingHand.For(0, true, PlayHand.TheOneThatTakesIt) == 0
            && PlayingHand.For(1, true, PlayHand.TheOneThatTakesIt) == 1);
        Check("tennis, other hand: later the one that you chose", PlayingHand.For(1, true, PlayHand.Left) == 0 && PlayingHand.For(0, true, PlayHand.Right) == 1);
        Check("tennis, other hand: but never one without a controller", PlayingHand.For(1, false, PlayHand.Left) == 1 && PlayingHand.For(0, false, PlayHand.Right) == 0);
    }

    /// <summary>The ball is in the hand that had the bat. That hand was closed a moment ago, and moved.</summary>
    private static void BallStays()
    {
        int thrown = 0, all = 0, served = 0;
        foreach (double rate in new[] { 30.0, 72, 90 })
        {
            foreach (bool wasClosed in new[] { false, true })
            {
                var serve = new Serve(ServeRules.Normal, Side.A, HelpLevel.ALittle);
                serve.Allow(true);
                var bat = new BatPose { Place = new V3(-1.8, -0.4, 0.1) };
                double now = 100;
                var hand = new FreeHand { Palm = new V3(-1.6, 0.2, 0.1), Up = new V3(0, 0, 1), IsTracked = true, IsClosed = wasClosed };
                void Pictures(int count)
                {
                    for (int i = 0; i < count; i++)
                    {
                        now += 1 / rate;
                        serve.Step(now, hand, bat, false);
                        serve.Catch(now, hand, bat);
                    }
                }
                Pictures(20);
                hand.Speed = new V3(0, 0, 1.5);
                Pictures(1);
                serve.OtherHand();
                hand.Palm = new V3(-1.6, -0.2, 0.1); // The hand on the other side, open.
                hand.Speed = default;
                hand.IsClosed = false;
                Pictures(20);
                all++;
                thrown += serve.State == BallHand.InHand ? 0 : 1;
                hand.IsClosed = true;
                hand.Up = new V3(0, 0, -1);
                Pictures(5);
                hand.IsClosed = false;
                Pictures(2);
                served += serve.State == BallHand.Tossed ? 1 : 0;
            }
        }
        Check("tennis, other hand: the ball stays in the free hand when the bat changes hands", thrown == 0, $"{thrown} of {all} were thrown");
        Check("tennis, other hand: and that hand can let go of it afterwards", served == all, $"{served} of {all}");

        var own = new Serve(ServeRules.Normal, Side.A, HelpLevel.ALittle);
        own.Allow(true);
        own.Lay(new Contact { IsRed = true }, default);
        bool wasOnBat = own.IsOnBat;
        own.OtherHand();
        Check("tennis, other hand: a ball that lies on the bat comes into the hand", wasOnBat && !own.IsOnBat && own.State == BallHand.InHand);
    }

    /// <summary>Two robots play, and one of them changes hands after each rally. The match goes on, and the friend sees it.</summary>
    private static void InAMatch()
    {
        int changes = 0, late = 0, points = 0;
        for (int seed = 1; seed <= 3; seed++)
        {
            bool isLeft = false, wasDead = true;
            double changedAt = double.NegativeInfinity;
            var game = new TwoPcs(new Setting
            {
                Line = new LineKind { Ping = 0.06, Jitter = 0.004, Loss = 0.01 }, RateA = 72, RateB = 90, Apart = 50, Seed = seed,
                Rules = new MatchRules { Mode = PlayMode.Match, BestOf = 3, First = Side.A, ChangeEnds = true },
                LevelA = RobotLevel.Club, LevelB = RobotLevel.Club,
            });
            game.OnInput = pc =>
            {
                if (pc.Me != Side.A)
                {
                    return;
                }
                bool isDead = !TennisPages.IsRally(pc.Match.Truth.Phase) && !pc.Match.IsTossing;
                if (isDead && !wasDead)
                {
                    isLeft = !isLeft;
                    changedAt = game.Time;
                    changes++;
                    pc.Input.IsNewPath = true;
                }
                wasDead = isDead;
                pc.Input.IsLeft = isLeft;
            };
            game.OnFrame = (pc, _) => late += pc == game.B && game.Time - changedAt > 1.0 && pc.Picture.IsFriendLeft != isLeft ? 1 : 0;
            game.Run(120);
            var score = game.A.Match.Truth.Score;
            points += score.A + score.B + 11 * (score.GamesA + score.GamesB);
        }
        Check("tennis, other hand: a match goes on while somebody changes hands after every rally", changes > 20 && points > 30, $"{changes} changes, {points} points");
        Check("tennis, other hand: and the friend sees the bat in the other hand", late == 0, $"{late} pictures were wrong");
    }

    /// <summary>The hand that had the cue may still have its trigger pulled, right over a ball.</summary>
    private static void BallInHandWaits()
    {
        var hand = new BallInHand();
        TablePlan table = TablePlan.Of(TableSize.Pool8);
        var scene = new CueScene { Table = table };
        PoolPlaces.Rack(PoolGame.EightBall, table, 15, 3, scene.Layout);
        var over = new V3(scene.Layout.XOf(PoolBalls.Cue), scene.Layout.YOf(PoolBalls.Cue), table.Radius + 0.02);
        var input = new CueInput { Seconds = 1 / 72.0, IsReady = true, IsBridgeSeen = true, Bridge = over };
        bool Holds(bool isPulled)
        {
            input.IsPlantHeld = isPulled;
            hand.Step(input, scene, CueBallHand.Anywhere, false, out _, out _);
            return hand.IsHeld;
        }
        Holds(false);
        hand.Drop();
        bool isAtOnce = Holds(true) || Holds(true), isOpen = Holds(false);
        Check("pool, other hand: a trigger that was pulled before the change takes no ball, and the next pull does", !isAtOnce && !isOpen && Holds(true));
    }
}
