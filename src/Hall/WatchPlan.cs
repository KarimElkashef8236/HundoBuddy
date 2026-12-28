using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Halls;

/// <summary>
/// Where somebody stands who looks on at a game: beside the table, in the middle of its long side, a good metre away from it.
/// From there he sees both players from the side and the whole way of the ball. The stick doesn't take him to where the
/// players stand, and his walking copy never gets there, so nobody plays through him.
/// </summary>
internal sealed class WatchPlan : IStandPlan
{
    internal const float FromMiddle = 1.65f;         // Metres. Both sides of the ship's room have that much floor.
    private const float BesideConsole = 1.1f;        // On the bow's side the launcher's console stands in the middle.
    private const float FromBow = 214f;              // Degrees: from there to the middle of the table.
    private const float Beside = 0.05f, Body = 0.15f; // Around the place of the game: for a head, and for an avatar.
    private const float AlreadyIn = 0.01f;

    /// <summary>What is free at the moment. The tests say it themselves.</summary>
    internal static Func<HallArea> Free = () => HallRoom.Free;

    private bool _isAtFront;

    public WatchPlan(Transform root, Vector2 half)
    {
        Root = root;
        Half = half;
    }

    /// <summary>What the game needs, from the middle of its table to both sides. It changes when they play something else.</summary>
    public Vector2 Half { get; set; }

    public Transform Root { get; }

    public Vector2 Spot => SpotAt(_isAtFront);

    public float Yaw => _isAtFront ? FromBow : 0f;

    public float LowestHeight => 0f;

    public float HighestHeight => 0f;

    private static Vector2 SpotAt(bool isAtFront) => isAtFront ? new(HallRoom.MiddleX + BesideConsole, HallRoom.MiddleZ + FromMiddle)
        : new(HallRoom.MiddleX, HallRoom.MiddleZ - FromMiddle);

    /// <summary>To the side of the table on which nobody stands. At the stern when both are free: it has more floor.</summary>
    /// <param name="others">Where the others are, over the ground of the ship.</param>
    public void Choose(List<Vector2> others)
    {
        float back = float.MaxValue, front = float.MaxValue;
        foreach (Vector2 other in others)
        {
            back = Math.Min(back, (other - SpotAt(false)).magnitude);
            front = Math.Min(front, (other - SpotAt(true)).magnitude);
        }
        _isAtFront = back < 1f && front > back;
    }

    /// <summary>To the other side of the table from here.</summary>
    public void ChooseAcross(Vector2 head) => _isAtFront = head.y < HallRoom.MiddleZ;

    public Vector2 Step(Vector2 head, Vector2 step)
    {
        HallArea free = Free();
        var most = new Vector2(HallSums.Within(head.x, step.x, free.Left, free.Right), HallSums.Within(head.y, step.y, free.Back, free.Front));
        // Along the edge when it can't go on.
        return IsFree(head, most) ? most
            : IsFree(head, new Vector2(most.x, 0f)) ? new Vector2(most.x, 0f)
            : IsFree(head, new Vector2(0f, most.y)) ? new Vector2(0f, most.y) : Vector2.zero;
    }

    private bool IsFree(Vector2 head, Vector2 step)
    {
        float now = DepthIn(head, Half, Beside), then = DepthIn(head + step, Half, Beside);
        return now > AlreadyIn || then <= Math.Max(0f, now); // Whoever has walked in there with his own feet can leave.
    }

    /// <summary>How far somebody is inside the place of the game, to its nearest edge. Below 0 he is beside it.</summary>
    internal static float DepthIn(Vector2 at, Vector2 half, float around) => Math.Min(
        half.x + around - Math.Abs(at.x - HallRoom.MiddleX), half.y + around - Math.Abs(at.y - HallRoom.MiddleZ));

    /// <summary>
    /// The hall is longer than the free floor of the ship. So whoever stands behind a player there has his copy put on that
    /// floor first, and then out of the game: the other way round it would end up in the middle of that player.
    /// </summary>
    public Vector3 OnFloor(Vector2 head) => Pool.PoolStandPlan.FreeFloor(Aside(HallSums.Ground(Pool.PoolStandPlan.FreeFloor(head))));

    /// <summary>Out of the place of the game, to the nearer long side of it.</summary>
    private Vector2 Aside(Vector2 at)
    {
        if (DepthIn(at, Half, Body) <= 0f)
        {
            return at;
        }
        float far = Half.y + Body;
        return new Vector2(at.x, HallRoom.MiddleZ + (at.y > HallRoom.MiddleZ ? far : -far));
    }

    public Vector3 ToSend(Vector3 head, float facing)
    {
        LeanSync.Offset(head.x, head.z, facing, out float x, out float z);
        return OnFloor(new Vector2(x, z));
    }
}
