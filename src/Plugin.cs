using System;
using System.IO;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("HundoBuddyTests")]

namespace HundoBuddy;

/// <summary>
/// Entry point. Does nothing to the game until Nitrox actually loads, so launching
/// single-player through Steam behaves exactly as if this plugin were not installed.
/// </summary>
[BepInPlugin(Guid, Name, Version)]
[BepInDependency("SubmersedVR", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string Guid = "gg.hundobuddy.nitroxvr";
    public const string Name = "HundoBuddy";
    public const string Version = "0.9.0";

    private const string TestedNitrox = "1.8.1";
    private const string TestedSubmersedVr = "0.2";

    internal static ManualLogSource Log;
    internal static ConfigEntry<bool> KeepNitroxHotkeys;
    internal static ConfigEntry<bool> VerboseLogging;
    internal static ConfigEntry<bool> SmoothRemotePlayers;
    internal static ConfigEntry<bool> SmoothRides;
    internal static ConfigEntry<bool> SmoothWalking;
    internal static ConfigEntry<bool> ShareShipAlarm;
    internal static ConfigEntry<bool> ShareLeaning;
    internal static ConfigEntry<bool> ShareMyHands;
    internal static ConfigEntry<bool> ShowOtherHands;
    internal static ConfigEntry<bool> ShowOtherFingers;
    internal static ConfigEntry<bool> ShowMessages;
    internal static ConfigEntry<bool> ShareCreatureKills;
    internal static ConfigEntry<int> HandSendRate;
    internal static ConfigEntry<float> HandOffsetUp;
    internal static ConfigEntry<float> HandOffsetForward;
    internal static ConfigEntry<bool> Vibration;
    internal static ConfigEntry<bool> LookHereMarkers;
    internal static ConfigEntry<bool> WarnWhenFriendInTrouble;
    internal static ConfigEntry<bool> ShowFriendDepth;

    private static readonly System.Collections.Generic.HashSet<string> LoggedOnce = new();

    private static bool _reportedEnvironment;

    private void Awake()
    {
        Log = Logger;
        KeepNitroxHotkeys = Config.Bind("Input", "KeepNitroxHotkeys", true,
            "Keep Nitrox's chat and Discord hotkeys working. Turn off only if they conflict with something.");
        VerboseLogging = Config.Bind("Diagnostics", "VerboseLogging", false,
            "Log extra detail. Useful when reporting a problem, otherwise leave off.");
        SmoothRemotePlayers = Config.Bind("Movement", "SmoothRemotePlayers", true,
            "Fix other players darting back and forth in VR. Turn off to compare with Nitrox's own movement.");
        SmoothRides = Config.Bind("Movement", "SmoothRides", true,
            "Show a Cyclops, Seamoth or Prawn Suit another player drives as smoothly as they see it themselves. Turn off to compare with Nitrox's own movement.");
        SmoothWalking = Config.Bind("Movement", "SmoothWalking", true,
            "Walk through a Cyclops as smoothly as through a seabase. Turn off to compare with Nitrox's own movement.");
        ShareShipAlarm = Config.Bind("Cyclops", "ShareAlarm", true,
            "Start the Cyclops's alarm for everyone aboard when something hits it, not only for whoever drives.");
        ShareLeaning = Config.Bind("Movement", "ShareLeaning", true,
            "In VR, let other players see you lean and step around your room, up to 40 cm. Turn off to send only where the stick takes you.");
        ShareMyHands = Config.Bind("Hands", "ShareMyHands", true,
            "Send your VR hand and finger movements to other players who also have HundoBuddy, and let them see you use your PDA and tools.");
        ShowOtherHands = Config.Bind("Hands", "ShowOtherHands", true,
            "Show other players' VR hand movements on their avatars, with the PDA and the sparks of the tool in their hands.");
        ShowOtherFingers = Config.Bind("Hands", "ShowOtherFingers", true,
            "Also curl their fingers the way they do. Turn off if fingers look wrong on their avatars. Needs ShowOtherHands.");
        ShowMessages = Config.Bind("Messages", "ShowInGame", true,
            "Show a short in-game note when another player's HundoBuddy doesn't match yours. It is always written to the log.");
        ShareCreatureKills = Config.Bind("Creatures", "ShareKills", true,
            "Make creatures you kill die (or cook) for everyone, also when another player's game is moving them. Turn off to leave it all to Nitrox.");
        HandSendRate = Config.Bind("Hands", "SendRate", 30,
            new ConfigDescription("Hand updates sent per second.", new AcceptableValueRange<int>(5, 60)));
        HandOffsetUp = Config.Bind("Hands", "OffsetUp", 0f,
            new ConfigDescription("Moves other players' hands up (metres) if they look too low on their avatars.", new AcceptableValueRange<float>(-0.5f, 0.5f)));
        HandOffsetForward = Config.Bind("Hands", "OffsetForward", 0f,
            new ConfigDescription("Moves other players' hands forward (metres) if they look too close to the body.", new AcceptableValueRange<float>(-0.5f, 0.5f)));
        Vibration = Config.Bind("Together", "Vibration", true,
            "Vibrate your controllers for high fives, fist bumps, your friend's markers and warnings. Works even when SubmersedVR's own vibrations are off.");
        LookHereMarkers = Config.Bind("Together", "LookHereMarkers", true,
            "Hold X with nothing in your right hand, point, and let go to leave a marker you both see. Turn off to place none and see none.");
        WarnWhenFriendInTrouble = Config.Bind("Together", "WarnWhenFriendInTrouble", true,
            "Say so when another player is running out of air or badly hurt, and turn their marker red.");
        ShowFriendDepth = Config.Bind("Together", "ShowFriendDepth", true,
            "Show how deep other players are on their markers.");
        ShipFeatures.Bind(Config);
        DiveFeatures.Bind(Config);
        CrewFeatures.Bind(Config);

        Hooks.Initialize(new Harmony(Guid));
        Log.LogInfo($"{Name} {Version} loaded. Waiting for Nitrox; nothing is patched in single-player.");
    }

    // Installs any hooks still waiting on Nitrox, then starts hand sharing. Both are cheap no-ops without Nitrox.
    private void Update()
    {
        Hooks.Poll();
        if (!Hooks.NitroxLoaded)
        {
            return;
        }
        if (!_handSyncScheduled)
        {
            _handSyncScheduled = true;
            try
            {
                // Run hand sharing right after the game's camera update and before the VR rig moves in
                // LateUpdate, so the body yaw and the hand positions it reads always come from the same frame.
                // From this Update the order against the camera update is undefined, which skews the first
                // sample after a snap turn.
                ManagedUpdate.Subscribe(ManagedUpdate.Queue.UpdateAfterInput, HandSync.Tick);
            }
            catch (Exception e)
            {
                _handSyncFromUpdate = true;
                Log.LogWarning($"Couldn't schedule hand sharing with the game's update queue; running it from the plugin instead. {e.Message}");
            }
        }
        if (_handSyncFromUpdate)
        {
            HandSync.Tick();
        }
        HeldItemFix.Tick();
        Art.ModelStock.Update();
        Art.SoundStock.Update();
        GameMessages.Tick();
        CrewFeatures.TickHands();
        Social.Tick();
        ShipFeatures.Tick();
        DiveFeatures.Tick();
        CrewFeatures.Tick();
    }

    private static bool _handSyncScheduled, _handSyncFromUpdate;

    internal static void LogOnce(string key, string message)
    {
        if (LoggedOnce.Add(key))
        {
            Log.LogError(message);
        }
    }

    internal static void Verbose(string message)
    {
        if (VerboseLogging != null && VerboseLogging.Value)
        {
            Log.LogInfo(message);
        }
    }

    /// <summary>Warns about untested versions and missing files. Never blocks startup.</summary>
    internal static void ReportEnvironmentOnce()
    {
        if (_reportedEnvironment)
        {
            return;
        }
        _reportedEnvironment = true;

        try
        {
            System.Reflection.Assembly nitrox = Hooks.FindAssembly("NitroxPatcher");
            string nitroxVersion = nitrox?.GetName().Version?.ToString() ?? "unknown";
            if (!nitroxVersion.StartsWith(TestedNitrox, StringComparison.Ordinal))
            {
                Log.LogWarning($"Nitrox {nitroxVersion} detected; {Name} was written against {TestedNitrox}.");
            }

            if (Chainloader.PluginInfos.TryGetValue("SubmersedVR", out PluginInfo submersed))
            {
                string version = submersed.Metadata.Version.ToString();
                if (!version.StartsWith(TestedSubmersedVr, StringComparison.Ordinal))
                {
                    Log.LogWarning($"SubmersedVR {version} detected; {Name} was written against {TestedSubmersedVr}.x.");
                }
            }
            else
            {
                Log.LogInfo("SubmersedVR is not installed; only the general Nitrox fixes apply.");
            }

            string json = Path.Combine(Paths.ManagedPath, "Valve.Newtonsoft.Json.dll");
            if (!File.Exists(json))
            {
                Log.LogError("Valve.Newtonsoft.Json.dll is missing from Subnautica_Data/Managed. " +
                             "SteamVR input may fail under Nitrox. Re-extract the HundoBuddy zip into the game folder.");
            }
        }
        catch (Exception e)
        {
            Log.LogWarning($"Environment check failed: {e.GetType().Name}: {e.Message}");
        }
    }
}
