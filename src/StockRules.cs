using System;
using System.Collections.Generic;

namespace HundoBuddy;

/// <summary>What sort of thing something is, for the tabs of the terminals and for where it is put.</summary>
internal enum StoreKind
{
    All,
    Raw,
    Parts,
    Food,
    Power,
    Tools,
    Life,
    Build,

    /// <summary>Nothing of the above, such as a tablet of the aliens. It has no tab and is only seen under All.</summary>
    Other,
}

/// <summary>What the game knows about a thing, as far as it tells the kind.</summary>
internal struct ThingTraits
{
    /// <summary>Where the game's fabricators and builder have it. Null when they don't.</summary>
    public TechGroup? Group;

    /// <summary>It fits into a slot, of yours or of a vehicle.</summary>
    public bool IsWearable;
    public bool IsEatable;

    /// <summary>A fish, a creature or an egg.</summary>
    public bool IsAlive;

    /// <summary>It grows when it is planted.</summary>
    public bool IsPlant;

    /// <summary>It is put down on a floor or a wall, such as a poster.</summary>
    public bool IsPlaced;
}

/// <summary>Something one doesn't want to run out of. Some come in several sorts that do the same.</summary>
internal sealed class Need
{
    public readonly string Name;
    public readonly int Least;
    public readonly TechType[] Types;

    /// <summary>Stands in the list with a 0 when there is none. None where that would name just one sort of many.</summary>
    public readonly TechType Shown;

    public Need(string name, int least, TechType shown, params TechType[] types)
    {
        Name = name;
        Least = least;
        Shown = shown;
        Types = types;
    }
}

/// <summary>One kind of thing in the ship's stores. The same object stays with its thing for as long as you are aboard.</summary>
internal sealed class StockRow
{
    public TechType Type;
    public string Name;
    public StoreKind Kind;

    /// <summary>How many you can take. 0 for something that ran out, which keeps its row until you leave the ship.</summary>
    public int Count;

    /// <summary>How many lockers these are in.</summary>
    public int Lockers;

    /// <summary>How many more lie in the docked vehicle or in a machine. They are only shown.</summary>
    public int Elsewhere;

    /// <summary>There is less of it than one wants to have aboard.</summary>
    public bool IsFew;
}

/// <summary>Why an order did less than it was asked for.</summary>
internal enum StopWhy
{
    /// <summary>It did all of it.</summary>
    None,

    /// <summary>There are no more in the stores, or none in the bag to put away.</summary>
    NoMore,
    BagFull,
    StoresFull,

    /// <summary>What is left would make a machine of its locker, see ShipMachines, and there is no room to prevent it.</summary>
    Blocked,

    /// <summary>Things can't be shared just now, because somebody's hands are picking something up.</summary>
    NotNow,

    /// <summary>You left the ship or died, or the session ended.</summary>
    Left,
    Stopped,
}

/// <summary>
/// The rules of the ship's stores, without the game around them: what kind a thing is, what one has too few of, which
/// locker a thing goes to, what stays in the bag, and the words for all of it.
/// </summary>
internal static class StockRules
{
    /// <summary>What stays with you when the bag is put away: this many of each of these four.</summary>
    internal const int KeptOfEach = 2;

    internal const float NearlyFull = 0.9f;

    private const int LongestText = 30;

    internal static readonly TechType[] Waters =
    {
        TechType.FilteredWater, TechType.DisinfectedWater, TechType.BigFilteredWater, TechType.WaterFiltrationSuitWater,
    };
    internal static readonly TechType[] Batteries = { TechType.Battery, TechType.PrecursorIonBattery };
    internal static readonly TechType[] PowerCells = { TechType.PowerCell, TechType.PrecursorIonPowerCell };

    internal static readonly TechType[] Cured =
    {
        TechType.CuredPeeper, TechType.CuredHoleFish, TechType.CuredGarryFish, TechType.CuredReginald, TechType.CuredBladderfish,
        TechType.CuredHoverfish, TechType.CuredSpadefish, TechType.CuredBoomerang, TechType.CuredEyeye, TechType.CuredOculus,
        TechType.CuredHoopfish, TechType.CuredSpinefish, TechType.CuredLavaEyeye, TechType.CuredLavaBoomerang,
    };

    /// <summary>What a crew of two wants to have aboard, the most wanted first.</summary>
    internal static readonly Need[] Needs =
    {
        new("water", 3, TechType.FilteredWater, Waters),
        new("cured food", 3, TechType.None, Cured),
        new("first aid kits", 2, TechType.FirstAidKit, TechType.FirstAidKit),
        new("batteries", 2, TechType.Battery, Batteries),
        new("power cells", 2, TechType.PowerCell, PowerCells),
        new("titanium", 10, TechType.Titanium, TechType.Titanium),
        new("copper", 4, TechType.Copper, TechType.Copper),
        new("quartz", 4, TechType.Quartz, TechType.Quartz),
        new("silver", 2, TechType.Silver, TechType.Silver),
        new("gold", 2, TechType.Gold, TechType.Gold),
        new("lead", 2, TechType.Lead, TechType.Lead),
    };

    /// <summary>What one sets up in the sea. The game has these among the tools and the machines.</summary>
    private static readonly HashSet<TechType> Deployables = new()
    {
        TechType.Beacon, TechType.Constructor, TechType.SmallStorage, TechType.Gravsphere, TechType.CyclopsDecoy, TechType.Floater,
        TechType.Pipe, TechType.PipeSurfaceFloater, TechType.LEDLight, TechType.LuggageBag,
    };

    // ---------- Kinds ----------

    internal static StoreKind KindOf(TechType type, ThingTraits its)
    {
        if (StoreRules.IsRaw(type))
        {
            return StoreKind.Raw;
        }
        if (Array.IndexOf(Batteries, type) >= 0 || Array.IndexOf(PowerCells, type) >= 0)
        {
            return StoreKind.Power;
        }
        if (type == TechType.FirstAidKit)
        {
            return StoreKind.Tools;
        }
        if (its.Group == TechGroup.Resources)
        {
            return StoreKind.Parts;
        }
        if (its.IsAlive)
        {
            return StoreKind.Life; // Before food: a living fish can be eaten as well.
        }
        if (its.IsEatable || its.Group == TechGroup.Survival)
        {
            return StoreKind.Food;
        }
        if (its.IsPlant)
        {
            return StoreKind.Life;
        }
        if (its.IsPlaced || Deployables.Contains(type))
        {
            return StoreKind.Build;
        }
        bool isGear = its.Group is TechGroup.Personal or TechGroup.Machines or TechGroup.Workbench or TechGroup.VehicleUpgrades
            or TechGroup.MapRoomUpgrades or TechGroup.Cyclops;
        return isGear || its.IsWearable ? StoreKind.Tools : StoreKind.Other;
    }

    /// <summary>By kind and then by name.</summary>
    internal static int Compare(StockRow a, StockRow b)
    {
        int kinds = ((int)a.Kind).CompareTo((int)b.Kind);
        int names = kinds != 0 ? kinds : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
        return names != 0 ? names : ((int)a.Type).CompareTo((int)b.Type);
    }

    internal static bool IsIn(StockRow row, StoreKind kind) => kind == StoreKind.All || row.Kind == kind;

    // ---------- Few ----------

    /// <summary>What there is too little of. All sorts of water count together, for example.</summary>
    internal static bool IsFew(Need need, Func<TechType, int> count)
    {
        int there = 0;
        foreach (TechType type in need.Types)
        {
            there += count(type);
        }
        return there < need.Least;
    }

    internal static Need NeedOf(TechType type)
    {
        foreach (Need need in Needs)
        {
            if (Array.IndexOf(need.Types, type) >= 0)
            {
                return need;
            }
        }
        return null;
    }

    // ---------- Labels ----------

    // The names of the kinds, and what else people write on a locker. Whatever is written there is compared in this form:
    // small letters, and without an s at the end.
    private static readonly KeyValuePair<StoreKind, string[]>[] KindWords =
    {
        new(StoreKind.Raw, new[] { "raw", "ore", "mineral", "metal", "resource", "material" }),
        new(StoreKind.Parts, new[] { "part", "component", "electronic" }),
        new(StoreKind.Food, new[] { "food", "drink", "kitchen", "fridge" }),
        new(StoreKind.Power, new[] { "power", "battery", "batterie", "energy" }),
        new(StoreKind.Tools, new[] { "tool", "gear", "equipment", "upgrade", "module" }),
        new(StoreKind.Life, new[] { "life", "fish", "egg", "seed", "plant", "creature" }),
        new(StoreKind.Build, new[] { "build", "building", "deployable", "deco", "decoration" }),
    };

    // These say nothing about what is inside.
    private static readonly HashSet<string> EmptyWords = new()
    {
        "locker", "box", "storage", "store", "stuff", "thing", "misc", "and", "of", "the", "for", "a", "my", "our", "other", "all",
    };

    /// <summary>The words that say something, in the form in which they are compared. Null when there are none.</summary>
    internal static string[] WordsOf(string text)
    {
        List<string> words = null;
        int start = -1;
        for (int i = 0; i <= (text?.Length ?? 0); i++)
        {
            if (i < text?.Length && char.IsLetter(text[i]))
            {
                start = start < 0 ? i : start;
                continue;
            }
            if (start >= 0)
            {
                string word = text.Substring(start, i - start).ToLowerInvariant();
                word = word.Length > 3 && word[word.Length - 1] == 's' ? word.Substring(0, word.Length - 1) : word;
                if (!EmptyWords.Contains(word))
                {
                    (words ??= new List<string>()).Add(word);
                }
                start = -1;
            }
        }
        return words?.ToArray();
    }

    /// <summary>Lockers that nobody's things go to or come from with a button, by what their label begins with.</summary>
    internal static bool IsPrivate(string label)
    {
        string text = label?.TrimStart() ?? "";
        return text.StartsWith("private", StringComparison.OrdinalIgnoreCase) || text.StartsWith("mail", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a label names a thing: COPPER does for copper ore, and TITANIUM AND LEAD for both of them.</summary>
    internal static bool Names(string[] label, string[] thing) =>
        label != null && thing != null && (AreAllIn(label, thing) || AreAllIn(thing, label));

    /// <summary>The kinds that a label names, one bit for each: 1 shifted by the number of the kind.</summary>
    internal static int KindsIn(string[] label)
    {
        int kinds = 0;
        foreach (KeyValuePair<StoreKind, string[]> words in KindWords)
        {
            if (label != null && Array.Exists(label, word => Array.IndexOf(words.Value, word) >= 0))
            {
                kinds |= 1 << (int)words.Key;
            }
        }
        return kinds;
    }

    private static bool AreAllIn(string[] some, string[] all)
    {
        foreach (string word in some)
        {
            if (Array.IndexOf(all, word) < 0)
            {
                return false;
            }
        }
        return true;
    }

    // ---------- Where a thing goes ----------

    /// <summary>
    /// How well a locker suits a thing. The best is the one whose label names the thing, then the one whose label names its
    /// kind, then where most of that thing is, then the one without a label where most of its kind is, then the emptiest
    /// without a label. A locker that is labelled for something else comes last.
    /// </summary>
    /// <param name="namesIt">Its label names the thing.</param>
    /// <param name="kinds">The kinds that its label names, see KindsIn.</param>
    internal static long Suits(bool namesIt, int kinds, StoreKind kind, bool hasLabel, int same, int sameKind, int free)
    {
        int step = namesIt ? 6 : (kinds & 1 << (int)kind) != 0 ? 5
            : same > 0 && kinds == 0 ? 4
            : hasLabel ? 1 : sameKind > 0 ? 3 : 2;
        int most = step == 3 ? sameKind : same;
        return step * 1000000L + Math.Min(most, 999) * 1000L + Math.Min(free, 999);
    }

    // ---------- Which one of several ----------

    /// <summary>
    /// The fullest battery and the freshest food come first. Of things that are all as good, one player gets the first
    /// and the other one the last: when both press the button at once, they get different ones.
    /// </summary>
    internal static int BestFirst(Piece a, Piece b, bool fromTheFront)
    {
        int worth = b.Worth.CompareTo(a.Worth);
        return worth != 0 ? worth : fromTheFront ? a.Order.CompareTo(b.Order) : b.Order.CompareTo(a.Order);
    }

    /// <summary>What isn't in use goes first, and of that the emptiest battery and the oldest food.</summary>
    internal static int WorstFirst(Piece a, Piece b)
    {
        int use = a.InUse.CompareTo(b.InUse);
        int worth = use != 0 ? use : a.Worth.CompareTo(b.Worth);
        return worth != 0 ? worth : a.Order.CompareTo(b.Order);
    }

    // ---------- What stays in the bag ----------

    /// <summary>
    /// Takes what stays with you out of a list of what is in your bag, and sorts the rest for putting it away. It stays:
    /// what you hold or have in a quick slot, every tool, first aid kits, the best two of water, food, batteries and power
    /// cells, and what you said to keep. What you wear isn't in the bag.
    /// </summary>
    internal static void LeaveWhatStays(List<Piece> bag, Func<TechType, StoreKind> kindOf, Func<TechType, bool> isKept)
    {
        bag.Sort((a, b) => BestFirst(a, b, true));
        int water = 0, food = 0, batteries = 0, cells = 0;
        bag.RemoveAll(piece =>
        {
            TechType type = piece.Type;
            // What is in use counts as one of the two.
            bool isOneOfTwo = Array.IndexOf(Waters, type) >= 0 ? ++water <= KeptOfEach
                : Array.IndexOf(Batteries, type) >= 0 ? ++batteries <= KeptOfEach
                : Array.IndexOf(PowerCells, type) >= 0 ? ++cells <= KeptOfEach
                : kindOf(type) == StoreKind.Food && piece.Worth > 0f && ++food <= KeptOfEach;
            return isOneOfTwo || piece.InUse || piece.IsTool || type == TechType.FirstAidKit || isKept(type);
        });
        bag.Sort((a, b) => a.Type != b.Type ? ((int)a.Type).CompareTo((int)b.Type) : WorstFirst(a, b));
    }

    // ---------- Words ----------

    /// <summary>What an order came to, short enough for the foot of a terminal.</summary>
    /// <param name="name">Of the thing, for an order about one kind.</param>
    internal static string Say(StoreOrder order, string name)
    {
        int n = order.Moved;
        switch (order.Why)
        {
            case StopWhy.NotNow:
                return n > 0 ? $"{n} moved, then it got stuck" : "Try again in a moment";
            case StopWhy.Left:
            case StopWhy.Stopped:
                return n > 0 ? $"Stopped after {n}" : "Stopped";
            case StopWhy.Blocked when n == 0:
                return "Take that out by hand";
        }
        switch (order.Kind)
        {
            case OrderKind.Take:
                return order.Why switch
                {
                    StopWhy.None => Named($"Took {n}", name),
                    StopWhy.BagFull => n > 0 ? $"Took {n}, your bag is full" : "Your bag is full",
                    StopWhy.Blocked => $"Took {n}, the rest by hand",
                    _ => n > 0 ? $"Took {n}, that was all" : "There is none left",
                };
            case OrderKind.Put:
                return order.Why switch
                {
                    StopWhy.None => Named($"Put away {n}", name),
                    StopWhy.StoresFull => n > 0 ? $"{n} away, lockers are full" : "Lockers are full",
                    _ => n > 0 ? $"Put away {n}, that was all" : "None in your bag",
                };
            case OrderKind.PutAll:
                return order.Why == StopWhy.StoresFull ? n > 0 ? $"{n} away, lockers are full" : "Lockers are full"
                    : n == 0 ? "Nothing to put away"
                    : order.Stays > 0 ? $"{n} away, {order.Stays} stay with you" : $"{n} away";
            case OrderKind.Undo:
                return order.Why == StopWhy.BagFull ? n > 0 ? $"{n} back, your bag is full" : "Your bag is full"
                    : n == 0 ? "Nothing to undo"
                    : order.Short > 0 ? $"{n} back, {order.Short} gone" : $"{n} back in your bag";
            default:
                return order.Wanted == 0 ? "You have all parts"
                    : order.Why == StopWhy.BagFull ? n > 0 ? $"Got {n}, your bag is full" : "Your bag is full"
                    : order.Short > 0 ? n > 0 ? $"Got {n}, {order.Short} not aboard" : $"{order.Short} parts not aboard"
                    : n == 1 ? "Got 1 part" : $"Got {n} parts";
        }
    }

    private static string Named(string text, string name) =>
        string.IsNullOrEmpty(name) || text.Length + 1 + name.Length > LongestText ? text : $"{text} {name}";

    /// <param name="share">Of the room in the lockers, from 0 to 1.</param>
    internal static string FillText(float share)
    {
        // Rounded down, so that it never says 100% while something still fits.
        int percent = share >= 1f ? 100 : Math.Min(99, (int)(share * 100f));
        return percent == 100 ? "Lockers are full" : share >= NearlyFull ? $"Nearly full: {percent}%" : $"Stores {percent}% full";
    }
}
