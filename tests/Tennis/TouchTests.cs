using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

/// <summary>The blade against the table: a knock each time that it comes in, and none otherwise.</summary>
internal static class TouchTests
{
    /// <summary>The red side up, and the tip away from the net.</summary>
    private static readonly Rot Flat = Rot.FromVector(new V3(0, -Math.PI / 2, 0));

    public static void Run()
    {
        ComesDown();
        ComesFromTheSide();
        StaysQuiet();
        Unsure();
        Wired();
    }

    /// <summary>All knocks of a bat that is moved like this for so many seconds.</summary>
    private static List<News> Knocks(double rate, double seconds, Func<double, BatPose> bat, Func<double, bool> isSure = null)
    {
        var knock = new TableKnock();
        var all = new List<News>();
        for (int i = 0; i < seconds * rate; i++)
        {
            double t = (i + 0.37) / rate;
            BatPose pose = bat(t);
            if (knock.See(t, in pose, isSure == null || isSure(t), out News news))
            {
                all.Add(news);
            }
        }
        return all;
    }

    private static BatPose At(V3 place, Rot way) => new BatPose { Place = place, Way = way };

    private static void ComesDown()
    {
        string wrong = "";
        int games = 0;
        double late = 0.0, off = 0.0;
        foreach (double rate in new[] { 36.0, 72.0, 90.0, 120.0 })
        {
            foreach (double speed in new[] { 0.3, 1.0, 3.0, 8.0, 15.0 })
            {
                foreach (double tilt in new[] { 0.0, 0.3, 1.2, Math.PI / 2 })
                {
                    games++;
                    Rot way = Rot.FromVector(new V3(tilt, 0, 0)).After(Flat);
                    // It goes on to 40 cm below the table, so a fast one is above it in one picture and below it in the next.
                    BatPose Bat(double t) => At(new V3(-1.0, 0.1, Math.Max(-0.4, 0.5 - speed * Math.Max(0.0, t - 0.5))), way);
                    List<News> all = Knocks(rate, 0.5 + 0.9 / speed + 0.5, Bat);
                    // Half the blade's height and thickness say when.
                    double low = Enumerable.Range(0, 3600).Min(k =>
                    {
                        double angle = k * Math.PI / 1800.0;
                        return way.Turn(new V3((k % 2 * 2 - 1) * 0.007, Swing.HalfAcross * Math.Cos(angle), Swing.HalfLong * Math.Sin(angle))).z;
                    });
                    double at = 0.5 + (0.5 + low) / speed;
                    bool isRight = all.Count == 1 && all[0].Kind == NewsKind.BladeOnTable && Math.Abs(all[0].Place.z) < 0.001;
                    late = isRight ? Math.Max(late, Math.Abs(all[0].At - at) * speed) : late;
                    off = isRight ? Math.Max(off, Math.Abs(all[0].Strength / speed - 1.0)) : off;
                    wrong += isRight ? "" : $"{speed} m/s at {rate}, tilted {tilt:F1}: {all.Count}; ";
                }
            }
        }
        // In the first picture of the way down it has only moved for a part of the time.
        Check("tennis touch: a blade that comes down on the table knocks once, there and then, as hard as it is fast", wrong == "" && late < 0.004 && off < 0.01,
            wrong == "" ? $"{games} times, told {late * 1000:F1} mm too soon or late at most, {off:P0} too soft or hard" : wrong);
    }

    // With its face against the table's end, that is all outside of the blade's rim.
    private static void ComesFromTheSide()
    {
        string wrong = "";
        foreach (double speed in new[] { 0.5, 2.0, 6.0 })
        {
            for (int k = 0; k < 40; k++)
            {
                double height = -0.07 + 0.0035 * k; // Of its middle against the top.
                BatPose Bat(double t) => At(new V3(-1.8 + Math.Min(0.6, speed * t), 0.2, height), Rot.None);
                List<News> all = Knocks(90.0, 1.5, Bat);
                bool shouldKnock = height < Swing.HalfLong - 0.004;
                wrong += all.Count == (shouldKnock ? 1 : 0) || Math.Abs(height - Swing.HalfLong) < 0.004 ? "" : $"{speed} m/s at {height:F3}: {all.Count}; ";
            }
        }
        Check("tennis touch: the table's end doesn't slip through the face of the blade", wrong == "", wrong);
    }

    private static void StaysQuiet()
    {
        double usual = TennisNumbers.KnocksFrom;
        int over = Knocks(90.0, 10.0, t => At(new V3(-1.0 + Math.Sin(9.0 * t), 0.3 * Math.Sin(5.0 * t), 0.010), Flat)).Count;
        int beside = Knocks(90.0, 10.0, t => At(new V3(-1.55, 0.2, 0.3 * Math.Sin(9.0 * t)), Flat)).Count;
        // Somebody holds it at the table's height, with a hand that trembles and sways.
        int most = 0;
        for (int seed = 0; seed < 10; seed++)
        {
            var hand = new ShakyBat(new Random(seed), 90.0);
            most = Math.Max(most, Knocks(90.0, 10.0, t =>
            {
                RawBat raw = hand.Seen(_ => At(new V3(-1.0, 0.2, 0.007), Flat), t);
                return At(raw.Place, raw.Way);
            }).Count);
        }
        // Laid down softly it isn't heard, and it doesn't knock when it lies there and is moved about.
        int softly = Knocks(90.0, 8.0, t => At(new V3(-1.0 + (t > 6.0 ? 0.2 * Math.Sin(20.0 * t) : 0.0), 0.2, Math.Max(-0.003, 0.3 - 0.08 * t)), Flat)).Count;
        int twice = Knocks(90.0, 4.0, t => At(new V3(-1.0, 0.2, 0.08 + 0.1 * Math.Cos(2.0 * Math.PI * t)), Flat)).Count;
        Check("tennis touch: nothing is heard above the table, beside it, or of a hand that rests there", over == 0 && beside == 0 && most <= 2 && softly == 0 && twice == 4,
            $"{over}, {beside}, {most} in 10 s, {softly}; {twice} for four taps");
        TennisNumbers.KnocksFrom = 1e9;
        int off = Knocks(90.0, 4.0, t => At(new V3(-1.0, 0.2, 0.08 + 0.1 * Math.Cos(2.0 * Math.PI * t)), Flat)).Count;
        TennisNumbers.KnocksFrom = usual;
        Check("tennis touch: with the number of 0.7.0 there is none", off == 0, $"{off}");
    }

    private static void Unsure()
    {
        // The controller isn't seen while it goes into the table, and is seen again when it is in it.
        BatPose Down(double t) => At(new V3(-1.0, 0.2, Math.Max(0.0, 0.5 - t)), Flat);
        int lost = Knocks(90.0, 3.0, Down, t => t < 0.40 || t > 0.60).Count;
        var knock = new TableKnock();
        BatPose above = At(new V3(-1.0, 0.2, 0.3), Flat), within = At(new V3(-1.0, 0.2, 0.0), Flat);
        bool isStill = knock.See(1.0, in above, true, out _) || knock.See(1.01, in above, true, out _) || knock.See(1.5, in within, true, out _) || knock.See(1.51, in within, true, out _);
        // Taken out of it and put down again, it does.
        int later = Knocks(90.0, 3.0, t => At(new V3(-1.0, 0.2, 0.08 + 0.1 * Math.Cos(2.0 * Math.PI * t)), Flat), t => t < 0.1 || t > 0.4).Count;
        Check("tennis touch: a bat that wasn't seen for a moment, or jumped, doesn't knock by that", lost == 0 && !isStill && later == 2, $"{lost}, {isStill}, {later}");
    }

    // It is told by the hub, whatever is played, and there it has to go by.
    private static void Wired()
    {
        List<string> draws = WiringTests.Calls(WiringTests.Of(typeof(TennisHub), "Draw")).Select(one => one.Name).ToList();
        List<string> touches = WiringTests.Calls(WiringTests.Of(typeof(TennisHub), "Touch")).Select(one => $"{one.DeclaringType.Name}.{one.Name}").ToList();
        List<string> hears = WiringTests.Calls(WiringTests.Of(typeof(TennisHub), "Hear")).Select(one => $"{one.DeclaringType.Name}.{one.Name}").ToList();
        string[] wanted = { "TableKnock.See", "TennisHub.Hear", "RollingBall.See", "TennisSound.Roll", "HeldJitter.IsNews" };
        Check("tennis touch: the hub asks for all of it in every picture", draws.Contains("Touch") && wanted.All(one => touches.Contains(one))
            && hears.Contains("TennisSound.Play") && hears.Contains("BuzzLine.TryFeel"), string.Join(" ", touches));
        List<string> ticks = WiringTests.Calls(WiringTests.Of(typeof(TennisSound), "Tick")).Select(one => one.Name).ToList();
        Check("tennis touch: and a ball that nobody speaks of any more stops rolling", ticks.Contains("StopRoll"));
    }
}
