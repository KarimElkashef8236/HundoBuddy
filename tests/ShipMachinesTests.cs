using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using HundoBuddy;
using HundoBuddy.Art;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of the machine lockers can be tried without the game.</summary>
internal static class ShipMachinesTests
{
    private static readonly List<KeyValuePair<TechType, int>> Missing = new(), Stray = new();

    // As in the game's list of recipes. The plugin reads them from the game.
    internal static readonly MachinePlan Burner = Plan(MachineKind.Burner, "Burner", BaseBioReactor.CanAdd,
        (TechType.Titanium, 3), (TechType.WiringKit, 1), (TechType.Lubricant, 1));
    internal static readonly MachinePlan Water = Plan(MachineKind.Water, "Water maker",
        t => t == TechType.BigFilteredWater || t == TechType.Salt, (TechType.Titanium, 3), (TechType.CopperWire, 1), (TechType.Aerogel, 1));

    public static void Run()
    {
        WireTests.LoadNitrox();
        Members();
        GameNumbers();
        Fitting();
        ChoosingFuel();
        Labels();
        Names();
        Burning();
        MakingWater();
        Ids();
        Hints();
        Keepers();
        KeepersWithoutHundoBuddy();
        SwitchedOff();
        KeepersInAnyOrder();
        FrontsShow();
        FrontsFit();
    }

    private static MachinePlan Plan(MachineKind kind, string name, Func<TechType, bool> belongs, params (TechType, int)[] parts)
    {
        var plan = new MachinePlan { Kind = kind, Name = name, Does = "", Belongs = belongs };
        plan.Parts.AddRange(parts.Select(p => new KeyValuePair<TechType, int>(p.Item1, p.Item2)));
        return plan;
    }

    private static Dictionary<TechType, int> Locker(params (TechType, int)[] things) => things.ToDictionary(t => t.Item1, t => t.Item2);

    private static void Members()
    {
        string missing = "";
        try { if (!NitroxBridge.Machines.Resolve()) missing = "not resolved"; } catch (Exception e) { missing = e.Message; }
        Check("machines: Nitrox still makes things with an id of our choice", missing.Length == 0, missing);
    }

    private static void GameNumbers()
    {
        float Of(Type type, string name) => (float)AccessTools.Field(type, name).GetRawConstantValue();
        Check("machines: the burner is as fast as the game's bioreactor", MachineRules.BurnPerSecond == Of(typeof(BaseBioReactor), "powerPerSecond"));
        Check("machines: the water maker costs what the game's machine costs", MachineRules.WaterPerSecond == Of(typeof(FiltrationMachine), "powerPerSecond")
            && Math.Abs(MachineRules.WaterBatch - Of(typeof(FiltrationMachine), "spawnWaterInterval") * Of(typeof(FiltrationMachine), "powerPerSecond")) < 0.001f
            && Of(typeof(FiltrationMachine), "spawnSaltInterval") * 2f == Of(typeof(FiltrationMachine), "spawnWaterInterval"), $"{MachineRules.WaterBatch} a batch");
        Check("machines: a stretch of time is shorter than what lies between two things",
            MachineRules.SaltSlot < Of(typeof(FiltrationMachine), "spawnSaltInterval") && MachineRules.WaterSlot < Of(typeof(FiltrationMachine), "spawnWaterInterval"));
        Check("machines: a burner's own lubricant would burn, its other parts wouldn't", BaseBioReactor.CanAdd(TechType.Lubricant)
            && !BaseBioReactor.CanAdd(TechType.Titanium) && !BaseBioReactor.CanAdd(TechType.WiringKit));
    }

    private static Fit Fits(MachinePlan plan, params (TechType, int)[] things) => MachineRules.Compare(plan, Locker(things), Missing, Stray);

    private static void Fitting()
    {
        Check("machines: an empty locker is no machine", Fits(Burner) == Fit.No && Fits(Water) == Fit.No);
        Check("machines: exactly the parts make a machine",
            Fits(Burner, (TechType.Titanium, 3), (TechType.WiringKit, 1), (TechType.Lubricant, 1)) == Fit.Ready
            && Fits(Water, (TechType.Titanium, 3), (TechType.CopperWire, 1), (TechType.Aerogel, 1)) == Fit.Ready);
        Check("machines: a store that happens to hold a burner's parts never becomes one",
            Fits(Burner, (TechType.Titanium, 3), (TechType.WiringKit, 1), (TechType.Lubricant, 1), (TechType.StalkerTooth, 2), (TechType.SafeShallowsEgg, 1),
                (TechType.CoralChunk, 4), (TechType.CuredPeeper, 3)) == Fit.Fuelled
            && Fits(Burner, (TechType.Titanium, 3), (TechType.WiringKit, 1), (TechType.Lubricant, 1), (TechType.Melon, 1)) == Fit.Fuelled);
        Check("machines: a second lubricant could be someone's too",
            Fits(Burner, (TechType.Titanium, 3), (TechType.WiringKit, 1), (TechType.Lubricant, 2)) == Fit.Fuelled);
        Check("machines: a water maker may have water and salt in it already",
            Fits(Water, (TechType.Titanium, 3), (TechType.CopperWire, 1), (TechType.Aerogel, 1), (TechType.BigFilteredWater, 1), (TechType.Salt, 2)) == Fit.Ready);
        Check("machines: the first part tells what is missing", Fits(Water, (TechType.Aerogel, 1)) == Fit.Partly && Missing.Count == 2
            && Missing[0].Key == TechType.Titanium && Missing[0].Value == 3 && Missing[1].Key == TechType.CopperWire);
        Check("machines: one titanium could become either", Fits(Water, (TechType.Titanium, 1)) == Fit.Partly && Fits(Burner, (TechType.Titanium, 1)) == Fit.Partly);
        Check("machines: a store of titanium is a store of titanium", Fits(Water, (TechType.Titanium, 9)) == Fit.No && Fits(Burner, (TechType.Titanium, 9)) == Fit.No);
        Check("machines: fuel alone is no burner", Fits(Burner, (TechType.Melon, 5)) == Fit.No);
        Check("machines: a full locker that happens to have all parts stays a locker",
            Fits(Burner, (TechType.Titanium, 6), (TechType.WiringKit, 2), (TechType.Lubricant, 1), (TechType.Copper, 4)) == Fit.No);
        Check("machines: one titanium too many has to come out",
            Fits(Burner, (TechType.Titanium, 4), (TechType.WiringKit, 1), (TechType.Lubricant, 1)) == Fit.Crowded && Stray.Count == 1 && Stray[0].Value == 1);
        Check("machines: the wrong machine's part doesn't belong",
            Fits(Burner, (TechType.Titanium, 3), (TechType.WiringKit, 1), (TechType.Lubricant, 1), (TechType.Aerogel, 1)) == Fit.Crowded);
        bool Has(params (TechType, int)[] things)
        {
            Dictionary<TechType, int> inside = Locker(things);
            return MachineRules.HasAllParts(Burner, t => inside.TryGetValue(t, out int n) ? n : 0);
        }
        Check("machines: it runs on while all parts are there, and only then",
            Has((TechType.Titanium, 3), (TechType.WiringKit, 1), (TechType.Lubricant, 1), (TechType.Copper, 9))
            && !Has((TechType.Titanium, 2), (TechType.WiringKit, 1), (TechType.Lubricant, 1)) && !Has());
        Check("machines: without the game's list there is no machine", !MachineRules.HasAllParts(Plan(MachineKind.Burner, "", _ => true), _ => 9));
    }

    private static TechType NextFuel(params (TechType, int)[] things) => MachineRules.Fuel(Burner, Locker(things), BaseBioReactor.GetCharge);

    private static void ChoosingFuel()
    {
        Check("burner: never burns what it is made of", NextFuel((TechType.Titanium, 3), (TechType.WiringKit, 1), (TechType.Lubricant, 1)) == TechType.None);
        Check("burner: burns a second lubricant", NextFuel((TechType.Titanium, 3), (TechType.WiringKit, 1), (TechType.Lubricant, 2)) == TechType.Lubricant);
        Check("burner: burns the weakest first", NextFuel((TechType.Lubricant, 1), (TechType.Melon, 1), (TechType.AcidMushroomSpore, 3), (TechType.CreepvinePiece, 2)) == TechType.AcidMushroomSpore);
        Check("burner: leaves everything else alone", NextFuel((TechType.Lubricant, 1), (TechType.Diamond, 5), (TechType.BigFilteredWater, 1)) == TechType.None);
        Check("burner: burns nothing while someone keeps other things in it", NextFuel((TechType.Lubricant, 3), (TechType.Melon, 2), (TechType.Copper, 1)) == TechType.None
            && NextFuel((TechType.Titanium, 4), (TechType.WiringKit, 1), (TechType.Lubricant, 1), (TechType.Melon, 2)) == TechType.None);
        Check("burner: with parts missing it still knows them from fuel", NextFuel((TechType.Titanium, 1), (TechType.Lubricant, 1), (TechType.Melon, 1)) == TechType.Melon
            && MachineRules.SpareFuel(Burner, Locker((TechType.Titanium, 3), (TechType.Lubricant, 3), (TechType.Melon, 2), (TechType.Copper, 9))) == 4);
        Check("burner: every game picks the same of two alike",
            NextFuel((TechType.CreepvinePiece, 1), (TechType.AcidMushroom, 1)) == NextFuel((TechType.AcidMushroom, 1), (TechType.CreepvinePiece, 1)));
    }

    private static void Labels()
    {
        bool Reads(string text, MachineKind kind, float level) => MachineRules.ReadLabel(text, out float read) == kind && read == level;
        Check("labels: a machine's label can be read back", Reads("Burner 0", MachineKind.Burner, 0) && Reads("Burner 420", MachineKind.Burner, 420)
            && Reads("Water 0%", MachineKind.Water, 0) && Reads("Water 99%", MachineKind.Water, 99));
        Check("labels: names of players' own are no machines", new[] { null, "", "Water", "Burner", "Water 5", "Burner 5%", "My Water 5%", "Water 5% ", "Water 100%", "Burner -5", "LOCKER" }
            .All(t => Reads(t, MachineKind.None, 0)));
        // The locker's label takes capitals only (uGUI_InputField.Validate), and SubmersedVR's keyboard uses ToUpper.
        Check("labels: a label typed by hand never makes a machine", Enumerable.Range(0, 1000).All(level =>
            Reads(MachineRules.Label(MachineKind.Burner, level, true).ToUpper(), MachineKind.None, 0)
            && Reads(MachineRules.Label(MachineKind.Water, level, true).ToUpper(), MachineKind.None, 0)));
        Check("labels: a new colour from the VR keyboard leaves a machine's label alone", LabelSync.OnlyMadeBig("Burner 350", "BURNER 350")
            && LabelSync.OnlyMadeBig("Water 5%", "WATER 5%"));
        Check("labels: everything else typed on the VR keyboard counts", !LabelSync.OnlyMadeBig("Burner 350", "BURNER 351") && !LabelSync.OnlyMadeBig("Burner 350", "FOOD")
            && !LabelSync.OnlyMadeBig("Burner 350", "Burner 350") && !LabelSync.OnlyMadeBig("Locker", "LOCKER") && !LabelSync.OnlyMadeBig(null, "BURNER 5"));
        bool never = true, fits = true;
        for (float level = 0f; level <= 420f; level += 0.37f)
        {
            foreach (bool exact in new[] { true, false })
            {
                string burner = MachineRules.Label(MachineKind.Burner, level, exact);
                never &= MachineRules.ReadLabel(burner, out float read) == MachineKind.Burner && read <= level && level - read < (exact ? 1.001f : 10.001f);
                fits &= burner.Length <= 10;
                string water = MachineRules.Label(MachineKind.Water, level / 4.2f, exact);
                never &= MachineRules.ReadLabel(water, out read) == MachineKind.Water && read <= level / 4.2f && level / 4.2f - read < 1.001f;
                fits &= water.Length <= 10;
            }
        }
        Check("labels: a label never says more than there is, and hardly less", never);
        Check("labels: a label fits on the locker", fits);
    }

    private static void Names()
    {
        Check("names: what players call a locker is kept, but no machine's label", new[] { "", "KITCHEN", "BURNER", "WATER", "BURNER 5 KG", "Locker" }.All(MachineRules.IsOwnName)
            && !new[] { "Burner 350", "BURNER 350", "Water 5%", "WATER 5%" }.Any(MachineRules.IsOwnName));
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var memory = new HomeMemory();
        memory.Lockers.Put(a, "KITCHEN 2");
        memory.Lockers.Put(b, "\"A\" \\ B");
        HomeMemory back = HomeMemory.Read(memory.Write());
        Check("names: a locker's own name is still known the next evening", back.Lockers.Get(a) == "KITCHEN 2" && back.Lockers.Get(b) == "\"A\" \\ B"
            && back.Lockers.Get(Guid.NewGuid()) == null, memory.Write());
        HomeMemory old = HomeMemory.Read("{\n  \"places\": [\n    \"" + a + "\"\n  ],\n  \"cabinets\": [],\n  \"pictures\": []\n}\n");
        Check("names: a file from before that is read as ever", old.Places.Count == 1 && old.Lockers.Count == 0);
    }

    private static void Burning()
    {
        float level = 210f, cells = 0f;
        int seconds = 0;
        while (level > 0.01f && seconds < 10000)
        {
            float give = MachineRules.Burned(level, 1f, 9999f);
            level -= give;
            cells += give;
            seconds++;
        }
        Check("burner: a creepvine sample gives all it has, as fast as in a bioreactor", Math.Abs(cells - 210f) < 0.1f && Math.Abs(seconds - 252) <= 1, $"{cells} in {seconds} s");
        Check("burner: only gives what fits into the cells", MachineRules.Burned(100f, 5f, 2f) == 2f && MachineRules.Burned(100f, 5f, 0f) == 0f && MachineRules.Burned(100f, 5f, -3f) == 0f);
        Check("burner: nothing burns while time stands still", MachineRules.Burned(100f, 0f, 50f) == 0f);
    }

    private static void MakingWater()
    {
        // The locker's owner takes everything out at once, and looks come at uneven times.
        var random = new System.Random(7);
        float level = 0f, paid = 0f;
        double time = 1234.5;
        int water = 0, salt = 0;
        var salts = new HashSet<long>();
        var bottles = new HashSet<long>();
        bool twice = false;
        while (water < 20)
        {
            float step = 0.8f + (float)random.NextDouble() * 0.5f;
            time += step;
            float cost = MachineRules.WaterCost(level, step);
            paid += cost;
            level = MachineRules.WaterPaid(level, cost);
            if (!MachineRules.AtStep(level))
            {
                continue;
            }
            float at = MachineRules.NextStep(level);
            salt++;
            twice |= !salts.Add(MachineRules.Slot(time, MachineRules.SaltSlot));
            if (at == 100f)
            {
                water++;
                twice |= !bottles.Add(MachineRules.Slot(time, MachineRules.WaterSlot));
            }
            level = at == 100f ? 0f : at;
        }
        Check("water: 714 power make one bottle and two salts", salt == 40 && Math.Abs(paid / 20f - 714f) < 2f, $"{paid / 20f} for each of {water}, {salt} salts");
        Check("water: a bottle takes at least as long as in a base", time - 1234.5 >= 20 * 840 - 20, $"{(time - 1234.5) / 20:0} s");
        Check("water: two things of a kind never share an id", !twice);
        float held = MachineRules.HeldBefore(50f);
        Check("water: a finished batch waits for room and costs nothing meanwhile", MachineRules.AtStep(held) && MachineRules.NextStep(held) == 50f
            && MachineRules.Label(MachineKind.Water, held, true) == "Water 49%" && MachineRules.AtStep(MachineRules.HeldBefore(100f)) && MachineRules.NextStep(MachineRules.HeldBefore(100f)) == 100f);
        Check("water: waits below 30 percent", !MachineRules.EnoughPower(359f, 1200f) && MachineRules.EnoughPower(361f, 1200f) && !MachineRules.EnoughPower(0f, 0f));
        Check("water: nothing is made while time stands still", MachineRules.WaterCost(20f, 0f) == 0f);
    }

    private static void Ids()
    {
        Guid locker = new("0b2f54d5-94a5-43be-9b3a-2d0f0a9d3c11"), other = new("0b2f54d5-94a5-43be-9b3a-2d0f0a9d3c12");
        Guid id = MachineRules.ItemId(locker, 5, 100);
        Check("ids: two games work out the same one", id == MachineRules.ItemId(new Guid(locker.ToString()), 5, 100));
        Check("ids: another locker, kind or time gives another", new[] { id, MachineRules.ItemId(other, 5, 100), MachineRules.ItemId(locker, 6, 100), MachineRules.ItemId(locker, 5, 101) }.Distinct().Count() == 4);
        Check("ids: Nitrox doesn't take a thing for one of our messages", !HandCodec.TryDecodeEvent(id.ToByteArray(), out _, out _, out _));
    }

    private static void Hints()
    {
        string Say(MachinePlan plan, bool known, params (TechType, int)[] things) =>
            MachineRules.SetupHint(plan, Fits(plan, things), Missing, Stray, known, t => t.ToString());
        Check("hints: say what is missing", Say(Water, true, (TechType.Aerogel, 1)) == "Water maker: still missing 3 Titanium and 1 CopperWire");
        Check("hints: a list of three reads well", MachineRules.ListOf(Burner.Parts, t => t.ToString()) == "3 Titanium, 1 WiringKit and 1 Lubricant");
        Check("hints: say nothing about ordinary lockers", Say(Water, true, (TechType.Copper, 2)) == null && Say(Water, false, (TechType.Aerogel, 1)) == null);
        Check("hints: say when the blueprint is missing", Say(Water, false, (TechType.Titanium, 3), (TechType.CopperWire, 1), (TechType.Aerogel, 1)) == "Water maker: you don't know its blueprint yet");
        Check("hints: a burner says what it waits for", MachineRules.BurnerHint(0f, 0, 500f, null) == "Burner: put plants or fish in"
            && MachineRules.BurnerHint(0f, 3, 0f, null) == "Burner: waits, the ship's power is full"
            && MachineRules.BurnerHint(349.2f, 3, 500f, null) == "Burner: 350 power left, 3 more to burn");
        Check("hints: a burner says what is in the way", MachineRules.BurnerHint(0f, 3, 500f, "1 Copper") == "Burner: take out 1 Copper"
            && MachineRules.BurnerHint(12f, 3, 0f, "1 Copper") == "Burner: 12 power left, take out 1 Copper");
        (TechType, int)[] store = { (TechType.Titanium, 3), (TechType.WiringKit, 1), (TechType.Lubricant, 1), (TechType.StalkerTooth, 9) };
        Check("hints: say how to make a burner of a locker with fuel in it", Say(Burner, true, store).Contains("everything but its parts") && Say(Burner, false, store) == null);
        Check("hints: a water maker says when the next bottle comes", MachineRules.WaterHint(0f, 0, true) == "Water maker: next bottle in 14 min"
            && MachineRules.WaterHint(99f, 1, true) == "Water maker: next bottle in 1 min", MachineRules.WaterHint(0f, 0, true));
        Check("hints: a full water maker and a tired ship are told apart",
            MachineRules.WaterHint(0f, 2, false).Contains("full") && MachineRules.WaterHint(0f, 1, false).Contains("30%"));
    }

    // ---------- Whose game works ----------

    /// <summary>One player's game: whether it has HundoBuddy, and whether Nitrox lets it decide about the ship.</summary>
    private sealed class Game
    {
        public ushort Id;
        public bool Here = true, Owner, Off, Unused;
        public ShipKeeper.Claim Claim;
        public bool Works => Here && Claim is { Works: true };
    }

    /// <summary>Lets time pass, second by second. Messages take a moment. Returns the most that worked at once.</summary>
    private static int Play(Game[] games, ref float now, int seconds, List<(float at, Game from, bool owner)> mail)
    {
        int most = 0;
        for (int i = 0; i < seconds; i++)
        {
            now += 1f;
            float arrived = now;
            foreach ((float at, Game from, bool owner) letter in mail.Where(m => m.at <= arrived).ToList())
            {
                mail.Remove(letter);
                foreach (Game game in games.Where(g => g.Here && g != letter.from))
                {
                    game.Claim?.Hear(now, letter.owner, letter.from.Id);
                }
            }
            most = Math.Max(most, games.Count(g => g.Works));
            foreach (Game game in games.Where(g => g.Here && g.Claim != null))
            {
                game.Unused = game.Off && game.Claim.Rest(now);
                if (!game.Off && game.Claim.Update(now, game.Owner, game.Id))
                {
                    mail.Add((now + 0.3f, game, game.Owner));
                }
            }
            most = Math.Max(most, games.Count(g => g.Works));
        }
        return most;
    }

    private static void Keepers()
    {
        float now = 100f;
        var mail = new List<(float, Game, bool)>();
        var a = new Game { Id = 1, Owner = true, Claim = new ShipKeeper.Claim(now) };
        var b = new Game { Id = 2, Claim = new ShipKeeper.Claim(now) };
        Game[] both = { a, b };
        int most = Play(both, ref now, 60, mail);
        Check("keeper: the game that decides about the ship works, alone", most == 1 && a.Works && !b.Works);

        a.Owner = false;
        b.Owner = true;
        most = Play(both, ref now, 4, mail);
        bool pause = !a.Works && !b.Works;
        most = Math.Max(most, Play(both, ref now, 60, mail));
        Check("keeper: when a friend takes the helm their game takes over, after a pause", most == 1 && pause && b.Works);

        b.Here = false; // Dropped out. The server gives the ship to who is left.
        a.Owner = true;
        most = Play(both, ref now, 30, mail);
        Check("keeper: when a friend drops out the other goes on", most == 1 && a.Works);

        b.Here = true;
        b.Claim = new ShipKeeper.Claim(now);
        b.Owner = false;
        most = Play(both, ref now, 60, mail);
        Check("keeper: someone who joins late doesn't join in", most == 1 && a.Works && !b.Works);
    }

    private static void KeepersWithoutHundoBuddy()
    {
        float now = 100f;
        var mail = new List<(float, Game, bool)>();
        var old = new Game { Id = 1, Owner = true }; // Never says a word and never works.
        var b = new Game { Id = 2, Claim = new ShipKeeper.Claim(now) };
        var c = new Game { Id = 3, Claim = new ShipKeeper.Claim(now) };
        int most = Play(new[] { old, b, c }, ref now, 60, mail);
        Check("keeper: when the ship's game has no HundoBuddy, one other stands in", most == 1 && b.Works && !c.Works);

        old.Owner = false;
        c.Owner = true;
        most = Play(new[] { old, b, c }, ref now, 60, mail);
        Check("keeper: whoever stands in makes way for the ship's game", most == 1 && c.Works && !b.Works);

        c.Claim.Rest(now); // Has it switched off, so it doesn't even ask.
        var off = new Game { Id = 3 };
        most = Play(new[] { old, b, off }, ref now, 60, mail);
        Check("keeper: a friend who has it switched off doesn't stop you", most == 1 && b.Works);
    }

    private static void SwitchedOff()
    {
        // a worked and has everything switched off now. Does it notice whether b goes on with the machines?
        float now = 100f;
        var mail = new List<(float, Game, bool)>();
        var a = new Game { Id = 1, Owner = true, Claim = new ShipKeeper.Claim(now) };
        var b = new Game { Id = 2, Claim = new ShipKeeper.Claim(now) };
        Game[] both = { a, b };
        Play(both, ref now, 60, mail);
        a.Off = true;
        Play(both, ref now, 20, mail);
        bool early = a.Unused;
        Play(both, ref now, 300, mail);
        Check("keeper: with it switched off here, a friend's machines are left alone", !early && !a.Unused && b.Works && !a.Works);
        b.Off = true;
        Play(both, ref now, 20, mail);
        early = a.Unused || b.Unused;
        Play(both, ref now, 20, mail);
        Check("keeper: switched off in every game, old labels can go", !early && a.Unused && b.Unused && !a.Works && !b.Works);
        a.Off = false;
        Play(both, ref now, 5, mail);
        bool pause = !a.Works;
        Play(both, ref now, 30, mail);
        Check("keeper: switched on again it starts after the usual pause", pause && a.Works && !a.Unused && !b.Unused);
    }

    private static void KeepersInAnyOrder()
    {
        var random = new System.Random(3);
        int most = 0;
        bool someone = true;
        for (int round = 0; round < 60; round++)
        {
            float now = 0f;
            var mail = new List<(float, Game, bool)>();
            Game[] games = Enumerable.Range(1, 3).Select(i => new Game { Id = (ushort)i, Claim = new ShipKeeper.Claim(0f) }).ToArray();
            for (int change = 0; change < 12; change++)
            {
                int owner = random.Next(4); // Sometimes nobody.
                for (int i = 0; i < 3; i++)
                {
                    games[i].Owner = i == owner;
                    bool here = random.Next(4) > 0;
                    if (here && !games[i].Here)
                    {
                        games[i].Claim = new ShipKeeper.Claim(now); // Rejoined.
                    }
                    games[i].Here = here;
                }
                most = Math.Max(most, Play(games, ref now, random.Next(1, 40), mail));
            }
            Play(games, ref now, 60, mail);
            someone &= games.Count(g => g.Works) == (games.Any(g => g.Here) ? 1 : 0);
        }
        Check("keeper: never two at once, whoever comes, goes or takes the helm", most == 1, $"{most} at once");
        Check("keeper: in the end there is always one", someone);
    }

    // ---------- What the lockers look like ----------

    private static void FrontsShow()
    {
        bool cold = true, burns = true, flickers = false;
        for (float now = 0f; now < 60f; now += 0.07f)
        {
            cold &= MachineRules.Glow(0f, now) == 0f;
            float glow = MachineRules.Glow(300f, now), low = MachineRules.Glow(2f, now);
            burns &= glow is > 0.65f and < 1.05f && low is > 0.25f and < 0.7f;
            flickers |= Math.Abs(glow - MachineRules.Glow(300f, now + 0.2f)) > 0.03f;
        }
        Check("fronts: a cold burner is dark", cold);
        Check("fronts: one that burns glows and flickers, and weaker when the fire dies", burns && flickers);
        Check("fronts: the tube shows the label's percent", MachineRules.Filled(0f) == 0f && MachineRules.Filled(37f) == 0.37f && MachineRules.Filled(100f) == 1f && MachineRules.Filled(140f) == 1f);
        // What a front shows in the other game comes from the label alone.
        Check("fronts: a friend's game reads the same from the label", MachineRules.ReadLabel(MachineRules.Label(MachineKind.Water, 37.2f, true), out float level) == MachineKind.Water
            && Math.Abs(MachineRules.Filled(level) - 0.37f) < 0.011f);
    }

    private static void FrontsFit()
    {
        ModelFile file = ModelFile.Read(ModelStock.Load(Figures.Model));
        ModelFile.Node Node(string name) => file.Nodes.Single(node => node.Name == name);
        ModelFile.Shape Shape(string name) => file.Shapes[Node(name).Shape];
        Check("fronts: coals and water hang on their machine", file.Nodes[Node("Embers").Parent].Name == "Burner" && file.Nodes[Node("Level").Parent].Name == "Water");
        // Measured on the game's door, in its own axes. x is to the left of who stands before it.
        bool on = true, free = true, handle = true;
        float furthest = 0f, deepest = 0f;
        foreach (string name in new[] { "Burner", "Water", "Embers" })
        {
            foreach (Vector3 p in Shape(name).Places)
            {
                on &= p.x is > -0.365f and < 0.383f && p.y is > -0.690f and < 0.704f;
                free &= !(p.x is > -0.262f and < 0.250f && p.y is > -0.075f and < 0.135f);
                handle &= !(p.x < -0.295f && p.y is > -0.07f and < 0.17f);
                furthest = Math.Max(furthest, p.z);
                deepest = Math.Min(deepest, p.z);
            }
        }
        Check("fronts: they stay on the door", on && furthest < 0.15f, $"{furthest * 1000f:0} mm out");
        Check("fronts: and don't come out at its back, which is 40 mm further", deepest > -0.03f, $"{-deepest * 1000f:0} mm in");
        Check("fronts: label and colour buttons stay free", free);
        Check("fronts: so does the handle", handle);
        ModelFile.Node water = Node("Level");
        ModelFile.Shape column = Shape("Level");
        float foot = water.Place.y, top = foot + water.Size.y;
        Check("fronts: the water is one high and stands on its foot", Math.Abs(column.Low.y) < 1e-4f && Math.Abs(column.Size.y - 1f) < 1e-3f);
        Check("fronts: a full tube is a full tube", water.Size.y > 1f && Shape("Water").Places.Any(p => Math.Abs(p.x - water.Place.x) < 0.03f && p.y > top - 0.02f && p.y < top + 0.05f));
        // On the shut door the front's own axes are those of the locker, and it lies on the door's face.
        Vector3 At(Vector3 p) => LockerDoor.Place + LockerDoor.Turn * (LockerDoor.FrontPlace + LockerDoor.FrontTurn * p);
        Check("fronts: on the shut door they stand upright on its face", Vector3.Distance(At(Vector3.zero), new Vector3(0f, 0f, LockerDoor.Face)) < 1e-4f
            && Vector3.Distance(At(new Vector3(0.1f, 0.2f, 0.3f)), new Vector3(0.1f, 0.2f, LockerDoor.Face + 0.3f)) < 1e-4f);
    }
}
