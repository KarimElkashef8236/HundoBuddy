using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of ShipInterior can be tried without the game.</summary>
internal static class ShipInteriorTests
{
    public static void Run()
    {
        Ladders();
        Blink();
        Hatch();
        Docking();
        Leaning();
        Raps();
        NoRaps();
        Loudness();
    }

    private static void Ladders()
    {
        Check("ladders: ladders and the dive hatch are ours, nothing else is",
            new[] { "cyclops_ladder_long", "cyclops_ladder_short_left", "cyclops_ladder_short_right", "cyclops_outerhatch_in", "cyclops_outerhatch_out" }
                .All(ShipLadders.IsOurs)
            && !new[] { "cyclops_steering_start", "cyclops_dock", "cyclops_launch", "exosuit_dock", "bed_up", "", null }.Any(ShipLadders.IsOurs));

        double worst = 0;
        for (int degrees = -175; degrees <= 175; degrees += 25)
        {
            double turn = degrees * Math.PI / 180;
            var facing = new Vector3((float)Math.Sin(turn), 0.4f, (float)Math.Cos(turn)); // Looking up a little doesn't matter.
            worst = Math.Max(worst, Math.Abs(ShipLadders.Yaw(facing) - degrees));
        }
        Check("ladders: the way you face is kept, whichever it is", worst < 0.01, $"worst {worst:0.000} degrees");
    }

    private static void Blink()
    {
        if (Hooks.FindAssembly("SteamVR") == null)
        {
            WireTests.LoadNitrox();
        }
        Check("ladders: SteamVR's fade was found", ViewFade.Resolve());
        Check("ladders: the blink waits for the new place to be drawn", !ViewFade.IsOver(false, 0.2f, 1) && !ViewFade.IsOver(false, 0.01f, 10));
        Check("ladders: the blink is short", ViewFade.IsOver(false, 0.1f, ViewFade.Frames));
        Check("ladders: the way out keeps it dark, but never for long", !ViewFade.IsOver(true, 0.5f, 50) && ViewFade.IsOver(true, ViewFade.Longest, 1));
    }

    private static void Hatch()
    {
        bool open = false, ours = false;
        ShipDoors.Decide(false, false, ref open, ref ours);
        bool shut = !open && !ours;
        ShipDoors.Decide(true, false, ref open, ref ours);
        bool opened = open && ours;
        ShipDoors.Decide(true, true, ref open, ref ours);
        ShipDoors.Decide(false, true, ref open, ref ours);
        bool waits = open;
        ShipDoors.Decide(false, false, ref open, ref ours);
        Check("hatch: opens for a friend, and closes behind them", shut && opened && !open && !ours);
        Check("hatch: doesn't close on you when the friend has gone", waits);

        open = true;
        ours = false;
        ShipDoors.Decide(true, true, ref open, ref ours);
        ShipDoors.Decide(false, false, ref open, ref ours);
        Check("hatch: what the game opened for you is the game's to close", open && !ours);
    }

    private static void Docking()
    {
        Check("docking: only the four docking animations", new[] { "cyclops_launch", "cyclops_dock", "exosuit_launch", "exosuit_dock" }.All(CalmDockingView.IsDocking)
            && !CalmDockingView.IsDocking("cyclops_ladder_long") && !CalmDockingView.IsDocking(null));
        Vector3 up = new Vector3(0.1f, 1f, -0.2f).normalized; // A ship that isn't level.
        Vector3 flat = CalmDockingView.Flatten(new Vector3(0.6f, -0.5f, 0.8f), up);
        Check("docking: the view stays level with the ship", Math.Abs(Vector3.Dot(flat, up)) < 1e-5f && flat.x > 0.5f && flat.z > 0.5f, flat.ToString());
        Check("docking: looking straight up or down leaves the view alone", CalmDockingView.Flatten(-up, up) == Vector3.zero);
    }

    private static void Leaning()
    {
        Vector3 near = LeanSync.Over(new Vector3(0.2f, 0.1f, -0.15f), 0f), far = LeanSync.Over(new Vector3(-0.9f, -0.5f, -0.15f), 0f);
        Check("lean: aboard, a small lean is sent as it is", (near - new Vector3(0.2f, 0f, 0f)).magnitude < 1e-4f, near.ToString("0.000"));
        Check("lean: aboard, a far one stops at 40 cm and stays over the ground",
            Math.Abs(far.magnitude - LeanSync.MaxLean) < 1e-4f && far.x < 0f && far.y == 0f && Math.Abs(far.z) < 1e-4f, far.ToString("0.000"));

        MethodBase send = AccessTools.Method(Assembly.Load("NitroxClient").GetType("NitroxClient.MonoBehaviours.PlayerMovementBroadcaster", true),
            "BroadcastPlayerInCyclopsMovement");
        List<CodeInstruction> before = PatchProcessor.GetOriginalInstructions(send);
        int length = before.Count;
        MethodInfo read = AccessTools.PropertyGetter(typeof(Transform), "localPosition"), ours = AccessTools.Method(typeof(LeanSync), "PlaceAboard");
        List<CodeInstruction> after = LeanSync.Aboard_Transpiler(before).ToList();
        Check("lean: Nitrox's message from inside a Cyclops asks for the leaned place, once",
            after.Count == length && after.Count(i => i.Calls(ours)) == 1 && !after.Any(i => i.Calls(read)));
        Plugin.Log ??= new BepInEx.Logging.ManualLogSource("HundoBuddy"); // It says so in the log.
        var other = new List<CodeInstruction> { new(System.Reflection.Emit.OpCodes.Ret) };
        Check("lean: another Nitrox's message is left as it is", LeanSync.Aboard_Transpiler(other).Single().opcode == System.Reflection.Emit.OpCodes.Ret);
    }

    // ---------- Knocking ----------

    /// <summary>How an arm moves from one place to the next: speeding up and slowing down smoothly.</summary>
    private static float Smooth(float part)
    {
        part = Math.Max(0f, Math.Min(1f, part));
        return part * part * part * (10 - 15 * part + 6 * part * part);
    }

    /// <summary>Follows a hand along one line. Counts what is noticed going forward, as only that can meet the wall.</summary>
    private static int Count(float hz, float seconds, Func<float, float> along, float trembling = 0.0005f)
    {
        var detector = new KnockDetector();
        var random = new System.Random(5);
        int raps = 0;
        for (int frame = 0; frame < seconds * hz; frame++)
        {
            float now = 100f + frame / hz;
            Vector3 place = new Vector3(0.3f, 1.2f, 0.4f) + new Vector3(0.6f, 0f, 0.8f) * along(frame / hz);
            place += new Vector3(Shake(random), Shake(random), Shake(random)) * trembling;
            if (detector.Step(now, place) && Vector3.Dot(detector.Direction, new Vector3(0.6f, 0f, 0.8f)) > 0.7f)
            {
                raps++;
            }
        }
        return raps;
    }

    private static float Shake(System.Random random) => (float)(random.NextDouble() * 2 - 1);

    /// <summary>There in one go, and back in another, again and again.</summary>
    private static Func<float, float> Strokes(float length, float there, float back, float every, int times) => t =>
    {
        int turn = (int)((t - 0.3f) / every);
        if (t < 0.3f || turn >= times)
        {
            return 0f;
        }
        float since = t - 0.3f - turn * every;
        return length * (Smooth(since / there) - Smooth((since - there) / back));
    };

    private static readonly float[] Rates = { 60f, 72f, 90f, 120f };

    private static void Raps()
    {
        string wrong = "";
        foreach (float hz in Rates)
        {
            foreach ((float length, float there) in new[] { (0.1f, 0.12f), (0.15f, 0.15f), (0.25f, 0.2f), (0.08f, 0.1f) })
            {
                int three = Count(hz, 2.5f, Strokes(length, there, 0.15f, 0.36f, 3));
                if (three != 3) wrong += $" {length} m in {there} s at {hz} Hz: {three};";
            }
        }
        Check("knock: three raps are three raps, soft and hard, at any headset's rate", wrong == "", wrong);
    }

    private static void NoRaps()
    {
        int Most(float seconds, Func<float, float> along) => Rates.Max(hz => Count(hz, seconds, along));

        Check("knock: a hand held still trembles, but doesn't knock", Rates.Max(hz => Count(hz, 5f, _ => 0f, 0.003f)) == 0);
        Check("knock: reaching for something isn't knocking",
            Most(3f, Strokes(0.3f, 0.6f, 0.8f, 2f, 1)) + Most(3f, Strokes(0.4f, 0.7f, 0.7f, 2f, 1)) + Most(3f, Strokes(0.15f, 0.4f, 0.5f, 2f, 1)) == 0);
        Check("knock: a big swing isn't knocking", Most(3f, Strokes(0.9f, 0.7f, 0.9f, 2f, 1)) + Most(3f, Strokes(0.7f, 0.35f, 0.5f, 2f, 1)) == 0);
        Check("knock: a small tap with a finger's speed isn't knocking", Most(3f, Strokes(0.03f, 0.08f, 0.1f, 0.3f, 5)) == 0);
        Check("knock: recentring the view isn't knocking", Most(2f, t => t < 1f ? 0f : 0.35f) == 0);
        Check("knock: waving isn't knocking", Most(4f, t => 0.2f * (float)Math.Sin(t * 2 * Math.PI * 1.2)) == 0);
    }

    private static void Loudness()
    {
        bool rising = true;
        float last = 0f;
        for (float speed = KnockDetector.MinSpeed; speed < 6f; speed += 0.1f)
        {
            float volume = Knocking.Volume(Knocking.Pack(speed));
            rising &= volume >= last && volume >= 0.5f && volume <= 1f;
            last = volume;
        }
        Check("knock: harder is louder, and never too soft or too loud", rising && last == 1f && Knocking.Pack(float.MaxValue) == 255);
    }
}
