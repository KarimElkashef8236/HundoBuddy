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

/// <summary>Driving your own Seaglide in VR: what the trigger does, where it goes, and that it stays in the water.</summary>
internal static class GlideDriveTests
{
    private const float Step = 1f / 90f; // SteamVR sets the physics to the headset's pace.

    public static void Run()
    {
        Pulls();
        Order();
        Pointing();
        Shaking();
        SwimCode();
        AtTheSurface();
        Check("throttle: a whole fist on its way to the belt isn't driving, a real pull is",
            GlideThrottle.IsFist(0.2f, 0.03f) && GlideThrottle.IsFist(0.2f, -0.05f) && !GlideThrottle.IsFist(0.2f, 0.6f) && !GlideThrottle.IsFist(0.2f, -0.6f)
                && !GlideThrottle.IsFist(0.6f, 0.03f) && !GlideThrottle.IsFist(0.2f, 100f));
    }

    /// <summary>What comes out of a trigger that goes down and up, one letter for each frame. U is up, D is down.</summary>
    private static string Drives(GlideTrigger trigger, string pulls, string mayStart = null, string mayGoOn = null) =>
        string.Concat(pulls.Select((pull, i) => trigger.Step(pull == 'D', mayStart == null || mayStart[i] == '1', mayGoOn == null || mayGoOn[i] == '1') ? '1' : '0'));

    private static void Pulls()
    {
        Check("drive: it goes as long as the trigger is down", Drives(new GlideTrigger(), "UDDDUUDU") == "01110010");
        Check("drive: a trigger that is still down from the tool wheel has to be let go first", Drives(new GlideTrigger(), "DDDDUDDU") == "00000110");
        var again = new GlideTrigger();
        string first = Drives(again, "UDD");
        again.Forget(); // Another tool for a moment, with the trigger held all the time.
        Check("drive: the same when you drew something else in between", first == "011" && Drives(again, "DDDUD") == "00001");
        Check("drive: a pull on a screen presses that, and doesn't drive when the laser slips off it",
            Drives(new GlideTrigger(), "UDDDDUD", mayStart: "1000111") == "0000001");
        Check("drive: the laser may cross a screen while you drive", Drives(new GlideTrigger(), "UDDDD", mayStart: "11000") == "01111");
        Check("drive: opening the PDA stops it, and closing it doesn't start it again",
            Drives(new GlideTrigger(), "UDDDDDUD", mayGoOn: "11100111") == "01100001");
    }

    /// <summary>What can only be seen in the running game is at least asked, and in the right order.</summary>
    private static void Order()
    {
        List<MethodInfo> move = Calls(typeof(GlideThrottle), "UpdateMove_Postfix");
        Check("drive: the trigger is asked for in the way that leaves a closing fist out",
            move.Any(m => m.Name == "GetButtonHeld") && move.All(m => m.DeclaringType != typeof(HelmInput)));
        Check("drive: the motor goes by the same numbers as with the stick",
            Calls(typeof(Seaglide), "UpdateActiveState").Any(m => m.Name == "GetMoveDirection")
            && Calls(typeof(PlayerMotor), "Update").Any(m => m.Name == "GetMoveDirection"));
    }

    private static List<MethodInfo> Calls(Type type, string method) =>
        PatchProcessor.GetOriginalInstructions(AccessTools.Method(type, method)).Select(i => i.operand).OfType<MethodInfo>().ToList();

    /// <summary>A direction by degrees to the right and up.</summary>
    private static Vector3 Way(float right, float up)
    {
        float yaw = right * Mathf.Deg2Rad, pitch = up * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
    }

    private static float Apart(Vector3 a, Vector3 b) => Mathf.Acos(Mathf.Clamp(Vector3.Dot(a.normalized, b.normalized), -1f, 1f)) * Mathf.Rad2Deg;

    private static void Pointing()
    {
        float most = 0f, before = -1f, jump = 0f;
        bool grows = true, unit = true, between = true;
        for (float off = 0f; off <= 180f; off += 0.5f)
        {
            Vector3 look = Way(20f, -30f), hand = Way(20f, -30f + off), way = GlideSteer.Calm(look, hand);
            float turned = Apart(look, way);
            most = Math.Max(most, Apart(way, hand));
            grows &= turned >= before - 0.05f;
            jump = off > 0f ? Math.Max(jump, turned - before) : jump;
            unit &= Math.Abs(way.magnitude - 1f) < 1e-3f;
            between &= Math.Abs(turned + Apart(way, hand) - off) < 0.1f;
            before = turned;
        }
        Check("steering: it goes where the hand points, within three degrees", most < 3f && unit && between, $"{most:0.0} degrees");
        Check("steering: turning the hand further always turns it further, without a leap", grows && jump < 0.9f, $"{jump:0.00} for half a degree");
        Check("steering: a wrist that is a little off counts half", Apart(GlideSteer.Calm(Vector3.forward, Way(3f, 0f)), Vector3.forward) is > 1.4f and < 1.8f);
        Check("steering: to the side it goes exactly there", GlideSteer.Calm(Vector3.forward, Way(40f, 10f)) == Way(40f, 10f)
            && GlideSteer.Calm(Vector3.forward, Vector3.back) == Vector3.back);
    }

    /// <summary>A hand that trembles by some degrees, eight times a second, at the pace of a headset.</summary>
    private static float Wobble(float degrees, float smooth, float pace)
    {
        Vector3 way = Vector3.forward;
        float worst = 0f;
        for (float t = 0f; t < 3f; t += pace)
        {
            way = GlideSteer.Steady(way, Way(degrees * Mathf.Sin(t * 8f * 2f * Mathf.PI), 0f), pace, smooth);
            worst = Math.Max(worst, Apart(way, Vector3.forward));
        }
        return worst;
    }

    private static float TurnTime(float smooth, float pace)
    {
        Vector3 way = Vector3.forward, hand = Way(90f, 0f);
        float t = 0f;
        for (; t < 5f && Apart(way, hand) > 9f; t += pace)
        {
            way = GlideSteer.Steady(way, hand, pace, smooth);
        }
        return t;
    }

    private static void Shaking()
    {
        float one = Wobble(4f, 0.12f, Step), both = Wobble(4f, 0.3f, Step), slow = Wobble(4f, 0.12f, 1f / 30f);
        Check("steering: a shaking hand doesn't shake the way, and with both hands even less", one < 1.1f && both < 0.5f && slow < 1.2f,
            $"{one:0.00}, {both:0.00}, at 30 frames {slow:0.00} degrees of 4");
        Check("steering: and still it turns in a moment, at every pace", TurnTime(0.12f, Step) < 0.5f && TurnTime(0.3f, Step) < 1.1f && TurnTime(0.12f, 1f / 30f) < 0.5f,
            $"{TurnTime(0.12f, Step):0.00} s, {TurnTime(0.3f, Step):0.00} s");
        Check("steering: a hand that is suddenly the other way round has a direction too",
            Math.Abs(GlideSteer.Steady(Vector3.forward, Vector3.back, 0.0832f, 0.12f).magnitude - 1f) < 1e-3f);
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
    /// A diver who holds the trigger and points one way, by the game's own sums: UnderwaterMotor.UpdateMove() with the push,
    /// the limits and the drag of the Seaglide, and those for swimming while the head is out of the water.
    /// </summary>
    private static (float Under, float Highest, float Low, float High, float Speed) Swim(float up, float height, float pace, float seconds = 10f)
    {
        var surface = new GlideSurface();
        Vector3 way = Way(0f, up), speed = Vector3.zero;
        float under = float.MaxValue, highest = float.MinValue, low = float.MaxValue, high = float.MinValue;
        for (float t = 0f; t < seconds; t += pace)
        {
            bool runs = height < 0f;
            float push = runs ? 36.56f : 20f, limit = Math.Max(runs ? 25f : 6.64f, speed.magnitude);
            Vector3 goes = surface.Limit(way, -height, speed.y);
            speed = Vector3.ClampMagnitude(speed + goes * (push * pace), limit);
            if (height >= -0.5f && goes.y >= -0.3f)
            {
                speed.y *= Mathf.Pow(Mathf.Clamp01((0.52f - height) / 1.02f), 0.3f);
            }
            if (height > 0.8f)
            {
                speed.y -= 9.8f * pace;
            }
            speed *= 1f - 2.5f * pace;
            height += speed.y * pace;
            under = height < 0f ? Math.Min(under, t) : under;
            highest = Math.Max(highest, height);
            if (t > seconds - 3f)
            {
                low = Math.Min(low, height);
                high = Math.Max(high, height);
            }
        }
        return (under, highest, low, high, speed.magnitude);
    }

    private static void AtTheSurface()
    {
        foreach (float pace in new[] { 1f / 120f, 1f / 72f, 1f / 45f })
        {
            string at = $"surface at {1f / pace:0}: ";
            var level = Swim(0f, 0.35f, pace);
            var bent = Swim(18f, 0.35f, pace); // As far as a wrist is off that means level.
            Check(at + "the trigger takes you under, also when you point level", level.Under < 1f && bent.Under < 1f, $"after {level.Under:0.00} and {bent.Under:0.00} s");
            Check(at + "there you stay just below, at full speed, without bobbing",
                level.High < -0.2f && level.Low > -0.7f && level.High - level.Low < 0.02f && bent.High < -0.2f && level.Speed is > 13f and < 15f,
                $"{level.Low:0.00} to {level.High:0.00} m, {level.Speed:0.0} m/s");
            var down = Swim(-30f, 0.35f, pace);
            Check(at + "pointing down, you dive", down.Under < 0.6f && down.High < -20f, $"after {down.Under:0.00} s, to {down.High:0} m");
            float highest = float.MinValue;
            foreach (float up in new[] { 5f, 20f, 25f, 45f, 70f, 90f })
            {
                highest = Math.Max(highest, Swim(up, -15f, pace).Highest);
            }
            Check(at + "from below you never fly out of the water", highest < 0.8f, $"{highest:0.00} m");
            var air = Swim(45f, -5f, pace);
            Check(at + "pointing up, your head comes out to breathe", air.Low > 0f && air.High < 0.8f, $"{air.Low:0.00} m");
        }
        var deep = new GlideSurface();
        Check("surface: far below it changes nothing", deep.Limit(Way(30f, 15f), 5f, 3f) == Way(30f, 15f) && deep.Limit(Way(30f, -80f), 0.1f, 0f) == Way(30f, -80f));
        var edge = new GlideSurface();
        bool steep = edge.Limit(Way(0f, 24f), 0f, 0f).y > 0f, still = edge.Limit(Way(0f, 17f), 0f, 0f).y > 0f, level2 = edge.Limit(Way(0f, 12f), 0f, 0f).y < 0f;
        bool notYet = edge.Limit(Way(0f, 17f), 0f, 0f).y < 0f;
        Check("surface: a hand near the edge between up and level doesn't flutter", steep && still && level2 && notYet);
    }
}
