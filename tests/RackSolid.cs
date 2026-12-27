using System;
using System.Linq;
using HundoBuddy;
using UnityEngine;

namespace HundoBuddyTests;

/// <summary>
/// The frame of four in a row as something solid, with the measures of art/models/boardgames.py, and how deep a disc cuts into
/// it. Good for finding out whether a disc on its way goes through anything.
/// </summary>
internal static class RackSolid
{
    public const float FrameWide = 0.196f, FrameDeep = 0.010f, FrameGap = 0.007f, FrameLow = 0.024f, LipTop = 0.3708f;
    private const float Lowest = 0.052f, Hole = 0.0232f; // The middle of the lowest holes, and how large one is.
    public const float PostEnd = 0.218f, PostDeep = 0.015f, PostTop = 0.3765f;

    /// <summary>Metres that the disc reaches into the frame, its posts and feet, and the troughs. 0 when it touches nothing.</summary>
    /// <param name="inside">Whether it is between the two sides of the frame, where it belongs.</param>
    public static float Cut(PiecePose disc, bool inside)
    {
        const float round = BoardPoses.DiscRound + BoardPoses.DiscThick;
        float x = Math.Abs(disc.Place.x), z = Math.Abs(disc.Place.z), deepest = 0f;
        if (disc.Place.y > PostTop + round || (x < 0.192f - round && (inside || z > FrameDeep + round)))
        {
            return 0f; // Nothing is near, which goes for most of the way.
        }
        foreach (Vector3 point in Points)
        {
            Vector3 at = disc.Place + disc.Turn * point;
            deepest = Math.Max(deepest, Math.Max(inside ? 0f : InFrame(at), Math.Max(InPost(at), InTrough(at))));
        }
        return deepest;
    }

    // On both faces of a disc: its rim, and two rings within.
    private static readonly Vector3[] Points = Enumerable.Range(0, 3 * 24 * 2).Select(i =>
    {
        double a = i / 6 * Math.PI / 12.0;
        float far = BoardPoses.DiscRound * (1 + i % 3) / 3f;
        return new Vector3(far * (float)Math.Cos(a), far * (float)Math.Sin(a), i / 3 % 2 == 0 ? BoardPoses.DiscThick : -BoardPoses.DiscThick);
    }).ToArray();

    /// <summary>
    /// How much of a disc is inside the two sides of the frame, from 0 to 1. Not where their holes are. For a disc that slips out
    /// through the gap under them.
    /// </summary>
    public static float InSides(PiecePose disc, float columnMiddle)
    {
        if (disc.Place.y > 0.06f || Math.Abs(disc.Place.z) > FrameDeep + BoardPoses.DiscRound + BoardPoses.DiscThick)
        {
            return 0f;
        }
        int all = 0, most = 0;
        for (int face = -1; face <= 1; face++)
        {
            int cut = 0;
            all = 0;
            for (int i = 0; i < 25 * 25; i++)
            {
                float x = (i % 25 - 12) / 12f * BoardPoses.DiscRound, y = (i / 25 - 12) / 12f * BoardPoses.DiscRound;
                if (x * x + y * y > BoardPoses.DiscRound * BoardPoses.DiscRound)
                {
                    continue;
                }
                all++;
                Vector3 at = disc.Place + disc.Turn * new Vector3(x, y, face * BoardPoses.DiscThick);
                float z = Math.Abs(at.z), aside = at.x - columnMiddle, up = at.y - Lowest;
                cut += z > FrameGap && z < FrameDeep && Math.Abs(at.x) < FrameWide && at.y > FrameLow && aside * aside + up * up > Hole * Hole ? 1 : 0;
            }
            most = Math.Max(most, cut);
        }
        return (float)most / all;
    }

    private static float Least(float a, float b, float c, float d) => Math.Min(Math.Min(a, b), Math.Min(c, d));

    private static float InFrame(Vector3 at) => Least(FrameWide - Math.Abs(at.x), FrameDeep - Math.Abs(at.z), at.y - FrameLow, LipTop - at.y);

    private static float InPost(Vector3 at)
    {
        float x = Math.Abs(at.x), z = Math.Abs(at.z);
        float post = Least(x - FrameWide, PostEnd - x, PostDeep - z, PostTop - at.y);
        float high = z < 0.024f ? 0.0235f : z < 0.076f ? 0.0235f - 0.0115f * (z - 0.024f) / 0.052f : 0.0120f;
        float foot = Least(x - 0.192f, 0.222f - x, 0.080f - z, high - at.y);
        return Math.Max(post, foot);
    }

    private static float InTrough(Vector3 at)
    {
        float x = Math.Abs(Math.Abs(at.x) - 0.290f), z = Math.Abs(at.z), up = at.y - 0.031f;
        float lining = Least(0.0335f - x, 0.0985f - z, 0.0245f - at.y, (float)Math.Sqrt(x * x + up * up) - 0.0292f);
        float top = x < 0.017f ? 0.042f : 0.042f - 0.012f * (x - 0.017f) / 0.018f;
        float cap = Math.Min(Least(0.035f - x, z - 0.0985f, 0.1055f - z, top - at.y), 1f);
        return Math.Max(lining, cap);
    }
}
