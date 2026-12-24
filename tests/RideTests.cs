using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>Riding in something another player drives (SmoothRide): the line it is shown on, and the clock it is shown by.</summary>
internal static class RideTests
{
    public static void Run()
    {
        Steady();
        Corners();
        Straight();
        UnevenTimes();
        StopAndGo();
        Odd();
        Turning();
        Clock();
        Delay();
        Gliding();
        Walking();
        Throttle();
    }

    /// <summary>What a bump may do to the Cyclops, see ShipSteady.</summary>
    private static void Steady()
    {
        Vector3 Keep(Vector3 was, Vector3 now) => ShipSteady.Keep(was, now, ShipSteady.MostGain);
        Vector3 ahead = new(0f, 0f, 10f);
        Check("steady ship: the engine and a fall change nothing", Keep(ahead, new(0f, 0f, 10.12f)) == new Vector3(0f, 0f, 10.12f)
            && Keep(new(0f, -5f, 0f), new(0f, -5.2f, 0f)) == new Vector3(0f, -5.2f, 0f));
        Check("steady ship: it still stops at a rock, and glances off it", Keep(ahead, Vector3.zero) == Vector3.zero
            && Keep(ahead, new(6f, 0f, -3f)) == new Vector3(6f, 0f, -3f));
        Vector3 thrown = Keep(Vector3.zero, new(30f, 0f, 40f));
        Check("steady ship: a lying ship isn't thrown, but it is nudged that way",
            Math.Abs(thrown.magnitude - ShipSteady.MostGain) < 0.001f && Vector3.Angle(thrown, new(30f, 0f, 40f)) < 0.1f);
        Check("steady ship: what flies up in the air falls as fast as ever", ShipSteady.MostGain > 9.81f * 0.02f * 1.4f);
    }

    /// <summary>What Nitrox notes about a friend at the helm, with the installed Nitrox.</summary>
    private static void Throttle()
    {
        WireTests.LoadNitrox();
        bool found = NitroxBridge.ResolveThrottle();
        Type type = Assembly.Load("NitroxClient").GetType("NitroxClient.MonoBehaviours.Vehicles.CyclopsMovementReplicator", true);
        var replicator = (Component)FormatterServices.GetUninitializedObject(type);
        bool before = found && NitroxBridge.ThrottleApplied(replicator);
        if (found)
        {
            // Not with SetValue, which would first run Nitrox's own setup of this type, and that needs Unity.
            AccessTools.FieldRefAccess<object, bool>(AccessTools.Field(type, "throttleApplied"))(replicator) = true;
        }
        Check("Nitrox: a friend pushing the ship's stick is noticed", found && !before && NitroxBridge.ThrottleApplied(replicator));
    }

    private static void Gliding()
    {
        float last = 1, worst = 0;
        for (int i = 0; i <= 100; i++)
        {
            float left = RideTrack.GlideLeft(i / 100f);
            worst = Math.Max(worst, last - left);
            last = left;
        }
        Check("ride: a new pilot's ship is glided to, not jumped to", RideTrack.GlideLeft(0) == 1 && Math.Abs(last) < 1e-5 && worst < 0.02f
            && RideTrack.GlideLeft(-1) == 1 && Math.Abs(RideTrack.GlideLeft(9)) < 1e-5);
    }

    /// <summary>Walking in physics steps, shown in frames that don't quite keep the same time.</summary>
    private static void Walking()
    {
        foreach (double hz in new[] { 90.0, 60.0, 45.0 })
        {
            const double step = 1 / 90.0, speed = 2.1;
            var random = new System.Random(4);
            var smooth = new List<double>();
            var plain = new List<double>();
            double time = 0, last = 0, lastPlain = 0;
            for (int i = 0; i < 900; i++)
            {
                double frame = 1 / hz + (random.NextDouble() - 0.5) * 0.002;
                time += frame;
                int steps = (int)(time / step);
                var after = new Vector3((float)(steps * step * speed), 0, 0);
                var before = new Vector3((float)((steps - 1) * step * speed), 0, 0);
                double x = SmoothStride.Between(before, after, (float)(time - steps * step), (float)step).x;
                if (i > 2) { smooth.Add((x - last) / frame); plain.Add((after.x - lastPlain) / frame); }
                last = x;
                lastPlain = after.x;
            }
            double Spread(List<double> v) => Math.Sqrt(v.Average(a => (a - speed) * (a - speed))) / speed;
            Check($"stride: walking aboard is even at {hz:F0} frames a second", Spread(smooth) < 0.01, $"uneven by {Spread(plain):P0} before, {Spread(smooth):P1} now");
        }
        Check("stride: a ladder is not walked", SmoothStride.Between(Vector3.zero, new Vector3(0, 5, 0), 0.001f, 0.011f).y == 5f);
    }

    private static void Corners()
    {
        const double h = RideTrack.Reach;
        double worstStep = 0, last = RideTrack.Ramp(-h - 0.001), lastSpeed = 0, worstSpeedStep = 0;
        for (double t = -h; t <= h + 0.02; t += 0.001)
        {
            double r = RideTrack.Ramp(t), speed = (r - last) / 0.001;
            worstStep = Math.Max(worstStep, last - r);
            worstSpeedStep = Math.Max(worstSpeedStep, Math.Abs(speed - lastSpeed));
            last = r;
            lastSpeed = speed;
        }
        Check("ride: a rounded corner never goes back, and has no step in its speed", worstStep <= 0 && worstSpeedStep < 0.02, $"largest speed step {worstSpeedStep:F3}");
        Check("ride: past the corner it is exactly on the line", Near(RideTrack.Ramp(h), h) && RideTrack.Ramp(-h) == 0 && Near(RideTrack.Ramp(1), 1));
    }

    private static void Straight()
    {
        var track = new RideTrack();
        for (int i = 0; i <= 20; i++) track.Add(1000 + i / 30.0, new Vector3(500 + 7 * (i / 30f), -40, 0), Quaternion.identity);
        double worst = 0;
        for (double t = 1000.2; t < 1000.5; t += 0.004)
        {
            track.At(t, out Vector3 p, out _);
            worst = Math.Max(worst, Math.Abs(p.x - (500 + 7 * (t - 1000))));
        }
        Check("ride: at a steady speed it is where the driver is", worst < 0.001, $"{worst * 1000:F2} mm off");
    }

    /// <summary>What Nitrox does, against what the rider gets, with the uneven times both games really have.</summary>
    private static void UnevenTimes()
    {
        foreach (double age in new[] { 3000.0, 150000.0 })
        {
            Simulate(age, true, false, out double nitrox, out _, out _);
            Simulate(age, false, false, out _, out double alone, out _);
            Simulate(age, true, false, out _, out double both, out double off);
            Check($"ride: much smoother than Nitrox in a world {age / 3600:F0} h old", both < 0.02 && both < nitrox / 5,
                $"speed uneven by {nitrox:P1} with Nitrox, {alone:P1} when only the rider has this, {both:P1} when both do; {off * 100:F0} cm off");
            Check($"ride: also when only the rider has it, {age / 3600:F0} h", alone < nitrox / 2.5, $"{alone:P1}");
            // A pilot who sees nobody else's vehicle asks the clock only when sending.
            Simulate(age, true, true, out double without, out double seldom, out off);
            Check($"ride: also when the driver's clock is only asked now and then, {age / 3600:F0} h", seldom < 0.02 && without < nitrox * 1.2 && off < 0.05,
                $"{seldom:P1}, and {without:P1} for a rider without this; {off * 100:F0} cm off");
        }
    }

    private static void Simulate(double age, bool senderToo, bool askedToSend, out double nitrox, out double ours, out double off)
    {
        var random = new System.Random(5);
        double Late() => 0.001 + random.NextDouble() * 0.005; // How far into its frame a game reads the clock.
        double Whole(double t) => Math.Floor(t * 1000) / 1000;
        Vector3 Ship(double t) => new((float)(6.9 * (t - age)), -100f, (float)(0.8 * Math.Sin((t - age) * 0.7)));

        var sent = new List<(double at, double time, Vector3 p)>();
        var steady = new SteadyClock();
        double next = 0;
        int number = 0, askedIn = -1;
        float askedAt = 0;
        for (double frame = age; frame < age + 12; frame += 1 / 90.0)
        {
            number++;
            double read = Whole(frame + Late()), even = 0;
            float rounded = (float)read;
            bool sends = rounded >= (float)(next + 1 / 30f);
            if (sends || !askedToSend)
            {
                float running = (float)(frame - age + 5 * 3600); // The game has been running for five hours.
                even = steady.Tick(read, SteadyClock.Since(number - askedIn, 1 / 90f, running, askedAt));
                askedIn = number;
                askedAt = running;
            }
            if (!sends) continue;
            next = rounded;
            sent.Add((frame + 0.045 + random.NextDouble() * 0.015, senderToo ? even : rounded, Ship(frame)));
        }

        var track = new RideTrack();
        var show = new SteadyClock();
        var arrived = new List<(float time, Vector3 p)>();
        var shownOurs = new List<Vector3>();
        var shownNitrox = new List<Vector3>();
        const double delay = 4 / 30.0 + 0.08;
        double gap = 0;
        int got = 0;
        for (double frame = age + 0.003; frame < age + 11.5; frame += 1 / 90.0)
        {
            while (got < sent.Count && sent[got].at <= frame)
            {
                track.Add(sent[got].time, sent[got].p, Quaternion.identity);
                arrived.Add(((float)((float)sent[got].time + delay), sent[got].p));
                got++;
            }
            double read = Whole(frame + Late()), even = show.Tick(read, 1 / 90.0);
            if (frame < age + 4) { track.At(even - delay, out _, out _); continue; }
            if (track.At(even - delay, out Vector3 p, out _))
            {
                shownOurs.Add(p);
                gap = Math.Max(gap, (p - Ship(even - delay)).magnitude);
            }
            float now = (float)read;
            int i = arrived.FindLastIndex(a => a.time <= now);
            if (i >= 0 && i + 1 < arrived.Count)
            {
                shownNitrox.Add(Vector3.LerpUnclamped(arrived[i].p, arrived[i + 1].p, Mathf.Clamp01((now - arrived[i].time) / (arrived[i + 1].time - arrived[i].time))));
            }
        }
        ours = Unevenness(shownOurs);
        nitrox = Unevenness(shownNitrox);
        off = gap;
    }

    private static double Unevenness(List<Vector3> shown)
    {
        double[] v = shown.Skip(1).Select((p, i) => (double)(p - shown[i]).magnitude * 90).ToArray();
        double mean = v.Average();
        return Math.Sqrt(v.Average(x => (x - mean) * (x - mean))) / mean;
    }

    private static void StopAndGo()
    {
        var track = new RideTrack();
        for (int i = 0; i <= 15; i++) track.Add(10 + i / 30.0, new Vector3(i * 0.2f, 0, 0), Quaternion.identity);
        double end = 10 + 15 / 30.0;
        bool shown = track.At(end + RideTrack.Reach - 0.0001, out Vector3 p, out _);
        Check("ride: it comes to rest exactly where the driver stopped", shown && Math.Abs(p.x - 3f) < 0.0005, $"{p.x:F4}");
        Check("ride: once settled, it leaves the vehicle alone", !track.At(end + 0.2, out _, out _) && !track.At(end + 60, out _, out _));

        // It stood still for five seconds, then one word that it is 4 cm further.
        track.Add(end + 5, new Vector3(3.04f, 0, 0), Quaternion.identity);
        Check("ride: standing still is not creeping", track.At(end + 4.7, out p, out _) && Math.Abs(p.x - 3f) < 0.0005, $"{p.x:F4}");
        double fastest = 0, last = 3;
        for (double t = end + 4.7; t < end + 5.1; t += 0.01)
        {
            if (!track.At(t, out p, out _)) continue;
            fastest = Math.Max(fastest, (p.x - last) / 0.01);
            last = p.x;
        }
        Check("ride: and setting off again is not a jump", fastest < 0.5 && Math.Abs(last - 3.04) < 0.001, $"fastest {fastest:F2} m/s");
    }

    private static void Odd()
    {
        var track = new RideTrack();
        Check("ride: nothing to show without two positions", !track.At(0, out _, out _));
        track.Add(1, Vector3.zero, Quaternion.identity);
        Check("ride: nor with one", !track.At(1, out _, out _));
        track.Add(1.033, new Vector3(0.2f, 0, 0), Quaternion.identity);
        track.Add(1.066, new Vector3(float.NaN, 0, 0), Quaternion.identity);
        track.Add(1.066, Vector3.zero, new Quaternion(0, 0, 0, 0));
        track.Add(double.NaN, Vector3.zero, Quaternion.identity);
        Check("ride: broken packets are ignored", track.Count == 2);
        track.Add(1.066, new Vector3(900, 0, 0), Quaternion.identity);
        Check("ride: a warp is not flown", track.Count == 1);
        track.Add(1.0, new Vector3(901, 0, 0), Quaternion.identity);
        track.Add(1.033, new Vector3(901.1f, 0, 0), Quaternion.identity);
        Check("ride: a clock set back starts over instead of failing", track.At(1.02, out Vector3 p, out _) && p.x > 900.9f);
        for (int i = 0; i < 500; i++) track.Add(2 + i * 0.01, new Vector3(901, 0, 0), Quaternion.identity);
        Check("ride: old positions are forgotten", track.Count <= 32);
    }

    private static void Turning()
    {
        // All the way around, through the point where a quaternion's sign flips.
        var track = new RideTrack();
        double worst = 0, lastYaw = double.NaN, slow = 1e9, fast = 0;
        for (int i = 0; i <= 900; i++)
        {
            double half = i / 30.0 * 13 * Math.PI / 360;
            int sign = i % 7 == 0 ? -1 : 1; // The game may give either of the two that mean the same.
            track.Add(i / 30.0, Vector3.zero, new Quaternion(0, (float)Math.Sin(half) * sign, 0, (float)Math.Cos(half) * sign));
            if (i < 10) continue;
            for (int k = 0; k < 3; k++)
            {
                double t = (i - 5) / 30.0 + k / 90.0;
                track.At(t, out _, out Quaternion q);
                double yaw = 2 * Math.Atan2(q.y, q.w) * 180 / Math.PI, want = t * 13;
                worst = Math.Max(worst, Math.Abs(((yaw - want) % 360 + 540) % 360 - 180));
                if (!double.IsNaN(lastYaw))
                {
                    double speed = (((yaw - lastYaw) % 360 + 540) % 360 - 180) * 90;
                    slow = Math.Min(slow, speed);
                    fast = Math.Max(fast, speed);
                }
                lastYaw = yaw;
            }
        }
        Check("ride: it turns evenly, all the way around", worst < 0.02 && slow > 12.8 && fast < 13.2, $"{worst:F3} degrees off, {slow:F2} to {fast:F2} degrees a second");
    }

    private static void Clock()
    {
        var clock = new SteadyClock();
        var random = new System.Random(3);
        double last = 0, slow = 1, fast = 0, off = 0;
        for (int i = 0; i < 2000; i++)
        {
            double t = 5000 + i / 90.0, now = clock.Tick(t + random.NextDouble() * 0.006, 1 / 90.0);
            if (i > 400)
            {
                slow = Math.Min(slow, now - last);
                fast = Math.Max(fast, now - last);
                off = Math.Max(off, Math.Abs(now - t - 0.003));
            }
            last = now;
        }
        Check("ride: the clock runs evenly although it is read unevenly", (fast - slow) * 90 < 0.01 && off < 0.002, $"steps within {(fast - slow) * 90:P2}, {off * 1000:F1} ms off");
        Check("ride: a big correction is taken at once", Near(clock.Tick(9000, 1 / 90.0), 9000));
    }

    private static void Delay()
    {
        var delay = new RideDelay();
        delay.Tick(0.2, 0.01);
        double worst = 0, last = 0.2;
        for (int i = 0; i < 200; i++)
        {
            double d = delay.Tick(0.3, 0.01);
            worst = Math.Max(worst, d - last);
            last = d;
        }
        Check("ride: more delay is taken in slowly", worst <= 0.00101 && Near(last, 0.3), $"at most {worst / 0.01:P0} slower");
        Check("ride: a new player's first delay counts at once", Near(new RideDelay().Tick(0.45, 0.01), 0.45));
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-4;
}
