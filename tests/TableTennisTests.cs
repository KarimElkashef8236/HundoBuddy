using System;
using System.IO;
using System.Reflection;
using HundoBuddyTests.Tennis;

namespace HundoBuddyTests;

internal static class TableTennisTests
{
    /// <summary>Much more of everything, for a change in the table tennis: minutes instead of seconds.</summary>
    public static bool IsLong { get; private set; }

    public static void RunLong()
    {
        IsLong = true;
        Run();
    }

    /// <summary>Each of them stands alone.</summary>
    public static Action[] Parts => new Action[]
    {
        BallTests.Run, FlightTests.Run, SwingTests.Run, BatTrackTests.Run, StrokeTests.Run,
        AimTests.Run, RefereeTests.Run, ServeTests.Run, RecordsTests.Run, RecordsFileTests.Run,
        Tennis.CodecTests.Run, ChainTests.Run, SlideTests.Run, RobotTests.Run, MatchTests.Run,
        OnTheBatTests.Run, LyingTests.Run, TouchTests.Run, OwnBallTests.Run, TwoPlayers.Run, PlaceTests.Run, WholeTableTests.Run, StandTests.Run,
        StandHereTests.Run, StandWatchTests.Run, OtherHandTests.Run, TennisOnlookTests.Run, WatchTests.Run, WiringTests.Run,
        LookTests.Run, GloveTests.Run, DroneTests.Run, MachineLookTests.Run,
    };

    public static void Run()
    {
        foreach (Action part in Parts)
        {
            part();
        }
    }

    /// <summary>One of the files in Tennis/data.</summary>
    public static string Data(string name)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Tennis." + name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
