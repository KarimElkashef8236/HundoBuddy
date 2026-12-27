using System;
using System.Globalization;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// How a bat sits in a hand, in the axes of SteamVR's controller: x to the right, y up, z ahead.
/// Way turns the bat's own axes into the controller's: its tip is +y and its red side +z.
/// </summary>
internal struct BatGrip
{
    /// <summary>How far tuning can take the bat from where it starts: metres, and degrees.</summary>
    internal const float Furthest = 0.06f, MostTurned = 60f;

    /// <summary>The middle of the handle.</summary>
    public Vector3 Handle;
    public Quaternion Way;

    public Vector3 Blade => Handle + Way * new Vector3(0f, TennisNumbers.ToBlade, 0f);
    public Vector3 HandleEnd => Handle + Way * new Vector3(0f, -TennisNumbers.ToHandleEnd, 0f);

    /// <summary>The bat in a fist, with its red side where the palm faces.</summary>
    internal static BatGrip Start(bool isLeft)
    {
        double tilt = TennisNumbers.HandleTilt * Math.PI / 180;
        Vector3 place = TennisNumbers.HandlePlace;
        var tip = new Vector3(0f, (float)Math.Sin(tilt), (float)Math.Cos(tilt));
        return Along(new Vector3(isLeft ? -place.x : place.x, place.y, place.z), tip, isLeft);
    }

    // The pen grip: how far the bat is turned from the fist towards the knuckles, and where thumb and first finger hold its
    // neck, in metres from the middle of the fist: towards the knuckles, and towards the thumb.
    private static float _penTurn = 120f, _penAhead = 0.02f, _penUp = 0.045f, _penNeck = 0.045f; // The last: up from the handle's middle.

    /// <summary>
    /// The blade of a bat that is held like a pen, in the axes of one in a fist: where its middle is, and how it is turned.
    /// The red side still faces where the palm does, but the tip points down past the fingers instead of up past the thumb.
    /// </summary>
    internal static Vector3 PenBlade(bool isLeft, out Quaternion turn)
    {
        double angle = _penTurn * Math.PI / 180.0, ahead = isLeft ? -1.0 : 1.0;
        turn = new Quaternion(0f, 0f, (float)(-ahead * Math.Sin(angle / 2.0)), (float)Math.Cos(angle / 2.0));
        var tip = new Vector3((float)(ahead * Math.Sin(angle)), (float)Math.Cos(angle), 0f);
        var neck = new Vector3((float)ahead * _penAhead, _penUp - TennisNumbers.ToBlade, 0f);
        return neck + tip * (TennisNumbers.ToBlade - _penNeck);
    }

    /// <summary>The same hand with the bat like a pen.</summary>
    internal BatGrip AsPen(bool isLeft)
    {
        Vector3 blade = Blade + Way * PenBlade(isLeft, out Quaternion turn);
        Quaternion way = Way * turn;
        return new BatGrip { Handle = blade - way * new Vector3(0f, TennisNumbers.ToBlade, 0f), Way = way };
    }

    /// <param name="handle">Its middle.</param>
    /// <param name="tip">From the little finger to the thumb, one metre long.</param>
    internal static BatGrip Along(Vector3 handle, Vector3 tip, bool isLeft) =>
        new BatGrip { Handle = handle, Way = Facing(tip, Palm(isLeft)) };

    /// <summary>The way a palm faces.</summary>
    internal static Vector3 Palm(bool isLeft) => new Vector3(isLeft ? 1f : -1f, 0f, 0f);

    /// <summary>
    /// SteamVR knows for some controllers where a fist holds them. Some drivers answer with nonsense, though, so it only
    /// counts when the handle is near the controller and points ahead and up, as every handle does.
    /// </summary>
    internal static bool TryFrom(Vector3 fist, Vector3 thumb, bool isLeft, out BatGrip grip)
    {
        double rise = Math.Atan2(thumb.y, thumb.z) * 180 / Math.PI;
        bool isGood = fist.sqrMagnitude < 0.15f * 0.15f && Math.Abs(thumb.sqrMagnitude - 1f) < 0.01f && Math.Abs(thumb.x) < 0.5f
            && rise >= 0 && rise <= 60;
        grip = isGood ? Along(fist, thumb, isLeft) : Start(isLeft);
        return isGood;
    }

    /// <summary>This grip after the free hand has moved and turned, in the controller's axes, since it closed.</summary>
    /// <param name="start">The untouched one, which it may not leave far behind.</param>
    internal BatGrip Moved(Vector3 move, Quaternion turn, in BatGrip start) => new BatGrip
    {
        Handle = Handle + move,
        Way = turn * Way,
    }.Near(start);

    internal BatGrip Near(in BatGrip start)
    {
        Vector3 away = Handle - start.Handle;
        float far = away.magnitude;
        Quaternion turned = Way * Back(start.Way);
        float angle = Degrees(turned);
        return new BatGrip
        {
            Handle = far > Furthest ? start.Handle + away * (Furthest / far) : Handle,
            Way = angle > MostTurned ? Share(turned, MostTurned / angle) * start.Way : Way,
        };
    }

    // ---------- As text, for the file ----------

    public override string ToString() => string.Join(" ", Array.ConvertAll(
        new[] { Handle.x, Handle.y, Handle.z, Way.x, Way.y, Way.z, Way.w }, n => n.ToString("0.#####", CultureInfo.InvariantCulture)));

    /// <summary>False for anything that isn't a grip. Somebody may have changed the file, or a crash cut it off.</summary>
    internal static bool TryParse(string text, in BatGrip start, out BatGrip grip)
    {
        grip = start;
        string[] parts = text?.Split(' ');
        if (parts?.Length != 7)
        {
            return false;
        }
        var n = new float[7];
        for (int i = 0; i < 7; i++)
        {
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]) || !(Math.Abs(n[i]) <= 1f))
            {
                return false;
            }
        }
        float size = (float)Math.Sqrt(n[3] * n[3] + n[4] * n[4] + n[5] * n[5] + n[6] * n[6]);
        if (Math.Abs(size - 1f) > 0.01f)
        {
            return false;
        }
        grip = new BatGrip
        {
            Handle = new Vector3(n[0], n[1], n[2]), Way = new Quaternion(n[3] / size, n[4] / size, n[5] / size, n[6] / size),
        }.Near(start);
        return true;
    }

    // ---------- Turnings. Unity's own can't run in the tests ----------

    /// <summary>The turning whose +y is up, and whose +z is as near to ahead as that allows.</summary>
    internal static Quaternion Facing(Vector3 up, Vector3 ahead)
    {
        up *= 1f / up.magnitude;
        ahead -= up * Vector3.Dot(up, ahead);
        ahead *= 1f / ahead.magnitude;
        Vector3 right = Vector3.Cross(up, ahead);
        double x = Half(1.0 + right.x - up.y - ahead.z), y = Half(1.0 - right.x + up.y - ahead.z), z = Half(1.0 - right.x - up.y + ahead.z);
        double w = Half(1.0 + right.x + up.y + ahead.z);
        // The largest of the four is certain, and the others follow from it. Taken alone, small ones lose their sign.
        if (w >= x && w >= y && w >= z)
        {
            return Unit((up.z - ahead.y) / (4 * w), (ahead.x - right.z) / (4 * w), (right.y - up.x) / (4 * w), w);
        }
        if (x >= y && x >= z)
        {
            return Unit(x, (right.y + up.x) / (4 * x), (ahead.x + right.z) / (4 * x), (up.z - ahead.y) / (4 * x));
        }
        return y >= z
            ? Unit((right.y + up.x) / (4 * y), y, (up.z + ahead.y) / (4 * y), (ahead.x - right.z) / (4 * y))
            : Unit((ahead.x + right.z) / (4 * z), (up.z + ahead.y) / (4 * z), z, (right.y - up.x) / (4 * z));
    }

    private static double Half(double fourSquares) => Math.Sqrt(Math.Max(0, fourSquares)) / 2;

    private static Quaternion Unit(double x, double y, double z, double w)
    {
        double size = 1 / Math.Sqrt(x * x + y * y + z * z + w * w);
        return new Quaternion((float)(x * size), (float)(y * size), (float)(z * size), (float)(w * size));
    }

    internal static Quaternion Back(Quaternion turn) => new Quaternion(-turn.x, -turn.y, -turn.z, turn.w);

    /// <summary>How far a turning turns, 0 to 180.</summary>
    internal static float Degrees(Quaternion turn) => (float)(2 * Math.Atan2(Axis(turn), Math.Abs(turn.w)) * 180 / Math.PI);

    private static double Axis(Quaternion turn) =>
        Math.Sqrt(turn.x * (double)turn.x + turn.y * (double)turn.y + turn.z * (double)turn.z);

    /// <summary>Part of a turning, about the same axis.</summary>
    internal static Quaternion Share(Quaternion turn, float share)
    {
        double sign = turn.w < 0f ? -1 : 1; // The short way round.
        double axis = Axis(turn);
        if (axis < 1e-7)
        {
            return new Quaternion(0f, 0f, 0f, 1f);
        }
        double half = Math.Atan2(axis, Math.Abs(turn.w)) * share, size = Math.Sin(half) / axis * sign;
        return new Quaternion((float)(turn.x * size), (float)(turn.y * size), (float)(turn.z * size), (float)Math.Cos(half));
    }
}
