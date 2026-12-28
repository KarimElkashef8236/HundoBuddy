using System;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// Where one may stand at the pool table: everywhere in the room, over the table as well, because a ball in the middle
/// can't be reached otherwise. The stick stops at the edge of the table. The walking copy never leaves the free floor of
/// the ship, which is smaller than the room.
/// </summary>
internal sealed class PoolStandPlan : IStandPlan
{
    private const float BehindRail = 0.55f, FromTable = 0.05f; // Metres.
    private const float AlreadyOver = 0.01f;                   // So deep nobody gets by rounding.
    private const float BodyRadius = 0.15f;                    // Of an avatar that stands at the table.
    private const float BackLength = 0.62f, MostBent = 0.69f, Nodding = 0.15f; // Hips to head, the share of it that a back bends down to, metres.
    private const float HipsBehind = 0.09f; // Behind the head of the figure when it stands upright.
    private const float AtPlace = 0.7f;                        // So near to a place nobody else fits in.

    // The floor of the ship that is always free. In the middle of its front side stands the console of the launcher.
    private const float FloorLeft = -2.56f, FloorRight = 2.34f, FloorBack = -3.20f, FloorFront = 0.30f, FloorHeight = 0.75f;
    private const float ConsoleLeft = -0.85f, ConsoleRight = 0.75f, ConsoleFront = 0.10f;

    /// <summary>What is free at the moment. The tests say it themselves.</summary>
    internal static Func<HallArea> Free = () => HallRoom.Free;

    private Vector2? _spot;

    public PoolStandPlan(Transform root, TablePlan table)
    {
        Root = root;
        Table = table;
    }

    /// <summary>The one that stands there now. Another one may come while somebody stands at it.</summary>
    public TablePlan Table { get; set; }

    /// <summary>
    /// The next place to stand, for <see cref="HallStand.Take"/>. At first the head of the table, looking along it. Whoever
    /// comes to a friend who stands there already should get another one.
    /// </summary>
    public Vector2 Spot
    {
        get => _spot ?? SpotAt(Side.A);
        set => _spot = value;
    }

    public float Yaw { get; set; } = 90f;

    /// <summary>The next place is at one end, looking along the table: A is its head, B its foot.</summary>
    public void StandAt(Side end)
    {
        Spot = SpotAt(end);
        Yaw = end == Side.B ? 270f : 90f;
    }

    /// <summary>At which end somebody stands. None: he has walked somewhere else.</summary>
    public Side EndAt(Vector2 head) => (head - SpotAt(Side.A)).magnitude < AtPlace ? Side.A : (head - SpotAt(Side.B)).magnitude < AtPlace ? Side.B : Side.None;

    private Vector2 SpotAt(Side end) => SpotOf(Sides.Sign(end) * (Table.OuterLength / 2 + BehindRail), 0);

    public Transform Root { get; }

    public Vector2 Step(Vector2 head, Vector2 step)
    {
        HallArea free = Free();
        var most = new Vector2(HallSums.Within(head.x, step.x, free.Left, free.Right), HallSums.Within(head.y, step.y, free.Back, free.Front));
        // Along the edge of the table when it can't go on.
        return IsFree(head, most) ? most
            : IsFree(head, new Vector2(most.x, 0f)) ? new Vector2(most.x, 0f)
            : IsFree(head, new Vector2(0f, most.y)) ? new Vector2(0f, most.y) : Vector2.zero;
    }

    private bool IsFree(Vector2 head, Vector2 step)
    {
        float now = DepthOver(Table, head, FromTable), then = DepthOver(Table, head + step, FromTable);
        return now > AlreadyOver || then <= Math.Max(0f, now);
    }

    /// <summary>How far somebody is over the table, to its nearest edge. Below 0 he stands beside it.</summary>
    private static float DepthOver(TablePlan table, Vector2 at, float around) => Math.Min(
        (float)table.OuterLength / 2 + around - Math.Abs(at.x - HallRoom.MiddleX),
        (float)table.OuterWidth / 2 + around - Math.Abs(at.y - HallRoom.MiddleZ));

    public Vector3 OnFloor(Vector2 head) => FreeFloor(head);

    /// <summary>The nearest place on the free floor of the ship, for the walking copy of anybody who is in the hall.</summary>
    internal static Vector3 FreeFloor(Vector2 head)
    {
        float x = HallSums.Clamp(head.x, FloorLeft, FloorRight);
        float front = x > ConsoleLeft && x < ConsoleRight ? ConsoleFront : FloorFront;
        return new Vector3(x, FloorHeight, HallSums.Clamp(head.y, FloorBack, front));
    }

    public Vector3 ToSend(Vector3 head, float facing)
    {
        float behind = Behind(FloorHeight - head.y);
        double yaw = facing * Math.PI / 180;
        Vector2 stands = BesideTable(Table, new Vector2(head.x - (float)Math.Sin(yaw) * behind, head.z - (float)Math.Cos(yaw) * behind));
        LeanSync.Offset(stands.x, stands.y, facing, out float x, out float z);
        return OnFloor(new Vector2(x, z));
    }

    /// <summary>
    /// Whoever bends down over a shot has his hips behind his head, not below it. The figure stands so far back that its own
    /// back can bend to where the head is: RemoteVrHands.Bow.cs.
    /// </summary>
    /// <param name="drop">How much lower the eyes are than those of a figure that stands upright.</param>
    internal static float Behind(float drop)
    {
        float part = 1f - HallSums.Clamp(drop / BackLength, 0f, MostBent);
        float ahead = BackLength * (float)Math.Sqrt(1f - part * part) - HipsBehind; // As far back as they are, they are for an upright one.
        return Math.Max(0f, ahead) * HallSums.Clamp(drop / Nodding, 0f, 1f); // Not for a head that only nods.
    }

    /// <summary>From the axes of the table to a spot and a yaw in the ship.</summary>
    public static Vector2 SpotOf(double x, double y) => new Vector2((float)x + HallRoom.MiddleX, (float)y + HallRoom.MiddleZ);

    public static float YawOf(V3 ahead) => HallSums.Round((float)(Math.Atan2(ahead.x, ahead.y) * 180 / Math.PI));

    /// <summary>
    /// Somebody leans over the table, or stands in the middle of it for a ball that he can't reach otherwise. His friend
    /// sees him at the nearest edge.
    /// </summary>
    /// <param name="at">In the ship, as the answer.</param>
    public static Vector2 BesideTable(TablePlan table, Vector2 at)
    {
        if (DepthOver(table, at, BodyRadius) <= 0f)
        {
            return at;
        }
        float halfLength = (float)table.OuterLength / 2 + BodyRadius, halfWidth = (float)table.OuterWidth / 2 + BodyRadius;
        float x = at.x - HallRoom.MiddleX, y = at.y - HallRoom.MiddleZ;
        return halfLength - Math.Abs(x) < halfWidth - Math.Abs(y)
            ? new Vector2(HallRoom.MiddleX + (x < 0f ? -halfLength : halfLength), at.y)
            : new Vector2(at.x, HallRoom.MiddleZ + (y < 0f ? -halfWidth : halfWidth));
    }
}
