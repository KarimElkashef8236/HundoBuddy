using System;
using HundoBuddy;
using UnityEngine;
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
        Bowing();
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
        var hand = new LastSeen();
        Vector3 place = new Vector3(1f, 2f, 3f), never = place;
        var turn = new Quaternion(0f, 1f, 0f, 0f);
        hand.Bridge(false, ref never, ref turn);
        hand.Bridge(true, ref place, ref turn);
        Vector3 madeUp = new Vector3(9f, 9f, 9f), back = new Vector3(1.1f, 2f, 3f);
        var madeUpTurn = new Quaternion(0f, 0f, 0f, 1f);
        hand.Bridge(false, ref madeUp, ref madeUpTurn);
        hand.Bridge(true, ref back, ref turn);
        Check("tracking: friends see a lost hand stay where it was, and then where it is", never == place && madeUp == place && madeUpTurn.y == 1f && back.x == 1.1f);
    }

    // A friend's back bends until his head is where his eyes are. See RemoteVrHands.Bow.cs.
    private static void Bowing()
    {
        Vector3 up = Vector3.up, upright = new(0f, 0.6f, 0.02f);
        Check("bow: who stands straight stays as he is", !BowSums.Turn(upright, new Vector3(0f, 0.55f, 0.018f), up, out _, out _));
        bool isBent = BowSums.Turn(upright, new Vector3(0f, 0.3f, 0.5f), up, out Vector3 axis, out float degrees);
        Check("bow: down on a shot the back bends ahead", isBent && axis.x > 0.999f && degrees > 54f && degrees < 58f, $"{degrees:F1} degrees around {axis.x:F2} {axis.y:F2} {axis.z:F2}");
        bool isAside = BowSums.Turn(upright, new Vector3(-0.3f, 0.5f, 0f), up, out axis, out degrees);
        Check("bow: and to the side", isAside && axis.z > 0.99f && degrees > 28f && degrees < 33f, $"{degrees:F1} degrees");
        bool isDeep = BowSums.Turn(up * 0.6f, new Vector3(0f, -0.4f, 0.5f), up, out axis, out degrees);
        Check("bow: never further than a back can", isDeep && axis.x > 0.999f && degrees > 71.9f && degrees < 72.1f, $"{degrees:F1} degrees");
        Check("bow: what is bent far enough isn't bent again", !BowSums.Turn(new Vector3(0f, 0.3f, 0.5f), new Vector3(0f, 0.27f, 0.45f), up, out _, out _));
        Check("bow: whoever sits on the floor, and broken numbers, bend nobody", !BowSums.Turn(upright, new Vector3(0f, 0.1f, 0.1f), up, out _, out _)
            && !BowSums.Turn(upright, new Vector3(float.NaN, 1f, 0f), up, out _, out _)
            && !BowSums.Turn(upright, new Vector3(float.PositiveInfinity, 1f, 0f), up, out _, out _) && !BowSums.Turn(upright, up * -0.5f, up, out _, out _));
        bool isWhole = true;
        for (int count = 1; count < 8; count++)
        {
            float all = 0f;
            for (int bone = 0; bone < count; bone++)
            {
                all += BowSums.Part(bone, count);
            }
            isWhole &= Math.Abs(all - 1f) < 1e-5f;
        }
        Check("bow: the bones share all of it", isWhole);
        // The back of the game's figure, and where the head of somebody is who aims.
        Vector3[] bones = { new(0f, -0.62f, -0.30f), new(0.01f, -0.51f, -0.29f), new(0.01f, -0.38f, -0.33f), new(0.01f, -0.24f, -0.32f), new(0f, -0.10f, -0.26f), new(0f, -0.07f, -0.25f), new(0f, 0f, -0.23f) };
        foreach (float share in new[] { 0.5f, 1f })
        {
            var at = (Vector3[])bones.Clone();
            var turn = new Quaternion[at.Length];
            for (int i = 0; i < turn.Length; i++)
            {
                turn[i] = new Quaternion(0f, 0f, 0f, 1f);
            }
            Vector3 aims = new(0f, -0.39f, 0.35f);
            bool isDone = BowSums.Bend(at, turn, aims, Vector3.up, share);
            float stretched = 0f, last = -1f;
            bool isRound = true;
            for (int i = 1; i < at.Length; i++)
            {
                stretched = Math.Max(stretched, Math.Abs((at[i] - at[i - 1]).magnitude - (bones[i] - bones[i - 1]).magnitude));
                isRound &= turn[i].x >= last; // Each one is turned further ahead than the one below it.
                last = turn[i].x;
            }
            Vector3 head = at[at.Length - 1] - at[0], wanted = aims - at[0];
            double lean = Math.Atan2(head.z, head.y) * 180 / Math.PI, whole = Math.Min(72, Math.Atan2(wanted.z, wanted.y) * 180 / Math.PI);
            Check($"bow: the back of the figure bends in an arc, {share:P0} of the way", isDone && stretched < 1e-4f && isRound && at[0] == bones[0] && turn[0].w == 1f
                && Math.Abs(lean - 6.4 - (whole - 6.4) * share) < 1.5, $"leans {lean:F1} of {whole:F1} degrees, stretched {stretched:F5}");
        }
        // Bent over the table: the bridge hand far ahead on the left, the cue hand back on the right. Then the other way round.
        Vector3 chest = new(0f, 1.1f, 0.2f), spine = new Vector3(0f, 0.6f, 0.8f), onLeft = chest + new Vector3(-0.17f, 0.02f, 0.02f), onRight = chest + new Vector3(0.17f, 0.02f, 0.02f);
        Vector3 farLeft = new(-0.05f, 0.85f, 0.72f), nearRight = new(0.15f, 0.85f, 0f), nowhere = new(float.NaN, 0f, 0f);
        const float armLength = 0.49f;
        float turnsLeft = BowSums.Twist(chest, spine, onLeft, onRight, farLeft, nearRight, armLength, armLength);
        float turnsRight = BowSums.Twist(chest, spine, onLeft, onRight, new Vector3(-nearRight.x, nearRight.y, nearRight.z), new Vector3(-farLeft.x, farLeft.y, farLeft.z), armLength, armLength);
        var chain = new Quaternion[7];
        for (int i = 0; i < chain.Length; i++)
        {
            chain[i] = new Quaternion(0f, 0f, 0f, 1f);
        }
        BowSums.Twist(chain, 4, spine, turnsLeft);
        float reachBefore = (farLeft - onLeft).magnitude, reachAfter = (farLeft - chest - chain[4] * (onLeft - chest)).magnitude;
        Check("bow: the shoulder of the bridge hand comes forward, whichever hand that is", Math.Abs(turnsLeft) >= 10f && Math.Abs(turnsLeft + turnsRight) < 0.01f && reachAfter < reachBefore - 0.03f,
            $"{turnsLeft} and {turnsRight} degrees, {reachBefore:F2} m to {reachAfter:F2}");
        Check("bow: the chest turns most, the hips and the face not at all", chain[0].w == 1f && chain[6].w == 1f && chain[1].w > chain[2].w && chain[2].w > chain[3].w
            && chain[3].w > chain[4].w && chain[5].w > chain[4].w);
        Check("bow: hands within reach and free hands turn nobody", BowSums.Twist(chest, spine, onLeft, onRight, onLeft + new Vector3(0f, -0.3f, 0.2f), nowhere, armLength, armLength) == 0f
            && BowSums.Twist(chest, spine, onLeft, onRight, nowhere, nowhere, armLength, armLength) == 0f);
        Check("arms: one that reaches stays as long as it is, the others grow up to a third", BowSums.Longer(0.4f, armLength, 1f) == 1f && BowSums.Longer(0.55f, armLength, 1f) is > 1.1f and < 1.2f
            && BowSums.Longer(3f, armLength, 1f) == 1.3f && BowSums.Longer(3f, armLength, 0f) == 1f && BowSums.Longer(float.NaN, armLength, 1f) == 1f && BowSums.Longer(0.5f, 0f, 1f) == 1f
            && BowSums.ShoulderOut(0.4f, armLength, 1f) == 0f && BowSums.ShoulderOut(3f, armLength, 1f) == 0.09f && BowSums.ShoulderOut(3f, armLength, 0f) == 0f && BowSums.ShoulderOut(float.NaN, armLength, 1f) == 0f);
        Vector3 standsAt = new(0f, 0.3f, 0f), farOn = new(0.2f, 0f, 0.74f), step = BowSums.Step(standsAt, farOn, armLength, Vector3.up), after = farOn - standsAt - step;
        Check("arms: what even the longest one doesn't reach brings the whole figure nearer, over the floor", step.y == 0f && step.magnitude > 0.02f
            && Math.Abs(after.magnitude - (0.97f * armLength * 1.3f + 0.09f)) < 0.002f, $"{step.magnitude:F2} m nearer, then {after.magnitude:F2} to reach");
        Check("arms: but a hand's breadth at most, and not for what is within reach, nor for a free hand",
            Math.Abs(BowSums.Step(standsAt, farOn * 5f, armLength, Vector3.up).magnitude - BowSums.MostNearer) < 0.001f
            && BowSums.Step(standsAt, new Vector3(0.1f, 0f, 0.4f), armLength, Vector3.up) == Vector3.zero && BowSums.Step(standsAt, nowhere, armLength, Vector3.up) == Vector3.zero
            && BowSums.Step(standsAt, new Vector3(0f, -3f, 0f), armLength, Vector3.up) == Vector3.zero);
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
