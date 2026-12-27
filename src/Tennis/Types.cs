using System;
using System.ComponentModel;

namespace HundoBuddy.Tennis;

internal enum Side : byte { None, A, B }
internal enum PlayMode : byte { Match, Free, Unused, Machine }
internal enum ServeRules : byte { Easy, Normal, Strict }

/// <summary>
/// Off is called "Real" wherever a player reads it: then nothing is made easier, and the edge of the bat is one. It keeps its
/// old name here, because that is what stands in everybody's settings.
/// </summary>
internal enum HelpLevel : byte { [Description("Real")] Off, ALittle, ALot }

/// <summary>
/// A rubber. Long pimples and anti hardly grip, so the spin that comes goes back turned round. 0.7.0 only knows the first
/// three, and always the same one on both sides.
/// </summary>
internal enum BatKind : byte { AllRound, Spinny, Slow, LongPimples, Anti }
internal enum HitKind : byte { Return, Serve, Free, Toss }

/// <summary>What is glued on the two sides of a bat.</summary>
internal readonly struct Rubbers
{
    public readonly BatKind Red, Black;

    public Rubbers(BatKind red, BatKind black)
    {
        Red = red;
        Black = black;
    }

    public BatKind Of(bool isRed) => isRed ? Red : Black;

    public static implicit operator Rubbers(BatKind both) => new(both, both);

    /// <summary>The nearest thing that 0.7.0 can draw. An unknown one would leave the friend without a bat to see.</summary>
    public Rubbers ForOldFriend => Red <= BatKind.Slow ? Red : Black <= BatKind.Slow ? Black : BatKind.Slow;
}

/// <summary>
/// A turning. The same four numbers as in Unity, with x, y and z swapped round like the axes of the table. That swap goes
/// round in a circle, so all the sums keep their form.
/// </summary>
internal struct Rot
{
    public double x, y, z, w;

    public Rot(double x, double y, double z, double w)
    {
        this.x = x;
        this.y = y;
        this.z = z;
        this.w = w;
    }

    public static readonly Rot None = new Rot(0, 0, 0, 1);

    public V3 Turn(V3 v)
    {
        var axis = new V3(x, y, z);
        V3 t = V3.Cross(axis, v) * 2.0;
        return V3.Add(v, t, w) + V3.Cross(axis, t);
    }

    /// <summary>The opposite turning.</summary>
    public Rot Back() => new Rot(-x, -y, -z, w);

    /// <summary>First the other one, then this one.</summary>
    public Rot After(Rot first) => new Rot(
        w * first.x + x * first.w + y * first.z - z * first.y,
        w * first.y + y * first.w + z * first.x - x * first.z,
        w * first.z + z * first.w + x * first.y - y * first.x,
        w * first.w - x * first.x - y * first.y - z * first.z);

    /// <param name="axisTimesAngle">What it turns about, as long as the angle in radians.</param>
    public static Rot FromVector(V3 axisTimesAngle)
    {
        double angle = axisTimesAngle.Len;
        double share = angle > 1e-6 ? Math.Sin(0.5 * angle) / angle : 0.5;
        return new Rot(axisTimesAngle.x * share, axisTimesAngle.y * share, axisTimesAngle.z * share, Math.Cos(0.5 * angle));
    }

    /// <summary>The axis times the angle, the short way round.</summary>
    public V3 ToVector()
    {
        double sine = new V3(x, y, z).Len, sign = w < 0.0 ? -1.0 : 1.0;
        double share = sine > 1e-9 ? 2.0 * Math.Atan2(sine, w * sign) / sine : 2.0;
        return new V3(x, y, z) * (share * sign);
    }

    /// <summary>The same turning with a length of exactly one. Many turnings after one another drift away from it.</summary>
    public Rot Even()
    {
        double length = Math.Sqrt(x * x + y * y + z * z + w * w);
        return length > 1e-9 ? new Rot(x / length, y / length, z / length, w / length) : None;
    }
}

/// <summary>The blade at one moment, in the axes of the table. Its own axes: x out of the red side, z to the tip.</summary>
internal struct BatPose
{
    /// <summary>The middle of the blade.</summary>
    public V3 Place;
    public Rot Way;
    /// <summary>Of the middle of the blade. Comes from the places that were shown, never from SteamVR's own speed.</summary>
    public V3 Speed;
    /// <summary>Radians a second, in the axes of the table.</summary>
    public V3 Turning;
}

/// <summary>The blade as the controller has it in this frame, before <see cref="BatTrack"/>.</summary>
internal struct RawBat
{
    /// <summary>The middle of the blade, in the axes of the table.</summary>
    public V3 Place;
    public Rot Way;
    /// <summary>The controller is really seen, read in this frame.</summary>
    public bool IsValid;
    /// <summary>SteamVR's own, for the log only.</summary>
    public V3 ReportedSpeed, ReportedTurning;
}

/// <summary>Everything a flight starts with. Always the numbers that were sent, on the sender's PC, too.</summary>
internal struct Launch
{
    public V3 P, V, W;
    public Side By;
    public HitKind Kind;
}

internal static class Sides
{
    public static Side Other(Side side) => side == Side.A ? Side.B : side == Side.B ? Side.A : Side.None;

    /// <summary>The sign of x at this side's end.</summary>
    public static double Sign(Side side) => side == Side.B ? 1.0 : -1.0;
}
