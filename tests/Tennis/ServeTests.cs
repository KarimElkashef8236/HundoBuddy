using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

/// <summary>
/// The toss, with hands that move as in design_toss.py: when the ball leaves the hand and how fast, that it is still there
/// when the bat comes, that it comes back when no bat comes, and what is wrong with a serve.
/// </summary>
internal static partial class ServeTests
{
    private static readonly V3 Still = new(0, 0, 0);

    public static void Run()
    {
        Throws();
        Shaky();
        Trigger();
        BatComes();
        ComesBack();
        OneController();
        Permission();
        Judged();
        Breaches();
        NoGarbage();
    }

    // The speed and the way of a hand that starts and stops softly, from 0 to 1.
    private static double SpeedAt(double x) => x <= 0 || x >= 1 ? 0 : 30 * x * x * (1 - x) * (1 - x);

    private static double WayAt(double x) => x <= 0 ? 0 : x >= 1 ? 1 : x * x * x * (10 - 15 * x + 6 * x * x);

    /// <summary>One player's free hand and bat, picture by picture.</summary>
    private sealed class Player
    {
        public readonly Serve Serve;
        public readonly Side Side;
        public FreeHand Hand;
        public BatPose Bat;
        public double Now = 1000, Frame;
        public bool Trigger;
        public readonly List<byte> Ends = new();
        public double Highest;

        public Player(ServeRules rules = ServeRules.Normal, Side side = Side.A, double rate = 90, HelpLevel help = HelpLevel.ALittle)
        {
            Serve = new Serve(rules, side, help);
            Side = side;
            Frame = 1 / rate;
            Hand = new FreeHand { Palm = Out(0.23, 0.2, -0.05), Up = new V3(0, 0, 1), IsTracked = true };
            Bat = new BatPose { Place = Out(0.5, -0.5, 0) };
            Serve.Allow(true);
        }

        /// <summary>A place behind the own end line.</summary>
        public V3 Out(double behind, double y, double z) => new(Sides.Sign(Side) * (Ball.HalfLength + behind), y, z);

        public void Picture()
        {
            Now += Frame;
            Serve.Step(Now, Hand, Bat, Trigger);
            Serve.Catch(Now, Hand, Bat);
            Highest = Math.Max(Highest, Serve.Ball.z);
            if (Serve.TakeEnd(out byte why))
            {
                Ends.Add(why);
            }
        }

        public void Wait(double seconds)
        {
            for (double end = Now + seconds; Now < end;)
            {
                Picture();
            }
        }

        private V3 _from;
        private double _start, _way, _seconds, _sideways;

        /// <summary>Lifts the hand, and stops when the ball has left it.</summary>
        public bool Lift(double way, double seconds, double sideways = 0)
        {
            _from = Hand.Palm;
            _start = Now;
            _way = way;
            _seconds = seconds;
            _sideways = sideways;
            while (Now - _start < seconds)
            {
                MoveOn(0);
                Picture();
                if (Serve.State == BallHand.Tossed)
                {
                    return true;
                }
            }
            Hand.Speed = Still;
            return false;
        }

        /// <summary>
        /// The hand where it is in the next picture. It goes on to the end of the lift after the ball has left it, so it is higher
        /// than the place where it threw, and only then sinks.
        /// </summary>
        public void MoveOn(double sink)
        {
            double time = Now + Frame - _start, after = Math.Max(0, time - _seconds);
            double speed = _way / _seconds * SpeedAt(time / _seconds), done = _way * WayAt(time / _seconds);
            Hand.Palm = new V3(_from.x, _from.y + _sideways * done, _from.z + done - sink * after);
            Hand.Speed = new V3(0, _sideways * speed, time < _seconds ? speed : -sink);
        }
    }

    private static void Throws()
    {
        var p = new Player();
        p.Picture();
        Check("tennis serve: the ball lies on the open hand", p.Serve.State == BallHand.InHand && Math.Abs(p.Serve.Ball.z - (p.Hand.Palm.z + 0.035)) < 1e-9);
        Check("tennis serve: a slow lift doesn't throw it", !p.Lift(0.30, 1.0) && p.Serve.State == BallHand.InHand && Math.Abs(p.Serve.Ball.z - 0.285) < 1e-9, $"{p.Serve.Ball.z:0.000}");
        Check("tennis serve: nor does lowering the hand fast", !p.Lift(-0.40, 0.3) && p.Serve.State == BallHand.InHand);

        double least = 9, most = 0;
        bool isAtHand = true;
        foreach (double rate in new[] { 36.0, 52, 72, 90, 120 })
        {
            foreach ((double way, double seconds) in new[] { (.18, .30), (.22, .30), (.30, .36), (.40, .42) })
            {
                p = new Player(rate: rate);
                p.Wait(0.1);
                bool isThrown = p.Lift(way, seconds);
                double share = isThrown ? p.Serve.Toss.Start.V.z / (1.875 * way / seconds) : 0;
                least = Math.Min(least, share);
                most = Math.Max(most, share);
                Launch start = p.Serve.Toss.Start;
                isAtHand &= start.W.Len == 0 && start.By == Side.A && start.Kind == HitKind.Toss && V3.Add(start.P, p.Hand.Palm, -1).Len < 0.0351 && p.Serve.TossZero == p.Now;
            }
        }
        Check("tennis serve: a flick throws it, 1.25 times as fast as the hand was at most", least > 1.25 * 0.93 && most <= 1.25 + 1e-9, $"{least:0.000} to {most:0.000}");
        Check("tennis serve: it leaves from the hand, without spin", isAtHand);

        p = new Player();
        p.Wait(0.1);
        p.Lift(0.22, 0.30, sideways: 0.6);
        V3 v = p.Serve.Toss.Start.V;
        Check("tennis serve: sideways it takes only half of the hand's speed", Math.Abs(v.y / v.z - 0.6 * 0.5 / 1.25) < 1e-9 && v.x == 0);

        bool isAlike = true;
        foreach (HelpLevel help in new[] { HelpLevel.Off, HelpLevel.ALittle, HelpLevel.ALot })
        {
            var one = new Player(help: help);
            one.Wait(0.1);
            one.Lift(0.22, 0.30, sideways: 0.6);
            isAlike &= (one.Serve.Toss.Start.V - v).Len < 1e-12;
        }
        Check("tennis serve: and that is the same whatever the help is", isAlike);

        p = new Player();
        p.Wait(0.1);
        p.Hand.Speed = new V3(0, 0, 60);
        p.Hand.Palm.z += 0.6;
        p.Picture();
        p.Hand.Speed = Still;
        p.Wait(0.03);
        Check("tennis serve: a hand that jumps doesn't throw it through the ceiling", p.Serve.State == BallHand.Tossed && p.Serve.Toss.Start.V.Len < 5.001, $"{p.Serve.Toss.Start.V.Len:0.00} m/s");

        p = new Player();
        p.Wait(0.1);
        p.Hand.Speed = new V3(0, 0, 1.4);
        p.Picture();
        p.Hand.IsTracked = false;
        p.Wait(0.05);
        p.Hand.IsTracked = true;
        p.Hand.Speed = Still;
        p.Wait(0.3);
        Check("tennis serve: a hand that was out of sight doesn't throw", p.Serve.State == BallHand.InHand);
    }

    private static void Trigger()
    {
        var p = new Player();
        p.Hand.IsClosed = true;
        p.Picture();
        bool isHeld = !p.Lift(0.30, 0.30);
        Check("tennis serve: a closed hand holds the ball, however it moves", isHeld && p.Serve.State == BallHand.InHand);

        p = new Player();
        p.Hand.IsClosed = true;
        p.Picture();
        p.Hand.Speed = new V3(0, 0, 1.2);
        p.Picture();
        p.Hand.Speed = new V3(0, 0, 1.0);
        p.Picture();
        p.Hand.IsClosed = false;
        p.Hand.Speed = new V3(0, 0, 0.6);
        p.Picture();
        Check("tennis serve: letting go of the trigger throws with the best of the last moments", p.Serve.State == BallHand.Tossed && Math.Abs(p.Serve.Toss.Start.V.z - 1.5) < 1e-9);

        p = new Player();
        p.Hand.IsClosed = true;
        p.Picture();
        p.Hand.Speed = new V3(0, 0, 1.2);
        p.Picture();
        p.Hand.Speed = new V3(0, 0, 0.1);
        p.Wait(0.1);
        p.Hand.IsClosed = false;
        p.Picture();
        Check("tennis serve: but only of the last moments", p.Serve.State == BallHand.Tossed && p.Serve.Toss.Start.V.z == 0);
        p.Hand.Speed = Still;
        p.Wait(0.1);
        Check("tennis serve: a ball that is let go over the open hand lies in it again", p.Serve.State == BallHand.InHand && p.Ends.Count == 1 && p.Ends[0] == 0);

        p = new Player();
        p.Hand.IsClosed = true;
        p.Hand.Up = new V3(0, 0, -1);
        p.Wait(0.1);
        p.Hand.IsClosed = false;
        p.Wait(0.25);
        Check("tennis serve: from a hand that looks down it falls", p.Serve.State == BallHand.Tossed && p.Serve.Ball.z < -0.2, $"{p.Serve.Ball.z:0.00}");

        p = new Player();
        p.Hand.IsClosed = true;
        p.Serve.Allow(false);
        p.Wait(0.1);
        p.Serve.Allow(true);
        p.Hand.IsClosed = false;
        p.Wait(0.1);
        Check("tennis serve: a trigger that was held before the ball came throws nothing", p.Serve.State == BallHand.InHand && p.Ends.Count == 0);
    }

    /// <summary>design_toss.py: the bat comes while the hand stays close below the ball's way.</summary>
    private static void BatComes()
    {
        var rnd = new Random(2);
        int count = TableTennisTests.IsLong ? 600 : 120;
        int aboveTaken = 0, above = 0, stay = 0, stayTaken = 0, sunk = 0, sunkTaken = 0, notCaught = 0;
        foreach (double rate in new[] { 52.0, 90 })
        {
            foreach ((double way, double seconds) in new[] { (.18, .30), (.22, .30), (.30, .36), (.40, .42) })
            {
                foreach (double sink in new[] { 0, .3 })
                {
                    int taken = 0, all = 0;
                    for (int k = 0; k < count; k++)
                    {
                        double height = -.15 + .21 * rnd.NextDouble(), peak = 2 + 4 * rnd.NextDouble();
                        double swing = .16 + .16 * rnd.NextDouble(), share = .45 + .25 * rnd.NextDouble();
                        var p = new Player(rate: rate) { Now = 1000 + rnd.NextDouble() };
                        p.Wait(.05);
                        if (!p.Lift(way, seconds))
                        {
                            continue;
                        }
                        // When the ball will be at that height on its way down.
                        V3 start = p.Serve.Toss.Start.P;
                        double hit = 0;
                        V3 there, speed;
                        do
                        {
                            hit += .002;
                            p.Serve.Toss.At(hit, out there, out speed, out _);
                        }
                        while (speed.z >= 0 || there.z > start.z + height);
                        all++;
                        hit += p.Serve.TossZero;
                        double palm = 0;
                        while (p.Now + p.Frame < hit && p.Serve.State == BallHand.Tossed)
                        {
                            double next = p.Now + p.Frame, into = share + (next - hit) / swing;
                            double length = peak * swing / 1.875, off = length * (WayAt(share) - WayAt(into));
                            p.Bat.Place = new V3(there.x - off, there.y, there.z);
                            p.Bat.Speed = new V3(peak / 1.875 * SpeedAt(into), 0, 0);
                            p.MoveOn(sink);
                            palm = p.Hand.Palm.z;
                            p.Picture();
                        }
                        bool isGone = p.Serve.State != BallHand.Tossed;
                        taken += isGone ? 1 : 0;
                        if (there.z > palm + .045)
                        {
                            above++;
                            aboveTaken += isGone ? 1 : 0;
                        }
                    }
                    stay += sink == 0 ? all : 0;
                    stayTaken += sink == 0 ? taken : 0;
                    sunk += sink > 0 ? all : 0;
                    sunkTaken += sink > 0 ? taken : 0;
                }
                for (int k = 0; k < count / 10; k++)
                {
                    var p = new Player(rate: rate) { Now = 1000 + rnd.NextDouble() };
                    p.Wait(.05);
                    p.Lift(way, seconds);
                    for (double end = p.Now + 1.2; p.Now < end && p.Serve.State == BallHand.Tossed;)
                    {
                        p.MoveOn(0);
                        p.Picture();
                    }
                    notCaught += p.Serve.State == BallHand.InHand && p.Ends.Count == 1 && p.Ends[0] == 0 ? 0 : 1;
                }
            }
        }
        Check("tennis serve: a ball that is struck above the hand is never taken away before", aboveTaken == 0 && above > count, $"{aboveTaken} of {above}");
        // The design's model gives 24 to 33 % and 0 to 4 %. Those are balls below the hand, where a real one would hold them, too.
        Check("tennis serve: a hand that stays takes as few as in the model", stay == 8 * count && 100 * stayTaken <= 33 * stay, $"{100.0 * stayTaken / stay:0.0} %");
        Check("tennis serve: and one that sinks hardly any", sunk == 8 * count && 100 * sunkTaken <= 4 * sunk, $"{100.0 * sunkTaken / sunk:0.0} %");
        Check("tennis serve: without a swing it is always caught", notCaught == 0, $"{notCaught}");

        // Thrown high, the ball falls 14 cm from one picture to the next, past everything that is close to the palm.
        notCaught = 0;
        for (int k = 0; k < 40; k++)
        {
            var p = new Player(rate: 25);
            p.Wait(.1);
            p.Hand.Speed = new V3(0, 0, 2.8);
            p.Hand.Palm.z += 2.8 / 25;
            p.Picture();
            p.Hand.Speed = Still;
            p.Picture();
            p.Hand.Palm = p.Out(.23, .2, -.05 + .003 * k);
            p.Wait(1.2);
            notCaught += p.Serve.State == BallHand.InHand && p.Ends.Count == 1 && p.Ends[0] == 0 ? 0 : 1;
        }
        Check("tennis serve: nor does it fall through the hand between two pictures", notCaught == 0, $"{notCaught} of 40");
    }

    private static void ComesBack()
    {
        foreach (ServeRules rules in new[] { ServeRules.Easy, ServeRules.Normal, ServeRules.Strict })
        {
            var p = new Player(rules);
            p.Wait(.1);
            p.Lift(.22, .30);
            p.Hand.Palm = p.Out(.8, .6, -.1); // The hand goes away, the ball falls to the floor.
            p.Hand.Speed = Still;
            double thrown = p.Now;
            while (p.Ends.Count == 0 && p.Now < thrown + 3)
            {
                p.Picture();
            }
            double fell = p.Now;
            bool isOnFloor = p.Serve.State == BallHand.Tossed && p.Serve.Ball.z < -.65;
            while (p.Serve.State == BallHand.Tossed && p.Now < fell + 3)
            {
                p.Picture();
            }
            Check($"tennis serve: a missed ball falls down and comes back, {rules}", isOnFloor && p.Ends.Count == 1 && p.Ends[0] == (rules == ServeRules.Strict ? 14 : 20)
                && Math.Abs(p.Now - fell - .6) < .03 && p.Serve.State == BallHand.InHand, $"{p.Now - fell:0.00} s, {string.Join(",", p.Ends)}");
        }

        var slipped = new Player(ServeRules.Strict);
        slipped.Hand.IsClosed = true;
        slipped.Wait(.1);
        slipped.Hand.IsClosed = false;
        slipped.Hand.Speed = new V3(0, 2, 0); // Pulled away from under it.
        slipped.Picture();
        slipped.Hand.Palm = slipped.Out(.8, .6, -.1);
        slipped.Hand.Speed = Still;
        slipped.Wait(1);
        Check("tennis serve: a ball that only slips out of the hand is none, even in strict rules, and comes back", slipped.Ends.Count == 0, string.Join(",", slipped.Ends));

        var table = new Player();
        table.Hand.Palm = new V3(-1.2, .2, .1); // Over the table.
        table.Wait(.1);
        table.Lift(.22, .30);
        table.Hand.Palm = table.Out(.8, .6, -.1);
        table.Hand.Speed = Still;
        table.Wait(.55);
        bool isTold = table.Ends.Count == 1 && table.Ends[0] == 20 && table.Serve.State == BallHand.Tossed;
        table.Serve.Toss.At(.6, out V3 ball, out V3 speed, out _);
        byte why = table.Serve.Breach(new Contact { BallTime = .6, Ball = ball, BallSpeed = speed });
        Check("tennis serve: a ball that has bounced can't be served any more", isTold && why == 20, $"{why}");
    }

    private static void OneController()
    {
        foreach (Side side in new[] { Side.A, Side.B })
        {
            var p = new Player(ServeRules.Strict, side);
            p.Hand = default;
            p.Bat.Place = p.Out(.25, -.1, .05);
            p.Wait(1.9);
            bool isEmpty = p.Serve.State == BallHand.None;
            p.Wait(.2);
            V3 ball = p.Serve.Ball;
            double ahead = (ball.x - p.Bat.Place.x) * -Sides.Sign(side);
            bool isFloating = p.Serve.State == BallHand.InHand && Math.Abs(ahead - .18) < 1e-9 && ball.y == p.Bat.Place.y && ball.z == p.Bat.Place.z;
            p.Highest = -9;
            p.Trigger = true;
            p.Picture();
            bool isThrown = p.Serve.State == BallHand.Tossed;
            p.Serve.Toss.At(.35, out V3 at, out V3 speed, out _);
            byte why = p.Serve.Breach(new Contact { BallTime = .35, Ball = at, BallSpeed = speed });
            p.Serve.Catch(p.Now, p.Hand, p.Bat);
            p.Wait(3);
            Check($"tennis serve: with one controller the ball floats in front of the bat, {side}", isEmpty && isFloating);
            Check($"tennis serve: and the bat hand's trigger throws it up, once, {side}", isThrown && why == 0 && Math.Abs(p.Highest - ball.z - .175) < .01
                && p.Ends.Count == 1 && p.Serve.State == BallHand.InHand, $"{p.Highest - ball.z:0.000} m, {why}");
            p.Trigger = false;
            p.Serve.Struck();
            p.Now += 8; // A rally, in which nobody asks where the hand is.
            p.Picture();
            Check($"tennis serve: at the next serve it floats at once, {side}", p.Serve.State == BallHand.InHand && V3.Add(p.Serve.Ball, p.Bat.Place, -1).Len < .181);
        }

        var lost = new Player();
        lost.Wait(.1);
        V3 last = lost.Serve.Ball;
        lost.Hand.IsTracked = false;
        lost.Trigger = true;
        lost.Wait(1);
        Check("tennis serve: a hand that is out of sight for a moment keeps the ball", lost.Serve.State == BallHand.InHand && lost.Serve.Ball.Equals(last));
        lost.Hand.IsTracked = true;
        lost.Now += 8;
        lost.Hand.IsTracked = false;
        lost.Picture();
        lost.Wait(1);
        Check("tennis serve: also right after a rally", lost.Serve.State == BallHand.InHand && lost.Serve.Ball.Equals(last));
    }

    private static void Permission()
    {
        var p = new Player();
        p.Wait(.1);
        p.Serve.Allow(false);
        bool isGone = p.Serve.State == BallHand.None;
        p.Wait(.1);
        Check("tennis serve: no ball for whoever may not serve", isGone && p.Serve.State == BallHand.None);
        p.Serve.Allow(true);
        p.Picture();
        p.Lift(.22, .30);
        p.Hand.Speed = Still;
        p.Serve.Allow(false);
        p.Picture();
        bool isThere = p.Serve.State == BallHand.Tossed;
        p.Wait(1.2);
        Check("tennis serve: a ball in the air stays there when the friend isn't ready any more", isThere && p.Serve.State == BallHand.None && p.Ends.Count == 0);

        p.Serve.Allow(true);
        p.Picture();
        p.Hand.Palm = p.Out(.23, .2, -.05);
        p.Lift(.22, .30);
        p.Serve.Breach(new Contact { BallTime = .3 });
        p.Serve.Catch(p.Now, p.Hand, p.Bat);
        p.Serve.Allow(false);
        Check("tennis serve: also one that a bat has let through", p.Serve.State == BallHand.Tossed);
        p.Serve.Breach(new Contact { BallTime = .3 });
        p.Serve.Allow(false);
        Check("tennis serve: but one that was struck is gone", p.Serve.State == BallHand.None);
        p.Serve.Allow(true);
        p.Picture();
        bool isBack = p.Serve.State == BallHand.InHand;
        p.Hand.Palm = p.Out(.23, .2, -.05);
        p.Lift(.22, .30);
        p.Serve.Struck();
        Check("tennis serve: and the hit alone says so, too", isBack && p.Serve.State == BallHand.None && p.Ends.Count == 0);
    }

    private static void Judged()
    {
        // Rules, rise, lean, upwards, inside, below, and what is wrong. Each limit from both sides.
        var cases = new (ServeRules, double, double, double, double, double, byte)[]
        {
            (ServeRules.Easy, 0, 90, 5, 60, 60, 0),
            (ServeRules.Normal, 10, 45, .3, 10, 5, 0), (ServeRules.Strict, 15, 20, 0, 0, 0, 0),
            (ServeRules.Normal, 9.9, 0, -1, -20, -20, 15), (ServeRules.Strict, 14.9, 0, -1, -20, -20, 15),
            (ServeRules.Normal, 20, 45.1, -1, -20, -20, 16), (ServeRules.Strict, 20, 20.1, -1, -20, -20, 16),
            (ServeRules.Normal, 20, 0, .31, -20, -20, 17), (ServeRules.Strict, 20, 0, .01, -20, -20, 17),
            (ServeRules.Normal, 20, 0, -1, 10.1, -20, 18), (ServeRules.Strict, 20, 0, -1, .1, -20, 18),
            (ServeRules.Normal, 20, 0, -1, -20, 5.1, 19), (ServeRules.Strict, 20, 0, -1, -20, .1, 19),
            (ServeRules.Normal, 5, 50, 1, 20, 20, 15), (ServeRules.Normal, 20, 50, 1, 20, 20, 16), (ServeRules.Normal, 20, 0, 1, 20, 20, 17),
            (ServeRules.Normal, 20, 0, 0, 20, 20, 18),
        };
        string wrong = string.Join("; ", cases.Select(c => (c, got: Serve.Judge(c.Item1, c.Item2, c.Item3, c.Item4, c.Item5, c.Item6)))
            .Where(x => x.got != x.c.Item7).Select(x => $"{x.c}: {x.got}"));
        Check("tennis serve: the limits of all three sets of rules", wrong.Length == 0, wrong);
    }

    private static void Breaches()
    {
        foreach (Side side in new[] { Side.A, Side.B })
        {
            byte Of(ServeRules rules, double handSpeed, double lean, double behind, double z, double speed)
            {
                var p = new Player(rules, side);
                p.Wait(.1);
                p.Hand.IsClosed = true;
                p.Picture();
                p.Hand.IsClosed = false;
                p.Hand.Speed = new V3(0, lean * handSpeed, handSpeed);
                p.Picture();
                return p.Serve.Breach(new Contact { BallTime = .3, Ball = p.Out(behind, 0, z), BallSpeed = new V3(0, 0, speed) });
            }
            byte[] normal = { Of(ServeRules.Normal, 1.4, 0, .2, .1, -1), Of(ServeRules.Normal, 1.0, 0, .2, .1, -1), Of(ServeRules.Normal, 1.4, 3, .2, .1, -1),
                Of(ServeRules.Normal, 1.4, 0, .2, .1, .4), Of(ServeRules.Normal, 1.4, 0, -.11, .1, -1), Of(ServeRules.Normal, 1.4, 0, -.09, .1, -1),
                Of(ServeRules.Normal, 1.4, 0, .2, -.06, -1), Of(ServeRules.Normal, 1.4, 0, .2, -.04, -1) };
            byte[] strict = { Of(ServeRules.Strict, 1.5, 0, .01, .01, -1), Of(ServeRules.Strict, 1.3, 0, .2, .1, -1), Of(ServeRules.Strict, 1.5, .6, .2, .1, -1),
                Of(ServeRules.Strict, 1.5, 0, .2, .1, .1), Of(ServeRules.Strict, 1.5, 0, -.01, .1, -1), Of(ServeRules.Strict, 1.5, 0, .2, -.01, -1) };
            Check($"tennis serve: what is wrong with a real one, {side}", normal.SequenceEqual(new byte[] { 0, 15, 16, 17, 18, 0, 19, 0 })
                && strict.SequenceEqual(new byte[] { 0, 15, 16, 17, 18, 19 }), $"{string.Join(",", normal)} and {string.Join(",", strict)}");
        }
    }

    private static void NoGarbage()
    {
        AppDomain.MonitoringIsEnabled = true;
        var p = new Player();
        p.Wait(1);
        long before = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
        for (int i = 0; i < 20; i++)
        {
            p.Hand.Palm = p.Out(.23, .2, -.05);
            p.Lift(.22, .30);
            p.Hand.Speed = Still;
            p.Wait(1.5);
        }
        long used = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - before;
        Check("tennis serve: no garbage in play", used < 20000 && p.Ends.Count == 20, $"{used} bytes, {p.Ends.Count} tosses");
    }
}
