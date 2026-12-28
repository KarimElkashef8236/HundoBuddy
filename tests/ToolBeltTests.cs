using System;
using System.Collections.Generic;
using HarmonyLib;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of the tools on your body and in both hands can be tried without the game.</summary>
internal static class ToolBeltTests
{
    private const float Frame = 1f / 72f; // Seconds. The slowest headset.
    private const float Reach = 0.16f;    // What ReachForBelt is by default.
    private const float Early = 0.35f;    // How much too soon a hand may close for a thing, see HandDesk.

    public static void Run()
    {
        Parts();
        Repairing();
        Blades();
        Swings();
        Mirror();
        Torch();
        Body();
        Belt();
        Fidgets();
    }

    private static bool Near(Vector3 a, Vector3 b, float by = 1e-3f) => (a - b).magnitude <= by;

    private static void Parts()
    {
        Check("belt: what you are repairing can be read", WeldTogether.Resolve());
        string missing = "";
        try { if (!NitroxBridge.ResolveLook()) missing = "not resolved"; } catch (Exception e) { missing = e.Message; }
        Check("belt: where a friend looks can be read", missing == "", missing);
    }

    private static void Repairing()
    {
        int worst = 0, wrong = 0;
        var random = new System.Random(7);
        for (int i = 0; i < 2000; i++)
        {
            var place = new Vector3(Some(random, 30f), Some(random, 30f), Some(random, 30f));
            Vector3 rounded = place + new Vector3(Some(random, 0.05f), Some(random, 0.05f), Some(random, 0.05f));
            worst = Math.Max(worst, WeldTogether.SpotOf(place));
            if (!WeldTogether.SameSpot(WeldTogether.SpotOf(place), WeldTogether.SpotOf(rounded))) wrong++;
        }
        Check("repair: both games mean the same spot, also when they round differently", wrong == 0, $"{wrong} wrong");
        Check("repair: a spot fits into a float", worst < 1 << 24 && WeldTogether.SpotOf(new Vector3(-0.1f, -30f, 31.9f)) >= 0, $"{worst}");
        int here = WeldTogether.SpotOf(new Vector3(1f, 2f, 3f));
        Check("repair: a crack a metre away is another one",
            !WeldTogether.SameSpot(here, WeldTogether.SpotOf(new Vector3(2f, 2f, 3f))) && !WeldTogether.SameSpot(here, WeldTogether.SpotOf(new Vector3(1f, 1f, 3f)))
            && !WeldTogether.SameSpot(here, WeldTogether.SpotOf(new Vector3(1f, 2f, 4f))));
        Check("repair: a spot at the edge of the numbers has neighbours too",
            WeldTogether.SameSpot(WeldTogether.SpotOf(new Vector3(0f, 0f, 0f)), WeldTogether.SpotOf(new Vector3(-0.25f, 0f, -0.25f))));
        Check("repair: only sparks get brighter, not smoke or bubbles",
            BrightSparks.IsSpark("xSparks") && !BrightSparks.IsSpark("xSmk_1") && !BrightSparks.IsSpark("xBubbles") && !BrightSparks.IsSpark("BlobA"));
    }

    private static float Some(System.Random random, float most) => (float)(random.NextDouble() * 2.0 - 1.0) * most;

    private static void Blades()
    {
        float apart = BladeLine.Closest(new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0.5f, 0.1f, -1f), new Vector3(0.5f, 0.1f, 1f),
            out float onA, out float onB);
        Check("blades: where two crossed blades meet", Math.Abs(apart - 0.1f) < 1e-4f && Math.Abs(onA - 0.75f) < 1e-3f && Math.Abs(onB - 0.5f) < 1e-3f, $"{apart} {onA} {onB}");
        apart = BladeLine.Closest(Vector3.zero, new Vector3(0f, 1f, 0f), new Vector3(0.3f, 2f, 0f), new Vector3(0.3f, 3f, 0f), out onA, out onB);
        Check("blades: one above the other, side by side", Math.Abs(apart - Mathf.Sqrt(1.09f)) < 1e-3f && onA == 1f && onB == 0f, $"{apart} {onA} {onB}");
        apart = BladeLine.Closest(Vector3.zero, Vector3.zero, new Vector3(0f, 0f, 2f), new Vector3(0f, 0f, 2f), out _, out _);
        Check("blades: a blade without a length is a point", Math.Abs(apart - 2f) < 1e-4f, $"{apart}");

        // The slow way: try many places on both.
        var random = new System.Random(3);
        float off = 0f;
        for (int i = 0; i < 200; i++)
        {
            Vector3 a = Any(random), b = Any(random), c = Any(random), d = Any(random);
            float best = float.MaxValue;
            for (int j = 0; j <= 50; j++)
            {
                for (int k = 0; k <= 50; k++)
                {
                    best = Math.Min(best, (Vector3.Lerp(a, b, j / 50f) - Vector3.Lerp(c, d, k / 50f)).magnitude);
                }
            }
            float found = BladeLine.Closest(a, b, c, d, out _, out _);
            off = Math.Max(off, Math.Max(found - best - 1e-3f, best - found - 0.06f));
        }
        Check("blades: the sum finds the nearest place", off <= 0f, $"{off}");
    }

    private static Vector3 Any(System.Random random) => new(Some(random, 1f), Some(random, 1f), Some(random, 1f));

    /// <summary>Swings an arm and counts the cuts. The blade is always in something.</summary>
    private static int Cuts(float seconds, Func<float, Vector3> tip, Func<float, float> hand, float trigger = -1f)
    {
        var gate = new SwingGate();
        int cuts = 0;
        for (float now = 1f; now < 1f + seconds; now += Frame)
        {
            if (trigger >= 0f && Math.Abs(now - 1f - trigger) < Frame / 2f) gate.UsedTrigger(now);
            if (gate.Cuts(now, tip(now - 1f), hand(now - 1f), 2.6f, 0.9f))
            {
                gate.Cut(now, tip(now - 1f));
                cuts++;
            }
        }
        return cuts;
    }

    private static void Swings()
    {
        Vector3 Slash(float t) => t < 0.4f ? new Vector3(4f * Mathf.Sin(t / 0.4f * Mathf.PI), 0f, 0f) : Vector3.zero;
        Check("swing: one slash is one cut", Cuts(2f, Slash, _ => 1.5f) == 1);
        Check("swing: a slow hand cuts nothing", Cuts(2f, _ => new Vector3(1.5f, 0f, 0f), _ => 0.8f) == 0);
        Check("swing: a flick of the wrist cuts nothing", Cuts(2f, Slash, _ => 0.4f) == 0);
        Check("swing: a blade that stays fast cuts once", Cuts(3f, _ => new Vector3(4f, 0f, 0f), _ => 2f) == 1);
        int wild = Cuts(3f, t => new Vector3(5f * Mathf.Sin(t * 12f), 0f, 0f), _ => 2f);
        Check("swing: slashing back and forth isn't faster than the trigger", wild >= 3 && wild <= 6, $"{wild}");
        Check("swing: the trigger in the middle of a swing doesn't cut twice", Cuts(1f, Slash, _ => 1.5f, 0.05f) == 0);
        var gate = new SwingGate();
        gate.Cut(5f, new Vector3(4f, 0f, 0f));
        Check("swing: a trigger right after a cut belongs to it", gate.JustCut(5.2f, 0.4f) && !gate.JustCut(5.6f, 0.4f));

        // The game's knife only cuts about half a second after the trigger was pulled.
        bool Second(float cut, float pull, float knife)
        {
            var both = new SwingGate();
            if (pull < cut) both.Pulled(pull);
            both.Cut(cut, Vector3.right);
            if (pull >= cut) both.Pulled(pull);
            return !both.JustCut(knife, 0.4f);
        }
        Check("swing: nor when the game's knife is slow to follow", !Second(5f, 5.1f, 5.7f) && !Second(5f, 5.35f, 5.95f));
        Check("swing: nor when the swing cuts between the pull and that", !Second(5f, 4.8f, 5.3f));
        Check("swing: but a trigger of its own cuts", Second(5f, 5.6f, 6.1f) && Second(5f, 5.45f, 6f));

        var pace = new PaceMeter();
        Vector3 speed = Vector3.zero;
        for (int i = 0; i < 20; i++) speed = pace.Add(i * Frame, new Vector3(i * Frame * 3f, 0f, 0f));
        Check("swing: how fast a hand moves", Near(speed, new Vector3(3f, 0f, 0f), 0.01f), $"{speed}");
        Check("swing: a hitch isn't a swing", pace.Add(20 * Frame + 0.5f, new Vector3(9f, 0f, 0f)) == Vector3.zero);
        for (int i = 0; i < 20; i++) pace.Add(10f + i * Frame, Vector3.zero);
        Check("swing: a controller that jumps isn't one either", pace.Add(10f + 20 * Frame, new Vector3(2f, 0f, 0f)) == Vector3.zero);
    }

    private static void Mirror() =>
        Check("hands: a mirror swaps one direction only", Near(HandAxes.Swap(new Vector3(1f, 2f, 3f), new Vector3(1f, 0f, 0f)), new Vector3(-1f, 2f, 3f)));

    private static void Torch()
    {
        bool same = true;
        foreach (TorchClip.Place place in new[] { TorchClip.Place.Hand, TorchClip.Place.Shoulder })
        {
            foreach (bool lit in new[] { false, true })
            {
                FriendTorch.Unpack(FriendTorch.Pack(place, lit), out TorchClip.Place gotPlace, out bool gotLit);
                same &= gotPlace == place && gotLit == lit;
            }
        }
        FriendTorch.Unpack(255, out TorchClip.Place strange, out bool on);
        Check("torch: where it is arrives as it was sent", same);
        Check("torch: a place from a newer version is none", strange == TorchClip.Place.None && !on && FriendTorch.Pack(TorchClip.Place.None, false) == 0);
        Quaternion fixedUp = FriendTorch.Normal(new Quaternion(0f, 2f, 0f, 0f));
        Check("torch: a broken turn doesn't break the picture",
            fixedUp == new Quaternion(0f, 1f, 0f, 0f) && FriendTorch.Normal(new Quaternion(0f, 0f, 0f, 0f)) == new Quaternion(0f, 0f, 0f, 1f));
    }

    // ---------- Your body ----------

    /// <summary>Eyes of somebody whose neck stays where it is, looking right by one angle and down by the other. Degrees.</summary>
    private static void Look(BodyFrame body, float right, float down, float seconds, Vector3 neck)
    {
        float yaw = right * Mathf.Deg2Rad, pitch = down * Mathf.Deg2Rad;
        var ahead = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), -Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
        var up = new Vector3(Mathf.Sin(yaw) * Mathf.Sin(pitch), Mathf.Cos(pitch), Mathf.Cos(yaw) * Mathf.Sin(pitch));
        for (float t = 0f; t < seconds; t += Frame)
        {
            body.Step(neck + up * 0.1f + ahead * 0.09f, ahead, up, Frame);
        }
    }

    // Not fields: this class is loaded before the tests know where Unity's own files are.
    private static Vector3 Hip => Place("_rightHip");

    private static Vector3 Place(string name) => (Vector3)AccessTools.Field(typeof(BeltTools), name).GetValue(null);

    private static Vector3 Neck => new(0.5f, 1.5f, -0.2f);

    private static void Body()
    {
        var body = new BodyFrame();
        Look(body, 0f, 0f, 0.1f, Neck);
        Vector3 straight = body.Hip(Hip);
        Check("body: the hip is under the eyes, to the right", Near(straight, Neck + new Vector3(0.24f, 0.1f - 0.62f, 0.09f)), $"{straight}");
        Look(body, 0f, 70f, 3f, Neck);
        Check("body: looking down at the belt doesn't move it", Near(body.Hip(Hip), straight, 0.01f), $"{body.Hip(Hip) - straight}");
        Look(body, 35f, 40f, 1f, Neck);
        Check("body: a glance at the hip hardly moves it", Near(body.Hip(Hip), straight, 0.05f), $"{(body.Hip(Hip) - straight).magnitude}");
        Look(body, 90f, 0f, 20f, Neck);
        Check("body: turned around for good, the belt comes along", body.Ahead.x > 0.95f, $"{body.Ahead}");
        float far = 0f;
        for (int right = 0; right <= 720; right += 5)
        {
            Look(body, right, 0f, Frame, Neck);
            float yaw = right * Mathf.Deg2Rad;
            far = Math.Max(far, Mathf.Acos(Mathf.Clamp(body.Ahead.x * Mathf.Sin(yaw) + body.Ahead.z * Mathf.Cos(yaw), -1f, 1f)) * Mathf.Rad2Deg);
        }
        Check("body: the head never turns further than a neck can", far > 0f && far <= 92f, $"{far}");

        body.Forget();
        Look(body, 0f, 0f, 0.1f, Neck);
        Vector3 before = body.Hip(Hip);
        for (int i = 1; i <= 30; i++) Look(body, 0f, 10f, Frame, Neck + new Vector3(0f, -0.05f, 0.25f) * (i / 30f));
        Vector3 moved = body.Hip(Hip) - before;
        Check("body: leaning forward for a moment leaves most of the hip behind", moved.z < 0.15f && moved.z > 0f, $"{moved}");
        Look(body, 0f, 0f, 0.1f, Neck + new Vector3(3f, 0f, 0f));
        Check("body: after a jump of the view it is right there", Near(body.Hip(Hip), before + new Vector3(3f, 0f, 0f), 0.01f), $"{body.Hip(Hip) - before}");

        Check("body: straight down and straight up still have a front",
            Near(BodyFrame.Facing(new Vector3(0f, -1f, 0f), new Vector3(0f, 0f, 1f)), new Vector3(0f, 0f, 1f))
            && Near(BodyFrame.Facing(new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, -1f)), new Vector3(0f, 0f, 1f)));

        // Where a hand is that doesn't want a tool, from upright eyes. All with the default reach.
        body.Forget();
        Look(body, 0f, 0f, 0.1f, Neck);
        Vector3 eyes = Neck + new Vector3(0f, 0.1f, 0.09f);
        var idle = new Dictionary<string, Vector3>
        {
            ["hanging"] = new(0.25f, -0.92f, 0.05f), ["in the lap"] = new(0.12f, -0.55f, 0.25f), ["on an armrest"] = new(0.3f, -0.5f, 0.12f),
            ["held out"] = new(0.2f, -0.3f, 0.45f), ["swimming"] = new(0.35f, -0.4f, 0.2f),
        };
        string near = "";
        foreach (KeyValuePair<string, Vector3> pose in idle)
        {
            float away = (body.Hip(Hip) - eyes - pose.Value).magnitude;
            if (away < Reach) near += $"{pose.Key} {away:0.00} ";
        }
        Check("body: a hand that rests isn't at the hip", near == "", near);
    }

    // ---------- The belt ----------

    private enum Sight
    {
        Sees,
        /// <summary>The headset doesn't see the hand.</summary>
        Lost,
        /// <summary>The hand does something else, or the PDA is open.</summary>
        Busy,
    }

    /// <summary>Moves a hand along a line towards a place and says how often a closing grip would take the tool.</summary>
    /// <param name="sight">What is known of the hand. After a take it is busy for two frames, as in the game.</param>
    private static int Takes(Func<float, float> distance, Func<float, bool> closed, float seconds, Func<float, Sight> sight = null)
    {
        var gate = new BeltGate();
        var grip = new WheelGrip();
        int takes = 0;
        float before = distance(0f), busyUntil = -1f;
        for (float t = 0f; t < seconds; t += Frame)
        {
            float away = distance(t);
            if (grip.Step(closed(t), gate.Offer >= 0, false, t, Early))
            {
                takes++;
                gate.Used();
                busyUntil = t + 1.5f * Frame;
            }
            Sight seen = t < busyUntil ? Sight.Busy : sight?.Invoke(t) ?? Sight.Sees;
            if (seen == Sight.Sees)
            {
                gate.Step(0, away, Reach, Math.Abs(away - before) / Frame, Frame);
            }
            else if (seen == Sight.Lost)
            {
                gate.Lost(Frame);
            }
            else
            {
                gate.Clear();
            }
            before = away;
        }
        return takes;
    }

    /// <summary>Takes a tool with a fist and counts the frames in which the tool would hear of the trigger.</summary>
    /// <param name="later">Frames from the grip to the trigger. The hand was empty, so before the grip there is no tool.</param>
    private static int FistUses(int later)
    {
        const int Grip = 20, Opens = 70;
        var trigger = new FistTrigger();
        int uses = 0;
        for (int frame = 0; frame < 100; frame++)
        {
            bool down = frame >= Grip + later && frame < Opens;
            trigger.Step(down, frame >= Grip && frame < Grip + 36, false, frame * Frame);
            if (frame >= Grip && down && !trigger.Hides(down)) uses++;
        }
        return uses;
    }

    private static void Belt()
    {
        float Reaching(float t) => Math.Max(0.03f, 0.6f - t); // A metre per second, and there after 0.57 s.
        bool Fists(float t) => t % 0.8f < 0.3f; // A hand that opens and closes, over and over.
        Check("belt: reach there and close the hand", Takes(Reaching, t => t > 1f, 2f) == 1);
        Check("belt: closing it twice there takes only once", Takes(Reaching, t => (t > 1f && t < 1.2f) || t > 1.5f, 3f) == 1);
        Check("belt: a grip that only taps twice there takes once", Takes(Reaching, t => t > 1f && t % 0.3f < 0.02f, 2f) == 1);
        Check("belt: you may look which tool it is before you close your hand", Takes(Reaching, t => t > 5.5f, 7f) == 1);
        Check("belt: a hand that closes a moment before it is there takes it too", Takes(Reaching, t => t > 0.45f, 2f) == 1);
        Check("belt: losing sight of a resting hand for a moment is no new reach",
            Takes(Reaching, t => t > 8f && Fists(t), 20f, t => t % 1.3f < 0.3f ? Sight.Lost : Sight.Sees) == 0);
        Check("belt: losing sight of it on the way there is no reason to refuse",
            Takes(Reaching, t => t > 1.2f, 2f, t => t > 0.4f && t < 0.8f ? Sight.Lost : Sight.Sees) == 1);
        Check("belt: a hand that is there when the PDA closes didn't come for a tool",
            Takes(t => t < 1f ? 0.6f : 0.05f, t => t > 2.5f && Fists(t), 6f, t => t < 2f ? Sight.Busy : Sight.Sees) == 0);
        var hitch = new BeltGate();
        hitch.Step(0, 0.6f, Reach, 2f, Frame);
        hitch.Step(0, 0.05f, Reach, 0f, 0.3f); // How fast it is, nobody knows in such a frame.
        hitch.Step(0, 0.05f, Reach, 2f, Frame);
        Check("belt: one long frame isn't a hand that waits", hitch.Offer < 0);
        Check("belt: a hand that rests there takes nothing", Takes(_ => 0.05f, t => t > 4f && Fists(t), 20f) == 0
            && Takes(Reaching, t => t > 8f && Fists(t), 20f) == 0);
        Check("belt: a hand that comes along closed takes nothing until it opens there", Takes(Reaching, t => t < 1f, 3f) == 0
            && Takes(Reaching, t => t < 1f || (t > 1.3f && t < 1.6f), 3f) == 1);
        Check("belt: neither does one that only sweeps past", Takes(t => Math.Abs(0.8f - 1.5f * t), t => t > 0.53f, 2f) == 0);
        Check("belt: or one that swims beside the hip", Takes(t => 0.24f + 0.05f * Mathf.Sin(t * 5f), Fists, 20f) == 0);
        Check("belt: after going away it works again",
            Takes(t => t < 0.2f || (t > 1f && t < 2f) ? 0.5f : 0.05f, t => (t > 0.5f && t < 0.7f) || (t > 2.5f && t < 2.7f), 4f) == 2);
        Check("belt: the trigger in a fist doesn't use the tool that was just taken", FistUses(3) == 0 && FistUses(-3) == 0);
        Check("belt: a full hand puts back only what came from there",
            BeltTools.Works(1, 1, true) && !BeltTools.Works(0, 1, true) && !BeltTools.Works(0, -1, true) && BeltTools.Works(0, -1, false) && !BeltTools.Works(0, 0, false));
    }

    /// <summary>
    /// Ten minutes of a hand that does something else and closes every now and then, five centimetres off in every direction.
    /// Says how often each of them would have drawn a tool.
    /// </summary>
    private static int Draws(Func<float, Vector3> palm, int seed, Func<float, bool> grips = null)
    {
        var random = new System.Random(seed);
        var gate = new BeltGate();
        var grip = new WheelGrip();
        var pace = new PaceMeter();
        Vector3[] places = { Place("_rightHip"), Place("_leftHip"), Place("_rightShoulder"), Place("_leftShoulder") };
        Vector3 off = Vector3.zero, goal = Vector3.zero;
        int draws = 0;
        float changesAt = 0f, nextGoal = 0f, busyUntil = -1f;
        bool closed = false;
        for (float t = 0f; t < 600f; t += Frame)
        {
            if (t > nextGoal)
            {
                nextGoal = t + 0.4f + (float)random.NextDouble();
                goal = new Vector3(Some(random, 0.05f), Some(random, 0.05f), Some(random, 0.05f));
            }
            off = Vector3.Lerp(off, goal, 5f * Frame);
            if (t > changesAt)
            {
                closed = !closed;
                changesAt = t + 0.2f + 2f * (float)random.NextDouble();
            }
            if (grip.Step(grips?.Invoke(t) ?? closed, gate.Offer >= 0, false, t, Early))
            {
                draws++;
                gate.Used();
                busyUntil = t + 1.5f * Frame;
            }
            Vector3 at = palm(t) + off;
            int nearest = 0;
            for (int i = 1; i < places.Length; i++)
            {
                nearest = (places[i] - at).magnitude < (places[nearest] - at).magnitude ? i : nearest;
            }
            float speed = pace.Add(t, at).magnitude;
            if (t < busyUntil) gate.Clear();
            else gate.Step(nearest, (places[nearest] - at).magnitude, Reach, speed, Frame);
        }
        return draws;
    }

    private static void Fidgets()
    {
        var hands = new Dictionary<string, Func<float, Vector3>>
        {
            ["hanging"] = _ => new Vector3(0.25f, -0.92f, 0.05f),
            ["walking"] = t => new Vector3(0.27f, -0.9f + 0.06f * Mathf.Abs(Mathf.Sin(t * 5f)), 0.05f + 0.22f * Mathf.Sin(t * 5f)),
            ["in the lap"] = _ => new Vector3(0.12f, -0.55f, 0.25f),
            ["held out"] = _ => new Vector3(0.2f, -0.3f, 0.45f),
            // From in front of the chest out to the side and back, every two seconds.
            ["swimming"] = t => new Vector3(0.32f - 0.18f * Mathf.Cos(t * 3f), -0.38f - 0.06f * Mathf.Sin(t * 3f), 0.32f + 0.15f * Mathf.Cos(t * 3f)),
        };
        string drawn = "";
        foreach (KeyValuePair<string, Func<float, Vector3>> hand in hands)
        {
            int draws = Draws(hand.Value, 11) + Draws(hand.Value, 12);
            if (draws > 0) drawn += $"{hand.Key} {draws} ";
        }
        Check("belt: hands that do something else draw nothing in twenty minutes", drawn == "", drawn);
        // Over the shoulder and forward, past the place there. The hand closes in front and opens at the end of the throw.
        int thrown = Draws(t => new Vector3(0.28f, 0.02f, 0.15f + 0.35f * Mathf.Cos(t * 2.5f)), 11, t => Mathf.Sin(t * 2.5f - 0.7f) > -0.95f);
        Check("belt: neither does one that throws something it picked up in front of you", thrown == 0, $"{thrown}");
        int armrest = Draws(_ => new Vector3(0.3f, -0.5f, 0.12f), 11);
        Check("belt: one on an armrest hardly ever does", armrest <= 3, $"{armrest} in ten minutes");
    }
}
