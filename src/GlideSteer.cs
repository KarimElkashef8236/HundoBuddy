using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What "ahead" means while you hold a Seaglide. The names are what a player types in the settings file.</summary>
internal enum GlideSteering
{
    Hand,
    Head,
}

/// <summary>
/// The Seaglide goes where your right hand points it, with one hand on it and with two.
///
/// The game turns the way you want to go by the view's rotation, once per physics step. That one rotation is exchanged
/// here. The view itself is never touched, and without a Seaglide nothing changes at all.
///
/// A hand is never still, so the way is smoothed. That happens in the room you play in: turning with the stick turns the
/// way at once. Near where you look, only a part of what the wrist does counts, because nobody holds a hand quite straight.
/// </summary>
internal static class GlideSteer
{
    // Not constants, so they can be tried out while the game runs.
    private static float _smooth = 0.12f, _smoothWithBoth = 0.3f; // Seconds.
    private static float _keeps = 1.5f; // Seconds that it goes on where the hand last pointed when nobody sees the hand.

    private static readonly HookGuard Guard = new("steering the Seaglide with your hand");
    private static readonly GlideSurface Surface = new();
    private static ConfigEntry<GlideSteering> _with;
    private static Vector3 _way;     // In the room.
    private static bool _known;
    private static float _seenAt = float.NegativeInfinity;

    public static void Bind(ConfigFile config) => _with = config.Bind("Seaglide", "SteerWith", GlideSteering.Hand,
        "VR: where the Seaglide takes you. Hand: where you point it, so you can look around. Head: where you look.");

    public static bool ByHand => _with.Value == GlideSteering.Hand;

    /// <summary>Queues the hook. Only with SubmersedVR: without it the Seaglide always points where you look.</summary>
    public static void Register() =>
        Hooks.Add(Hooks.Game, "UnderwaterMotor", "UpdateMove", typeof(GlideSteer), transpiler: nameof(Move_Transpiler));

    /// <summary>Called every frame with the Seaglide in your own hand, if any.</summary>
    public static void Tick(Seaglide glide, float now)
    {
        Transform room = HelmWheelHands.Room;
        Camera eyes = MainCamera.camera;
        if (!Guard.On || !glide || !room || !eyes)
        {
            _known = false;
            return;
        }
        try
        {
            Quaternion toRoom = Quaternion.Inverse(room.rotation);
            Vector3 look = toRoom * eyes.transform.forward, way = look;
            if (ByHand)
            {
                if (HelmWheelHands.IsTracked(1, now) && GlideHold.Try(glide, out GlidePose pose))
                {
                    way = Calm(look, toRoom * pose.Way(glide.transform.forward));
                    _seenAt = now;
                }
                else if (_known && now - _seenAt < _keeps)
                {
                    way = _way;
                }
            }
            _way = _known ? Steady(_way, way, Time.deltaTime, GlideTwoHands.Holds ? _smoothWithBoth : _smooth) : way;
            _known = true;
        }
        catch (Exception e)
        {
            _known = false;
            Guard.Failed(e);
        }
    }

    /// <summary>Which way it takes you, in the world. Zero while you hold none.</summary>
    public static Vector3 Way => _known && HelmWheelHands.Room ? HelmWheelHands.Room.rotation * _way : Vector3.zero;

    // Transpiler on UnderwaterMotor.UpdateMove(). It reads one rotation, that of the view, and gets Forward instead.
    public static IEnumerable<CodeInstruction> Move_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        MethodInfo read = AccessTools.PropertyGetter(typeof(Transform), nameof(Transform.rotation));
        List<CodeInstruction> found = code.FindAll(instruction => instruction.Calls(read));
        if (found.Count != 1)
        {
            Plugin.Log.LogWarning("This version of the game swims in another way, so the Seaglide always goes where you look.");
            return code;
        }
        found[0].opcode = OpCodes.Call;
        found[0].operand = AccessTools.Method(typeof(GlideSteer), nameof(Forward));
        return code;
    }

    /// <summary>The rotation your stick, and the trigger, are meant in.</summary>
    public static Quaternion Forward(Transform view)
    {
        Quaternion rotation = view.rotation;
        if (!_known || !Guard.On)
        {
            return rotation;
        }
        try
        {
            Player player = Player.main;
            bool drives = GlideThrottle.Drives;
            // At the surface the game doesn't count this as the Seaglide. There, only the trigger goes by it.
            if (!player || !(drives || player.motorMode == Player.MotorMode.Seaglide))
            {
                return rotation;
            }
            Vector3 look = rotation * Vector3.forward, way = ByHand ? Way : look;
            if (drives)
            {
                way = Surface.Limit(way, player.GetWaterLevel() - player.transform.position.y, player.rigidBody.velocity.y);
            }
            return Quaternion.FromToRotation(look, way) * rotation;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return rotation;
        }
    }

    // ---------- The sums ----------

    private const float FullFrom = 20f; // Degrees between the hand and the view from which on every bit of the wrist counts.
    private const float LeastOf = 0.5f; // This much of it counts when the hand points exactly where you look.

    /// <summary>Where a hand means to go. Two and a half degrees at most from where it points.</summary>
    internal static Vector3 Calm(Vector3 look, Vector3 hand)
    {
        float along = Mathf.Clamp(Vector3.Dot(look, hand), -1f, 1f), off = Mathf.Acos(along) * Mathf.Rad2Deg;
        Vector3 aside = hand - look * along;
        if (off >= FullFrom || aside.sqrMagnitude < 1e-8f)
        {
            return hand;
        }
        float counts = off * Mathf.Lerp(LeastOf, 1f, Mathf.SmoothStep(0f, 1f, off / FullFrom)) * Mathf.Deg2Rad;
        return look * Mathf.Cos(counts) + aside.normalized * Mathf.Sin(counts);
    }

    internal static Vector3 Steady(Vector3 was, Vector3 wanted, float time, float smooth)
    {
        Vector3 between = Vector3.Lerp(was, wanted, 1f - Mathf.Exp(-time / smooth));
        return between.sqrMagnitude > 0.01f ? between.normalized : wanted; // They pointed away from each other.
    }

    public static void Reset()
    {
        _known = false;
        _seenAt = float.NegativeInfinity;
    }
}

/// <summary>
/// Keeps the Seaglide in the water while the trigger drives it.
///
/// The game stops its motor as soon as your head is out, and that is where you float when you begin. So pulling the trigger
/// there did nothing. Now you go under, and a level way ends just below the surface instead of in the air. To come up for
/// air you point clearly up. The game itself slows you down there, so you never fly out of the water.
/// </summary>
internal sealed class GlideSurface
{
    private const float Up = 0.37f, NoLongerUp = 0.24f; // How steep that is: 22 and 14 degrees.
    private const float Below = 0.4f;   // Metres under the surface at which a level way stays.
    private const float Eases = 0.85f;  // Metres over which it bends away.
    private const float Ahead = 0.35f;  // Seconds. It goes by where you will be, or it would bob up and down.
    private const float Steepest = 0.6f; // Going under: 37 degrees.

    private bool _up;

    /// <summary>Which way it really goes.</summary>
    /// <param name="depth">Metres that your head is under the surface. Less than 0 when it is out.</param>
    /// <param name="rises">Metres per second that you go up.</param>
    public Vector3 Limit(Vector3 way, float depth, float rises)
    {
        _up = way.y > (_up ? NoLongerUp : Up);
        float most = Mathf.Clamp((depth - rises * Ahead - Below) / Eases, -Steepest, 1f);
        if (_up || way.y <= most)
        {
            return way;
        }
        var flat = new Vector3(way.x, 0f, way.z);
        return flat.normalized * Mathf.Sqrt(1f - most * most) + Vector3.up * most;
    }
}
