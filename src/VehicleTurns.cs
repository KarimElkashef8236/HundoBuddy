using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Turning the Seamoth and the Prawn Suit without getting sick in VR.
///
/// SubmersedVR's snap turning is off in every vehicle. So whoever chose it because smooth turning makes them sick still
/// had the world slide by in the Prawn Suit. The suit now turns by the same step as you do on foot: one push of the
/// stick, one step. The view stays fixed to the suit, which is what really turns, for friends as well.
///
/// The Seamoth leans into every turn, and your horizon with it. That lean is left out. But it also turns around the line
/// through its own roof, so with the nose down every turn rolls it to one side, and the lean was working against that. Now
/// it turns around the line straight up, about as fast as before, and each step of the physics takes out whatever roll is
/// left, for example from turning and diving at once. Only its spin is changed, never its place, so nothing jumps.
///
/// The nose stops just before straight up or down. Past that point the game rolls you over by half a turn.
/// </summary>
internal static class VehicleTurns
{
    private const float Lean = 0.0002f;  // The game's own number. Nothing else in that method uses it.
    private const float Turn = 0.0015f;  // The one for turning, and after that for the nose going up and down.
    private const float Widest = 0.7f;   // About 45 degrees up or down. Steeper than that, it would have to spin ever faster.
    private const float Upright = 0.01f; // Below this it lies on its side or its roof. The game rights it first.
    private const float Steepest = 80f * Mathf.Deg2Rad;
    private const float Ease = 6f;       // A second. How fast it comes to rest at the steepest point and when level.
    private const float Gentle = 0.5f;   // Radians a second, for getting level again after something threw it over.

    private static readonly HookGuard Guard = new("turning vehicles in VR");
    private static readonly StickStep Stick = new();

    private static bool _resolved;
    private static AccessTools.FieldRef<bool> _snaps;
    private static AccessTools.FieldRef<float> _angle;
    private static int _asked = -100;

    /// <summary>The frame of the suit's last step. Your hands are still where they were until its end.</summary>
    public static int StepFrame { get; private set; } = -100;

    private static bool StaysLevel => Guard.On && VehiclesInHand.NoLean.Value;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "Vehicle", "Update", typeof(VehicleTurns), transpiler: nameof(Update_Transpiler));
        Hooks.Add(Hooks.Game, "Vehicle", "FixedUpdate", typeof(VehicleTurns), postfix: nameof(FixedUpdate_Postfix));
    }

    /// <summary>Whether SubmersedVR says if you turn in steps, and how far. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            Type settings = Hooks.FindType(Hooks.Submersed, "SubmersedVR.Settings");
            FieldInfo snaps = settings?.GetField("IsSnapTurningEnabled", Any), angle = settings?.GetField("SnapTurningAngle", Any);
            if (snaps?.FieldType == typeof(bool) && angle?.FieldType == typeof(float))
            {
                _snaps = AccessTools.StaticFieldRefAccess<bool>(snaps);
                _angle = AccessTools.StaticFieldRefAccess<float>(angle);
            }
            else
            {
                Plugin.Log.LogWarning("This SubmersedVR version doesn't say whether you turn in steps, so the Prawn Suit turns smoothly.");
            }
        }
        return _angle != null;
    }

    /// <summary>
    /// Changes three things in Vehicle.Update(): what it reads from the stick, what a Seamoth turns around, and how much
    /// it leans.
    /// </summary>
    public static IEnumerable<CodeInstruction> Update_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        MethodInfo look = AccessTools.Method(typeof(GameInput), nameof(GameInput.GetLookDelta));
        List<CodeInstruction> asks = code.FindAll(i => i.opcode == OpCodes.Call && Equals(i.operand, look));
        List<CodeInstruction> leans = code.FindAll(i => i.opcode == OpCodes.Ldc_R4 && i.operand is float number && number == Lean);
        MethodInfo roof = AccessTools.PropertyGetter(typeof(Transform), nameof(Transform.up));
        int turn = code.FindIndex(i => i.opcode == OpCodes.Ldc_R4 && i.operand is float number && number == Turn);
        int axis = turn < 0 ? -1 : code.FindLastIndex(turn, i => Equals(i.operand, roof));
        if (asks.Count != 1 || leans.Count != 1 || axis < 0)
        {
            Plugin.LogOnce("vehicle-turns", "This game version steers vehicles in another way, so the Prawn Suit turns smoothly and the Seamoth leans into turns.");
            return code;
        }
        code[axis].opcode = OpCodes.Call;
        code[axis].operand = AccessTools.Method(typeof(VehicleTurns), nameof(TurnsAround));
        CodeInstruction ask = asks[0];
        var vehicle = new CodeInstruction(OpCodes.Ldarg_0) { labels = ask.labels }; // Something may jump here.
        ask.labels = new List<Label>();
        ask.operand = AccessTools.Method(typeof(VehicleTurns), nameof(Look));
        code.Insert(code.IndexOf(ask), vehicle);
        code.Insert(code.IndexOf(leans[0]) + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(VehicleTurns), nameof(Leaning))));
        return code;
    }

    /// <summary>Between the game's number for the lean and what it does with it.</summary>
    internal static float Leaning(float normal) => StaysLevel ? 0f : normal;

    /// <summary>In the place of the Seamoth's own up.</summary>
    internal static Vector3 TurnsAround(Transform vehicle) => StaysLevel ? Axis(vehicle.up) : vehicle.up;

    /// <summary>
    /// Straight up, and longer the more the nose points up or down. Turning around that moves the nose to the side as fast
    /// as turning around its own up, up to about 45 degrees, and doesn't tip the horizon.
    /// </summary>
    internal static Vector3 Axis(Vector3 up) => up.y > Upright ? Vector3.up / Mathf.Max(up.y, Widest) : up;

    // Runs at every step of the physics, also while a menu is open and the game itself doesn't steer.
    public static void FixedUpdate_Postfix(Vehicle __instance)
    {
        if (__instance.controlSheme != Vehicle.ControlSheme.Submersible || !StaysLevel)
        {
            return;
        }
        try
        {
            Rigidbody body = __instance.useRigidbody;
            if (body.isKinematic || !__instance.GetPilotingMode())
            {
                return;
            }
            Transform vehicle = __instance.transform;
            Vector3 change = Levelling(vehicle.forward, vehicle.right, vehicle.up, body.angularVelocity, Time.fixedDeltaTime);
            body.AddTorque(change, ForceMode.VelocityChange);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>
    /// What to add to a vehicle's spin so that it only turns around the line straight up and moves its nose up and down.
    /// Everything is in the world's axes, and the spin is in radians a second.
    /// </summary>
    /// <param name="seconds">How long the coming step of the physics is.</param>
    internal static Vector3 Levelling(Vector3 forward, Vector3 right, Vector3 up, Vector3 spin, float seconds)
    {
        if (up.y <= Upright)
        {
            return Vector3.zero;
        }
        var ahead = new Vector3(forward.x, 0f, forward.z);
        float flat = ahead.magnitude; // 1 with a level nose, 0 straight up or down.
        ahead /= flat;
        var side = new Vector3(ahead.z, 0f, -ahead.x);

        float down = Mathf.Atan2(-forward.y, flat), pitch = Vector3.Dot(spin, side);
        float roll = Mathf.Clamp(-Mathf.Atan2(right.y, up.y) * Ease, -Gentle, Gentle) * flat;
        roll -= pitch * spin.y * seconds / 2f; // Turning and diving in one straight step ends a little rolled.
        float slowed = Mathf.Clamp(pitch, (-Steepest - down) * Ease, (Steepest - down) * Ease);
        return ahead * (roll - Vector3.Dot(spin, ahead)) + side * (slowed - pitch);
    }

    /// <summary>In the place of GameInput.GetLookDelta(), which is only asked while you steer this vehicle.</summary>
    internal static Vector2 Look(Vehicle vehicle)
    {
        Vector2 look = GameInput.GetLookDelta();
        if (!Guard.On)
        {
            return look;
        }
        try
        {
            if (CockpitSeat.Adjusting)
            {
                return Vector2.zero; // The stick moves your seat.
            }
            look += SeamothSticks.Look(vehicle);
            if (vehicle.controlSheme != Vehicle.ControlSheme.Mech || !VehiclesInHand.PrawnSteps.Value || !Resolve() || !_snaps())
            {
                return look;
            }
            float stick = HelmInput.RightStick().x;
            if (stick == 0f && look.x != 0f)
            {
                return look; // Pushed, but SteamVR can't say so. Better smooth than not at all.
            }
            // After a pause, such as getting in with the stick pushed, it has to come back to the middle first.
            float side = Stick.Step(stick, look.x != 0f, Time.frameCount - _asked > 1);
            _asked = Time.frameCount;
            if (side != 0f)
            {
                vehicle.transform.rotation = Quaternion.AngleAxis(side * _angle(), vehicle.transform.up) * vehicle.transform.rotation;
                StepFrame = Time.frameCount;
            }
            look.x = 0f;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
        return look;
    }
}

/// <summary>A stick that does something once per push.</summary>
internal sealed class StickStep
{
    internal const float Pushed = 0.5f, Back = 0.35f;

    private bool _ready;

    /// <param name="stick">-1 to 1.</param>
    /// <param name="counts">Whether the game listens to the stick right now.</param>
    /// <param name="fresh">Whether this is the first time after a while.</param>
    /// <returns>-1 for a push to the left, 1 for one to the right, or 0.</returns>
    public float Step(float stick, bool counts, bool fresh)
    {
        float push = Mathf.Abs(stick);
        if (fresh)
        {
            _ready = false;
        }
        if (push < Back)
        {
            _ready = true;
        }
        if (!_ready || !counts || push < Pushed)
        {
            return 0f;
        }
        _ready = false;
        return Mathf.Sign(stick);
    }
}
