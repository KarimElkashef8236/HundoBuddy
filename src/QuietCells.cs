using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The game writes a line into its log for each piece of the sea that it puts away while things in it were still waiting to
/// appear. With Nitrox that is every other piece when you are fast: 4447 lines in one evening, up to 139 in a single
/// picture, each with the list of the calls that led there, and written into two files. That costs time just when the world
/// is loading anyway.
///
/// It is no fault. What was waiting comes back with the next visit. So the lines are only counted, and the number is in the
/// line about the frame rate (see FrameRateLog). The warning next to it, about things that had already appeared, stays.
/// </summary>
internal static class QuietCells
{
    private const string Line = "Resetting cell with {0} waiters {1}";

    /// <summary>How many lines were left out so far.</summary>
    public static int Count { get; private set; }

    public static void Register() => Hooks.Add(Hooks.Game, "EntityCell", "Reset", typeof(QuietCells), transpiler: nameof(Reset_Transpiler));

    // Transpiler on EntityCell.Reset. The call that writes just this one line only counts now.
    public static IEnumerable<CodeInstruction> Reset_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        MethodInfo write = AccessTools.Method(typeof(Debug), nameof(Debug.LogWarningFormat), new[] { typeof(Object), typeof(string), typeof(object[]) });
        int line = code.FindIndex(c => c.opcode == OpCodes.Ldstr && (string)c.operand == Line);
        int call = line < 0 ? -1 : code.FindIndex(line, c => c.operand is MethodInfo called && called.DeclaringType == typeof(Debug));
        if (call < 0 || !Equals(code[call].operand, write))
        {
            Plugin.Verbose("The game doesn't write its lines about waiting things the way HundoBuddy knows, so they stay.");
            return code;
        }
        code[call].operand = AccessTools.Method(typeof(QuietCells), nameof(Noted));
        return code;
    }

    /// <summary>In place of Debug.LogWarningFormat, so it takes the same.</summary>
    public static void Noted(Object context, string format, object[] values) => Count++;
}
