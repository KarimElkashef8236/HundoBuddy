using System;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

/// <summary>What one hears of a ball that rolls on the bat, and what the log says of a bat that is only held.</summary>
internal static partial class LyingTests
{
    private static void IsHeard()
    {
        var home = new V3(-1.8, 0.1, 0.3);
        string wrong = "", told = "";
        foreach (double rate in new[] { 72.0, 90.0, 120.0 })
        {
            var rolling = new RollingBall();
            double still = 0.0, fastest = 0.0, off = 0.0, after = 0.0, leftAt = double.NaN, evened = 0.0;
            V3 last = default;
            bool hasLast = false;
            // It lies there, and then the bat is tipped by 6 degrees and it rolls off.
            Laid(rate, 1, false, home, t => new BatPose { Place = home, Way = Rot.FromVector(new V3(Math.Min(1.0, t / 0.2) * 0.105, 0, 0)).After(Level) }, 3.0, (pc, since) =>
            {
                double heard = rolling.See(pc.Shown, in pc.Picture);
                V3 on = pc.Picture.MyBat.Way.Back().Turn(pc.Picture.Ball - pc.Picture.MyBat.Place);
                double real = hasLast && pc.Picture.IsBallHeld ? (on - last).Len * rate : 0.0;
                last = on;
                hasLast = pc.Picture.IsBallHeld;
                still = since > -0.5 && since < 0.0 ? Math.Max(still, heard) : still;
                leftAt = double.IsNaN(leftAt) && since > 0.0 && !pc.Picture.IsBallHeld ? since : leftAt;
                if (since > 0.0 && double.IsNaN(leftAt))
                {
                    fastest = Math.Max(fastest, heard);
                    evened += (real - evened) * Math.Min(1.0, 25.0 / rate);
                    off = Swing.IsWithin(on.y, on.z, 0.0) ? Math.Abs(heard / evened - 1.0) : off; // The last one before the edge.
                }
                after = since > leftAt + 0.25 && since < leftAt + 0.4 ? Math.Max(after, heard) : after;
            }).Run(5.0);
            wrong += still == 0.0 && fastest is > 0.15 and < 1.0 && off < 0.15 && after == 0.0 && leftAt < 1.5 ? "" : $"at {rate}: {still:F3}, {fastest:F2}, {off:F3}, {after:F3}; ";
            told += $"{fastest:F2} ";
        }
        Check("tennis lying: a ball that lies still is silent, one that rolls is heard as fast as it rolls, and soon not any more when it has left", wrong == "",
            wrong == "" ? $"{told}m/s at most" : wrong);

        // The hand holds the ball and carries it past the blade, or bounces it there.
        double passing = 0.0;
        var by = new RollingBall();
        for (int i = 0; i < 200; i++)
        {
            double t = i / 90.0;
            var picture = new Picture
            {
                MyBat = new BatPose { Place = home, Way = Level }, HasBall = true, IsBallHeld = i < 100,
                Ball = home + new V3(0.02, 0.0, i < 100 ? Swing.Reach + 0.05 * Math.Sin(7.0 * t) : Swing.Reach + Math.Abs(0.05 * Math.Sin(20.0 * t))),
            };
            passing = Math.Max(passing, by.See(t, in picture));
        }
        Check("tennis lying: a ball in the hand, or one that bounces on the bat, doesn't roll", passing == 0.0, $"{passing:F3}");
        // The machine doesn't call its ball held when it lies on the bat.
        double rolls = 0.0;
        for (int i = 0; i < 60; i++)
        {
            var picture = new Picture { MyBat = new BatPose { Place = home, Way = Level }, HasBall = true };
            picture.Ball = home + Level.Turn(new V3(Swing.Reach, -0.05 + 0.2 * i / 90.0 * 0.5, 0.0));
            rolls = by.See(10.0 + i / 90.0, in picture);
        }
        Check("tennis lying: one of the machine is heard, too, when it rolls", Math.Abs(rolls - 0.1) < 0.005, $"{rolls:F3}");
        double quiet = TennisNotes.OfRoll(0.05, out float low), loud = TennisNotes.OfRoll(0.5, out float high);
        Check("tennis lying: faster is louder and higher, and always quieter than a stroke", quiet > 0.0 && loud > 2.0 * quiet && high > 1.3f * low && loud <= 0.3
            && TennisNotes.OfRoll(0.0, out _) == 0f && TennisNotes.OfRoll(double.NaN, out _) is 0f or float.NaN, $"{quiet:F2} and {loud:F2}, {low:F2} and {high:F2}");
    }

    private static void TremblingIsTold()
    {
        var home = new V3(-1.8, 0.1, 0.3);
        double now = 0.0, exact = 0.0;
        Laid(90.0, 2, true, home, _ => new BatPose { Place = home, Way = Level }, 1.0, (pc, _) => now = pc.Picture.MyTremble).Run(4.0);
        Laid(90.0, 2, false, home, _ => new BatPose { Place = home, Way = Level }, 1.0, (pc, _) => exact = pc.Picture.MyTremble).Run(4.0);
        var machine = new Machine(MachineProgram.Easy, Side.A, HelpLevel.ALittle, BatKind.AllRound, 1);
        var hand = new ShakyBat(new Random(2), 90.0);
        for (int i = 0; i < 360; i++)
        {
            double shown = 10.0 + i / 90.0;
            machine.Frame(new FrameInput { Now = shown, Shown = shown, Rate = 90, IsReady = true, Bat = hand.Seen(_ => new BatPose { Place = home, Way = Level }, shown) });
        }
        double alone = machine.Picture.MyTremble;
        Check("tennis lying: how much a held bat trembles is known in a match and with the machine", now is > 0.0003 and < 0.001 && alone is > 0.0003 and < 0.001 && exact < 1e-9,
            $"{now * 1000:F2} and {alone * 1000:F2} mm, {exact * 1000:F2} for perfect poses");

        double told = 0.0, at = 0.0;
        string lines = "";
        foreach ((double when, double trembles) in new[] { (1.0, 0.0), (2.0, 0.0006), (3.0, 0.002), (50.0, 0.0007), (70.0, 0.0007), (71.0, 0.0010), (72.0, 0.0011), (131.0, 0.0010), (133.0, 0.0005) })
        {
            lines += HeldJitter.IsNews(trembles, when, ref told, ref at) ? $"{when} " : "";
        }
        Check("tennis lying: it goes to the log when it is known, and when it has changed clearly, at most once a minute", lines == "2 71 133 ", lines);
    }
}
