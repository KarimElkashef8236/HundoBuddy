using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using HundoBuddy;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

/// <summary>What needs Unity can't run here. But it can be read whether it calls what it must, and in the right order.</summary>
internal static class WiringTests
{
    internal const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    /// <summary>What a method calls, in this order.</summary>
    internal static List<MethodInfo> Calls(MethodBase method) => PatchProcessor.GetOriginalInstructions(method)
        .Select(line => line.operand as MethodInfo).Where(called => called != null).ToList();

    internal static MethodInfo Of(Type type, string name) => type.GetMethod(name, Any);

    public static void Run()
    {
        // Each part queues its own hooks, and one that nobody calls is off without a word.
        var known = new HashSet<Type>();
        var next = new Queue<MethodInfo>(new[] { Of(typeof(TableTennis), "Register") });
        while (next.Count > 0)
        {
            foreach (MethodInfo called in Calls(next.Dequeue()).Where(one => one.Name == "Register" && known.Add(one.DeclaringType)))
            {
                next.Enqueue(called);
            }
        }
        string[] forgotten = typeof(TennisStand).Assembly.GetTypes().Where(type => type.Namespace == typeof(TennisStand).Namespace
            && Of(type, "Register") is { IsStatic: true } && !known.Contains(type)).Select(type => type.Name).ToArray();
        Check("wiring: every part of the table that has hooks queues them", forgotten.Length == 0 && known.Contains(typeof(TennisLook)), string.Join(", ", forgotten));

        List<MethodInfo> draw = Calls(Of(typeof(TennisHub), "Draw"));
        int At(string name) => draw.FindIndex(one => one.Name == name);
        Check("wiring: a new place comes before the hands are read", At("TakePlace") > At("Check") && At("TakePlace") < At("Nail") && At("Nail") < At("Read"));
        // The trigger for the ball worked the flashlight in that hand as well. Not shown means: no switch, no light, no battery.
        bool IsTable(MethodInfo called) => called.DeclaringType == typeof(TennisStand) && called.Name == "get_IsHeld";
        Check("wiring: a flashlight is put away at the table, whatever else is asked", IsTable(Calls(Of(typeof(TorchClip), "Shown"))[0]));
        Check("wiring: what you carry goes into the bag there, and nothing new comes", Calls(Of(typeof(InHand), "MayCarry")).Any(IsTable));
        Check("wiring: whoever passes out leaves the table", Calls(Of(typeof(TennisStand), "MustLeave")).Any(one => one.Name == "get_IsOut"));
        Check("wiring: and his hands are taken as soon as the table lets go of them", Calls(Of(typeof(Blackout), "Lie")).Any(one => one.Name == "TakeBoth"));
        Check("wiring: which hand feels it is asked for each vibration", Calls(Of(typeof(TennisHub), "Vibrate")).Any(one => one.DeclaringType == typeof(BuzzLine) && one.Name == "IsLeft"));
        // How the ship moves and groans was felt in both hands in the middle of a rally. There each touch means something.
        List<MethodInfo> ship = new[] { Of(typeof(ShipFeel), "Feel"), Of(typeof(ShipFeel), "Hum"), Of(typeof(ShipCreaks), "Play") }.SelectMany(Calls).ToList();
        bool isAsked = Of(typeof(ShipFeel), "Buzz") is MethodInfo buzz && Calls(buzz)[0] is { Name: "get_IsLocked" } first && first.DeclaringType == typeof(TennisStand);
        Check("wiring: while you play, the ship's own shaking isn't felt", isAsked && ship.Count(one => one.DeclaringType == typeof(ShipFeel) && one.Name == "Buzz") == 4
            && ship.All(one => one.DeclaringType != typeof(Haptics)));
        List<string> left = Calls(Of(typeof(TableTennis), "FriendLeft")).Select(one => one.Name).ToList();
        Check("wiring: what is said of the match when the friend leaves is what the book has",
            left.IndexOf("IsKept") > left.IndexOf("PutMatchAway") && left.IndexOf("IsKept") < left.IndexOf("Say"), string.Join(" ", left));
        Broken();
    }

    /// <summary>A table that has failed too often runs no more. The friend at the other end stood there with a ghost.</summary>
    private static void Broken()
    {
        Plugin.Log ??= new ManualLogSource("HundoBuddy"); // It says so in the log.
        string said = "";
        var part = new Feature("a test", () => throw new InvalidOperationException(), () => said += "r", () => said += "o");
        for (int i = 0; i < 20; i++)
        {
            part.Tick();
        }
        part.Reset(); // As when the session ends.
        Check("broken: whoever is turned off after repeated errors hears of it once, when all is put away", said == "ror", said);

        var parts = (Feature[])typeof(CrewFeatures).GetField("Parts", Any).GetValue(null);
        Feature table = parts.Single(one => (string)typeof(Feature).GetField("_name", Any).GetValue(one) == "TableTennis");
        var off = (Action)typeof(Feature).GetField("_turnedOff", Any).GetValue(table);
        List<string> calls = off == null ? new() : Calls(off.Method).Select(one => one.Name).ToList();
        Check("broken: the table then tells the friend, and sends it itself", calls.Contains("SayGone") && calls.IndexOf("SendAll") > calls.IndexOf("SayGone"));
        calls = Calls(Of(typeof(TableTennis), "HeardTable")).Select(one => one.Name).ToList();
        Check("broken: also when he asks once more, because that got lost", calls.IndexOf("SendAll") == calls.IndexOf("HearWhileOff") + 1);
    }
}
