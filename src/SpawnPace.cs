using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// In VR the world no longer loads one object per frame.
///
/// Nitrox puts objects into the world for a slice of each frame, and works out how long that is from the frame rate
/// the game aims for. In VR SteamVR switches that aim off by setting it to -1, so the slice came out below zero: Nitrox
/// stopped after a single object, every time. Joining took far longer than on a monitor, and fish, ore and wrecks
/// appeared late around a moving ship.
///
/// Nitrox now asks here for the slice instead. While you play it is so short that the headset doesn't miss a frame,
/// and shorter still right after a late one. Where the game only reaches half the headset's rate every frame is late,
/// however little is loaded, so there it stays at a middle length. Behind the loading screen it is long.
/// </summary>
internal static class SpawnPace
{
    private const float Loading = 0.010f, Most = 0.002f, Middle = 0.001f, Least = 0.00025f, Growth = 0.0001f;
    private const float LateBy = 1.4f;
    private const int NotOurs = 10, TryAgain = 100; // Late frames in a row.
    private const float UsualRate = 72f;

    private static int _frame = -1;
    private static float _slice = Most, _until;
    private static int _late;

    public static void Register() =>
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.Entities", "SpawnBatchAsync.MoveNext", typeof(SpawnPace),
            transpiler: nameof(SpawnBatch_Transpiler));

    /// <summary>
    /// Transpiler on the working part of Entities.SpawnBatchAsync. Nitrox works the slice out once and keeps it in a
    /// field. Wherever it reads that field to set the end of a slice, it now calls Left() instead.
    /// </summary>
    public static IEnumerable<CodeInstruction> SpawnBatch_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        FieldInfo slice = SliceField(code);
        MethodInfo left = AccessTools.Method(typeof(SpawnPace), nameof(Left));
        if (slice == null || left == null)
        {
            Plugin.LogOnce("spawn-pace", "Couldn't find how Nitrox divides up loading the world, so it stays slow in VR.");
            return code;
        }
        var changed = new List<CodeInstruction>(code.Count + 2);
        foreach (CodeInstruction instruction in code)
        {
            changed.Add(instruction);
            if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, slice))
            {
                // The object the field belongs to is waiting on the stack. Drop it. Jumps to here stay valid.
                instruction.opcode = OpCodes.Pop;
                instruction.operand = null;
                changed.Add(new CodeInstruction(OpCodes.Call, left));
            }
        }
        return changed;
    }

    /// <summary>The field that gets "a number divided by the frame rate the game aims for", or null.</summary>
    private static FieldInfo SliceField(List<CodeInstruction> code)
    {
        MethodInfo aim = AccessTools.PropertyGetter(typeof(Application), nameof(Application.targetFrameRate));
        for (int i = 0; i + 3 < code.Count; i++)
        {
            if (aim != null && code[i].opcode == OpCodes.Call && Equals(code[i].operand, aim) && code[i + 1].opcode == OpCodes.Conv_R4
                && code[i + 2].opcode == OpCodes.Div && code[i + 3].opcode == OpCodes.Stfld)
            {
                return code[i + 3].operand as FieldInfo;
            }
        }
        return null;
    }

    /// <summary>
    /// How many seconds of this frame are left for loading. Nitrox can be loading several things at once, the contents
    /// of a locker inside a ship for example, and they all share this.
    /// </summary>
    public static float Left()
    {
        float now = Time.realtimeSinceStartup;
        if (Time.frameCount != _frame)
        {
            _frame = Time.frameCount;
            int aim = Application.targetFrameRate;
            float usual = 1f / Rate(XRDevice.refreshRate);
            _slice = NextSlice(_slice, Time.unscaledDeltaTime, usual, ref _late);
            _until = now + SliceFor(WaitScreen.IsWaiting, aim, _slice);
        }
        return Mathf.Max(0f, _until - now);
    }

    /// <summary>The headset's frame rate, or a common one when it isn't known.</summary>
    internal static float Rate(float reported) => reported >= 30f && reported <= 500f ? reported : UsualRate;

    /// <summary>
    /// Half as long after a frame that came late, and a little longer after each one that was on time. If the frames stay
    /// late with next to no loading, it isn't the loading that slows the game down, and the slice needn't be that short.
    /// Every few seconds it is tried again whether a short one brings the full rate back.
    /// </summary>
    internal static float NextSlice(float last, float lastFrame, float usualFrame, ref int late)
    {
        bool slow = lastFrame > usualFrame * LateBy;
        late = slow ? (late + 1) % TryAgain : 0;
        return Mathf.Clamp(slow ? last * 0.5f : last + Growth, late > NotOurs ? Middle : Least, Most);
    }

    /// <summary>
    /// The slice in seconds. With a frame limit it is Nitrox's own, which was never wrong. Nobody plays while the
    /// loading screen is up, so a late frame doesn't matter there.
    /// </summary>
    internal static float SliceFor(bool loading, int aim, float careful)
    {
        float own = aim > 0 ? 0.4f / aim : careful;
        return loading ? Mathf.Max(Loading, own) : own;
    }
}
