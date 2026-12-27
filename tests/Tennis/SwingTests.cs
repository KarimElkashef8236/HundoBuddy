using System;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

/// <summary>Whether a bat that is only seen once per picture meets the ball where the real one would have.</summary>
internal static partial class SwingTests
{
    private const double Rim = 0.012;
    private const int Lead = 25; // Steps of 4 ms that a ball is on its way before the bat meets it.

    private static readonly Flight Coming = new();

    public static void Run()
    {
        // The path is a parabola through three pictures, so the moment gets less exact the further they are apart.
        Arcs(36, 3.0, 12.0, true, 0.01, 0.0015);
        Arcs(52, 3.0, 12.0, true, 0.01, 0.00075);
        Arcs(72, 3.0, 12.0, true, 0.01, 0.0007);
        Arcs(90, 3.0, 12.0, true, 0.01, 0.0007);
        Arcs(120, 3.0, 12.0, true, 0.01, 0.0007);
        Arcs(52, 20.0, 20.0, false, 0.04, 0.002);
        Sides();
        StandingStill();
        NewPath();
        PictureRates();
        OverTheRim();
        SpeedOfTheBall();
        Ahead();
        Limits();
        Calm();
        Edges();
    }

    private static int Many(int usual) => TableTennisTests.IsLong ? usual * 12 : usual;

    // ---------- Is the ball met ----------

    // The real swing, looked at every quarter of a millisecond: when the ball touches the blade first.
    private static bool Truth(Arm arm, double from, double to, double rim, out double when)
    {
        const double Step = 0.00025;
        V3 last = SeenFrom(arm.Pose(from), from);
        for (double t = from + Step; t <= to; t += Step)
        {
            V3 now = SeenFrom(arm.Pose(t), t);
            double a = Math.Abs(last.x), b = Math.Abs(now.x);
            bool isFace = a > 0.027 && (b <= 0.027 || last.x * now.x < 0.0) && Outline(now, rim) <= 1.0;
            isFace |= last.x * now.x < 0.0 && Outline(now, rim) <= 1.0; // Right beside the blade a ball of 4 cm touches it, too.
            bool isRim = b < 0.027 && Outline(now, 0.0) <= 1.0 && Outline(last, 0.0) > 1.0;
            if (isFace || isRim)
            {
                when = isFace && a > 0.027 && b <= 0.027 ? t - Step * (0.027 - b) / (a - b) : t;
                return true;
            }
            last = now;
        }
        when = 0.0;
        return false;
    }

    private static V3 SeenFrom(BatPose bat, double t)
    {
        Coming.At(t + Lead * Flight.Step, out V3 p, out _, out _);
        return bat.Way.Back().Turn(p - bat.Place);
    }

    private static double Outline(V3 p, double more) => p.y * p.y / ((0.075 + more) * (0.075 + more)) + p.z * p.z / ((0.079 + more) * (0.079 + more));

    private static void Arcs(int fps, double slowest, double fastest, bool isTrembling, double mostInvented, double mostOff)
    {
        var random = new Random(fps);
        int real = 0, missed = 0, clearly = 0, invented = 0, close = 0, count = Many(400), wrongSide = 0;
        var off = new double[count];
        double worstSpeed = 0.0;
        var swing = new Swing();
        for (int i = 0; i < count; i++)
        {
            Arm arm = Arm.Any(random, Between(random, slowest, fastest));
            BatPose bat = arm.Moving(0.0);
            double r = 0.105 * Math.Sqrt(random.NextDouble()), angle = Between(random, 0, 2 * Math.PI), side = random.Next(2) * 2 - 1;
            V3 normal = bat.Way.Turn(new V3(side, 0, 0));
            V3 ball = bat.Place + bat.Way.Turn(new V3(side * 0.027, r * Math.Cos(angle), r * Math.Sin(angle)));
            V3 speed = normal * -Between(random, 2, 12) + Arm.Direction(random) * Between(random, 0, 2.5);
            if (V3.Dot(speed - bat.Speed - V3.Cross(bat.Turning, ball - bat.Place), normal) > -1.5)
            {
                i--;
                continue;
            }
            Arm.Bring(Coming, ball, speed, default, Lead);
            double picture = 1.0 / fps, first = -(4.0 + random.NextDouble()) * picture;
            bool isReal = Truth(arm, first + 2 * picture, first + 6 * picture, Rim, out double when);
            swing.Restart();
            bool isMet = false;
            Contact contact = default;
            for (int k = 0; k <= 6 && !isMet; k++)
            {
                BatPose shown = arm.Pose(first + k * picture);
                if (isTrembling)
                {
                    Arm.Tremble(random, ref shown);
                }
                swing.Push(first + k * picture, ref shown, false);
                isMet = k > 2 && swing.Find(Coming, -Lead * Flight.Step, Rim, 0.0, out contact);
            }
            if (isReal)
            {
                off[real++] = isMet ? Math.Abs(contact.Shown - when) : 1.0;
                missed += isMet ? 0 : 1;
                clearly += !isMet && Truth(arm, first + 2 * picture, first + 6 * picture, Rim - 0.003, out _) ? 1 : 0;
                if (isMet && Math.Abs(contact.Shown - when) < 0.001)
                {
                    BatPose then = arm.Moving(contact.Shown);
                    wrongSide += contact.IsRed == SeenFrom(then, contact.Shown).x > 0.0 || contact.IsRim ? 0 : 1;
                    worstSpeed = Math.Max(worstSpeed, (contact.BladeSpeed - then.Speed).Len / then.Speed.Len);
                }
            }
            else
            {
                // The hand trembles by a millimetre, so what passes that close to the rim may go either way.
                close += isMet ? 1 : 0;
                invented += isMet && !Truth(arm, first + 2 * picture, first + 6 * picture, Rim + 0.003, out _) ? 1 : 0;
            }
        }
        Array.Sort(off, 0, real);
        string what = isTrembling ? $"arcs of 3 to 12 m/s at {fps} pictures" : $"a smash of 20 m/s at {fps} pictures";
        Check($"tennis swing: {what}: at most 2 % missed, {mostInvented * 100:F0} % invented, on the right side", real > count / 2 && missed <= 0.02 * real && invented <= mostInvented * real && wrongSide == 0,
            $"{real} hits, {missed} missed ({clearly} by more than 3 mm), {close} met that passed by, {invented} of them by more than 3 mm, {wrongSide} on the wrong side");
        Check($"tennis swing: {what}: at the right moment", off[(int)(0.95 * real)] < mostOff, $"median {off[real / 2] * 1000:F2} ms, 95 of 100 {off[(int)(0.95 * real)] * 1000:F2} ms; blade speed off by {worstSpeed * 100:F0} % at most");
    }

    // ---------- Simple cases ----------

    // A bat that moves evenly, pushed at 90 pictures a second from time -0.1 on.
    private static bool Even(Swing swing, V3 at, V3 speed, Rot way, double until, out Contact contact)
    {
        swing.Restart();
        for (double t = -0.1; t < until; t += 1.0 / 90.0)
        {
            var pose = new BatPose { Place = V3.Add(at, speed, t), Way = way };
            swing.Push(t, ref pose, false);
            if (swing.Find(Coming, -Lead * Flight.Step, Rim, 0.0, out contact))
            {
                return true;
            }
        }
        contact = default;
        return false;
    }

    private static void Sides()
    {
        var swing = new Swing();
        var ball = new V3(-1.6, 0, 0.3);
        Arm.Bring(Coming, ball, new V3(-4, 0, 0), new V3(0, 50, 0), Lead);
        bool isRed = Even(swing, ball - new V3(0.027, 0, 0), new V3(5, 0, 0), Rot.None, 0.1, out Contact red);
        Check("tennis swing: the red side forwards", isRed && red.IsRed && red.Normal.x > 0.999 && Math.Abs(red.Impact - 9.0) < 0.05 && Math.Abs(red.Shown) < 1e-4
            && (red.Ball - ball).Len < 0.001 && Math.Abs(red.Arm.x - 0.007) < 1e-9 && !red.IsRim && Math.Abs(red.BallTime - Lead * Flight.Step) < 1e-4
            && Math.Abs(red.BallSpin.y - 50) < 2, $"{red.Shown * 1000:F3} ms, impact {red.Impact:F2}");
        var turned = Rot.FromVector(new V3(0, 0, Math.PI));
        bool isBlack = Even(swing, ball - new V3(0.027, 0, 0), new V3(5, 0, 0), turned, 0.1, out Contact black);
        Check("tennis swing: the black side forwards", isBlack && !black.IsRed && black.Normal.x > 0.999 && Math.Abs(black.Impact - 9.0) < 0.05 && Math.Abs(black.Arm.x - 0.007) < 1e-9);

        // A ball that flies away from the player and is caught up by the bat.
        Arm.Bring(Coming, ball, new V3(2, 0, 0), default, Lead);
        bool isBehind = Even(swing, ball - new V3(0.027, 0, 0), new V3(9, 0, 0), Rot.None, 0.1, out Contact behind);
        Check("tennis swing: a ball that is struck from behind", isBehind && behind.IsRed && behind.Normal.x > 0.999 && Math.Abs(behind.Impact - 7.0) < 0.05, $"impact {behind.Impact:F2}");
        Check("tennis swing: a bat that is slower than the ball doesn't meet it", !Even(swing, ball - new V3(0.4, 0, 0), new V3(1.5, 0, 0), Rot.None, 0.3, out _));
        Check("tennis swing: a bat that passes 10 cm beside the ball doesn't meet it", !Even(swing, ball - new V3(0.027, 0.105, 0), new V3(9, 0, 0), Rot.None, 0.1, out _));
        Check("tennis swing: one that passes 8 cm beside it does, with its rim", Even(swing, ball - new V3(0.027, 0.08, 0), new V3(9, 0, 0), Rot.None, 0.1, out Contact beside) && beside.IsRim);
        Turns();
        Check("tennis swing: a ball that isn't on its way yet isn't met", !StartsLater());
    }

    // A flick of the wrist: the middle of the blade even draws back a little, but its tip strikes.
    private static void Turns()
    {
        var swing = new Swing();
        Arm.Bring(Coming, new V3(-1.6, 0, 0.36), new V3(0.1, 0, 0), default, Lead);
        bool isMet = false;
        Contact tip = default;
        for (double t = -0.055; t < 0.055 && !isMet; t += 1.0 / 90.0)
        {
            var pose = new BatPose { Place = new V3(-1.627 - 0.2 * t, 0, 0.3), Way = Rot.FromVector(new V3(0, 20.0 * t, 0)) };
            swing.Push(t, ref pose, false);
            isMet = swing.Find(Coming, -Lead * Flight.Step, Rim, 0.0, out tip);
        }
        Check("tennis swing: the tip strikes, although the middle draws back", isMet && Math.Abs(tip.Impact - 0.9) < 0.05 && Math.Abs(tip.Turning.y - 20.0) < 0.1 && tip.BladeSpeed.x < 0.0, $"impact {tip.Impact:F2} m/s");
    }

    // The flight begins after the bat has passed.
    private static bool StartsLater()
    {
        var swing = new Swing();
        Coming.Compute(new Launch { P = new V3(-1.6, 0, 0.3), V = new V3(-0.5, 0, 0), By = Side.B, Kind = HitKind.Free });
        bool isMet = false;
        for (double t = -0.1; t < 0.05; t += 1.0 / 90.0)
        {
            var pose = new BatPose { Place = new V3(-1.6 + 9.0 * t, 0, 0.3), Way = Rot.None };
            swing.Push(t, ref pose, false);
            isMet |= swing.Find(Coming, 0.04, Rim, 0.0, out _);
        }
        return isMet;
    }

    private static void StandingStill()
    {
        var ball = new V3(-1.6, 0.02, 0.3);
        Arm.Bring(Coming, ball, new V3(-6, 0, 0), default, Lead);
        bool isMet = Even(new Swing(), new V3(-1.627, 0, 0.3), default, Rot.None, 0.1, out Contact still);
        Check("tennis swing: a bat that stands still is met", isMet && still.BladeSpeed.Len < 1e-9 && still.Turning.Len < 1e-9 && Math.Abs(still.Impact - 6.0) < 0.01 && Math.Abs(still.Arm.y - 0.02) < 0.001, $"impact {still.Impact:F2}");
        Stroke.Strike(still, BatKind.AllRound, Side.A, HitKind.Free, HelpLevel.Off, out Launch away, out _);
        Check("tennis swing: and the ball bounces off it, slower than it came", away.V.x > 2.0 && away.V.x < 6.0, $"{away.V.x:F1} m/s");
    }

    private static void NewPath()
    {
        var ball = new V3(-1.6, 0, 0.3);
        Arm.Bring(Coming, ball, new V3(-0.1, 0, 0), default, Lead);
        bool Jumps(bool isTold)
        {
            var swing = new Swing();
            bool isMet = false;
            for (int k = 0; k < 8; k++)
            {
                var pose = new BatPose { Place = new V3(k < 4 ? -1.9 : -1.3, 0, 0.3), Way = Rot.None };
                if (k == 4 && isTold)
                {
                    swing.Restart();
                }
                double t = -0.04 + k * 0.011;
                swing.Push(t, ref pose, false);
                isMet |= swing.Find(Coming, -Lead * Flight.Step, Rim, 0.0, out _);
                if (k == 4 && isTold && (swing.HasPath || pose.Speed.Len > 0.0))
                {
                    return true;
                }
            }
            return isMet;
        }
        Check("tennis swing: nothing is struck between the old path and the new one", !Jumps(true) && Jumps(false));

        var guess = new Swing();
        var at = new BatPose { Way = Rot.None };
        guess.Push(0.00, ref at, false);
        guess.Push(0.01, ref at, true);
        bool isFirst = guess.IsGuessed;
        guess.Push(0.02, ref at, false);
        bool isSecond = guess.IsGuessed;
        guess.Push(0.03, ref at, false);
        Check("tennis swing: a path is guessed when one of its ends is", isFirst && isSecond && !guess.IsGuessed);
        guess.Push(0.01, ref at, false);
        Check("tennis swing: a clock that is set back starts a new path", !guess.HasPath);
    }

    // ---------- Over the rim ----------

    // Thin strokes, as for a serve with much spin. No ball may be seen in the blade without having been touched.
    private static void OverTheRim()
    {
        double[][] strokes = { new[] { 10.8, -34, 55, 0, -2.4 }, new[] { 7.0, -15, 65, 0, -1.8 }, new[] { 11.0, 50, -30, -5, -0.5 }, new[] { 7.0, 30, -8, -5, -1.0 } };
        var random = new Random(1);
        int deep = 0, touched = 0, rims = 0, count = Many(2000);
        var swing = new Swing();
        for (int i = 0; i < count; i++)
        {
            double[] s = strokes[i % 4];
            double path = s[1] * Math.PI / 180.0;
            Rot way = Rot.FromVector(new V3(0, -s[2] * Math.PI / 180.0, 0));
            var speed = new V3(s[0] * Math.Cos(path), 0, s[0] * Math.Sin(path));
            var ballSpeed = new V3(s[3], 0, s[4]);
            V3 across = V3.Cross(speed - ballSpeed, new V3(0, 1, 0));
            across *= Arm.Normal(random) * 0.025 / across.Len;
            var middle = new V3(-1.6, 0, 0.6);
            V3 ball = middle + way.Turn(new V3(0.027, 0, 0)) + across + new V3(0, Arm.Normal(random) * 0.025, 0);
            Arm.Bring(Coming, ball, ballSpeed, default, Lead);
            double start = -0.09 - random.NextDouble() / 90.0;
            swing.Restart();
            bool isMet = false;
            for (int k = 0; k < 18 && !isMet; k++)
            {
                double t = start + k / 90.0;
                var pose = new BatPose { Place = V3.Add(middle, speed, t), Way = way };
                swing.Push(t, ref pose, false);
                isMet = swing.Find(Coming, -Lead * Flight.Step, Rim, 0.0, out Contact contact);
                rims += isMet && contact.IsRim ? 1 : 0;
            }
            touched += isMet ? 1 : 0;
            double inside = 0.0;
            for (double t = -0.06; !isMet && t < 0.06; t += 0.0002)
            {
                V3 seen = SeenFrom(new BatPose { Place = V3.Add(middle, speed, t), Way = way }, t);
                inside = Outline(seen, 0.0) <= 1.0 ? Math.Max(inside, 0.027 - Math.Abs(seen.x)) : inside;
            }
            deep += inside >= 0.005 ? 1 : 0;
        }
        Check($"tennis swing: of {count} thin strokes none goes through the ball", deep == 0 && touched > count / 2 && touched < count && rims > count / 50, $"{deep} went through, {touched} touched, {rims} of them by the rim");
    }

    private static void Limits()
    {
        var swing = new Swing();
        BatPose pose = default;
        for (int k = 0; k < 5; k++)
        {
            pose = new BatPose { Place = new V3(k * 1.0, 0, 0), Way = Rot.FromVector(new V3(0, 0, k * 2.0)) };
            swing.Push(k * 0.011, ref pose, false);
        }
        Check("tennis swing: no bat is faster than an arm", Math.Abs(pose.Speed.Len - TennisNumbers.MaxBatSpeed) < 1e-9 && Math.Abs(pose.Turning.Len - TennisNumbers.MaxTurning) < 1e-9, $"{pose.Speed.Len:F1} m/s, {pose.Turning.Len:F1} rad/s");
        swing.At(1.0, out BatPose after);
        swing.At(-1.0, out BatPose before);
        Check("tennis swing: asked for another time, it is at the end of its path", (after.Place - pose.Place).Len < 1e-12 && Math.Abs(before.Place.x - 3.0) < 1e-12);

        Arm arm = Arm.Any(new Random(2), 6.0);
        double worst = 0.0, turned = 0.0, tooFast = 0.0, last = 0.0;
        for (int k = -3; k <= 3; k++)
        {
            BatPose shown = arm.Pose(k * 0.011);
            swing.Push(k * 0.011, ref shown, false);
            for (double t = last; k > 0 && t < k * 0.011; t += 0.001)
            {
                swing.At(t, out BatPose there);
                BatPose real = arm.Moving(t);
                worst = Math.Max(worst, (there.Place - real.Place).Len);
                turned = Math.Max(turned, there.Way.After(real.Way.Back()).ToVector().Len);
                tooFast = Math.Max(tooFast, Math.Max((there.Speed - real.Speed).Len, 0.1 * (there.Turning - real.Turning).Len));
            }
            last = Math.Max(0.0, k * 0.011);
        }
        Check("tennis swing: between two pictures it is where the real one is", worst < 0.0005 && turned < 0.0015 && tooFast < 0.15, $"{worst * 1000:F2} mm, {turned * 180 / Math.PI:F2} degrees, {tooFast:F2} m/s");

        Arm.Bring(Coming, new V3(-1.6, 0, 0.3), new V3(-4, 0, 0), default, Lead);
        double at = 10.0;
        Check("tennis swing: no garbage", FlightTests.Allocates(() =>
        {
            at += 0.011;
            var here = new BatPose { Place = new V3(-1.6, 0, 0.3), Way = Rot.None };
            swing.Push(at, ref here, false);
            swing.Find(Coming, at - 0.2, Rim, 0.0, out _);
            swing.Foresee(Coming, at - 0.2, at + 0.03, 0.01, out _);
        }) == 0);
    }
}
