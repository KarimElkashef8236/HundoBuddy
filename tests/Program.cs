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
                    CodecTests.Run();
                    CompatTests.Run();
                    RideTests.Run();
                    ShipTests.Run();
                    ShipHullTests.Run();
                    ShipFiresTests.Run();
                    ShipSystemsTests.Run();
                    HelmWheelTests.Run();
                    HelmControlsTests.Run();
                    ShipInteriorTests.Run();
                    ShipCrewTests.Run();
                    ShipLifeTests.Run();
                    ShipHomeTests.Run();
                    ShipWorkshopTests.Run();
                    SeaMapTests.Run();
                    LookoutTests.Run();
                    ShipHandsTests.Run();
                    OutsideScreenTests.Run();
                    ShipMachinesTests.Run();
                    ShipGardenTests.Run();
                    PeerMailTests.Run();
                    PhotoWallTests.Run();
                    ShipsLogTests.Run();
                    GlideMapTests.Run();
                    GlideTogetherTests.Run();
                    ToolsTogetherTests.Run();
                    ToolsInHandTests.Run();
                    VehiclesTogetherTests.Run();
                    VehiclesInHandTests.Run();
                    WorldTogetherTests.Run();
                    HandDeskTests.Run();
                    HoldTightTests.Run();
                    HelmCrewTests.Run();
                    HomeComfortsTests.Run();
                    CockpitsTests.Run();
                    GiveAndTakeTests.Run();
                    ToolBeltTests.Run();
                    RescueTests.Run();
                    SensesTests.Run();
                    PlaytimeTests.Run();
                    HullDockTests.Run();
                    ShipPetTests.Run();
                    BoardGamesTests.Run();
                    TableTennisTests.Run();
                    NightSkyTests.Run();
                    BodyTests.Run();
                    QueueTests.Run();
                    KillTests.Run();
                    NoticeTests.Run();
                    ChatTests.Run();
                    WireTests.Run();
                    SmallFixTests.Run();
                    SocialTests.Run();
                    break;
                case "tennis":
                    TableTennisTests.Run();
                    break;
                case "tennis-long":
                    TableTennisTests.RunLong();
                    break;
                // Hooks can only be installed once per process, so each setup is its own run.
                case "hooks-vr":
                    HookTests.Run(submersedVr: true);
                    break;
                case "hooks-flat":
                    HookTests.Run(submersedVr: false);
                    break;
                default:
                    Console.WriteLine($"Unknown test group '{which}'. Use all, tennis, tennis-long, hooks-vr or hooks-flat.");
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
