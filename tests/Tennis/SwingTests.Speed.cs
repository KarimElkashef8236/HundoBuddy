using System;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

// How fast the struck ball gets, and the sound that starts before the stroke.
internal static partial class SwingTests
{
    internal static readonly V3 BallSpeed = new V3(-4, 0, -0.4), BallSpin = new V3(0, -20 * 2 * Math.PI, 0);

    // The five strokes of design_speed.py. Each closes its face so that a perfect swing puts the ball to 0.82 m behind the net.
    internal static (string Name, Arm Arm, V3 Ball, double Speed)[] Strokes()
    {
        var all = new (string, Arm, V3, double)[5];
        int n = 0;
        foreach ((string name, double peak, double time, double up, double z) in new[]
        {
            ("push", 2.2, 0.22, 15.0, 0.12), ("drive", 5.0, 0.22, 35.0, 0.22), ("loop", 10.0, 0.22, 55.0, 0.12), ("flick", 4.0, 0.13, 30.0, 0.20), ("smash", 10.0, 0.20, -10.0, 0.55),
        })
        {
            double best = double.MaxValue;
            for (double close = -50.0; close < 50.0; close += 2.0)
            {
                Arm arm = Arm.Forward(new V3(-1.6, 0, z), peak, time, 0.42, up, close);
                BatPose bat = arm.Moving(0.0);
                V3 normal = bat.Way.Turn(new V3(1, 0, 0)), v = BallSpeed, w = BallSpin, ball = V3.Add(bat.Place, normal, 0.027);
                Ball.RacketHit(Bat.AllRound, ref v, ref w, normal, bat.Speed, bat.Turning, normal * 0.007);
                byte card = Flight.CardOf(new Launch { P = ball, V = v, W = w, By = Side.A }, out V3 at);
                if (card == 0 && Math.Abs(at.x - 0.82) < best)
                {
                    best = Math.Abs(at.x - 0.82);
                    all[n] = (name, arm, ball, v.Len);
                }
            }
            n++;
        }
        return all;
    }

    // One of the five strokes as the game sees it. place: where in a picture the contact is, 0 to 1.
    private static bool Play(Arm arm, int fps, double place, double ahead, bool isSpeedCarried, bool isReported, out Launch hit)
    {
        var swing = new Swing();
        BatPose before = default, now = default;
        for (int k = -4; k < 7; k++)
        {
            double t = (k - place) / fps;
            before = now;
            now = ahead > 0.0 ? arm.Told(t, ahead, isSpeedCarried) : arm.Pose(t);
            BatPose shown = now;
            swing.Push(t, ref shown, false);
            if (swing.Find(Coming, -Lead * Flight.Step, Rim, 0.0, out Contact contact))
            {
                if (isReported)
                {
                    double part = 1.0 - (t - contact.Shown) * fps;
                    contact.BladeSpeed = V3.Add(before.Speed, now.Speed - before.Speed, part);
                    contact.Turning = V3.Add(before.Turning, now.Turning - before.Turning, part);
                }
                return Stroke.Strike(contact, BatKind.AllRound, Side.A, HitKind.Return, HelpLevel.Off, out hit, out _);
            }
        }
        hit = default;
        return false;
    }

    private static void SpeedOfTheBall()
    {
        var all = Strokes();
        bool Judge(bool isReported, out string story)
        {
            bool isGood = true;
            story = "";
            foreach ((string name, Arm arm, V3 ball, double ideal) in all)
            {
                Arm.Bring(Coming, ball, BallSpeed, BallSpin, Lead);
                int lands = 0, struck = 0;
                double widest = 0.0;
                foreach (bool isCarried in new[] { false, true })
                {
                    foreach (int fps in new[] { 120, 90, 72 })
                    {
                        var speeds = new double[24];
                        int landsHere = 0;
                        for (int place = 0; place < 24; place++)
                        {
                            if (Play(arm, fps, (place + 0.5) / 24, 2.0 / fps, isCarried, isReported, out Launch hit))
                            {
                                struck++;
                                speeds[place] = hit.V.Len / ideal;
                                landsHere += Flight.CardOf(hit, out _) == 0 ? 1 : 0;
                            }
                        }
                        lands += landsHere;
                        Array.Sort(speeds);
                        widest = Math.Max(widest, speeds[22] / speeds[1] - 1.0);
                    }
                }
                story += $"{name} {100.0 * lands / 144:F0} % land, {100 * widest:F0} % apart; ";
                isGood &= struck == 144 && widest < 0.15 && lands >= 144 * (name == "push" ? 0.85 : 0.95);
            }
            return isGood;
        }
        bool isOurs = Judge(false, out string ours), isTheirs = Judge(true, out string theirs);
        Check("tennis swing: the ball gets the speed that is seen, wherever in a picture it is struck", isOurs, ours);
        Check("tennis swing: which the speed of the driver would not do", !isTheirs, theirs);
    }

    // One swing, seen at different picture rates, has to put the ball to the same place.
    private static void PictureRates()
    {
        // The push is slow, so half of its speed comes from a stretch of 57 ms, and that has more pictures in it at a higher rate.
        double usual = Apart(new[] { 72, 90, 120 }, "push", false, out int struck), push = Apart(new[] { 72, 90, 120 }, "push", true, out int pushed);
        double slow = Apart(new[] { 36, 120 }, "", false, out int struckToo);
        Check("tennis swing: from 72 to 120 pictures a second the ball lands at the same place", struck == 96 && usual < 0.08, $"{struck} of 96, up to {usual * 100:F1} cm apart");
        Check("tennis swing: also that of a slow push", pushed == 24 && push < 0.10, $"{pushed} of 24, up to {push * 100:F1} cm apart");
        Check("tennis swing: at 36 nearly there", struckToo == 80 && slow < 0.25, $"{struckToo} of 80, up to {slow * 100:F1} cm apart");
    }

    /// <param name="isOnly">Only the stroke of this name, or all but that.</param>
    private static double Apart(int[] rates, string name, bool isOnly, out int struck)
    {
        double worst = 0.0;
        struck = 0;
        foreach ((string stroke, Arm arm, V3 ball, _) in Strokes())
        {
            if (stroke == name != isOnly)
            {
                continue;
            }
            Arm.Bring(Coming, ball, BallSpeed, BallSpin, Lead);
            double least = double.MaxValue, most = double.MinValue;
            foreach (int fps in rates)
            {
                for (int place = 0; place < 8; place++)
                {
                    if (Play(arm, fps, (place + 0.5) / 8, 0.0, false, false, out Launch hit))
                    {
                        Flight.CardOf(hit, out V3 at);
                        least = Math.Min(least, at.x);
                        most = Math.Max(most, at.x);
                        struck++;
                    }
                }
            }
            worst = Math.Max(worst, most - least);
        }
        return worst;
    }

    // ---------- The sound that is started before the stroke ----------

    private static void Ahead()
    {
        var random = new Random(3);
        int real = 0, seen = 0, early = 0, wrong = 0, others = 0;
        double worst = 0.0;
        foreach ((_, Arm arm, V3 ball, _) in Strokes())
        {
            for (int i = 0; i < 40; i++)
            {
                bool isBeside = i % 4 == 3;
                Arm.Bring(Coming, ball + new V3(0, isBeside ? 0.12 : Between(random, -0.03, 0.03), 0), BallSpeed, BallSpin, Lead);
                var swing = new Swing();
                double place = random.NextDouble();
                for (int k = -4; k <= 0; k++)
                {
                    BatPose pose = arm.Pose((k - place) / 90.0);
                    swing.Push((k - place) / 90.0, ref pose, false);
                }
                bool isSeen = swing.Foresee(Coming, -Lead * Flight.Step, 0.03, 0.015, out Contact soon);
                if (isBeside)
                {
                    others++;
                    wrong += isSeen ? 1 : 0;
                    continue;
                }
                real++;
                seen += isSeen ? 1 : 0;
                worst = Math.Max(worst, isSeen ? Math.Abs(soon.Shown) : 0.0);
                early += swing.Foresee(Coming, -Lead * Flight.Step, -0.0005, 0.015, out _) ? 1 : 0;
            }
        }
        Check("tennis swing: a stroke is foreseen in the picture before it", seen >= 0.97 * real && wrong == 0 && early == 0 && worst < 0.002, $"{seen} of {real}, {wrong} of {others} beside; at most {worst * 1000:F1} ms off");
    }
}
