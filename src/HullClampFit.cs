using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// How the clamps fit between the hull and a vehicle, and how their parts move. All of it in the vehicle's own axes, in
/// metres: right is +x, up is +y, the nose is +z. The model (art/models/clamps.py) has the same sizes. Where they come out
/// of the hull and where they hold on were measured on the game's own shapes. Pure sums, for testing.
/// </summary>
internal static class HullClampFit
{
    /// <summary>One arm.</summary>
    internal struct Arm
    {
        public Vector3 Root;             // Where it comes out of the hull, on its surface.
        public Vector3 Off;              // The way straight off the hull there.
        public Vector3 Bar;              // The middle of the beam above the vehicle.
        public float Half;               // From there to the hinge of each jaw.
        public float Jaw;                // From the hinge to the ball that its pad turns on.
        public Vector2 HoldRight, HoldLeft; // Where the pads touch the vehicle: how far out from its middle, and how high.
        public float Slope;              // How far the vehicle's side leans back there, in degrees from upright.
        public float Taper;              // How fast it gets narrower towards the tail there, in degrees.

        /// <summary>The ball on top of the beam, at the end of the mast.</summary>
        public Vector3 Ball => Bar + new Vector3(0f, OverBeam, 0f);
    }

    /// <summary>Where everything is at one moment. Angles in degrees; 0 is a jaw that hangs straight down.</summary>
    internal struct Moment
    {
        public float Mount;                // How far its foot is out of the hull, from 0 to 1.
        public float Mast;                 // How long the mast is. Below 0 its end is still inside the hull.
        public float Right, Left;          // The jaws, away from the vehicle.
        public float PadRight, PadLeft;    // The pads, against their jaws.
        public float Taper;                // Both pads, towards the tail.
    }

    internal const float OverBeam = 0.17f;                 // From the middle of the beam to the ball.
    internal const float PadDeep = 0.095f, Pressed = 0.008f; // From a pad's ball to its rubber, and how far that gives.
    private const float Horn = 0.17f;                      // From the hinge up to the pin that the ram pushes.
    private static readonly Vector2 Pin = new(-0.52f, 0.115f); // From the hinge to the ram's other pin, on the beam.

    // Not constants, so they can be tried out while the game runs.
    private static float _open = 65f, _inside = 0.25f;     // Degrees; metres that the beam is inside the hull before it comes out.

    private static float _farFrom = 15f, _nearFrom = 14f;  // Metres from your eyes. Two of them, or it would flicker at the border.

    private static readonly Vector3[] Roots =
    {
        new(0f, 2.065f, -0.06f), new(0f, 2.053f, -0.62f), new(0f, 3.683f, 0.3f), new(0f, 3.654f, -0.5f),
        new(1.435f, 1.962f, -0.06f), new(1.499f, 1.999f, -0.62f), new(1.408f, 3.742f, 0.3f), new(1.486f, 3.790f, -0.5f),
    };
    private static readonly Vector3[] Offs =
    {
        new(-0.135f, -0.990f, 0.050f), new(-0.143f, -0.990f, 0.011f), new(-0.150f, -0.987f, 0.049f), new(-0.143f, -0.990f, 0.011f),
        new(-0.510f, -0.855f, -0.100f), new(-0.783f, -0.607f, -0.138f), new(-0.510f, -0.856f, -0.086f), new(-0.783f, -0.607f, -0.138f),
    };

    private static readonly Vector2[] MothHolds = { new(0.899f, 0.08f), new(0.807f, 0.091f) };

    /// <summary>
    /// The beam is just above the roof. The arms hold a Seamoth by the painted hull behind its glass, between the roof hatch
    /// and the fin, and a Prawn Suit by its shoulders, in front of and behind its hatch.
    /// </summary>
    internal static Arm ArmOf(int place, bool suit, int number)
    {
        int at = (HullPlaces.IsBack(place) ? 4 : 0) + (suit ? 2 : 0) + number;
        var mirrored = new Vector3(HullPlaces.Side(place), 1f, 1f); // Seen from a vehicle on the ship's left. It faces the bow.
        Vector3 root = Roots[at], off = Offs[at];
        return new Arm
        {
            Root = new Vector3(root.x * mirrored.x, root.y, root.z),
            Off = new Vector3(off.x * mirrored.x, off.y, off.z) / off.magnitude,
            Bar = new Vector3(0f, suit ? 2.68f : 0.95f, root.z),
            Half = suit ? 1.38f : 1.06f,
            Jaw = suit ? 1.264f : 0.848f,
            HoldRight = suit ? new Vector2(number == 0 ? 1.145f : 1.245f, 1.42f) : MothHolds[number],
            HoldLeft = suit ? new Vector2(number == 0 ? 1.165f : 1.265f, 1.42f) : MothHolds[number],
            Slope = suit ? number == 0 ? 3.8f : -3.8f : number == 0 ? 17.5f : 19.8f,
            Taper = suit ? 0f : number == 0 ? 6.8f : 13f,
        };
    }

    /// <summary>Whether they are so far off that the simpler version does.</summary>
    /// <param name="was">Whether they were before.</param>
    internal static bool IsFar(float distance, bool was) => distance > (was ? _nearFrom : _farFrom);

    /// <summary>How far the arm has come out of the hull, and how far its jaws have closed after that.</summary>
    internal static void Steps(float closed, out float reach, out float grip)
    {
        reach = HullPlaces.Smooth(closed / 0.6f);
        grip = HullPlaces.Smooth((closed - 0.5f) / 0.5f);
    }

    /// <param name="closed">From 0, all the way inside the hull, to 1.</param>
    internal static Moment At(in Arm arm, float closed)
    {
        Steps(closed, out float reach, out float grip);
        float right = _open + (Shut(arm, arm.HoldRight) - _open) * grip, left = _open + (Shut(arm, arm.HoldLeft) - _open) * grip;
        return new Moment
        {
            Mount = HullPlaces.Smooth(closed / 0.2f),
            Mast = -_inside + ((arm.Ball - arm.Root).magnitude + _inside) * reach,
            Right = right,
            Left = left,
            PadRight = (arm.Slope - right) * grip, // An open one hangs square to its jaw. A closed one lies flat on the vehicle.
            PadLeft = (arm.Slope - left) * grip,
            Taper = arm.Taper * grip,
        };
    }

    /// <summary>The angle of a jaw whose pad lies on the vehicle there.</summary>
    private static float Shut(in Arm arm, Vector2 hold)
    {
        Vector2 ball = hold + Way(arm.Slope) * (PadDeep - Pressed);
        return (float)(Math.Atan2(ball.x - arm.Half, arm.Bar.y - ball.y) * 180.0 / Math.PI);
    }

    /// <summary>The way straight off a side that leans back this far.</summary>
    internal static Vector2 Way(float slope) => new(Mathf.Cos(slope * Mathf.Deg2Rad), Mathf.Sin(slope * Mathf.Deg2Rad));

    /// <summary>From the middle of the beam to the ball of a pad.</summary>
    internal static Vector2 PadBall(in Arm arm, float jaw) =>
        new(arm.Half + Mathf.Sin(jaw * Mathf.Deg2Rad) * arm.Jaw, -Mathf.Cos(jaw * Mathf.Deg2Rad) * arm.Jaw);

    /// <summary>The two pins of the ram that moves a jaw, from the middle of the beam, and its angle above level.</summary>
    internal static void Ram(in Arm arm, float jaw, out Vector2 onBeam, out Vector2 onJaw, out float angle)
    {
        onBeam = new Vector2(arm.Half + Pin.x, Pin.y);
        onJaw = new Vector2(arm.Half - Mathf.Sin(jaw * Mathf.Deg2Rad) * Horn, Mathf.Cos(jaw * Mathf.Deg2Rad) * Horn);
        angle = (float)(Math.Atan2(onJaw.y - onBeam.y, onJaw.x - onBeam.x) * 180.0 / Math.PI);
    }
}
