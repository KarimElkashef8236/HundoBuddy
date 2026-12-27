using System;
using System.Collections.Generic;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>The friend's cue over a line that isn't even: does it look as if he stood here?</summary>
internal static class FriendCueTests
{
    private const double Ahead = 5000.25; // His clock.

    public static void Run()
    {
        Even();
        StrikeInTime();
        ComesAndGoes();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("pool, friend's cue: " + name, ok, detail);

    /// <summary>A practice stroke: 60 cm there and back, up to 2 m/s.</summary>
    private static double Tip(double time) => 0.3 * Math.Sin(time * 6.5);

    private static double SpeedAt(double time) => 0.3 * 6.5 * Math.Cos(time * 6.5);

    private sealed class Line
    {
        private readonly List<(double At, double Head)> _way = new();
        private readonly Random _random;
        private double _next;
        public readonly FriendCue Cue = new();
        public double Time, Least = 0.04, Jitter = 0.03, Loss = 0.05, Rate = 60;

        public Line(int seed) => _random = new Random(seed);

        /// <summary>The next picture here. What has come since the last one is read now, as in the game.</summary>
        public void Picture(double rate = 72)
        {
            Time += 1 / rate;
            for (; _next <= Time; _next += 1 / Rate)
            {
                if (_random.NextDouble() >= Loss)
                {
                    _way.Add((_next + Least + Jitter * _random.NextDouble(), _next));
                }
            }
            for (int i = 0; i < _way.Count; i++)
            {
                if (_way[i].At <= Time)
                {
                    Send(_way[i].Head);
                    _way.RemoveAt(i--);
                }
            }
        }

        private void Send(double his)
        {
            // Through the real message, so that the steps of its numbers count, too.
            var message = new CueMessage { Tip = new V3(Tip(his), 0, 0.03), Way = new V3(1, 0, 0), Fist = 1.2, State = CueState.Planted };
            if (PoolCodec.TryRead(PoolCodec.Pack(message), out CueMessage cue))
            {
                Cue.Hear(his + Ahead, cue, Time);
            }
        }
    }

    private static void Even()
    {
        var line = new Line(1);
        double last = double.NaN, worst = 0, late = 0, square = 0;
        int count = 0;
        for (int i = 0; i < 72 * 20; i++)
        {
            line.Picture();
            if (!line.Cue.TryCue(line.Time, out CueMessage cue) || line.Time < 2)
            {
                continue;
            }
            // How late it is, from where it is: only where it runs fast enough to tell.
            double usual = 0.055 + FriendCue.Late, moment = line.Time - usual, speed = SpeedAt(moment);
            if (Math.Abs(speed) > 1)
            {
                double off = (Tip(moment) - cue.Tip.x) / speed;
                late = Math.Max(late, Math.Abs(off));
            }
            if (!double.IsNaN(last))
            {
                double error = Math.Abs((cue.Tip.x - last) * 72 - SpeedAt(moment - 0.5 / 72));
                worst = Math.Max(worst, error);
                square += error * error;
                count++;
            }
            last = cue.Tip.x;
        }
        Check("it runs as he moves it, although the packets come unevenly", Math.Sqrt(square / count) < 0.1 && worst < 0.6,
            $"speed wrong by {Math.Sqrt(square / count):0.000} m/s on average, {worst:0.00} at most, of 2");
        Check("and always equally late", late < 0.02, $"{1000 * (FriendCue.Late + 0.055):0} ms, {1000 * late:0} more or less");

        // The line gets slower by a tenth of a second from one moment to the next.
        line = new Line(2);
        double step = 0;
        last = double.NaN;
        for (int i = 0; i < 72 * 30; i++)
        {
            line.Least = i < 72 * 8 ? 0.04 : 0.14;
            line.Picture();
            if (line.Cue.TryCue(line.Time, out CueMessage cue) && line.Time > 2)
            {
                step = double.IsNaN(last) ? 0 : Math.Max(step, Math.Abs(cue.Tip.x - last) * 72);
                last = cue.Tip.x;
            }
        }
        Check("when the line gets slower it doesn't leap", step < 4.5, $"{step:0.0} m/s at most, he does 2");
    }

    /// <summary>The balls have to run when the drawn cue meets them, not before and not after.</summary>
    private static void StrikeInTime()
    {
        double worst = 0;
        int before = 0, count = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            var line = new Line(10 + seed) { Rate = seed % 2 == 0 ? 60 : 20 };
            for (int i = 0; i < 72 * 4 + 5 * seed; i++)
            {
                line.Picture();
            }
            double struck = line.Time, arrives = struck + 0.05 + 0.002 * seed;
            int stamp = PoolWire.Stamp(struck + Ahead);
            while (line.Time < arrives)
            {
                line.Picture();
            }
            double seen = line.Cue.SeenAt(stamp, line.Time);
            before += seen < line.Time ? 1 : 0;
            while (line.Time < seen)
            {
                line.Picture(1000);
            }
            line.Cue.TryCue(seen, out CueMessage cue);
            double speed = SpeedAt(struck);
            if (Math.Abs(speed) > 0.7)
            {
                worst = Math.Max(worst, Math.Abs((cue.Tip.x - Tip(struck)) / speed));
                count++;
            }
        }
        Check("the ball starts when his drawn tip meets it", worst < 0.012 && before == 0 && count > 10,
            $"{1000 * worst:0} ms beside it at most, {count} strokes");
        // The stamp has only the lowest 16 bits of the milliseconds, and they begin again every 65 s.
        var long_ = new Line(3);
        double off = 0;
        for (int i = 0; i < 72 * 140; i++)
        {
            long_.Picture();
            if (long_.Time > 3 && i % 7 == 0)
            {
                off = Math.Max(off, Math.Abs(long_.Cue.SeenAt(PoolWire.Stamp(long_.Time - 0.06 + Ahead), long_.Time) - long_.Time - 0.095));
            }
        }
        Check("also when the numbers of its clock begin again", off < 0.02, $"{1000 * off:0} ms");
        Check("a strike that comes too late, or from nowhere, is seen now",
            long_.Cue.SeenAt(PoolWire.Stamp(long_.Time - 0.5 + Ahead), long_.Time) == long_.Time && new FriendCue().SeenAt(123, 77) == 77);
    }

    private static void ComesAndGoes()
    {
        var line = new Line(4);
        bool isEmpty = !line.Cue.TryCue(0, out _) && !line.Cue.TryHands(0, out _);
        for (int i = 0; i < 200; i++)
        {
            line.Picture();
        }
        bool isThere = line.Cue.TryCue(line.Time, out _);
        line.Loss = 1;
        double gone = 0;
        for (double from = line.Time; gone == 0 && line.Time < from + 3;)
        {
            line.Picture();
            gone = line.Cue.TryCue(line.Time, out _) ? 0 : line.Time - from;
        }
        Check("when nothing comes any more, it is taken away after half a second", isEmpty && isThere && gone is > 0.4 and < 0.8, $"{gone:0.00} s");
        // His game starts anew, with a clock that begins at 3.
        line = new Line(5);
        for (int i = 0; i < 200; i++)
        {
            line.Picture();
        }
        double now = line.Time;
        for (int i = 0; i < 60; i++)
        {
            now += 1 / 60.0;
            line.Cue.Hear(3 + i / 60.0, new CueMessage { Tip = new V3(i, 0, 0), Way = new V3(0, 1, 0) }, now);
        }
        bool isNew = line.Cue.TryCue(now, out CueMessage cue) && Math.Abs(cue.Tip.x - 53) < 0.5;
        Check("his clock can begin again", isNew, $"{cue.Tip.x:0.0}");
        line.Cue.Hear(double.NaN, new CueMessage(), now);
        line.Cue.Hear(double.PositiveInfinity, new HandsMessage(), now);
        line.Cue.Hear(-1e300, new HandsMessage(), now);
        Check("nonsense for a time does nothing", line.Cue.TryCue(now, out cue) && !double.IsNaN(cue.Tip.x));
        line.Cue.Hear(4, new HandsMessage { Bridge = new V3(1, 2, 3), HoldsBall = true }, now);
        Check("his hands are there as soon as they come", line.Cue.TryHands(now, out HandsMessage hands) && hands.HoldsBall && hands.Bridge.y == 2);
        double garbage = HundoBuddyTests.Tennis.FlightTests.Allocates(() =>
        {
            now += 1 / 60.0;
            line.Cue.Hear(now, new CueMessage { Way = new V3(0, 1, 0) }, now);
            line.Cue.TryCue(now, out _);
        });
        Check("no garbage", garbage == 0, $"{garbage:0} bytes");
    }
}
