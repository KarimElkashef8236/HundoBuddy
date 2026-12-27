using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using HundoBuddy;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>
/// Installs every hook on the real Nitrox, SubmersedVR and game code, the way the plugin does at startup.
///
/// Outside Unity, Windows' .NET refuses to prepare a few of those methods because they call into the engine. Those
/// can't be installed here, so for every hook this also checks the target and that each patch parameter fits it.
/// </summary>
internal static class HookTests
{
    private sealed class Listener : ILogListener
    {
        public readonly List<string> Lines = new(), Problems = new();

        public void LogEvent(object sender, LogEventArgs e)
        {
            Lines.Add(e.Data?.ToString());
            if ((e.Level & (LogLevel.Error | LogLevel.Fatal)) != 0) Problems.Add(e.Data?.ToString());
        }

        public void Dispose()
        {
        }
    }

    public static void Run(bool submersedVr)
    {
        var listener = new Listener();
        Plugin.Log = new ManualLogSource("HundoBuddy");
        Plugin.Log.LogEvent += listener.LogEvent;

        // The order they load in the game: SubmersedVR is a plugin, Nitrox's patcher comes next, its client last.
        Assembly.Load("Assembly-CSharp");
        if (submersedVr)
        {
            Assembly.LoadFrom(Path.Combine(GameDir, @"BepInEx\plugins\SubmersedVR.dll"));
        }
        ForceSubmersedVr(submersedVr);
        Hooks.Initialize(new Harmony("hundobuddy.tests"));
        int expected = Hooks.Total;
        Check("hooks: nothing is installed before Nitrox loads", !Hooks.NitroxLoaded && listener.Lines.Count == 0, string.Join(" | ", listener.Lines));

        foreach (string name in new[] { "NitroxPatcher", "Nitrox.Model", "Nitrox.Model.Subnautica", "NitroxClient" })
        {
            Assembly.Load(name);
        }
        Hooks.Poll();

        const string EngineOnly = "ECall methods must be packaged into a system module";
        int installed = listener.Lines.Count(l => l != null && l.StartsWith("Hooked "));
        string[] engineOnly = listener.Problems.Where(p => p.StartsWith("Could not hook ") && p.Contains(EngineOnly)).ToArray();
        string[] real = listener.Problems.Except(engineOnly).ToArray();
        Check("hooks: every one installed, or only stopped by Unity not running", installed + engineOnly.Length == expected,
            $"{installed} installed + {engineOnly.Length} need Unity = {expected}");
        Check("hooks: the number in docs/TESTING.md is right", expected == (submersedVr ? 361 : 228), expected.ToString());
        Check("hooks: no other errors", real.Length == 0, string.Join(" | ", real));

        var problems = new List<string>();
        int patches = 0;
        foreach (object hook in (System.Collections.IEnumerable)typeof(Hooks).GetField("Pending", Any).GetValue(null))
        {
            string Text(string name) => (string)hook.GetType().GetField(name).GetValue(hook);
            string label = $"{Text("Type")}.{Text("Method")}";
            Type type = Hooks.FindType(Text("Assembly"), Text("Type"));
            MethodBase target = type == null ? null : Hooks.FindMember(type, Text("Method"));
            if (target == null)
            {
                problems.Add($"{label}: not found");
                continue;
            }
            var owner = (Type)hook.GetType().GetField("Owner").GetValue(hook);
            foreach (string kind in new[] { "Prefix", "Postfix", "Finalizer" })
            {
                if (Text(kind) == null) continue;
                patches++;
                MethodInfo patch = owner.GetMethod(Text(kind), Any);
                string problem = patch == null ? "patch method not found" : Mismatch(target, patch, kind);
                if (problem != null) problems.Add($"{label} {kind}: {problem}");
            }
            if (Text("Transpiler") != null)
            {
                patches++;
                string problem = Rewritten(target, owner.GetMethod(Text("Transpiler"), Any));
                if (problem != null) problems.Add($"{label} Transpiler: {problem}");
            }
        }
        Check("hooks: every patch fits its target", problems.Count == 0, problems.Count == 0 ? $"{patches} patches" : string.Join(" | ", problems));

        BrokenPacket();
        bool labels = Has("BeaconLabel", "SetLabel") && Has("SubmersedVR.VirtualKeyboard", "OnKeyboardClosed");
        Check("hooks: typed names only with SubmersedVR", labels == submersedVr);
        bool shots = Has("StasisSphere", "Shoot") && Has("NitroxClient.GameLogic.BulletManager", "ShootStasisSphere");
        Check("hooks: friends' shots only with SubmersedVR", shots == submersedVr);
        bool chat = Has("SubmersedVR.VRCameraRig", "SetupPDA") && Has("NitroxClient.GameLogic.ChatUI.PlayerChatManager", "AddMessage");
        Check("hooks: chat in the headset only with SubmersedVR", chat == submersedVr);
        if (submersedVr)
        {
            ChatTests.RunWithSubmersedVr();
            Check("SubmersedVR: vibration, the pointer and its button were found", Haptics.Resolve() & PointerInput.Resolve());
            Check("cannon: the way to use up a press was found", CannonPress.Resolve());
        }
        bool leaning = Has("NitroxClient.GameLogic.LocalPlayer", "BroadcastLocation");
        Check("hooks: leaning only with SubmersedVR, and everything for it was found", leaning == submersedVr && (!submersedVr || LeanSync.Resolve()));
    }

    /// <summary>What Nitrox's own receiver does with a message that says it is longer than it is, with our hook on it.</summary>
    private static void BrokenPacket()
    {
        const string Name = "NitroxClient.Communication.NetworkingLayer.LiteNetLib.LiteNetLibClient";
        MethodInfo receive = Hooks.FindType(Hooks.Client, Name).GetMethod("ReceivedNetworkData", Any);
        object client = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(receive.DeclaringType);
        Type reader = receive.GetParameters()[1].ParameterType;
        object message = Activator.CreateInstance(reader, new object[] { new byte[] { 200, 0, 0, 0, 1, 2, 3 } });
        string thrown = "nothing";
        try
        {
            receive.Invoke(client, new[] { null, message, (byte)0, Enum.ToObject(receive.GetParameters()[3].ParameterType, 2) });
        }
        catch (Exception e)
        {
            thrown = (e.InnerException ?? e).Message;
        }
        Check("hooks: an unreadable message is left out, and the others that came with it aren't", thrown == "nothing" && BrokenPackets.Dropped == 1,
            $"thrown: {thrown}, left out {BrokenPackets.Dropped}");
    }

    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    private static bool Has(string type, string method) =>
        ((System.Collections.IEnumerable)typeof(Hooks).GetField("Pending", Any).GetValue(null)).Cast<object>()
        .Any(h => (string)h.GetType().GetField("Type").GetValue(h) == type && (string)h.GetType().GetField("Method").GetValue(h) == method);

    /// <summary>Runs a rewrite on the real method's code. Null when it changed something and lost nothing.</summary>
    private static string Rewritten(MethodBase target, MethodInfo rewrite)
    {
        if (rewrite == null) return "patch method not found";
        List<CodeInstruction> before = PatchProcessor.GetOriginalInstructions(target), copy = PatchProcessor.GetOriginalInstructions(target);
        try
        {
            var after = ((IEnumerable<CodeInstruction>)rewrite.Invoke(null, new object[] { copy })).ToList();
            int changed = after.Zip(before, (a, b) => a.opcode != b.opcode || !Equals(a.operand as MemberInfo, b.operand as MemberInfo) ? 1 : 0).Sum();
            if (after.Count < before.Count) return $"{before.Count - after.Count} instructions got lost";
            return changed > 0 || after.Count > before.Count ? null : "it found nothing to change";
        }
        catch (TargetInvocationException e)
        {
            return e.InnerException?.ToString() ?? e.ToString();
        }
    }

    /// <summary>Harmony's rules for what a patch method may ask for, as far as HundoBuddy uses them. Null when it fits.</summary>
    private static string Mismatch(MethodBase target, MethodInfo patch, string kind)
    {
        if (!patch.IsStatic) return "not static";
        if (kind == "Prefix" && patch.ReturnType != typeof(void) && patch.ReturnType != typeof(bool)) return "a prefix returns bool or nothing";
        if (kind == "Finalizer" && patch.ReturnType != typeof(void) && patch.ReturnType != typeof(Exception)) return "a finalizer returns Exception or nothing";
        ParameterInfo[] args = target.GetParameters();
        foreach (ParameterInfo p in patch.GetParameters())
        {
            Type wanted = p.ParameterType.IsByRef ? p.ParameterType.GetElementType() : p.ParameterType;
            Type given;
            if (p.Name == "__state" || p.Name == "__originalMethod" || p.Name == "__exception" || p.Name == "__runOriginal") continue;
            if (p.Name == "__instance") given = target.IsStatic ? null : target.DeclaringType;
            else if (p.Name == "__result") given = target is MethodInfo m && m.ReturnType != typeof(void) ? m.ReturnType : null;
            else if (p.Name.StartsWith("___")) given = target.DeclaringType.GetField(p.Name.Substring(3), Any)?.FieldType;
            else if (p.Name.StartsWith("__") && int.TryParse(p.Name.Substring(2), out int index)) given = index < args.Length ? args[index].ParameterType : null;
            else given = args.FirstOrDefault(a => a.Name == p.Name)?.ParameterType;
            if (given == null) return $"the target has no {p.Name}";
            if (given.IsByRef) given = given.GetElementType();
            if (!wanted.IsAssignableFrom(given)) return $"{p.Name} is {given.Name}, not {wanted.Name}";
            if (given.IsValueType && !wanted.IsValueType && !p.ParameterType.IsByRef) continue; // Harmony boxes it.
        }
        return null;
    }

    // The plugin asks BepInEx whether SubmersedVR is installed. BepInEx isn't running here, so answer for it.
    private static void ForceSubmersedVr(bool present)
    {
        if (!present) return;
        // BepInEx needs to know its folders first. Use an empty one, so it never touches the real settings.
        string temp = Path.Combine(Path.GetTempPath(), "HundoBuddyTests");
        Directory.CreateDirectory(Path.Combine(temp, @"BepInEx\config"));
        MethodInfo setPaths = typeof(BepInEx.Paths).GetMethod("SetExecutablePath", Any);
        object[] args = setPaths.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
        args[0] = Path.Combine(temp, "Subnautica.exe");
        setPaths.Invoke(null, args);
        AnswerForBepInEx();
    }

    // On its own, because just entering a method that mentions the Chainloader starts it, and it needs the folders above.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void AnswerForBepInEx()
    {
        Dictionary<string, BepInEx.PluginInfo> infos = BepInEx.Bootstrap.Chainloader.PluginInfos;
        infos["SubmersedVR"] = (BepInEx.PluginInfo)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(BepInEx.PluginInfo));
    }
}
