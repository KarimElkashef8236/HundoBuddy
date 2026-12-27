using System;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

/// <summary>A bat whose controller leaves the view of the cameras, or is seen where it can't be.</summary>
internal static class BatTrackTests
{
    private const double Picture = 1.0 / 90.0;

    public static void Run()
    {
        Seen();
        foreach (double lost in new[] { 0.030, 0.050, 0.080, 0.120, 0.200 })
        {
            Lost(lost);
        }
        Jumps();
        Meets();
        Slides();
        Limits();
        Losses();
    }

    private static RawBat Raw(in BatPose pose, bool isValid = true) => new RawBat { Place = pose.Place, Way = pose.Way, IsValid = isValid };

    private static double Between(Rot a, Rot b) => a.After(b.Back()).ToVector().Len;

    // As long as the controller is seen, nothing is changed, and no real stroke is taken for a jump.
    private static void Seen()
    {
        var random = new Random(8);
        int jumps = 0, changed = 0, count = 0;
        foreach (int fps in new[] { 36, 52, 90, 120 })
        {
            for (int i = 0; i < 100; i++)
            {
                Arm arm = Arm.Any(random, BallTests.Between(random, 2, 20));
                var track = new BatTrack();
                double start = -0.2 - random.NextDouble() / fps;
                for (int k = 0; k < 0.4 * fps; k++)
                {
                    BatPose real = arm.Pose(start + (double)k / fps);
                    track.Take(start + (double)k / fps, Raw(real), out BatPose shown, out bool isNew);
                    jumps += isNew != (k == 0) ? 1 : 0;
                    changed += (shown.Place - real.Place).Len > 1e-12 || Between(shown.Way, real.Way) > 1e-6 || !track.MayStrike || track.IsGuessed || track.Solid != 1.0 ? 1 : 0;
                    count++;
                }
            }
        }
        Check("tennis track: a bat that is seen is shown where it is, up to 20 m/s", jumps == 0 && changed == 0, $"{jumps} new paths, {changed} changed, of {count}");
    }

    // The controller is lost for a while at any place of a stroke.
    private static void Lost(double length)
    {
        var random = new Random((int)(length * 1000));
        int wrongState = 0, uneven = 0, slides = 0, restarts = 0, jumps = 0, notBack = 0, fast = 0, swept = 0;
        double farthest = 0.0;
        for (int i = 0; i < 200; i++)
        {
            Arm arm = Arm.Any(random, BallTests.Between(random, 2, 12));
            var track = new BatTrack();
            var swing = new Swing();
            double start = -0.25 - random.NextDouble() * Picture, from = BallTests.Between(random, -0.15, 0.12), lastSeen = 0.0, back = double.NaN, offset = 0.0;
            BatPose before = default, last = default, lastReal = default;
            for (int k = 0; k < 55; k++)
            {
                double t = start + k * Picture;
                bool isSeen = t < from || t >= from + length;
                BatPose real = arm.Pose(t);
                RawBat raw = Raw(real, isSeen);
                track.Take(t, raw, out BatPose shown, out bool isNew);
                if (isNew)
                {
                    swing.Restart();
                }
                swing.Push(t, ref shown, track.IsGuessed);
                V3 way = shown.Place - last.Place, wayBefore = last.Place - before.Place;
                if (!isSeen)
                {
                    bool goesOn = t - lastSeen <= TennisNumbers.GoOn;
                    wrongState += track.IsGuessed != goesOn || track.MayStrike != goesOn || isNew == goesOn || raw.IsValid ? 1 : 0;
                    uneven += goesOn ? (way - wayBefore).Len > 1e-6 ? 1 : 0 : way.Len > 1e-12 ? 1 : 0;
                }
                else
                {
                    wrongState += track.IsGuessed || !track.MayStrike ? 1 : 0;
                    if (k > 0 && double.IsNaN(back) && t >= from + length)
                    {
                        back = t;
                        V3 expected = t - lastSeen <= TennisNumbers.GoOn ? last.Place + wayBefore : last.Place;
                        offset = (expected - real.Place).Len;
                        farthest = Math.Max(farthest, offset);
                        bool isFar = offset > TennisNumbers.FarOff;
                        wrongState += isNew != isFar ? 1 : 0;
                        restarts += isNew ? 1 : 0;
                        slides += isNew ? 0 : 1;
                        // In the first picture it is still where it would have been.
                        jumps += !isNew && (shown.Place - expected).Len > 1e-6 ? 1 : 0;
                        offset = isNew ? 0.0 : offset;
                    }
                    else if (!double.IsNaN(back))
                    {
                        double most = (real.Place - lastReal.Place).Len + 1.5 * offset * Picture / TennisNumbers.SlideBack + 1e-9;
                        jumps += isNew || way.Len > most ? 1 : 0;
                        notBack += t - back >= TennisNumbers.SlideBack && ((shown.Place - real.Place).Len > 1e-12 || Between(shown.Way, real.Way) > 1e-6) ? 1 : 0;
                    }
                    lastSeen = t;
                }
                swept += !isSeen ? 1 : 0;
                fast += shown.Speed.Len > 30.0 || double.IsNaN(shown.Speed.Len) ? 1 : 0;
                before = isNew ? shown : last;
                last = shown;
                lastReal = real;
            }
        }
        string what = $"lost for {length * 1000:F0} ms";
        Check($"tennis track: {what}: goes on, and later stands still and strikes nothing", wrongState == 0 && uneven == 0 && swept > 300, $"{wrongState} wrong, {uneven} uneven of {swept} pictures");
        Check($"tennis track: {what}: comes back without a jump, or on a new path", jumps == 0 && notBack == 0 && fast == 0 && slides > 0, $"{slides} slid back, {restarts} began anew, {jumps} jumps, {notBack} not back; at most {farthest * 100:F0} cm off");
    }

    // A place that no arm could have reached. The ball lies where the bat would have to pass.
    private static void Jumps()
    {
        double fastest = 0.0;
        int met = 0, news = 0, tried = 0;
        var ball = new Flight();
        ball.Compute(new Launch { P = new V3(-1.6, 0, 1.0), V = new V3(0, 0, 1.0), By = Side.B, Kind = HitKind.Free });
        foreach (int fps in new[] { 52, 90, 120 })
        {
            // A jump that stays, one that is over in the next picture, and one that goes back after two.
            foreach (int length in new[] { 100, 1, 2 })
            {
                var track = new BatTrack();
                var swing = new Swing();
                for (int k = 0; k < 24; k++)
                {
                    double t = (double)k / fps;
                    bool isAway = k >= 10 && k < 10 + length;
                    var raw = new RawBat { Place = new V3(isAway ? -1.45 : -1.75, 0, 1.0), Way = Rot.None, IsValid = true };
                    track.Take(t, raw, out BatPose shown, out bool isNew);
                    if (isNew)
                    {
                        swing.Restart();
                        news++;
                    }
                    swing.Push(t, ref shown, track.IsGuessed);
                    fastest = Math.Max(fastest, shown.Speed.Len);
                    met += swing.Find(ball, 0.0, TennisNumbers.Rim(HelpLevel.ALittle), 0.0, out _) ? 1 : 0;
                }
                tried++;
            }
        }
        Check("tennis track: a jump of 30 cm begins a new path and strikes nothing", met == 0 && fastest < 1e-9 && news == tried + 3 + 6 + 6, $"{met} balls struck, bat up to {fastest:F1} m/s, {news} new paths");
    }

    // The five strokes, and the controller is lost somewhere around the contact.
    private static void Meets()
    {
        var random = new Random(3);
        var ball = new Flight();
        string story = "";
        bool isGood = true;
        foreach (double length in new[] { 0.03, 0.05, 0.12 })
        {
            int met = 0, guessed = 0, count = 0;
            foreach ((_, Arm arm, V3 place, _) in SwingTests.Strokes())
            {
                Arm.Bring(ball, place, SwingTests.BallSpeed, SwingTests.BallSpin, 25);
                for (int i = 0; i < 24; i++)
                {
                    var track = new BatTrack();
                    var swing = new Swing();
                    double from = -random.NextDouble() * length, start = -0.18 - random.NextDouble() * Picture;
                    for (int k = 0; k < 26; k++)
                    {
                        double t = start + k * Picture;
                        track.Take(t, Raw(arm.Pose(t), t < from || t >= from + length), out BatPose shown, out bool isNew);
                        if (isNew)
                        {
                            swing.Restart();
                        }
                        swing.Push(t, ref shown, track.IsGuessed);
                        if (track.MayStrike && swing.Find(ball, -0.1, TennisNumbers.Rim(HelpLevel.ALittle), 0.0, out _))
                        {
                            met++;
                            guessed += swing.IsGuessed ? 1 : 0;
                            break;
                        }
                    }
                    count++;
                }
            }
            story += $"{length * 1000:F0} ms: {met} of {count} met, {guessed} guessed; ";
            isGood &= met >= count * (length < 0.1 ? 0.85 : 0.6) && guessed > count / 3;
        }
        Check("tennis track: a bat that goes on still meets the ball", isGood, story);
    }

    // The controller is seen again shortly before the ball, and the bat hurries back to it. Only the arm counts for the ball.
    private static void Slides()
    {
        var random = new Random(5);
        var ball = new Flight();
        int count = 0, unsure = 0, atArm = 0, foreign = 0;
        double most = 0.0, mostShown = 0.0, same = 0.0;
        foreach ((_, Arm arm, V3 place, _) in SwingTests.Strokes())
        {
            Arm.Bring(ball, place, SwingTests.BallSpeed, SwingTests.BallSpin, 25);
            for (int i = 0; i < 200; i++)
            {
                bool isLost = i % 4 != 0;
                double to = -BallTests.Between(random, 0.004, 0.045), from = isLost ? to - BallTests.Between(random, 0.03, 0.09) : to, start = -0.18 - random.NextDouble() * Picture;
                var track = new BatTrack();
                var swing = new Swing();
                double back = double.NaN;
                bool isAnew = false;
                for (int k = 0; k < 26; k++)
                {
                    double t = start + k * Picture;
                    bool isSeen = t < from || t >= to;
                    track.Take(t, Raw(arm.Pose(t), isSeen), out BatPose shown, out bool isNew);
                    if (isNew)
                    {
                        swing.Restart();
                    }
                    if (isSeen && t >= to && double.IsNaN(back))
                    {
                        back = t;
                        isAnew = isNew; // It was too far off to slide.
                    }
                    swing.Push(t, ref shown, track.IsUnsure);
                    if (!swing.Find(ball, -0.1, TennisNumbers.Rim(HelpLevel.ALittle), 0.0, out Contact contact))
                    {
                        continue;
                    }
                    V3 before = contact.BladeSpeed, real = arm.Moving(contact.Shown).Speed;
                    double impact = contact.Impact;
                    track.GiveArmSpeed(ref contact);
                    if (!isLost)
                    {
                        same += (contact.BladeSpeed - before).Len + Math.Abs(contact.Impact - impact);
                    }
                    else if (contact.Shown > back + Picture)
                    {
                        count++;
                        mostShown = Math.Max(mostShown, (before - real).Len);
                        most = Math.Max(most, (contact.BladeSpeed - real).Len);
                        BatPose there = arm.Pose(t);
                        bool isAtArm = (shown.Place - there.Place).Len <= TennisNumbers.Aside && Between(shown.Way, there.Way) <= TennisNumbers.Askew;
                        atArm += isAtArm && !swing.IsGuessed ? 1 : 0;
                        unsure += swing.IsGuessed || isAnew || isAtArm ? 1 : 0;
                        V3 point = contact.BladeSpeed + V3.Cross(contact.Turning, contact.Arm);
                        foreign += Math.Abs(contact.Impact - V3.Dot(point - contact.BallSpeed, contact.Normal)) > 1e-12 ? 1 : 0;
                    }
                    break;
                }
            }
        }
        Check("tennis track: a bat that slides back strikes with the speed of the arm", count > 200 && most < 1.5 && mostShown > 4.0 && foreign == 0,
            $"at most {most:F1} m/s off in {count} strokes, {mostShown:F1} with the slide");
        Check("tennis track: and it still counts as a guess until it is back within 2 cm", unsure == count && atArm > count / 10, $"{unsure} of {count}, {atArm} are sure");
        Check("tennis track: the speed of a bat that was always seen isn't changed by a bit", same == 0.0);
    }

    private static void Limits()
    {
        var track = new BatTrack();
        BatPose shown = default, last = default;
        double fastest = 0.0, turning = 0.0;
        for (int k = 0; k < 12; k++)
        {
            // 29 m/s, and 110 rad/s of turning.
            var raw = new RawBat { Place = new V3(-3.0 + 0.24 * k, 0, 1), Way = Rot.FromVector(new V3(0, 0, 0.92 * k)), IsValid = k < 5 };
            track.Take(k / 120.0, raw, out shown, out _);
            if (k >= 5)
            {
                fastest = Math.Max(fastest, (shown.Place - last.Place).Len * 120.0);
                turning = Math.Max(turning, Between(shown.Way, last.Way) * 120.0);
            }
            last = shown;
        }
        Check("tennis track: goes on no faster than an arm can", Math.Abs(fastest - TennisNumbers.MaxBatSpeed) < 1e-6 && Math.Abs(turning - TennisNumbers.MaxTurning) < 1e-6, $"{fastest:F1} m/s, {turning:F1} rad/s");

        track = new BatTrack();
        track.Take(0.0, new RawBat { Place = new V3(1, 2, 3), Way = Rot.None }, out shown, out bool isNew);
        Check("tennis track: one that was never seen strikes nothing", isNew && !track.MayStrike && track.Solid == 0.5 && shown.Place.y == 2.0);
        for (int k = 1; k < 5; k++)
        {
            track.Take(k * 0.01, new RawBat { Place = new V3(1 + k * 0.05, 2, 3), Way = Rot.None, IsValid = true }, out shown, out isNew);
        }
        track.Take(0.05, new RawBat { Place = new V3(double.NaN, 2, 3), Way = Rot.None, IsValid = true }, out shown, out isNew);
        Check("tennis track: a place that is no number counts as not seen", track.IsGuessed && Math.Abs(shown.Place.x - 1.25) < 1e-9 && !isNew);

        double solid = track.Solid;
        for (double t = 0.06; t < 0.40; t += 0.01)
        {
            track.Take(t, default, out shown, out isNew);
        }
        double faded = track.Solid;
        track.Take(0.40, new RawBat { Place = shown.Place, Way = shown.Way, IsValid = true }, out _, out isNew);
        double rising = track.Solid;
        track.Take(0.52, new RawBat { Place = shown.Place, Way = shown.Way, IsValid = true }, out _, out isNew);
        Check("tennis track: fades when it stands still, and comes back", Math.Abs(solid - 0.7) < 1e-9 && faded == 0.5 && rising > 0.5 && rising < 0.6 && track.Solid == 1.0, $"{solid:F2}, {faded:F2}, {rising:F2}, {track.Solid:F2}");
        track.Restart();
        track.Take(0.53, new RawBat { Place = new V3(9, 9, 9), Way = Rot.None, IsValid = true }, out shown, out isNew);
        Check("tennis track: after a restart it is where the controller is", isNew && shown.Place.x == 9.0 && track.MayStrike);

        double at = 1.0;
        Check("tennis track: no garbage", FlightTests.Allocates(() =>
        {
            at += 0.011;
            track.Take(at, new RawBat { Place = new V3(9, 9, 9), Way = Rot.None, IsValid = (int)(at * 7.0) % 3 != 0 }, out _, out _);
            track.LostWithin(at, 1.0);
        }) == 0);
    }

    private static void Losses()
    {
        var track = new BatTrack();
        for (int k = 0; k <= 100; k++)
        {
            track.Take(k * 0.01, new RawBat { Way = Rot.None, IsValid = k < 20 || k >= 25 && k < 60 || k >= 70 && k < 95 }, out _, out _);
        }
        double all = track.LostWithin(1.0, 1.0), late = track.LostWithin(1.0, 0.35), open = track.LostWithin(1.0, 0.02);
        Check("tennis track: how long it was lost lately", Math.Abs(all - 0.20) < 1e-9 && Math.Abs(late - 0.10) < 1e-9 && Math.Abs(open - 0.02) < 1e-9, $"{all:F2}, {late:F2}, {open:F2} s");
        track.Restart();
        Check("tennis track: that is still known after a new start", Math.Abs(track.LostWithin(1.0, 1.0) - 0.20) < 1e-9);
    }
}
