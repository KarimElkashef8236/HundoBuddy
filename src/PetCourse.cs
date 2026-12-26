using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Where a cuddlefish swims while it keeps a Cyclops company. All places are in the ship's axes, in metres: the bow is
/// at the far end of minus z, the propeller at plus 27, and x points to the left side.
///
/// The way it swims is a closed line that never touches the hull and never goes behind the middle of the ship. Where
/// it is on that line follows from the game's clock, so it is in the same place in every game, also in one that joins
/// later. To get to the line from anywhere else it keeps outside a wide tube around the hull.
/// </summary>
internal static class PetCourse
{
    /// <summary>In front of this there is nothing of the ship any more.</summary>
    public const float Front = -27.8f;

    /// <summary>The whole hull fits into a tube this wide.</summary>
    public const float Clear = 10.5f;

    /// <summary>The middle of the bow window, seen from outside.</summary>
    public static readonly Vector3 Window = new(0f, 0.8f, -22.8f);

    private const double RoundTime = 138.0; // Seconds for the whole line.
    private const float Close = 2f, Beside = 25f;

    // Mostly in front of the window. Now and then it comes close and has a look inside, and once a round it swims along
    // each side and back.
    private static readonly Vector3[] Line =
    {
        new(0.4f, 0.9f, -28f), new(3.2f, 1.7f, -29.6f), new(1.4f, 2.6f, -32.4f), new(-2.6f, 1.4f, -30.8f), new(0.4f, 0.4f, -28.2f),
        new(4.6f, 1.2f, -30f), new(9f, 1.8f, -29f), new(11.8f, 1.2f, -21.5f), new(12.2f, 0.4f, -12.5f), new(13.8f, -0.4f, -15f),
        new(12.6f, -0.9f, -25f), new(6.5f, -1.2f, -31f), new(0.2f, 0.2f, -28.2f), new(-3.2f, 1.6f, -29.8f), new(-1.6f, 2.8f, -32.6f),
        new(2.4f, 1.2f, -30.8f), new(-0.6f, 0.5f, -28.2f), new(-8.8f, 1.6f, -29.2f), new(-11.8f, 1f, -21.5f), new(-12.4f, 0f, -12f),
        new(-14f, -0.8f, -15f), new(-12.6f, -0.4f, -25.5f), new(-5f, 0.6f, -31.5f),
    };

    // Where it goes when rock is in the way: above the bow deck, or close along either side.
    private static readonly Vector3[] Beaten = { new(0f, 11.2f, -12f), new(11f, 1f, -12f), new(-11f, 1f, -12f) };

    /// <summary>How many places there are to choose from. The first is the line, the others are where it goes instead.</summary>
    public static int Places => 1 + Beaten.Length;

    /// <summary>The place above the deck would be inside the ship if the fish had to stay below the surface there.</summary>
    public const int AboveDeck = 1;

    /// <summary>Where it wants to be.</summary>
    /// <param name="offset">From 0 to 1. Two fish at the same ship don't swim in each other.</param>
    public static Vector3 Goal(int place, double time, float offset)
    {
        if (place == 0)
        {
            return OnLine(time, offset);
        }
        float sway = (float)(time % 8.0 / 8.0) * 2f * Mathf.PI;
        return Beaten[place - 1] + new Vector3(0f, 0.35f * Mathf.Sin(sway), 1.5f * Mathf.Sin(sway * 0.5f) * Mathf.Sin(sway * 0.5f) - 2f * offset);
    }

    private static Vector3 OnLine(double time, float offset)
    {
        double round = time / RoundTime + offset;
        float at = (float)(round - Math.Floor(round)) * Line.Length;
        int from = Mathf.Min((int)at, Line.Length - 1);
        return Smooth(Point(from - 1), Point(from), Point(from + 1), Point(from + 2), at - from);
    }

    private static Vector3 Point(int index) => Line[(index + Line.Length) % Line.Length];

    /// <summary>A line through b and c without corners (Catmull-Rom).</summary>
    private static Vector3 Smooth(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) =>
        0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - 3f * c + d - a) * (t * t * t));

    /// <summary>Right in front of the window, when you call it from inside.</summary>
    public static Vector3 AtWindow(double time, float offset)
    {
        float sway = (float)(time % 6.0 / 6.0) * 2f * Mathf.PI;
        return new Vector3(0.5f * Mathf.Sin(sway) + (offset - 0.5f) * 2f, 0.9f + 0.12f * Mathf.Cos(sway), Front - 0.1f);
    }

    /// <summary>One step towards the goal, around the ship when it is in between.</summary>
    public static Vector3 Toward(Vector3 at, Vector3 goal, float step)
    {
        if ((goal - at).sqrMagnitude < Close * Close || (at.z <= Front && goal.z <= Front))
        {
            return Straight(at, goal, step);
        }
        if (at.z > Front && Out(at) < Clear - 0.05f)
        {
            return new Vector3(0f, 0f, at.z) + Sideways(at) * Mathf.Min(Clear, Out(at) + step); // Away from the hull first.
        }
        bool besideIt = Angle(at, goal) < Beside;
        if (goal.z > Front && besideIt)
        {
            Vector3 next = Straight(at, goal, step);
            // Close to the goal the first rule takes over, so this only keeps it from cutting a corner.
            return next.z > Front && Out(next) < Clear ? new Vector3(0f, 0f, next.z) + Sideways(next) * Clear : next;
        }
        if (at.z > Front)
        {
            return new Vector3(at.x, at.y, at.z - step); // Along the hull until it is past the bow.
        }
        // In front of the bow, on the way to a side.
        return Straight(at, Sideways(goal) * Mathf.Max(Clear, Out(goal)) + Vector3.forward * (Front - 0.5f), step);
    }

    /// <summary>How fast it swims next to the ship, in metres a second. It hurries when it is far from where it wants to be.</summary>
    public static float Speed(float distance) => Mathf.Clamp(distance * 1.2f, 1.8f, 12f);

    /// <summary>
    /// Whether a place is so near the hull that a fish there would stick in it. The ship is a wide body and a narrow
    /// one that is higher, for the tower and the keel. A metre around it counts as hull.
    /// </summary>
    internal static bool InHull(Vector3 at) =>
        at.z > -26.5f && at.z < 28f
        && ((Mathf.Abs(at.x) < 7.4f && Mathf.Abs(at.y - 0.7f) < 3.6f) || (Mathf.Abs(at.x) < 4.2f && Mathf.Abs(at.y - 0.2f) < 8.8f));

    private static float Out(Vector3 at) => Mathf.Sqrt(at.x * at.x + at.y * at.y);

    private static Vector3 Sideways(Vector3 at) => Out(at) < 0.01f ? Vector3.down : new Vector3(at.x, at.y, 0f) / Out(at);

    /// <summary>In degrees, seen from the front.</summary>
    private static float Angle(Vector3 a, Vector3 b) =>
        Mathf.Acos(Mathf.Clamp(Vector3.Dot(Sideways(a), Sideways(b)), -1f, 1f)) * Mathf.Rad2Deg;

    private static Vector3 Straight(Vector3 at, Vector3 goal, float step)
    {
        Vector3 way = goal - at;
        float length = way.magnitude;
        return length <= step ? goal : at + way * (step / length);
    }

    /// <summary>
    /// Which place to take: the first that is free, but not back to a better one until it has been free for a while, or
    /// the fish would dart to and fro along a wall. When none is free it stays where it is.
    /// </summary>
    /// <param name="free">One bit for each place.</param>
    /// <param name="freeSince">Since when each place has been free without a break.</param>
    public static int Choose(int now, int free, float[] freeSince, float time, float patience)
    {
        for (int place = 0; place < freeSince.Length; place++)
        {
            bool isFree = (free & 1 << place) != 0;
            if (place == now && isFree)
            {
                return now;
            }
            if (isFree && ((free & 1 << now) == 0 || time - freeSince[place] >= patience))
            {
                return place;
            }
        }
        return now;
    }
}
