using System;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

/// <summary>The friend's bat: between two packets, past the last one, and at his strike.</summary>
internal static partial class SlideTests
{
    /// <summary>A bat swung round a shoulder.</summary>
    private static BatPose Swing(double t)
    {
        double angle = -1.2 + 2.4 * t / 0.3, turning = 8;
        Rot way = Rot.FromVector(new V3(0, 0, angle));
        V3 arm = way.Turn(new V3(0.7, 0, 0));
        return new BatPose { Place = V3.Add(new V3(-2, 0.1, 0.2), arm, 1), Way = way, Speed = V3.Cross(new V3(0, 0, turning), arm), Turning = new V3(0, 0, turning) };
    }

    private static void FriendsBat()
    {
        var random = new Random(3);
        double worstBetween = 0, worstAhead = 0, worstWay = 0, worstSpeed = 0;
        for (int swing = 0; swing < 100; swing++)
        {
            var friend = new FriendTime();
            double phase = random.NextDouble() / 60, last = 0;
            for (int i = 0; i < 16; i++)
            {
                last = phase + i / 60.0;
                friend.Take(last + 50, new StreamHead { Stamp = Codec.StampOf(last + 900) }, new BatMessage { Pose = Swing(last), IsTracked = true });
            }
            for (int i = 0; i < 20; i++)
            {
                double t = last - Uniform(random, 0, 0.1);
                friend.TryPose(t + 50, out BatPose pose, out _);
                worstBetween = Math.Max(worstBetween, V3.Add(pose.Place, Swing(t).Place, -1).Len);
                worstWay = Math.Max(worstWay, CodecTests.Degrees(pose.Way, Swing(t).Way));
                worstSpeed = Math.Max(worstSpeed, V3.Add(pose.Speed, Swing(t).Speed, -1).Len);
                t = last + Uniform(random, 0, 0.017);
                friend.TryPose(t + 50, out pose, out bool fresh);
                worstAhead = Math.Max(worstAhead, V3.Add(pose.Place, Swing(t).Place, -1).Len);
                worstWay = Math.Max(worstWay, CodecTests.Degrees(pose.Way, Swing(t).Way) + (fresh ? 0 : 99));
            }
        }
        // His time is only known to a quarter of a millisecond: at 5.6 m/s that is 1.4 mm.
        Check("tennis slide: his bat between two packets and one packet ahead", worstBetween < 0.002 && worstAhead < 0.009 && worstWay < 0.2 && worstSpeed < 0.1,
            $"{worstBetween * 1000:F1} mm, {worstAhead * 1000:F1} mm, {worstWay:F2} degrees, {worstSpeed:F3} m/s");

        var still = new FriendTime();
        still.Take(10, new StreamHead { Stamp = 1000 }, new BatMessage { Pose = Swing(0.1), IsTracked = true });
        still.TryPose(10.04, out BatPose atLimit, out bool isFresh);
        still.TryPose(10.45, out BatPose later, out bool stillFresh);
        still.TryPose(10.55, out BatPose gone, out bool goneFresh);
        Check("tennis slide: without packets his bat goes on for 40 ms, then stands, and after half a second it fades",
            V3.Add(atLimit.Place, Swing(0.1).Place, -1).Len > 0.15 && V3.Add(atLimit.Place, later.Place, -1).Len < 1e-9 && later.Speed.Len == 0 && isFresh && stillFresh && !goneFresh
            && V3.Add(gone.Place, later.Place, -1).Len < 1e-9);
        still.Take(10.6, new StreamHead { Stamp = 1000 + 2400 }, new BatMessage { Pose = Swing(0.1), IsTracked = false });
        still.TryPose(10.63, out BatPose lost, out _);
        Check("tennis slide: a bat that he lost sight of stands still", V3.Add(lost.Place, Swing(0.1).Place, -1).Len < 1e-9);
        still.TryPose(9, out BatPose early, out _);
        Check("tennis slide: asked for a time before all packets, the oldest one counts", V3.Add(early.Place, Swing(0.1).Place, -1).Len < 1e-9);
    }

    private static void Pulled()
    {
        var friend = new FriendTime();
        BatPose still = Swing(0.1);
        still.Speed = default;
        still.Turning = default;
        for (int i = 0; i < 30; i++)
        {
            friend.Take(10 + i / 60.0, new StreamHead { Stamp = Codec.StampOf(i / 60.0) }, new BatMessage { Pose = still, IsTracked = true });
        }
        const double at = 10.5;
        V3 normal = still.Way.Turn(new V3(1, 0, 0)), up = still.Way.Turn(new V3(0, 0, 1));
        V3 ball = V3.Add(V3.Add(still.Place, normal, 0.10), up, 0.03);
        friend.PullTo(at, ball);
        friend.TryPose(at, out BatPose touching, out _);
        V3 from = touching.Way.Back().Turn(V3.Add(ball, touching.Place, -1));
        double worst = 0;
        V3 before = touching.Place;
        for (double t = at; t < at + 0.1; t += 0.001)
        {
            friend.TryPose(t, out BatPose pose, out _);
            worst = Math.Max(worst, V3.Add(pose.Place, before, -1).Len);
            before = pose.Place;
        }
        Check("tennis slide: at his strike the bat touches the ball and slides back within 80 ms",
            Math.Abs(from.x - 0.027) < 1e-9 && Math.Abs(from.z - 0.03) < 1e-9 && V3.Add(before, still.Place, -1).Len < 1e-12 && worst < 0.002,
            $"{from.x:F4} {from.z:F4} {worst * 1000:F2} mm");
        friend.PullTo(at, V3.Add(still.Place, normal, -0.10));
        friend.TryPose(at, out touching, out _);
        double behind = V3.Dot(V3.Add(still.Place, touching.Place, -1), normal);
        friend.PullTo(at, V3.Add(still.Place, up, 0.17));
        friend.TryPose(at, out touching, out _);
        double tip = V3.Add(touching.Place, still.Place, -1).Len;
        friend.PullTo(at, V3.Add(still.Place, normal, 1));
        friend.TryPose(at, out touching, out _);
        double most = V3.Add(touching.Place, still.Place, -1).Len;
        friend.PullTo(at, new V3(double.NaN, 0, 0));
        friend.TryPose(at, out touching, out _);
        Check("tennis slide: from either side, at the rim, and never more than 15 cm", Math.Abs(behind - 0.073) < 1e-9 && tip > 0.09 && tip < 0.1 && Math.Abs(most - 0.15) < 1e-9
            && V3.Add(touching.Place, still.Place, -1).Len < 1e-12, $"{behind:F3} {tip:F3} {most:F3}");
    }
}
