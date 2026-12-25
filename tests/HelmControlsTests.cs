using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of HelmControls can be tried without the game.</summary>
internal static class HelmControlsTests
{
    private static readonly float[] Rates = { 45f, 72f, 90f, 120f };

    public static void Run()
    {
        Cameras();
        Laser();
        Facing();
        Holding();
        Seat();
        Fingertip();
        Pad();
    }

    private static Vector3 Toward(float yaw, float pitch = 0f)
    {
        double y = yaw * Math.PI / 180, p = pitch * Math.PI / 180;
        return new Vector3((float)(Math.Sin(y) * Math.Cos(p)), (float)-Math.Sin(p), (float)(Math.Cos(y) * Math.Cos(p)));
    }

    private static void Cameras()
    {
        double worst = 0;
        for (int yaw = -175; yaw < 180; yaw += 5)
        {
            foreach (float pitch in new[] { -70f, -25f, 0f, 45f, 80f })
            {
                worst = Math.Max(worst, Math.Abs(HelmCameras.LevelYaw(Toward(yaw, pitch), 0f) - yaw));
            }
        }
        Check("helm: the camera view turns with the camera, whatever its tilt", worst < 0.01, $"{worst:E1} degrees off");
        Check("helm: a camera that looks straight down leaves the view where it was", HelmCameras.LevelYaw(new Vector3(0.01f, -1f, 0f), 33f) == 33f);
        Check("helm: the game's own parts were found", HelmCameras.Resolve() && HelmButtons.Resolve() && HelmPad.Resolve());
        Check("helm: SteamVR's buttons and stick were found", HelmInput.Resolve(Assembly.Load("SteamVR").GetType("Valve.VR.SteamVR_Input")));
    }

    private static void Laser()
    {
        Check("helm: the pilot can press every button", HelmButtons.MayPress(true, 50f));
        Check("helm: someone behind the seat can press them too", HelmButtons.MayPress(false, 2.4f));
        Check("helm: someone further back can't", !HelmButtons.MayPress(false, 3.1f));
        Check("helm: the lights wait only while the laser is on a button",
            HelmButtons.JustPointedAt(100, 99) && HelmButtons.JustPointedAt(100, 100) && !HelmButtons.JustPointedAt(100, 98));
    }

    /// <summary>Seconds after sitting down at which the view is recentred, or -1.</summary>
    private static float Recentred(float hz, Func<float, float> yaw, Vector3 place, float before = 10f)
    {
        var head = new StraightHead();
        for (int i = 0; i < before * hz; i++) head.Follow(1f / hz, Toward(yaw(i / hz - before), 15f));
        head.Sit();
        for (int i = 0; i < 20 * hz; i++)
        {
            if (head.Step(1f / hz, Toward(yaw(i / hz), 10f), place)) return i / hz;
        }
        return -1f;
    }

    private static void Facing()
    {
        Vector3 moved = new(0.3f, 0f, 0f);
        Check("helm: looking straight ahead, sitting down recentres at once", Rates.All(hz => Recentred(hz, _ => 40f, moved) == 0f));
        float[] late = Rates.Select(hz => Recentred(hz, t => t > -0.4f && t < 2f ? 70f : 0f, moved)).ToArray();
        Check("helm: with your head turned, it waits until you look ahead again", late.All(t => t > 2.2f && t < 2.5f), string.Join(", ", late));
        Check("helm: a seat that fits already isn't recentred later", Rates.All(hz => Recentred(hz, t => t > -0.4f && t < 2f ? 70f : 0f, Vector3.zero) < 0f));
        Check("helm: it gives up when you keep looking away", Rates.All(hz => Recentred(hz, t => t > -0.4f && t < 11f ? 70f : 0f, moved) < 0f));
        Check("helm: glancing past the front doesn't count", Recentred(90f, t => t < -0.4f ? 0f : t < 9f ? 60f * (float)Math.Cos(t * 6) : 60f, moved) < 0f);
        Check("helm: just after joining, it recentres as before", Recentred(90f, t => t * 100f, moved, 0.5f) == 0f);

        var head = new StraightHead();
        for (int i = 0; i < 900; i++) head.Follow(0.011f, Toward(0f));
        head.Sit();
        bool first = head.Step(0.011f, Toward(60f), moved);
        head.Forget();
        Check("helm: recentring by hand ends the waiting", !first && !Enumerable.Range(0, 900).Any(_ => head.Step(0.011f, Toward(0f), moved)));
        head.Follow(2f, Toward(0f));
        head.Sit();
        bool atOnce = head.Step(0.011f, Toward(0f), moved) && !head.Late;
        head.Sit();
        head.Step(0.011f, Toward(60f), moved);
        bool later = Enumerable.Range(0, 90).Any(_ => head.Step(0.011f, Toward(0f), moved)) && head.Late;
        Check("helm: it says whether you will see your view jump", atOnce && later);
        head.Sit();
        head.Stand();
        Check("helm: so does standing up", !head.Step(0.011f, Toward(0f), moved));
        Check("helm: angles count the same both ways, also behind you",
            Math.Abs(StraightHead.Between(Toward(170f), Toward(-170f)) - 20f) < 0.01f && Math.Abs(StraightHead.Between(Toward(-30f), Toward(15f)) - 45f) < 0.01f);
        Check("helm: straight down isn't a direction", StraightHead.Between(new Vector3(0f, -1f, 0f), Toward(0f)) == 180f);
    }

    private static void Holding()
    {
        foreach (float hz in new[] { 72f, 120f })
        {
            var stick = new HeldLong();
            var at = new List<float>();
            for (int i = 0; i < 6 * hz; i++)
            {
                float now = i / hz;
                bool held = (now >= 1f && now < 1.8f) || (now >= 2f && now < 4.5f); // Too short, then long enough.
                if (stick.Step(now, held)) at.Add(now);
            }
            Check($"helm: holding the stick counts once, after a second ({hz} Hz)", at.Count == 1 && at[0] >= 3f && at[0] < 3.05f, string.Join(", ", at));
        }
    }

    private static void Seat()
    {
        double worst = 0;
        foreach (float hz in Rates)
        {
            float height = 0f;
            for (int i = 0; i < (int)hz; i++) height = HelmSeat.Pushed(height, 1f, 1f / hz, 0.4f);
            worst = Math.Max(worst, Math.Abs(height - 0.2f));
        }
        Check("helm: the seat moves as fast in every headset", worst < 1e-4, $"{worst:E1}");
        Check("helm: a stick that isn't quite in the middle leaves the seat alone", HelmSeat.Pushed(0.1f, -0.3f, 1f, 0.4f) == 0.1f);
        Check("helm: the seat stops at its limits", HelmSeat.Pushed(0.39f, 1f, 1f, 0.4f) == 0.4f && HelmSeat.Pushed(-0.39f, -1f, 1f, 0.4f) == -0.4f);
    }

    /// <summary>How often a fingertip that follows this path presses. In metres through the panel.</summary>
    private static int Presses(float hz, float seconds, Func<float, float> depth)
    {
        var finger = new FingerPress();
        int count = 0;
        for (int i = 0; i < seconds * hz; i++)
        {
            if (finger.Step(10f + i / hz, depth(i / hz))) count++;
        }
        return count;
    }

    private static void Fingertip()
    {
        Check("helm: a poke presses once", Rates.All(hz => Presses(hz, 1f, t => -0.1f + 0.3f * Math.Min(t, 0.5f)) == 1));
        Check("helm: so does a quick one", Rates.All(hz => Presses(hz, 1f, t => -0.2f + 1.5f * Math.Min(t, 0.2f)) == 1));
        Check("helm: trembling in the panel doesn't press again",
            Rates.All(hz => Presses(hz, 3f, t => t < 0.5f ? -0.1f + 0.2f * t : 0.015f * (float)Math.Sin(t * 40)) == 1));
        Check("helm: pulling back and poking again does", Rates.All(hz => Presses(hz, 2f, t => -0.06f * (float)Math.Cos(t * 2 * Math.PI)) == 2));
        Check("helm: leaning into it slowly doesn't press", Rates.All(hz => Presses(hz, 5f, t => -0.06f + 0.03f * t) == 0));
        Check("helm: coming from behind doesn't press", Rates.All(hz => Presses(hz, 1f, t => 0.2f - 0.4f * t) == 0));
        Check("helm: a hand that jumps through doesn't press", Rates.All(hz => Presses(hz, 1f, t => t < 0.5f ? -0.2f : 0.1f) == 0));

        var finger = new FingerPress();
        finger.Step(1f, -0.04f);
        bool near = finger.Near;
        finger.Lost();
        Check("helm: a hand that was gone starts over", near && !finger.Near && !finger.Step(1.01f, 0.01f));
    }

    private static void Pad()
    {
        var left = new List<HelmPadLayout.Spot>(HelmPadLayout.Speeds) { HelmPadLayout.Engine };
        var right = new List<HelmPadLayout.Spot> { HelmPadLayout.Cameras, HelmPadLayout.Silent, HelmPadLayout.Decoy, HelmPadLayout.Sonar, HelmPadLayout.Shield };
        bool apart = true;
        foreach (List<HelmPadLayout.Spot> panel in new[] { left, right })
        {
            for (int i = 0; i < panel.Count; i++)
            {
                for (int j = 0; j < i; j++)
                {
                    HelmPadLayout.Spot a = panel[i], b = panel[j];
                    apart &= Math.Abs(a.X - b.X) >= (a.Width + b.Width) / 2 || Math.Abs(a.Y - b.Y) >= (a.Height + b.Height) / 2;
                }
            }
        }
        Check("helm: no two finger buttons overlap", apart);
        float smallest = left.Concat(right).Min(s => Math.Min(s.Width, s.Height)) * HelmPadLayout.UnitSize;
        Check("helm: each is big enough for a finger", smallest >= 0.06f, $"{smallest * 100:F1} cm");

        // From the seat: right, up, towards the bow. The wheel's rim goes 27 cm around its middle, and hands hold it.
        Vector3 wheel = new(0f, -0.346f, 0.38f), shoulder = new(0.18f, -0.22f, -0.17f);
        float nearest = float.MaxValue, furthest = 0f;
        foreach ((List<HelmPadLayout.Spot> panel, Vector3 centre) in new[] { (left, HelmPadLayout.LeftCentre), (right, HelmPadLayout.RightCentre) })
        {
            Vector3 forward = (centre - HelmPadLayout.Eyes).normalized;
            Vector3 across = Vector3.Cross(Vector3.up, forward).normalized, up = Vector3.Cross(forward, across);
            Vector3 side = new(centre.x < 0f ? -shoulder.x : shoulder.x, shoulder.y, shoulder.z);
            foreach (HelmPadLayout.Spot spot in panel)
            {
                Vector3 At(float x, float y) => centre + (across * (spot.X + x * spot.Width / 2) + up * (spot.Y + y * spot.Height / 2)) * HelmPadLayout.UnitSize;
                furthest = Math.Max(furthest, (At(0, 0) - side).magnitude);
                foreach (int x in new[] { -1, 1 })
                {
                    foreach (int y in new[] { -1, 1 }) nearest = Math.Min(nearest, (At(x, y) - wheel).magnitude);
                }
            }
        }
        Check("helm: they stay clear of the wheel and the hands on it", nearest > 0.267f + 0.1f, $"{nearest * 100:F0} cm from its middle");
        Check("helm: they are within an arm's reach", furthest < 0.7f, $"{furthest * 100:F0} cm from the shoulder");
        Check("helm: a finger finds the button it is on", HelmPadLayout.Decoy.Contains(-31f, 60f) && !HelmPadLayout.Decoy.Contains(-31f, 80f));
    }
}
