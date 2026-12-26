using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// Between the axes of the game around the table and those of Unity. The court has x along the table and z up; the table
/// in the ship has z along and y up. The three axes only swap places in a circle, so nothing turns inside out, and a spin
/// keeps its sign. Nobody else may convert anything.
/// </summary>
internal static class TennisAxes
{
    public static V3 ToCourt(Vector3 table) => new V3(table.z, table.x, table.y);

    public static Vector3 ToTable(V3 court) => new((float)court.y, (float)court.z, (float)court.x);

    public static Rot ToCourt(Quaternion table) => new Rot(table.z, table.x, table.y, table.w);

    public static Quaternion ToTable(Rot court) => new((float)court.y, (float)court.z, (float)court.x, (float)court.w);
}
