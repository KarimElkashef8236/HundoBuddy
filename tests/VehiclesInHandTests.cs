using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

internal static class VehiclesInHandTests
{
    public static void Run()
    {
        Arms();
        Exit();
        Steps();
        Level();
        Rewrites();
        Lookups();
    }

    private static bool Near(Vector3 a, Vector3 b, float by = 0.001f) => (a - b).magnitude <= by;

    /// <summary>A direction from degrees to the right and up, the way an arm turns.</summary>
    private static Vector3 Way(double right, double up)
    {
        right *= Math.PI / 180;
        up *= Math.PI / 180;
        return new Vector3((float)(Math.Sin(right) * Math.Cos(up)), (float)Math.Sin(up), (float)(Math.Cos(right) * Math.Cos(up)));
    }

    private static void Arms()
    {
        Check("prawn: an arm points where the hand does, at any distance",
            Near(PrawnReach.Within(Way(20, -30) * 3f, left: false), Way(20, -30)) && Near(PrawnReach.Within(Way(20, -30) * 25f, left: true), Way(20, -30)));
        Check("prawn: each arm turns far to its own side, and less across the suit",
            Near(PrawnReach.Within(Way(-80, 0), left: true), Way(-PrawnReach.Outward, 0)) && Near(PrawnReach.Within(Way(80, 0), left: true), Way(PrawnReach.Inward, 0))
            && Near(PrawnReach.Within(Way(80, 0), left: false), Way(PrawnReach.Outward, 0)) && Near(PrawnReach.Within(Way(-80, 0), left: false), Way(-PrawnReach.Inward, 0)));
        Check("prawn: straight up and straight down stop at the joint",
            Near(PrawnReach.Within(Vector3.up, left: true), Way(0, PrawnReach.UpDown)) && Near(PrawnReach.Within(Vector3.down * 9f, left: false), Way(0, -PrawnReach.UpDown)));

        bool within = true, whole = true;
        for (int right = -180; right <= 180; right += 5)
        {
            for (int up = -90; up <= 90; up += 5)
            {
                foreach (bool left in new[] { true, false })
                {
                    Vector3 aim = PrawnReach.Within(Way(right, up) * 7f, left);
                    whole &= Mathf.Abs(aim.magnitude - 1f) < 0.001f;
                    within &= aim.z > 0.2f; // Never back into the cockpit.
                }
            }
        }
        Check("prawn: no hand can turn an arm backwards", within && whole);
        Check("prawn: a hand exactly at the shoulder means straight ahead",
            Near(PrawnReach.Within(Vector3.zero, left: true), Vector3.forward) && Near(PrawnReach.Straightened(Vector3.zero), Vector3.forward));

        var after = new List<Vector3>();
        foreach (int hz in new[] { 45, 90, 144 })
        {
            Vector3 aim = Vector3.forward;
            for (int i = 0; i < hz / 9 * 2; i++) // About a fifth of a second.
            {
                aim = PrawnReach.Follow(aim, Way(40, 0), 1f / hz);
            }
            after.Add(aim);
        }
        Check("prawn: an arm needs about a fifth of a second to follow, at any frame rate",
            after.All(a => Near(a, Way(40, 0), 0.08f) && !Near(a, Way(40, 0), 0.01f) && Near(a, after[1], 0.01f)));
        Check("prawn: a friend's arm gets close to one message before the next but one",
            FriendPrawnArms.Share(0f) == 0f && FriendPrawnArms.Share(2f / 30f) > 0.65f && FriendPrawnArms.Share(1f) > 0.99f);
    }

    private static void Exit()
    {
        Vector3 east = Vector3.right, level = Vector3.up;
        Check("exit: a level vehicle", Near(VehicleExit.Heading(east, level), east));
        Check("exit: the nose up or down doesn't matter",
            Near(VehicleExit.Heading(new Vector3(0.7f, 0.7f, 0f), new Vector3(-0.7f, 0.7f, 0f)), east)
            && Near(VehicleExit.Heading(new Vector3(0.7f, -0.7f, 0f), new Vector3(0.7f, 0.7f, 0f)), east));
        // Came from facing east and pitched all the way: the roof points back, or ahead.
        Check("exit: standing on its tail or its nose, it still faces where it came from",
            Near(VehicleExit.Heading(Vector3.up, Vector3.left), east) && Near(VehicleExit.Heading(Vector3.down, east), east));
        Check("exit: never without a direction", Near(VehicleExit.Heading(Vector3.zero, Vector3.zero), Vector3.forward));
        Check("exit: the right side", Near(VehicleExit.ToTheRight(Vector3.forward), Vector3.right) && Near(VehicleExit.ToTheRight(east), Vector3.back));
    }

    private static void Steps()
    {
        var stick = new StickStep();
        float Push(float x, bool counts = true, bool fresh = false) => stick.Step(x, counts, fresh);

        Check("steps: getting in with the stick pushed doesn't turn you", Push(1f, fresh: true) == 0f && Push(1f) == 0f);
        Check("steps: one push is one step", Push(0f) == 0f && Push(0.8f) == 1f && Push(1f) == 0f && Push(0.45f) == 0f && Push(0.9f) == 0f);
        Check("steps: the other way", Push(-0.1f) == 0f && Push(-0.6f) == -1f && Push(-1f) == 0f);
        Check("steps: a small push does nothing", Push(0f) == 0f && Push(0.45f) == 0f && Push(-0.45f) == 0f);
        Check("steps: nothing while the game doesn't listen, and the push isn't lost", Push(0f) == 0f && Push(0.9f, counts: false) == 0f && Push(0.9f) == 1f);
    }

    private enum Turning { AsInTheGame, WithoutTheLean, WithHundoBuddy }

    /// <summary>
    /// The Seamoth you steer, moved by the game's own forces and by the sums of the physics engine: what was added since the
    /// last step, then the drag, then the turn. 8.5 is Vehicle.sidewaysTorque, and 4 is the drag of the Seamoth's Rigidbody.
    /// </summary>
    private sealed class Seamoth
    {
        private readonly Turning _turning;
        private Vector3 _right, _up, _forward, _spin, _added;

        public Seamoth(Turning turning, float down = 0f, float rolled = 0f)
        {
            _turning = turning;
            _forward = Way(0, -down);
            Vector3 up = Way(0, 90 - down);
            float roll = rolled * Mathf.Deg2Rad;
            _right = Vector3.right * Mathf.Cos(roll) + up * Mathf.Sin(roll);
            _up = up * Mathf.Cos(roll) - Vector3.right * Mathf.Sin(roll);
        }

        public float Roll => Mathf.Atan2(_right.y, _up.y) * Mathf.Rad2Deg;

        public float Down => Mathf.Asin(Mathf.Clamp(-_forward.y, -1f, 1f)) * Mathf.Rad2Deg;

        /// <summary>Degrees since the start, also past a full circle.</summary>
        public float Turned { get; private set; }

        /// <summary>Vehicle.Update(), with the stick as SubmersedVR passes it on.</summary>
        public void Frame(Vector2 stick, float seconds)
        {
            Vector2 look = stick * (stick.magnitude * 500f * 0.405f * seconds);
            const float Sideways = 8.5f, Num = 3f;
            Vector3 axis = _turning == Turning.WithHundoBuddy ? VehicleTurns.Axis(_up) : _up;
            _added += axis * look.x * Sideways * 0.0015f * Num;
            _added += _right * (0f - look.y) * Sideways * 0.0015f * Num;
            if (_turning == Turning.AsInTheGame)
            {
                _added += _forward * (0f - look.x) * Sideways * 0.0002f * Num;
            }
        }

        /// <summary>Vehicle.FixedUpdate() with its StabilizeRoll(), and the step after it.</summary>
        public void Step(float seconds)
        {
            float z = (Roll + 360f) % 360f, num = Mathf.Abs(z - 180f);
            if (num <= 178f)
            {
                _added += _forward * (Mathf.Clamp01(1f - num / 180f) * 20f) * seconds * Mathf.Sign(z - 180f);
            }
            if (_turning == Turning.WithHundoBuddy)
            {
                _added += VehicleTurns.Levelling(_forward, _right, _up, _spin, seconds);
            }
            _spin = (_spin + _added) * (1f - 4f * seconds);
            _added = Vector3.zero;

            float before = Mathf.Atan2(_forward.x, _forward.z);
            float angle = _spin.magnitude * seconds;
            if (angle > 0f)
            {
                Vector3 around = _spin.normalized;
                _forward = Rotated(_forward, around, angle).normalized;
                _right = Vector3.Cross(Rotated(_up, around, angle), _forward).normalized;
                _up = Vector3.Cross(_forward, _right);
            }
            float turned = (Mathf.Atan2(_forward.x, _forward.z) - before) * Mathf.Rad2Deg;
            Turned += turned > 180f ? turned - 360f : turned < -180f ? turned + 360f : turned;
        }

        private static Vector3 Rotated(Vector3 way, Vector3 around, float angle) => way * Mathf.Cos(angle)
            + Vector3.Cross(around, way) * Mathf.Sin(angle) + around * (Vector3.Dot(around, way) * (1f - Mathf.Cos(angle)));

        /// <summary>Steers for a while. Returns the most it rolled, in degrees.</summary>
        /// <param name="every">How many steps of the physics there are to a frame.</param>
        public float Steer(int hz, float seconds, Func<float, Vector2> stick, int every = 1)
        {
            float most = 0f;
            for (int i = 0; i < seconds * hz; i++)
            {
                Step(1f / hz);
                most = Mathf.Max(most, Mathf.Abs(Roll));
                if (i % every == every - 1)
                {
                    Frame(stick((float)i / hz), (float)every / hz);
                }
            }
            return most;
        }

        /// <summary>The seconds a quarter turn to the right takes.</summary>
        public static float QuarterTurn(Turning turning, int hz, float down, float push)
        {
            var moth = new Seamoth(turning, down);
            int steps = 0;
            while (moth.Turned < 90f && steps < 9 * hz)
            {
                moth.Step(1f / hz);
                moth.Frame(new Vector2(push, 0f), 1f / hz);
                steps++;
            }
            return (float)steps / hz;
        }
    }

    private static readonly int[] Headsets = { 72, 90, 120 };

    private static void Level()
    {
        static Vector2 Hard(float _) => Vector2.right;
        float game30 = new Seamoth(Turning.AsInTheGame, 30f).Steer(90, 1.1f, Hard), lean30 = new Seamoth(Turning.WithoutTheLean, 30f).Steer(90, 1.1f, Hard);
        float game60 = new Seamoth(Turning.AsInTheGame, 60f).Steer(90, 1.1f, Hard), lean60 = new Seamoth(Turning.WithoutTheLean, 60f).Steer(90, 1.1f, Hard);
        Check("level: leaving out the lean alone made a turn with the nose down worse", game30 > 14f && lean30 > game30 + 3f && game60 > 35f && lean60 > game60 + 3f,
            $"30 down: {game30:F1}, {lean30:F1}; 60 down: {game60:F1}, {lean60:F1}");

        foreach (int hz in Headsets)
        {
            float turns = 0f, sinks = 0f, both = 0f, slow = 0f;
            foreach (float down in new[] { 0f, 30f, 60f, 75f, -30f, -60f })
            {
                foreach (float push in new[] { 1f, -1f, 0.5f })
                {
                    var moth = new Seamoth(Turning.WithHundoBuddy, down);
                    turns = Mathf.Max(turns, moth.Steer(hz, 3f, _ => new Vector2(push, 0f)));
                    sinks = Mathf.Max(sinks, Mathf.Abs(moth.Down - down));
                }
                foreach (int every in new[] { 1, 2 })
                {
                    // Into the corners and back, and all over the place.
                    float corner = new Seamoth(Turning.WithHundoBuddy, down).Steer(hz, 4f, t => new Vector2(0.7f, t % 2f < 1f ? -0.7f : 0.7f), every);
                    float wild = new Seamoth(Turning.WithHundoBuddy, down).Steer(hz, 8f, t => new Vector2(Mathf.Sin(3f * t), Mathf.Cos(2.2f * t)), every);
                    if (every == 1) both = Mathf.Max(both, Mathf.Max(corner, wild));
                    else slow = Mathf.Max(slow, Mathf.Max(corner, wild));
                }
            }
            Check($"level: no turn tips the horizon, whichever way the nose points ({hz} Hz)", turns < 0.05f, $"{turns:F3} degrees");
            Check($"level: turning doesn't move the nose up or down ({hz} Hz)", sinks < 0.5f, $"{sinks:F2} degrees");
            Check($"level: diving and turning at once doesn't tip it either ({hz} Hz)", both < 0.2f, $"{both:F2} degrees");
            Check($"level: also with half the frames missing ({hz} Hz)", slow < 0.2f, $"{slow:F2} degrees");

            // Steering.
            float slowest = 0f, fastest = 9f, gentle = 0f;
            foreach (float down in new[] { 0f, 30f, 45f, 60f, -30f, -60f })
            {
                float hard = Seamoth.QuarterTurn(Turning.WithHundoBuddy, hz, down, 1f) / Seamoth.QuarterTurn(Turning.AsInTheGame, hz, down, 1f);
                slowest = Mathf.Max(slowest, hard);
                fastest = Mathf.Min(fastest, hard);
                gentle = Mathf.Max(gentle, Seamoth.QuarterTurn(Turning.WithHundoBuddy, hz, down, 0.5f) / Seamoth.QuarterTurn(Turning.AsInTheGame, hz, down, 0.5f));
            }
            Check($"level: a quarter turn takes about as long as in the game ({hz} Hz)", slowest < 1.03f && fastest > 0.8f && gentle < 1.15f,
                $"{fastest:F2} to {slowest:F2} of the time, pushed gently {gentle:F2}");
            Seamoth ours = new(Turning.WithHundoBuddy), theirs = new(Turning.AsInTheGame);
            ours.Steer(hz, 0.7f, _ => Vector2.down);
            theirs.Steer(hz, 0.7f, _ => Vector2.down);
            Check($"level: the nose goes down as fast as in the game ({hz} Hz)", theirs.Down > 40f && Mathf.Abs(ours.Down - theirs.Down) < 0.1f, $"{ours.Down:F1}, {theirs.Down:F1}");

            // Straight up and down.
            float over = new Seamoth(Turning.AsInTheGame).Steer(hz, 3f, _ => Vector2.down);
            Seamoth dive = new(Turning.WithHundoBuddy), climb = new(Turning.WithHundoBuddy);
            float rolled = Mathf.Max(dive.Steer(hz, 5f, _ => Vector2.down), climb.Steer(hz, 5f, _ => Vector2.up));
            Check($"level: the game rolls you over when you hold the stick, HundoBuddy doesn't ({hz} Hz)", over > 170f && rolled < 0.05f, $"{over:F0}, {rolled:F3}");
            Check($"level: you can still go almost straight up and down ({hz} Hz)", dive.Down > 79f && dive.Down < 82f && climb.Down < -79f && climb.Down > -82f,
                $"{dive.Down:F1}, {climb.Down:F1}");
        }

        // Something threw it over.
        float before = 30f, quickest = 0f;
        var thrown = new Seamoth(Turning.WithHundoBuddy, 20f, 30f);
        for (int i = 0; i < 2 * 90; i++)
        {
            thrown.Step(1f / 90f);
            quickest = Mathf.Max(quickest, Mathf.Abs(thrown.Roll - before) * 90f);
            before = thrown.Roll;
        }
        Check("level: thrown over, it rights itself, and slowly", Mathf.Abs(thrown.Roll) < 0.1f && quickest < 40f, $"{thrown.Roll:F2} degrees left, {quickest:F0} a second");
        var roof = new Seamoth(Turning.WithHundoBuddy, 10f, 170f);
        roof.Steer(90, 5f, _ => Vector2.zero);
        Check("level: from its roof as well", Mathf.Abs(roof.Roll) < 0.1f, $"{roof.Roll:F2}");
    }

    private static MethodInfo InGame(string type, string method) =>
        AccessTools.Method(Assembly.Load("Assembly-CSharp").GetType(type, true), method);

    private static bool Calls(CodeInstruction instruction, MethodInfo method) =>
        instruction.opcode == OpCodes.Call && Equals(instruction.operand, method);

    private static void Rewrites()
    {
        // Torpedoes.
        List<CodeInstruction> code = PatchProcessor.GetOriginalInstructions(InGame("Vehicle", "TorpedoShot"));
        int length = code.Count;
        List<CodeInstruction> changed = VehicleShots.TorpedoShot_Transpiler(code).ToList();
        MethodInfo aim = AccessTools.Method(typeof(VehicleShots), nameof(VehicleShots.TorpedoAim));
        int at = changed.FindIndex(i => Calls(i, aim));
        Check("torpedo: the game asks HundoBuddy where it goes, and says from which tube",
            changed.Count == length + 1 && at > 0 && changed[at - 1].opcode == OpCodes.Ldarg_2
            && !changed.Any(i => Equals(i.operand, InGame("SNCameraRoot", "GetAimingTransform"))));
        Check("torpedo: the third thing the game passes is the tube",
            InGame("Vehicle", "TorpedoShot").IsStatic && InGame("Vehicle", "TorpedoShot").GetParameters()[2].ParameterType == typeof(Transform));

        // The hook.
        code = PatchProcessor.GetOriginalInstructions(InGame("ExosuitGrapplingArm", "OnHit"));
        length = code.Count;
        changed = PrawnArms.Hook_Transpiler(code).ToList();
        Check("hook: in open water it asks your hand twice, for the place and the direction",
            changed.Count == length && changed.Count(i => Calls(i, AccessTools.Method(typeof(PrawnArms), nameof(PrawnArms.HookCamera)))) == 2
            && !changed.Any(i => Equals(i.operand, AccessTools.PropertyGetter(typeof(MainCamera), nameof(MainCamera.camera)))));

        // Turning.
        code = PatchProcessor.GetOriginalInstructions(InGame("Vehicle", "Update"));
        length = code.Count;
        MethodInfo delta = InGame("GameInput", "GetLookDelta");
        int asked = code.FindIndex(i => Calls(i, delta)), jumps = code[asked].labels.Count;
        changed = VehicleTurns.Update_Transpiler(code).ToList();
        int look = changed.FindIndex(i => Calls(i, AccessTools.Method(typeof(VehicleTurns), nameof(VehicleTurns.Look))));
        Check("turning: the stick is read through HundoBuddy, for this vehicle", changed.Count == length + 2 && look == asked + 1
            && changed[look - 1].opcode == OpCodes.Ldarg_0 && !changed.Any(i => Calls(i, delta)));
        Check("turning: what jumped to the old question lands before the new one", changed[look - 1].labels.Count == jumps && changed[look].labels.Count == 0);
        int lean = changed.FindIndex(i => Calls(i, AccessTools.Method(typeof(VehicleTurns), nameof(VehicleTurns.Leaning))));
        MethodInfo turn = AccessTools.Method(typeof(Vector3), "op_Multiply", new[] { typeof(Vector3), typeof(float) });
        Check("turning: only the lean goes through HundoBuddy", lean > 0 && changed[lean - 1].operand is 0.0002f && Calls(changed[lean + 1], turn));
        MethodInfo roof = AccessTools.PropertyGetter(typeof(Transform), nameof(Transform.up));
        int axis = changed.FindIndex(i => Calls(i, AccessTools.Method(typeof(VehicleTurns), nameof(VehicleTurns.TurnsAround))));
        Check("turning: the Seamoth turns around what HundoBuddy says, the Prawn Suit around its own up", axis > 0
            && changed.Skip(axis).First(i => i.opcode == OpCodes.Ldc_R4).operand is 0.0015f && changed.Count(i => Equals(i.operand, roof)) == 1
            && changed.FindIndex(i => Equals(i.operand, roof)) > lean);
        bool Has(MethodInfo method, params float[] numbers) =>
            numbers.All(n => PatchProcessor.GetOriginalInstructions(method).Any(i => i.operand is float number && number == n));
        Check("turning: the forces tried here are still the game's", Has(InGame("Vehicle", "Update"), 3f, 0.0015f, 0.0002f)
            && Has(InGame("Vehicle", "StabilizeRoll"), 178f, 180f, 20f));
        Check("turning: the lean is the turn around the way ahead", changed.Take(lean).Reverse().Where(i => i.operand is MethodInfo m && m.DeclaringType == typeof(Transform))
            .Select(i => ((MethodInfo)i.operand).Name).First() == "get_forward");

        var other = new List<CodeInstruction> { new(OpCodes.Ldc_I4_0), new(OpCodes.Ret) };
        Check("vehicles: a game that works differently is left alone", VehicleShots.TorpedoShot_Transpiler(other.ToList()).SequenceEqual(other)
            && PrawnArms.Hook_Transpiler(other.ToList()).SequenceEqual(other) && VehicleTurns.Update_Transpiler(other.ToList()).SequenceEqual(other));
    }

    private static void Lookups()
    {
        // In the game the plugin notes every assembly as it loads. Nothing is hooked here, so this does it.
        Assembly submersed = Assembly.LoadFrom(Path.Combine(GameDir, @"BepInEx\plugins\SubmersedVR.dll"));
        typeof(Hooks).GetMethod("Remember", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { submersed });
        Check("SubmersedVR: both pointers were found", HandAim.Resolve());
        Check("SubmersedVR: whether you turn in steps was found", VehicleTurns.Resolve());
        Check("SubmersedVR: its vibration for the game was found", VehicleShots.Resolve());
    }
}
