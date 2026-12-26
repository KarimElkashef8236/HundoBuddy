using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using HarmonyLib;

namespace HundoBuddy;

/// <summary>
/// Installs every patch by name, once it is safe to look at its target.
///
/// Timing matters more than anything else here. NitroxPatcher.dll loads from the game's Managed
/// folder before Nitrox has registered the resolver that finds NitroxClient.dll in the launcher
/// folder. Inspecting a NitroxPatcher type in that window fails to resolve NitroxClient, and Mono
/// remembers that failure, so Nitrox itself can then never load NitroxClient. HundoBuddy 0.1.0 did
/// exactly that and stopped Nitrox from starting.
///
/// So nothing Nitrox-related is touched until NitroxClient has actually loaded, and never from inside
/// the assembly-load event itself. Installs happen later: just before the game initializes input, and
/// from the plugin's Update loop for a short while after Nitrox appears. Nothing here may throw into
/// the game: a failed hook only turns off that one fix.
/// </summary>
internal static class Hooks
{
    private const BindingFlags AnyMember =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private sealed class Hook
    {
        public string Assembly;
        public string Type;
        public string Method;
        public Type Owner;
        public string Prefix;
        public string Postfix;
        public string Finalizer;
        public string Transpiler;
        public int Priority = -1;
        public bool Done;
        public bool ReportedWaiting;
        public string Label => $"{Type}.{Method}";
    }

    private static readonly object Gate = new();
    private static readonly List<Hook> Pending = new();
    private static readonly HashSet<string> Installed = new();
    private static readonly Dictionary<string, Assembly> Assemblies = new();
    private static readonly TimeSpan PollWindow = TimeSpan.FromSeconds(90);

    private static Harmony _harmony;
    private static int _installed;
    private static volatile bool _nitroxClientLoaded;
    private static bool _flushing;
    private static bool _finished;
    private static Stopwatch _sinceNitrox;

    internal const string Patcher = "NitroxPatcher";
    internal const string Client = "NitroxClient";
    internal const string ModelSn = "Nitrox.Model.Subnautica";
    internal const string Game = "Assembly-CSharp";
    internal const string Submersed = "SubmersedVR";

    public static int Total => Pending.Count;

    public static bool NitroxLoaded => _nitroxClientLoaded;

    public static bool IsInstalled(string label) => Installed.Contains(label);

    /// <summary>Whether SubmersedVR is loaded in this game. Set once, in Initialize.</summary>
    public static bool SubmersedVr { get; private set; }

    public static void Initialize(Harmony harmony)
    {
        _harmony = harmony;

        // Keep an index of loaded assemblies by name, so lookups don't rescan everything every frame.
        AppDomain.CurrentDomain.AssemblyLoad += (_, args) =>
        {
            string name = Remember(args.LoadedAssembly);
            // Only note that NitroxClient arrived. Reflecting on Nitrox types from inside this event is
            // unsafe, because the load that raised it may still be in progress.
            if (name == Client)
            {
                MarkNitroxLoaded();
            }
        };
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Remember(assembly);
        }

        bool submersed = SubmersedVr = SubmersedVrInstalled();

        // Nitrox's resolver throws for any DLL it cannot find, instead of returning null.
        Add(Patcher, "NitroxPatcher.Main", "CurrentDomainOnAssemblyResolve", typeof(ResolverFix), finalizer: nameof(ResolverFix.Finalizer));

        // Root cause of the frozen warning screen. See InputFixes for the full explanation.
        Add(Patcher, "NitroxPatcher.Patches.Persistent.GameInputSystem_Initialize_Patch", "RegisterKeybindsActions", typeof(InputFixes), prefix: nameof(InputFixes.RegisterKeybinds_Prefix));
        Add(Game, "GameInput", "get_PrimaryDevice", typeof(InputFixes), finalizer: nameof(InputFixes.PrimaryDevice_Finalizer));

        Add(Client, "NitroxClient.GameLogic.LocalPlayer", "CreateBodyPrototype", typeof(BodyFix), prefix: nameof(BodyFix.CreateBodyPrototype_Prefix));

        const string Vitals = "NitroxClient.MonoBehaviours.Gui.HUD.RemotePlayerVitals";
        Add(Client, Vitals, "CreateStats", typeof(VitalsFix), prefix: nameof(VitalsFix.CreateStats_Prefix));
        Add(Client, Vitals, "EnsureBars", typeof(VitalsFix), prefix: nameof(VitalsFix.EnsureBars_Prefix));
        foreach (string method in new[] { "SetStatsVisible", "SetOxygen", "SetHealth", "SetFood", "SetWater", "LateUpdate" })
        {
            Add(Client, Vitals, method, typeof(VitalsFix), prefix: nameof(VitalsFix.BarsPresent_Prefix), finalizer: nameof(VitalsFix.SwallowNullBar_Finalizer));
        }

        // Smooth remote player movement (see RemoteMotion). The prefix captures the packet values before
        // Nitrox overwrites them.
        Add(Client, "NitroxClient.GameLogic.RemotePlayer", "UpdatePosition", typeof(RemoteMotion),
            prefix: nameof(RemoteMotion.UpdatePosition_Prefix), postfix: nameof(RemoteMotion.UpdatePosition_Postfix));

        SmallFixes.Register();
        BrokenPackets.Register();

        // Hand sharing: take HundoBuddy's tagged packets out before Nitrox's own processors (see HandSync).
        Add(Client, "NitroxClient.Communication.Packets.Processors.VehicleMovementsProcessor", "Process", typeof(HandSync),
            prefix: nameof(HandSync.VehicleMovementsProcess_Prefix), priority: Priority.First);
        Add(Client, "NitroxClient.Communication.Packets.Processors.ItemPositionProcessor", "Process", typeof(HandSync),
            prefix: nameof(HandSync.ItemPositionProcess_Prefix), priority: Priority.First);

        // Show tools other players draw right after picking them up. See HeldItemFix.
        Add(Client, "NitroxClient.Communication.Packets.Processors.PlayerHeldItemChangedProcessor", "Process", typeof(HeldItemFix),
            prefix: nameof(HeldItemFix.Process_Prefix));

        // Don't crash after Discord closes or restarts. See DiscordFix.
        const string Discord = "NitroxClient.MonoBehaviours.Discord.DiscordClient";
        Add(Client, Discord, "UpdateActivity", typeof(DiscordFix), prefix: nameof(DiscordFix.Connected_Prefix));
        Add(Client, Discord, "RespondJoinRequest", typeof(DiscordFix), prefix: nameof(DiscordFix.Connected_Prefix));

        // High fives, "look here" markers, warnings about friends and shared doors. See Social.
        Social.Register();
        // Creatures you kill die for everyone. See CreatureKills.
        CreatureKills.Register();

        if (submersed)
        {
            // Send names typed on the VR keyboard. See LabelSync.
            Add("SubmersedVR", "SubmersedVR.VirtualKeyboard", "OnKeyboardClosed", typeof(LabelSync),
                prefix: nameof(LabelSync.KeyboardClosed_Prefix), finalizer: nameof(LabelSync.KeyboardClosed_Finalizer));
            Add(Game, "BeaconLabel", "SetLabel", typeof(LabelSync), postfix: nameof(LabelSync.BeaconSetLabel_Postfix));

            Add("SubmersedVR", "SubmersedVR.SteamVrGameInput", "ShouldIgnore", typeof(InputFixes), postfix: nameof(InputFixes.ShouldIgnore_Postfix));

            LeanSync.Register();

            // Keep SubmersedVR's player-body patches off remote players. See RemoteArmsGuard.
            foreach (string method in new[] { "Start", "Reconfigure", "StartInspectObjectAsync" })
            {
                Add(Game, "ArmsController", method, typeof(RemoteArmsGuard),
                    prefix: nameof(RemoteArmsGuard.Enter_Prefix), finalizer: nameof(RemoteArmsGuard.Exit_Finalizer), priority: Priority.First);
            }
            foreach (string patch in new[] { "SubmersedVR.VRPlayerCreate", "SubmersedVR.ArmsController_Start_Patch", "SubmersedVR.ChangeAimAngleForTools" })
            {
                Add("SubmersedVR", patch, "Postfix", typeof(RemoteArmsGuard), prefix: nameof(RemoteArmsGuard.SkipForRemote_Prefix));
            }
            Add("SubmersedVR", "SubmersedVR.DontInspectObjectAnimation", "Prefix", typeof(RemoteArmsGuard), prefix: nameof(RemoteArmsGuard.SkipBoolForRemote_Prefix));

            VrMenuFixes.Register();
        }

        if (FindAssembly(Client) != null)
        {
            MarkNitroxLoaded();
        }

        // The last moment the input fix can still help. In single-player this finds no Nitrox and
        // returns immediately.
        harmony.Patch(AccessTools.Method(typeof(GameInput), nameof(GameInput.Initialize)),
            prefix: new HarmonyMethod(typeof(Hooks), nameof(BeforeGameInputInitialize)));
    }

    private static bool SubmersedVrInstalled()
    {
        try
        {
            // BepInEx loads SubmersedVR (a soft dependency) before HundoBuddy, so this is authoritative.
            return BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("SubmersedVR");
        }
        catch
        {
            return FindAssembly("SubmersedVR") != null;
        }
    }

    private static string Remember(Assembly assembly)
    {
        try
        {
            string name = assembly.GetName().Name;
            lock (Assemblies)
            {
                if (!Assemblies.ContainsKey(name))
                {
                    Assemblies[name] = assembly;
                }
            }
            return name;
        }
        catch
        {
            return null;
        }
    }

    private static void MarkNitroxLoaded()
    {
        if (!_nitroxClientLoaded)
        {
            _sinceNitrox = Stopwatch.StartNew();
            _nitroxClientLoaded = true;
        }
    }

    private static void BeforeGameInputInitialize()
    {
        // Runs inside GameInput.Initialize: an exception here would break the game's input setup.
        try
        {
            Flush();
        }
        catch (Exception e)
        {
            _finished = true;
            Plugin.LogOnce("hooks-flush", $"Installing HundoBuddy's hooks failed: {e}");
        }
    }

    /// <summary>Called every frame by the plugin. Does nothing until Nitrox loads, and stops once finished.</summary>
    public static void Poll()
    {
        if (!_nitroxClientLoaded || _finished)
        {
            return;
        }
        try
        {
            Flush();
        }
        catch (Exception e)
        {
            _finished = true;
            Plugin.LogOnce("hooks-flush", $"Installing HundoBuddy's hooks failed: {e}");
        }
    }

    /// <summary>Queues a hook. Only call this while Initialize runs.</summary>
    internal static void Add(string assembly, string type, string method, Type owner, string prefix = null, string postfix = null, string finalizer = null, int priority = -1, string transpiler = null)
    {
        Pending.Add(new Hook { Assembly = assembly, Type = type, Method = method, Owner = owner, Prefix = prefix, Postfix = postfix, Finalizer = finalizer, Priority = priority, Transpiler = transpiler });
    }

    /// <summary>Exact name match over loaded assemblies. Never forces anything to load.</summary>
    public static Assembly FindAssembly(string name)
    {
        lock (Assemblies)
        {
            return Assemblies.TryGetValue(name, out Assembly assembly) ? assembly : null;
        }
    }

    public static Type FindType(string assembly, string fullName) => FindAssembly(assembly)?.GetType(fullName, false);

    private static void Flush()
    {
        lock (Gate)
        {
            // Re-entry happens when inspecting a type loads another assembly. The outer call
            // finishes the job, so the inner one must not install the same hook twice.
            if (_flushing || _finished || !_nitroxClientLoaded)
            {
                return;
            }
            _flushing = true;
            try
            {
                bool allDone = true;
                foreach (Hook hook in Pending)
                {
                    if (!hook.Done)
                    {
                        TryInstall(hook);
                        allDone &= hook.Done;
                    }
                }

                Plugin.ReportEnvironmentOnce();

                if (allDone)
                {
                    _finished = true;
                }
                else if (_sinceNitrox != null && _sinceNitrox.Elapsed > PollWindow)
                {
                    _finished = true;
                    foreach (Hook hook in Pending)
                    {
                        if (!hook.Done)
                        {
                            string why = FindAssembly(hook.Assembly) == null ? $"{hook.Assembly} never loaded" : "its type was never found";
                            Plugin.Log.LogWarning($"Gave up waiting to hook {hook.Label}: {why}.");
                        }
                    }
                }
            }
            finally
            {
                _flushing = false;
            }
        }
    }

    private static void TryInstall(Hook hook)
    {
        MethodBase target;
        try
        {
            Type type = FindType(hook.Assembly, hook.Type);
            if (type == null)
            {
                return; // Not loaded yet. Retried later.
            }
            target = FindMember(type, hook.Method);
        }
        catch (Exception e) when (e is FileNotFoundException || e is FileLoadException || e is TypeLoadException || e is ReflectionTypeLoadException)
        {
            // A dependency isn't resolvable yet. Leave the hook pending and try again later.
            if (!hook.ReportedWaiting)
            {
                hook.ReportedWaiting = true;
                Plugin.Verbose($"{hook.Label} isn't ready yet ({e.GetType().Name}); will retry.");
            }
            return;
        }
        catch (Exception e)
        {
            // Anything else (an overload added by an update, a broken image) won't fix itself.
            hook.Done = true;
            Plugin.Log.LogError($"Could not look up {hook.Label}, so that fix is off: {e.Message}");
            return;
        }

        hook.Done = true;
        if (target == null)
        {
            Plugin.Log.LogError($"Could not find {hook.Label}. That fix is off; this Nitrox or game version probably changed it.");
            return;
        }

        try
        {
            _harmony.Patch(target, prefix: Wrap(hook, hook.Prefix), postfix: Wrap(hook, hook.Postfix), finalizer: Wrap(hook, hook.Finalizer),
                transpiler: Wrap(hook, hook.Transpiler), ilmanipulator: null);
            _installed++;
            Installed.Add(hook.Label);
            Plugin.Log.LogInfo($"Hooked {hook.Label} ({_installed}/{Pending.Count}).");
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"Could not hook {hook.Label}: {e}");
        }
    }

    /// <summary>A method by name, the type's only constructor for ".ctor", or the working part of an iterator for "Name.MoveNext".</summary>
    internal static MethodBase FindMember(Type type, string name)
    {
        if (name.EndsWith(".MoveNext", StringComparison.Ordinal))
        {
            MethodInfo iterator = type.GetMethod(name.Substring(0, name.Length - ".MoveNext".Length), AnyMember);
            return iterator == null ? null : AccessTools.EnumeratorMoveNext(iterator);
        }
        if (name != ".ctor")
        {
            return type.GetMethod(name, AnyMember);
        }
        ConstructorInfo[] all = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        return all.Length == 1 ? all[0] : null;
    }

    private static HarmonyMethod Wrap(Hook hook, string method)
    {
        if (method == null)
        {
            return null;
        }
        var harmonyMethod = new HarmonyMethod(hook.Owner, method);
        if (hook.Priority >= 0)
        {
            harmonyMethod.priority = hook.Priority;
        }
        return harmonyMethod;
    }
}

internal static class ResolverFix
{
    /// <summary>
    /// Nitrox ends its AssemblyResolve handler with an unguarded Assembly.LoadFile, which throws
    /// for any DLL it can't find and stops later handlers from running. Returning null is what
    /// the .NET contract expects, and lets BepInEx and other resolvers have their turn.
    /// </summary>
    public static Exception Finalizer(Exception __exception, ref Assembly __result)
    {
        if (__exception is FileNotFoundException notFound)
        {
            Plugin.Verbose($"Nitrox resolver could not find '{notFound.FileName}'; deferring to other resolvers.");
            __result = null;
            return null;
        }
        return __exception;
    }
}
