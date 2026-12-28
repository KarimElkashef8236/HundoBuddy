using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What a friend has scanned away leaves your scanner room's list as well.
///
/// Nitrox tells the scanned thing in your game about it, but leaves out what was scanned. The part that keeps the scanner
/// room's list needs that, so Unity only wrote an error, and the room went on showing a fragment that was long gone. And
/// a thing in a far part of the sea that isn't loaded could not be told at all.
/// </summary>
internal static class ScannedAway
{
    private static readonly HookGuard Guard = new("taking what a friend scanned off the scanner room's list");
    private static readonly List<TechType> Types = new();

    public static void Register() =>
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.StoryManager", "ScanCompleted", typeof(ScannedAway),
            postfix: nameof(Completed_Postfix), transpiler: nameof(Completed_Transpiler));

    // Transpiler on StoryManager.ScanCompleted(NitroxId entityId, bool destroy). Its SendMessage goes through Tell.
    public static IEnumerable<CodeInstruction> Completed_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo send = AccessTools.Method(typeof(GameObject), nameof(GameObject.SendMessage), new[] { typeof(string), typeof(object), typeof(SendMessageOptions) });
        foreach (CodeInstruction instruction in instructions)
        {
            if (Equals(instruction.operand, send))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(ScannedAway), nameof(Tell));
            }
            yield return instruction;
        }
    }

    /// <summary>In place of GameObject.SendMessage. The game itself also says what was scanned.</summary>
    public static void Tell(GameObject thing, string message, object scanned, SendMessageOptions options)
    {
        scanned ??= PDAScanner.GetEntryData(CraftData.GetTechType(thing));
        if (scanned != null)
        {
            thing.SendMessage(message, scanned, options);
        }
    }

    // Postfix on the same. Also for what isn't loaded here, and for what the list has under another name than the scanner.
    public static void Completed_Postfix(object __0, bool __1)
    {
        if (!__1 || !Guard.On || __0 == null)
        {
            return;
        }
        try
        {
            string id = __0.ToString();
            Types.Clear();
            Types.AddRange(ResourceTrackerDatabase.GetTechTypes());
            foreach (TechType type in Types)
            {
                ResourceTrackerDatabase.Unregister(id, type);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }
}
