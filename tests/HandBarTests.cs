using System;
using HundoBuddy;
using UnityEngine;

namespace HundoBuddyTests;

/// <summary>Hands closing around bars: where the bar comes to lie, which way round, and the fingers.</summary>
internal static class HandBarTests
{
    public static void Run()
    {
        var random = new System.Random(8);
        Vector3 Any(float size) => new((float)(random.NextDouble() - 0.5) * size, (float)(random.NextDouble() - 0.5) * size, (float)(random.NextDouble() - 0.5) * size);
        Quaternion Turn()
        {
            Vector3 v = Any(2f);
            float w = (float)random.NextDouble() - 0.5f, size = Mathf.Sqrt(Vector3.Dot(v, v) + w * w);
            return new Quaternion(v.x / size, v.y / size, v.z / size, w / size);
        }
        float Far(Vector3 v) => Mathf.Sqrt(Vector3.Dot(v, v));

        float worstMiddle = 0f, worstWay = 0f, worstRoom = 0f, worstTurn = 0f;
        for (int i = 0; i < 2000; i++)
        {
            bool isLeft = i % 2 == 0;
            var bar = new HandBar(Any(1f), Any(1f) + new Vector3(0f, 0.01f, 0f), 0.02f, 0.016f + 0.04f * (float)random.NextDouble(), i % 3 == 0);
            Quaternion real = Turn();
            Vector3 wrist = bar.Middle + Any(0.4f);
            bar.Fit(isLeft, wrist, real, out Vector3 held, out Quaternion turn);
            Vector3 middle = held + turn * HandBar.InFist(isLeft, bar.Thick) - bar.Middle;
            float along = Vector3.Dot(middle, bar.Way);
            worstMiddle = Math.Max(worstMiddle, Far(middle - bar.Way * along));
            worstRoom = Math.Max(worstRoom, Math.Abs(along));
            // The thumb's end of the fist: from the little finger to the index one, which is -z in the right hand.
            var thumb = new Vector3(0.2f, -0.1f, -0.97f) / 0.99544f;
            float aligned = Vector3.Dot(turn * (isLeft ? -thumb : thumb), bar.Way);
            worstWay = Math.Max(worstWay, 1f - (bar.IsEitherWay ? Math.Abs(aligned) : aligned));
            worstTurn = Math.Max(worstTurn, Math.Abs(turn.x * turn.x + turn.y * turn.y + turn.z * turn.z + turn.w * turn.w - 1f));
        }
        Program.Check("bar in hand: it runs through the middle of the fist", worstMiddle < 1e-4f, worstMiddle.ToString("0.000000"));
        Program.Check("bar in hand: the hand stays on the part made for it", worstRoom <= 0.0201f, worstRoom.ToString("0.0000"));
        Program.Check("bar in hand: the thumb points to its end", worstWay < 1e-4f, worstWay.ToString("0.000000"));
        Program.Check("bar in hand: a real turn comes out", worstTurn < 1e-4f);
        OneWayRound(Turn, Any);

        var grip = new HandBar(new Vector3(0f, 0.2f, 0f), new Vector3(0f, 3f, 0f), 0.01f, 0.034f);
        grip.Fit(false, new Vector3(0.1f, 0.2f, 0f), Turn(), out Vector3 first, out Quaternion firstTurn);
        grip.Fit(false, first, firstTurn, out Vector3 again, out Quaternion againTurn);
        Program.Check("bar in hand: a hand that already holds it stays as it is", Far(again - first) < 1e-4f && Math.Abs(Dot(firstTurn, againTurn)) > 0.99999f);
        Quaternion opposite = HandBar.FromTo(new Vector3(0f, 1f, 0f), new Vector3(0f, -1f, 0f));
        Program.Check("bar in hand: also when it is held the wrong way round", Far(opposite * new Vector3(0f, 1f, 0f) - new Vector3(0f, -1f, 0f)) < 1e-4f);

        var thin = new float[FingerCurls.PerHand];
        var thick = new float[FingerCurls.PerHand];
        bool isRising = true;
        HandBar.Fingers(0.005f, thin);
        for (float size = 0.01f; size < 0.08f; size += 0.001f)
        {
            HandBar.Fingers(size, thick);
            for (int finger = 0; finger < thin.Length; finger++)
            {
                isRising &= thick[finger] <= thin[finger] + 1e-6f && thick[finger] > 0.4f && thick[finger] <= 1f;
                thin[finger] = thick[finger];
            }
        }
        Program.Check("bar in hand: the thicker it is, the more open the fingers", isRising);
        HandBar.Fingers(0.030f, thick);
        Program.Check("bar in hand: 30 mm as measured", Math.Abs(thick[1] - 0.71f) < 1e-4f && Math.Abs(thick[4] - 0.79f) < 1e-4f, thick[1].ToString());
        Program.Check("bar in hand: the lever's grip is one for a fist", LeverLook.Grip.Thick > 0.028f && LeverLook.Grip.Thick < 0.038f);
    }

    /// <summary>A grip with a trigger: the fist may be turned around it only a little, or the finger would miss the trigger.</summary>
    private static void OneWayRound(Func<Quaternion> turned, Func<float, Vector3> any)
    {
        float worst = 0f, most = 0f, worstWay = 0f;
        bool same = true;
        for (int i = 0; i < 2000; i++)
        {
            bool isLeft = i % 2 == 0;
            Vector3 way = any(1f) + new Vector3(0f, 0.01f, 0f), palm = any(1f);
            var free = new HandBar(any(1f), way, 0.01f, 0.04f);
            var bar = new HandBar(free.Middle, way, 0.01f, 0.04f, palm: palm, swing: 10f);
            Quaternion real = turned();
            Vector3 wrist = bar.Middle + any(0.3f);
            bar.Fit(isLeft, wrist, real, out _, out Quaternion turn);
            Vector3 faces = turn * new Vector3(0f, isLeft ? -1f : 1f, 0f);
            faces -= bar.Way * Vector3.Dot(faces, bar.Way);
            float off = Mathf.Acos(Mathf.Clamp(Vector3.Dot(faces / Mathf.Sqrt(Vector3.Dot(faces, faces)), bar.Palm), -1f, 1f)) * Mathf.Rad2Deg;
            worst = Math.Max(worst, off);
            most += off > 9.9f ? 1f : 0f;
            var thumb = new Vector3(0.2f, -0.1f, -0.97f) / 0.99544f;
            worstWay = Math.Max(worstWay, 1f - Vector3.Dot(turn * (isLeft ? -thumb : thumb), bar.Way));
            if (off < 9f)
            {
                free.Fit(isLeft, wrist, real, out _, out Quaternion asItWas);
                same &= Math.Abs(Dot(asItWas, turn)) > 0.9999f;
            }
        }
        Program.Check("bar in hand: a grip with a front is never held from behind", worst < 10.1f && most > 1000f, $"{worst:0.00} degrees");
        Program.Check("bar in hand: its thumb still points to its end", worstWay < 1e-4f, worstWay.ToString("0.000000"));
        Program.Check("bar in hand: a hand that is about right isn't turned", same);
    }

    private static float Dot(Quaternion a, Quaternion b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
}
