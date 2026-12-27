using System;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Halls;

/// <summary>A piece of the floor in the axes of the ship. y stands for the ship's z.</summary>
internal readonly struct HallArea
{
    private const float FromWall = 0.20f;

    /// <summary>What is free of the ship's own room, for heads. Within the walls of the small dark hall.</summary>
    internal static readonly HallArea Home = new(-3.02f, 2.92f, -3.55f, 0.70f);

    /// <summary>Where the stick or a button puts you in it: not behind the lockers and the launcher along its walls.</summary>
    internal static readonly HallArea ShipsRoom = new(-3.0f, 2.9f, -3.45f, 0.35f);

    /// <summary>The same in the large dark hall and in the modelled room.</summary>
    internal static readonly HallArea LargeRoom = new(HallRoom.Left + FromWall, HallRoom.Right - FromWall, HallRoom.Back + FromWall, HallRoom.Front - FromWall);

    /// <summary>The walls of the pool's dark hall, as far out as those of the modelled room.</summary>
    internal static readonly TennisShapes.HallSize LargeHall = new(HallRoom.Left, HallRoom.Right, HallRoom.Back, HallRoom.Front, 2.5f);

    public readonly float Left, Right, Back, Front;

    public HallArea(float left, float right, float back, float front)
    {
        Left = left;
        Right = right;
        Back = back;
        Front = front;
    }

    public Vector2 Nearest(Vector2 spot) => new Vector2(HallSums.Clamp(spot.x, Left, Right), HallSums.Clamp(spot.y, Back, Front));

    /// <summary>Tables that leave no metre of floor around them in the ship's own room.</summary>
    internal static bool IsTight(TableSize table) => table is TableSize.Snooker9 or TableSize.Snooker12 or TableSize.Carom10;
}

/// <summary>
/// The plain sums behind standing somewhere in the hall, without the game. Places are metres in the ship's axes, and over
/// the ground y stands for the ship's z.
/// </summary>
internal static class HallSums
{
    /// <summary>"Lean" goes no further, in metres over the cloth.</summary>
    internal const float LowestLean = 0.25f, HighestLean = 1.20f;

    /// <summary>The place of a spot over the ground.</summary>
    internal static Vector3 Over(Vector2 spot) => new Vector3(spot.x, 0f, spot.y);

    internal static Vector2 Ground(Vector3 place) => new Vector2(place.x, place.z);

    /// <summary>
    /// How the rig has to stand so that the head is over a spot and ahead is where it was asked for. Its height stays.
    /// </summary>
    /// <param name="aside">Where ahead is in the player's room, in degrees from SteamVR's.</param>
    /// <param name="byHead">Ahead is where the head looks now, and not where the room's ahead is.</param>
    /// <param name="head">In the axes of the rig, as its turning.</param>
    /// <param name="ahead">Which way the room's ahead is in the ship from now on.</param>
    internal static void Put(Vector2 spot, float yaw, float aside, bool byHead, Vector3 head, Quaternion looks, float height,
        out Vector3 place, out Quaternion way, out float ahead)
    {
        float rig = yaw - (byHead ? StandSums.Heading(looks) : aside);
        ahead = Round(rig + aside);
        way = StandSums.Turn(Round(rig));
        place = StandSums.RigFor(Over(spot), head, way, height);
    }

    /// <summary>Degrees between 0 and 360, however often somebody has turned round.</summary>
    internal static float Round(float degrees)
    {
        float rest = degrees % 360f;
        return rest < 0f ? rest + 360f : rest;
    }

    /// <summary>How far a "Lean" really goes. Whoever is lower or higher already only can't get any further.</summary>
    /// <param name="eyes">Over the cloth.</param>
    internal static float Lean(float eyes, float step) => Within(eyes, step, LowestLean, HighestLean);

    /// <summary>What is left of a step that may not leave an area. Nobody who is outside is pushed back.</summary>
    internal static float Within(float at, float step, float low, float high) => step < 0f
        ? Math.Min(0f, Math.Max(step, low - at))
        : Math.Max(0f, Math.Min(step, high - at));

    internal static float Clamp(float value, float low, float high) => Math.Max(low, Math.Min(high, value));
}
