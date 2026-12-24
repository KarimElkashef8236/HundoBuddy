using System;
using HundoBuddy;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What is shared next to the hands: which ones are there, the PDA, tool sparks, and leaning.</summary>
internal static class BodyTests
{
    public static void Run()
    {
        Flags();
        Tracking();
        LeanOffset();
        LeanLimits();
        LeanBody();
    }

    private static void Flags()
    {
        var f = new float[14];
        bool all = true;
        for (int flags = 0; flags < 256; flags++)
        {
            HandPose sent = CodecTests.SomePose();
            sent.Flags = (byte)flags;
            double rt = HandCodec.EncodePose(9, 1, sent, f);
            all &= HandCodec.TryDecodePose(9, rt, f, out _, out HandPose got) && got.Flags == (flags & 15);
        }
        Check("pose: PDA and tool flags arrive, unknown ones are dropped", all);

        // A hand with broken numbers is left out, without losing what else was said.
        HandPose bad = CodecTests.SomePose();
        bad.Lx = 9f;
        bad.Flags = HandCodec.FlagLeft | HandCodec.FlagRight | HandCodec.FlagPda;
        double badRt = HandCodec.EncodePose(9, 1, bad, f);
        Check("pose: a hand too far away is dropped, the rest stays",
            HandCodec.TryDecodePose(9, badRt, f, out _, out HandPose rest) && rest.Flags == (HandCodec.FlagRight | HandCodec.FlagPda));
    }

    private static void Tracking()
    {
        float last = -100f;
        Check("tracking: a controller never seen doesn't count", !ControllerTracking.Counts(false, 0f, ref last) && !ControllerTracking.Counts(false, 50f, ref last));
        Check("tracking: it counts as soon as it is seen", ControllerTracking.Counts(true, 60f, ref last));
        Check("tracking: a short dropout is bridged", ControllerTracking.Counts(false, 60.2f, ref last));
        Check("tracking: a longer one isn't", !ControllerTracking.Counts(false, 60.4f, ref last));
        Check("tracking: and it comes back at once", ControllerTracking.Counts(true, 60.5f, ref last) && last == 60.5f);
    }

    private static void LeanOffset()
    {
        // SubmersedVR puts the view 15 cm behind the character's origin, along the way the stick turned you.
        double worst = 0;
        for (int yaw = -360; yaw <= 720; yaw += 15)
        {
            Eyes(yaw, 0, 0, out float ex, out float ez);
            LeanSync.Offset(ex, ez, yaw, out float x, out float z);
            worst = Math.Max(worst, Math.Sqrt(x * x + z * z));
        }
        Check("lean: standing in the middle is no lean, whichever way you face", worst < 1e-5, $"worst {worst:E1} m");

        Eyes(90, 0.2, 0.1, out float lx, out float lz);
        LeanSync.Offset(lx, lz, 90, out float gotX, out float gotZ);
        Check("lean: a lean comes out in the world's axes", Near(gotX, 0.2) && Near(gotZ, 0.1), $"{gotX:F3}, {gotZ:F3}");

        // Turning around on the spot in your room: the eyes stay, so the avatar's origin has to go around them.
        Eyes(0, 0, 0, out lx, out lz);
        LeanSync.Offset(lx, lz, 180, out gotX, out gotZ);
        Check("lean: the avatar's eyes stay in place when you turn around in your room",
            Near(gotX + Math.Sin(Math.PI) * -0.15, lx) && Near(gotZ + Math.Cos(Math.PI) * -0.15, lz), $"{gotX:F3}, {gotZ:F3}");
    }

    private static void LeanLimits()
    {
        bool within = true;
        for (float d = -1f; d < 5f; d += 0.01f)
        {
            float w = LeanSync.Wanted(d);
            within &= w >= 0f && w <= LeanSync.MaxLean && w <= Math.Max(0f, d);
        }
        Check("lean: never more than asked, or than 40 cm", within);
        Check("lean: small and normal leans are kept as they are", LeanSync.Wanted(0.02f) == 0.02f && LeanSync.Wanted(0.3f) == 0.3f && LeanSync.Wanted(1f) == 0.4f);
        Check("lean: a view that isn't on the character doesn't count", LeanSync.Wanted(2.5f) == 0f && LeanSync.Wanted(4000f) == 0f);
        Check("lean: broken numbers don't count", LeanSync.Wanted(float.NaN) == 0f && LeanSync.Wanted(float.PositiveInfinity) == 0f);
        Check("lean: it stops before a wall", Near(LeanSync.StopShort(0.4f, 0.25f), 0.23) && LeanSync.StopShort(0.2f, 0.4f) == 0.2f);
        Check("lean: touching something already means no lean", LeanSync.StopShort(0.4f, 0f) == 0f && LeanSync.StopShort(0.4f, 0.01f) == 0f);
    }

    private static void LeanBody()
    {
        // The game's sizes: 1.5 m standing, 0.5 m swimming.
        const float Radius = 0.27f;
        LeanSync.Span(-0.45f, 1.5f, Radius, out float low, out float high);
        Check("lean: standing, the body reaches from step height to the head", Near(high + Radius, 0.3) && Near(low - Radius, -0.9), $"{low - Radius:F2} to {high + Radius:F2}");
        LeanSync.Span(0.05f, 0.5f, Radius, out low, out high);
        Check("lean: swimming, the body is a ball", low == high && Near(low, 0.05));
        LeanSync.Span(0f, 0.7f, Radius, out low, out high);
        Check("lean: a short body never turns upside down", low <= high);
    }

    private static void Eyes(double rigYaw, double leanX, double leanZ, out float x, out float z)
    {
        double turn = rigYaw * Math.PI / 180;
        x = (float)(Math.Sin(turn) * -0.15 + leanX);
        z = (float)(Math.Cos(turn) * -0.15 + leanZ);
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-4;
}
