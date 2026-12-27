using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Wall lockers that work as machines: burner and water maker.
///
/// The game's bioreactor and water filtration machine can only be built in a base. Here, the parts of one, put into an
/// ordinary wall locker aboard, make the locker do its work: burn plants and fish for ship power, or turn ship power
/// into water and salt. Take a part out and it is a locker again.
///
/// There is nothing new for Nitrox to know. The parts, the fuel and what is made are ordinary things in a locker, the
/// power is in the ship's cells, and how far a machine is stands on its label. Nitrox shares and saves all of that, so a
/// friend without HundoBuddy can use it, and after a restart, also from an older save, it all fits together. Only the
/// locker's own name has no place there while it is a machine. Each game with HundoBuddy remembers it (see HomeMemory).
///
/// What is burned is gone for good, so a burner must never start in a locker where people keep things. It starts with
/// nothing but its parts inside, so whatever it burns was put into a locker that says it is a burner. The label
/// can't be typed by hand (see MachineRules), and it goes away with the machine.
///
/// Only one game does the work (see ShipKeeper). A label is always written before the thing it stands for is burned or
/// made. If a game drops out in between, that costs a little power, or gives a little for free, but no thing that was in
/// a locker is lost and none is made twice.
/// </summary>
internal static class ShipMachines
{
    /// <summary>How long nothing may have changed in a locker before it becomes a machine.</summary>
    private const float StartAfter = 5f;

    /// <summary>The same before something is burned. Someone may be sorting, also in a friend's game.</summary>
    private const float BurnAfter = 10f;

    /// <summary>A label that someone changed on a running machine is put right after this time.</summary>
    private const float RenameAfter = 5f;

    /// <summary>A friend this near a locker, in metres, with their PDA open may be looking into it.</summary>
    private const float NearLocker = 4f;

    private static ConfigEntry<bool> _burner, _waterMaker;

    private static readonly MachinePlan Burner = new()
    {
        Kind = MachineKind.Burner,
        Name = "Burner",
        Does = "power from plants and fish",
        Belongs = BaseBioReactor.CanAdd,
    };
    private static readonly MachinePlan Water = new()
    {
        Kind = MachineKind.Water,
        Name = "Water maker",
        Does = "water and salt from power",
        Belongs = type => type == TechType.BigFilteredWater || type == TechType.Salt,
    };
    private static readonly MachinePlan[] Plans = { Burner, Water };

    /// <summary>What players call each locker, and how far a stopped machine was.</summary>
    private static readonly Dictionary<Guid, string> OldLabels = new();
    private static readonly Dictionary<Guid, KeyValuePair<MachineKind, float>> Stopped = new();

    private static readonly Dictionary<TechType, int> Inside = new();
    private static readonly List<KeyValuePair<TechType, int>> Missing = new(), Stray = new();
    private static int _look;

    /// <summary>Whether this game has a machine to run at all.</summary>
    public static bool Wanted => _burner.Value || _waterMaker.Value;

    public static void Bind(ConfigFile config)
    {
        _burner = config.Bind("Cyclops", "Burner", true,
            "Put the parts of a bioreactor into an empty wall locker in the Cyclops, and it becomes a burner. Plants and fish "
            + "you put in after that are burned for ship power. Take a part out to stop it. Set it the same in both games.");
        _waterMaker = config.Bind("Cyclops", "WaterMaker", true,
            "Put the parts of a water filtration machine into an empty wall locker in the Cyclops, and it makes water and salt from "
            + "ship power. It waits while the ship has less than 30 percent. Set it the same in both games.");
    }

    public static void Register()
    {
        ShipKeeper.Register();
        LockerHints.Register();
        // A machine's label moves on every few seconds, also while a friend is choosing a colour for it. See LabelSync.
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.Spawning.Metadata.Processor.EntitySignMetadataProcessor",
            "ProcessMetadata", typeof(LabelSync), prefix: nameof(LabelSync.SignMetadata_Prefix));
    }

    public static void Tick()
    {
        ShipKeeper.Tick();
        if (_look == ShipKeeper.Looks)
        {
            return;
        }
        _look = ShipKeeper.Looks;
        foreach (ShipKeeper.Ship ship in ShipKeeper.Ships)
        {
            foreach (ShipKeeper.Box box in ship.Boxes)
            {
                if (box.Sign && box.Storage && ReadPlans())
                {
                    Look(ship, box);
                }
            }
        }
    }

    public static void Reset()
    {
        ShipKeeper.Reset();
        LockerHints.Reset();
        ItemMaker.Reset();
        OldLabels.Clear();
        Stopped.Clear();
    }

    // ---------- One locker, once a second ----------

    private static void Look(ShipKeeper.Ship ship, ShipKeeper.Box box)
    {
        ItemsContainer inside = box.Storage.container;
        if (box.Count != inside.count)
        {
            bool wasEmpty = box.Count == 0;
            box.Count = inside.count;
            box.ChangedAt = Time.unscaledTime;
            if (wasEmpty)
            {
                LockerHints.FirstPart(ship, box);
            }
        }
        NoteName(box);
        if (!ship.Works)
        {
            if (box.Running != MachineKind.None)
            {
                // Another game takes over, and goes on from what the label says. If it has written there already, it knows
                // better.
                if (box.Sign.text == box.Written || MachineRules.ReadLabel(box.Sign.text, out _) != box.Running)
                {
                    WriteLabel(box, exact: true);
                }
                box.Running = MachineKind.None;
            }
            if (!ship.Unused)
            {
                return;
            }
            // With everything switched off nothing can start below, but old labels are put away.
        }
        if (box.Running == MachineKind.None)
        {
            Start(ship, box);
            return;
        }
        MachinePlan plan = PlanOf(box.Running);
        if (!MachineRules.HasAllParts(plan, inside.GetCount) || !IsOn(plan))
        {
            Stop(ship, box);
        }
        else if (LabelIsRight(box) && ship.Root.powerRelay)
        {
            if (box.Running == MachineKind.Burner)
            {
                Burn(ship.Root.powerRelay, box);
            }
            else
            {
                MakeWater(ship.Root.powerRelay, box);
            }
        }
    }

    private static void Start(ShipKeeper.Ship ship, ShipKeeper.Box box)
    {
        if (IsMachine(box, out MachineKind kind, out float level))
        {
            Run(box, kind, level, box.Sign.text); // It ran before, perhaps in another game.
            return;
        }
        if (Time.unscaledTime - box.ChangedAt < StartAfter || IsOpen(box) || BeingEdited(box))
        {
            return;
        }
        if (kind != MachineKind.None)
        {
            // Someone took a part out while no game was working, or it was switched off since. If the label stayed, things
            // kept in this locker later would burn as soon as the parts are together again.
            Run(box, kind, level, null);
            Stop(ship, box);
        }
        else if (FitsAny(box, out MachinePlan plan))
        {
            bool again = Stopped.TryGetValue(box.Id, out KeyValuePair<MachineKind, float> before) && before.Key == plan.Kind;
            Run(box, plan.Kind, again ? before.Value : 0f, null);
            WriteLabel(box, exact: true);
        }
    }

    /// <summary>Whether the label says it is a machine and the parts are there too.</summary>
    internal static bool IsMachine(ShipKeeper.Box box, out MachineKind kind, out float level)
    {
        kind = MachineRules.ReadLabel(box.Sign.text, out level);
        return kind != MachineKind.None && IsOn(PlanOf(kind))
               && MachineRules.HasAllParts(PlanOf(kind), box.Storage.container.GetCount);
    }

    private static void Run(ShipKeeper.Box box, MachineKind kind, float level, string written)
    {
        box.Running = kind;
        box.Level = level;
        box.Written = written;
        box.RenamedAt = -1f;
        Stopped.Remove(box.Id);
    }

    /// <summary>
    /// Someone took a part out, or switched the machine off. What is left of a fire goes into the ship's cells. What doesn't
    /// fit, or a batch of water that is half paid for, is kept in mind in case the machine starts again. The locker gets
    /// its own name back.
    /// </summary>
    private static void Stop(ShipKeeper.Ship ship, ShipKeeper.Box box)
    {
        if (BeingEdited(box))
        {
            return;
        }
        PowerRelay relay = ship.Root.powerRelay;
        if (box.Running == MachineKind.Burner && relay && box.Level > 0f)
        {
            relay.AddEnergy(Mathf.Min(box.Level, Mathf.Max(0f, relay.GetMaxPower() - relay.GetPower())), out float stored);
            box.Level -= stored;
        }
        if (box.Level > 0f)
        {
            Stopped[box.Id] = new KeyValuePair<MachineKind, float>(box.Running, box.Level);
        }
        box.Running = MachineKind.None;
        SetLabel(box, OldLabels.TryGetValue(box.Id, out string name) ? name
            : HomeMemory.Mine.Lockers.Get(box.Id) ?? Language.main.Get(box.Sign.stringDefaultLabel));
    }

    // ---------- Burner ----------

    // Gives as much as the bioreactor in a base and as fast: 5/6 power a second, and for each thing what the game's own
    // list says, such as 420 for a melon or 210 for a creepvine sample.
    private static void Burn(PowerRelay relay, ShipKeeper.Box box)
    {
        float room = relay.GetMaxPower() - relay.GetPower();
        if (box.Level <= 0f && !Light(box, room))
        {
            return;
        }
        float give = MachineRules.Burned(box.Level, ShipKeeper.Step, room);
        if (give <= 0f)
        {
            return;
        }
        relay.AddEnergy(give, out float stored); // Nothing while the ship's electronics are knocked out.
        box.Level -= stored;
        if (box.Level < 0.01f)
        {
            box.Level = 0f;
        }
        WriteLabel(box, exact: false);
    }

    /// <summary>Takes the next thing out of the locker and puts it on the fire.</summary>
    private static bool Light(ShipKeeper.Box box, float room)
    {
        ItemsContainer inside = box.Storage.container;
        if (room < 1f || !GameModeUtils.RequiresPower() || IsOpen(box) || Time.unscaledTime - box.ChangedAt < BurnAfter)
        {
            return false;
        }
        TechType fuel = MachineRules.Fuel(Burner, Contents(inside), BaseBioReactor.GetCharge);
        if (fuel == TechType.None)
        {
            return false;
        }
        // The game takes the last one. Nitrox only tells the others when it knows the thing. If it didn't, the thing would
        // be back after the next start, although it was burned.
        IList<InventoryItem> all = inside.GetItems(fuel);
        Pickupable last = all[all.Count - 1].item;
        if (!last || !NitroxBridge.Systems.TryGetGuid(last.gameObject, out _))
        {
            Plugin.LogOnce("burner-unknown",
                $"A burner leaves {fuel} alone, because Nitrox doesn't know it. Take it out and put it back in.");
            return false;
        }
        box.Level = BaseBioReactor.GetCharge(fuel);
        if (!WriteLabel(box, exact: true) || !inside.DestroyItem(fuel))
        {
            box.Level = 0f;
            WriteLabel(box, exact: true);
            return false;
        }
        box.Count = inside.count; // Nobody's hands, so no need to wait again.
        return true;
    }

    // ---------- Water maker ----------

    // Costs as much as the water filtration machine in a base and takes as long: 0.85 power a second, 714 for a big bottle of
    // water and two salts, 14 minutes.
    private static void MakeWater(PowerRelay relay, ShipKeeper.Box box)
    {
        ItemsContainer inside = box.Storage.container;
        bool paying = GameModeUtils.RequiresPower();
        if (inside.GetCount(TechType.BigFilteredWater) >= MachineRules.MostWater
            || (paying && !MachineRules.EnoughPower(relay.GetPower(), relay.GetMaxPower())))
        {
            return;
        }
        if (!MachineRules.AtStep(box.Level))
        {
            float paid = MachineRules.WaterCost(box.Level, ShipKeeper.Step);
            if (paying)
            {
                relay.ConsumeEnergy(paid, out paid);
            }
            box.Level = MachineRules.WaterPaid(box.Level, paid);
        }
        if (!MachineRules.AtStep(box.Level))
        {
            WriteLabel(box, exact: true);
            return;
        }

        float step = MachineRules.NextStep(box.Level);
        if (!Deliver(box, step))
        {
            box.Level = MachineRules.HeldBefore(step); // It is paid for, so it only has to wait.
            WriteLabel(box, exact: true);
        }
    }

    /// <summary>
    /// A salt at 50 percent, a bottle and a salt at 100. False when nothing came out: no room, someone is just picking
    /// something up or typing on the label, or it went wrong.
    /// </summary>
    private static bool Deliver(ShipKeeper.Box box, float step)
    {
        ItemsContainer inside = box.Storage.container;
        TechType main = step >= 100f ? TechType.BigFilteredWater : TechType.Salt;
        bool salt = inside.GetCount(TechType.Salt) < MachineRules.MostSalt;
        if (main == TechType.Salt && !salt)
        {
            box.Level = step;
            return WriteLabel(box, exact: true);
        }
        bool saltToo = salt && main != TechType.Salt;
        if (saltToo ? !ItemMaker.CanMake(box.Storage, main, TechType.Salt) : !ItemMaker.CanMake(box.Storage, main))
        {
            return false;
        }
        box.Level = step >= 100f ? 0f : step;
        if (!WriteLabel(box, exact: true) || !Make(box, main))
        {
            return false;
        }
        if (saltToo)
        {
            Make(box, TechType.Salt);
        }
        box.Count = inside.count; // Nobody's hands.
        return true;
    }

    private static bool Make(ShipKeeper.Box box, TechType type) => ItemMaker.Make(box.Storage, box.Id, type,
        MachineRules.Slot(DayNightCycle.main.timePassed, type == TechType.Salt ? MachineRules.SaltSlot : MachineRules.WaterSlot));

    // ---------- Labels ----------

    /// <summary>
    /// Remembers what players call this locker. Every game does it, not only the one that starts the machine, because
    /// another one may be working when it stops. Once it is a machine the name goes into the file, for the next evening.
    /// </summary>
    private static void NoteName(ShipKeeper.Box box)
    {
        string text = box.Sign.text ?? "";
        if (text == box.Seen || BeingEdited(box))
        {
            return;
        }
        box.Seen = text;
        if (MachineRules.IsOwnName(text))
        {
            OldLabels[box.Id] = text;
        }
        else if (OldLabels.TryGetValue(box.Id, out string name) && HomeMemory.Mine.Lockers.Get(box.Id) != name)
        {
            HomeMemory.Mine.Lockers.Put(box.Id, name);
            HomeMemory.Changed();
        }
    }

    private static bool BeingEdited(ShipKeeper.Box box) => box.Sign.selected || box.Sign.focused;

    /// <summary>Whether the label still says what this game wrote. Another name on a running machine is put right.</summary>
    private static bool LabelIsRight(ShipKeeper.Box box)
    {
        if (BeingEdited(box))
        {
            return false;
        }
        if (box.Written == null || box.Sign.text == box.Written)
        {
            box.RenamedAt = -1f;
            return true;
        }
        if (box.RenamedAt < 0f)
        {
            box.RenamedAt = Time.unscaledTime;
        }
        return Time.unscaledTime - box.RenamedAt >= RenameAfter && WriteLabel(box, exact: true);
    }

    /// <summary>False when someone is typing on it right now.</summary>
    private static bool WriteLabel(ShipKeeper.Box box, bool exact)
    {
        if (BeingEdited(box))
        {
            return false;
        }
        box.Written = MachineRules.Label(box.Running, box.Level, exact);
        SetLabel(box, box.Written);
        return true;
    }

    private static void SetLabel(ShipKeeper.Box box, string text)
    {
        if (box.Sign.text != text)
        {
            box.Sign.text = text;
            NitroxBridge.SendSignLabel(box.Sign);
        }
    }

    /// <summary>
    /// Whether someone may be looking into the locker. The game only knows it about you. A friend with HundoBuddy sends that
    /// their PDA is open, and it always is while they do.
    /// </summary>
    private static bool IsOpen(ShipKeeper.Box box)
    {
        if (box.Storage.GetOpen())
        {
            return true;
        }
        Vector3 place = box.Storage.transform.position;
        foreach (RemoteVrHands friend in HandSync.DrawnHands.Values)
        {
            if (friend && friend.HasPdaOpen && (friend.transform.position - place).sqrMagnitude < NearLocker * NearLocker)
            {
                return true;
            }
        }
        return false;
    }

    // ---------- Plans ----------

    internal static MachinePlan PlanOf(MachineKind kind) => kind == MachineKind.Burner ? Burner : Water;

    internal static bool IsOn(MachinePlan plan) => plan == Burner ? _burner.Value : _waterMaker.Value && ItemMaker.Able;

    /// <summary>Whether the players know how to build this machine in a base.</summary>
    internal static bool IsKnown(MachinePlan plan) => CrafterLogic.IsCraftRecipeUnlocked(MadeIn(plan));

    private static TechType MadeIn(MachinePlan plan) => plan == Burner ? TechType.BaseBioReactor : TechType.BaseFiltrationMachine;

    /// <summary>Takes the parts from the game's own list. That isn't there yet when the plugin starts.</summary>
    private static bool ReadPlans()
    {
        foreach (MachinePlan plan in Plans)
        {
            if (plan.Parts.Count == 0)
            {
                ReadOnlyCollection<Ingredient> parts = TechData.GetIngredients(MadeIn(plan));
                if (parts == null || parts.Count == 0)
                {
                    Plugin.LogOnce("machine-parts",
                        "Couldn't read what a bioreactor and a water filtration machine are made of, so there are no machines aboard.");
                    return false;
                }
                foreach (Ingredient part in parts)
                {
                    plan.Parts.Add(new KeyValuePair<TechType, int>(part.techType, part.amount));
                }
            }
        }
        return true;
    }

    private static bool FitsAny(ShipKeeper.Box box, out MachinePlan fits)
    {
        ItemsContainer inside = box.Storage.container;
        foreach (MachinePlan plan in Plans)
        {
            // The first question costs nothing, and nearly every locker is out after it.
            if (MachineRules.HasAllParts(plan, inside.GetCount) && IsOn(plan) && IsKnown(plan)
                && MachineRules.Compare(plan, Contents(inside), Missing, Stray) == Fit.Ready)
            {
                fits = plan;
                return true;
            }
        }
        fits = null;
        return false;
    }

    /// <summary>
    /// Whether a wall locker with exactly this inside becomes a machine by itself, in this game or in a friend's. So it
    /// doesn't ask whether machines are switched on here.
    /// </summary>
    internal static bool WouldStart(Dictionary<TechType, int> inside)
    {
        if (ReadPlans())
        {
            foreach (MachinePlan plan in Plans)
            {
                if (MachineRules.Compare(plan, inside, Missing, Stray) == Fit.Ready)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static Dictionary<TechType, int> Contents(ItemsContainer container)
    {
        Inside.Clear();
        foreach (TechType type in container.GetItemTypes())
        {
            Inside[type] = container.GetCount(type);
        }
        return Inside;
    }

    // ---------- What it says ----------

    /// <summary>What is going on in this locker, or what is missing. Null when it is just a locker.</summary>
    /// <param name="kinds">Which machines it is about, one bit for each.</param>
    internal static string Describe(ShipKeeper.Ship ship, ShipKeeper.Box box, out int kinds)
    {
        kinds = 0;
        if (!ReadPlans())
        {
            return null;
        }
        ItemsContainer container = box.Storage.container;
        PowerRelay relay = ship.Root.powerRelay;
        if (IsMachine(box, out MachineKind kind, out float level) && relay)
        {
            bool paying = GameModeUtils.RequiresPower();
            float power = relay.GetPower(), most = relay.GetMaxPower();
            level = box.Running == kind ? box.Level : level;
            kinds = 1 << (int)kind;
            string now = kind == MachineKind.Burner
                ? DescribeBurner(container, level, paying ? most - power : 0f)
                : MachineRules.WaterHint(level, container.GetCount(TechType.BigFilteredWater), !paying || MachineRules.EnoughPower(power, most));
            return now + "\nTake a part out to stop it";
        }
        string text = null;
        bool empty = container.count == 0;
        Dictionary<TechType, int> inside = Contents(container);
        foreach (MachinePlan plan in Plans)
        {
            if (!IsOn(plan) || (empty && (!IsKnown(plan) || HasMachine(ship, plan.Kind))))
            {
                continue;
            }
            Fit fit = MachineRules.Compare(plan, inside, Missing, Stray);
            string line = empty
                ? $"{plan.Name} ({plan.Does}): put in {MachineRules.ListOf(plan.Parts, NameOf)}"
                : MachineRules.SetupHint(plan, fit, Missing, Stray, IsKnown(plan), NameOf);
            if (line != null)
            {
                kinds |= 1 << (int)plan.Kind;
                text = text == null ? line : $"{text}\n{line}";
            }
        }
        return empty && text != null ? $"{Language.main.Get("Empty")}\n{text}" : text;
    }

    /// <summary>An empty locker only suggests what the ship doesn't have yet.</summary>
    private static bool HasMachine(ShipKeeper.Ship ship, MachineKind kind)
    {
        foreach (ShipKeeper.Box box in ship.Boxes)
        {
            if (box.Sign && MachineRules.ReadLabel(box.Sign.text, out _) == kind)
            {
                return true;
            }
        }
        return false;
    }

    private static string DescribeBurner(ItemsContainer container, float level, float room)
    {
        Dictionary<TechType, int> inside = Contents(container);
        Fit fit = MachineRules.Compare(Burner, inside, Missing, Stray);
        string inTheWay = Stray.Count == 0 ? null
            : fit == Fit.Crowded ? MachineRules.ListOf(Stray, NameOf) : "everything but its parts and fuel";
        return MachineRules.BurnerHint(level, MachineRules.SpareFuel(Burner, inside), room, inTheWay);
    }

    private static string NameOf(TechType type) => Language.main.Get(type.AsString());
}
