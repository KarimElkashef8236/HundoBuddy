using System;
using System.Globalization;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

/// <summary>The ball itself: the same bits as the model in Python that all numbers were tried out in.</summary>
internal static class BallTests
{
    public static void Run()
    {
        Paths();
        Touches();
        Bounces();
        Lying();
        Turnings();
    }

    // 300 balls of 1.2 s with their bounces, each struck by a moving bat, too. Start, end and after the bat, as raw doubles.
    private static void Paths()
    {
        int paths = 0, hits = 0, bounces = 0, count = 0;
        foreach (string line in TableTennisTests.Data("ball-paths.txt").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            double[] d = Doubles(line.Split(' '), 0, 24);
            V3 p = At(d, 0), v = At(d, 3), w = At(d, 6);
            for (int k = 0; k < 300; k++)
            {
                if (Ball.Advance(ref p, ref v, ref w, 0.004, out _, out _))
                {
                    bounces++;
                }
            }
            paths += Same(p, At(d, 9)) && Same(v, At(d, 12)) && Same(w, At(d, 15)) ? 1 : 0;
            v = At(d, 3);
            w = At(d, 6);
            var n = new V3(-1.0, 0.1, -0.2);
            Ball.RacketHit(Bat.Spinny, ref v, ref w, n * (1.0 / n.Len), new V3(-3.0, 0.5, 2.0), new V3(0.0, 5.0, 1.0), new V3(0.02, 0.03, 0.01));
            hits += Same(v, At(d, 18)) && Same(w, At(d, 21)) ? 1 : 0;
            count++;
        }
        Check("tennis ball: 300 paths of 1.2 s are the model's, bit for bit", count == 300 && paths == count, $"{paths} of {count}, {bounces} bounces");
        Check("tennis ball: 300 strokes of a bat are the model's, bit for bit", hits == 300, $"{hits}");
    }

    private static void Touches()
    {
        int good = 0, touched = 0, count = 0;
        foreach (string line in TableTennisTests.Data("ball-touches.txt").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] c = line.Split(' ');
            double[] d = Doubles(c, 1, 15);
            V3 p = At(d, 0), v = At(d, 3), w = At(d, 6);
            bool isTouch = c[0] == "net" ? Ball.NetStep(p, ref v, ref w, 0.00025) : Ball.EdgeBounce(p, ref v, ref w, out _);
            good += isTouch == (c[16] == "1") && Same(v, At(d, 9)) && Same(w, At(d, 12)) ? 1 : 0;
            touched += isTouch ? 1 : 0;
            count++;
        }
        Check("tennis ball: touches of net and edge are the model's, bit for bit", count == 600 && good == count, $"{good} of {count}, {touched} touched");
    }

    private static void Bounces()
    {
        double Again(double height)
        {
            V3 p = new V3(0.3, 0.1, Ball.R + height), v = default, w = default;
            double top = 0.0;
            bool isUp = false;
            for (int k = 0; k < 400; k++)
            {
                if (Ball.Advance(ref p, ref v, ref w, 0.004, out _, out _))
                {
                    if (isUp)
                    {
                        break;
                    }
                    isUp = true;
                }
                top = isUp ? Math.Max(top, p.z - Ball.R) : 0.0;
            }
            return top;
        }
        double up = Again(0.30);
        Check("tennis ball: dropped from 30 cm it comes back up 23 to 26 cm", up > 0.23 && up < 0.26, $"{up * 100:F1} cm");

        // A bounce makes no speed out of nothing, whatever the spin.
        var random = new Random(3);
        double most = 0.0;
        for (int i = 0; i < 4000; i++)
        {
            V3 v = Any(random, 20), w = Any(random, 900);
            v.z = -Math.Abs(v.z) - 0.01;
            double before = Energy(v, w);
            if (i % 2 == 0)
            {
                Ball.TableBounce(ref v, ref w);
            }
            else
            {
                Ball.RacketHit(Bat.AllRound, ref v, ref w, new V3(0, 0, 1), default, default, default);
            }
            most = Math.Max(most, Energy(v, w) / before);
        }
        Check("tennis ball: no bounce and no still bat gives it energy", most <= 1.0 + 1e-12, most.ToString("F3"));
    }

    // A ball that lies on the table: sliding, then rolling, never up or down.
    private static void Lying()
    {
        V3 p = new V3(-1.0, 0.0, Ball.R), v = new V3(1.0, 0.2, 0), w = new V3(0, -60, 0);
        for (int k = 0; k < 250; k++)
        {
            Ball.Roll(ref p, ref v, ref w, 0.004);
        }
        double slip = Math.Sqrt((v.x - Ball.R * w.y) * (v.x - Ball.R * w.y) + (v.y + Ball.R * w.x) * (v.y + Ball.R * w.x));
        Check("tennis ball: a ball on the table comes to roll", slip < 1e-6 && p.z == Ball.R && v.z == 0.0 && v.Len < 1.0, $"slip {slip:E1}, {v.x:F2} m/s");
    }

    // Turnings against sums that are known.
    private static void Turnings()
    {
        var random = new Random(8);
        double worst = 0.0;
        for (int i = 0; i < 2000; i++)
        {
            V3 a = Any(random, 1.7), b = Any(random, 1.7), x = Any(random, 1.0);
            Rot first = Rot.FromVector(a), then = Rot.FromVector(b), both = then.After(first);
            worst = Math.Max(worst, (both.Turn(x) - then.Turn(first.Turn(x))).Len);
            worst = Math.Max(worst, (first.Back().Turn(first.Turn(x)) - x).Len);
            worst = Math.Max(worst, (Rot.FromVector(both.ToVector()).Turn(x) - both.Turn(x)).Len);
            worst = Math.Max(worst, a.Len < Math.PI ? (first.ToVector() - a).Len : 0.0);
        }
        V3 turned = Rot.FromVector(new V3(0, 0, Math.PI / 2.0)).Turn(new V3(1, 0, 0));
        Check("tennis turning: together, back and as a vector", worst < 1e-12, worst.ToString("E1"));
        Check("tennis turning: a quarter about z brings x to y", (turned - new V3(0, 1, 0)).Len < 1e-12);
        V3 half = new Rot(-0.6, 0, 0, -0.8).ToVector();
        Check("tennis turning: always the short way round", Math.Abs(half.x - 2.0 * Math.Atan2(0.6, 0.8)) < 1e-12, half.x.ToString("F3"));
    }

    // ---------- For the other tests, too ----------

    internal static V3 Any(Random random, double most) =>
        new V3((random.NextDouble() * 2.0 - 1.0) * most, (random.NextDouble() * 2.0 - 1.0) * most, (random.NextDouble() * 2.0 - 1.0) * most);

    internal static double Between(Random random, double low, double high) => low + (high - low) * random.NextDouble();

    internal static bool Same(V3 a, V3 b) => Same(a.x, b.x) && Same(a.y, b.y) && Same(a.z, b.z);

    internal static bool Same(double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);

    private static double Energy(V3 v, V3 w) => V3.Dot(v, v) + V3.Dot(w, w) * Ball.R * Ball.R / Ball.Kappa;

    private static V3 At(double[] d, int i) => new V3(d[i], d[i + 1], d[i + 2]);

    private static double[] Doubles(string[] words, int first, int count)
    {
        var all = new double[count];
        for (int i = 0; i < count; i++)
        {
            all[i] = BitConverter.Int64BitsToDouble(long.Parse(words[first + i], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }
        return all;
    }
}
