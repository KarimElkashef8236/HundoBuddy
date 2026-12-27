using UnityEngine;

namespace HundoBuddy.Halls;

/// <summary>
/// Room for the drone's hand and arm over a table. The computer plays short balls with a bat that is as low as it has to be,
/// and after the stroke it swings on without minding what is under its hand. Most of the time that is nothing. But now and
/// then, for a tenth of a second, a hand would be in the wood. Then what one sees is lifted out of it.
///
/// The match knows nothing of this. While the bat meets the ball it is where it was, but for a degree or so. Plain numbers.
/// </summary>
internal static class OverTable
{
    // Metres. Half as thick as the hand, the joint of the wrist and the arm, with a little air. How large the blade is.
    private const float Hand = 0.026f, Arm = 0.016f, Blade = 0.085f, Air = 0.004f, Lowest = 0.036f;

    private static float _falls = 2f;                  // So steeply the room that is asked for ends beside the table.
    private static float _handSoon = 0.03f, _bladeSoon = 0.01f; // So much earlier it begins, softly.
    private static float _mostUp = 0.5f;               // How far up the handle's end may look: 30 degrees.

    /// <summary>
    /// A bat whose blade, handle and hand are clear of the table. The end of the handle comes up the shortest way, around the
    /// middle of the blade. That only rises itself when even its rim would be in the table.
    /// </summary>
    /// <param name="at">The middle of the blade, and how the bat is turned, as in TennisShapes.Bat.</param>
    /// <param name="end">From there to the end of the handle.</param>
    /// <param name="table">Half as wide and as long as the table, and how high its top is.</param>
    internal static void Lift(ref Vector3 at, ref Quaternion way, float end, Vector3 table)
    {
        float beside = Beside(at, table), over = Smooth((0.03f - beside) / 0.09f), high = at.y - table.y;
        float up = over * Soft(Rim(way) - high, _bladeSoon);

        // The hand reaches from the end of the handle back to the wrist, which is the lowest when the bat stands upright.
        Vector3 along = way * Vector3.up, last = at - along * end, wrist = last - along * DroneFlight.ToWrist;
        float outside = Mathf.Min(Mathf.Min(Beside(last, table), Beside(wrist, table)), beside + 0.10f);
        float lowest = Hand - _falls * Mathf.Max(0f, outside - 0.02f), reach = end + DroneFlight.ToWrist;
        float most = Mathf.Max((high + up - lowest) / reach, -_mostUp), rises = along.y - Soft(along.y - most, _handSoon / reach);
        float level = Mathf.Sqrt(along.x * along.x + along.z * along.z);
        if (rises < along.y && level > 1e-4f)
        {
            float wide = Mathf.Sqrt(1f - rises * rises) / level;
            way = Turn(along, new Vector3(along.x * wide, rises, along.z * wide)) * way;
            up = Mathf.Max(up, over * Soft(Rim(way) - high, _bladeSoon));
        }
        at.y += up;
    }

    /// <summary>Whether the arm is clear of the table when its elbow is here.</summary>
    internal static bool IsClear(Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 table)
    {
        for (int i = 1; i <= Steps; i++)
        {
            float share = (float)i / Steps;
            if (!IsClear(shoulder + (elbow - shoulder) * share, table) || (i < Steps && !IsClear(elbow + (wrist - elbow) * share, table)))
            {
                return false;
            }
        }
        return true;
    }

    private const int Steps = 5;

    private static bool IsClear(Vector3 at, Vector3 table) => at.y - table.y >= Arm - _falls * Mathf.Max(0f, Beside(at, table) - Arm);

    /// <summary>How far a place is beside the table. Less than 0: over it or under it.</summary>
    private static float Beside(Vector3 at, Vector3 table) => Mathf.Max(Mathf.Abs(at.x) - table.x, Mathf.Abs(at.z) - table.z);

    /// <summary>How high the middle of a blade has to be that is turned like this. A flat one still has a hand beside it.</summary>
    private static float Rim(Quaternion way)
    {
        float flat = (way * Vector3.forward).y;
        return Mathf.Max(Blade * Mathf.Sqrt(Mathf.Max(0f, 1f - flat * flat)) + Air, Lowest);
    }

    /// <summary>0 for less than 0, and else the number itself, without a kink in between.</summary>
    private static float Soft(float lacks, float soon) =>
        lacks <= -soon ? 0f : lacks >= soon ? lacks : (lacks + soon) * (lacks + soon) / (4f * soon);

    private static float Smooth(float share)
    {
        share = Mathf.Clamp01(share);
        return share * share * (3f - 2f * share);
    }

    /// <summary>The shortest turn from one way to another. Both are one metre long and not opposite to each other.</summary>
    private static Quaternion Turn(Vector3 from, Vector3 to)
    {
        Vector3 axis = Vector3.Cross(from, to);
        float w = 1f + Vector3.Dot(from, to), size = 1f / Mathf.Sqrt(axis.sqrMagnitude + w * w);
        return new Quaternion(axis.x * size, axis.y * size, axis.z * size, w * size);
    }
}
