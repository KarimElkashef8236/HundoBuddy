using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Hand tools in VR that still worked where you look instead of where your hand points.
///
/// SubmersedVR gives most tools its laser pointer to aim with, but some places in the game still ask the main camera: the
/// propulsion cannon when it looks for something to grab, flares, floaters, gravity traps, pathfinder discs and small
/// lockers when they leave your hand, and the push of the fire extinguisher under water. Those ask here now, and get the
/// pointer. The game only reads its position and direction, so nothing else changes.
/// </summary>
internal static class ToolAim
{
    private const float ForceStep = 0.02f; // Seconds. The game's own physics step, which its pushes are made for.
    private const float Gap = 0.15f;       // Metres left to a wall. The same as the game's own.
    private const float Ahead = 0.25f;     // A thrown thing starts this far in front of the hand, clear of your body.

    private static readonly HookGuard Guard = new("aiming tools with your hand");
    private static readonly RaycastHit[] Hits = new RaycastHit[16];
    private static ConfigEntry<bool> _extinguisher;
    private static bool _resolved;
    private static Func<Transform> _aim;

    /// <summary>The speed for whatever leaves the hand right now, when it is thrown. See ToolThrow.</summary>
    internal static Vector3? Thrown;

    public static void Bind(ConfigFile config) =>
        _extinguisher = config.Bind("Tools", "ExtinguisherPushesFromHand", true,
            "VR: under water, a fire extinguisher pushes you away from where you point it. Off, away from where you look, as in the game.");

    public static void Register()
    {
        foreach ((string type, string method) in new[]
        {
            ("PropulsionCannon", "TraceForGrabTarget"), ("PropulsionCannon", "ValidateNewObject"),
            ("Flare", "Throw"), ("Flare", "OnDrop"), ("Floater", "OnToolUseAnim"),
            ("DropTool", "OnToolUseAnim"), ("DropTool", "GetDropPosition"),
            ("DiveReel", "CreateNewNode"), ("DeployableStorage", "Throw"),
        })
        {
            Hooks.Add(Hooks.Game, type, method, typeof(ToolAim), transpiler: nameof(Hand_Transpiler));
        }
        Hooks.Add(Hooks.Game, "FireExtinguisher", "Update", typeof(ToolAim), transpiler: nameof(Extinguisher_Transpiler));
    }

    /// <summary>Whether this SubmersedVR has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            // The one SubmersedVR's own tool fixes ask, so that all tools agree.
            MethodInfo aim = Hooks.FindType(Hooks.Submersed, "SubmersedVR.Aiming")?.GetMethod("GetAimTransform",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null);
            if (aim?.ReturnType == typeof(Transform))
            {
                _aim = (Func<Transform>)Delegate.CreateDelegate(typeof(Func<Transform>), aim);
            }
            else
            {
                Plugin.Log.LogWarning(
                    "This SubmersedVR version doesn't say where your hand points, so flares and a few other tools go where you look.");
            }
        }
        return _aim != null;
    }

    /// <summary>The start and direction of the right hand's pointer, or null.</summary>
    internal static Transform Aim()
    {
        if (!Guard.On || !Resolve())
        {
            return null;
        }
        try
        {
            return _aim();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return null;
        }
    }

    /// <summary>What the game should ask for a place and a direction, instead of its main camera.</summary>
    public static Component View()
    {
        Transform aim = Aim();
        return aim ? aim : (Component)MainCamera.camera;
    }

    public static Component ExtinguisherView() => _extinguisher.Value ? View() : MainCamera.camera;

    // ---------- Rewriting the game's methods ----------

    public static IEnumerable<CodeInstruction> Hand_Transpiler(IEnumerable<CodeInstruction> instructions) =>
        Rewrite(instructions, nameof(View));

    public static IEnumerable<CodeInstruction> Extinguisher_Transpiler(IEnumerable<CodeInstruction> instructions) =>
        Rewrite(instructions, nameof(ExtinguisherView));

    /// <summary>
    /// Swaps what such a method asks or tells the rest of the game: the camera for the hand, and two calls for the ones
    /// below. The game always follows the camera with ".transform", which works on whatever part of an object it gets.
    /// </summary>
    private static List<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions, string view)
    {
        var code = new List<CodeInstruction>(instructions);
        MethodInfo camera = AccessTools.PropertyGetter(typeof(MainCamera), nameof(MainCamera.camera));
        FieldInfo control = AccessTools.Field(typeof(MainCameraControl), nameof(MainCameraControl.main));
        MethodInfo place = AccessTools.PropertyGetter(typeof(Component), nameof(Component.transform));
        MethodInfo drop = AccessTools.Method(typeof(Pickupable), nameof(Pickupable.Drop), new[] { typeof(Vector3), typeof(Vector3), typeof(bool) });
        MethodInfo push = AccessTools.Method(typeof(Rigidbody), nameof(Rigidbody.AddForce), new[] { typeof(Vector3) });
        for (int i = 0; i < code.Count; i++)
        {
            if ((code[i].Calls(camera) || code[i].LoadsField(control)) && i + 1 < code.Count && code[i + 1].Calls(place))
            {
                Call(code[i], view);
            }
            else if (code[i].Calls(drop))
            {
                Call(code[i], nameof(Drop));
            }
            else if (code[i].Calls(push))
            {
                Call(code[i], nameof(Push));
            }
        }
        return code;
    }

    private static void Call(CodeInstruction instruction, string method)
    {
        instruction.opcode = OpCodes.Call;
        instruction.operand = AccessTools.Method(typeof(ToolAim), method);
    }

    // ---------- Leaving the hand ----------

    /// <summary>
    /// In place of Pickupable.Drop. The game looks from your eyes past the hand, up to five metres on, and puts the thing on
    /// whatever is there. With the hand in the middle of a screen that is where you aim, but in VR a flare held low jumped
    /// to the ground behind it. Here it starts at the hand, or in front of the wall your hand is in.
    /// </summary>
    public static void Drop(Pickupable item, Vector3 position, Vector3 push, bool check)
    {
        if (Thrown is Vector3 speed)
        {
            push = speed;
            position += speed.normalized * Ahead;
            check = true;
        }
        item.Drop(check ? InFrontOfWalls(item.transform, position) : position, push, false);
    }

    /// <summary>
    /// In place of Rigidbody.AddForce. That push lasts for one step of the physics, and in VR a step is as short as a frame
    /// of the headset, so flares and pathfinder discs left with half the speed or less.
    /// </summary>
    public static void Push(Rigidbody body, Vector3 force)
    {
        if (Thrown == null)
        {
            body.AddForce(force * StepCorrection(Time.fixedDeltaTime));
        }
    }

    /// <summary>How much stronger a push has to be to do as much in a step of this length as in the game's own.</summary>
    internal static float StepCorrection(float step) => step > 0.001f ? Mathf.Clamp(ForceStep / step, 0.5f, 4f) : 1f;

    private static Vector3 InFrontOfWalls(Transform item, Vector3 position)
    {
        try
        {
            Vector3 eyes = MainCamera.camera.transform.position;
            Vector3 way = position - eyes;
            float far = way.magnitude;
            if (far < 0.01f)
            {
                return position;
            }
            way /= far;
            float free = float.PositiveInfinity;
            int count = Physics.RaycastNonAlloc(eyes, way, Hits, far + Gap, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Transform hit = Hits[i].transform;
                if (Hits[i].distance < free && !hit.IsChildOf(item) && !hit.IsChildOf(Player.main.transform))
                {
                    free = Hits[i].distance;
                }
            }
            return eyes + way * Room(far, free);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return position;
        }
    }

    /// <summary>How far from your eyes a thing may be, given how far away it should be and where the first wall is.</summary>
    internal static float Room(float wanted, float wall) => Mathf.Max(0f, Mathf.Min(wanted, wall - Gap));
}
