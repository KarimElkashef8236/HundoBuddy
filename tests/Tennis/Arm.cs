using System;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

/// <summary>
/// An arm that swings a bat round an arc: from standing to its top speed and back to standing, with a wrist that may turn as
/// well. Where the bat is at a moment is known exactly, so what the game makes of single pictures of it can be judged.
/// </summary>
internal sealed class Arm
{
    private readonly V3 _middle, _arm, _swing, _wrist; // The two turnings: axis times angle of the whole swing.
    private readonly Rot _way;
    private readonly double _time, _at;                // Length of the swing, and which part of it is over at time 0.
    private readonly double _late;                     // Seconds that the wrist comes after the arm.

    private Arm(V3 place, V3 arm, V3 swing, V3 wrist, Rot way, double time, double at, double late)
    {
        _middle = place - arm;
        _arm = arm;
        _swing = swing;
        _wrist = wrist;
        _way = way;
        _time = time;
        _at = at;
        _late = late;
    }

    /// <summary>As in design_speed.py: goes up at an angle, with the face closed by another. It is at the place at time 0.</summary>
    public static Arm Forward(V3 place, double peak, double time, double at, double up, double close)
    {
        double u = up * Math.PI / 180.0, c = close * Math.PI / 180.0;
        var axis = new V3(-Math.Sin(u), 0, Math.Cos(u)); // Round the body: at right angles to the way of the bat and to the arm.
        var arm = new V3(0, -0.65, 0);
        return new Arm(place, arm, axis * (peak * time / 1.875 / 0.65), default, Rot.FromVector(new V3(0, c, 0)), time, at, 0.0);
    }

    /// <summary>As in hits.py: any arc, any turning of the wrist, any way of holding it.</summary>
    public static Arm Any(Random random, double peak)
    {
        double length = Between(random, 0.45, 0.75), time = Between(random, 0.18, 0.32);
        V3 axis = Direction(random), arm = V3.Cross(axis, Direction(random));
        arm *= length / arm.Len;
        return new Arm(new V3(-1.7, 0, 0.5), arm, axis * (peak * time / 1.875 / length), Direction(random) * (Between(random, 0, 18) * time / 1.875),
            Rot.FromVector(Direction(random) * Between(random, 0, 3.1)), time, 0.5 + Between(random, -0.25, 0.25), Between(random, -0.06, 0.06));
    }

    public static V3 Direction(Random random)
    {
        while (true)
        {
            var v = new V3(Between(random, -1, 1), Between(random, -1, 1), Between(random, -1, 1));
            if (v.Len > 0.1 && v.Len < 1.0)
            {
                return v * (1.0 / v.Len);
            }
        }
    }

    private double Done(double t)
    {
        double x = Math.Min(1.0, Math.Max(0.0, t / _time + _at));
        return x * x * x * (10.0 - 15.0 * x + 6.0 * x * x);
    }

    public BatPose Pose(double t)
    {
        double done = Done(t) - Done(0.0);
        Rot swing = Rot.FromVector(_swing * done);
        return new BatPose { Place = _middle + swing.Turn(_arm), Way = swing.After(Rot.FromVector(_wrist * Done(t - _late))).After(_way) };
    }

    /// <summary>With its true speed and turning.</summary>
    public BatPose Moving(double t)
    {
        const double H = 2e-4;
        BatPose before = Pose(t - H), after = Pose(t + H), now = Pose(t);
        now.Speed = (after.Place - before.Place) * (0.5 / H);
        now.Turning = after.Way.After(before.Way.Back()).ToVector() * (0.5 / H);
        return now;
    }

    /// <summary>
    /// What a driver says about a moment that is still to come: the newest sample, carried ahead on a straight line. Some
    /// drivers carry the acceleration as well, and tell the speed of that moment instead of the sample's.
    /// </summary>
    public BatPose Told(double t, double ahead, bool isSpeedCarried)
    {
        BatPose then = Moving(t - ahead);
        V3 pull = default, turningPull = default;
        if (isSpeedCarried)
        {
            const double H = 5e-4;
            BatPose before = Moving(t - ahead - H), after = Moving(t - ahead + H);
            pull = (after.Speed - before.Speed) * (0.5 / H);
            turningPull = (after.Turning - before.Turning) * (0.5 / H);
        }
        then.Place = V3.Add(V3.Add(then.Place, then.Speed, ahead), pull, 0.5 * ahead * ahead);
        then.Way = Rot.FromVector(V3.Add(then.Turning * ahead, turningPull, 0.5 * ahead * ahead)).After(then.Way);
        then.Speed = V3.Add(then.Speed, pull, ahead);
        then.Turning = V3.Add(then.Turning, turningPull, ahead);
        return then;
    }

    /// <summary>One millimetre and 0.3 degrees of trembling.</summary>
    public static void Tremble(Random random, ref BatPose pose)
    {
        pose.Place += new V3(Normal(random), Normal(random), Normal(random)) * 0.001;
        pose.Way = Rot.FromVector(new V3(Normal(random), Normal(random), Normal(random)) * (0.3 * Math.PI / 180.0)).After(pose.Way);
    }

    public static double Normal(Random random) => Math.Sqrt(-2.0 * Math.Log(1.0 - random.NextDouble())) * Math.Cos(2.0 * Math.PI * random.NextDouble());

    /// <summary>A flight that has the ball at this place with this speed after so many steps of 4 ms.</summary>
    public static void Bring(Flight flight, V3 p, V3 v, V3 w, int steps)
    {
        for (int i = 0; i < steps; i++)
        {
            Ball.Advance(ref p, ref v, ref w, -Flight.Step, true, out _);
        }
        flight.Compute(new Launch { P = p, V = v, W = w, By = Side.B, Kind = HitKind.Free });
    }
}
