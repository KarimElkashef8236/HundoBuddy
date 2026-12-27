using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

using PlayMode = HundoBuddy.Tennis.PlayMode; // Other parts of the game have one, too.

/// <summary>The ball comes to rest on a bat, lies and rolls there, and leaves it only when a real one would.</summary>
internal static partial class LyingTests
{
    /// <summary>The red side up.</summary>
    private static readonly Rot Level = Rot.FromVector(new V3(0, -Math.PI / 2, 0));

    public static void Run()
    {
        ComesToRest();
        Balances();
        StaysOnAMovingBat();
        IsThrownUp();
        LeavesSoftly();
        LeavesTheMachineSoftly();
        TurnedOver();
        Lost();
        WaitsForTheMachine();
        IsHeard();
        TremblingIsTold();
    }

    private static int Many(int usual) => TableTennisTests.IsLong ? usual * 10 : usual;

    /// <summary>Free play. A does what the test wants, B stands beside the table and looks on.</summary>
    private static TwoPcs Pair(double rate, int seed, Action<TwoPcs.Pc> a) => new(new Setting
    {
        Line = new LineKind { Ping = 0.06, Jitter = 0.0016 }, RateA = rate, RateB = 90, Apart = 123.4, Seed = seed,
        Rules = new MatchRules { Mode = PlayMode.Free, First = Side.A }, LevelA = RobotLevel.Club, LevelB = RobotLevel.Club,
    })
    {
        OnInput = pc =>
        {
            if (pc.Me == Side.A)
            {
                a(pc);
            }
            else
            {
                pc.Input.Bat.Place = new V3(3.4, 2.6, 0);
                pc.Input.Hand = new FreeHand { Palm = new V3(3.4, 2.0, 0), Up = new V3(0, 0, 1), IsTracked = true };
            }
        },
    };

    /// <summary>The hand holds the ball so high above the bat, lets go of it after a second, and goes away.</summary>
    private static FreeHand Dropping(V3 bat, double height, double since) => new FreeHand
    {
        Palm = since < 1.05 ? bat + new V3(0, 0, height + Swing.Reach + TennisNumbers.PalmToBall) : bat + new V3(0, 1.0, 0),
        Up = new V3(0, 0, -1), IsTracked = true, IsClosed = since < 1.0,
    };

    private static void ComesToRest()
    {
        var home = new V3(-1.9, 0.2, 0.2);
        int games = 0, atRest = 0, higher = 0, sunk = 0, apart = 0;
        double deepest = 0.0;
        double latest = 0.0;
        string tops = "";
        foreach (double rate in new[] { 60.0, 72.0, 90.0, 120.0, 144.0 })
        {
            foreach (bool isShaky in new[] { false, true })
            {
                // Seed 27: hops so small that the ball is back a moment after the last one.
                foreach (int seed in Enumerable.Range(0, Many(4)).Union(new[] { 27 }))
                {
                    games++;
                    var hand = new ShakyBat(new Random(seed), rate);
                    bool hasFallen = false; // It rolled off the bat of somebody who only stands there.
                    double start = double.NaN, rest = double.NaN, top = double.MaxValue, highest = 0.0;
                    V3 bat = home, seenBall = default;
                    var all = new List<double>();
                    TwoPcs game = Pair(rate, seed, pc =>
                    {
                        start = double.IsNaN(start) ? pc.Shown : start;
                        // Whoever holds the bat follows the ball a little, or his own trembling lets it hop away.
                        double part = isShaky ? 1.0 - Math.Exp(-1.0 / rate / 0.25) : 0.0;
                        bat = pc.Shown > start + 1.0 && pc.Picture.HasBall ? new V3(bat.x + (seenBall.x - bat.x) * part, bat.y + (seenBall.y - bat.y) * part, home.z) : bat;
                        V3 there = bat;
                        var wanted = new BatPose { Place = there, Way = Level };
                        pc.Input.Bat = isShaky ? hand.Seen(_ => wanted, pc.Shown) : new RawBat { Place = there, Way = Level, IsValid = true };
                        pc.Input.Hand = Dropping(home, 0.30, pc.Shown - start);
                    });
                    game.OnFrame = (pc, other) =>
                    {
                        Picture now = pc.Picture;
                        if (pc != game.A)
                        {
                            V3 onHis = now.FriendBat.Way.Back().Turn(now.Ball - now.FriendBat.Place);
                            apart += !hasFallen && !double.IsNaN(rest) && other.Shown > rest + 0.3 && !(now.HasBall && Math.Abs(onHis.x - Swing.Reach) < 0.002) ? 1 : 0;
                            return;
                        }
                        seenBall = now.Ball;
                        hasFallen |= !double.IsNaN(rest) && !now.IsBallHeld;
                        if (pc.Shown < start + 1.05 || hasFallen)
                        {
                            return;
                        }
                        V3 on = now.MyBat.Way.Back().Turn(now.Ball - now.MyBat.Place);
                        deepest = Swing.IsWithin(on.y, on.z, 0.0) ? Math.Max(deepest, Swing.Reach - on.x) : deepest;
                        sunk += on.x < Swing.Reach - 0.004 && Swing.IsWithin(on.y, on.z, 0.0) ? 1 : 0;
                        highest = Math.Max(highest, on.x - Swing.Reach);
                        if (pc.News.Any(news => news.Kind == NewsKind.MyStroke))
                        {
                            if (all.Count > 0 || highest < 0.31)
                            {
                                all.Add(highest);
                            }
                            higher += !isShaky && highest > top + 0.0005 ? 1 : 0; // A hand that sways lifts it a little now and then.
                            top = highest;
                            highest = 0.0;
                        }
                        rest = double.IsNaN(rest) && now.IsBallHeld ? pc.Shown : rest;
                    };
                    game.Run(8.0);
                    atRest += rest - start - 1.0 < 5.0 && (isShaky || game.A.Picture.IsBallHeld) ? 1 : 0;
                    latest = Math.Max(latest, rest - start - 1.0);
                    tops = rate == 90.0 && !isShaky && seed == 0 ? string.Join(", ", all.Skip(1).Select(one => $"{one * 100:F1}")) : tops;
                }
            }
        }
        Check("tennis lying: a ball that falls 30 cm on a held bat hops lower each time and is at rest within 5 s", atRest == games && higher == 0,
            $"{atRest} of {games}, the last one after {latest:F1} s, {higher} hops higher than the one before; {tops} cm");
        Check("tennis lying: it never sinks into the blade", sunk == 0, $"{sunk} pictures, {deepest * 1000:F1} mm at most");
        Check("tennis lying: and the friend sees it on the bat", apart == 0, $"{apart} pictures");
    }

    /// <summary>
    /// Somebody who tries: sees the ball and the bat, answers after a while, and knows what his own tilting does in the
    /// meantime. For 30 s.
    /// </summary>
    private static void Balances()
    {
        double Held(double delay, HelpLevel help, out double leaves)
        {
            const double Rate = 90.0, Dt = 1.0 / Rate, Lasts = 30.0, W = 3.0, Most = 0.2, Roll = 0.6 * Ball.G;
            int held = 0, tries = Many(30), left = 0;
            int lag = (int)Math.Round(delay * Rate);
            for (int i = 0; i < tries; i++)
            {
                var random = new Random(i + 1);
                var hand = new ShakyBat(random, Rate);
                var ball = new OnBat(help);
                var seen = new List<(V3 On, V3 Tilt)>();
                V3 tilt = default, before = default, wants = default;
                double now = 0.0, end = Lasts;
                BatPose Wanted(double t)
                {
                    V3 part = V3.Add(before, tilt - before, Math.Max(0.0, Math.Min(1.0, 1.0 + (t - now) / Dt)));
                    return new BatPose { Place = new V3(-1.6, 0, 0.3), Way = Rot.FromVector(part).After(Level) };
                }
                for (int k = -40; k < Lasts * Rate; k++)
                {
                    now = k * Dt;
                    RawBat raw = hand.Seen(Wanted, now);
                    var bat = new BatPose { Place = raw.Place, Way = raw.Way };
                    ball.See(now, bat, true);
                    if (k < 0)
                    {
                        continue;
                    }
                    if (k == 0)
                    {
                        // Up to 2 cm beside the middle.
                        ball.Lay(new Contact { IsRed = true, Across = Between(random, -0.02, 0.02), Along = Between(random, -0.02, 0.02) }, default);
                    }
                    if (ball.Step(out Launch free))
                    {
                        if (ball.HasRolledOff)
                        {
                            end = now;
                            break;
                        }
                        left++;
                        V3 on = bat.Way.Back().Turn(free.P - bat.Place);
                        ball.Lay(new Contact { IsRed = true, Across = on.y, Along = on.z }, default);
                    }
                    V3 off = ball.Ball - bat.Place;
                    seen.Add((new V3(off.x, off.y, 0), wants));
                    if (seen.Count > lag + 9)
                    {
                        int then = seen.Count - 1 - lag;
                        V3 speed = (seen[then].On - seen[then - 8].On) * (1.0 / (8 * Dt)), place = seen[then].On;
                        for (int m = then; m < seen.Count; m++)
                        {
                            speed += new V3(seen[m].Tilt.y, -seen[m].Tilt.x, 0) * (Roll * Dt);
                            place = V3.Add(place, speed, Dt);
                        }
                        V3 pull = (place * (W * W) + speed * (1.6 * W)) * (-1.0 / Roll);
                        wants = new V3(Math.Max(-Most, Math.Min(Most, -pull.y)), Math.Max(-Most, Math.Min(Most, pull.x)), 0);
                    }
                    before = tilt;
                    tilt = V3.Add(tilt, wants - tilt, 1.0 - Math.Exp(-Dt / 0.07));
                }
                held += end >= Lasts ? 1 : 0;
            }
            leaves = left / (tries * Lasts / 60.0);
            return (double)held / tries;
        }
        double quick = Held(0.2, HelpLevel.ALittle, out double leaves), slow = Held(0.3, HelpLevel.ALittle, out _), helped = Held(0.3, HelpLevel.ALot, out _);
        Check("tennis lying: whoever tries can balance the ball for 30 s", quick >= 0.95 && slow >= 0.95 && helped >= 0.95 && leaves < 0.3,
            $"{quick:P0} with 0.2 s of delay, {slow:P0} with 0.3 s, {helped:P0} with a lot of help; hops by itself {leaves:F2} times a minute");
    }

    /// <summary>Lays the ball on the bat of A, and then does with the bat what the test wants.</summary>
    /// <param name="after">Seconds until then.</param>
    private static TwoPcs Laid(
        double rate, int seed, bool isShaky, V3 home, Func<double, BatPose> then, double after, Action<TwoPcs.Pc, double> look, Action<TwoPcs.Pc, double> change = null)
    {
        var hand = new ShakyBat(new Random(seed), rate);
        double start = double.NaN;
        TwoPcs game = Pair(rate, seed, pc =>
        {
            start = double.IsNaN(start) ? pc.Shown : start;
            double since = pc.Shown - start;
            BatPose Wanted(double t) => then(Math.Max(0.0, t - start - after));
            BatPose exact = Wanted(pc.Shown);
            pc.Input.Bat = isShaky ? hand.Seen(Wanted, pc.Shown) : new RawBat { Place = exact.Place, Way = exact.Way, IsValid = true };
            pc.Input.Hand = Dropping(home, 0.02, since);
            change?.Invoke(pc, since - after);
        });
        game.OnFrame = (pc, _) =>
        {
            if (pc == game.A)
            {
                look(pc, pc.Shown - start - after);
            }
        };
        return game;
    }

    private static void StaysOnAMovingBat()
    {
        var home = new V3(-1.8, 0.1, 0.3);
        int left = 0, games = 0, laid = 0;
        for (int seed = 0; seed < Many(12); seed++)
        {
            games++;
            var random = new Random(seed);
            // Up and down, or to and fro with the bat tilted as a waiter does it. Less than 5 m/s2.
            double turns = 2.0 * Math.PI * Between(random, 0.4, 1.6), size = 4.0 / (turns * turns), aside = seed % 2 == 0 ? 0.0 : Between(random, 0.5, 1.0);
            BatPose Move(double t)
            {
                double Swung(double at)
                {
                    double u = Math.Max(0.0, Math.Min(1.0, 0.5 * at));
                    return Math.Sin(turns * at) * size * u * u * (3.0 - 2.0 * u);
                }
                V3 way = new V3(aside, 0, Math.Sqrt(1.0 - aside * aside));
                double pull = (Swung(t + 0.01) - 2.0 * Swung(t) + Swung(t - 0.01)) * 1e4, lean = Math.Atan2(pull * way.x, Ball.G + pull * way.z);
                return new BatPose { Place = home + way * Swung(t), Way = Rot.FromVector(new V3(0, lean, 0)).After(Level) };
            }
            bool isOn = false, hasLeft = false, hasRolled = false;
            Laid(72 + 12 * (seed % 5), seed, false, home, Move, 2.5, (pc, since) =>
            {
                isOn |= since < 0.0 && pc.Picture.IsBallHeld;
                V3 on = pc.Picture.MyBat.Way.Back().Turn(pc.Picture.Ball - pc.Picture.MyBat.Place);
                hasRolled |= pc.Picture.IsBallHeld && !Swing.IsWithin(on.y, on.z, -0.004); // Nobody balances it here.
                hasLeft |= since > 0.0 && !pc.Picture.IsBallHeld && !hasRolled;
            }).Run(8.0);
            laid += isOn ? 1 : 0;
            left += hasLeft ? 1 : 0;
        }
        Check("tennis lying: it stays on a bat that is moved about with less than 5 m/s2", left == 0 && laid == games, $"lost in {left} of {games}, lay in {laid}");
    }

    /// <summary>The bat goes up and stops. The ball flies on, as high as its speed says.</summary>
    private static void IsThrownUp()
    {
        var home = new V3(-1.8, 0.1, 0.1);
        double worst = 0.0;
        int back = 0, games = 0;
        string story = "";
        foreach (double speed in new[] { 1.2, 1.8, 2.4 })
        {
            foreach (double rate in new[] { 72.0, 90.0, 120.0 })
            {
                games++;
                // As an arm does it: from standing to its fastest and back to standing in a quarter of a second.
                const double Lasts = 0.24;
                double Height(double t)
                {
                    double u = Math.Min(t, Lasts);
                    return 0.5 * speed * (u - Lasts / (2.0 * Math.PI) * Math.Sin(2.0 * Math.PI * u / Lasts));
                }
                double top = 0.0;
                bool isBack = false;
                Laid(rate, games, false, home, t => new BatPose { Place = home + new V3(0, 0, Height(t)), Way = Level }, 2.5, (pc, since) =>
                {
                    top = since > 0.1 && !pc.Picture.IsBallHeld ? Math.Max(top, pc.Picture.Ball.z) : top;
                    isBack |= since > 0.5 && pc.News.Any(news => news.Kind == NewsKind.MyStroke);
                }).Run(5.0);
                double real = 0.0;
                for (double t = 0.0; t < Lasts; t += 0.001)
                {
                    double then = (Height(t + 1e-4) - Height(t)) * 1e4;
                    real = Math.Max(real, home.z + Swing.Reach + Height(t) + then * then / (2.0 * Ball.G)); // It leaves at the best moment.
                }
                worst = Math.Max(worst, Math.Abs(top - real) / (real - home.z));
                back += isBack ? 1 : 0;
                story += rate == 90.0 ? $"{speed} m/s: {(top - home.z) * 100:F0} cm for {(real - home.z) * 100:F0}; " : "";
            }
        }
        Check("tennis lying: thrown up with the bat it flies as high as a real one, and the bat has it again", worst < 0.05 && back == games, $"{story}off by {worst:P0} at most");
    }

    /// <summary>
    /// A ball that is thrown from the bat was drawn a centimetre further on when it left. So each step from one picture to
    /// the next has to be about as long as the ones before and after it.
    /// </summary>
    private static void LeavesSoftly()
    {
        // As an arm does it: from standing to its fastest and back to standing in that time.
        double Height(double t, double speed, double lasts)
        {
            double u = Math.Min(t, lasts);
            return 0.5 * speed * (u - lasts / (2.0 * Math.PI) * Math.Sin(2.0 * Math.PI * u / lasts));
        }
        var home = new V3(-1.8, 0.1, 0.1);
        foreach (bool isShaky in new[] { false, true })
        {
            var speeds = new[] { 1.0, 1.5, 2.5 };
            var worst = new double[speeds.Length];
            int games = 0, lay = 0, left = 0;
            string story = "";
            for (int k = 0; k < speeds.Length; k++)
            {
                foreach (double rate in new[] { 72.0, 90.0, 120.0 })
                {
                    for (int seed = 0; seed < Many(3); seed++)
                    {
                        games++;
                        double speed = speeds[k];
                        var heights = new List<double>();
                        int first = -1, last = int.MaxValue;
                        bool didLie = false;
                        Laid(rate, seed, isShaky, home, t => new BatPose { Place = home + new V3(0, 0, Height(t, speed, 0.16)), Way = Level }, 2.5, (pc, since) =>
                        {
                            if (since > -0.1 && since < 0.35)
                            {
                                // A trembling hand may just have let it hop.
                                didLie = since < 0.0 ? pc.Picture.IsBallHeld : didLie;
                                first = first < 0 && didLie && since > 0.0 && !pc.Picture.IsBallHeld ? heights.Count : first;
                                bool isHit = first >= 0 && heights.Count > first && pc.News.Any(news => news.Kind == NewsKind.MyStroke);
                                last = isHit ? Math.Min(last, heights.Count) : last;
                                heights.Add(pc.Picture.Ball.z);
                            }
                        }).Run(3.2);
                        lay += didLie ? 1 : 0;
                        left += first > 1 ? 1 : 0;
                        // Until well after the last that is bridged, or the next hit. Before it leaves the steps are those of the
                        // bat, which brakes hard.
                        for (int i = Math.Max(2, first); first > 1 && i < Math.Min(Math.Min(first + 8, last - 1), heights.Count - 1); i++)
                        {
                            double Step(int at) => heights[at] - heights[at - 1];
                            worst[k] = Math.Max(worst[k], Math.Abs(Step(i) - 0.5 * (Step(i - 1) + Step(i + 1))));
                        }
                        story += speed == 1.5 && rate == 90.0 && seed == 0 && first > 3
                            ? string.Join(" ", Enumerable.Range(first - 3, 9).Select(at => $"{(heights[at] - heights[at - 1]) * 1000:F0}")) : "";
                    }
                }
            }
            // The bat brakes so hard at 2.5 m/s that its own steps change by up to 9 mm from one picture to the next, and the ball
            // went along with that until it left. And the trembling alone makes steps of 2 to 3 mm.
            double more = isShaky ? 0.003 : 0.0;
            Check($"tennis lying: a ball that is thrown from the bat leaves it without a step, {(isShaky ? "with a trembling hand" : "with perfect poses")}",
                lay > (isShaky ? 0.4 : 0.9) * games && left == lay && worst[0] < 0.003 + more && worst[1] < 0.003 + more && worst[2] < 0.0075 + more,
                $"{lay} of {games} lay there and {left} left; {string.Join(", ", worst.Select(one => $"{one * 1000:F1}"))} mm at most for 1, 1.5 and 2.5 m/s; {story} mm");
        }
    }

    /// <summary>The same with the ball machine, which draws its ball itself.</summary>
    private static void LeavesTheMachineSoftly()
    {
        const double Frame = 1.0 / 90.0, Lasts = 0.16, Fast = 1.5;
        double worst = 0.0;
        int left = 0, games = 0;
        for (int seed = 0; seed < 50; seed++) // Some of them push while it rolls over the edge.
        {
            games++;
            var machine = new Machine(MachineProgram.Easy, Side.A, HelpLevel.ALittle, BatKind.AllRound, seed);
            double shown = 10.0, hopped = 10.0, push = double.NaN;
            var bat = new V3(-1.8, 0, 0.1);
            var heights = new List<double>();
            int first = -1;
            while (shown < 60.0 && !(first > 0 && heights.Count > first + 7))
            {
                shown += Frame;
                Picture seen = machine.Picture;
                bool isComing = double.IsNaN(push) && seen.HasBall && !seen.IsBallHeld && seen.Ball.x < -1.2;
                bat = isComing ? new V3(seen.Ball.x + seen.BallSpeed.x * Frame, seen.Ball.y + seen.BallSpeed.y * Frame, 0.1) : bat;
                push = double.IsNaN(push) && shown > hopped + 0.3 ? shown + seed * 0.2 * Frame : push;
                double u = double.IsNaN(push) ? 0.0 : Math.Max(0.0, Math.Min(Lasts, shown - push));
                double height = 0.5 * Fast * (u - Lasts / (2.0 * Math.PI) * Math.Sin(2.0 * Math.PI * u / Lasts));
                machine.Frame(new FrameInput
                {
                    Now = shown, Shown = shown, Rate = 90, IsReady = true, Bat = new RawBat { Place = bat + new V3(0, 0, height), Way = Level, IsValid = true },
                });
                hopped = Math.Abs(machine.Picture.Ball.z - 0.1 - Swing.Reach) < 0.0001 ? hopped : shown;
                if (!double.IsNaN(push))
                {
                    first = first < 0 && Math.Abs(machine.Picture.Ball.z - 0.1 - height - Swing.Reach) > 0.0001 ? heights.Count : first;
                    heights.Add(machine.Picture.Ball.z);
                }
            }
            left += first > 1 ? 1 : 0;
            for (int i = Math.Max(2, first); first > 1 && i < heights.Count - 1; i++)
            {
                worst = Math.Max(worst, Math.Abs(heights[i] - heights[i - 1] - 0.5 * (heights[i - 1] - heights[i - 2] + heights[i + 1] - heights[i])));
            }
        }
        Check("tennis lying: and the same with a ball of the machine", left == games && worst < 0.003, $"{left} of {games} left, {worst * 1000:F1} mm at most");
    }

    private static void TurnedOver()
    {
        var home = new V3(-1.8, 0.1, 0.5);
        int games = 0, stuck = 0, through = 0;
        double latest = 0.0;
        for (int seed = 0; seed < Many(24); seed++)
        {
            games++;
            var random = new Random(seed);
            double angle = 2.0 * Math.PI * random.NextDouble(), lasts = Between(random, 0.15, 0.6);
            V3 axis = new V3(Math.Cos(angle), Math.Sin(angle), 0);
            double steepAt = double.NaN, offAt = double.NaN;
            bool wasThrough = false;
            Laid(72 + 12 * (seed % 5), seed, false, home, t =>
            {
                double u = Math.Min(1.0, t / lasts);
                return new BatPose { Place = home, Way = Rot.FromVector(axis * (Math.PI * u * u * (3.0 - 2.0 * u))).After(Level) };
            }, 2.5, (pc, since) =>
            {
                V3 on = pc.Picture.MyBat.Way.Back().Turn(pc.Picture.Ball - pc.Picture.MyBat.Place), up = pc.Picture.MyBat.Way.Turn(new V3(1, 0, 0));
                steepAt = double.IsNaN(steepAt) && since > 0.0 && up.z < 0.2 ? since : steepAt;
                offAt = double.IsNaN(offAt) && since > 0.0 && !pc.Picture.IsBallHeld ? since : offAt;
                bool isSoon = since > 0.0 && (double.IsNaN(offAt) || since < offAt + 0.15);
                wasThrough |= isSoon && on.x < Swing.Reach - 0.004 && Swing.IsWithin(on.y, on.z, 0.0);
            }).Run(4.0);
            stuck += offAt < steepAt + 0.1 ? 0 : 1;
            through += wasThrough ? 1 : 0;
            latest = Math.Max(latest, offAt - steepAt);
        }
        Check("tennis lying: from a bat that is turned over it falls within 0.1 s, and never through the blade", stuck == 0 && through == 0,
            $"{games} times, {stuck} stuck, {through} through; {latest * 1000:F0} ms at the latest");
    }

    /// <summary>The controller is out of sight. For a moment the ball goes on with the bat, then it is in the hand.</summary>
    private static void Lost()
    {
        var home = new V3(-1.8, 0.1, 0.3);
        int shortly = 0, longer = 0, elsewhere = 0, games = 0;
        foreach (double lasts in new[] { 0.05, 0.10, 0.5 })
        {
            for (int seed = 0; seed < 5; seed++)
            {
                games++;
                bool isInPalm = false, isOnBat = false;
                Laid(90, seed, false, home, t => new BatPose { Place = home + new V3(0, 0.02 * Math.Sin(3.0 * t), 0), Way = Level }, 2.5, (pc, since) =>
                {
                    if (since < 0.0)
                    {
                        return;
                    }
                    V3 palm = pc.Input.Hand.Palm + pc.Input.Hand.Up * TennisNumbers.PalmToBall, on = pc.Picture.MyBat.Way.Back().Turn(pc.Picture.Ball - pc.Picture.MyBat.Place);
                    isInPalm = pc.Picture.IsBallHeld && (pc.Picture.Ball - palm).Len < 0.001;
                    isOnBat = pc.Picture.IsBallHeld && Math.Abs(on.x - Swing.Reach) < 0.001;
                    elsewhere += isInPalm || isOnBat ? 0 : 1;
                }, (pc, since) => pc.Input.Bat.IsValid &= !(since > 0.2 && since < 0.2 + lasts)).Run(3.5);
                shortly += lasts < 0.12 && isOnBat ? 1 : 0;
                longer += lasts > 0.12 && isInPalm ? 1 : 0;
            }
        }
        Check("tennis lying: a controller out of sight for a moment leaves it on the bat, for longer puts it in the hand", shortly == 10 && longer == 5 && elsewhere == 0,
            $"{shortly} of 10, {longer} of 5, {elsewhere} pictures elsewhere");
    }

    /// <summary>A ball of the machine that is caught on the bat stays there, and no other comes until it has gone.</summary>
    private static void WaitsForTheMachine()
    {
        const double Frame = 1.0 / 90.0;
        var machine = new Machine(MachineProgram.Easy, Side.A, HelpLevel.ALittle, BatKind.AllRound, 1);
        double shown = 10.0, laid = double.NaN, hopped = 0.0;
        int fedThen = 0, moved = 0;
        V3 bat = new V3(-1.8, 0, 0.1);
        bool isTipped = false;
        while (shown < 60.0 && !(isTipped && machine.Fed > fedThen))
        {
            shown += Frame;
            Picture seen = machine.Picture;
            bool isComing = seen.HasBall && !seen.IsBallHeld && (seen.Ball.x < -1.2 || !double.IsNaN(laid));
            // It goes on below the ball, or that would roll off it.
            bat = isComing && !isTipped ? new V3(seen.Ball.x + seen.BallSpeed.x * Frame, seen.Ball.y + seen.BallSpeed.y * Frame, 0.1) : bat;
            isTipped = shown > laid + 10.0;
            machine.Frame(new FrameInput
            {
                Now = shown, Shown = shown, Rate = 90, IsReady = true,
                Bat = new RawBat { Place = bat, Way = Rot.FromVector(new V3(isTipped ? 1.0 : 0.0, 0, 0)).After(Level), IsValid = true },
            });
            hopped = Math.Abs(machine.Picture.Ball.z - bat.z - Swing.Reach) < 0.0001 ? hopped : shown;
            bool isLying = shown > hopped + 0.2;
            if (double.IsNaN(laid) && isLying)
            {
                laid = shown;
                fedThen = machine.Fed;
            }
            moved += shown > laid && !isTipped && !(isLying && machine.Fed == fedThen) ? 1 : 0;
        }
        Check("tennis lying: the machine waits while a ball lies on the bat", !double.IsNaN(laid) && moved == 0 && machine.Fed == fedThen + 1 && shown < laid + 16.0,
            $"laid after {laid - 10.0:F1} s, {moved} pictures otherwise, the next one {shown - laid - 10.0:F1} s after it was tipped off");
    }
}
