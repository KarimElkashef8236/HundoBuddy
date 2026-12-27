using System;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// Where the rods of the score boards and the post of the panel are, in the axes of the table: x across, y up from its top,
/// z along it. Plain numbers. The places on the parts are those of art/models/court.py, and the tests compare them.
/// </summary>
internal static class CourtSums
{
    /// <summary>From the middle of a score board to the pins that it hangs on, along the board's own axes. One on each side.</summary>
    internal static readonly Vector3 Pin = new(0.42f, 0.283f, 0.010f);

    /// <summary>From the middle of the panel to the pin that it turns on, along the panel's own axes.</summary>
    internal static readonly Vector3 Joint = new(0f, -0.020f, 0.048f);

    /// <summary>
    /// Where the rod begins over the pin of a board, how far below the panel's pin its tube ends, and how high the foot's
    /// sleeve is.
    /// </summary>
    internal const float Eye = 0.040f, Neck = 0.058f, Sleeve = 0.440f;

    private const float Carpet = 0.0085f; // That of the games room lies on its floor.

    private const float InSleeve = 0.05f; // So far the tube goes down into it.

    /// <summary>What holds a board.</summary>
    internal struct Hanging
    {
        /// <summary>Between the two pins, at the board's own end: z is always above 0.</summary>
        public Vector3 Pin;
        public float RodFrom, RodLong;
        /// <summary>How steeply the ceiling where the rods end falls away from the table, in degrees.</summary>
        public float Slope;
    }

    // Measured over the pins. The hull comes down at both ends of the table, and much lower at the one where the ship's own
    // x is below 0.
    private const float RoomTop = 2.140f, LowTop = 1.956f, LowSlope = 51.6f, HighTop = 2.588f, HighSlope = 27.9f;

    /// <param name="up">Of the board's middle, as its other numbers: metres, and degrees that its top leans to the table.</param>
    /// <param name="isInRoom">In the games room, and not in the ship.</param>
    /// <param name="isLowEnd">In the ship: the end at which the hull comes down lower.</param>
    internal static Hanging Hang(float up, float along, float lean, bool isInRoom, bool isLowEnd)
    {
        Vector3 pin = new Vector3(0f, up, along) + Tilt(-lean) * new Vector3(0f, Pin.y, Pin.z);
        float top = isInRoom ? RoomTop : isLowEnd ? LowTop : HighTop;
        return new Hanging
        {
            Pin = pin,
            RodFrom = pin.y + Eye,
            RodLong = Math.Max(0.001f, top - pin.y - Eye),
            Slope = isInRoom ? 0f : isLowEnd ? LowSlope : HighSlope,
        };
    }

    /// <summary>Where something goes that lies or stands on the floor. On the carpet it comes higher, or it would be under it.</summary>
    /// <param name="place">As it is in the ship and in the dark hall.</param>
    internal static Vector3 OnFloor(Vector3 place, bool isInRoom) => isInRoom ? new Vector3(place.x, place.y + Carpet, place.z) : place;

    /// <summary>The post below the panel.</summary>
    internal struct Post
    {
        public Vector3 Joint;
        public float TubeFrom, TubeLong;
        /// <summary>The panel is so low that there is no room for it.</summary>
        public bool IsTooShort;
    }

    /// <param name="place">The middle of the panel, and how it leans and turns, as in TennisPanelLayout.</param>
    /// <param name="floor">What the foot stands on.</param>
    internal static Post Stand(Vector3 place, float lean, float turn, float floor)
    {
        Vector3 joint = place + StandSums.Turn(turn) * (Tilt(lean) * Joint);
        float from = floor + Sleeve - InSleeve, length = joint.y - Neck - from;
        return new Post { Joint = joint, TubeFrom = from, TubeLong = length, IsTooShort = length < InSleeve };
    }

    /// <summary>Around the axis to the right: above 0, the upper end goes away from whoever looks along z.</summary>
    internal static Quaternion Tilt(float degrees)
    {
        double half = degrees * Math.PI / 360;
        return new Quaternion((float)Math.Sin(half), 0f, 0f, (float)Math.Cos(half));
    }
}
