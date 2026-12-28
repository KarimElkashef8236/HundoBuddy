using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace HundoBuddyTests;

/// <summary>
/// A plain console test runner: no game, no headset, no test framework. It loads the real Nitrox, SubmersedVR and
/// game DLLs from this PC, so it notices when an update changes something HundoBuddy relies on.
/// Unity itself isn't running, so anything that needs a live game object still has to be tried in the game.
/// </summary>
internal static class Program
{
    private static int _failed, _passed;

    public static void Check(string name, bool ok, string detail = "")
    {
        if (ok) _passed++; else _failed++;
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(detail.Length > 0 ? $"  [{detail}]" : "")}");
    }

    public static string GameDir = Setting("SUBNAUTICA_DIR", @"C:\Program Files (x86)\Steam\steamapps\common\Subnautica");
    public static string NitroxDir = Setting("NITROX_DIR", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Nitrox"));

    private static string Setting(string name, string fallback) => Environment.GetEnvironmentVariable(name) is string s && s.Length > 0 ? s : fallback;

    // Made when it is asked for: before Main has said where to look, the types in it can't be loaded.
    private static Action[] All => new Action[]
    {
        CodecTests.Run, CompatTests.Run, RideTests.Run, ShipTests.Run, ShipHullTests.Run,
        ShipFiresTests.Run, ShipSystemsTests.Run, HelmWheelTests.Run, HelmControlsTests.Run, ShipInteriorTests.Run,
        ShipCrewTests.Run, ShipLifeTests.Run, ShipHomeTests.Run, ShipWorkshopTests.Run, SeaMapTests.Run,
        LookoutTests.Run, ShipHandsTests.Run, OutsideScreenTests.Run, ShipMachinesTests.Run, ShipGardenTests.Run,
        PeerMailTests.Run, PhotoWallTests.Run, ShipsLogTests.Run, GlideMapTests.Run, GlideTogetherTests.Run, GlideDriveTests.Run,
        ToolsTogetherTests.Run, ToolsInHandTests.Run, VehiclesTogetherTests.Run, VehiclesInHandTests.Run, WorldTogetherTests.Run,
        HandDeskTests.Run, ButtonTests.Run, HandBarTests.Run, RadioSetTests.Run, RadioHallTests.Run, PcMusicTests.Run, RadioLineTests.Run, ScreenArmTests.Run,
        ScreenMovesTests.Run, HoldTightTests.Run, HelmCrewTests.Run, HomeComfortsTests.Run,
        CockpitsTests.Run, GiveAndTakeTests.Run, ThrowsTests.Run, ToolBeltTests.Run, RescueTests.Run, SensesTests.Run,
        PlaytimeTests.Run, HullDockTests.Run, ShipPetTests.Run, BoardGamesTests.Run, ShipOutfitTests.Run,
        NightSkyTests.Run, BodyTests.Run, QueueTests.Run, KillTests.Run, NoticeTests.Run, StoreNetTests.Run, StoreTerminalTests.Run, ShipCraftingTests.Run,
        ChatTests.Run, WireTests.Run, SmallFixTests.Run, SocialTests.Run, OwnSoundTests.Run,
        TubeTests.Run,
        FriendHoldTests.Run,
        ReachTests.Run,
        QuestProfileTests.Run,
        PrayerTests.Run,
    };

    // About how many seconds the long ones take. All others count as one.
    private static readonly Dictionary<string, int> Seconds = new()
    {
        ["PoolTwoPlayers"] = 45, ["PoolDroneTests"] = 42, ["PoolGloveTests"] = 40, ["PoolRobotTests"] = 38, ["PoolCushionTests"] = 17, ["PoolEveningTests"] = 38,
        ["PoolOnlookTests"] = 27, ["PoolStrokeTests"] = 26, ["PcMusicTests"] = 26, ["PoolAcceptanceTests"] = 21, ["RobotTests"] = 19,
        ["TubeTests"] = 16, ["PoolAidsTests"] = 15, ["StoreNetTests"] = 15, ["PoolTouchTests"] = 15, ["SwingTests"] = 13, ["LyingTests"] = 12,
        ["PoolLookTests"] = 9, ["PlaceTests"] = 9, ["MatchTests"] = 7, ["BoardGamesTests"] = 7, ["ShotLogTests"] = 7, ["CueChoiceTests"] = 6,
        ["TwoPlayers"] = 6, ["PoolPushTests"] = 5, ["OwnBallTests"] = 5, ["LookTests"] = 5, ["PoolFaultTests"] = 5,
    };

    private static int SecondsOf(Action run) => Seconds.TryGetValue(run.Method.DeclaringType.Name, out int seconds) ? seconds : 1;

    /// <summary>The longest first, each to the part that has the least to do so far.</summary>
    private static List<Action> ShareOf(int part, int parts)
    {
        var load = new int[parts];
        var share = new List<Action>();
        foreach (Action run in All.Concat(TableTennisTests.Parts).Concat(PoolTests.Parts).OrderByDescending(SecondsOf))
        {
            int least = Array.IndexOf(load, load.Min());
            load[least] += SecondsOf(run);
            if (least == part)
            {
                share.Add(run);
            }
        }
        return share;
    }

    private static void RunAll(int part, int parts)
    {
        // Many tests need what is in Nitrox, whichever part they come to be in.
        WireTests.LoadNitrox();
        _ = HundoBuddy.NitroxBridge.Ready && HundoBuddy.NitroxBridge.RemoteReady;
        bool isTimed = Environment.GetEnvironmentVariable("HUNDO_TIMES") != null;
        foreach (Action run in ShareOf(part, parts))
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            run();
            if (isTimed)
            {
                Console.WriteLine($"TIME {clock.Elapsed.TotalSeconds:0.0} {run.Method.DeclaringType.Name}");
            }
        }
    }

    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        string[] places =
        {
            Path.Combine(GameDir, @"BepInEx\core"), // First: BepInEx and Nitrox both bring some of the same libraries.
            Path.Combine(NitroxDir, @"lib\net472"),
            Path.Combine(GameDir, @"BepInEx\plugins"),
            Path.Combine(GameDir, @"Subnautica_Data\Managed"),
        };
        foreach (string place in places)
        {
            if (!Directory.Exists(place))
            {
                Console.WriteLine($"Not found: {place}. Set SUBNAUTICA_DIR and NITROX_DIR to your folders.");
                return 2;
            }
        }
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            string file = new AssemblyName(e.Name).Name + ".dll";
            string path = places.Select(p => Path.Combine(p, file)).FirstOrDefault(File.Exists);
            return path == null ? null : Assembly.LoadFrom(path);
        };

        string which = args.Length > 0 ? args[0] : "all";
        try
        {
            // "all-3/12" is the third of twelve parts, to run side by side.
            string[] share = which.StartsWith("all-") ? which.Substring(4).Split('/') : new[] { "1", "1" };
            switch (which.StartsWith("all-") ? "all" : which)
            {
                case "all":
                    RunAll(int.Parse(share[0]) - 1, int.Parse(share[1]));
                    break;
                case "only": // Only these, while working on something: only ButtonTests,PoolCushionTests
                    WireTests.LoadNitrox();
                    foreach (Action run in ShareOf(0, 1).Where(r => Array.IndexOf(args[1].Split(','), r.Method.DeclaringType.Name) >= 0))
                    {
                        run();
                    }
                    break;
                case "stores":
                    StoreNetTests.Run(args.Length > 1 ? int.Parse(args[1]) : 1); // Or many times the rounds: stores 30
                    StoreTerminalTests.Run();
                    break;
                case "crafting":
                    ShipCraftingTests.Run();
                    break;
                case "tennis":
                    TableTennisTests.Run();
                    break;
                case "tennis-long":
                    TableTennisTests.RunLong();
                    break;
                case "pool":
                    PoolTests.Run(args.Length > 1 ? args[1] : ""); // Or only one of its files: pool PoolEveningTests
                    break;
                case "tube":
                    TubeTests.Run();
                    break;
                case "tube-live": // With the real YouTube, see there.
                    TubeLive.Run(args.Skip(1).ToArray());
                    return 0;
                case "radio":
                    RadioSetTests.Run();
                    PcMusicTests.Run();
                    RadioLineTests.Run();
                    break;
                case "art":
                    ArtTests.Run();
                    HallLightTests.Run();
                    GamesWallTests.Run();
                    break;
                // Hooks can only be installed once per process, so each setup is its own run.
                case "hooks-vr":
                    HookTests.Run(submersedVr: true);
                    break;
                case "hooks-flat":
                    HookTests.Run(submersedVr: false);
                    break;
                default:
                    Console.WriteLine($"Unknown test group '{which}'. Use all, art, stores, crafting, tennis, tennis-long, pool, radio, tube, hooks-vr or hooks-flat.");
                    return 2;
            }
        }
        catch (Exception e)
        {
            Check($"the '{which}' tests ran to the end", false, e.ToString());
        }
        Console.WriteLine($"{which}: {_passed} passed, {_failed} failed");
        return _failed == 0 ? 0 : 1;
    }
}
