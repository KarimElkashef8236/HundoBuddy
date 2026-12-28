using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using HarmonyLib;
using HundoBuddy;
using HundoBuddyTests.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>
/// Taking hold of things aboard: what is in reach, which power cell is the fullest, how a thing lies in the hand, the
/// order of a swap, how far a ladder is, what a friend is told about your hands, which parts of a door are handles, when
/// a door is stuck, and which presses of the right trigger the tool in that hand hears of.
/// The places were read from the ship as the game loads it, in the ship's axes.
/// </summary>
internal static class ShipHandsTests
{
    public static void Run()
    {
        Bracket();
        Cells();
        Bag();
        InTheHand();
        Swap();
        Ladders();
        Carried();
        Doors();
        StuckDoors();
        Bottles();
        QuietRungs();
        Fists();
    }

    private static bool Near(float a, float b, float by = 0.001f) => Math.Abs(a - b) <= by;

    private static bool Near(Vector3 a, Vector3 b) => (a - b).magnitude <= 0.001f;

    /// <summary>The fire extinguisher at the bow hangs on the side wall, so its box is turned by a quarter.</summary>
    private static void Bracket()
    {
        const float margin = 0.12f, half = 0.70710678f;
        var middle = new Vector3(2.75f, 0.43f, -18.65f);
        var box = new ReachBox(middle, new Quaternion(0f, half, 0f, half), new Vector3(0.26f, 0.35f, 0.33f));
        Check("hands: a palm on the extinguisher has it", box.Distance(middle, margin) == 0f);
        Check("hands: it reaches 33 cm into the room", box.Distance(middle + new Vector3(-0.32f, 0f, 0f), margin) == 0f);
        float along = box.Distance(middle + new Vector3(0f, 0f, 0.32f), margin);
        Check("hands: but only 26 cm along the wall", Near(along, 0.06f), $"{along:F3} m outside");
        Check("hands: a little beside it is still in reach", box.Distance(middle + new Vector3(0f, 0.45f, 0f), margin) < margin);
        Check("hands: an arm's length away isn't", box.Distance(middle + new Vector3(-0.6f, 0f, 0f), margin) == float.MaxValue);
        Check("hands: beside a corner counts the whole way",
            box.Distance(middle + new Vector3(-0.43f, 0.45f, 0f), margin) == float.MaxValue
            && box.Distance(middle + new Vector3(-0.40f, 0.42f, 0f), margin) < margin);
    }

    /// <summary>Two neighbours at the engine, half a metre apart.</summary>
    private static void Cells()
    {
        const float upAndDown = 0.2f, reach = 0.28f;
        Vector3 first = new(1.14f, 0.07f, 4.33f), second = new(1.14f, 0.07f, 4.83f);
        Check("hands: a cell can be taken at its top and its bottom",
            Near(HandReach.FromUpright(first + new Vector3(0f, 0.2f, 0f), first, upAndDown), 0f)
            && Near(HandReach.FromUpright(first - new Vector3(0f, 0.2f, 0f), first, upAndDown), 0f));
        Check("hands: from beside it counts straight across",
            Near(HandReach.FromUpright(first + new Vector3(0.15f, 0.1f, 0f), first, upAndDown), 0.15f));
        Check("hands: from above counts from its end",
            Near(HandReach.FromUpright(first + new Vector3(0f, 0.5f, 0f), first, upAndDown), 0.3f));
        Vector3 between = first + new Vector3(0.1f, 0f, 0.24f);
        float one = HandReach.Within(HandReach.FromUpright(between, first, upAndDown), reach);
        float other = HandReach.Within(HandReach.FromUpright(between, second, upAndDown), reach);
        Check("hands: between two cells the nearer one wins", one < other && one <= reach, $"{one:F2} and {other:F2}");
        Check("hands: a palm on one cell can't take the next",
            HandReach.Within(HandReach.FromUpright(first, second, upAndDown), reach) == float.MaxValue);
    }

    private static void Bag()
    {
        Check("hands: the fullest cell is taken", HandReach.Fullest(new List<float> { 12f, 180f, 200f, 0f }) == 2);
        Check("hands: of two as full, the first", HandReach.Fullest(new List<float> { 50f, 200f, 200f }) == 1);
        Check("hands: an empty cell is better than none", HandReach.Fullest(new List<float> { 0f }) == 0);
        Check("hands: an empty bag has none", HandReach.Fullest(new List<float>()) == -1);
        Check("hands: the note says how full a cell is", HandReach.Percent(24f, 200f) == 12 && HandReach.Percent(200f, 200f) == 100
            && HandReach.Percent(0f, 200f) == 0);
        Check("hands: and nothing odd for odd cells", HandReach.Percent(5f, 0f) == 0 && HandReach.Percent(300f, 200f) == 100);
    }

    private static void InTheHand()
    {
        var cell = new Vector3(0.277f, 0.274f, 0.605f);
        Check("hands: a power cell lies along its long side", HandReach.LongWay(cell) == new Vector3(0f, 0f, 1f));
        Check("hands: so do things that are long another way",
            HandReach.LongWay(new Vector3(2f, 1f, 1f)) == new Vector3(1f, 0f, 0f) && HandReach.LongWay(new Vector3(1f, 2f, 1f)) == new Vector3(0f, 1f, 0f));
        Check("hands: it is as thick as its shortest side", HandReach.Thickness(cell) == 0.274f);
        // Hands flat in front of you with the palms down: the index fingers are on the inside.
        Vector3 ahead = new(0f, 0f, 1f), down = new(0f, -1f, 0f);
        Check("hands: the right palm faces down", Near(HandReach.PalmFaces(ahead, new Vector3(-1f, 0f, 0f), left: false), down));
        Check("hands: and the left one too", Near(HandReach.PalmFaces(ahead, new Vector3(1f, 0f, 0f), left: true), down));
        // The hand of a friend's body under a glove is shrunk to nothing, and all its fingers are at the wrist.
        Check("hands: one that is shrunk to nothing can't be asked which way it points", !HandAxes.TryFrom(Vector3.zero, Vector3.zero, true, out _)
            && !HandAxes.TryFrom(ahead * 0.1f, Vector3.zero, false, out _) && !HandAxes.TryFrom(Vector3.zero, new Vector3(0.06f, 0f, 0f), true, out _));
        Check("hands: and any other one can", HandAxes.TryFrom(ahead * 0.1f, new Vector3(-0.06f, 0f, 0f), false, out HandAxes axes)
            && Near(axes.Fingers, ahead) && Near(axes.Palm, down));
        List<string> wear = WiringTests.Calls(WiringTests.Of(typeof(RemoteVrHands), "WearGlove")).Select(one => one.Name).ToList();
        Check("hands: so it is asked before a glove hides it", wear.IndexOf("TryAxes") >= 0 && wear.IndexOf("TryAxes") < wear.IndexOf("Wear"));
    }

    private static void Swap()
    {
        string Order(bool takes, string breaks = null)
        {
            var steps = new List<string>();
            void Do(string step)
            {
                steps.Add(step);
                if (step == breaks)
                {
                    throw new InvalidOperationException(step);
                }
            }
            try
            {
                CellSwap.InOrder(() => Do("old out"), () => Do("old to bag"), () =>
                {
                    Do("new in");
                    return takes;
                }, () => Do("new to bag"));
            }
            catch (InvalidOperationException)
            {
                steps.Add("failed");
            }
            return string.Join(", ", steps);
        }

        Check("swap: the old one is in the bag before the new one goes in", Order(true) == "old out, old to bag, new in", Order(true));
        Check("swap: a slot that won't take the new one gives it back", Order(false) == "old out, old to bag, new in, new to bag");
        Check("swap: when the bag fails, the new one still goes in", Order(true, "old to bag") == "old out, old to bag, new in, failed");
        Check("swap: when the slot fails, the new one isn't lost", Order(false, "old out") == "old out, new in, new to bag, failed");
    }

    private static void Ladders()
    {
        const LadderClimb.Feel nothing = LadderClimb.Feel.Nothing, tick = LadderClimb.Feel.Tick, there = LadderClimb.Feel.There;
        float longOne = LadderClimb.Goal(5.2f), shortOne = LadderClimb.Goal(-2.46f);
        Check("ladder: the long one takes about 0.9 m of pulling", Near(longOne, 0.94f, 0.02f), $"{longOne:F2} m");
        Check("ladder: a short one half of that, up or down", Near(shortOne, 0.44f, 0.02f) && LadderClimb.Goal(2.46f) == shortOne,
            $"{shortOne:F2} m");
        Check("ladder: never more than your arms can do in a few pulls", LadderClimb.Goal(50f) == 1f && LadderClimb.Goal(1.1f) == 0.4f);

        var climb = new LadderClimb();
        Check("ladder: the first grip starts it", climb.IsOver(100f));
        climb.Start(5.2f);
        climb.Take(0, 100f);
        Check("ladder: on the way up, a hand that goes up does nothing", climb.Pull(0, 0.3f, 100.1f) == nothing);
        Check("ladder: every 10 cm of pulling ticks", climb.Pull(0, -0.05f, 100.2f) == nothing && climb.Pull(0, -0.12f, 100.3f) == tick
            && climb.Pull(0, -0.18f, 100.4f) == nothing && climb.Pull(0, -0.42f, 100.5f) == tick);
        Check("ladder: back and forth on one rung adds nothing",
            climb.Pull(0, 0f, 100.6f) == nothing && climb.Pull(0, -0.41f, 100.7f) == nothing && climb.Pull(0, 0f, 100.8f) == nothing);
        climb.Take(1, 101f);
        Check("ladder: the other hand goes on from there", climb.Pull(1, -0.4f, 101.5f) == tick && climb.Pull(1, -0.5f, 101.6f) == tick);
        climb.Take(0, 102f);
        Check("ladder: the third pull gets you there", climb.Pull(0, -0.05f, 102.1f) == there);

        climb.Start(-2.46f);
        climb.Take(0, 200f);
        climb.Take(1, 200f);
        Check("ladder: on the way down, hands push up", climb.Pull(0, -0.5f, 200.1f) == nothing && climb.Pull(0, 0.25f, 200.2f) == tick);
        Check("ladder: both hands at once add up", climb.Pull(1, 0.25f, 200.3f) == there);

        climb.Take(0, 300f);
        Check("ladder: a short break is fine", !climb.IsOver(303f));
        Check("ladder: a long one starts all over", climb.IsOver(305f));
        climb.Take(0, 310f);
        climb.End();
        Check("ladder: so does the next deck", climb.IsOver(310f));
        Check("ladder: walking off counts, bending down doesn't",
            Near(HandReach.AlongFloor(new Vector3(1f, 5f, 1f), new Vector3(1.3f, 0f, 1.4f)), 0.5f));

        foreach (string name in new[] { "cyclops_ladder_long", "cyclops_ladder_short_left", "cyclops_ladder_short_right" })
        {
            Check($"ladder: {name} is one", ShipLadders.IsLadder(name) && ShipLadders.IsOurs(name));
        }
        const string hatch = "cyclops_outerhatch_in";
        Check("ladder: the hatches aren't", !ShipLadders.IsLadder(hatch) && !ShipLadders.IsLadder(null) && ShipLadders.IsOurs(hatch));
    }

    private static void Carried()
    {
        bool same = true;
        foreach (TechType type in new[] { TechType.None, TechType.PowerCell, TechType.PrecursorIonPowerCell, TechType.CyclopsDecoy })
        {
            foreach (bool left in new[] { true, false })
            {
                FriendCarry.Unpack(FriendCarry.Pack(left, FriendCarry.Number(type)), out bool hand, out TechType thing);
                same &= hand == left && thing == type;
            }
        }
        Check("carried: a friend hears which hand has what", same);
        // These numbers travel, so they can't change any more.
        Check("carried: an empty left hand is 0", FriendCarry.Pack(true, FriendCarry.Number(TechType.None)) == 0);
        Check("carried: a decoy in the right one is 7", FriendCarry.Pack(false, FriendCarry.Number(TechType.CyclopsDecoy)) == 7);
        Check("carried: a thing nobody knows is an empty hand", FriendCarry.Number(TechType.Titanium) == 0);
        FriendCarry.Unpack(255, out bool right, out TechType newer);
        Check("carried: so is one from a newer version", !right && newer == TechType.None);
    }

    private static void Doors()
    {
        Check("doors: a bar is a handle", DoorSpot.IsHandle("submarine_hatch_02_doorhandle_01 3"));
        Check("doors: so is a wheel", DoorSpot.IsHandle("submarine_hatch_03_steering_wheel_02"));
        Check("doors: the door itself isn't", !DoorSpot.IsHandle("submarine_hatch_02 3") && !DoorSpot.IsHandle("submarine_hatch_01"));
        var bar = new Vector3(0.08f, 0.02f, 0.28f);
        Check("doors: a bar can be taken along its whole length", HandReach.Beyond(new Vector3(0.05f, 0f, -0.27f), bar) == Vector3.zero);
        Check("doors: and from beside it", Near(HandReach.Beyond(new Vector3(-0.18f, 0f, 0.38f), bar), new Vector3(0.1f, 0f, 0.1f)));
    }

    private static void StuckDoors()
    {
        DoorSpot.Register();
        Check("doors: this game says whether a door moves and whether somebody is in its way",
            AccessTools.Field(typeof(DoorSpot), "_moving").GetValue(null) != null
            && AccessTools.Field(typeof(DoorSpot), "_blocked").GetValue(null) != null);

        // When it says so, in tenths of a second. A frame is 10 ms.
        static string Says(Func<int, bool> moving, Func<int, bool> blocked, params int[] pulls)
        {
            var swing = new DoorSwing();
            var said = new List<int>();
            for (int i = 0; i < 1000; i++)
            {
                if (Array.IndexOf(pulls, i) >= 0)
                {
                    swing.Pulled(i * 0.01f);
                }
                if (swing.IsStuck(moving(i), blocked(i), i * 0.01f))
                {
                    said.Add(i);
                }
            }
            return string.Join(",", said.Select(i => i / 10));
        }

        Check("doors: one with room says nothing", Says(i => i < 60, i => false, 10) == "");
        Check("doors: a locked one doesn't either", Says(i => false, i => false, 10) == "" && Says(i => false, i => true, 10) == "");
        string once = Says(i => true, i => i >= 20, 10);
        Check("doors: one that stops at your body says so once", once == "4" || once == "5", once);
        Check("doors: stepping back while you pull is fine", Says(i => i < 90, i => i >= 20 && i < 45, 10) == "");
        string twice = Says(i => true, i => i >= 20, 10, 300);
        Check("doors: the next pull says it again", twice.Split(',').Length == 2, twice);
        Check("doors: one that nobody pulled says nothing", Says(i => true, i => true) == "");
    }

    private static void Bottles()
    {
        static FireExtinguisher Bottle(float fuel)
        {
            var bottle = (FireExtinguisher)FormatterServices.GetUninitializedObject(typeof(FireExtinguisher)); // Unity isn't running.
            bottle.fuel = fuel;
            return bottle;
        }

        FireExtinguisher held = Bottle(3f), newest = Bottle(100f);
        ExtinguisherSpot.TradeFilling(held, newest);
        Check("bottles: the empty one you hold goes on the wall, and you keep the full one", held.fuel == 100f && newest.fuel == 3f);
        ExtinguisherSpot.TradeFilling(held, held);
        Check("bottles: with one bottle nothing changes", held.fuel == 100f);
    }

    /// <summary>Without Unity the knock itself can't run, so this looks at what it does first.</summary>
    private static void QuietRungs()
    {
        List<CodeInstruction> tap = PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(Knocking), nameof(Knocking.Tap)));
        Check("ladder: a rung asks first whether knocking is on",
            tap[0].LoadsField(AccessTools.Field(typeof(ShipInterior), nameof(ShipInterior.Knock))), tap[0].ToString());
    }

    /// <summary>
    /// What a tool hears of the trigger: D when it goes down, h while it is held, U when it goes up.
    ///
    /// Tools ask before and after HundoBuddy in a frame, and SteamVR may read the buttons before both or in between. When
    /// that makes a difference, all the answers are given. A frame is 10 ms.
    /// </summary>
    private static string Hears(Func<int, bool> pulled, Func<int, bool> fist, Func<int, bool> mayClose)
    {
        var early = new FistTrigger();
        var late = new FistTrigger();
        string first = "", second = "", third = "";
        for (int i = 1; i < 500; i++)
        {
            bool now = pulled(i), was = pulled(i - 1);
            string Ask(FistTrigger trigger)
            {
                bool hidden = trigger.Hides(now);
                return (now && !was && !hidden) || trigger.GoesDown ? "D" : now && !hidden ? "h" : !now && was && !hidden ? "U" : "";
            }
            first += Ask(early);
            early.Step(now, fist(i - 1), mayClose(i - 1), i * 0.01f);
            string up = early.GoesUp ? "U" : "";
            first += up;
            second += up + Ask(early);
            late.Step(was, fist(i - 1), mayClose(i - 1), i * 0.01f);
            third += (late.GoesUp ? "U" : "") + Ask(late);
        }
        return string.Join("/", new[] { first, second, third }.Select(Short).Distinct());
    }

    /// <summary>What a screen hears of it, which asks once per frame, before HundoBuddy or after it. It clicks at DU, and at every one of them.</summary>
    private static string ScreenHears(Func<int, bool> pulled, Func<int, bool> fist, Func<int, bool> mayClose)
    {
        var triggers = new[] { new FistTrigger(), new FistTrigger(), new FistTrigger() };
        var heard = new[] { "", "", "" };
        for (int i = 1; i < 300; i++)
        {
            bool now = pulled(i), was = pulled(i - 1);
            void Ask(int order) => heard[order] += (triggers[order].Says(now && !was) ? "D" : "") + (triggers[order].SaysUp(!now && was) ? "U" : "");
            Ask(0);
            triggers[0].Step(now, fist(i - 1), mayClose(i - 1), i * 0.01f);
            triggers[1].Step(now, fist(i - 1), mayClose(i - 1), i * 0.01f);
            Ask(1);
            triggers[2].Step(was, fist(i - 1), mayClose(i - 1), i * 0.01f); // SteamVR has read the buttons in between.
            Ask(2);
        }
        return string.Join("/", heard.Distinct());
    }

    /// <summary>Held once is enough, and a tool that went up can't go up any further.</summary>
    private static string Short(string heard)
    {
        var kept = new System.Text.StringBuilder();
        foreach (char c in heard)
        {
            if (c == 'D' || kept.Length == 0 || kept[kept.Length - 1] != c)
            {
                kept.Append(c);
            }
        }
        return kept.ToString();
    }

    private static void Fists()
    {
        const int takes = 100, opens = 200;
        static bool Between(int i, int from, int to) => i >= from && i < to;
        static bool Never(int i) => false;
        // The hand is in reach the whole time, closes at one second and opens at two.
        static bool Holds(int i) => Between(i, takes, opens);
        static bool IsOpen(int i) => !Holds(i);

        var wrong = new List<string>();
        for (int from = takes - 18; from < opens; from++)
        {
            for (int to = from + 1; to < opens + 60; to += 3)
            {
                string heard = Hears(i => Between(i, from, to), Holds, IsOpen);
                if (heard != "")
                {
                    wrong.Add($"{from} to {to}: {heard}");
                }
            }
        }
        // A press that is over before the grip closes was a tap, and nobody could know better.
        wrong.RemoveAll(w => int.Parse(w.Split(' ')[2].TrimEnd(':')) <= takes);
        Check("fist: the tool hears nothing of it, whichever finger is first or last", wrong.Count == 0, string.Join(" | ", wrong.Take(3)));

        string slipped = Hears(i => Between(i, 105, 400), i => Between(i, takes, 120), i => i < takes);
        Check("fist: a trigger that stays pulled after the hand let go works nothing", slipped == "", slipped);
        string again = Hears(i => Between(i, 105, 300) || Between(i, 330, 400), i => Between(i, takes, 120), Never);
        Check("fist: the next press is the tool's", again == "DhU", again);

        wrong.Clear();
        for (int length = 1; length < 60; length++)
        {
            string away = Hears(i => Between(i, 100, 100 + length), Never, Never);
            string near = Hears(i => Between(i, 100, 100 + length), Never, i => true);
            // Whether one that is as long as the wait is also held for a frame doesn't matter.
            if (away != (length == 1 ? "DU" : "DhU")
                || !near.Split('/').All(heard => (heard == "DU" && length < 24) || (heard == "DhU" && length > 20)))
            {
                wrong.Add($"{length}: {away} and {near}");
            }
        }
        Check("trigger: without a grip every press gets through, near a rung as well, however short", wrong.Count == 0, string.Join(" | ", wrong.Take(3)));

        string[] clicks = Enumerable.Range(1, 60).SelectMany(length => new[] { Never, (Func<int, bool>)(_ => true) }
            .Select(near => ScreenHears(i => Between(i, 100, 100 + length), Never, near))).Distinct().ToArray();
        Check("trigger: a screen gets every press once, near something to hold as well, however short", clicks.Length == 1 && clicks[0] == "DU", string.Join(" | ", clicks.Take(5)));
        string byFist = ScreenHears(i => Between(i, 98, 150), Holds, i => i < takes);
        Check("trigger: and nothing of a closing fist", byFist == "", byFist);

        var waits = new FistTrigger();
        waits.Step(false, false, true, 1f);
        bool hidden = waits.Hides(true);
        waits.Step(true, false, true, 1.01f);
        waits.Step(true, false, true, 1.15f);
        bool still = waits.Hides(true) && !waits.GoesDown;
        waits.Step(true, false, true, 1.22f);
        Check("trigger: it waits a fifth of a second at most", hidden && still && waits.GoesDown && !waits.Hides(true));

        string spraying = Hears(i => Between(i, 50, 150), Holds, Never);
        Check("fist: a tool that is running already stops, and hears of the end", spraying == "DhU", spraying);
        var running = new FistTrigger();
        running.Step(true, false, false, 1f);
        running.Step(true, true, false, 1.01f);
        Check("fist: at once", running.Hides(true) && !running.Hides(false));
    }
}
