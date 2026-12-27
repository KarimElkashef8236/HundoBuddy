using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

// The speed of a slow bat, which is taken from a longer stretch of its way.
internal static partial class SwingTests
{
    private static void Calm()
    {
        IsExact();
        Trembling();
        HeldAndPushed();
        PushesAndCatches();
        FastIsUnchanged();
    }

    // A way that is a parabola comes out as it is, wherever on the bat one asks, also with uneven pictures.
    private static void IsExact()
    {
        var random = new Random(5);
        double worst = 0.0;
        for (int i = 0; i < Many(200); i++)
        {
            V3 Some(double size) => new V3(Between(random, -size, size), Between(random, -size, size), Between(random, -size, size));
            V3 place = Some(2.0), speed = Some(3.0), pull = Some(20.0);
            var way = new CalmWay();
            double t = 1234.5;
            for (int k = 0; k < 40; k++)
            {
                t += Between(random, 0.005, 0.020);
                double u = t - 1235.0;
                way.Push(t, place + speed * u + pull * (0.5 * u * u), Rot.None);
            }
            double asked = t - Between(random, 0.0, 0.03), then = asked - 1235.0;
            V3 on = Some(0.08);
            bool isThere = way.At(asked, 0.057, 3, on, out CalmPose pose);
            worst = Math.Max(worst, isThere ? (pose.Speed - (speed + pull * then)).Len + (pose.Pull - pull).Len * 0.01 : 1.0);
            worst = Math.Max(worst, (pose.Place - (place + speed * then + pull * (0.5 * then * then) + on)).Len);
        }
        var turning = new CalmWay();
        for (int k = 0; k < 10; k++)
        {
            turning.Push(k * 0.01, default, Rot.FromVector(new V3(0, 0, 2.0 * k * 0.01)));
        }
        turning.At(0.09, 0.057, 3, new V3(1, 0, 0), out CalmPose round);
        double tangent = (round.Speed - new V3(-2.0 * Math.Sin(0.18), 2.0 * Math.Cos(0.18), 0)).Len;
        Check("tennis swing: the evened way of a bat is exact when there is nothing to even", worst < 1e-6 && (round.Turning - new V3(0, 0, 2)).Len < 1e-9 && tangent < 0.002,
            $"off by {worst:E1}, turning by {tangent * 1000:F1} mm/s");
        var few = new CalmWay();
        few.Push(0.0, default, Rot.None);
        few.Push(0.01, default, Rot.None);
        bool isEmpty = !few.At(0.01, 0.057, 3, default, out _);
        few.Push(0.02, default, Rot.None);
        few.Push(0.005, default, Rot.None);
        Check("tennis swing: and there is none before three pictures, or after the clock was set back", isEmpty && !few.At(0.005, 0.057, 3, default, out _));
    }

    // How much the bat trembles is measured while it is held, and only then.
    private static void Trembling()
    {
        double Held(bool isShaky, double until, Swing bat, double from, Func<double, BatPose> wanted)
        {
            var hand = new ShakyBat(new Random(3), 90.0);
            for (double t = from; t < until; t += 1.0 / 90.0)
            {
                RawBat raw = hand.Seen(wanted, t);
                BatPose pose = isShaky ? new BatPose { Place = raw.Place, Way = raw.Way } : wanted(t);
                bat.Push(t, ref pose, false);
            }
            return bat.Jitter * 1000.0;
        }
        BatPose Still(double t) => new BatPose { Place = new V3(-1.6, 0, 0.2), Way = Rot.None };
        BatPose Swung(double t) => new BatPose { Place = new V3(-1.6 + 0.3 * Math.Sin(9.0 * t), 0, 0.2), Way = Rot.None };
        var calm = new Swing();
        double perfect = Held(false, 2.0, calm, 0.0, Still);
        var bat = new Swing();
        double early = Held(true, 0.3, bat, 0.0, Still), known = Held(true, 2.0, bat, 0.3, Still), after = Held(true, 3.0, bat, 2.0, Swung);
        bat.Restart();
        double restarted = bat.Jitter * 1000.0, never = Held(true, 3.0, new Swing(), 0.0, Swung);
        Check("tennis swing: how much a bat trembles is measured while it is held, and only then",
            perfect == 0.0 && early == 0.0 && known is > 0.3 and < 1.0 && Math.Abs(after - known) < 0.15 * known && restarted == after && never == 0.0,
            $"{perfect:F2} for perfect poses, {early:F2} after 0.3 s, {known:F2} mm after 2 s, {after:F2} after strokes, {restarted:F2} after a new start, {never:F2} for one that is never held");

        // A wrist trembles, too. The edge of the blade shows that and its middle doesn't.
        var random = new Random(8);
        var turned = new HeldJitter();
        var way = new CalmWay();
        for (int k = 0; k < 200; k++)
        {
            way.Push(k / 90.0, default, Rot.FromVector(new V3(Arm.Normal(random), Arm.Normal(random), Arm.Normal(random)) * 0.002));
            bool isSeen = way.IsSeen(TennisNumbers.CalmAfter, default, out double middle, out _) & way.IsSeen(TennisNumbers.CalmAfter, HeldJitter.Aside, out double aside, out _);
            if (isSeen)
            {
                turned.See(1.0 / 90.0, 0.0, middle, aside);
            }
        }
        double edge = turned.At(0.0707) * 1000.0, half = turned.At(0.0354) * 1000.0;
        Check("tennis swing: and the more so the further from its middle, when it is the wrist that trembles", turned.Size == 0.0 && edge is > 0.08 and < 0.17 && Math.Abs(half / edge - 0.5) < 0.01,
            $"{turned.Size * 1000:F2} mm in the middle, {half:F2} and {edge:F2} beside it");
    }

    /// <summary>One way of moving the bat along the table: where it is and how fast, and when the ball meets it.</summary>
    private sealed class Move
    {
        public string Name;
        public Func<double, double> Place, Speed;
        public double Meets, Worse;
    }

    // Speeds up and slows down again like a bell, fastest at 0.
    private static Move Push(string name, double peak, double seconds, double meets, double worse = 0.0) => new Move
    {
        Name = name, Meets = meets, Worse = worse,
        Place = t =>
        {
            double x = Math.Max(0.0, Math.Min(1.0, t / seconds + 0.5));
            return peak * seconds * 16.0 * (x * x * x / 3.0 - x * x * x * x / 2.0 + x * x * x * x * x / 5.0);
        },
        Speed = t =>
        {
            double x = Math.Max(0.0, Math.Min(1.0, t / seconds + 0.5));
            return peak * 16.0 * x * x * (1.0 - x) * (1.0 - x);
        },
    };

    // Gives way to the ball: from standing to its speed within so many seconds.
    private static Move Catch(string name, double speed, double seconds, double meets) => new Move
    {
        Name = name, Meets = meets,
        Place = t => t <= 0.0 ? 0.0 : t < seconds ? 0.5 * speed * t * t / seconds : speed * (Math.Min(t, 0.25) - 0.5 * seconds),
        Speed = t => t <= 0.0 || t > 0.25 ? 0.0 : speed * Math.Min(1.0, t / seconds),
    };

    // How wrong the speed of the blade is when the ball meets it, on average: with three pictures, and as it is. The bat was held before.
    private static void Compare(Move move, bool isShaky, double rate, int count, out double three, out double now, out double mean)
    {
        double before = 0.0, after = 0.0, sum = 0.0;
        int met = 0;
        Arm.Bring(Coming, new V3(-1.6 + Swing.Reach, 0, 0.2), new V3(-6, 0, 0), default, Lead);
        for (int i = 0; i < count; i++)
        {
            var random = new Random(i);
            var hand = new ShakyBat(random, rate);
            var bat = new Swing();
            double place = random.NextDouble();
            BatPose Wanted(double t) => new BatPose { Place = new V3(-1.6 + move.Place(t + move.Meets) - move.Place(move.Meets), 0, 0.2), Way = Rot.None };
            for (int k = -(int)(1.2 * rate); k < 0.15 * rate; k++)
            {
                double t = (k - place) / rate;
                BatPose pose = Wanted(t);
                if (isShaky)
                {
                    RawBat raw = hand.Seen(Wanted, t);
                    pose = new BatPose { Place = raw.Place, Way = raw.Way };
                }
                bat.Push(t, ref pose, false);
                if (t < -0.09 || !bat.Find(Coming, -Lead * Flight.Step, Rim, 0.0, out Contact contact))
                {
                    continue;
                }
                const double H = 1e-4;
                double real = isShaky ? (hand.Real(Wanted, contact.Shown + H).Place.x - hand.Real(Wanted, contact.Shown - H).Place.x) / (2.0 * H) : move.Speed(contact.Shown + move.Meets);
                bat.At(contact.Shown, out BatPose pictures);
                Contact plain = contact;
                plain.SetBlade(pictures.Speed, pictures.Turning);
                before += (plain.PointSpeed.x - real) * (plain.PointSpeed.x - real);
                after += (contact.PointSpeed.x - real) * (contact.PointSpeed.x - real);
                sum += contact.PointSpeed.x;
                met++;
                break;
            }
        }
        three = met == count ? Math.Sqrt(before / met) : double.NaN;
        now = met == count ? Math.Sqrt(after / met) : double.NaN;
        mean = sum / met;
    }

    // A bat that is only held or evenly pushed, seen through a trembling hand and headset.
    private static void HeldAndPushed()
    {
        double Pushed(double speed, double t) => speed * Math.Max(-0.4, Math.Min(0.2, t));
        var held = new Move { Place = _ => 0.0, Speed = _ => 0.0 };
        var pushed = new Move { Place = t => Pushed(1.0, t), Speed = _ => 1.0 };
        string told = "";
        bool isCalm = true;
        foreach (double rate in new[] { 72.0, 90.0, 120.0 })
        {
            Compare(held, true, rate, Many(300), out double heldBefore, out double heldNow, out double heldAt);
            Compare(pushed, true, rate, Many(300), out double pushedBefore, out double pushedNow, out double pushedAt);
            isCalm &= heldNow < 0.072 && heldNow < 0.84 * heldBefore && pushedNow < 0.84 * pushedBefore && Math.Abs(heldAt) < 0.01 && Math.Abs(pushedAt - 1.0) < 0.05;
            told += $"{rate:F0} a second: held {heldBefore:F3} -> {heldNow:F3} m/s, pushed {pushedBefore:F3} -> {pushedNow:F3}; ";
        }
        Check("tennis swing: the speed of a held or evenly pushed bat trembles clearly less than with three pictures", isCalm, told);
    }

    /// <summary>
    /// A short push and a soft catch are over before the longer stretch is, so its speed is wrong for them. They are never read
    /// worse than with three pictures.
    ///
    /// With a trembling headset there is one moment in which that can't be quite so: the hand has begun to move less time ago
    /// than the headset takes to show it. Both ways then miss half of the speed. And a very soft push that meets the ball before
    /// it is at its fastest can be read worse by a tenth, which is a few millimetres a second.
    /// </summary>
    private static void PushesAndCatches()
    {
        Move[] moves =
        {
            Push("jab, before its peak", 1.4, 0.10, -0.025, 0.06), Push("jab at its peak", 1.4, 0.10, 0.0), Push("jab, after its peak", 1.4, 0.10, 0.025),
            Push("push, before its peak", 1.4, 0.16, -0.04, 0.01), Push("push at its peak", 1.4, 0.16, 0.0), Push("push, after its peak", 1.4, 0.16, 0.04),
            Push("soft push", 0.7, 0.16, 0.04), Push("soft push, before its peak", 0.7, 0.16, -0.048, 0.08), Push("short soft push, before its peak", 0.7, 0.10, -0.03, 0.12),
            Push("short tap, before its peak", 0.5, 0.10, -0.02, 0.08), Push("drive", 6.0, 0.20, 0.0), Catch("catch", -2.0, 0.02, 0.03), Catch("softer catch", -2.0, 0.05, 0.03),
        };
        foreach (bool isShaky in new[] { false, true })
        {
            string worse = "", told = "";
            foreach (Move move in moves)
            {
                foreach (double rate in TableTennisTests.IsLong ? new[] { 72.0, 90.0, 120.0 } : new[] { 90.0 })
                {
                    Compare(move, isShaky, rate, Many(150), out double three, out double now, out _);
                    // At 72 pictures a second the start of a catch is as late as that of a jab.
                    double most = three * (1.0 + (isShaky ? Math.Max(move.Worse, rate < 80.0 ? 0.03 : 0.01) : 0.0)) + 0.0005;
                    worse += now <= most ? "" : $"{move.Name} at {rate:F0}: {three:F3} -> {now:F3}; ";
                    told += $"{move.Name} {three:F2} -> {now:F2}; ";
                }
            }
            Check($"tennis swing: a short push and a soft catch are read no worse than with three pictures, {(isShaky ? "with a trembling headset" : "with perfect poses")}", worse == "", worse == "" ? told : worse);
        }
    }

    // Without any trembling there is nothing to even, so nothing about a stroke changes, to the last bit.
    private static void FastIsUnchanged()
    {
        int strokes = 0, changed = 0;
        foreach (double peak in new[] { 1.0, 5.0, 10.0 })
        {
            for (int i = 0; i < 40; i++)
            {
                Arm arm = Arm.Forward(new V3(-1.6, 0, 0.2), peak, 0.22, 0.42, 30.0, 10.0);
                BatPose there = arm.Moving(0.0);
                Arm.Bring(Coming, V3.Add(there.Place, there.Way.Turn(new V3(1, 0, 0)), Swing.Reach), BallSpeed, BallSpin, Lead);
                var bat = new Swing();
                for (int k = -60; k < 6; k++)
                {
                    double t = (k - i / 40.0) / 90.0;
                    BatPose pose = arm.Pose(t);
                    bat.Push(t, ref pose, false);
                    if (k < -8 || !bat.Find(Coming, -Lead * Flight.Step, Rim, 0.0, out Contact contact))
                    {
                        continue;
                    }
                    bat.At(contact.Shown, out BatPose three);
                    strokes++;
                    changed += contact.BladeSpeed.Equals(three.Speed) && contact.Turning.Equals(three.Turning) ? 0 : 1;
                    break;
                }
            }
        }
        Check("tennis swing: with perfect poses every stroke is as it was, to the last bit", strokes == 120 && changed == 0, $"{changed} of {strokes} changed");
    }

    // A bat that stands still and is struck so many metres beside its blade.
    private static bool Beside(double y, double z, double lean, out Contact contact)
    {
        var swing = new Swing();
        Arm.Bring(Coming, new V3(-1.6 + Swing.Reach, y, 0.2 + z), new V3(-6, 0, 0), default, Lead);
        contact = default;
        bool isMet = false;
        for (int k = -6; k < 4 && !isMet; k++)
        {
            var pose = new BatPose { Place = new V3(-1.6, 0, 0.2), Way = Rot.None };
            swing.Push(k / 90.0, ref pose, false);
            isMet = swing.Find(Coming, -Lead * Flight.Step, TennisNumbers.Rim(HelpLevel.Off), lean, out contact);
        }
        return isMet;
    }

    // Beside the blade the edge pushes the ball outwards.
    private static void Edges()
    {
        string told = "";
        double wrong = 0.0, none = 0.0, last = 0.0;
        bool isOutwards = true;
        foreach (double d in new[] { 0.002, 0.006, 0.0115 })
        {
            foreach ((double y, double z) in new[] { (0.0, Swing.HalfLong + d), (0.0, -Swing.HalfLong - d), (Swing.HalfAcross + d, 0.0), (-Swing.HalfAcross - d, 0.0) })
            {
                double lean = Math.Asin(d / Ball.R);
                bool isMet = Beside(y, z, 1.0, out Contact real);
                wrong = Math.Max(wrong, isMet && real.IsRim ? Math.Abs(Math.Acos(real.Normal.x) - lean) : 9.0);
                isOutwards &= real.Normal.y * y + real.Normal.z * z > 0.0 && Math.Abs(real.Normal.Len - 1.0) < 1e-9;
                foreach (HelpLevel help in new[] { HelpLevel.ALittle, HelpLevel.ALot })
                {
                    none = Math.Max(none, Beside(y, z, TennisNumbers.Lean(help), out Contact clean) && clean.IsRim ? (clean.Normal - new V3(1, 0, 0)).Len : 9.0);
                }
                last = lean;
            }
            told += $"{d * 1000:F0} mm: {last * 180.0 / Math.PI:F0} degrees; ";
        }
        Check("tennis swing: beside the blade the edge pushes the ball outwards, as far as it is beside it", wrong < 0.02 && isOutwards, told + $"off by {wrong * 180.0 / Math.PI:F2}");
        Check("tennis swing: but only without help. Otherwise the edge is clean, as far as it reaches", none < 1e-9 && TennisNumbers.Lean(HelpLevel.Off) == 1.0, $"{none:E1}");
        Beside(0.0, Swing.HalfLong - 0.004, 1.0, out Contact inside);
        Check("tennis swing: on the blade nothing leans", !inside.IsRim && (inside.Normal - new V3(1, 0, 0)).Len < 1e-9);

        // How the handle shakes, against the bat that was measured, and what counts as brushed.
        double Ring(double along) => new Contact { Along = along }.Ring;
        Check("tennis swing: the bat shakes least a little above its middle, and most at the rim", Math.Abs(Ring(0.019) - 0.2) < 1e-9 && Math.Abs(Ring(0.0) - 0.6) < 0.001 && Ring(0.057) == 1.0 && Ring(-0.07) == 1.0
            && new Contact { Along = 0.019, Across = 0.045 }.Ring == 1.0);
        double Brushed(V3 blade, V3 spin)
        {
            var contact = new Contact { BallSpeed = new V3(-6, 0, 0), BallSpin = spin, Normal = new V3(1, 0, 0) };
            contact.SetBlade(blade, default);
            return contact.Brush;
        }
        double usual = TennisNumbers.OwnBrush;
        double held = Brushed(default, default), pushed = Brushed(new V3(6, 0, 0), default), up = Brushed(new V3(0, 0, 9), default);
        Check("tennis swing: a ball is brushed when the rubber slides along it faster than it meets it", held == 0.0 && pushed == 0.0 && Math.Abs(up - 0.6) < 1e-9, $"{up:F2}");
        // 60 turns a second against a bat that is held, pushed straight, and swung up as for a loop.
        var many = new V3(0, -2.0 * Math.PI * 60.0, 0);
        double block = Brushed(default, many), push = Brushed(new V3(2, 0, 0.5), many), loop = Brushed(new V3(3, 0, 11), many);
        TennisNumbers.OwnBrush = 1e9;
        double was = Brushed(new V3(0, 0, 1e-6), many);
        TennisNumbers.OwnBrush = usual;
        Check("tennis swing: a block of a ball with much spin isn't brushed, only a blade that moves along its face brushes", block == 0.0 && push < 0.2 && loop > 0.5 && was > 0.5,
            $"held {block:F2} (as in 0.7.0 {was:F2}), pushed {push:F2}, swung up {loop:F2}");
    }
}
