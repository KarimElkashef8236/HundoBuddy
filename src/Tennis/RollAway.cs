using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// How the folded table makes room for the one that is played on: its halves open a little and it rolls off, until it is
/// gone. The way back is the same, backwards. Only sums, in the axes of the wall: x along it, z into the room.
/// </summary>
internal sealed class RollAway
{
    /// <summary>Seconds. Less than anybody needs for the first serve.</summary>
    internal static float Lasts = 0.9f;

    /// <summary>The halves are open after this share of it, and it begins to roll after that one.</summary>
    internal static float OpenAfter = 0.4f, RollsAfter = 0.2f;

    /// <summary>Degrees that the halves open, the one in front and the one at the back. That one would soon be in the wall.</summary>
    internal static float Ajar = 9f, AjarBehind = 3f;

    /// <summary>How near your head may be to what moves, in metres.</summary>
    internal static float Clear = 0.25f;

    private const float LeansOut = 0.2f; // Metres into the room that an open half needs more than a closed one.

    /// <param name="isGone">Somebody plays already, so there is nothing to be seen of it.</param>
    public RollAway(bool isGone) => Gone = isGone ? 1f : 0f;

    /// <summary>0: folded at the wall. 1: gone.</summary>
    public float Gone { get; private set; }

    /// <summary>Where it goes to, in metres. Zero when there is no way, and then it only opens.</summary>
    public Vector3 Way { get; private set; }

    /// <summary>It stands at the wall or is gone, so it can still be told another way.</summary>
    public bool IsAtRest => Gone == 0f || Gone == 1f;

    public Vector3 Place => Way * Rolled;

    /// <summary>How far a half has opened, in degrees.</summary>
    public float Lean(bool isBehind)
    {
        float open = Mathf.Clamp01(Gone / OpenAfter);
        return open * open * (3f - 2f * open) * (isBehind ? AjarBehind : Ajar);
    }

    // Slowly at first, as something heavy does.
    private float Rolled
    {
        get
        {
            float share = Mathf.Clamp01((Gone - RollsAfter) / (1f - RollsAfter));
            return share * share;
        }
    }

    /// <summary>Which way it takes from now on. Never in the middle of one.</summary>
    public void Choose(Vector3 way)
    {
        if (IsAtRest)
        {
            Way = way;
        }
    }

    /// <summary>Every frame.</summary>
    /// <param name="isInWay">You stand where it goes, as you do after a match. Then it doesn't roll through you, but is there or gone.</param>
    /// <returns>Whether something has changed.</returns>
    public bool Step(bool isOut, float seconds, bool isInWay)
    {
        float goal = isOut ? 1f : 0f;
        if (Gone == goal)
        {
            return false;
        }
        Gone = isInWay ? goal : Mathf.MoveTowards(Gone, goal, seconds / Lasts);
        return true;
    }

    /// <summary>Whether a head is where it goes along, from the wall to the end of its way.</summary>
    internal static bool IsInWay(Vector3 head, Vector3 way)
    {
        float left = Mathf.Min(way.x, 0f), right = Mathf.Max(way.x, 0f), side = FoldedTable.Width / 2f + Clear;
        return head.x > left - side && head.x < right + side && head.z < FoldedTable.Depth + LeansOut + way.z + Clear;
    }
}
