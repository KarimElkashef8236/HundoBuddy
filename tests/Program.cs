using System;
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
        PeerMailTests.Run, PhotoWallTests.Run, ShipsLogTests.Run, GlideMapTests.Run, GlideTogetherTests.Run,
        ToolsTogetherTests.Run, ToolsInHandTests.Run, VehiclesTogetherTests.Run, VehiclesInHandTests.Run, WorldTogetherTests.Run,
        HandDeskTests.Run, HandBarTests.Run, RadioSetTests.Run, PcMusicTests.Run, RadioLineTests.Run, ScreenArmTests.Run,
        ScreenMovesTests.Run, HoldTightTests.Run, HelmCrewTests.Run, HomeComfortsTests.Run,
        CockpitsTests.Run, GiveAndTakeTests.Run, ToolBeltTests.Run, RescueTests.Run, SensesTests.Run,
        PlaytimeTests.Run, HullDockTests.Run, ShipPetTests.Run, BoardGamesTests.Run, ShipOutfitTests.Run,
        NightSkyTests.Run, BodyTests.Run, QueueTests.Run, KillTests.Run, NoticeTests.Run, StoreNetTests.Run, StoreTerminalTests.Run, ShipCraftingTests.Run,
        ChatTests.Run, WireTests.Run, SmallFixTests.Run, SocialTests.Run, OwnSoundTests.Run,
        TubeTests.Run,
    };

    // Shared out first and in this order, so that the four parts take equally long: the shortest of the second row goes with
    // the longest of the first one.
    private static readonly string[] Longest =
    {
        "PoolRobotTests", "PoolTwoPlayers", "PoolEveningTests", "PoolStrokeTests",
        "SwingTests", "PoolAidsTests", "PoolTouchTests", "RobotTests",
    };

    private static int PlaceOf(Action run)
    {
        int place = Array.IndexOf(Longest, run.Method.DeclaringType.Name);
        return place >= 0 ? place : Longest.Length;
    }

    private static void RunAll(int part, int parts)
    {
        bool isTimed = Environment.GetEnvironmentVariable("HUNDO_TIMES") != null;
        Action[] order = All.Concat(TableTennisTests.Parts).Concat(PoolTests.Parts).OrderBy(PlaceOf).ToArray();
        for (int i = 0; i < order.Length; i++)
        {
            if (i % parts != part)
            {
                continue;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            order[i]();
            if (isTimed)
            {
                Console.WriteLine($"TIME {clock.Elapsed.TotalSeconds:0.0} {order[i].Method.DeclaringType.Name}");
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
            switch (which)
            {
                case "all":
                    RunAll(0, 1);
                    break;
                // The same in four parts, to run side by side.
                case "all-1":
                case "all-2":
                case "all-3":
                case "all-4":
                    RunAll(which[4] - '1', 4);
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
