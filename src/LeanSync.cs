using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Lets friends see you lean and step around your room.
///
/// In VR your view moves with your head, but your character stays where it is until you use the stick, and Nitrox
/// sends the character's place. So when you leaned over to look at something, your avatar stood still, and its hands,
/// which are measured from your eyes, were off by as much as you leaned.
///
/// This moves the place that is sent, so the avatar's eyes end up where your eyes really are. Your character itself
/// doesn't move. The server also saves that place as where you come back to, so it must stay somewhere you could
/// stand: never further than MaxLean from your character, and it stops at anything your character would bump into.
///
/// Inside a Cyclops Nitrox sends something else: where your stand-in walks in a level copy of the ship, far above.
/// There the lean is added while that place is read for the message. The stand-in itself is never moved, so nothing
/// can leave it, and you, in the wrong place.
/// </summary>
internal static class LeanSync
{
    /// <summary>The furthest the sent place moves away from your character, in metres.</summary>
    internal const float MaxLean = 0.4f;
    // Eyes further away than this don't belong to someone leaning: the view isn't on your character right now.
    internal const float NotALean = 2f;
    internal const float TooSmall = 0.01f;
    private const float Gap = 0.02f;           // Left between you and whatever is in the way.
    private const float StepHeight = 0.3f;     // Floors, slopes and steps up to here aren't in the way.
    private const float BodyShare = 0.9f;      // A little slimmer than the character, which may be touching a wall already.
    private const int MaxFailures = 5;

    private static readonly RaycastHit[] Hits = new RaycastHit[16];
    private static bool _resolved;
    private static FieldInfo _rigInstance, _rigParent;
    private static int _inTheWay;
    private static int _failures;

    /// <summary>Queues the hooks. Only with SubmersedVR: on a monitor your view never leaves your character.</summary>
    public static void Register()
    {
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.LocalPlayer", "BroadcastLocation", typeof(LeanSync), prefix: nameof(BroadcastLocation_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.MonoBehaviours.PlayerMovementBroadcaster", "BroadcastPlayerInCyclopsMovement", typeof(LeanSync),
            transpiler: nameof(Aboard_Transpiler));
    }

    // Prefix on NitroxClient.GameLogic.LocalPlayer.BroadcastLocation(location, velocity, bodyRotation, aimingRotation).
    // Nitrox calls it every frame, but not while piloting or inside a Cyclops. The location is in the world's axes.
    public static void BroadcastLocation_Prefix(ref Vector3 __0)
    {
        if (_failures > MaxFailures || !Plugin.ShareLeaning.Value)
        {
            return;
        }
        try
        {
            __0 += Lean();
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // Transpiler on Nitrox's PlayerMovementBroadcaster.BroadcastPlayerInCyclopsMovement, every frame while you walk
    // aboard. It reads the stand-in's localPosition once, for the message, and gets PlaceAboard instead.
    public static IEnumerable<CodeInstruction> Aboard_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        MethodInfo read = AccessTools.PropertyGetter(typeof(Transform), nameof(Transform.localPosition));
        List<CodeInstruction> found = code.FindAll(instruction => instruction.Calls(read));
        if (found.Count != 1)
        {
            Plugin.Log.LogWarning("This Nitrox version sends your place in a Cyclops in another way, so friends won't see you lean there.");
            return code;
        }
        found[0].opcode = OpCodes.Call;
        found[0].operand = AccessTools.Method(typeof(LeanSync), nameof(PlaceAboard));
        return code;
    }

    /// <summary>The place to send for your stand-in, in the ship's axes: where it stands, and how far you lean.</summary>
    public static Vector3 PlaceAboard(Transform standIn)
    {
        if (HundoBuddy.Tennis.TennisStand.TryPlaceAboard(out Vector3 ours))
        {
            return ours;
        }
        Vector3 place = standIn.localPosition;
        if (_failures > MaxFailures || !Plugin.ShareLeaning.Value)
        {
            return place;
        }
        try
        {
            return place + LeanAboard(standIn);
        }
        catch (Exception e)
        {
            Failed(e);
            return place;
        }
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("lean", $"Couldn't work out how far you lean; friends see your character's own place instead if this keeps happening. {e}");
    }

    /// <summary>Whether this SubmersedVR has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            Type rig = Hooks.FindType(Hooks.Submersed, "SubmersedVR.VRCameraRig");
            _rigInstance = rig?.GetField("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            _rigParent = rig?.GetField("rigParentTarget", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (_rigInstance == null || _rigParent?.FieldType != typeof(Transform))
            {
                _rigInstance = null;
                Plugin.Log.LogWarning("This SubmersedVR version doesn't say where its view is attached, so friends won't see you lean.");
            }
        }
        return _rigInstance != null;
    }

    private static Vector3 Lean()
    {
        if (!CanLean(out Player player, out Vector3 eyes))
        {
            return Vector3.zero;
        }
        PlayerMotor motor = player.playerController ? player.playerController.activeController : null;
        Vector3 from = player.transform.position;
        Vector3 lean = Over(eyes - from, MainCameraControl.main.viewModel.eulerAngles.y);
        if (!motor || lean == Vector3.zero)
        {
            return Vector3.zero;
        }
        if (_inTheWay == 0)
        {
            _inTheWay = LayerID.GetAllCollisionsMask(LayerID.Player);
        }
        return lean * Clear(from, lean, motor.GetColliderPosition().y, motor.GetControllerHeight(), motor.GetControllerRadius(),
            _inTheWay, player.transform);
    }

    /// <summary>
    /// The same in the ship's axes, which your character has aboard. What is in the way is asked around the stand-in,
    /// because only the level copy of the ship has what you really bump into.
    /// </summary>
    private static Vector3 LeanAboard(Transform standIn)
    {
        if (!CanLean(out Player player, out Vector3 eyes) || !standIn.parent || !standIn.TryGetComponent(out CharacterController shape))
        {
            return Vector3.zero;
        }
        Transform body = player.transform;
        Vector3 ahead = body.InverseTransformDirection(MainCameraControl.main.viewModel.forward);
        Vector3 lean = Over(body.InverseTransformDirection(eyes - body.position), ShipLadders.Yaw(ahead));
        if (lean == Vector3.zero)
        {
            return Vector3.zero;
        }
        return lean * Clear(standIn.position, standIn.parent.TransformDirection(lean), shape.center.y, shape.height, shape.radius,
            ~(1 << LayerID.Player), null);
    }

    /// <summary>In animations, chairs and vehicles the game decides where you are.</summary>
    private static bool CanLean(out Player player, out Vector3 eyes)
    {
        eyes = default;
        player = Player.main;
        return Resolve() && player && MainCameraControl.main && !player.cinematicModeActive && player.GetMode() == Player.Mode.Normal
            && !player.currentMountedVehicle && TryEyes(out eyes);
    }

    /// <summary>How far to lean and which way, as one arrow over the ground, before looking at what is in the way.</summary>
    /// <param name="eyes">Your eyes, from your character's origin.</param>
    internal static Vector3 Over(Vector3 eyes, float yaw)
    {
        Offset(eyes.x, eyes.z, yaw, out float x, out float z);
        float distance = (float)Math.Sqrt(x * x + z * z);
        float wanted = Wanted(distance);
        return wanted > 0f ? new Vector3(x, 0f, z) * (wanted / distance) : Vector3.zero;
    }

    /// <summary>
    /// Where your eyes are this frame. The VR rig only catches up with your character later in the frame, so take the
    /// view's place inside the rig and put it where the rig is about to go. Otherwise walking would look like leaning.
    /// </summary>
    private static bool TryEyes(out Vector3 eyes)
    {
        eyes = default;
        Camera camera = MainCamera.camera;
        if (!camera || !(_rigInstance.GetValue(null) is Component rig) || !rig || !(_rigParent.GetValue(rig) is Transform parent) || !parent
            || !camera.transform.IsChildOf(rig.transform))
        {
            return false;
        }
        eyes = parent.position + parent.rotation * rig.transform.InverseTransformPoint(camera.transform.position);
        return true;
    }

    /// <summary>How much of the way is free, from 0 to 1, by pushing a body like yours along it.</summary>
    /// <param name="self">Whose own parts aren't in the way. Null aboard, where players are the only character controllers.</param>
    private static float Clear(Vector3 from, Vector3 way, float middle, float height, float radius, int mask, Transform self)
    {
        float wanted = way.magnitude, free = wanted;
        radius *= BodyShare;
        Span(middle, height, radius, out float low, out float high);
        int count = Physics.CapsuleCastNonAlloc(from + Vector3.up * low, from + Vector3.up * high, radius, way / wanted, Hits,
            wanted + Gap, mask, QueryTriggerInteraction.Ignore);
        if (count >= Hits.Length)
        {
            return 0f; // There may be more, so nothing is certain.
        }
        for (int i = 0; i < count; i++)
        {
            // Something you are already touching or inside of comes back at distance 0, so then there is no lean.
            Collider hit = Hits[i].collider;
            if (self ? !hit.transform.IsChildOf(self) : !(hit is CharacterController))
            {
                free = StopShort(free, Hits[i].distance);
            }
        }
        return free / wanted;
    }

    // ---------- Plain numbers, so they can be tested ----------

    /// <summary>
    /// How far to move the avatar, over the ground, so its eyes are where yours are. Its eyes aren't above its
    /// origin (see HandSync.AvatarEyes), so where they are also depends on which way the body faces.
    /// </summary>
    /// <param name="eyesX">Your eyes, from your character's origin.</param>
    /// <param name="yaw">Where the body faces, in degrees: the rotation Nitrox sends.</param>
    internal static void Offset(float eyesX, float eyesZ, float yaw, out float x, out float z)
    {
        double turn = yaw * Math.PI / 180;
        x = eyesX - (float)(Math.Sin(turn) * HandSync.AvatarEyes.z);
        z = eyesZ - (float)(Math.Cos(turn) * HandSync.AvatarEyes.z);
    }

    /// <summary>How far to lean before looking at what is in the way. 0 also for anything that isn't a number.</summary>
    internal static float Wanted(float distance) =>
        distance >= TooSmall && distance <= NotALean ? Math.Min(distance, MaxLean) : 0f;

    internal static float StopShort(float wanted, float obstacle) => Math.Max(0f, Math.Min(wanted, obstacle - Gap));

    /// <summary>
    /// The middles of the two round ends of your body, above your character's origin. The lower one is raised by a
    /// step's height, so the floor isn't in the way. Swimming, the body is short enough to be a ball.
    /// </summary>
    internal static void Span(float middle, float height, float radius, out float low, out float high)
    {
        float half = Math.Max(0f, height * 0.5f - radius);
        high = middle + half;
        low = Math.Min(high, middle - half + (half > 0f ? StepHeight : 0f));
    }
}
