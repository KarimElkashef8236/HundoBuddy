using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What a wall locker can work as.</summary>
internal enum MachineKind
{
    None,
    Burner,
    Water,
}

/// <summary>How well what is in a locker fits a machine.</summary>
internal enum Fit
{
    /// <summary>It is a locker with things in it.</summary>
    No,
    /// <summary>Only parts of the machine, but not all of them yet.</summary>
    Partly,
    /// <summary>All parts, and a few things that don't belong.</summary>
    Crowded,
    /// <summary>All parts of a burner, and something it would burn. It may be a store that just happens to hold them.</summary>
    Fuelled,
    /// <summary>All parts in exactly the right number, and nothing that doesn't belong.</summary>
    Ready,
}

/// <summary>One machine: its parts, what else may lie in it, and how its label reads.</summary>
internal sealed class MachinePlan
{
    public MachineKind Kind;
    public string Name;

    /// <summary>In a few words, for someone who has never seen one.</summary>
    public string Does;

    /// <summary>What the base's machine takes to build, from the game's own list.</summary>
    public readonly List<KeyValuePair<TechType, int>> Parts = new();

    /// <summary>What the machine burns or makes.</summary>
    public Func<TechType, bool> Belongs;

    public bool Burns => Kind == MachineKind.Burner;

    public int Needs(TechType type)
    {
        foreach (KeyValuePair<TechType, int> part in Parts)
        {
            if (part.Key == type)
            {
                return part.Value;
            }
        }
        return 0;
    }
}

/// <summary>
/// The sums and rules of the machine lockers, without the game around them.
///
/// The numbers are those of the base's machines. BaseBioReactor makes 5/6 power a second and gets as much out of each
/// item as BaseBioReactor.GetCharge says. FiltrationMachine takes 0.85 power a second, and makes a salt every 420 seconds
/// and a big bottle of water every 840, so 714 power for a bottle and two salts.
/// </summary>
internal static class MachineRules
{
    public const float BurnPerSecond = 5f / 6f;
    public const float WaterPerSecond = 0.85f;
    public const float WaterBatch = 840f * WaterPerSecond;
    public const int MostWater = 2;
    public const int MostSalt = 2;

    /// <summary>Below this share of its power the ship keeps what it has.</summary>
    public const float LeastPower = 0.3f;

    /// <summary>
    /// How long, in game seconds, one of these is made only once. A little shorter than the 420 and 840 seconds that
    /// two of them are really apart, so rounding can't put two in the same stretch.
    /// </summary>
    public const int SaltSlot = 400;
    public const int WaterSlot = 800;

    /// <summary>What isn't theirs in a locker with all parts in it, before it counts as a locker with things in it.</summary>
    private const int MostStray = 3;

    private const int BurnerLabelStep = 10;

    private const float DyingFrom = 40f; // Below this much power in the fire it gets weaker.

    // The game only lets you type capital letters on a locker, and SubmersedVR's keyboard makes them big too. So a label
    // with small ones was written by HundoBuddy, and a locker that someone calls BURNER 5 never burns what is in it.
    private static readonly Regex BurnerLabel = new(@"^Burner (\d{1,4})$"), WaterLabel = new(@"^Water (\d{1,2})%$"),
        LikeALabel = new(@"^(burner \d{1,4}|water \d{1,2}%)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // ---------- What is in the locker ----------

    public static bool HasAllParts(MachinePlan plan, Func<TechType, int> count)
    {
        foreach (KeyValuePair<TechType, int> part in plan.Parts)
        {
            if (count(part.Key) < part.Value)
            {
                return false;
            }
        }
        return plan.Parts.Count > 0;
    }

    /// <summary>Compares a locker with a plan. The lists get what is still missing and what has to come out.</summary>
    public static Fit Compare(MachinePlan plan, Dictionary<TechType, int> inside, List<KeyValuePair<TechType, int>> missing,
        List<KeyValuePair<TechType, int>> stray)
    {
        missing.Clear();
        stray.Clear();
        bool anyPart = false;
        foreach (KeyValuePair<TechType, int> part in plan.Parts)
        {
            inside.TryGetValue(part.Key, out int there);
            anyPart |= there > 0;
            if (there < part.Value)
            {
                missing.Add(new KeyValuePair<TechType, int>(part.Key, part.Value - there));
            }
        }
        int strays = 0;
        foreach (KeyValuePair<TechType, int> item in inside)
        {
            int tooMany = plan.Belongs(item.Key) ? 0 : item.Value - plan.Needs(item.Key);
            if (tooMany > 0)
            {
                stray.Add(new KeyValuePair<TechType, int>(item.Key, tooMany));
                strays += tooMany;
            }
        }
        if (!anyPart || strays > (missing.Count > 0 ? 0 : MostStray))
        {
            return Fit.No;
        }
        return missing.Count > 0 ? Fit.Partly
            : strays > 0 ? Fit.Crowded
            : plan.Burns && SpareFuel(plan, inside) > 0 ? Fit.Fuelled : Fit.Ready;
    }

    /// <summary>How many things in the locker would burn. What the machine is made of doesn't count.</summary>
    public static int SpareFuel(MachinePlan burner, Dictionary<TechType, int> inside)
    {
        int spare = 0;
        foreach (KeyValuePair<TechType, int> item in inside)
        {
            spare += burner.Belongs(item.Key) ? Math.Max(0, item.Value - burner.Needs(item.Key)) : 0;
        }
        return spare;
    }

    /// <summary>
    /// The thing to burn next: the one that gives the least, so the best fuel lasts. A burner's own lubricant would burn
    /// as well, so what the machine is made of never counts. None when there is nothing, and also when there is anything
    /// that is neither a part nor fuel: then someone may be keeping things in there, and what is burned is gone for good.
    /// </summary>
    public static TechType Fuel(MachinePlan burner, Dictionary<TechType, int> inside, Func<TechType, float> charge)
    {
        TechType best = TechType.None;
        float least = float.PositiveInfinity;
        foreach (KeyValuePair<TechType, int> item in inside)
        {
            if (item.Value <= burner.Needs(item.Key))
            {
                continue;
            }
            if (!burner.Belongs(item.Key))
            {
                return TechType.None;
            }
            float power = charge(item.Key);
            if (power > 0f && (power < least || (power == least && item.Key < best)))
            {
                best = item.Key;
                least = power;
            }
        }
        return best;
    }

    // ---------- The label, which is where a machine's progress is kept ----------

    /// <summary>
    /// What the label says for this much power left in the fire, or this much percent of a batch. Rounded down, so
    /// whoever goes on from the label never starts with more than there was.
    /// </summary>
    public static string Label(MachineKind kind, float level, bool exact)
    {
        int whole = Mathf.Max(0, Mathf.FloorToInt(level));
        if (kind == MachineKind.Water)
        {
            return $"Water {Mathf.Min(whole, 99)}%";
        }
        return $"Burner {(exact ? whole : whole / BurnerLabelStep * BurnerLabelStep)}";
    }

    public static MachineKind ReadLabel(string text, out float level)
    {
        level = 0f;
        Match burner = BurnerLabel.Match(text ?? ""), water = WaterLabel.Match(text ?? "");
        if (!burner.Success && !water.Success)
        {
            return MachineKind.None;
        }
        level = int.Parse((burner.Success ? burner : water).Groups[1].Value);
        return burner.Success ? MachineKind.Burner : MachineKind.Water;
    }

    /// <summary>Whether this is a name from a player. A machine's label isn't, nor is one typed to look like it.</summary>
    public static bool IsOwnName(string text) => !LikeALabel.IsMatch(text);

    // ---------- What one sees ----------

    /// <summary>How bright the coals are, from 0 for a cold burner to about 1. A fire that goes out gets weaker first.</summary>
    public static float Glow(float level, float now)
    {
        if (level <= 0f)
        {
            return 0f;
        }
        float flicker = 0.07f * Mathf.Sin(now * 2.1f) + 0.05f * Mathf.Sin(now * 5.3f + 1f) + 0.03f * Mathf.Sin(now * 11.9f + 2f);
        return Mathf.Lerp(0.45f, 0.85f, level / DyingFrom) + flicker;
    }

    /// <summary>How full the tube is, from 0 to 1. A machine that holds a bottle it has no room for is full.</summary>
    public static float Filled(float level) => Mathf.Clamp01(level / 100f);

    // ---------- The burner ----------

    /// <summary>What goes from the fire into the ship's cells in this many game seconds.</summary>
    public static float Burned(float level, float seconds, float room) =>
        Mathf.Max(0f, Mathf.Min(level, Mathf.Min(BurnPerSecond * seconds, room)));

    // ---------- The water maker ----------

    /// <summary>Where the next thing comes out: a salt at 50 percent, a salt and the bottle at 100.</summary>
    public static float NextStep(float level) => level < 50f ? 50f : 100f;

    /// <summary>The power to ask for in this many game seconds. Never more than up to the next step.</summary>
    public static float WaterCost(float level, float seconds) =>
        Mathf.Max(0f, Mathf.Min(WaterPerSecond * seconds, (NextStep(level) - level) / 100f * WaterBatch));

    /// <summary>
    /// The level after paying this much. It stops just before the step: adding up small amounts never lands exactly on
    /// 50, and a little past it the salt would be left out.
    /// </summary>
    public static float WaterPaid(float level, float paid) => Mathf.Min(level + paid / WaterBatch * 100f, HeldBefore(NextStep(level)));

    public static bool AtStep(float level) => NextStep(level) - level < 0.02f;

    /// <summary>Just before the step, where a finished batch waits until there is room for what it makes.</summary>
    public static float HeldBefore(float step) => step - 0.01f;

    public static bool EnoughPower(float power, float most) => most > 0f && power >= most * LeastPower;

    // ---------- Things made ----------

    public static long Slot(double time, int length) => (long)Math.Floor(time / length);

    /// <summary>
    /// The id of a thing made in this place and stretch of time. Every game works out the same one, so if two of them
    /// ever make the same bottle, Nitrox takes it for one bottle.
    /// </summary>
    public static Guid ItemId(Guid place, int type, long slot)
    {
        using MD5 md5 = MD5.Create();
        return new Guid(md5.ComputeHash(Encoding.ASCII.GetBytes($"HundoBuddy {place:N} {type} {slot}")));
    }

    // ---------- What it says when you point at it ----------

    /// <summary>"3 Titanium and 1 Lubricant".</summary>
    public static string ListOf(List<KeyValuePair<TechType, int>> things, Func<TechType, string> name)
    {
        var text = new StringBuilder();
        for (int i = 0; i < things.Count; i++)
        {
            text.Append(i == 0 ? "" : i == things.Count - 1 ? " and " : ", ");
            text.Append(things[i].Value).Append(' ').Append(name(things[i].Key));
        }
        return text.ToString();
    }

    /// <summary>For a locker that isn't a machine yet. Null when it is just a locker.</summary>
    public static string SetupHint(MachinePlan plan, Fit fit, List<KeyValuePair<TechType, int>> missing,
        List<KeyValuePair<TechType, int>> stray, bool known, Func<TechType, string> name)
    {
        switch (fit)
        {
            case Fit.Partly:
                return known ? $"{plan.Name}: still missing {ListOf(missing, name)}" : null;
            case Fit.Crowded:
                return known ? $"{plan.Name}: take out {ListOf(stray, name)}" : null;
            case Fit.Fuelled:
                return known ? $"{plan.Name}: take out everything but its parts, and put it back in once it runs" : null;
            case Fit.Ready:
                return known ? $"{plan.Name}: starts in a few seconds" : $"{plan.Name}: you don't know its blueprint yet";
            default:
                return null;
        }
    }

    /// <param name="inTheWay">What has to come out before it burns anything more. Null when there is nothing.</param>
    public static string BurnerHint(float level, int fuel, float room, string inTheWay)
    {
        string next = inTheWay != null ? $"take out {inTheWay}" : fuel > 0 ? $"{fuel} more to burn" : "put plants or fish in";
        if (room < 1f && inTheWay == null && (fuel > 0 || level > 0f))
        {
            return "Burner: waits, the ship's power is full";
        }
        return level > 0f ? $"Burner: {Mathf.CeilToInt(level)} power left, {next}" : $"Burner: {next}";
    }

    public static string WaterHint(float level, int water, bool enoughPower)
    {
        if (water >= MostWater)
        {
            return "Water maker: full, take the water out";
        }
        return enoughPower
            ? $"Water maker: next bottle in {Minutes((100f - level) / 100f * WaterBatch / WaterPerSecond)}"
            : "Water maker: waits until the ship has 30% power";
    }

    public static string Minutes(double seconds) => $"{Math.Max(1, (int)Math.Ceiling(seconds / 60.0))} min";
}
