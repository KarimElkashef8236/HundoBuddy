using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>A friend's Seaglide: what Nitrox says about it, when its motor runs, and being pulled along by it.</summary>
internal static class GlideTogetherTests
{
    private const float Step = 1f / 90f; // SteamVR sets the physics to the headset's pace.

    public static void Run()
    {
        Torch();
        Guess();
        Sound();
        Feel();
        Steering();
        SwimCode();
        Rope(11f);
        Rope(14.6f); // What the game's own numbers would allow without anything on your back.
        RopeOdd();
        Surface();
    }

    private static void Torch()
    {
        WireTests.LoadNitrox();
        Check("glide: everything about torches was found in Nitrox", NitroxBridge.ResolveGlide());
        Guid id = Guid.NewGuid();
        bool read = NitroxBridge.ReadTorch(NitroxBridge.TorchPacket(id.ToByteArray(), true), out Guid item, out bool on);
        bool readOff = NitroxBridge.ReadTorch(NitroxBridge.TorchPacket(id.ToByteArray(), false), out _, out bool off);
        Check("glide: Nitrox's torch message says which one and on or off", read && readOff && item == id && on && !off
            && !NitroxBridge.ReadTorch(null, out _, out _));
    }

    /// <summary>A friend without HundoBuddy, seen four times a second.</summary>
    private static void Guess()
    {
        var guess = new MotorGuess();
        float now = 10f, at = 0f;
        bool Swim(float speed, float seconds, bool canRun = true)
        {
            for (float end = now + seconds; now < end;)
            {
                now += 0.25f;
                at += speed * 0.25f;
                guess.See(new Vector3(at, 0f, 0f), canRun, now);
            }
            return guess.Runs;
        }
        guess.See(new Vector3(500f, 0f, 0f), true, 1f); // Seen for the first time, far from where they are next.
        bool first = guess.Runs;
        bool still = Swim(0f, 1f), slow = Swim(2.5f, 1f), fast = Swim(9f, 1f), easing = Swim(2.5f, 1f), stopped = Swim(1f, 1f);
        Check("glide: a friend's motor runs when they are fast, and doesn't flicker",
            !first && !still && !slow && fast && easing && !stopped);
        bool inside = Swim(9f, 1f, canRun: false);
        Swim(0f, 1f);
        at += 300f; // Died, and is back home.
        bool moved = Swim(0f, 0.25f);
        Check("glide: not inside a ship, and not when they are moved", !inside && !moved);
        Swim(9f, 1f);
        guess.Stop();
        Check("glide: a Seaglide that is put away is quiet", !guess.Runs);
    }

    private static void Sound()
    {
        float last = 1f;
        bool falls = true;
        for (float distance = 1f; distance <= 50f; distance++)
        {
            float loud = GlideFriends.Loudness(distance, 40f);
            falls &= loud <= last;
            last = loud;
        }
        Check("glide: a friend's motor gets quieter with distance, down to nothing", falls && last == 0f
            && GlideFriends.Loudness(0f, 40f) == 1f && Math.Abs(GlideFriends.Loudness(20f, 40f) - 0.25f) < 1e-5f);
    }

    private static void Feel()
    {
        var feel = new MotorFeel();
        float now = 100f;
        Dictionary<MotorFeel.Pulse, int> Run(float seconds, bool runs, bool low = false)
        {
            var count = Enum.GetValues(typeof(MotorFeel.Pulse)).Cast<MotorFeel.Pulse>().ToDictionary(pulse => pulse, _ => 0);
            for (float end = now + seconds; now < end; now += Step)
            {
                count[feel.Step(now, runs, low)]++;
            }
            return count;
        }
        Dictionary<MotorFeel.Pulse, int> off = Run(1f, false), start = Run(3f, true), later = Run(4f, true), cruise = Run(20f, true);
        Check("glide: the motor kicks once and purrs", off[MotorFeel.Pulse.None] >= 89 && start[MotorFeel.Pulse.Kick] == 1
            && start[MotorFeel.Pulse.Purr] >= 20 && start[MotorFeel.Pulse.Purr] <= 25, $"{start[MotorFeel.Pulse.Purr]} pulses");
        Check("glide: the purr fades out when you keep going", later[MotorFeel.Pulse.Purr] is > 5 and < 25
            && cruise[MotorFeel.Pulse.None] == cruise.Values.Sum(), $"{later[MotorFeel.Pulse.Purr]} pulses");
        Run(0.3f, false);
        Dictionary<MotorFeel.Pulse, int> blip = Run(1f, true);
        Run(1.5f, false);
        Dictionary<MotorFeel.Pulse, int> again = Run(1f, true);
        Check("glide: only a real pause starts it over", blip[MotorFeel.Pulse.None] == blip.Values.Sum() && again[MotorFeel.Pulse.Kick] == 1);
        Dictionary<MotorFeel.Pulse, int> low = Run(25f, true, low: true), lowOff = Run(25f, false, low: true);
        Check("glide: a nearly empty battery is felt every ten seconds, while the motor runs",
            low[MotorFeel.Pulse.BatteryLow] == 3 && lowOff[MotorFeel.Pulse.None] == lowOff.Values.Sum(), $"{low[MotorFeel.Pulse.BatteryLow]} times");
    }

    private static void Steering()
    {
        Vector3 look = Vector3.forward, nose = Vector3.right;
        Vector3 half = GlideSteer.Wanted(look, nose, GlideSteering.Halfway);
        Check("steering: head, nose and halfway", GlideSteer.Wanted(look, nose, GlideSteering.Head) == look
            && GlideSteer.Wanted(look, nose, GlideSteering.Nose) == nose
            && Math.Abs(half.magnitude - 1f) < 1e-4f && Math.Abs(half.x - half.z) < 1e-4f
            && GlideSteer.Wanted(look, -look, GlideSteering.Halfway) == look);
        Vector3 steady = look;
        float worst = 0f;
        for (int i = 0; i < 90; i++)
        {
            Vector3 trembling = new Vector3(i % 8 < 4 ? 0.05f : -0.05f, 0f, 1f).normalized; // About 11 times a second.
            steady = GlideSteer.Steady(steady, trembling, Step);
            worst = Math.Max(worst, Math.Abs(steady.x));
        }
        Vector3 turned = look;
        for (int i = 0; i < 45; i++)
        {
            turned = GlideSteer.Steady(turned, nose, Step);
        }
        Check("steering: a trembling hand flies straight, a turned one turns", worst < 0.025f && turned.x > 0.98f
            && Math.Abs(GlideSteer.Steady(look, -look, 0.0832f).magnitude - 1f) < 1e-3f, $"{worst:0.000}, {turned.x:0.00}");
    }

    private static void SwimCode()
    {
        MethodInfo read = AccessTools.PropertyGetter(typeof(Transform), "rotation"), ours = AccessTools.Method(typeof(GlideSteer), "Forward");
        List<CodeInstruction> before = PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(UnderwaterMotor), "UpdateMove"));
        int reads = before.Count(i => i.Calls(read)), length = before.Count;
        List<CodeInstruction> after = GlideSteer.Move_Transpiler(before).ToList();
        Check("steering: the game reads the view's rotation once, and gets ours", reads == 1 && after.Count == length
            && after.Count(i => i.Calls(ours)) == 1 && !after.Any(i => i.Calls(read)), $"{reads}");
        var other = new List<CodeInstruction> { new(OpCodes.Ldnull), new(OpCodes.Ret) };
        Check("steering: a game that swims differently is left alone", GlideSteer.Move_Transpiler(other).Select(i => i.opcode).SequenceEqual(new[] { OpCodes.Ldnull, OpCodes.Ret }));
    }

    /// <summary>
    /// Two divers: a friend who speeds up like a real Seaglide, turns, and stops. You only learn their speed a little late.
    /// </summary>
    private static void Rope(float topSpeed)
    {
        Vector3 friend = Vector3.zero, friendSpeed = Vector3.zero, seen = Vector3.zero, me = new(0.3f, 0.1f, -0.7f), speed = Vector3.zero;
        Vector3 ahead = (friend - me).normalized;
        float furthest = 0f, hardest = 0f, fastest = 0f;
        void Swim(Func<float, Vector3> direction, float seconds)
        {
            furthest = 0f;
            for (float t = 0f; t < seconds; t += Step)
            {
                friendSpeed = Vector3.ClampMagnitude(friendSpeed + (direction(t) * 36.56f - friendSpeed * 2.5f) * Step, topSpeed);
                friend += friendSpeed * Step;
                seen = Vector3.Lerp(seen, friendSpeed, 1f - Mathf.Exp(-Step / 0.1f));
                ahead = GlideRope.Swing(ahead, seen, Step);
                Vector3 next = GlideRope.Pull(speed, seen, friend - me, ahead, Step);
                hardest = Math.Max(hardest, (next - speed).magnitude / Step);
                speed = next;
                me += speed * Step;
                furthest = Math.Max(furthest, (friend - me).magnitude);
                fastest = Math.Max(fastest, speed.magnitude);
            }
        }
        float Apart() => (friend - me).magnitude;
        string at = $"rope at {topSpeed} m/s: ";
        Swim(_ => Vector3.zero, 2f);
        Check(at + "holding on to a friend who waits keeps you there", speed.magnitude < 0.05f && Math.Abs(Apart() - GlideRope.Length) < 0.1f
            && me.x > 0.2f, $"{speed.magnitude:0.000} m/s, {Apart():0.00} m");
        Swim(_ => Vector3.forward, 5f);
        Check(at + "setting off is softer than their own start, and doesn't tear you away", hardest < 30f && furthest < GlideTow.TooFar / 2f,
            $"{hardest:0.0} m/s2, up to {furthest:0.00} m");
        Check(at + "then you hang close behind", (speed - friendSpeed).magnitude < 0.1f && Math.Abs(Apart() - GlideRope.Length) < 0.2f
            && (friend - me).normalized.z > 0.99f, $"{Apart():0.00} m behind");
        string turns = "";
        bool held = true;
        foreach (float degrees in new[] { 90f, 180f, 240f }) // Per second, all the way round. Faster than anyone looks round for long.
        {
            float turn = degrees * Mathf.Deg2Rad;
            Swim(t => new Vector3(Mathf.Sin(turn * t), 0f, Mathf.Cos(turn * t)), 360f / degrees);
            held &= furthest < GlideTow.TooFar;
            turns += $"{furthest:0.0} ";
            Swim(_ => Vector3.forward, 3f);
            held &= furthest < GlideTow.TooFar && (speed - friendSpeed).magnitude < 0.1f;
        }
        Swim(_ => Vector3.up, 3f); // Pointed there by hand, all at once.
        held &= furthest < GlideTow.TooFar && (speed - friendSpeed).magnitude < 0.1f;
        Check(at + "turning doesn't shake you off", held, $"up to {turns}{furthest:0.0} m");
        Swim(_ => Vector3.zero, 4f);
        Check(at + "it stops with them", speed.magnitude < 0.05f && Math.Abs(Apart() - GlideRope.Length) < 0.1f, $"{speed.magnitude:0.000} m/s, {Apart():0.00} m");
        Check(at + "there is a limit to how hard and how fast it pulls", hardest <= GlideRope.Hardest * 1.001f && fastest < 18.01f,
            $"{hardest:0.0} m/s2, {fastest:0.0} m/s");
    }

    private static void RopeOdd()
    {
        Vector3 there = GlideRope.Pull(Vector3.zero, Vector3.zero, Vector3.forward * GlideRope.Length, Vector3.forward, Step);
        Vector3 back = GlideRope.Swing(Vector3.forward, Vector3.back * 9f, 0.1733f); // Their way and yours cancel out here.
        Check("rope: nothing odd when there is no gap, or when they turn right round", there == Vector3.zero
            && Math.Abs(back.magnitude - 1f) < 1e-3f && GlideRope.Swing(Vector3.right, Vector3.forward * 0.5f, 1f) == Vector3.right);
    }

    private static void Surface() =>
        Check("rope: it doesn't lift you out of the water", GlideRope.Rise(-10f, 0f) == 1f && Math.Abs(GlideRope.Rise(-0.5f, 0f) - 1f) < 1e-3f
            && GlideRope.Rise(0.52f, 0f) == 0f && GlideRope.Rise(0.3f, 0f) is > 0f and < 1f && GlideRope.Rise(5f, 0f) == 0f);
}
