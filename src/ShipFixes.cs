using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Smaller faults of the Cyclops itself, most of them in the game without any mods. Each says what goes wrong.
/// </summary>
internal static class ShipFixes
{
    public static void Register()
    {
        Hooks.Add(Hooks.Game, "VoiceNotificationManager", "TryPlayNext", typeof(ShipFixes), postfix: nameof(TryPlayNext_Postfix));
        Hooks.Add(Hooks.Game, "CyclopsNoiseManager", "GetNoisePercent", typeof(ShipFixes), postfix: nameof(GetNoisePercent_Postfix));
        Hooks.Add(Hooks.Game, "CyclopsJetFx", "OnSubTurn", typeof(ShipFixes), prefix: nameof(OnSubTurn_Prefix));
        Hooks.Add(Hooks.Game, "CyclopsEngineSpinManager", "Update", typeof(ShipFixes), postfix: nameof(EngineSpin_Postfix));
        Hooks.Add(Hooks.Game, "CyclopsScrew", "Update", typeof(ShipFixes), postfix: nameof(Screw_Postfix));
        Hooks.Add(Hooks.Game, "SubFire", "SmokeSimulation", typeof(ShipFixes), prefix: nameof(Smoke_Prefix), postfix: nameof(Smoke_Postfix));
        Hooks.Add(Hooks.Game, "CyclopsEngineChangeState", "OnClick", typeof(ShipFixes), prefix: nameof(EngineButton_Prefix));
        Hooks.Add(Hooks.Game, "SubControl", "FixedUpdate", typeof(ShipFixes), transpiler: nameof(Ballast_Transpiler));
    }

    // ---------- The ship's voice ----------

    // After a spoken line the ship waits five seconds before it says the next. If you have left the ship by then, it
    // stops waiting without noting that it may speak again, and stays silent for the rest of the session: no more hull,
    // fire, depth or attack warnings, only the few lines that ignore the wait.
    public static void TryPlayNext_Postfix(SubRoot ___subRoot, ref bool ___ready)
    {
        if (Player.main.currentSub != ___subRoot)
        {
            ___ready = true;
        }
    }

    // ---------- Noise ----------

    // The ship is half as loud while nobody pushes the stick. Nitrox shows a friend's driving but doesn't tell the game
    // that they push it, so aboard with a friend at the helm the noise bar and the warning for too much noise read half.
    public static void GetNoisePercent_Postfix(CyclopsNoiseManager __instance, ref float __result)
    {
        if (__result > 0f && !__instance.subControl.appliedThrottle && NitroxBridge.FriendPushesThrottle(__instance.subControl.gameObject))
        {
            __result = __instance.noiseScalar;
        }
    }

    // ---------- Jets ----------

    // The bubbles of a side thruster only start when the ship turns the other way than last time. A second turn to the
    // same side shows none, and neither does the first turn to starboard.
    public static void OnSubTurn_Prefix(ShipSide __0, bool ___isPlaying, ref ShipSide ___currentShipSide)
    {
        if (!___isPlaying)
        {
            ___currentShipSide = __0 == ShipSide.Starboard ? ShipSide.Port : ShipSide.Starboard;
        }
    }

    // ---------- Engine and propeller ----------

    // Both turn by a fixed angle every frame, so in a headset they spin up to twice as fast as on a monitor. At flank
    // speed that is so fast that the engine seems to stand still or run backwards.
    private const float MostPerFrame = 25f;

    public static void EngineSpin_Postfix(Transform ___engineTransform, Vector3 ___rotationAxis, float ___spinSpeed) =>
        ___engineTransform.Rotate(___rotationAxis * SpinCorrection(___spinSpeed, Time.deltaTime));

    public static void Screw_Postfix(CyclopsScrew __instance, float ___turnSpeed) =>
        __instance.transform.Rotate(0f, -SpinCorrection(___turnSpeed, Time.deltaTime), 0f, Space.Self);

    /// <summary>What to add to a turn made for 60 frames a second, given the length of this frame.</summary>
    internal static float SpinCorrection(float perFrame, float frame) =>
        Mathf.Min(perFrame * Mathf.Min(frame, 0.1f) * 60f, MostPerFrame) - perFrame;

    // ---------- Smoke ----------

    // Every three seconds the smoke of a fire thins by an amount that depends on how long one frame takes, so in a
    // headset it hangs around for up to twice as long, and the two of you see different smoke. Do as at 60 frames.
    private static readonly List<KeyValuePair<SubFire.RoomFire, float>> Smoke = new();

    public static void Smoke_Prefix(Dictionary<CyclopsRooms, SubFire.RoomFire> ___roomFires)
    {
        Smoke.Clear();
        foreach (SubFire.RoomFire room in ___roomFires.Values)
        {
            if (room.smokeValue > 0f)
            {
                Smoke.Add(new KeyValuePair<SubFire.RoomFire, float>(room, room.smokeValue));
            }
        }
    }

    public static void Smoke_Postfix()
    {
        foreach (KeyValuePair<SubFire.RoomFire, float> room in Smoke)
        {
            room.Key.smokeValue = Thinned(room.Value, room.Key.smokeValue, Time.deltaTime);
        }
        Smoke.Clear();
    }

    /// <summary>What is left of the smoke when it would have thinned at 60 frames a second. Growing smoke is left alone.</summary>
    internal static float Thinned(float before, float after, float frame)
    {
        if (!(after < before) || !(frame > 0.0001f))
        {
            return after;
        }
        float share = (before - after) / before / (frame * 60f);
        return before * (1f - Mathf.Clamp01(share));
    }

    // ---------- Rising and diving ----------

    // While the ship rises or dives, the game counts its ballast weights in every physics step by looking through all of
    // its 1500 or so parts. A headset makes that about 90 times a second. Count them every few seconds instead.
    private const float RecountAfter = 5f;
    private static BallastWeight[] _weights;
    private static GameObject _weighed;
    private static float _countedAt = -100f;

    public static IEnumerable<CodeInstruction> Ballast_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo cached = AccessTools.Method(typeof(ShipFixes), nameof(BallastOf));
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.operand is MethodInfo { Name: "GetComponentsInChildren" } method
                && method.ReturnType == typeof(BallastWeight[]) && method.GetParameters().Length == 0)
            {
                // Same thing in, same thing out: the ship's object, and an array.
                instruction.opcode = System.Reflection.Emit.OpCodes.Call;
                instruction.operand = cached;
            }
            yield return instruction;
        }
    }

    public static BallastWeight[] BallastOf(GameObject ship)
    {
        if (_weighed != ship || Time.unscaledTime - _countedAt > RecountAfter)
        {
            _weighed = ship;
            _countedAt = Time.unscaledTime;
            _weights = ship.GetComponentsInChildren<BallastWeight>();
        }
        return _weights;
    }

    // ---------- Engine start ----------

    // The game shakes the camera while the engine starts, but not in VR. There you feel it build up in your hands.
    // Nitrox presses the same button in a friend's game, so everyone aboard feels it.
    public static void EngineButton_Prefix(SubRoot ___subRoot, CyclopsMotorMode ___motorMode, bool ___invalidButton)
    {
        if (___invalidButton || ___motorMode.engineOn || !Player.main || Player.main.currentSub != ___subRoot)
        {
            return;
        }
        const int steps = 9;
        for (int i = 0; i < steps; i++)
        {
            Haptics.Buzz(Haptics.Hand.Both, 0.45f, 25f + 3f * i, 0.06f + 0.03f * i, i * 0.5f);
        }
        Haptics.Buzz(Haptics.Hand.Both, 0.6f, 40f, 0.9f, 4.6f);
    }
}
