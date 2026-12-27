using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// How the video screen at the helm moves: by itself, in a hand, and never into a face. And where the same screen hangs in the
/// halls of the games. In the ship's axes. Plain sums, for testing.
/// </summary>
internal static class ScreenMoves
{
    // ---------- By itself ----------

    /// <summary>One step of all joints along the straight way to another pose, with a soft start and end.</summary>
    /// <param name="speed">Of the joint that has the farthest to go, in degrees a second. Kept for the next step.</param>
    /// <param name="fastest">Degrees a second.</param>
    /// <param name="gain">How much faster it gets in a second, and slower at the end.</param>
    public static ArmPose Swing(ArmPose from, ArmPose to, ref float speed, float seconds, float fastest, float gain)
    {
        float left = Apart(from, to);
        if (left < 1e-3f)
        {
            speed = 0f;
            return to;
        }
        speed = Math.Min(Math.Min(speed + gain * seconds, fastest), Mathf.Sqrt(2f * gain * left));
        return Between(from, to, speed * seconds / left);
    }

    /// <summary>One step after a hand that pulls: most of the way at once, but never faster than this.</summary>
    /// <param name="lag">Seconds that it stays behind.</param>
    public static ArmPose Follow(ArmPose from, ArmPose to, float seconds, float lag, float fastest)
    {
        float left = Apart(from, to);
        return left < 1e-3f ? to : Between(from, to, Math.Min(1f - Mathf.Exp(-seconds / lag), fastest * seconds / left));
    }

    /// <summary>What the joint that is farthest off has to turn, in degrees.</summary>
    public static float Apart(ArmPose a, ArmPose b) => Math.Max(Math.Max(Math.Abs(a.Shoulder - b.Shoulder), Math.Abs(a.Elbow - b.Elbow)),
        Math.Max(Math.Abs(a.Pan - b.Pan), Math.Abs(a.Down - b.Down)));

    private static ArmPose Between(ArmPose a, ArmPose b, float share)
    {
        share = Mathf.Clamp01(share);
        return new ArmPose(a.Shoulder + (b.Shoulder - a.Shoulder) * share, a.Elbow + (b.Elbow - a.Elbow) * share,
            a.Pan + (b.Pan - a.Pan) * share, a.Down + (b.Down - a.Down) * share);
    }

    /// <summary>Drawn straight back to the post, with the picture looking the same way.</summary>
    public static ArmPose Back(ArmPose pose)
    {
        float half = (ScreenArm.ElbowHigh - pose.Elbow) * 0.5f;
        return new ArmPose(Mathf.Clamp(pose.Shoulder - half, ScreenArm.ShoulderLow, ScreenArm.ShoulderHigh), ScreenArm.ElbowHigh,
            Mathf.Clamp(pose.Pan - half, -ScreenArm.PanMost, ScreenArm.PanMost), pose.Down);
    }

    // ---------- In a hand ----------

    /// <summary>The middle of one of the two bars.</summary>
    /// <param name="side">-1 is the left one for whoever looks at the picture, 1 the right one.</param>
    public static Vector3 BarAt(ArmPose pose, int side)
    {
        Frame(pose, out Vector3 grip, out Vector3 right, out Vector3 up, out Vector3 look);
        return grip + right * (side * ScreenArm.BarAside) + look * ScreenArm.BarBefore;
    }

    /// <summary>From a palm to a bar. Up and down it may be anywhere on it.</summary>
    public static float Miss(Vector3 palm, Vector3 bar)
    {
        const float HalfABar = 0.045f;
        Vector3 off = palm - bar;
        off.y = Math.Max(0f, Math.Abs(off.y) - HalfABar);
        return Size(off);
    }

    /// <summary>Where the picture's middle has to be, so that this bar is here and the picture looks at these eyes.</summary>
    public static Vector3 Pulled(Vector3 bar, int side, Vector3 eyes)
    {
        const float Before = ScreenArm.Before - ScreenArm.BarBefore;
        float x = eyes.x - bar.x, z = eyes.z - bar.z, aside = side * ScreenArm.BarAside;
        // Before the bar's line there is a right angle between the way to the eyes and the way to the bar.
        float ahead = Mathf.Sqrt(Math.Max(x * x + z * z - aside * aside, 0f)), least = ScreenArm.Nearest + Before;
        ahead = Math.Max(ahead, least);
        float lookX = ahead * x - aside * z, lookZ = ahead * z + aside * x, size = Mathf.Sqrt(lookX * lookX + lookZ * lookZ);
        if (size < 1e-4f)
        {
            return bar;
        }
        (lookX, lookZ) = (lookX / size, lookZ / size);
        // The right hand side of whoever looks at it is (-lookZ, lookX).
        return new Vector3(bar.x + lookZ * aside + lookX * Before, 0f, bar.z - lookX * aside + lookZ * Before);
    }

    // ---------- Out of the way of a face ----------

    /// <summary>From a point to the nearest part of the arm or the screen.</summary>
    public static float Gap(ArmPose pose, Vector3 point)
    {
        const float Thick = 0.03f; // Half of the halves of the arm.
        Vector3 post = ScreenArm.Ceiling, elbow = post + ScreenArm.Way(ScreenArm.Facing + pose.Shoulder) * ScreenArm.Link;
        Frame(pose, out Vector3 grip, out Vector3 right, out Vector3 up, out Vector3 look);
        post.y = elbow.y = ScreenArm.Height + ScreenArm.UpperUp;
        float arm = ToLine(point, post, elbow);
        elbow.y = ScreenArm.Height + ScreenArm.LowerUp;
        arm = Math.Min(arm, ToLine(point, elbow, new Vector3(grip.x, elbow.y, grip.z)));
        arm = Math.Min(arm, ToLine(point, post, ScreenArm.Ceiling)) - Thick;
        Vector3 off = point - (grip - up * ScreenArm.CaseBelow + look * ScreenArm.CaseBefore), half = ScreenArm.CaseHalf;
        float x = Math.Max(0f, Math.Abs(Vector3.Dot(off, right)) - half.x);
        float y = Math.Max(0f, Math.Abs(Vector3.Dot(off, up)) - half.y), z = Math.Max(0f, Math.Abs(Vector3.Dot(off, look)) - half.z);
        return Math.Max(0f, Math.Min(arm, Mathf.Sqrt(x * x + y * y + z * z)));
    }

    /// <summary>It may go on: it stays this far from a face, or it is on the way away from it.</summary>
    public static bool IsClear(ArmPose now, ArmPose next, Vector3 eyes, float least)
    {
        float gap = Gap(next, eyes);
        return gap >= least || gap >= Gap(now, eyes);
    }

    /// <summary>Where the arm grips the screen, and the axes of the screen: what is right for its reader, up, and where it looks.</summary>
    private static void Frame(ArmPose pose, out Vector3 grip, out Vector3 right, out Vector3 up, out Vector3 look)
    {
        float first = ScreenArm.Facing + pose.Shoulder, second = first + pose.Elbow, down = pose.Down * Mathf.Deg2Rad;
        Vector3 level = ScreenArm.Way(second + pose.Pan);
        grip = ScreenArm.Ceiling + (ScreenArm.Way(first) + ScreenArm.Way(second)) * ScreenArm.Link;
        grip.y = ScreenArm.Height;
        right = new Vector3(-level.z, 0f, level.x);
        look = level * Mathf.Cos(down) - Vector3.up * Mathf.Sin(down);
        up = Vector3.up * Mathf.Cos(down) + level * Mathf.Sin(down);
    }

    private static float ToLine(Vector3 point, Vector3 a, Vector3 b)
    {
        Vector3 way = b - a;
        return Size(point - a - way * Mathf.Clamp01(Vector3.Dot(point - a, way) / Vector3.Dot(way, way)));
    }

    private static float Size(Vector3 v) => Mathf.Sqrt(Vector3.Dot(v, v));

    // ---------- Whom it looks at ----------

    /// <summary>Somebody whom a picture at the helm can turn to: on the bridge, neither right at it nor far away.</summary>
    public static bool IsReader(Vector3 picture, Vector3 eyes)
    {
        float x = eyes.x - picture.x, z = eyes.z - picture.z, far = x * x + z * z;
        return far is > 0.35f * 0.35f and < 4.5f * 4.5f && eyes.z is > -26f and < -19.5f && Math.Abs(eyes.y - ScreenArm.Height) < 1f;
    }

    /// <summary>Somebody whom a picture on a wall can turn to: before that wall, on the same deck and in the same room.</summary>
    public static bool IsBeforeWall(Vector3 wall, float turned, Vector3 eyes)
    {
        Vector3 off = eyes - wall;
        return Vector3.Dot(off, ScreenArm.Way(turned)) is > 0.7f and < 9f && Math.Abs(off.y) < 1.8f && Math.Abs(off.x) < 4.5f;
    }

    /// <summary>How many degrees two readers are apart, seen from the picture.</summary>
    public static float Off(Vector3 picture, Vector3 a, Vector3 b)
    {
        picture.y = ScreenArm.Height;
        Vector3 toA = a - picture, toB = b - picture;
        float size = Size(toA) * Size(toB);
        return size < 1e-6f ? 0f : (float)(Math.Acos(Mathf.Clamp(Vector3.Dot(toA, toB) / size, -1f, 1f)) * 180.0 / Math.PI);
    }

    /// <summary>Whether a picture is in view: before the eyes, and they are before it.</summary>
    /// <param name="way">Where the eyes look, one metre long.</param>
    /// <param name="front">Where the picture looks, one metre long.</param>
    /// <param name="half">Half its width in metres.</param>
    public static bool IsInView(Vector3 eyes, Vector3 way, Vector3 picture, Vector3 front, float half)
    {
        const double AtTheEdge = 52.0; // Degrees from the middle of the view. A headset shows about as much.
        Vector3 to = picture - eyes;
        float far = Size(to);
        if (far < 0.05f || Vector3.Dot(to, front) > -0.1f * far)
        {
            return false;
        }
        double off = Math.Acos(Mathf.Clamp(Vector3.Dot(to, way) / far, -1f, 1f)) * 180.0 / Math.PI;
        return off < AtTheEdge + Math.Atan2(half, far) * 180.0 / Math.PI;
    }

    /// <summary>
    /// For the pilot on a monitor, who can't turn far enough to have the crosshair on the screen: they look as far to port as
    /// they can, neither up nor down, and have it in view.
    /// </summary>
    public static bool LooksAside(Vector3 eyes, Vector3 way, Vector3 picture)
    {
        Vector3 to = picture - eyes;
        return Math.Atan2(way.x, -way.z) * 180.0 / Math.PI > 50.0 && Math.Abs(way.y) < 0.42f && Vector3.Dot(to, way) > 0.6f * Size(to);
    }

    // ---------- In the halls ----------

    /// <summary>A screen in a hall.</summary>
    internal struct Spot
    {
        /// <summary>The origin of Screen, from the middle of the hall's floor.</summary>
        public Vector3 At;

        /// <summary>Degrees about the upright axis, and how far its top leans to the reader.</summary>
        public float Turn, Lean;

        public float Size;
    }

    // Not constants, so they can be tried out while the game runs. Metres from the middle of the hall and over its floor. On
    // the wall it is in the free field beside the pool's score board. In the air it is beside the board of the table tennis,
    // which is 1.3 m wide.
    private static float _wall = 3.69f, _aside = 1.75f, _up = 1.445f, _size = 2.5f;
    private static float _ahead = 2.45f, _asideInAir = 1.36f, _upInAir = 2.28f, _sizeInAir = 2f, _leanInAir = 12f;

    /// <summary>From the origin of Screen to the back of its housing. What is behind that is in the wall.</summary>
    internal const float Housing = 0.040f;

    /// <summary>
    /// One screen at each end of the hall, so everybody at the table sees one. For whoever looks at an end it is on the right
    /// of the score board that hangs there.
    /// </summary>
    /// <param name="end">0: the end to port, 1: the one to starboard.</param>
    /// <param name="isOnWall">In the large halls. The small one has a slope where a wall would be.</param>
    public static Spot InHall(int end, bool isOnWall)
    {
        float way = end == 0 ? 1f : -1f;
        if (isOnWall)
        {
            return new Spot { At = new Vector3(way * (_wall + Housing * _size), _up, -way * _aside), Turn = way * 90f, Size = _size };
        }
        // The picture's middle is what has to be there. It is before the origin, which the lean brings up as well.
        float lean = _leanInAir * Mathf.Deg2Rad, before = ScreenArm.Before * _sizeInAir;
        return new Spot
        {
            At = new Vector3(way * (_ahead + before * Mathf.Cos(lean)), _upInAir + before * Mathf.Sin(lean), -way * _asideInAir),
            Turn = way * 90f, Lean = _leanInAir, Size = _sizeInAir,
        };
    }
}

/// <summary>
/// The arm on its way by itself, which never goes near a face. When one is in the way, it goes round once: straight back to
/// its post, folded up, and out again. When there is one as well, it waits.
/// </summary>
internal sealed class ScreenSwing
{
    private enum Leg { Straight, Back, Folded }

    // Not constants, so they can be tried out while the game runs.
    private static float _fastest = 40f, _gains = 45f; // Degrees a second, and how much faster it gets in one.

    /// <summary>Metres that it keeps from a face.</summary>
    internal static float ToFace = 0.30f;

    private Leg _leg;
    private ArmPose _back;
    private bool _hasBeenRound;
    private float _speed;

    public ArmPose Pose { get; private set; }

    /// <summary>From here on, for another place or out of a hand.</summary>
    public void Start(ArmPose pose)
    {
        Pose = pose;
        _leg = Leg.Straight;
        _hasBeenRound = false;
        _speed = 0f;
    }

    /// <summary>One step on the way to where it belongs.</summary>
    /// <param name="eyes">Yours. It also keeps away from where the pilot's head is, whoever sits there.</param>
    /// <returns>It has moved.</returns>
    public bool Step(ArmPose goal, Vector3 eyes, float seconds)
    {
        if (_leg == Leg.Back && ScreenMoves.Apart(Pose, _back) == 0f)
        {
            _leg = Leg.Folded;
        }
        if (_leg == Leg.Folded && ScreenMoves.Apart(Pose, ScreenArm.Folded) == 0f)
        {
            _leg = Leg.Straight;
        }
        ArmPose to = _leg switch { Leg.Back => _back, Leg.Folded => ScreenArm.Folded, _ => goal };
        if (ScreenMoves.Apart(Pose, to) == 0f)
        {
            _speed = 0f;
            _hasBeenRound = false;
            return false;
        }
        ArmPose next = ScreenMoves.Swing(Pose, to, ref _speed, seconds, _fastest, _gains);
        if (MayGo(Pose, next, eyes))
        {
            Pose = next;
            return true;
        }
        _speed = 0f;
        if (_leg == Leg.Straight && !_hasBeenRound)
        {
            _hasBeenRound = true;
            _leg = Leg.Back;
            _back = ScreenMoves.Back(Pose);
        }
        return false;
    }

    public static bool MayGo(ArmPose now, ArmPose next, Vector3 eyes) =>
        ScreenMoves.IsClear(now, next, eyes, ToFace) && ScreenMoves.IsClear(now, next, ScreenArm.Pilot, ToFace);
}
