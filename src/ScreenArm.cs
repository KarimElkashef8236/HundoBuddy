using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>How the joints of the screen's arm stand, in degrees. All 0: stretched out, and the screen looks along it.</summary>
internal readonly struct ArmPose
{
    /// <summary>Of Link1, Link2 and Head about their own upright axis (y).</summary>
    public readonly float Shoulder, Elbow, Pan;

    /// <summary>How far the screen looks down. That is a turn of ArmHolds by minus this about x.</summary>
    public readonly float Down;

    public ArmPose(float shoulder, float elbow, float pan, float down)
    {
        Shoulder = shoulder;
        Elbow = elbow;
        Pan = pan;
        Down = down;
    }
}

/// <summary>
/// Where the video player's screen hangs and how it moves: on a swing arm at the helm, or on a wall. In the ship's axes, where
/// the bow is at negative z and port at positive x. The numbers of the model are those of art/models/videoscreen.py. Plain
/// sums, for testing.
/// </summary>
internal static class ScreenArm
{
    public const string Model = "videoscreen";

    // ---------- The model ----------

    /// <summary>The picture's size, how far it is before the origin of Screen, and how long each half of the arm is, in metres.</summary>
    public const float Wide = 0.48f, High = 0.27f, Before = 0.105f, Link = 0.42f;

    /// <summary>From the ceiling down to where the arm grips the screen, and from a wall to where the bracket does.</summary>
    public const float Drop = 0.858f, Out = 0.12f;

    /// <summary>From that grip up to the middles of the upper and the lower half of the arm.</summary>
    internal const float UpperUp = 0.200f, LowerUp = 0.072f;

    /// <summary>The bars at the sides: how far they are from the middle, and before the origin of Screen.</summary>
    internal const float BarAside = 0.294f, BarBefore = 0.086f;

    /// <summary>
    /// The case with its bars and the neck behind it, from the origin of Screen: how far its middle is below and before it, and
    /// half its size.
    /// </summary>
    internal const float CaseBelow = 0.010f, CaseBefore = 0.050f;
    internal static readonly Vector3 CaseHalf = new(0.305f, 0.166f, 0.066f);

    // ---------- At the helm ----------

    /// <summary>
    /// The root Arm: under the flat frame between the helm's window and the bridge, port of the pilot and behind them. Turned
    /// by Facing about y, so that an arm with all joints at 0 points to starboard.
    /// </summary>
    internal static readonly Vector3 Ceiling = new(1.15f, 2.108f, -23.15f);
    public const float Facing = 90f;

    /// <summary>As high as the screen is gripped. Whatever the joints do, nothing of it comes down to the radio's aerial.</summary>
    public const float Height = 2.108f - Drop;

    /// <summary>What the joints allow. The elbow always bends the same way, so the arm never flips over.</summary>
    internal const float ShoulderLow = -165f, ShoulderHigh = 30f, ElbowLow = 20f, ElbowHigh = 168f, PanMost = 95f, DownLow = -10f, DownHigh = 18f;

    /// <summary>The picture never comes nearer to the eyes that it looks at.</summary>
    internal const float Nearest = 0.45f;

    internal static readonly Vector3 Pilot = new(-0.05f, 1.09f, -23.66f);

    /// <summary>
    /// Places that were tried out: the picture's middle and the eyes that it looks at. For the pilot: above the radio, farther left
    /// than everything the pilot reads. Near: pulled up. Behind: only for somebody behind the pilot. Both: also for them.
    /// Away: before the window's frame, where it covers no glass. A click goes from each to the next.
    /// </summary>
    internal static readonly (string Name, Vector3 Picture, Vector3 Eyes)[] Places =
    {
        ("Rest", new Vector3(0.946f, 0f, -23.747f), Pilot), ("Near", new Vector3(0.630f, 0f, -23.684f), Pilot),
        ("Behind", new Vector3(0.930f, 0f, -22.980f), new Vector3(-0.05f, 0.97f, -22.40f)),
        ("Both", new Vector3(1.000f, 0f, -23.550f), new Vector3(-0.05f, 1.03f, -23.00f)), ("Away", new Vector3(1.000f, 0f, -23.260f), Pilot),
    };

    internal const int Rest = 0, Near = 1, Both = 3, Away = 4;

    /// <summary>Folded up, while no video plays.</summary>
    internal static readonly ArmPose Folded = Towards(Places[Away].Picture, Places[Away].Eyes);

    // On a monitor the pilot sits further forward and can't turn beyond 60 degrees. As far to the bow as the arm goes.
    private static readonly Vector3 RestOnMonitor = new(0.865f, 0f, -23.930f), NearOnMonitor = new(0.680f, 0f, -23.850f);

    /// <summary>The picture's middle at one of the places.</summary>
    public static Vector3 PictureOf(int place, bool isMonitor) =>
        !isMonitor || place > Near ? Places[place].Picture : place == Rest ? RestOnMonitor : NearOnMonitor;

    /// <summary>The next place. After one that a hand has chosen, which has no number, it is the first.</summary>
    public static int After(int place) => (place + 1) % Places.Length;

    /// <summary>
    /// The joints for a picture whose middle is at this place and that looks at these eyes. The place's height doesn't count.
    /// What the arm can't reach comes out near to it, still looking at the eyes: see <see cref="PictureAt"/>.
    /// </summary>
    /// <param name="shoulder">
    /// How Link1 stands now, for a hand that pulls. Behind the post there is a part where the arm can't go, and this keeps it
    /// from swinging round to the other side of that too early.
    /// </param>
    public static ArmPose Towards(Vector3 picture, Vector3 eyes, float shoulder = float.NaN)
    {
        float x = eyes.x - picture.x, z = eyes.z - picture.z, far = Size(x, z);
        if (far < 1e-3f)
        {
            (x, z, far) = (-1f, 0f, 1f);
        }
        (x, z) = (x / far, z / far); // The way the picture looks.
        far = Math.Max(far, Nearest);
        float behind = Before * Mathf.Cos(DownTo(eyes.y, far) * Mathf.Deg2Rad);
        // From the post to the wrist, which is behind the picture.
        float wristX = eyes.x - x * (far + behind) - Ceiling.x, wristZ = eyes.z - z * (far + behind) - Ceiling.z;
        float reach = Mathf.Clamp(Size(wristX, wristZ), ReachAt(ElbowHigh), ReachAt(ElbowLow));
        float elbow = 2f * Degrees(Math.Acos(Mathf.Clamp(reach / (2f * Link), -1f, 1f)));
        float first = AllowedShoulder(Within(Heading(wristX, wristZ) - elbow * 0.5f - Facing), shoulder);
        // It can only look at the eyes from where the wrist really comes to.
        Vector3 wrist = Ceiling + (Way(Facing + first) + Way(Facing + first + elbow)) * Link;
        float toX = eyes.x - wrist.x, toZ = eyes.z - wrist.z, off = Size(toX, toZ);
        float look = off < 1e-3f ? Heading(x, z) : Heading(toX, toZ);
        float pan = Mathf.Clamp(Within(look - Facing - first - elbow), -PanMost, PanMost);
        return new ArmPose(first, elbow, pan, DownTo(eyes.y, Math.Max(off - behind, Nearest)));
    }

    private static float DownTo(float eyes, float far) => Mathf.Clamp(Degrees(Math.Atan2(Height - eyes, far)), DownLow, DownHigh);

    /// <summary>The angle itself, or the end of what is allowed that is nearer to it.</summary>
    /// <param name="now">Where it stands. From there the nearer end has to be nearer by some way before it changes sides.</param>
    private static float AllowedShoulder(float angle, float now)
    {
        const float Stays = 50f, Gap = 360f - (ShoulderHigh - ShoulderLow);
        if (angle >= ShoulderLow && angle <= ShoulderHigh)
        {
            return angle;
        }
        float past = angle > ShoulderHigh ? angle - ShoulderHigh : angle + 360f - ShoulderHigh;
        float half = Gap * 0.5f + (float.IsNaN(now) ? 0f : now > (ShoulderHigh + ShoulderLow) * 0.5f ? Stays : -Stays);
        return past < half ? ShoulderHigh : ShoulderLow;
    }

    /// <summary>Where the picture's middle is with the joints like this.</summary>
    public static Vector3 PictureAt(ArmPose pose)
    {
        float first = Facing + pose.Shoulder, second = first + pose.Elbow, look = second + pose.Pan;
        float before = Before * Mathf.Cos(pose.Down * Mathf.Deg2Rad);
        Vector3 at = Ceiling + (Way(first) + Way(second)) * Link + Way(look) * before;
        at.y = Height - Before * Mathf.Sin(pose.Down * Mathf.Deg2Rad);
        return at;
    }

    /// <summary>The way that something which looked along -z looks after a turn about y.</summary>
    internal static Vector3 Way(float turn) => new(-Mathf.Sin(turn * Mathf.Deg2Rad), 0f, -Mathf.Cos(turn * Mathf.Deg2Rad));

    /// <summary>From the post to the wrist, with the elbow bent this far.</summary>
    internal static float ReachAt(float elbow) => 2f * Link * Mathf.Cos(elbow * 0.5f * Mathf.Deg2Rad);

    // ---------- On a wall ----------

    /// <summary>There the bracket and the screen are this much larger: a picture of 0.84 x 0.47 m.</summary>
    public const float WallSize = 1.75f;

    /// <summary>
    /// How far it turns to either side, and tilts. On the bridge the wall that is solid for a pointer stands far before the one
    /// that is seen, so there a corner of the picture would be behind it.
    /// </summary>
    internal const float TurnMost = 22f, TurnMostOnBridge = 15f, WallDownLow = 0f, WallDownHigh = 15f;

    /// <summary>What has to be free of what players build, from the root Wall: a middle and half a size, before the wall's turn.</summary>
    internal static readonly Vector3 WallRoom = new(0f, -0.0175f, -0.310f), WallRoomHalf = new(0.555f, 0.330f, 0.305f);

    /// <summary>
    /// Free pieces of wall, the best first: the root Wall and its turn about y. The room behind the bridge, port of the round
    /// door, seen by whoever looks to the bow; the bridge's side of the same wall, starboard; the other end of that room, port.
    /// All are above the places of the storage terminals. Players build lockers, so look first whether the place is free.
    /// </summary>
    internal static readonly (string Name, Vector3 At, float Turn)[] Walls =
    {
        ("Room", new Vector3(1.95f, 1.32f, -15.545f), 180f), ("Bridge", new Vector3(-1.93f, 1.32f, -15.62f), 0f),
        ("Room, aft", new Vector3(1.90f, 1.32f, -11.16f), 0f),
    };

    /// <summary>How Turn (about y) and WallHolds (down, so about x by minus this) stand for a picture that looks at these eyes.</summary>
    public static (float Turn, float Down) OnWall(Vector3 at, float wallTurn, Vector3 eyes, float most = TurnMost)
    {
        float x = eyes.x - at.x, z = eyes.z - at.z;
        return (Mathf.Clamp(Within(Heading(x, z) - wallTurn), -most, most),
            Mathf.Clamp(Degrees(Math.Atan2(at.y - eyes.y, Size(x, z))), WallDownLow, WallDownHigh));
    }

    private static float Size(float x, float z) => Mathf.Sqrt(x * x + z * z);

    private static float Heading(float x, float z) => Degrees(Math.Atan2(-x, -z));

    private static float Degrees(double angle) => (float)(angle * 180.0 / Math.PI);

    private static float Within(float angle) => angle - 360f * Mathf.Floor((angle + 180f) / 360f);
}
