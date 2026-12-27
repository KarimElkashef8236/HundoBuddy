using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

// The open hand as a headset sees it. The other tests hand over exact speeds; here they are worked out from places that are
// a little wrong, as in the game.
internal static partial class ServeTests
{
    private static readonly double[] Rates = { 72, 90, 120 };

    private static void Shaky()
    {
        int count = TableTennisTests.IsLong ? 1500 : 300;
        foreach ((double arrival, double error) in new[] { (0.0, 0.0), (0.002, 0.0002), (0.002, 0.0005) })
        {
            string story = "";
            bool isGood = true;
            foreach (double rate in Rates)
            {
                List<double> rises = Tosses(rate, arrival, error, count, out double latest);
                double low = 100.0 * rises.Count(rise => rise < 0.10) / count, middle = rises.OrderBy(rise => rise).ElementAt(count / 2);
                isGood &= low < 1 && middle > 0.22 && middle < 0.42 && latest < 0.10;
                story += $"{rate} pictures: {low:0.0} % below 10 cm, half of them above {100 * middle:0} cm, at most {1000 * latest:0} ms after the fastest moment; ";
            }
            Check($"tennis serve: places that are {1000 * error:0.0} mm wrong and come {1000 * arrival:0} ms unevenly throw no ball too early", isGood, story);
        }

        int thrown = 0;
        foreach (double rate in Rates)
        {
            thrown += Trembles(rate, 0.001, TableTennisTests.IsLong ? 1200 : 300);
        }
        Check("tennis serve: a trembling hand that is kept still doesn't throw the ball", thrown == 0, $"{thrown} times in 5 minutes at each rate");
    }

    /// <summary>How high the balls rise that are lifted by 22 to 35 cm on the open hand.</summary>
    /// <param name="arrival">Seconds, spread, that a sample comes later than the last one did.</param>
    /// <param name="error">Metres, spread, by which its place is wrong.</param>
    /// <param name="latest">Seconds from the hand's fastest moment to the throw, at most.</param>
    private static List<double> Tosses(double rate, double arrival, double error, int count, out double latest)
    {
        var random = new System.Random(3);
        var rises = new List<double>();
        latest = 0;
        for (int n = 0; n < count; n++)
        {
            double way = 0.22 + 0.13 * random.NextDouble(), seconds = 0.28 + 0.08 * random.NextDouble(), newest = -9, next = -0.5, newestThere = 0;
            var serve = new Serve(ServeRules.Normal, Side.A, HelpLevel.ALittle);
            var path = new PalmPath();
            var bat = new BatPose { Place = new V3(-1.9, -0.7, 0) };
            var samples = new Queue<(double At, double There, double Place)>();
            double place = 0, top = 0, from = double.NaN;
            serve.Allow(true);
            for (double now = -0.3 + random.NextDouble() / rate; now < seconds + 0.5; now += 1 / rate)
            {
                for (; next <= now; next += 1 / rate)
                {
                    samples.Enqueue((next, next + 0.012 + Math.Abs(arrival * Arm.Normal(random)), way * WayAt(next / seconds) + error * Arm.Normal(random)));
                }
                while (samples.Count > 0 && samples.Peek().There <= now)
                {
                    (newest, newestThere, place) = samples.Dequeue();
                }
                // Two pictures ahead, on a straight line from the newest sample.
                double shown = now + 2 / rate, ahead = place + way / seconds * SpeedAt(newest / seconds) * (shown - newest);
                Vector3 speed = path.Step(100 + shown, new Vector3(-1.6f, 0.2f, (float)ahead));
                var hand = new FreeHand { Palm = new V3(-1.6, 0.2, ahead), Up = new V3(0, 0, 1), Speed = new V3(speed.x, speed.y, speed.z), IsTracked = true };
                serve.Step(100 + shown, hand, bat, false);
                if (double.IsNaN(from) && serve.State == BallHand.Tossed)
                {
                    from = serve.Ball.z;
                    latest = Math.Max(latest, shown - seconds / 2);
                }
                serve.Catch(100 + shown, hand, bat);
                if (serve.State == BallHand.Tossed)
                {
                    top = Math.Max(top, serve.Ball.z - from);
                }
                else if (!double.IsNaN(from))
                {
                    break;
                }
            }
            rises.Add(top);
        }
        return rises;
    }

    /// <summary>How often the ball jumps off an open hand that only trembles.</summary>
    private static int Trembles(double rate, double error, double seconds)
    {
        var random = new System.Random(9);
        var serve = new Serve(ServeRules.Normal, Side.A, HelpLevel.ALittle);
        var path = new PalmPath();
        var bat = new BatPose { Place = new V3(-1.9, -0.7, 0) };
        int thrown = 0;
        BallHand before = BallHand.None;
        serve.Allow(true);
        for (double shown = 100; shown < 100 + seconds; shown += 1 / rate)
        {
            double z = error * Arm.Normal(random);
            Vector3 speed = path.Step(shown, new Vector3(-1.6f, 0.2f, (float)z));
            var hand = new FreeHand { Palm = new V3(-1.6, 0.2, z), Up = new V3(0, 0, 1), Speed = new V3(speed.x, speed.y, speed.z), IsTracked = true };
            serve.Step(shown, hand, bat, false);
            serve.Catch(shown, hand, bat);
            thrown += serve.State == BallHand.Tossed && before != BallHand.Tossed ? 1 : 0;
            before = serve.State;
        }
        return thrown;
    }
}
