using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

internal static class HomeComfortsTests
{
    public static void Run()
    {
        HatchReach();
        HatchTurning();
        StoreList();
        StoreWords();
        StorePlaces();
        Glow();
        Bunks();
        BunkMemory();
        GoodNights();
        Evenings();
    }

    // ---------- The dive hatch ----------

    // Not a field: the test runner would need Unity to load this class, before it has told the runtime where Unity is.
    private static Vector3 Wheel => new(-0.05f, -5.62f, -21.32f);

    private static Vector3 Around(Vector3 middle, float radius, float degrees, float y) =>
        new(middle.x + radius * (float)Math.Sin(degrees * Math.PI / 180), y, middle.z + radius * (float)Math.Cos(degrees * Math.PI / 180));

    private static void HatchReach()
    {
        float Reach(Vector3 palm) => HatchSpot.Reach(palm - Wheel, palm.y, 0.2f, -6.1f, -4.85f);
        Check("hatch: a hand on the rim has it", Reach(Around(Wheel, HatchTurn.Rim, 40f, -5.6f)) < 0.001f);
        Check("hatch: so has a hand that hangs above it", Reach(Around(Wheel, 0.2f, 200f, -5f)) == 0f);
        Check("hatch: not one further off, or at the height of your head",
            Reach(Around(Wheel, 0.5f, 0f, -5.5f)) == float.MaxValue && Reach(Around(Wheel, 0.1f, 0f, -4.6f)) == float.MaxValue);
    }

    /// <summary>Moves one hand in a circle and returns what it felt.</summary>
    private static List<HatchTurn.Feel> Circle(HatchTurn turn, int hand, Vector3 middle, float radius, float from, float to, float step = 3f)
    {
        var felt = new List<HatchTurn.Feel>();
        int steps = (int)Math.Ceiling(Math.Abs(to - from) / step);
        for (int i = 1; i <= steps; i++)
        {
            felt.Add(turn.Move(hand, Around(middle, radius, from + (to - from) * i / steps, -5.2f)));
        }
        return felt;
    }

    private static void HatchTurning()
    {
        foreach (float way in new[] { 1f, -1f })
        {
            var turn = new HatchTurn();
            turn.Start(0f);
            turn.Take(1, Around(Wheel, HatchTurn.Rim, 30f, -5.2f), Wheel);
            List<HatchTurn.Feel> felt = Circle(turn, 1, Wheel, HatchTurn.Rim, 30f, 30f + way * 180f);
            int open = felt.IndexOf(HatchTurn.Feel.Open);
            int clicks = felt.Take(open).Count(f => f == HatchTurn.Feel.Click);
            Check($"hatch: half a turn {(way > 0 ? "clockwise" : "the other way")} opens it, with clicks on the way",
                open > 50 && clicks >= 10 && clicks <= 12, $"{open}, {clicks} clicks");
        }

        var half = new HatchTurn();
        half.Start(0f);
        half.Take(0, Around(Wheel, HatchTurn.Rim, 0f, -5.2f), Wheel);
        bool early = Circle(half, 0, Wheel, HatchTurn.Rim, 0f, 90f).Contains(HatchTurn.Feel.Open);
        half.LetGo(0);
        float kept = half.Turned;
        half.Take(0, Around(Wheel, HatchTurn.Rim, 0f, -5.2f), Wheel);
        bool second = Circle(half, 0, Wheel, HatchTurn.Rim, 0f, 90f).Contains(HatchTurn.Feel.Open);
        Check("hatch: one hand can do it in two goes", !early && Math.Abs(kept - 90f) < 0.5f && second, $"{kept:F1}");

        var back = new HatchTurn();
        back.Start(0f);
        back.Take(0, Around(Wheel, HatchTurn.Rim, 0f, -5.2f), Wheel);
        Circle(back, 0, Wheel, HatchTurn.Rim, 0f, 120f);
        Circle(back, 0, Wheel, HatchTurn.Rim, 120f, 10f);
        Check("hatch: turning back turns it back", Math.Abs(back.Turned - 10f) < 0.5f, $"{back.Turned:F1}");

        var both = new HatchTurn();
        both.Start(0f);
        both.Take(0, Around(Wheel, HatchTurn.Rim, 0f, -5.2f), Wheel);
        both.Take(1, Around(Wheel, HatchTurn.Rim, 180f, -5.2f), Wheel);
        for (int i = 1; i <= 20; i++)
        {
            both.Move(0, Around(Wheel, HatchTurn.Rim, i * 3f, -5.2f));
            both.Move(1, Around(Wheel, HatchTurn.Rim, 180f + i * 3f, -5.2f));
        }
        Check("hatch: two hands turn it as far as they move, not twice", Math.Abs(both.Turned - 60f) < 0.5f, $"{both.Turned:F1}");

        // Above the middle, where most people will take hold. The circle is made for the hand then.
        var above = new HatchTurn();
        above.Start(0f);
        Vector3 start = Wheel + new Vector3(0.02f, 0.5f, 0.01f), own = HatchTurn.MiddleFor(start, Wheel);
        above.Take(1, start, Wheel);
        Vector3 out_ = start - own;
        double radius = Math.Sqrt(out_.x * out_.x + out_.z * out_.z), at = Math.Atan2(out_.x, out_.z) * 180 / Math.PI;
        bool opened = Circle(above, 1, own, (float)radius, (float)at, (float)at + 180f).Contains(HatchTurn.Feel.Open);
        Check("hatch: a hand right above the middle can turn it too", radius > 0.17f && opened, $"{radius:F2} m");

        var still = new HatchTurn();
        still.Start(0f);
        still.Take(1, start, Wheel);
        for (int i = 0; i < 400; i++)
        {
            still.Move(1, start + new Vector3((i % 3 - 1) * 0.004f, 0f, (i % 5 - 2) * 0.003f));
        }
        Check("hatch: a trembling hand doesn't open it", Math.Abs(still.Turned) < 5f, $"{still.Turned:F1}");
        Check("hatch: a hand without hold moves nothing", new HatchTurn().Move(0, start) == HatchTurn.Feel.Nothing);
    }

    // ---------- The lockers ----------

    private static void StoreList()
    {
        StoreGroup Of(TechType type, TechGroup group, bool wearable = false, bool eatable = false) => StoreRules.GroupOf(type, group, wearable, eatable);
        Check("lockers: titanium is raw, though it can be made too", Of(TechType.Titanium, TechGroup.Resources) == StoreGroup.Raw);
        Check("lockers: a creepvine sample can be eaten, but is raw", Of(TechType.CreepvinePiece, TechGroup.Uncategorized, eatable: true) == StoreGroup.Raw);
        Check("lockers: wiring kits and batteries are parts", Of(TechType.WiringKit, TechGroup.Resources) == StoreGroup.Parts
            && Of(TechType.Battery, TechGroup.Resources, wearable: true) == StoreGroup.Parts);
        Check("lockers: fish and water are food", Of(TechType.Peeper, TechGroup.Uncategorized, eatable: true) == StoreGroup.Food
            && Of(TechType.FilteredWater, TechGroup.Survival, eatable: true) == StoreGroup.Food);
        Check("lockers: tools and modules are gear", Of(TechType.Knife, TechGroup.Personal, wearable: true) == StoreGroup.Gear
            && Of(TechType.CyclopsShieldModule, TechGroup.Cyclops) == StoreGroup.Gear && Of(TechType.HeatBlade, TechGroup.Workbench) == StoreGroup.Gear);
        Check("lockers: an egg is something else", Of(TechType.StalkerEgg, TechGroup.Miscellaneous) == StoreGroup.Other);

        var rows = new List<StoreRow>
        {
            new() { Type = TechType.Titanium, Name = "Titanium" }, new() { Type = TechType.Copper, Name = "copper ore" },
            new() { Type = TechType.Lead, Name = "Lead" }, new() { Type = TechType.Diamond, Name = "Diamond" },
        };
        rows.Sort(StoreRules.Compare);
        Check("lockers: the list goes by name", string.Join(",", rows.Select(r => r.Name)) == "copper ore,Diamond,Lead,Titanium");
        Check("lockers: pages", StoreRules.Pages(0, 10) == 1 && StoreRules.Pages(10, 10) == 1 && StoreRules.Pages(11, 10) == 2);
        Check("lockers: turning pages goes round", StoreRules.Turn(2, 1, 3) == 0 && StoreRules.Turn(0, -1, 3) == 2 && StoreRules.Turn(0, 1, 1) == 0);
    }

    private static void StoreWords()
    {
        Check("lockers: says how many, where and how far", StoreRules.Found("Titanium", 43, 3, 4.2f, 0.3f, null) == "Titanium: 43 in 3 places\nNearest: 4 m");
        Check("lockers: and on which deck, with the locker's label",
            StoreRules.Found("Lead", 2, 1, 7.6f, 5.2f, "Metal") == "Lead: 2 in 1 place\nThere: \"Metal\", 8 m, one deck up"
            && StoreRules.Found("Lead", 2, 1, 0.2f, -5.2f, "").EndsWith("There: 1 m, one deck down"));
        Check("lockers: one on this deck is nearer than one right below the floor", StoreRules.Walk(7f, 0.5f) < StoreRules.Walk(5f, -5f));
    }

    /// <summary>
    /// The walls you walk against in the corridor of the lower deck, as measured in the game. Whatever hangs behind them
    /// can be seen, but neither the laser nor the crosshair gets there.
    /// </summary>
    private static float WallAt(bool port, float y) => port ? 1.200f + (y + 4.65f) * 0.151f : -1.297f - (y + 4.65f) * 0.156f;

    private static void StorePlaces()
    {
        // The walls lean like the list does, so its upper and its lower edge are what comes nearest.
        double lean = Math.Atan(LockerList.Lean);
        foreach (Vector3 place in LockerList.Places)
        {
            bool port = place.x > 0f;
            double[] gaps = new[] { -LockerList.Half.y, 0f, LockerList.Half.y }.Select(up =>
            {
                double x = place.x + (port ? 1 : -1) * up * Math.Sin(lean), wall = WallAt(port, (float)(place.y + up * Math.Cos(lean)));
                return port ? wall - x : x - wall;
            }).ToArray();
            Check($"lockers: the list at {place.x:F2}, {place.z:F1} hangs just in front of the wall", gaps.All(gap => gap > 0.03 && gap < 0.12),
                string.Join(" ", gaps.Select(gap => gap.ToString("F3"))));
        }
        Check("lockers: something built on the wall takes its place", LockerList.Places.All(place =>
            Math.Abs(WallAt(place.x > 0f, place.y) - place.x) < LockerList.Half.z));
    }

    private static void Glow()
    {
        var used = new HashSet<int>(LockerBox.Sides);
        Check("lockers: the box that lights up has six whole sides", LockerBox.Sides.Length == 36 && used.Count == 8
            && Enumerable.Range(0, 12).All(t => LockerBox.Sides.Skip(t * 3).Take(3).Distinct().Count() == 3));
        bool along = Enumerable.Range(0, 12).All(e =>
        {
            Vector3 d = LockerBox.Corners[LockerBox.Edges[e * 2]] - LockerBox.Corners[LockerBox.Edges[e * 2 + 1]];
            return Math.Abs(Math.Abs(d.x) + Math.Abs(d.y) + Math.Abs(d.z) - 1f) < 1e-6f;
        });
        Check("lockers: and twelve edges", LockerBox.Edges.Length == 24 && along);
        bool flat = Enumerable.Range(0, 6).All(side =>
        {
            Vector3[] corners = LockerBox.Sides.Skip(side * 6).Take(6).Select(i => LockerBox.Corners[i]).ToArray();
            return corners.All(c => c.x == corners[0].x) || corners.All(c => c.y == corners[0].y) || corners.All(c => c.z == corners[0].z);
        });
        Check("lockers: each side is flat", flat);
    }

    // ---------- Bunks ----------

    private static void Bunks()
    {
        Guid bed = Guid.NewGuid();
        Check("bunk: the second one in a wide bed has an id of its own, and leads back to the bed",
            BunkRules.Key(bed, 1) != bed && BunkRules.Key(BunkRules.Key(bed, 1), 1) == bed && BunkRules.Key(bed, 0) == bed);
        Check("bunk: the later claim counts", BunkRules.Wins(200f, 9, 100f, 1) && !BunkRules.Wins(100f, 1, 200f, 9));
        Check("bunk: at the same moment, exactly one of two gets it",
            BunkRules.Wins(100.2f, 1, 99.9f, 2) && !BunkRules.Wins(99.9f, 2, 100.2f, 1));

        bool mine = BunkRules.TryRead(BunkRules.Write(1234.4f, ""), out BunkRules.Claim a);
        bool theirs = BunkRules.TryRead(BunkRules.Write(77f, "Ann B"), out BunkRules.Claim b);
        Check("bunk: what is remembered comes back", mine && a.IsMine && a.Since == 1234f && theirs && !b.IsMine && b.Owner == "Ann B" && b.Since == 77f);
        Check("bunk: something broken is nobody's", !BunkRules.TryRead(null, out _) && !BunkRules.TryRead("x Ann", out _) && !BunkRules.TryRead("NaN", out _));

        Check("bunk: a free one says how to take it", BunkRules.Plate(null, false, false, false).StartsWith("Free bunk\n"));
        Check("bunk: a friend's one says nothing about taking it", BunkRules.Plate("Ann", false, true, false) == "Ann's bunk");
        Check("bunk: giving up and taking over ask again", BunkRules.Plate("Me", true, false, true).Contains("give it up")
            && BunkRules.Plate("Ann", false, false, true).Contains("take it over") && BunkRules.Plate("", true, false, false).StartsWith("Your bunk\n"));

        Check("bunk: beside a bed on either deck one can stand", ShipPlaces.IsOnDeck(new Vector3(1.2f, 0.75f, 4f)) && ShipPlaces.IsOnDeck(new Vector3(0.4f, -4.45f, 5f)));
        Check("bunk: but not in the wall or in the vehicle bay", !ShipPlaces.IsOnDeck(new Vector3(3.6f, 0.75f, 4f)) && !ShipPlaces.IsOnDeck(new Vector3(0f, -4.45f, -6f)));
    }

    private static void BunkMemory()
    {
        var memory = new HomeMemory();
        Guid mine = Guid.NewGuid(), hers = Guid.NewGuid();
        memory.Bunks.Put(mine, BunkRules.Write(500f, ""));
        memory.Bunks.Put(hers, BunkRules.Write(400f, "A \"b\" \\ c"));
        memory.Lockers.Put(mine, "Metal");
        HomeMemory read = HomeMemory.Read(memory.Write());
        Check("bunk: they are kept with the rest of what is remembered", read.Bunks.Count == 2 && read.Lockers.Get(mine) == "Metal"
            && BunkRules.TryRead(read.Bunks.Get(mine), out BunkRules.Claim a) && a.IsMine
            && BunkRules.TryRead(read.Bunks.Get(hers), out BunkRules.Claim b) && b.Owner == "A \"b\" \\ c");
        Check("bunk: a file from before there were any can still be read", HomeMemory.Read("{ \"places\": [], \"lockers\": [] }").Bunks.Count == 0);
    }

    // ---------- Good night ----------

    private static void GoodNights()
    {
        var crew = new List<ushort> { 7, 3 };
        var ready = new Dictionary<ushort, float> { [7] = 100f };
        Check("good night: only when everyone said so", !GoodNight.AllReady(crew, ready, 101f));
        ready[3] = 99f;
        Check("good night: all did", GoodNight.AllReady(crew, ready, 101f));
        Check("good night: not when one of them fell silent", !GoodNight.AllReady(crew, ready, 108.5f));
        Check("good night: never alone", !GoodNight.AllReady(new List<ushort>(), ready, 101f));
        Check("good night: one who isn't aboard doesn't count", GoodNight.Someone(new List<ushort> { 4 }, ready, 101f) == null
            && GoodNight.Someone(crew, ready, 101f) == 7);
        Check("good night: the lowest number says it", GoodNight.Lowest(crew) == 3);
        PeerCheck.Heard(901, new ModVersion(0, 5, 0), true);
        PeerCheck.Heard(902, ModVersion.Mine, true);
        PeerCheck.Heard(903, new ModVersion(1, 0, 0), true);
        PeerCheck.Heard(904, new ModVersion(1, 0, 0), false);
        var first = new ModVersion(0, 7, 0);
        Check("good night: nobody waits for a friend whose HundoBuddy is too old, or who has none", !PeerCheck.Knows(901, first)
            && PeerCheck.Knows(902, first) && PeerCheck.Knows(903, first) && !PeerCheck.Knows(904, first) && !PeerCheck.Knows(905, first));
        PeerCheck.Clear();
        Check("good night: its light isn't on the switch", Enumerable.Range(0, 4).All(m => MoodLook.Next(m) < 4) && MoodLook.Known(MoodLook.Dimmed) == 0
            && MoodLook.Of(MoodLook.Dimmed).Light < MoodLook.All.Min(look => look.Light));
        Check("welcome: the warm light is the one on the switch", MoodLook.All[MoodLook.Evening].Hint.Contains("evening"));
    }

    private static void Evenings()
    {
        Check("evening: the sums", EveningWords.Sums(125, 3400, 2) == "Tonight: 2 h 5 min, 3.4 km sailed, 2 fires put out.");
        Check("evening: without what there was none of", EveningWords.Sums(48, 20, 0) == "Tonight: 48 min." && EveningWords.Time(180) == "3 h" && EveningWords.Time(1) == "just a moment");
        var shown = Enumerable.Range(1, 9).Select(i => new LogBook.Entry(i * 100, 3, Deed.Fires, i, "", "", new[] { "Ann" })).ToList();
        List<LogBook.Entry> tonight = EveningWords.Since(shown, 600);
        Check("evening: only what happened since you began", string.Join(",", tonight.Select(e => e.Value)) == "6,7,8,9");
        Check("evening: at most the newest five", string.Join(",", EveningWords.Since(shown, 0).Select(e => e.Value)) == "5,6,7,8,9");
        string page = EveningWords.Page("Tonight: 48 min.", tonight);
        Check("evening: the page has a line for each", page.Split('\n').Count(line => line.StartsWith("- ")) == 4 && page.StartsWith("Tonight: 48 min.\n"));
        Check("evening: a quiet one says so", EveningWords.Page("x", new List<LogBook.Entry>()).Contains("quiet"));
    }
}
