using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>The ship's stores: the rules, the worker that moves things, and two players who move them at the same time.</summary>
internal static class StoreNetTests
{
    private static int _times = 1;

    public static void Run() => Run(1);

    /// <param name="times">How many times as many rounds of two players.</param>
    public static void Run(int times)
    {
        _times = times;
        WireTests.LoadNitrox();
        Kinds();
        Few();
        Labels();
        WhereItGoes();
        WhatStays();
        Words();
        TakingOne();
        TakingMany();
        Putting();
        PuttingAllAway();
        TakingBack();
        Fetching();
        UsingUp();
        Machines();
        Limits();
        PuttingRight();
        Discovering();
        Memory();
        Members();
        CrossingRule();
        TwoGames();
    }

    // ---------- Rules ----------

    private static void Kinds()
    {
        StoreKind Of(TechType type, ThingTraits its) => StockRules.KindOf(type, its);
        var none = new ThingTraits();
        Check("stores: ores are raw, also what can be made", Of(TechType.Titanium, new() { Group = TechGroup.Resources }) == StoreKind.Raw
            && Of(TechType.CreepvineSeedCluster, new() { IsPlant = true }) == StoreKind.Raw);
        Check("stores: batteries and cells are power, wiring kits are parts",
            Of(TechType.Battery, new() { Group = TechGroup.Resources, IsWearable = true }) == StoreKind.Power
            && Of(TechType.PrecursorIonPowerCell, new() { Group = TechGroup.Resources }) == StoreKind.Power
            && Of(TechType.WiringKit, new() { Group = TechGroup.Resources }) == StoreKind.Parts);
        Check("stores: a living fish is life, a cooked one is food", Of(TechType.Peeper, new() { IsAlive = true, IsEatable = true }) == StoreKind.Life
            && Of(TechType.CookedPeeper, new() { Group = TechGroup.Survival, IsEatable = true }) == StoreKind.Food);
        Check("stores: eggs and seeds are life, a melon is food", Of(TechType.StalkerEgg, new() { IsAlive = true }) == StoreKind.Life
            && Of(TechType.MelonSeed, new() { IsPlant = true }) == StoreKind.Life
            && Of(TechType.Melon, new() { IsPlant = true, IsEatable = true }) == StoreKind.Food);
        Check("stores: tools, upgrades, fins and first aid kits are tools", Of(TechType.Knife, new() { Group = TechGroup.Personal, IsWearable = true }) == StoreKind.Tools
            && Of(TechType.CyclopsShieldModule, new() { Group = TechGroup.Cyclops }) == StoreKind.Tools && Of(TechType.UltraGlideFins, new() { IsWearable = true }) == StoreKind.Tools
            && Of(TechType.FirstAidKit, new() { Group = TechGroup.Personal, IsEatable = true }) == StoreKind.Tools
            && Of(TechType.Seaglide, new() { Group = TechGroup.Machines, IsWearable = true }) == StoreKind.Tools);
        Check("stores: beacons, posters and carry-alls are for building", Of(TechType.Beacon, new() { Group = TechGroup.Machines, IsWearable = true }) == StoreKind.Build
            && Of(TechType.PosterAurora, new() { IsPlaced = true, IsWearable = true }) == StoreKind.Build && Of(TechType.LuggageBag, none) == StoreKind.Build);
        Check("stores: a tablet is none of these", Of(TechType.PrecursorKey_White, none) == StoreKind.Other);

        var rows = new List<StockRow>
        {
            new() { Type = TechType.Lead, Name = "Lead", Kind = StoreKind.Raw }, new() { Type = TechType.Peeper, Name = "Peeper", Kind = StoreKind.Life },
            new() { Type = TechType.Copper, Name = "copper ore", Kind = StoreKind.Raw }, new() { Type = TechType.Battery, Name = "Battery", Kind = StoreKind.Power },
        };
        rows.Sort(StockRules.Compare);
        Check("stores: listed by kind and then by name", string.Join(",", rows.Select(r => r.Name)) == "copper ore,Lead,Battery,Peeper");
        Check("stores: under All there is everything", rows.All(r => StockRules.IsIn(r, StoreKind.All)) && rows.Count(r => StockRules.IsIn(r, StoreKind.Raw)) == 2);
    }

    private static void Few()
    {
        var have = new Dictionary<TechType, int> { [TechType.FilteredWater] = 1, [TechType.BigFilteredWater] = 2, [TechType.CuredPeeper] = 1, [TechType.CuredEyeye] = 1 };
        int Count(TechType type) => have.TryGetValue(type, out int n) ? n : 0;
        Check("stores: all sorts of water count together", !StockRules.IsFew(StockRules.NeedOf(TechType.DisinfectedWater), Count));
        Check("stores: two cured fish are few", StockRules.IsFew(StockRules.NeedOf(TechType.CuredOculus), Count));
        Check("stores: ten titanium are enough, nine aren't", StockRules.IsFew(StockRules.NeedOf(TechType.Titanium), _ => 9) && !StockRules.IsFew(StockRules.NeedOf(TechType.Titanium), _ => 10));
        Check("stores: nobody runs out of salt", StockRules.NeedOf(TechType.Salt) == null);
        Check("stores: nothing is needed twice", StockRules.Needs.SelectMany(n => n.Types).Distinct().Count() == StockRules.Needs.Sum(n => n.Types.Length)
            && StockRules.Needs.All(n => n.Shown == TechType.None || Array.IndexOf(n.Types, n.Shown) >= 0));
        TechType[] cured = Enum.GetValues(typeof(TechType)).Cast<TechType>().Where(t => t.ToString().StartsWith("Cured")).Distinct().ToArray();
        Check("stores: every cured fish of the game is known", cured.All(t => Array.IndexOf(StockRules.Cured, t) >= 0), string.Join(" ", cured.Except(StockRules.Cured)));
    }

    private static void Labels()
    {
        bool Names(string label, string thing) => StockRules.Names(StockRules.WordsOf(label), StockRules.WordsOf(thing));
        bool Kind(string label, StoreKind kind) => (StockRules.KindsIn(StockRules.WordsOf(label)) & 1 << (int)kind) != 0;
        Check("stores: a label names a thing", Names("TITANIUM", "Titanium") && Names("COPPER", "Copper Ore") && Names("WATER 2", "Filtered Water")
            && Names("TITANIUM + LEAD", "Lead") && Names("Batteries", "batteries"));
        Check("stores: or something else", !Names("COPPER", "Lead") && !Names("LOCKER 2", "Lead") && !Names("", "Lead") && !Names(null, "Lead"));
        Check("stores: a label names a kind", Kind("RAW", StoreKind.Raw) && Kind("METALS", StoreKind.Raw) && Kind("FISH & EGGS", StoreKind.Life)
            && Kind("BATTERIES", StoreKind.Power) && Kind("TOOLS", StoreKind.Tools) && !Kind("TOOLS", StoreKind.Raw) && !Kind(null, StoreKind.Raw));
        Check("stores: a label that says nothing is none", StockRules.WordsOf("LOCKER 12") == null && StockRules.WordsOf(" - ") == null && StockRules.WordsOf("MISC STUFF") == null);
        Check("stores: private lockers and mailboxes", StockRules.IsPrivate("PRIVATE") && StockRules.IsPrivate("  Private: letters") && StockRules.IsPrivate("MAILBOX")
            && !StockRules.IsPrivate("NOT PRIVATE") && !StockRules.IsPrivate(null) && !StockRules.IsPrivate("METAL"));
    }

    private static void WhereItGoes()
    {
        const int Raw = 1 << (int)StoreKind.Raw, Food = 1 << (int)StoreKind.Food;
        long[] order =
        {
            StockRules.Suits(true, 0, StoreKind.Raw, true, 0, 0, 1),
            StockRules.Suits(false, Raw, StoreKind.Raw, true, 0, 0, 1),
            StockRules.Suits(false, 0, StoreKind.Raw, false, 9, 9, 1),
            StockRules.Suits(false, 0, StoreKind.Raw, true, 2, 9, 1), // Named after somebody, for example.
            StockRules.Suits(false, 0, StoreKind.Raw, false, 0, 9, 1),
            StockRules.Suits(false, 0, StoreKind.Raw, false, 0, 1, 40),
            StockRules.Suits(false, 0, StoreKind.Raw, false, 0, 0, 40),
            StockRules.Suits(false, 0, StoreKind.Raw, false, 0, 0, 3),
            StockRules.Suits(false, Food, StoreKind.Raw, true, 5, 5, 2),
        };
        Check("stores: the label comes first, then the same, then the same kind, then the emptiest, and a wrong label last",
            Enumerable.Range(1, order.Length - 1).All(i => order[i] < order[i - 1]), string.Join(" ", order));

        var game = new Alone();
        SimShelf metals = game.Locker(30, "METALS"), some = game.Locker(30, null, (TechType.Lead, 3)), empty = game.Locker(48, null), food = game.Locker(30, "FOOD");
        Check("stores: lead goes to METALS although there is some elsewhere", game.Worker.Best(TechType.Lead, null) == metals);
        metals.Constructed = false;
        Check("stores: and to the other lead while that is taken apart", game.Worker.Best(TechType.Lead, null) == some);
        Check("stores: something new goes to the emptiest", game.Worker.Best(TechType.WiringKit, null) == empty);
        empty.Constructed = some.Constructed = false;
        Check("stores: rather among the food than back into the bag", game.Worker.Best(TechType.Lead, null) == food);
    }

    private static void WhatStays()
    {
        var bag = new List<Piece>();
        void Add(TechType type, int count, float worth = 0f, bool inUse = false, bool isTool = false)
        {
            for (int i = 0; i < count; i++)
            {
                bag.Add(new Piece { Thing = new object(), Type = type, Worth = worth + i, InUse = inUse, IsTool = isTool, Order = (ulong)bag.Count });
            }
        }
        Add(TechType.Titanium, 5);
        Add(TechType.Knife, 1, isTool: true);
        Add(TechType.FirstAidKit, 3);
        Add(TechType.FilteredWater, 4, 20f);
        Add(TechType.CookedPeeper, 3, -30f); // Rotten.
        Add(TechType.CuredPeeper, 3, 10f);
        Add(TechType.Battery, 5, 10f);
        Add(TechType.PowerCell, 1, 200f);
        Add(TechType.Beacon, 1, inUse: true);
        Add(TechType.Salt, 2);
        StockRules.LeaveWhatStays(bag, SimWorld.Kind, type => type == TechType.Salt);
        int Left(TechType type) => bag.Count(p => p.Type == type);
        Check("stores: what goes from a full bag", Left(TechType.Titanium) == 5 && Left(TechType.FilteredWater) == 2 && Left(TechType.CookedPeeper) == 3
            && Left(TechType.CuredPeeper) == 1 && Left(TechType.Battery) == 3 && bag.Count == 14, string.Join(" ", bag.GroupBy(p => p.Type).Select(g => $"{g.Key}:{g.Count()}")));
        Check("stores: the fullest batteries and the best food stay", bag.Where(p => p.Type == TechType.Battery).All(p => p.Worth <= 12f)
            && bag.Single(p => p.Type == TechType.CuredPeeper).Worth == 10f);
        Check("stores: one kind after the other, the worst first", bag.Select(p => p.Type).Distinct().Count() == 1 + Enumerable.Range(1, bag.Count - 1).Count(i => bag[i].Type != bag[i - 1].Type)
            && bag.Where(p => p.Type == TechType.Battery).Select(p => p.Worth).SequenceEqual(new[] { 10f, 11f, 12f }));
    }

    private static void Words()
    {
        string Say(OrderKind kind, int wanted, int moved, StopWhy why, string name = null, int stays = 0, int gone = 0) =>
            StockRules.Say(new StoreOrder { Kind = kind, Wanted = wanted, Moved = moved, Why = why, Stays = stays, Short = gone }, name);
        Check("stores: words for taking", Say(OrderKind.Take, 5, 5, StopWhy.None, "Titanium") == "Took 5 Titanium" && Say(OrderKind.Take, 5, 3, StopWhy.NoMore, "Titanium") == "Took 3, that was all"
            && Say(OrderKind.Take, 5, 0, StopWhy.BagFull) == "Your bag is full" && Say(OrderKind.Take, 5, 0, StopWhy.NoMore) == "There is none left");
        Check("stores: words for putting away", Say(OrderKind.PutAll, 31, 31, StopWhy.None, stays: 6) == "31 away, 6 stay with you" && Say(OrderKind.PutAll, 0, 0, StopWhy.None, stays: 6) == "Nothing to put away"
            && Say(OrderKind.PutAll, 9, 0, StopWhy.StoresFull) == "Lockers are full" && Say(OrderKind.Put, 2, 2, StopWhy.None, "Lead") == "Put away 2 Lead");
        Check("stores: words for parts and for taking back", Say(OrderKind.Fetch, 0, 0, StopWhy.None) == "You have all parts" && Say(OrderKind.Fetch, 7, 5, StopWhy.NoMore, gone: 2) == "Got 5, 2 not aboard"
            && Say(OrderKind.Undo, 31, 31, StopWhy.None) == "31 back in your bag");
        int longest = 0;
        string worst = "";
        foreach (OrderKind kind in Enum.GetValues(typeof(OrderKind)))
        {
            foreach (StopWhy why in Enum.GetValues(typeof(StopWhy)))
            {
                foreach (int n in new[] { 0, 1, 48 })
                {
                    string text = Say(kind, 48, n, why, "Cyclops Thermal Reactor Module", 48, 48);
                    if (text.Length > longest)
                    {
                        longest = text.Length;
                        worst = text;
                    }
                }
            }
        }
        Check("stores: nothing it says is longer than 30 letters", longest is > 10 and <= 30, $"{longest}: {worst}");
        Check("stores: how full it is", StockRules.FillText(0.644f) == "Stores 64% full" && StockRules.FillText(0.92f) == "Nearly full: 92%"
            && StockRules.FillText(0.999f) == "Nearly full: 99%" && StockRules.FillText(1f) == "Lockers are full");
    }

    // ---------- The worker, with one player ----------

    private static void TakingOne()
    {
        var game = new Alone();
        SimShelf a = game.Locker(30, null, (TechType.Battery, 4));
        for (int i = 0; i < 4; i++)
        {
            a.Things[i].Worth = 10f * (i + 1);
        }
        StoreOrder order = game.Worker.Take(TechType.Battery, 1);
        Check("stores: a single thing is there at once", order.IsDone && order.Moved == 1 && game.Bag.Things.Count == 1 && order.Text == "Took 1 Battery", order.Text);
        Check("stores: and it is the fullest one", game.Bag.Things[0].Worth == 40f);
        Check("stores: none left says so", game.Worker.Take(TechType.Lead, 1).Text == "There is none left");
    }

    private static void TakingMany()
    {
        var game = new Alone(bag: 12);
        game.Locker(30, null, (TechType.Titanium, 9));
        game.Locker(30, "PRIVATE", (TechType.Titanium, 9)).Use = StoreUse.Private;
        game.Locker(30, null, (TechType.Titanium, 9)).Use = StoreUse.Vehicle;
        game.Locker(9, null, (TechType.Titanium, 2)).Use = StoreUse.CarryAll;
        StoreOrder order = game.Worker.Take(TechType.Titanium, 5);
        int first = order.Moved;
        float seconds = game.Until(order);
        Check("stores: five come one after another", first == 1 && order.Moved == 5 && seconds is > 0.2f and < 0.4f, $"{seconds:F2} s");
        order = game.Worker.Take(TechType.Titanium, 0);
        game.Until(order);
        Check("stores: all of them, but not the private ones and those in the vehicle", order.Wanted == 6 && order.Moved == 6 && order.Why == StopWhy.None
            && game.Shelves.Sum(s => s.Things.Count) == 18, $"{order.Text}");
        game.Locker(30, null, (TechType.Titanium, 9));
        order = game.Worker.Take(TechType.Titanium, 5);
        game.Until(order);
        Check("stores: a full bag stops it", order.Moved == 1 && order.Text == "Took 1, your bag is full", order.Text);

        game = new Alone();
        SimShelf shelf = game.Locker(30, null, (TechType.Titanium, 9));
        order = game.Worker.Take(TechType.Titanium, 9);
        game.Pass(0.2f);
        shelf.Things.Clear(); // A friend took the rest.
        shelf.IsStale = true;
        game.Until(order);
        Check("stores: a friend who is faster", order.Moved is > 1 and < 6 && order.Why == StopWhy.NoMore && order.Text == $"Took {order.Moved}, that was all", order.Text);
    }

    private static void Putting()
    {
        var game = new Alone();
        SimShelf locker = game.Locker(3, null);
        List<SimThing> put = game.Give((TechType.Battery, 5));
        for (int i = 0; i < 5; i++)
        {
            put[i].Worth = 10f * i;
        }
        put[0].InUse = true;
        StoreOrder order = game.Worker.Put(TechType.Battery, 2);
        game.Until(order);
        Check("stores: the emptiest batteries that aren't in use go first", order.Moved == 2 && locker.Things.Select(t => t.Worth).SequenceEqual(new[] { 10f, 20f }));
        order = game.Worker.Put(TechType.Battery, 0);
        game.Until(order);
        Check("stores: what doesn't fit stays in the bag", order.Moved == 1 && game.Bag.Things.Count == 2 && order.Text == "1 away, lockers are full", order.Text);
        Check("stores: nothing there to put away", game.Worker.Put(TechType.Lead, 0).Text == "None in your bag");

        game = new Alone();
        game.Locker(9, null).Use = StoreUse.CarryAll;
        game.Give((TechType.Lead, 1));
        Check("stores: an empty carry-all stays empty", game.Worker.Put(TechType.Lead, 0).Text == "Lockers are full");
        game.Locker(9, null, (TechType.Salt, 1)).Use = StoreUse.CarryAll;
        Check("stores: one with things in it can take more", game.Worker.Put(TechType.Lead, 0).Moved == 1);
    }

    private static void PuttingAllAway()
    {
        var game = new Alone();
        SimShelf raw = game.Locker(30, "RAW"), parts = game.Locker(30, null, (TechType.WiringKit, 1)), empty = game.Locker(48, null);
        game.Give((TechType.Titanium, 20), (TechType.CopperWire, 4), (TechType.FilteredWater, 3), (TechType.Knife, 1), (TechType.CookedPeeper, 2));
        StoreOrder order = game.Worker.PutAllAway();
        float seconds = game.Until(order);
        Check("stores: a bag of 25 is put away in under two seconds", order.Moved == 25 && seconds < 2f && order.Text == "25 away, 5 stay with you", $"{seconds:F2} s, {order.Text}");
        Check("stores: everything is where it belongs", raw.Count(TechType.Titanium) == 20 && parts.Count(TechType.CopperWire) == 4 && empty.Count(TechType.FilteredWater) == 1);
        Check("stores: a second time there is nothing to do", game.Worker.PutAllAway().Text == "Nothing to put away");

        game = new Alone();
        game.Locker(30, null, (TechType.Lead, 2));
        game.Give((TechType.Titanium, 25));
        order = game.Worker.PutAllAway();
        game.Pass(0.3f);
        StoreOrder take = game.Worker.Take(TechType.Lead, 1);
        game.Pass(0.1f);
        Check("stores: taking one doesn't wait for the whole bag", take.IsDone && take.Moved == 1 && !order.IsDone);
        game.World.IsAboard = false;
        game.Pass(0.1f);
        Check("stores: it stops when you leave the ship", order.IsDone && order.Why == StopWhy.Left && game.Bag.Things.Count == 25 + 1 - order.Moved, order.Text);

        game = new Alone();
        game.Locker(10, null);
        game.Give((TechType.Titanium, 25));
        order = game.Worker.PutAllAway();
        game.Until(order);
        Check("stores: full lockers say so", order.Moved == 10 && order.Text == "10 away, lockers are full", order.Text);

        game = new Alone();
        game.Locker(48, null);
        List<SimThing> bag = game.Give((TechType.Titanium, 12), (TechType.Beacon, 2));
        order = game.Worker.PutAllAway();
        game.Pass(0.3f);
        bag[12].InUse = true; // You took it in your hand meanwhile.
        game.Until(order);
        Check("stores: what you take in your hand while the bag is put away stays there", order.Moved == 13 && game.Bag.Things.Single() == bag[12]
            && order.Text == "13 away, 1 stay with you", order.Text);
    }

    private static void TakingBack()
    {
        var game = new Alone();
        SimShelf locker = game.Locker(48, null);
        game.Give((TechType.Titanium, 12), (TechType.Lead, 3));
        game.Until(game.Worker.PutAllAway());
        int could = game.Worker.CanUndo;
        game.Until(game.Worker.Take(TechType.Lead, 1));
        locker.Things.Remove(locker.Things.First(t => t.Type == TechType.Titanium)); // The friend's.
        locker.IsStale = true;
        StoreOrder order = game.Worker.Undo();
        game.Until(order);
        Check("stores: undo brings back what is still there", could == 15 && order.Moved == 13 && order.Short == 1 && locker.Things.Count == 0 && game.Bag.Things.Count == 14
            && order.Text == "13 back, 1 gone", order.Text);
        Check("stores: only once", game.Worker.CanUndo == 0 && game.Worker.Undo().Text == "Nothing to undo");

        game.Until(game.Worker.PutAllAway());
        game.Pass(59f);
        bool still = game.Worker.CanUndo > 0;
        game.Pass(2f);
        Check("stores: for a minute", still && game.Worker.CanUndo == 0);

        order = game.Worker.Put(TechType.Titanium, 0);
        game = new Alone();
        game.Locker(48, null);
        game.Give((TechType.Titanium, 30));
        StoreOrder all = game.Worker.PutAllAway();
        game.Pass(0.5f);
        game.Until(game.Worker.Undo());
        Check("stores: undo in the middle stops it and brings all of it back", all.IsDone && all.Why == StopWhy.Stopped && all.Moved > 3 && game.Bag.Things.Count == 30);
    }

    private static void Fetching()
    {
        KeyValuePair<TechType, int> Part(TechType type, int n) => new(type, n);
        var game = new Alone();
        game.Locker(48, null, (TechType.Titanium, 9), (TechType.Lead, 1));
        game.Give((TechType.Titanium, 2));
        StoreOrder order = game.Worker.Fetch(new[] { Part(TechType.Titanium, 3), Part(TechType.Lead, 2), Part(TechType.Titanium, 3) });
        game.Until(order);
        Check("stores: fetches only what is missing, for both recipes", order.Wanted == 6 && order.Moved == 5 && order.Short == 1
            && game.Bag.Count(TechType.Titanium) == 6 && order.Text == "Got 5, 1 not aboard", order.Text);
        Check("stores: nothing missing", game.Worker.Fetch(new[] { Part(TechType.Titanium, 6) }).Text == "You have all parts");
    }

    private static void UsingUp()
    {
        var game = new Alone();
        SimShelf one = game.Locker(9, null), two = game.Locker(9, null);
        foreach ((SimShelf where, float charge) in new[] { (one, 80f), (two, 5f), (one, 40f), (two, 100f) })
        {
            where.Add(new SimThing { Type = TechType.Battery, Worth = charge });
        }
        Shelf[] from = { game.Worker.UseUp(TechType.Battery), game.Worker.UseUp(TechType.Battery), game.Worker.UseUp(TechType.Battery) };
        Check("stores: crafting uses the emptiest battery first, in whichever locker it is", from.SequenceEqual(new[] { two, one, one })
            && two.Things.Single().Worth == 100f && one.Things.Count == 0);
        Check("stores: and says so when there is no more", game.Worker.UseUp(TechType.Lead) == null
            && game.Worker.UseUp(TechType.Battery) == two && game.Worker.UseUp(TechType.Battery) == null);
        two.Add(new SimThing { Type = TechType.Battery });
        game.Pass(0.1f);
        Check("stores: and finds what was put in after that", game.Worker.UseUp(TechType.Battery) == two && game.Bag.Things.Count == 0);

        // The same lockers in two games, before either has heard of the other.
        HashSet<Guid>[] Both(int things, int each)
        {
            Guid[] ids = Enumerable.Range(0, things).Select(_ => Guid.NewGuid()).ToArray();
            return new[] { 0, 1 }.Select(player =>
            {
                var world = new Alone();
                world.World.Before = player;
                SimShelf[] lockers = { world.Locker(9, null), world.Locker(9, null) };
                for (int i = 0; i < things; i++)
                {
                    lockers[i % 2].Add(new SimThing { Id = ids[i], Type = TechType.Titanium });
                }
                for (int i = 0; i < each; i++)
                {
                    world.Worker.UseUp(TechType.Titanium);
                }
                return new HashSet<Guid>(ids.Where(id => !lockers.Any(l => l.Things.Any(t => t.Id == id))));
            }).ToArray();
        }
        HashSet<Guid>[] enough = Both(6, 3), few = Both(5, 3), last = Both(1, 1);
        Check("stores: two who craft at once use different things while there are enough", enough[0].Count == 3 && enough[1].Count == 3 && !enough[0].Overlaps(enough[1])
            && few[0].Intersect(few[1]).Count() == 1 && last[0].SetEquals(last[1]));

        game = new Alone();
        game.Locker(9, "Private", (TechType.Lead, 1));
        SimShelf open = game.Locker(9, null, (TechType.Lead, 1)), carried = game.Locker(9, null, (TechType.Lead, 1));
        game.Shelves.First().Use = StoreUse.Private;
        game.Locker(9, null, (TechType.Lead, 1)).Use = StoreUse.Vehicle;
        game.Locker(9, null, (TechType.Lead, 1)).Use = StoreUse.Machine;
        game.Locker(9, null, (TechType.Lead, 1)).Constructed = false;
        carried.Use = StoreUse.CarryAll;
        from = new[] { game.Worker.UseUp(TechType.Lead), game.Worker.UseUp(TechType.Lead), game.Worker.UseUp(TechType.Lead) };
        Check("stores: crafting leaves private lockers, vehicles, machines and unfinished lockers alone", from.Contains(open) && from.Contains(carried) && from[2] == null
            && game.Shelves.Count(s => s.Things.Count == 1) == 4);
        game = new Alone();
        open = game.Locker(9, null, (TechType.Lead, 1));
        game.World.IsAboard = false;
        Check("stores: crafting uses nothing once you have left", game.Worker.UseUp(TechType.Lead) == null && open.Things.Count == 1);
        game = new Alone();
        open = game.Locker(9, null, (TechType.Lead, 3));
        open.Things[0].IsUnknown = open.Things[2].IsUnknown = true;
        Check("stores: crafting passes over what can't be used", game.Worker.UseUp(TechType.Lead) == open && open.Things.Count == 2 && open.Things.All(t => t.IsUnknown)
            && game.Worker.UseUp(TechType.Lead) == null);

        // One lead too many for a machine. It is to be used, and then exactly the parts of one would be left.
        (Alone Game, SimShelf Wall) NearMachine(int bag, bool hasOther)
        {
            var near = new Alone(bag);
            SimShelf wall = near.Locker(9, null, (TechType.Titanium, 3), (TechType.WiringKit, 1), (TechType.Lubricant, 1), (TechType.Lead, 1));
            wall.CanBeMachine = true;
            if (hasOther)
            {
                near.Locker(9, null);
            }
            return (near, wall);
        }
        (Alone Game, SimShelf Wall) near = NearMachine(48, true);
        int parts = near.Wall.Things.Count;
        Shelf used = near.Game.Worker.UseUp(TechType.Lead);
        Check("stores: crafting makes no machine of a locker, a part of it moves to another one", used == near.Wall && !SimWorld.IsReady(near.Wall)
            && near.Game.World.Accidents == 0 && near.Game.Shelves.Sum(s => s.Things.Count) == parts - 1 && near.Game.Bag.Things.Count == 0);
        near = NearMachine(48, false);
        used = near.Game.Worker.UseUp(TechType.Lead);
        Check("stores: or into the bag", used == near.Wall && !SimWorld.IsReady(near.Wall) && near.Game.Bag.Things.Count == 1 && near.Wall.Things.Count == parts - 2);
        near = NearMachine(0, false);
        used = near.Game.Worker.UseUp(TechType.Lead);
        Check("stores: with everything full, what was counted is still used", used == near.Wall && near.Wall.Things.Count == parts - 1);
        near = NearMachine(0, false);
        near.Game.Locker(1, null, (TechType.Lead, 1));
        used = near.Game.Worker.UseUp(TechType.Lead);
        Check("stores: but one from another locker goes first", used != near.Wall && used != null && near.Wall.Things.Count == parts && near.Game.World.Accidents == 0);
    }

    private static void Machines()
    {
        // The parts of a burner, and one lead.
        var game = new Alone();
        SimShelf wall = game.Locker(30, null, (TechType.Titanium, 3), (TechType.WiringKit, 1), (TechType.Lubricant, 1), (TechType.Lead, 1));
        wall.CanBeMachine = true;
        SimShelf other = game.Locker(30, null);
        StoreOrder order = game.Worker.Take(TechType.Lead, 1);
        Check("stores: taking the last other thing doesn't leave a burner", order.Moved == 1 && other.Things.Count == 1 && !SimWorld.IsReady(wall), $"{other.Things.Count} moved over");

        game = new Alone();
        wall = game.Locker(30, null, (TechType.Titanium, 3), (TechType.WiringKit, 1), (TechType.Lubricant, 1), (TechType.Lead, 1));
        wall.CanBeMachine = true;
        order = game.Worker.Take(TechType.Lead, 1);
        Check("stores: without another locker it is left to a hand", order.Moved == 0 && order.Text == "Take that out by hand", order.Text);

        game = new Alone();
        wall = game.Locker(30, null, (TechType.Titanium, 3), (TechType.WiringKit, 1));
        wall.CanBeMachine = true;
        game.Give((TechType.Lubricant, 1));
        Check("stores: the last part of a burner doesn't go in", game.Worker.Put(TechType.Lubricant, 1).Text == "Lockers are full" && game.Bag.Things.Count == 1);
        other = game.Locker(30, null);
        Check("stores: but into another locker", game.Worker.Put(TechType.Lubricant, 1).Moved == 1 && other.Things.Count == 1);

        // A whole bag of parts, in any order, into empty wall lockers.
        var random = new Random(5);
        int made = 0;
        for (int round = 0; round < 300; round++)
        {
            game = new Alone();
            for (int i = 0; i < 3; i++)
            {
                game.Locker(30, null).CanBeMachine = true;
            }
            TechType[] parts = { TechType.Titanium, TechType.WiringKit, TechType.Lubricant, TechType.CopperWire, TechType.Aerogel };
            game.Give(Enumerable.Range(0, random.Next(3, 14)).Select(_ => (parts[random.Next(parts.Length)], 1)).ToArray());
            for (int i = 0; i < 12; i++)
            {
                game.Until(random.Next(2) == 0 ? game.Worker.PutAllAway() : game.Worker.Take(parts[random.Next(parts.Length)], random.Next(1, 4)));
            }
            made += game.World.Accidents;
        }
        Check("stores: no order ever makes a machine", made == 0, $"{made}");
    }

    private static void Limits()
    {
        var game = new Alone();
        game.Locker(48, null, (TechType.Titanium, 40));
        game.World.WouldShare = false;
        StoreOrder order = game.Worker.Take(TechType.Titanium, 3);
        game.Pass(2f);
        bool waits = !order.IsDone;
        game.Pass(2f);
        Check("stores: waits a moment while nothing can be shared, then gives up", waits && order.IsDone && order.Moved == 0 && order.Text == "Try again in a moment", order.Text);
        game.World.WouldShare = true;
        StoreOrder[] many = Enumerable.Range(0, 20).Select(_ => game.Worker.Take(TechType.Titanium, 2)).ToArray();
        game.Pass(5f);
        Check("stores: twenty presses at once are no trouble", many.All(o => o.IsDone) && many.Sum(o => o.Moved) == game.Bag.Things.Count && many.Any(o => o.Why == StopWhy.NotNow));
        var done = new List<StoreOrder>();
        game.Worker.TakeFinished(done);
        Check("stores: every order is reported once", done.Count == 21 && done.Distinct().Count() == 21, $"{done.Count}");
    }

    private static void PuttingRight()
    {
        var game = new Alone();
        SimShelf gone = game.Locker(10, null, (TechType.Lead, 3)), other = game.Locker(2, null);
        gone.Constructed = false;
        game.Pass(0.5f);
        Check("stores: what is still in a locker that is taken apart is saved, also without room", gone.Things.Count == 0 && other.Things.Count == 2
            && game.Bag.Things.Count == 1, $"{gone.Things.Count} {other.Things.Count} {game.Bag.Things.Count}");

        game = new Alone();
        SimShelf carryAll = game.Locker(9, null, (TechType.Lead, 1));
        other = game.Locker(9, null);
        carryAll.Use = StoreUse.CarryAll;
        game.Give((TechType.Titanium, 1));
        SimThing mine = game.Bag.Things[0];
        game.Bag.Remove(mine);
        carryAll.Add(mine);
        game.Worker.NotePut(mine, mine.Type, carryAll);
        game.Pass(0.5f);
        bool stayed = carryAll.Things.Count == 2;
        carryAll.Constructed = false;
        game.Pass(0.5f);
        Check("stores: what you put into a carry-all that a friend picks up comes back", stayed && other.Things.Contains(mine) && carryAll.Things.Count == 1);

        game = new Alone();
        SimShelf wall = game.Locker(5, null, (TechType.Titanium, 3), (TechType.WiringKit, 1), (TechType.Lubricant, 1), (TechType.Lead, 1));
        other = game.Locker(9, null);
        wall.CanBeMachine = true;
        game.Worker.NotePut(wall.Things[5], TechType.Lead, wall);
        game.Pass(1f);
        bool waits = wall.Things.Count == 6;
        game.Pass(2f);
        Check("stores: a locker that is too full is put right after a moment, and doesn't become a burner by it", waits && wall.Things.Count <= 5
            && wall.Things.Count + other.Things.Count == 6 && !SimWorld.IsReady(wall.Inside) && game.World.Accidents == 0, $"{wall.Things.Count} {other.Things.Count}");

        game = new Alone();
        game.World.Before = 1;
        SimShelf full = game.Locker(1, null, (TechType.Lead, 2));
        game.Locker(9, null);
        game.Worker.NotePut(full.Things[1], TechType.Lead, full);
        game.Pass(2.5f);
        waits = full.Things.Count == 2;
        game.Pass(1.5f);
        Check("stores: the second player lets the first one do that", waits && full.Things.Count == 1);

        game = new Alone(bag: 2);
        other = game.Locker(9, null);
        game.Give((TechType.Titanium, 2));
        var theirs = new SimShelf { Room = 8 };
        theirs.Add(new SimThing { Type = TechType.Lead });
        game.Worker.TakeBack(theirs.Things[0], TechType.Lead, theirs, game.Bag);
        bool isBack = theirs.Things.Count == 0 && game.Bag.Things.Count == 3;
        game.Pass(3f);
        Check("stores: what comes back when a friend leaves doesn't stay in a full bag", isBack && game.Bag.Things.Count == 2 && other.Things.Count == 1);

        game = new Alone();
        game.Locker(20, null, (TechType.Lead, 20));
        StoreOrder order = game.Worker.Take(TechType.Lead, 20);
        game.Pass(0.2f);
        int before = order.Moved;
        game.Worker.Tick(1f);
        game.Pass(0.2f);
        int paused = order.Moved;
        game.Pass(0.5f);
        Check("stores: after the game stood still it hears first what happened meanwhile", before > 1 && paused == before && order.Moved > paused, $"{before} {paused} {order.Moved}");
    }

    /// <summary>
    /// Every egg is an unknown one until the first of its kind has hatched. Then those in the lockers become another kind of
    /// thing where they lie, and nothing goes in or out.
    /// </summary>
    private static void Discovering()
    {
        System.Reflection.MethodInfo hatched = HarmonyLib.AccessTools.Method(typeof(KnownTech), "NotifyChanged");
        var store = new Store(new ItemsContainer(4, 4, null, "", null), null, StoreUse.Open);
        bool isCounted = store.Inside.Count == 0 && !store.IsStale;
        int touches = StoreNet.Touches;
        hatched.Invoke(null, null);
        Check("stores: when an egg gets its name the lockers are counted again", isCounted && store.IsStale && StoreNet.Touches > touches && StoreNet.IsDirty);
        _ = store.Inside;
        store.Forget();
        hatched.Invoke(null, null);
        Check("stores: but not one that nobody asks for any more", !store.IsStale);
        StoreNet.IsDirty = false;
    }

    private static void Memory()
    {
        var memory = new HomeMemory();
        Guid lead = StoreNet.KeptId(TechType.Lead);
        memory.Kept.Put(lead, "Lead");
        memory.Parked.Put(Guid.NewGuid(), "1");
        HomeMemory read = HomeMemory.Read(memory.Write());
        Check("stores: what stays with you is remembered", read.Kept.Count == 1 && read.Kept.Get(lead) == "Lead" && read.Parked.Count == 1);
        Check("stores: a file from before is read as well", HomeMemory.Read(memory.Write().Replace("\"kept\"", "\"old\"")) is { } old
            && old.Kept.Count == 0 && old.Parked.Count == 1);
        TechType[] all = Enum.GetValues(typeof(TechType)).Cast<TechType>().Distinct().ToArray();
        Check("stores: every kind of thing has its own id there", all.Select(StoreNet.KeptId).Distinct().Count() == all.Length, $"{all.Length}");
    }

    private static void Members()
    {
        string missing = "";
        bool same = false;
        try
        {
            if (!NitroxBridge.Stores.Resolve())
            {
                missing = "not resolved";
            }
            Guid thing = Guid.NewGuid(), place = Guid.NewGuid();
            same = NitroxBridge.Stores.ReadMove(NitroxBridge.Stores.MovePacket(thing, place), out Guid read, out Guid to) && read == thing && to == place
                && !NitroxBridge.Stores.ReadMove(null, out _, out _) && !NitroxBridge.Stores.IsTold();
        }
        catch (Exception e)
        {
            missing = e.ToString();
        }
        Check("stores: Nitrox still says where a thing is as we know it", missing.Length == 0 && same, missing);
        Check("stores: the game still notes on a thing where it is", HarmonyLib.AccessTools.Field(typeof(Pickupable), "inventoryItem")?.FieldType == typeof(InventoryItem)
            && HarmonyLib.AccessTools.Method(typeof(ItemsContainer), "NotifyAddItem") != null);
    }

    // ---------- Two players ----------

    private static void CrossingRule()
    {
        Guid id = Guid.NewGuid();
        int said = 0, settled = 0;
        void Pass(Crossings c, float seconds, int before)
        {
            for (float t = 0f; t < seconds; t += 0.05f)
            {
                c.Tick(0.05f, before, _ => said++, _ => settled++);
            }
        }
        var first = new Crossings();
        first.Moved(id, null);
        first.Heard(id, true, true);
        Pass(first, 1.8f, 0);
        int early = said;
        Pass(first, 0.4f, 0);
        Check("stores: after two quiet seconds the first one says where it is, once", early == 0 && said == 1 && settled == 1);
        Pass(first, 15f, 0);
        Check("stores: and forgets it", first.Count == 0 && said == 1);

        said = settled = 0;
        var second = new Crossings();
        second.Moved(id, null);
        second.Heard(id, true, true);
        Pass(second, 2.1f, 1);
        second.Heard(id, false, true);
        Pass(second, 15f, 1);
        Check("stores: the second one hears that and says nothing", said == 0 && settled == 1 && second.Count == 0);

        said = settled = 0;
        var still = new Crossings();
        still.Moved(id, null);
        still.Heard(id, true, true);
        still.Tick(30f, 0, _ => said++, _ => settled++);
        Check("stores: a game that stood still for long doesn't take that for quiet", said == 0 && still.Count == 1);
        Pass(still, 2.1f, 0);
        Check("stores: and says it a little later", said == 1);

        said = settled = 0;
        var idle = new Crossings();
        idle.Heard(id, false, true);
        idle.Moved(id, null);
        Pass(idle, 11f, 0);
        idle.Heard(id, false, true);
        Pass(idle, 11f, 0);
        Check("stores: moves one after another are nobody's business", said == 0 && idle.Count == 0);

        string talk = "";
        int most = 0;
        foreach (int mover in new[] { 0, 1 })
        {
            foreach (float gap in new[] { 0.05f, 0.5f, 4f, 9f })
            {
                int words = Talk(mover, gap, 120f);
                most = Math.Max(most, words);
                talk += $"{mover}/{gap}: {words}  ";
            }
        }
        Check("stores: two games that agree stop talking about a thing", most <= 2, talk);
    }

    /// <summary>One player moves a thing and the other one moves it on, a while later.</summary>
    /// <returns>How often the two games then said where it is.</returns>
    private static int Talk(int mover, float gap, float seconds)
    {
        const float Frame = 1f / 60f, Line = 0.05f;
        Guid id = Guid.NewGuid();
        Crossings[] games = { new(), new() };
        int[] places = { 0, 0 }; // Where each of them sees it.
        var onTheWay = new Queue<(float At, int To, int Place)>();
        int words = 0;
        for (float now = 0f; now < seconds; now += Frame)
        {
            if (now < Frame || (now >= gap && now < gap + Frame))
            {
                int by = now < Frame ? mover : 1 - mover;
                places[by] = now < Frame ? 1 : 2;
                games[by].Moved(id, null);
                onTheWay.Enqueue((now + Line, 1 - by, places[by]));
            }
            while (onTheWay.Count > 0 && onTheWay.Peek().At <= now)
            {
                (_, int to, int place) = onTheWay.Dequeue();
                games[to].Heard(id, false, true, places[to] == place);
                places[to] = place;
            }
            for (int i = 0; i < 2; i++)
            {
                games[i].Tick(Frame, i, _ =>
                {
                    words++;
                    onTheWay.Enqueue((now + Line, 1 - i, places[i]));
                }, _ => { });
            }
        }
        return places[0] == places[1] ? words : 1000;
    }

    private static void TwoGames()
    {
        // Both have the plugin, only one has, and three players. One way takes up to 0.05 s to the server for good friends
        // near each other, and 0.4 s on a bad line.
        //
        // With "stores 100" there are about 4 bad ones in 40,000 where only the first has it. Either he leaves in the two
        // seconds before he would have settled something, or he takes a locker apart in them. Only his friend's game could
        // put that right, and it doesn't know how. In all other lines there is none.
        Play("both with it", 700, new[] { true, true }, 0.02f, 0.12f, Trouble.All);
        Play("both with it on a bad line", 300, new[] { true, true }, 0.05f, 0.4f, Trouble.All & ~Trouble.Leaving);
        Play("only the first with it", 400, new[] { true, false }, 0.02f, 0.12f, Trouble.All);
        Play("only the second with it", 400, new[] { false, true }, 0.02f, 0.12f, Trouble.All);
        // When the third one leaves in the wrong moment, a thing can be missing for one of the others until they join again.
        Play("three players", 200, new[] { true, true, true }, 0.02f, 0.2f, Trouble.All & ~Trouble.Leaving);
        Play("games that stand still now and then", 300, new[] { true, true }, 0.02f, 0.12f, (Trouble.All & ~Trouble.Leaving) | Trouble.Freezing);
        // And they craft all the time, out of the bag and the lockers. Without the plugin only out of the bag.
        Play("both craft", 500, new[] { true, true }, 0.02f, 0.12f, Trouble.All | Trouble.Crafting);
        Play("both craft on a bad line", 300, new[] { true, true }, 0.05f, 0.4f, (Trouble.All & ~Trouble.Leaving) | Trouble.Crafting);
        Play("both craft, only the first with it", 300, new[] { true, false }, 0.02f, 0.12f, Trouble.All | Trouble.Crafting);
        Play("three craft", 150, new[] { true, true, true }, 0.02f, 0.2f, (Trouble.All & ~Trouble.Leaving) | Trouble.Crafting);
        Play("they craft and stand still now and then", 200, new[] { true, true }, 0.02f, 0.12f,
            (Trouble.All & ~Trouble.Leaving) | Trouble.Freezing | Trouble.Crafting);
    }

    [Flags]
    private enum Trouble
    {
        Hands = 1,
        TakingApart = 2,
        Leaving = 4,
        Freezing = 8,
        Crafting = 16,
        All = Hands | TakingApart | Leaving,
    }

    private static void Play(string name, int rounds, bool[] plugins, float least, float most, Trouble trouble)
    {
        var bad = new List<string>();
        int moves = 0, crossed = 0, apart = 0, left = 0, over = 0, first = -1, used = 0, twice = 0;
        for (int seed = 0; seed < rounds * _times; seed++)
        {
            var net = new SimNet(seed, plugins, least, most, trouble);
            net.Run();
            moves += net.Moves;
            crossed += net.Crossed;
            apart += net.TakenApart;
            left += net.Left;
            over += net.Overfull;
            used += net.UsedUp;
            twice += net.UsedTwice;
            if (net.Problem() is string problem)
            {
                first = first < 0 ? seed : first;
                bad.Add(problem);
            }
        }
        Check($"stores: {name}: every thing is in one place, the same for everyone", bad.Count == 0,
            $"{rounds * _times} rounds, {moves} moves, {crossed} crossed, {over} lockers too full, {apart} taken apart, {left} left"
            + (used > 0 ? $", {used} used up, {twice} of them by two at once" : "")
            + (bad.Count > 0 ? $"; {bad.Count} BAD, seed {first}: {bad[0]}" : ""));
    }

    // ---------- A world without the game ----------

    internal sealed class SimThing
    {
        public Guid Id = Guid.NewGuid();
        public TechType Type;
        public float Worth;
        public bool InUse, IsUnknown;
    }

    internal sealed class SimShelf : Shelf
    {
        public readonly List<SimThing> Things = new();
        public int Room, Number;
        public bool Constructed = true, Gone;

        public override int Cells => Room;
        public override bool IsThere => Constructed && !Gone;
        public override bool IsOverfull => Things.Count > Room;
        public override bool HasRoomFor(TechType type) => Things.Count < Room;
        public override bool Has(object thing) => Things.Contains((SimThing)thing);

        public override void List(TechType type, List<Piece> into)
        {
            foreach (SimThing thing in Things.Where(t => t.Type == type))
            {
                into.Add(new Piece
                {
                    Thing = thing, Type = type, Worth = thing.Worth, InUse = thing.InUse, IsTool = type == TechType.Knife,
                    Order = BitConverter.ToUInt64(thing.Id.ToByteArray(), 0),
                });
            }
        }

        protected override int CountInto(Dictionary<TechType, int> inside)
        {
            foreach (SimThing thing in Things)
            {
                inside[thing.Type] = (inside.TryGetValue(thing.Type, out int n) ? n : 0) + 1;
            }
            return Things.Count;
        }

        public void Remove(SimThing thing)
        {
            Things.Remove(thing);
            IsStale = true;
        }

        public void Add(SimThing thing)
        {
            Things.Add(thing);
            IsStale = true;
        }
    }

    internal class SimWorld : IStoreWorld
    {
        public readonly SimShelf MyBag = new() { Room = 48 };
        public readonly List<Shelf> Shelves = new();
        IReadOnlyList<Shelf> IStoreWorld.Shelves => Shelves;
        public Shelf Bag => MyBag;
        public bool IsAboard { get; set; } = true;
        public bool WouldShare { get; set; } = true;
        public int Before { get; set; }
        public int Accidents;

        public string NameOf(TechType type) => type.ToString();
        public StoreKind KindOf(TechType type) => Kind(type);
        public string[] WordsOf(TechType type) => StockRules.WordsOf(type.ToString());
        public int CellsOf(TechType type) => 1;
        public bool IsKept(TechType type) => false;
        public bool MakesMachine(Dictionary<TechType, int> inside) => IsReady(inside);

        public static StoreKind Kind(TechType type) => StockRules.KindOf(type, new ThingTraits
        {
            Group = type is TechType.WiringKit or TechType.CopperWire or TechType.Lubricant or TechType.Aerogel ? TechGroup.Resources
                : type is TechType.Knife ? TechGroup.Personal : TechGroup.Uncategorized,
            IsEatable = type.ToString().EndsWith("Peeper") || type.ToString().EndsWith("Water"),
        });

        private static readonly List<KeyValuePair<TechType, int>> Missing = new(), Stray = new();

        public static bool IsReady(Dictionary<TechType, int> inside) =>
            MachineRules.Compare(ShipMachinesTests.Burner, inside, Missing, Stray) == Fit.Ready || MachineRules.Compare(ShipMachinesTests.Water, inside, Missing, Stray) == Fit.Ready;

        public static bool IsReady(SimShelf shelf) => shelf.CanBeMachine && IsReady(shelf.Inside);

        public virtual bool Move(object thing, Shelf from, Shelf to, bool force)
        {
            var one = (SimThing)thing;
            var source = (SimShelf)from;
            var target = (SimShelf)to;
            if (!source.Has(one) || (!force && !target.HasRoomFor(one.Type)))
            {
                return false;
            }
            bool wasOne = IsReady(source) || IsReady(target);
            source.Remove(one);
            target.Add(one);
            Accidents += !wasOne && (IsReady(source) || IsReady(target)) ? 1 : 0;
            return true;
        }

        public virtual bool UseUp(object thing, Shelf from)
        {
            var one = (SimThing)thing;
            var source = (SimShelf)from;
            if (one.IsUnknown || !source.Has(one))
            {
                return false;
            }
            bool wasOne = IsReady(source);
            source.Remove(one);
            Accidents += !wasOne && IsReady(source) && MyBag.HasRoomFor(one.Type) ? 1 : 0; // With a full bag it can't be helped.
            return true;
        }
    }

    /// <summary>One player, one ship, and no friend.</summary>
    private sealed class Alone
    {
        private const float Frame = 1f / 72f;

        public readonly SimWorld World = new();
        public readonly StoreWorker Worker;

        public Alone(int bag = 48)
        {
            World.MyBag.Room = bag;
            Worker = new StoreWorker(World);
        }

        public SimShelf Bag => World.MyBag;
        public IEnumerable<SimShelf> Shelves => World.Shelves.Cast<SimShelf>();

        public SimShelf Locker(int room, string label, params (TechType, int)[] things)
        {
            var shelf = new SimShelf { Room = room };
            shelf.SetLabel(label);
            shelf.Things.AddRange(Make(things));
            World.Shelves.Add(shelf);
            return shelf;
        }

        public List<SimThing> Give(params (TechType, int)[] things)
        {
            List<SimThing> made = Make(things);
            made.ForEach(Bag.Add);
            return made;
        }

        private static List<SimThing> Make((TechType, int)[] things) =>
            things.SelectMany(t => Enumerable.Range(0, t.Item2).Select(_ => new SimThing { Type = t.Item1, Worth = 1f })).ToList();

        public void Pass(float seconds)
        {
            for (float t = 0f; t < seconds; t += Frame)
            {
                Worker.Tick(Frame);
            }
        }

        public float Until(StoreOrder order)
        {
            float t = 0f;
            for (; !order.IsDone && t < 60f; t += Frame)
            {
                Worker.Tick(Frame);
            }
            return t;
        }
    }

    // ---------- Several games and Nitrox's server between them ----------

    /// <summary>
    /// Nitrox as far as it matters here. A move shows at once in the own game, goes to the server, and the server sends it to
    /// everyone else but not back. The last one to arrive counts. Messages take their time, but each line keeps the order.
    /// A game puts what it hears where it belongs without asking for room. A locker that is taken apart to the end is
    /// deleted on the server with everything in it, and a thing for a locker that is gone stays where it was.
    /// </summary>
    private sealed class SimNet
    {
        private enum Say
        {
            Move,
            Apart,    // A step of taking a locker apart, or of building it up again.
            Gone,     // The last step.
            Used,
            Left,
        }

        private struct Message
        {
            public Say What;
            public SimThing Thing;
            public int Place, From;   // A locker's number, or below zero a player's bag.
            public bool Constructed;
            public float At;
        }

        private sealed class Player : SimWorld
        {
            public SimNet Net;
            public int Number;
            public bool HasPlugin, IsHere = true;
            public Crossings Crossings = new();
            public StoreWorker Worker;
            public readonly Dictionary<int, SimShelf> Places = new();
            public readonly Queue<Message> Inbox = new();
            public float ToServer, ToMe, FrozenUntil, Lost;
            public SimShelf Breaks;
            public float BreakAt;
            public int BreakSteps;

            public SimShelf Where(SimThing thing) => Places.Values.FirstOrDefault(s => s.Things.Contains(thing));

            public override bool Move(object thing, Shelf from, Shelf to, bool force)
            {
                if (!base.Move(thing, from, to, force))
                {
                    return false;
                }
                Mine((SimThing)thing, (SimShelf)to);
                return true;
            }

            public override bool UseUp(object thing, Shelf from)
            {
                if (!base.UseUp(thing, from))
                {
                    return false;
                }
                Net.Use(this, (SimThing)thing);
                return true;
            }

            public void Mine(SimThing thing, SimShelf to)
            {
                Net.Moves++;
                if (HasPlugin)
                {
                    Crossings.Moved(thing.Id, to);
                    if (to != MyBag)
                    {
                        Worker.NotePut(thing, thing.Type, to);
                    }
                }
                Net.Send(this, new Message { What = Say.Move, Thing = thing, Place = to.Number });
            }
        }

        private const float Frame = 1f / 30f;
        private const int LockerCount = 6;

        private static readonly TechType[] Types =
        {
            TechType.Titanium, TechType.WiringKit, TechType.Lubricant, TechType.Lead, TechType.Battery, TechType.CookedPeeper, TechType.Knife,
        };

        private readonly Random _random;
        private readonly float _least, _most;
        private readonly Trouble _trouble;
        private readonly List<Player> _players = new();
        private readonly Dictionary<Guid, SimThing> _things = new();
        private readonly Dictionary<SimThing, int> _server = new();
        private readonly HashSet<int> _lockers = new();
        private readonly HashSet<int> _halfDone = new(); // Whoever was taking it apart has left.
        private readonly List<Message>[] _toServer;
        private float _now;

        public int Moves, Crossed, TakenApart, Left, Overfull;
        public int UsedUp => _used.Count;
        public int UsedTwice => _used.Values.Count(by => by.Count > 1);
        private readonly Dictionary<SimThing, List<int>> _used = new(); // And by whom.
        private int _lost, _unpaid;

        public SimNet(int seed, bool[] plugins, float least, float most, Trouble trouble)
        {
            _random = new Random(seed);
            _least = least;
            _most = most;
            _trouble = trouble;
            _toServer = plugins.Select(_ => new List<Message>()).ToArray();
            int[] rooms = Enumerable.Range(0, LockerCount).Select(_ => _random.Next(3, 9)).ToArray();
            for (int p = 0; p < plugins.Length; p++)
            {
                var player = new Player { Net = this, Number = p, HasPlugin = plugins[p] };
                player.MyBag.Room = 8;
                player.Before = p;
                player.Worker = new StoreWorker(player);
                for (int i = 0; i < LockerCount; i++)
                {
                    var locker = new SimShelf { Room = rooms[i], Number = i, CanBeMachine = i % 2 == 0 };
                    player.Places[i] = locker;
                    player.Shelves.Add(locker);
                }
                for (int other = 0; other < plugins.Length; other++)
                {
                    SimShelf bag = other == p ? player.MyBag : new SimShelf { Room = 8 };
                    bag.Number = -1 - other;
                    player.Places[bag.Number] = bag;
                }
                _players.Add(player);
            }
            _lockers.UnionWith(Enumerable.Range(0, LockerCount));
            // About two thirds full, so that the last free cells are often fought for.
            int count = rooms.Sum() * 2 / 3;
            for (int i = 0; i < count; i++)
            {
                var id = new byte[16];
                _random.NextBytes(id);
                var thing = new SimThing { Id = new Guid(id), Type = Types[_random.Next(Types.Length)], Worth = _random.Next(5) };
                int[] free = Enumerable.Range(0, LockerCount).Where(n => _players[0].Places[n].Things.Count < rooms[n]).ToArray();
                int place = free[_random.Next(free.Length)];
                _things[thing.Id] = thing;
                _server[thing] = place;
                foreach (Player player in _players)
                {
                    player.Places[place].Add(thing);
                }
            }
        }

        public void Run()
        {
            float acts = 6f + 10f * (float)_random.NextDouble();
            while (_now < acts + 40f)
            {
                _now += Frame;
                Serve();
                foreach (Player player in _players.Where(p => p.IsHere))
                {
                    if (_now < player.FrozenUntil)
                    {
                        player.Lost += Frame;
                        continue;
                    }
                    float seconds = Frame + player.Lost;
                    player.Lost = 0f;
                    if (player.HasPlugin && _random.Next(2) == 0) // The game doesn't say which of the two comes first.
                    {
                        Tick(player, seconds);
                        Hear(player);
                    }
                    else
                    {
                        Hear(player);
                        Tick(player, seconds);
                    }
                    if (_now < acts)
                    {
                        Act(player);
                    }
                    Break(player);
                }
                if (_now < acts && (_trouble & Trouble.Leaving) != 0 && _players.Count(p => p.IsHere) > 1 && _random.NextDouble() < Frame / 40f)
                {
                    Leave(_players[_random.Next(_players.Count)]);
                }
            }
        }

        /// <summary>Null when everyone sees the same and nothing is missing.</summary>
        public string Problem()
        {
            if (_lost > 0)
            {
                return $"{_lost} things were deleted with a locker";
            }
            if (_unpaid > 0)
            {
                return $"{_unpaid} times there was nothing to use, though it had been counted";
            }
            if (_things.Count != _server.Count + _used.Count || _used.Keys.Any(_server.ContainsKey))
            {
                return $"of {_things.Count} things {_used.Count} are used up, and the server has {_server.Count}";
            }
            if (_used.Values.Any(by => by.Distinct().Count() != by.Count))
            {
                return "a player used the same thing twice";
            }
            // Without the plugin nobody puts right what a friend left behind. The server knows better, so joining again helps.
            foreach (Player player in _players.Where(p => p.IsHere && (p.HasPlugin || Left == 0)))
            {
                foreach (SimThing thing in _server.Keys)
                {
                    int there = player.Places.Values.Sum(s => s.Things.Count(t => t == thing)), place = _server[thing];
                    bool isAway = place < 0 && !_players[-1 - place].IsHere;
                    if (isAway ? there != 0 : there != 1 || player.Where(thing).Number != place)
                    {
                        return $"player {player.Number} sees a {thing.Type} {there} times, in {player.Where(thing)?.Number}, and the server has it in {place}";
                    }
                }
                if (_used.Keys.FirstOrDefault(t => player.Where(t) != null) is SimThing back)
                {
                    return $"player {player.Number} still sees a {back.Type} in {player.Where(back).Number} that is used up";
                }
                foreach (SimShelf shelf in player.Places.Values)
                {
                    bool isOurs = shelf.Number >= 0 || (shelf.Number == -1 - player.Number && player.HasPlugin);
                    if (isOurs && shelf.IsOverfull)
                    {
                        return $"player {player.Number} has {shelf.Things.Count} things in {shelf.Number}, which has room for {shelf.Room}";
                    }
                    if (shelf.Number >= 0 && !shelf.Constructed && shelf.Things.Count > 0 && !_halfDone.Contains(shelf.Number))
                    {
                        return $"player {player.Number} has things in an unfinished locker";
                    }
                }
                if (player.Accidents > 0)
                {
                    return $"player {player.Number} made a machine by accident";
                }
            }
            return null;
        }

        // ---------- What the players do ----------

        private void Act(Player player)
        {
            if (player.HasPlugin && _random.NextDouble() < Frame * 1.2f)
            {
                TechType type = Types[_random.Next(Types.Length)];
                switch (_random.Next(7))
                {
                    case 0:
                    case 1:
                        player.Worker.Take(type, _random.Next(0, 4));
                        break;
                    case 2:
                        player.Worker.Put(type, _random.Next(0, 4));
                        break;
                    case 3:
                    case 4:
                        player.Worker.PutAllAway();
                        break;
                    case 5:
                        player.Worker.Undo();
                        break;
                    default:
                        player.Worker.Fetch(new[] { new KeyValuePair<TechType, int>(type, 2), new KeyValuePair<TechType, int>(TechType.Titanium, 2) });
                        break;
                }
            }
            if ((_trouble & Trouble.Crafting) != 0 && _random.NextDouble() < Frame * 0.4f)
            {
                Craft(player, Types[_random.Next(Types.Length)], _random.Next(1, 4));
            }
            // A hand in the PDA: from an open locker into the bag, or back.
            if ((_trouble & Trouble.Hands) != 0 && _random.NextDouble() < Frame * (player.HasPlugin ? 1f : 4f))
            {
                SimShelf locker = player.Places.TryGetValue(_random.Next(LockerCount), out SimShelf found) ? found : null;
                bool isTake = _random.Next(2) == 0;
                SimShelf from = isTake ? locker : player.MyBag, to = isTake ? player.MyBag : locker;
                if (locker != null && locker.IsThere && from.Things.Count > 0 && to.HasRoomFor(TechType.Titanium))
                {
                    SimThing thing = from.Things[_random.Next(from.Things.Count)];
                    from.Remove(thing);
                    to.Add(thing);
                    player.Mine(thing, to);
                }
            }
            if ((_trouble & Trouble.TakingApart) != 0 && player.Breaks == null && _random.NextDouble() < Frame / 8f)
            {
                SimShelf[] empty = player.Places.Values.Where(s => s.Number >= 0 && s.IsThere && s.Things.Count == 0).ToArray();
                SimShelf one = empty.Length > 0 ? empty[_random.Next(empty.Length)] : null;
                if (one != null && _lockers.Count > LockerCount - 2 && !_players.Any(p => p.Breaks?.Number == one.Number))
                {
                    player.Breaks = one;
                    player.BreakAt = _now;
                    player.BreakSteps = 0;
                }
            }
            if ((_trouble & Trouble.Freezing) != 0 && _random.NextDouble() < Frame / 15f)
            {
                player.FrozenUntil = _now + 0.6f + 4f * (float)_random.NextDouble();
            }
        }

        /// <summary>As the game does it with HundoBuddy: it counts first, and then it uses the bag and after that the lockers.</summary>
        private void Craft(Player player, TechType type, int amount)
        {
            int inLockers = player.HasPlugin ? player.Shelves.Sum(s => s.Gives ? s.Count(type) : 0) : 0;
            if (player.MyBag.Count(type) + inLockers < amount)
            {
                return;
            }
            for (int i = 0; i < amount; i++)
            {
                SimThing own = player.MyBag.Things.Where(t => t.Type == type).OrderBy(t => t.Worth).FirstOrDefault();
                if (own != null)
                {
                    player.MyBag.Remove(own);
                    Use(player, own);
                }
                else
                {
                    _unpaid += player.Worker.UseUp(type) == null ? 1 : 0;
                }
            }
        }

        private void Use(Player player, SimThing thing)
        {
            if (!_used.TryGetValue(thing, out List<int> by))
            {
                _used[thing] = by = new List<int>();
            }
            by.Add(player.Number);
            Send(player, new Message { What = Say.Used, Thing = thing, Place = player.MyBag.Number });
        }

        /// <summary>One step a second, and the game asks before each whether the locker is empty.</summary>
        private void Break(Player player)
        {
            SimShelf locker = player.Breaks;
            if (locker == null || _now < player.BreakAt)
            {
                return;
            }
            player.BreakAt = _now + 1f;
            if (locker.Gone)
            {
                player.Breaks = null;
            }
            else if (locker.Things.Count > 0)
            {
                // Refused. So it is built up again.
                locker.Constructed = true;
                player.Breaks = null;
                Send(player, new Message { What = Say.Apart, Place = locker.Number, Constructed = true });
            }
            else if (++player.BreakSteps < 3)
            {
                locker.Constructed = false;
                Send(player, new Message { What = Say.Apart, Place = locker.Number });
            }
            else
            {
                TakenApart++;
                Drop(player, locker);
                player.Breaks = null;
                Send(player, new Message { What = Say.Gone, Place = locker.Number });
            }
        }

        private static void Drop(Player player, SimShelf locker)
        {
            locker.Gone = true;
            player.Places.Remove(locker.Number);
            player.Shelves.Remove(locker);
        }

        private void Leave(Player player)
        {
            player.IsHere = false;
            Left++;
            _halfDone.Add(player.Breaks?.Number ?? -100);
            player.Breaks = null;
            Send(player, new Message { What = Say.Left, Place = -1 - player.Number });
        }

        // ---------- What a game with the plugin does by itself ----------

        private void Tick(Player player, float seconds)
        {
            if (!player.HasPlugin)
            {
                return;
            }
            int before = _players.Count(p => p.IsHere && p.HasPlugin && p.Number < player.Number);
            player.Crossings.Tick(seconds, before, id =>
            {
                Crossed++;
                if (player.Where(_things[id]) is SimShelf place)
                {
                    Send(player, new Message { What = Say.Move, Thing = _things[id], Place = place.Number });
                    if (place.Number >= 0)
                    {
                        player.Worker.NotePut(_things[id], _things[id].Type, place);
                    }
                }
            }, _ => { });
            player.Worker.Tick(seconds);
        }

        private void Hear(Player player)
        {
            while (player.Inbox.Count > 0 && player.Inbox.Peek().At <= _now)
            {
                Message message = player.Inbox.Dequeue();
                player.Places.TryGetValue(message.Place, out SimShelf place);
                switch (message.What)
                {
                    case Say.Move:
                        SimShelf from = player.Where(message.Thing);
                        if (place == null || from == null)
                        {
                            break; // Nitrox can't find one of them, and leaves everything as it is.
                        }
                        if (player.HasPlugin)
                        {
                            player.Crossings.Heard(message.Thing.Id, from == player.MyBag && place != player.MyBag,
                                _players.All(p => !p.IsHere || p.HasPlugin), from == place);
                        }
                        if (from != place)
                        {
                            from.Remove(message.Thing);
                            place.Add(message.Thing);
                            Overfull += place.IsOverfull ? 1 : 0;
                            if (place == player.MyBag)
                            {
                                player.Worker.NoteGiven(message.Thing, message.Thing.Type);
                            }
                        }
                        break;
                    case Say.Used:
                        player.Where(message.Thing)?.Remove(message.Thing); // Wherever it is by now, also out of the bag.
                        break;
                    case Say.Apart when place != null:
                        place.Constructed = message.Constructed;
                        break;
                    case Say.Gone when place != null:
                        Drop(player, place);
                        break;
                    case Say.Left when place != null:
                        if (player.HasPlugin)
                        {
                            Rescue(player, place);
                        }
                        player.Places.Remove(place.Number);
                        break;
                }
            }
        }

        private static void Rescue(Player player, SimShelf bag)
        {
            var unsettled = new List<Crossings.Watched>();
            player.Crossings.Unsettled(unsettled);
            foreach (Crossings.Watched one in unsettled)
            {
                SimThing thing = bag.Things.FirstOrDefault(t => t.Id == one.Id);
                if (thing != null)
                {
                    player.Worker.TakeBack(thing, thing.Type, bag, one.MyPlace as Shelf);
                }
            }
        }

        // ---------- The line and the server ----------

        private float Delay() => _least + (_most - _least) * (float)_random.NextDouble();

        private void Send(Player player, Message message)
        {
            message.From = player.Number;
            player.ToServer = message.At = Math.Max(player.ToServer, _now + Delay());
            _toServer[player.Number].Add(message);
        }

        private void Serve()
        {
            foreach (Message message in _toServer.SelectMany(list => list).Where(m => m.At <= _now).OrderBy(m => m.At).ToArray())
            {
                _toServer[message.From].Remove(message);
                switch (message.What)
                {
                    case Say.Move:
                        if (!_server.ContainsKey(message.Thing) || (message.Place >= 0 && !_lockers.Contains(message.Place)))
                        {
                            continue;
                        }
                        _server[message.Thing] = message.Place;
                        break;
                    case Say.Used:
                        if (!_server.Remove(message.Thing))
                        {
                            continue; // Someone else used it first. The server tells nobody.
                        }
                        break;
                    case Say.Gone:
                        _lockers.Remove(message.Place);
                        foreach (SimThing thing in _server.Where(t => t.Value == message.Place).Select(t => t.Key).ToArray())
                        {
                            _server.Remove(thing);
                            _lost++;
                        }
                        break;
                }
                foreach (Player other in _players.Where(p => p.IsHere && p.Number != message.From))
                {
                    Message copy = message;
                    other.ToMe = copy.At = Math.Max(other.ToMe, _now + Delay());
                    other.Inbox.Enqueue(copy);
                }
            }
        }
    }
}
