using System;
using System.IO;
using System.Reflection;
using HundoBuddyTests.Pool;

namespace HundoBuddyTests;

/// <summary>The pool table and the hall that it shares with the table tennis.</summary>
internal static class PoolTests
{
    /// <summary>Each of them stands alone.</summary>
    public static Action[] Parts => new Action[]
    {
        PoolPhysicsTests.Run, PoolCueTests.Run, PoolFaultTests.Run, PoolCushionTests.Run, PoolRunTests.Run, PoolTouchTests.Run, PoolTableTests.Run, PoolRefereeTests.Run,
        PoolPracticeTests.Run, ShotLogTests.Run,
        PoolCalmTests.Run, PoolCalmTests.Strokes, PoolCalmTests.Strong,
        PoolSightTests.Run, PoolStrokeTests.Run, PoolButtTests.Run, PoolPushTests.Run, CueChoiceTests.Run, PoolAcceptanceTests.Run, PoolAidsTests.Run, PoolRobotTests.Run,
        PoolMatchTests.Run, PoolCodecTests.Run,
        PoolTalkTests.Run, PoolTwoPlayers.Run, PoolLookTests.Run, PoolGloveTests.Run, PoolDroneTests.Run, PoolPagesTests.Run, PoolWordsTests.Run, PoolHearingTests.Run,
        PoolEveningTests.Run, PoolOnlookTests.Run, MyCueTests.Run, PoolConductorTests.Run, PoolWiringTests.Run, HallRulesTests.Run, PoolStandTests.Run,
    };

    /// <param name="only">Runs the parts of classes with this in their name.</param>
    public static void Run(string only)
    {
        foreach (Action part in Parts)
        {
            if (part.Method.DeclaringType.Name.Contains(only))
            {
                part();
            }
        }
    }

    /// <summary>One of the files in Pool/data.</summary>
    public static TextReader Data(string name) =>
        new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Pool." + name));
}
