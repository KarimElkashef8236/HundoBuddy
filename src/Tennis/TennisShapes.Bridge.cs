using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>The same gloves for the pool table: one on the cloth with the cue on it, and one around the butt of the cue.</summary>
internal static partial class TennisShapes
{
    /// <summary>How high the cue lies over what the bridge hand lies on.</summary>
    internal const float BridgeHigh = 0.045f;

    /// <summary>
    /// The right hand as a bridge, seen from where the cue lies on it: z towards the tip, y up, and the cloth 45 mm below.
    /// The cue lies between the thumb, which leans on the first finger, and that finger's knuckle.
    /// </summary>
    public static TennisShape Bridge()
    {
        var shape = new TennisShape { Light = new Vector3(0.15f, 0.9f, -0.4f).normalized, Dark = 0.25f };
        const float Down = 0.0085f - BridgeHigh; // The middle of a fingertip that lies on the cloth.
        var wrist = new Vector3(0.048f, -0.020f, -0.098f);
        shape.Ball(new Vector3(0.031f, -0.0255f, -0.050f), new Vector3(0.036f, 0.0135f, 0.046f), 10, 16, Cloth);
        float[] across = { 0.0165f, 0.0345f, 0.0510f, 0.0650f }, ahead = { 0.000f, 0.002f, -0.006f, -0.018f };
        float[] spread = { -0.004f, 0.012f, 0.030f, 0.046f }, longs = { 0.076f, 0.082f, 0.070f, 0.052f };
        for (int finger = 0; finger < 4; finger++)
        {
            float thick = finger == 3 ? 0.0078f : 0.0085f;
            // The first knuckle stands highest, right beside the cue.
            var knuckle = new Vector3(across[finger], finger == 0 ? -0.0110f : -0.0150f - 0.002f * finger, ahead[finger]);
            shape.Rod(wrist + new Vector3((across[finger] - 0.040f) * 0.5f, 0f, 0.004f), knuckle, 0.0130f, 0.0112f, 10, Cloth);
            Vector3 tip = knuckle + new Vector3(spread[finger], 0f, longs[finger]);
            tip.y = Down;
            Vector3 middle = Vector3.Lerp(knuckle, tip, 0.52f);
            middle.y = Down + 0.013f;
            Bent(shape, thick, Cloth, knuckle, middle, tip);
        }
        // The thumb on the other side of the cue, its end turned up. The cue is 6 mm thick here, so nothing goes through it.
        Bent(shape, 0.0098f, Cloth, new Vector3(0.012f, -0.026f, -0.062f), new Vector3(-0.0100f, -0.0215f, -0.024f),
            new Vector3(-0.0175f, -0.0030f, 0.004f));
        CuffOf(shape, wrist, wrist + new Vector3(0.012f, 0.007f, -0.035f));
        return shape;
    }

    /// <summary>
    /// The left hand around the butt. In the axes of a cue: its tip looks along -z, y is up, and the middle of the fist is
    /// at 0. The palm is on the outer side, and the arm hangs from above, as it does when one is down on a shot.
    /// </summary>
    public static TennisShape CueFist()
    {
        var shape = new TennisShape { Light = new Vector3(0.45f, 0.85f, -0.25f).normalized, Dark = 0.22f };
        var wrist = new Vector3(0.012f, 0.068f, 0.006f);
        shape.Ball(new Vector3(0.0215f, 0.026f, 0f), new Vector3(0.0125f, 0.034f, 0.038f), 10, 14, Cloth);
        for (int finger = 0; finger < 4; finger++)
        {
            float z = -0.029f + 0.0190f * finger, thick = finger == 3 ? 0.0078f : 0.0088f;
            var knuckle = new Vector3(0.0265f, 0.004f, z);
            shape.Rod(wrist + new Vector3(0.004f, 0f, z * 0.45f), knuckle, 0.0132f, 0.0105f, 10, Cloth);
            // Around the cue from below, up on the other side.
            Bent(shape, thick, Cloth, knuckle, new Vector3(0.018f, -0.0205f, z + 0.001f), new Vector3(-0.012f, -0.0225f, z + 0.002f),
                new Vector3(-0.0245f, -0.002f, z + 0.002f));
        }
        Bent(shape, 0.0102f, Cloth, wrist + new Vector3(-0.006f, -0.014f, -0.010f), new Vector3(-0.0225f, 0.022f, -0.022f),
            new Vector3(-0.0245f, 0.003f, -0.042f));
        CuffOf(shape, wrist, wrist + new Vector3(0.002f, 0.040f, 0.004f));
        return shape;
    }
}
