using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HundoBuddy;

/// <summary>
/// What the ship's log says, in words. An entry only holds numbers and names, so everyone reads it in the same way.
/// Whoever shows the text needs nothing more: names are safe in it, whatever somebody calls themselves.
/// </summary>
internal static class LogWords
{
    private const int Shallow = 5; // Above that nobody counts metres.
    private const string DayColour = "<color=#7FD4E8>", End = "</color>";

    private readonly struct Spot
    {
        public readonly string At, Name;

        public Spot(string at, string name)
        {
            At = at;
            Name = name;
        }
    }

    // By the names the game itself uses for the regions, without what follows the first "_".
    private static readonly Dictionary<string, Spot> Places = new()
    {
        ["safeshallows"] = new("in", "the Safe Shallows"),
        ["kelpforest"] = new("in", "the Kelp Forest"),
        ["grassyplateaus"] = new("on", "the Grassy Plateaus"),
        ["underwaterislands"] = new("at", "the Underwater Islands"),
        ["mushroomforest"] = new("in", "the Mushroom Forest"),
        ["kooshzone"] = new("in", "the Bulb Zone"),
        ["grandreef"] = new("in", "the Grand Reef"),
        ["deepgrandreef"] = new("in", "the Deep Grand Reef"),
        ["sparsereef"] = new("in", "the Sparse Reef"),
        ["crashzone"] = new("in", "the Crash Zone"),
        ["crashedship"] = new("in", "the Aurora"),
        ["dunes"] = new("in", "the Dunes"),
        ["bloodkelp"] = new("in", "the Blood Kelp Zone"),
        ["mountains"] = new("in", "the Mountains"),
        ["seatreaderpath"] = new("on", "the Sea Treader's Path"),
        ["cragfield"] = new("in", "the Crag Field"),
        ["void"] = new("beyond", "the edge of the crater"),
        ["floatingisland"] = new("at", "the Floating Island"),
        ["jellyshroomcaves"] = new("in", "the Jellyshroom Caves"),
        ["lostriver"] = new("in", "the Lost River"),
        ["inactivelavazone"] = new("in", "the Inactive Lava Zone"),
        ["lavalakes"] = new("in", "the Lava Lakes"),
    };

    // The game has several names for some of them.
    private static readonly Dictionary<string, string> SameAs = new()
    {
        ["bloodkelptwo"] = "bloodkelp",
        ["floatingislandssurface"] = "floatingisland",
        ["floatingislandbelow"] = "floatingisland",
        ["ilzcastletunnel"] = "inactivelavazone",
        ["ilzcastlechamber"] = "inactivelavazone",
        ["ilzcorridor"] = "inactivelavazone",
        ["ilzchamber"] = "inactivelavazone",
        ["lavapit"] = "inactivelavazone",
        ["lavafalls"] = "inactivelavazone",
    };

    // All that attack a Cyclops.
    private static readonly Dictionary<string, string> Creatures = new()
    {
        ["crabsquid"] = "a crabsquid",
        ["ampeel"] = "an ampeel",
        ["ghost"] = "a ghost leviathan",
        ["youngghost"] = "a young ghost leviathan",
        ["reaper"] = "a reaper leviathan",
        ["seadragon"] = "a sea dragon",
    };

    // ---------- What the entries are about ----------

    /// <summary>What the log calls a region of the game. "" when it has no name for it.</summary>
    public static string PlaceOf(string biome)
    {
        int end = biome.IndexOf('_');
        string place = (end < 0 ? biome : biome.Substring(0, end)).ToLowerInvariant();
        place = SameAs.TryGetValue(place, out string same) ? same : place;
        return IsPlace(place) ? place : "";
    }

    public static bool IsPlace(string place) => Places.ContainsKey(place);

    /// <summary>What the log calls a creature that attacks ships, or null.</summary>
    public static string CreatureOf(TechType creature) => creature switch
    {
        TechType.CrabSquid => "crabsquid",
        TechType.Shocker => "ampeel",
        TechType.GhostLeviathan => "ghost",
        TechType.GhostLeviathanJuvenile => "youngghost",
        TechType.ReaperLeviathan => "reaper",
        TechType.SeaDragon => "seadragon",
        _ => null,
    };

    /// <summary>Whether meeting one is a story every time.</summary>
    public static bool IsHuge(string creature) => creature != "crabsquid" && creature != "ampeel";

    /// <summary>Whether there are words for this. Said of entries from outside, so that nothing else gets into the log.</summary>
    public static bool IsKnown(Deed kind, string what) => kind switch
    {
        Deed.ShipPlace or Deed.DivePlace => IsPlace(what),
        Deed.Creature => Creatures.ContainsKey(what),
        Deed.Match => IsScore(what),
        _ => what.Length == 0,
    };

    // "2-1-2-7.11-11.9-10.12": the second name won, the games ended 1 to 2, and then the points of each game.
    private static readonly Regex Score = new(@"^[12]-[0-4]-[0-4](-[0-9]{1,2}\.[0-9]{1,2}){1,7}\z", RegexOptions.CultureInvariant);

    /// <summary>Whether this is how a table tennis match ended. An entry sorts its names, so the winner has to be in here.</summary>
    internal static bool IsScore(string what) => what.Length <= 48 && Score.IsMatch(what);

    // "2:1 (11:7, 9:11, 12:10)", always from the winner's side.
    private static string ScoreOf(string what, out int winner)
    {
        string[] parts = what.Split('-');
        winner = parts[0] == "1" ? 0 : 1;
        var games = new List<string>();
        for (int i = 3; i < parts.Length; i++)
        {
            string[] points = parts[i].Split('.');
            games.Add($"{points[winner]}:{points[1 - winner]}");
        }
        return $"{parts[1 + winner]}:{parts[2 - winner]} ({string.Join(", ", games)})";
    }

    // ---------- One entry ----------

    /// <summary>One or two short sentences.</summary>
    public static string Text(LogBook.Entry e)
    {
        bool other = e.Since % 2 == 1; // There are two ways to say some things, so that it doesn't read like a list.
        string crew = Who(e.Names, "The crew"), who = Who(e.Names, "Someone");
        string where = Where(0, e.Place), deep = Where(e.Value, e.Place);
        switch (e.Kind)
        {
            case Deed.Start:
                return $"{who} began this log{deep}.";
            case Deed.ShipDepth:
                return other ? $"The Cyclops went down to {e.Value} m{where}, the deepest in this log so far."
                    : $"{crew} took the Cyclops down to {e.Value} m{where}.";
            case Deed.DiveDepth:
                return other ? $"{who} went down to {e.Value} m{where}, deeper than the Cyclops had been in this log so far."
                    : $"{who} went down to {e.Value} m{where}, without the Cyclops.";
            case Deed.ShipPlace:
                return other ? $"The Cyclops reached {Places[e.What].Name}."
                    : $"{crew} took the Cyclops to {Places[e.What].Name}.";
            case Deed.DivePlace:
                return other ? $"{who} made it to {Places[e.What].Name}." : $"{who} had a look around {Places[e.What].Name}.";
            case Deed.Creature:
                string creature = Creatures[e.What], near = $"{Math.Max(1, e.Value)} m";
                return other ? $"Met {creature}{where}, {near} from the hull, and lived to write it down."
                    : $"{Upper(creature)} came within {near} of the Cyclops{where}.";
            case Deed.Fires:
                string put = e.Value <= 1 ? "a fire" : $"{e.Value} fires";
                return $"{who} put out {put} on board{where}.";
            case Deed.CloseCall:
                return other ? $"The hull was down to {e.Value} percent{where}, and was patched up in time."
                    : $"A close call{where}: only {e.Value} percent of the hull was left.";
            case Deed.Lost:
                return $"The Cyclops was lost{deep}.";
            case Deed.Night:
                return other ? $"{crew} fell asleep on board{deep}." : $"{crew} slept on board{deep}.";
            case Deed.Toast:
                return other ? $"{crew} drank to each other{deep}." : $"Cheers! {crew} raised a glass on board{deep}.";
            case Deed.Picture:
                return $"{who} hung a new picture on the wall.";
            case Deed.Distance:
                return e.Value == 42 ? "42 km sailed since this log began. That is a marathon."
                    : $"{e.Value} km sailed since this log began.";
            case Deed.Died:
                return other ? $"It ended badly for {(e.Names.Length > 0 ? who : "someone")}{deep}." : $"{who} died{deep}.";
            case Deed.PulledOut:
                string at = Where(e.Value / Kinds, e.Place);
                int first = e.Value % Kinds; // Which of the two names is the friend who did it, counted from 1.
                return e.Names.Length == 2 && first is 1 or 2
                    ? $"{ChatText.Literal(e.Names[first - 1])} pulled {ChatText.Literal(e.Names[2 - first])} out{at}, with no air left."
                    : $"{who} had no air left{at}, and was pulled out in time.";
            case Deed.Reaper:
                return $"A reaper leviathan had a {ReaperRules.Vehicle(e.Value % Kinds == 1)} in its jaws{Where(e.Value / Kinds, e.Place)}. {crew} made it let go.";
            case Deed.Match:
                string score = ScoreOf(e.What, out int winner);
                if (e.Names.Length != 2)
                {
                    return $"A table tennis match ended {score}.";
                }
                string won = ChatText.Literal(e.Names[winner]), lost = ChatText.Literal(e.Names[1 - winner]);
                return other ? $"Table tennis on board: {won} won against {lost}, {score}." : $"{won} beat {lost} at table tennis, {score}.";
            case Deed.LongRally:
                return $"{crew} kept the ball on the table for {e.Value} strokes. That is a record.";
            default:
                return "";
        }
    }

    private const int Kinds = 4;

    /// <summary>A depth, and one of four things to go with it, as the one number of an entry.</summary>
    internal static int WithDepth(int depth, int kind) => Math.Max(0, depth) * Kinds + kind;

    // " 63 m down in the Kelp Forest", or as much of it as is known.
    private static string Where(int depth, string place)
    {
        string down = depth >= Shallow ? $" {depth} m down" : "";
        return Places.TryGetValue(place, out Spot spot) ? $"{down} {spot.At} {spot.Name}" : down;
    }

    private static string Who(string[] names, string nobody) =>
        names.Length == 0 ? nobody : SleepTogether.Joined(Array.ConvertAll(names, ChatText.Literal));

    private static string Upper(string text) => char.ToUpperInvariant(text[0]) + text.Substring(1);

    // ---------- Pages ----------

    internal static string Distance(int metres) =>
        metres < 1000 ? $"{metres} m" : (metres / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " km";

    /// <summary>"Day 41 - 38.2 km sailed - deepest 912 m - 14 fires put out". What there is none of is left out.</summary>
    internal static string Sums(LogBook book, int day)
    {
        var text = new StringBuilder($"Day {day}");
        if (book.Metres >= 100)
        {
            text.Append($" - {Distance(book.Metres)} sailed");
        }
        if (book.Deepest >= Shallow)
        {
            text.Append($" - deepest {book.Deepest} m");
        }
        if (book.Fires > 0)
        {
            text.Append(book.Fires == 1 ? " - 1 fire put out" : $" - {book.Fires} fires put out");
        }
        return text.ToString();
    }

    /// <summary>"At the helm: Ann 30.1 km, Ben 8.1 km", or "" when it was only one of you.</summary>
    internal static string AtTheHelm(LogBook book)
    {
        var drivers = new List<LogBook.Total>(book.Totals);
        drivers.RemoveAll(total => total.Metres < 100 || total.Name.Length == 0);
        drivers.Sort((a, b) => a.Metres != b.Metres ? b.Metres.CompareTo(a.Metres) : string.CompareOrdinal(a.Name, b.Name));
        if (drivers.Count > LogBook.MostNames)
        {
            drivers.RemoveRange(LogBook.MostNames, drivers.Count - LogBook.MostNames);
        }
        List<string> ways = drivers.ConvertAll(total => $"{ChatText.Literal(total.Name)} {Distance(total.Metres)}");
        return ways.Count < 2 ? "" : "At the helm: " + string.Join(", ", ways);
    }

    /// <summary>For the PDA: some of the entries, the newest first. At least one, if there is one.</summary>
    /// <param name="skip">How many newer ones to leave out.</param>
    /// <param name="lines">How many lines there is room for.</param>
    /// <param name="letters">How many letters surely fit into one line.</param>
    /// <param name="count">How many entries are in it.</param>
    public static string Sheet(LogBook book, int day, int skip, int lines, int letters, out int count)
    {
        var text = new StringBuilder(Sums(book, day));
        string helm = AtTheHelm(book);
        if (helm.Length > 0)
        {
            text.Append('\n').Append(helm);
        }
        lines -= LinesFor(text.Length - helm.Length, letters) + LinesFor(helm.Length, letters);
        IReadOnlyList<LogBook.Entry> entries = book.Shown;
        count = 0;
        for (int i = entries.Count - 1 - skip; i >= 0; i--)
        {
            string row = $"Day {entries[i].Day}: {Text(entries[i])}";
            lines -= 1 + LinesFor(row.Length, letters); // With an empty one before it.
            if (lines < 0 && count > 0)
            {
                break;
            }
            text.Append("\n\n").Append(row);
            count++;
        }
        return text.ToString();
    }

    /// <summary>For a frame: as many of the newest entries as there is room for.</summary>
    public static string Page(LogBook book, int day, int lines, int letters)
    {
        var text = new StringBuilder("<size=130%>Ship's log</size>\n");
        text.Append(DayColour).Append(Sums(book, day)).Append(End).Append('\n');
        if (AtTheHelm(book) is { Length: > 0 } helm)
        {
            text.Append(helm).Append('\n');
            lines -= LinesFor(helm.Length, letters);
        }
        text.Append("<size=50%> \n</size>");
        IReadOnlyList<LogBook.Entry> entries = book.Shown;
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            string when = $"Day {entries[i].Day}  ", what = Text(entries[i]);
            lines -= LinesFor(when.Length + what.Length, letters);
            if (lines < 0)
            {
                break;
            }
            text.Append(DayColour).Append(when).Append(End).Append(what).Append('\n');
        }
        return text.ToString();
    }

    private static int LinesFor(int length, int letters) => (length + letters - 1) / letters;
}
