using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

/// <summary>What hides the delay: the ball that flies away, the gap at a friend's strike, his clock and his bat.</summary>
internal static partial class SlideTests
{
    public static void Run()
    {
        Middles();
        Outgoing();
        OutgoingOddities();
        AsTried();
        Clocks();
        LateHits();
        Gap();
        FriendsBat();
        Pulled();
    }

    private static double Gauss(Random random) => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());

    private static double Uniform(Random random, double low, double high) => low + (high - low) * random.NextDouble();

    private static void Middles()
    {
        var random = new Random(5);
        var middle = new Middle(20);
        var all = new List<double>();
        bool ok = middle.Value == 0;
        for (int i = 0; i < 2000; i++)
        {
            double value = random.Next(0, 30) / 7.0;
            middle.Add(value);
            all.Add(value);
            double[] last = all.Skip(Math.Max(0, all.Count - 20)).OrderBy(x => x).ToArray();
            ok &= middle.Count == last.Length && Math.Abs(middle.Value - (last[last.Length / 2] + last[(last.Length - 1) / 2]) / 2) < 1e-12;
        }
        middle.Add(double.NaN);
        Check("tennis slide: the middle of the last 20, against sorting", ok && !double.IsNaN(middle.Value));
    }

    private static void Outgoing()
    {
        var random = new Random(7);
        double worstBack = 0, worstStep = 0, slowest = 1, fastest = 0, worstLock = 0, worstWay = 0, worstRate = 0;
        int notLocked = 0, balls = 0;
        for (int i = 0; i < 4000; i++)
        {
            double hit = Uniform(random, 0, 1e5), trip = Uniform(random, 0.01, 0.2), meet = Uniform(random, 0.1, 0.9);
            var ball = new OutgoingBall();
            ball.Start(hit, trip, meet, true);
            double truth = hit + trip * Uniform(random, 0.7, 1.4), corrected = truth + Uniform(random, 0, 0.03);
            double before = 0, last = hit, rateBefore = 1;
            bool isCorrected = random.Next(4) == 0; // some are never corrected
            bool never = isCorrected, wasLocked = false;
            balls++;
            double frame = 1.0 / random.Next(36, 121);
            for (double t = hit + Uniform(random, 0, frame); t < hit + 3; t += frame)
            {
                if (!isCorrected && t >= corrected)
                {
                    isCorrected = true;
                    ball.Correct(truth, t);
                    ball.Correct(truth + 1, t); // a second time changes nothing
                }
                double time = ball.BallTime(t);
                worstBack = Math.Max(worstBack, before - time);
                worstStep = Math.Max(worstStep, time - before - (t - last));
                if (!ball.IsLocked)
                {
                    slowest = Math.Min(slowest, ball.Rate);
                    fastest = Math.Max(fastest, ball.Rate);
                    worstRate = Math.Max(worstRate, Math.Abs(ball.Rate - rateBefore) / (t - last + 1e-9));
                }
                else
                {
                    worstLock = Math.Max(worstLock, Math.Abs(ball.Rate - 1));
                    worstWay = Math.Max(worstWay, Math.Abs(time - (t - (never ? hit + trip : truth))) > 0.004 ? 1 : 0);
                }
                wasLocked |= ball.IsLocked;
                rateBefore = ball.Rate;
                before = time;
                last = t;
            }
            notLocked += wasLocked ? 0 : 1;
        }
        Check("tennis slide: the ball that flies away never goes back and never jumps ahead", worstBack <= 0 && worstStep < 1e-9, $"{worstBack:E1} {worstStep:E1}");
        Check("tennis slide: its speed stays between 0.60 and 1 and is exactly 1 in the friend's time", slowest >= 0.6 - 1e-12 && fastest <= 1 && worstLock == 0,
            $"{slowest:F3} to {fastest:F3}");
        Check("tennis slide: every ball gets into the friend's time, within 4 ms", notLocked == 0 && worstWay == 0, $"{notLocked} of {balls}");
        Check("tennis slide: the speed changes softly", worstRate < 0.4 / 0.03 + 1, $"{worstRate:F1} a second");
    }

    private static void OutgoingOddities()
    {
        var ball = new OutgoingBall();
        ball.Start(10, 0.09, 0.4, false);
        bool real = true;
        ball.Correct(10.2, 10.2);
        for (double t = 10; t < 12; t += 0.01)
        {
            real &= Math.Abs(ball.BallTime(t) - (t - 10)) < 1e-12 && ball.Rate == 1;
        }
        Check("tennis slide: a ball he can't strike flies at real speed", real && Math.Abs(ball.ShownAt(0.3) - 10.3) < 1e-12);

        ball.Start(10, 0.09, 0.4, true);
        ball.BallTime(10.03);
        Check("tennis slide: the ball leaves the bat as hard as it was struck", ball.Rate == 1 && Math.Abs(ball.BallTime(10.06) - 0.06) < 1e-12);

        bool ahead = true;
        foreach (double time in new[] { 0.01, 0.05, 0.1, 0.2, 0.35, 0.5, 0.9 })
        {
            ahead &= Math.Abs(ball.BallTime(ball.ShownAt(time)) - time) < 1e-9;
        }
        ball.BallTime(10.03);
        Check("tennis slide: when a bounce will be shown can be told ahead, and asking changes nothing", ahead && Math.Abs(ball.BallTime(10.06) - 0.06) < 1e-12);

        ball.Start(10, 0.2, 0.4, true);
        double mine = ball.BallTime(10.05);
        ball.Correct(9.98, 10.05);
        Check("tennis slide: when his ball is ahead of mine, mine doesn't jump there", Math.Abs(ball.BallTime(10.05) - mine) < 1e-12 && ball.IsLocked
            && Math.Abs(ball.BallTime(10.15) - mine - 0.1) < 1e-12);

        bool odd = true;
        foreach (double trip in new[] { double.NaN, -1, 0, 5 })
        {
            foreach (double meet in new[] { double.NaN, -1, 0, 3 })
            {
                ball.Start(10, trip, meet, true);
                ball.Correct(double.NaN, 10.01);
                double before = 0;
                for (double t = 10; t < 14; t += 0.01)
                {
                    double now = ball.BallTime(t);
                    odd &= now >= before && now - before < 0.0101;
                    before = now;
                }
            }
        }
        Check("tennis slide: odd numbers for the line and the meeting do no harm", odd);
        Check("tennis slide: where both should agree", OutgoingBall.MeetTime(0.3, 0.5) == 0.46 && Math.Abs(OutgoingBall.MeetTime(0.3, 0.31) - 0.32) < 1e-12);
    }

    /// <summary>The model that the numbers of the design come from, played again with the real classes.</summary>
    private static void AsTried()
    {
        int count = TableTennisTests.IsLong ? 3000 : 260, cells = 0;
        string worst = "", trips = "";
        foreach (string line in TableTennisTests.Data("fit.txt").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] words = line.Trim().Split(' ');
            double[] v = words.Select(w => double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ? x : 0).ToArray();
            var play = new LinePlay(v[0] / 1000, (int)v[1], words[2], v[3] / 1000, cells);
            play.Run(count);
            cells++;
            double few = TableTennisTests.IsLong ? 1 : 1.6; // fewer balls, less certain numbers
            if (Math.Abs(play.Trip - v[4]) > 5)
            {
                trips += $" {words[0]}/{words[1]}/{words[2]}: {play.Trip:F0} for {v[4]:F0} ms";
            }
            if (Math.Abs(play.Slowest - v[5]) > 0.03 * few || play.MeanGap > v[6] * (1 + 0.2 * few) + 0.8 || play.WideGap > v[7] * (1 + 0.2 * few) + 1.2)
            {
                worst += $" {words[0]}/{words[1]}/{words[2]}: x{play.Slowest:F2} {play.MeanGap:F1}/{play.WideGap:F1} for x{v[5]:F2} {v[6]:F1}/{v[7]:F1}";
            }
        }
        Check("tennis slide: over a real line as slow and as close as in the model, 30 kinds of balls", cells == 30 && worst.Length == 0, worst);
        Check("tennis slide: the way there and back is measured as in the model", trips.Length == 0, trips);
    }

    /// <summary>One kind of stroke, again and again, between two PCs with clocks and frames of their own.</summary>
    private sealed class LinePlay
    {
        private readonly Random _random;
        private readonly double _ping, _frame, _jitter = 0.0016, _loss = 0.02, _lands, _usual, _speed;

        public LinePlay(double ping, int fps, string name, double usual, int seed)
        {
            _random = new Random(seed);
            _ping = ping;
            _frame = 1.0 / fps;
            _usual = usual;
            (_lands, _speed) = name switch { "smash" => (0.10, 14.0), "loop" => (0.15, 9.0), "drive" => (0.21, 7.0), "rally" => (0.32, 5.0), _ => (0.50, 3.0) };
        }

        public double Apart = 0.04, Drift;
        public double Trip, Slowest, MeanGap, WideGap;
        public readonly FriendTime Friend = new();

        private double Way() => _ping / 2 + Uniform(_random, 0, 0.015) - _jitter * Math.Log(1 - _random.NextDouble());

        private double His(double mine) => mine * (1 + Drift) + Apart;

        private double Deliver(double sent)
        {
            double best = double.MaxValue;
            for (int copy = -1; copy < 6; copy++)
            {
                if (_random.NextDouble() > _loss)
                {
                    best = Math.Min(best, sent + Math.Max(copy, 0) * _frame + Way());
                }
            }
            return best;
        }

        public void Run(int balls)
        {
            double guess = 2 * (_ping / 2 + 0.0075 + _jitter + _frame / 2), now = 5, hisFrame = 5 + _random.NextDouble() * _frame, nextSend = 0;
            var packets = new List<(double At, StreamHead Head)>();
            var gaps = new List<double>();
            var trips = new List<double>();
            var slow = new List<double>();
            var ball = new OutgoingBall();
            for (int k = 0; k < balls; k++)
            {
                byte n = Codec.NumberOf(k + 1);
                double hit = now - _random.NextDouble() * _frame, arrives = Deliver(now), meet = OutgoingBall.MeetTime(_lands, _usual);
                double contactTime = Math.Max(_lands + 0.02, Math.Min(_usual + 0.25, _usual + 0.04 * Gauss(_random)));
                double begin = double.NaN, back = double.MaxValue, slowest = 1;
                bool seen = false;
                ball.Start(hit, guess, meet, true);
                for (double stop = now + 1.2; ; now += _frame)
                {
                    for (; hisFrame <= now; hisFrame += _frame * Uniform(_random, 0.92, 1.12))
                    {
                        if (double.IsNaN(begin) && hisFrame >= arrives)
                        {
                            begin = hisFrame - Math.Min(0.040, (Math.Ceiling(hit / _frame) * _frame - hit) % _frame);
                        }
                        if (back == double.MaxValue && !double.IsNaN(begin) && hisFrame >= begin + contactTime)
                        {
                            back = Deliver(hisFrame);
                        }
                        if (hisFrame >= nextSend)
                        {
                            nextSend = hisFrame + 1 / 60.0 - 0.001;
                            if (_random.NextDouble() > _loss)
                            {
                                bool flies = !double.IsNaN(begin);
                                packets.Add((hisFrame + Way(), new StreamHead
                                {
                                    Stamp = Codec.StampOf(His(hisFrame)), N = flies ? n : (byte)0, BallAge = flies ? hisFrame - begin : 4,
                                }));
                            }
                        }
                    }
                    for (int i = 0; i < packets.Count; i++)
                    {
                        if (packets[i].At <= now)
                        {
                            Friend.Take(now, packets[i].Head, default);
                            packets.RemoveAt(i--);
                        }
                    }
                    if (!seen && Friend.TryBallStart(n, out double start))
                    {
                        seen = true;
                        trips.Add(start - hit);
                        guess = 0.8 * guess + 0.2 * (start - hit);
                        ball.Correct(start, now);
                    }
                    double time = ball.BallTime(now);
                    slowest = Math.Min(slowest, ball.Rate);
                    if (now >= back)
                    {
                        back = double.MaxValue;
                        Friend.TryBallStart(n, out start);
                        double struck = start + contactTime;
                        gaps.Add(Math.Abs(time - (contactTime + Math.Min(0.040, Math.Max(0, now - struck)))) * _speed * 100);
                        slow.Add(slowest);
                        begin = double.NegativeInfinity; // has struck
                        stop = now + 0.3;
                        break;
                    }
                    if (now > stop + 2)
                    {
                        break;
                    }
                }
                now += _frame;
            }
            gaps.Sort();
            slow.Sort();
            Trip = trips.Average() * 1000;
            Slowest = slow[slow.Count / 2];
            MeanGap = gaps.Average();
            WideGap = gaps[(int)(0.95 * gaps.Count)];
        }
    }

    private static void Clocks()
    {
        string wrong = "";
        // Both clocks together, an hour apart, running apart, and his counter turning in the middle of the match.
        foreach ((double apart, double drift) in new[] { (0.0, 0.0), (0.04, 0.0), (3600.0, 1e-4), (-3.0, -1e-4), ((Codec.StampMask + 1) / 4000.0 - 60, 1e-4) })
        {
            var play = new LinePlay(0.060, 90, "rally", 0.5, 3) { Apart = apart, Drift = drift };
            play.Run(TableTennisTests.IsLong ? 1500 : 200);
            if (Math.Abs(play.Trip - 87) > 5 || play.MeanGap > 2.5 || play.Slowest < 0.75)
            {
                wrong += $" {apart}: {play.Trip:F0} ms, {play.MeanGap:F1} cm, x{play.Slowest:F2}";
            }
        }
        Check("tennis slide: clocks an hour apart, running apart and turning over change nothing", wrong.Length == 0, wrong);

        var friend = new FriendTime();
        double Shown(int i) => 100 + i / 60.0;
        StreamHead Head(double his, byte n = 0, double age = 4) => new() { Stamp = Codec.StampOf(his), N = n, BallAge = age };
        bool none = !friend.HasOffset && friend.Mine(77, 5) == 5 && friend.Lateness(77, 5) == 0 && !friend.TryBallStart(3, out _) && !friend.TryHitLateness(3, 1, out _)
            && !friend.TryPose(5, out _, out bool fresh) && !fresh;
        Check("tennis slide: without a packet from him nothing is known, and nothing breaks", none);
        for (int i = 0; i < 40; i++)
        {
            friend.Take(Shown(i), Head(500 + i / 60.0), default);
            friend.Take(Shown(i) + 0.3, Head(500 + i / 60.0), default);          // twice
            friend.Take(Shown(i) + 0.3, Head(500 + (i - 3) / 60.0), default);    // an old one
        }
        Check("tennis slide: packets that come twice or too late change nothing", Math.Abs(friend.Mine(Codec.StampOf(500.5), 0) - 100.5) < 0.001);
        Check("tennis slide: a late packet is known as late", Math.Abs(friend.Lateness(Codec.StampOf(500.5), 100.62) - 0.12) < 0.001);
        for (int i = 0; i < 40; i++)
        {
            friend.Take(Shown(200 + i), Head(3 + i / 60.0), default);
        }
        Check("tennis slide: his game started anew, with a new clock", Math.Abs(friend.Mine(Codec.StampOf(3.5), 0) - Shown(230)) < 0.001);
    }

    private static void LateHits()
    {
        var random = new Random(11);
        var friend = new FriendTime();
        double worst = 0, now = 0;
        int known = 0;
        bool stays = true, first = false;
        double usual = 0.045;
        byte n = 0;
        for (int ball = 0; ball < 300; ball++)
        {
            n = Codec.NumberOf(ball + 1);
            double late = ball == 0 ? 0.3 : ball % 9 == 5 ? Uniform(random, 0.05, 0.9) : 0;
            double hisStart = now, shown = now + usual + late + Uniform(random, 0, 0.004);
            for (int i = 0; i < 60; i++, now += 1 / 60.0)
            {
                // The stream comes through at its usual time, only the hit was held up.
                friend.Take(now + usual + Uniform(random, 0, 0.004), new StreamHead { Stamp = Codec.StampOf(now + 77), N = now - hisStart < 0.7 ? n : (byte)0, BallAge = now - hisStart }, default);
                if (friend.TryHitLateness(n, shown, out double got))
                {
                    if (i < 2)
                    {
                        known++;
                        worst = Math.Max(worst, Math.Abs(got - late));
                        first |= ball == 0 && Math.Abs(got - late) < 0.02;
                    }
                    friend.TryHitLateness(n, shown, out double again);
                    stays &= got == again;
                }
            }
        }
        Check("tennis slide: how late a hit came is known with the next packet, to 12 ms", known >= 300 && worst < 0.012 && stays, $"{worst * 1000:F1} ms");
        Check("tennis slide: also for the very first one", first);
    }

    private static void Gap()
    {
        var gap = new GapBlend();
        gap.Start(5, new V3(1, 0.3, 0.2), new V3(0.8, 0.2, 0.2));
        V3 Way(double t) => new(0.8 + (t - 5) * -8, 0.2, 0.2);
        V3 begin = gap.Add(5, Way(5)), before = begin;
        double worst = 0;
        for (double t = 5; t < 5.2; t += 0.001)
        {
            V3 now = gap.Add(t, Way(t));
            V3 step = V3.Add(V3.Add(now, before, -1), V3.Add(Way(t), Way(t - 0.001), -1), t > 5 ? -1 : 0);
            worst = Math.Max(worst, t > 5 ? step.Len : 0);
            before = now;
        }
        V3 after = gap.Add(5.07, Way(5.07));
        Check("tennis slide: the new ball starts where the old one was and is on its way after 70 ms", Math.Abs(begin.x - 1) < 1e-12 && Math.Abs(begin.y - 0.3) < 1e-12
            && after.x == Way(5.07).x && after.y == 0.2);
        Check("tennis slide: it gets there without a jump", worst < 0.0052, $"{worst * 1000:F1} mm in a millisecond");
        gap.Start(5, new V3(1, 0.7, 0.2), new V3(0.8, 0, 0.2));
        V3 far = gap.Add(5, Way(5));
        gap.Start(5, new V3(double.NaN, 0, 0), new V3(0.8, 0, 0.2));
        V3 broken = gap.Add(5, Way(5));
        Check("tennis slide: a gap of more than 60 cm isn't hidden", far.x == 0.8 && far.y == 0.2 && broken.x == 0.8);
    }
}
