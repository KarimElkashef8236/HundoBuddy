using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UWE;

namespace HundoBuddy;

/// <summary>
/// Eggs grow and hatch in a normal aquarium aboard the Cyclops, for those who never build a base.
///
/// The game only hatches eggs in the alien containment, which can't stand in a ship, and its aquarium only takes small
/// fish. Now the aquarium takes eggs as well. An egg grows by the game's clock, as fast as in the containment. Every
/// game works that out for itself, so nothing has to be sent for it. The keeper (see ShipKeeper) has the server write
/// it down now and then, so an egg goes on where it was after everyone has left.
///
/// Only the keeper lets an egg hatch, and in one go: the young one goes in first, under an id that follows from the
/// egg's own, and only then is the egg gone. If something fails in between, the egg goes back. If two games ever did it
/// at once, it would still be one creature. When there is no room, or a creature is still being loaded, the egg waits.
/// So at any moment there is the egg or the creature, never neither.
///
/// A creature needs more room than an egg, up to 3 by 3 places, and an aquarium is only 2 wide. So it gets more places
/// inside. A friend without HundoBuddy has the small one: there a big creature doesn't show, but it isn't lost.
/// </summary>
internal static class EggTank
{
    private sealed class Egg
    {
        public CreatureEgg It;
        public Guid Id;
        public EggRules.Clock Clock;
        public EggRules.State State;
        public float Told, ToldAt;
        public int Look;
    }

    private const int Wide = 4, High = 8; // The largest creature takes 3 by 3, a young Reefback 4 by 4.
    private const float HeardFrom = 25f;
    private const string Crack = "event:/env/incubator_egg_hatch";

    private static readonly ShipSystems.Faults Trouble = new("egg-tank",
        "Couldn't look after the eggs in an aquarium aboard, so they may stop growing. They stay where they are");
    private static readonly Dictionary<CreatureEgg, Egg> Eggs = new();
    private static readonly Dictionary<string, GameObject> Hatchlings = new();
    private static readonly HashSet<string> Loading = new();
    private static readonly List<InventoryItem> Found = new();
    private static readonly List<CreatureEgg> Left = new();
    private static readonly List<KeyValuePair<string, KeyValuePair<EggRules.State, double>>> Lines = new();

    private static ConfigEntry<bool> _enabled, _dangerous;
    private static Func<CreatureEgg, float> _length;
    private static AccessTools.FieldRef<CreatureEgg, TechType> _creature;
    private static FieldInfo _hatchling, _tracks, _trackFish;
    private static PropertyInfo _key;
    private static FMODAsset _crack;
    private static bool _ready, _looked, _resolved;
    private static int _look;

    /// <summary>Whether this game wants to hatch eggs aboard.</summary>
    public static bool Wanted => _ready && _enabled.Value && !Trouble.Off;

    public static void Bind(ConfigFile config)
    {
        _enabled = config.Bind("Cyclops", "EggsInTheAquarium", true,
            "Eggs hatch in an aquarium in the Cyclops, as fast as in alien containment. Point at the aquarium to see how long "
            + "it takes. Set it the same in both games.");
        _dangerous = config.Bind("Cyclops", "HatchDangerousEggs", true,
            "Also hatch eggs of creatures that can hurt you, such as Stalkers. They stay in the aquarium until you take them out. "
            + "When this is off, the aquarium doesn't take such eggs, and those inside wait. Set it the same in both games.");
    }

    public static void Register()
    {
        try
        {
            _length = (Func<CreatureEgg, float>)Delegate.CreateDelegate(typeof(Func<CreatureEgg, float>),
                AccessTools.Method(typeof(CreatureEgg), "GetHatchDuration"));
            _creature = AccessTools.FieldRefAccess<CreatureEgg, TechType>("creatureType");
            _hatchling = AccessTools.Field(typeof(CreatureEgg), "creaturePrefab");
            _key = _hatchling.FieldType.GetProperty("RuntimeKey") ?? throw new MissingMemberException("AssetReference.RuntimeKey");
            _tracks = AccessTools.Field(typeof(Aquarium), "tracks");
            _trackFish = AccessTools.Field(AccessTools.Inner(typeof(Aquarium), "FishTrack"), "fishType");
            _ready = _tracks != null && _trackFish != null;
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"Eggs won't hatch in the aquarium in this version of the game: {e.Message}");
        }
        if (!_ready)
        {
            return;
        }
        ShipKeeper.Register();
        Hooks.Add(Hooks.Game, "Aquarium", "IsAllowedToAdd", typeof(EggTank), postfix: nameof(Allowed_Postfix));
        Hooks.Add(Hooks.Game, "Aquarium", "AddItem", typeof(EggTank), prefix: nameof(AddItem_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.Spawning.Metadata.Processor.WaterParkCreatureMetadataProcessor", "ProcessMetadata",
            typeof(EggTank), postfix: nameof(Metadata_Postfix));
    }

    // ---------- What goes in ----------

    // Postfix on Aquarium.IsAllowedToAdd(Pickupable pickupable, bool verbose).
    public static void Allowed_Postfix(Aquarium __instance, Pickupable pickupable, ref bool __result)
    {
        try
        {
            if (__result)
            {
                // The game leaves this to the small size of the tank. With one fish too many it throws an error.
                __result = FishTank.Fish(__instance.storageContainer.container) < __instance.trackObjects.Length;
            }
            else if (Wanted && pickupable && CanLiveHere(pickupable) && IsAboard(__instance))
            {
                __result = true;
            }
        }
        catch (Exception e)
        {
            Trouble.Note(e);
        }
    }

    // Prefix on Aquarium.AddItem(InventoryItem item), which gives a fish one of the eight tracks. Two players can each
    // put in the last one at the same moment. Then one of them stays invisible, but nothing breaks.
    public static bool AddItem_Prefix(Aquarium __instance, InventoryItem item)
    {
        try
        {
            if (!item.item || !item.item.GetComponent<AquariumFish>() || !(_tracks.GetValue(__instance) is IEnumerable tracks))
            {
                return true;
            }
            foreach (object track in tracks)
            {
                if ((TechType)_trackFish.GetValue(track) == TechType.None)
                {
                    return true;
                }
            }
            return false;
        }
        catch (Exception e)
        {
            Trouble.Note(e);
            return true;
        }
    }

    /// <summary>An egg that would hatch, or a creature that hatched in a tank and is alive.</summary>
    private static bool CanLiveHere(Pickupable thing)
    {
        if (thing.TryGetComponent(out CreatureEgg egg))
        {
            return KeyOf(egg) != null && IsWanted(egg);
        }
        return IsTankBorn(thing) && thing.TryGetComponent(out LiveMixin life) && life.IsAlive();
    }

    internal static bool IsTankBorn(Pickupable thing) => thing.TryGetComponent(out WaterParkCreature creature) && creature.bornInside;

    private static bool IsWanted(CreatureEgg egg) => _dangerous.Value || !EggRules.IsDangerous(_creature(egg));

    private static bool IsAboard(Aquarium tank) => ShipHome.InSession && ShipHome.IsLivingShip(tank.GetComponentInParent<SubRoot>());

    /// <summary>The name the game loads the creature by. Null for an egg that never hatches.</summary>
    private static string KeyOf(CreatureEgg egg)
    {
        object hatchling = _hatchling.GetValue(egg);
        string key = hatchling == null ? null : _key.GetValue(hatchling) as string;
        return string.IsNullOrEmpty(key) ? null : key;
    }

    // ---------- Growing ----------

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        ShipKeeper.Tick();
        if (_look == ShipKeeper.Looks || !DayNightCycle.main || !_ready || Trouble.Off || !Able())
        {
            return;
        }
        _look = ShipKeeper.Looks;
        foreach (ShipKeeper.Ship ship in ShipKeeper.Ships)
        {
            foreach (ShipKeeper.Box box in ship.Boxes)
            {
                if (!box.Tank || !box.Storage || box.Storage.container == null)
                {
                    continue;
                }
                try
                {
                    LookAt(box, ship.Works);
                }
                catch (Exception e)
                {
                    Trouble.Note(e);
                }
            }
        }
        Forget();
    }

    public static void Reset()
    {
        Eggs.Clear();
        Loading.Clear();
        Hatchlings.Clear(); // The game may throw its models away between two sessions.
    }

    private static bool Able()
    {
        if (!_looked)
        {
            _looked = true;
            try
            {
                _resolved = NitroxBridge.ResolvePets();
            }
            catch (Exception e)
            {
                Plugin.LogOnce("egg-tank-off", $"Eggs won't hatch in the aquarium, because Nitrox has changed: {e.Message}");
            }
        }
        return _resolved && ItemMaker.Able; // That one can give up later. Then every egg stays where it is.
    }

    private static void LookAt(ShipKeeper.Box box, bool works)
    {
        Found.Clear();
        bool young = false;
        foreach (InventoryItem item in (IEnumerable<InventoryItem>)box.Storage.container)
        {
            if (!item.item)
            {
                continue;
            }
            if (item.item.GetComponent<CreatureEgg>())
            {
                Found.Add(item);
            }
            else
            {
                young |= !item.item.GetComponent<AquariumFish>();
            }
        }
        if ((Wanted || young || Found.Count > 0) && box.Storage.container.sizeX < Wide && !box.Storage.GetOpen())
        {
            box.Storage.Resize(Wide, High);
        }
        bool hatched = false;
        foreach (InventoryItem item in Found)
        {
            hatched |= LookAt(box, item, works, !hatched);
        }
    }

    /// <returns>Whether it hatched. One a second is enough.</returns>
    private static bool LookAt(ShipKeeper.Box box, InventoryItem item, bool works, bool mayHatch)
    {
        var it = item.item.GetComponent<CreatureEgg>();
        double now = DayNightCycle.main.timePassed;
        float length = _length(it);
        if (!Eggs.TryGetValue(it, out Egg egg))
        {
            if (!NitroxBridge.TryGetId(it.gameObject, out Guid id))
            {
                return false;
            }
            Eggs[it] = egg = new Egg { It = it, Id = id, Clock = EggRules.Begin(now, it.progress, length), Told = it.progress };
        }
        egg.Look = _look;
        if (!Wanted || !IsWanted(it))
        {
            egg.State = EggRules.State.NotWanted;
            egg.Clock = EggRules.Begin(now, it.progress, length); // It waits.
            return false;
        }
        egg.Clock = EggRules.Grow(egg.Clock, now, it.progress, length);
        it.progress = egg.Clock.Progress;
        egg.State = EggRules.State.Grows;
        if (works && EggRules.ShouldTell(it.progress, egg.Told, Time.unscaledTime - egg.ToldAt) && NitroxBridge.SendEgg(it))
        {
            egg.Told = it.progress;
            egg.ToldAt = Time.unscaledTime;
        }
        if (it.progress < 1f)
        {
            return false;
        }
        egg.State = EggRules.State.Ready; // It waits while somebody has the aquarium open, or for the game that hatches it.
        if (!(Hatchling(it) is GameObject creature))
        {
            return false;
        }
        if (!HasRoom(box, item, creature))
        {
            egg.State = EggRules.State.NoRoom;
            return false;
        }
        return works && mayHatch && !box.Storage.GetOpen() && NitroxBridge.Machines.WouldShare() && Hatch(box, item, egg, creature);
    }

    private static void Forget()
    {
        Left.Clear();
        foreach (KeyValuePair<CreatureEgg, Egg> egg in Eggs)
        {
            if (egg.Value.Look != _look)
            {
                Left.Add(egg.Key);
            }
        }
        foreach (CreatureEgg gone in Left)
        {
            Eggs.Remove(gone);
        }
    }

    /// <summary>Whether the creature fits in once its egg is gone. A small fish also needs a track to swim on.</summary>
    private static bool HasRoom(ShipKeeper.Box box, InventoryItem egg, GameObject creature)
    {
        ItemsContainer inside = box.Storage.container;
        if (creature.GetComponent<AquariumFish>() && FishTank.Fish(inside) >= box.Tank.trackObjects.Length)
        {
            return false;
        }
        egg.ignoreForSorting = true;
        try
        {
            return inside.HasRoomFor(CraftData.GetTechType(creature));
        }
        finally
        {
            egg.ignoreForSorting = false;
        }
    }

    // ---------- Hatching ----------

    /// <summary>What comes out of an egg. Null while it is loading, which starts with the first call.</summary>
    private static GameObject Hatchling(CreatureEgg egg)
    {
        string key = KeyOf(egg);
        if (key == null)
        {
            return null;
        }
        if (Hatchlings.TryGetValue(key, out GameObject creature) && creature)
        {
            return creature;
        }
        if (Loading.Add(key))
        {
            CoroutineHost.StartCoroutine(Load(key));
        }
        return null;
    }

    private static IEnumerator Load(string key)
    {
        IPrefabRequest request = PrefabDatabase.GetPrefabForFilenameAsync(key);
        yield return request;
        if (request.TryGetPrefab(out GameObject creature) && creature)
        {
            Hatchlings[key] = creature;
            Loading.Remove(key); // One that can't be loaded isn't tried again, and its egg stays.
        }
    }

    private static bool Hatch(ShipKeeper.Box box, InventoryItem item, Egg egg, GameObject creature)
    {
        ItemsContainer inside = box.Storage.container;
        Pickupable shell = item.item;
        TechType eggType = CraftData.GetTechType(shell.gameObject), kind = CraftData.GetTechType(creature);
        if (!inside.RemoveItem(shell, true))
        {
            return false;
        }
        if (!ItemMaker.Make(box.Storage, MachineRules.ItemId(egg.Id, (int)kind, 0), creature, MakeYoung))
        {
            inside.UnsafeAdd(item);
            return false;
        }
        NitroxBridge.SendGone(egg.Id);
        UnityEngine.Object.Destroy(shell.gameObject);
        bool isNew = KnownTech.Add(eggType, false); // Nitrox tells the others.
        ShipPet.Send(ShipPet.Hatched, box.Id, EggRules.Pack(eggType, kind, isNew));
        Announce(box.Storage.gameObject, eggType, kind, isNew);
        return true;
    }

    /// <summary>
    /// As the game does it at birth in the containment. Its age is written down with it, and says that it is new. But it
    /// has the size it would have when you take it out of there: in a bag or a locker the game never lets one grow.
    /// </summary>
    private static void MakeYoung(GameObject made)
    {
        BagCreatures.MakeReady(made);
        if (made.TryGetComponent(out WaterParkCreature young))
        {
            young.age = 0f;
            SetOutsideSize(young);
        }
    }

    private static void SetOutsideSize(WaterParkCreature creature)
    {
        WaterParkCreatureData data = FishTank.Data(creature);
        if (data && creature.TryGetComponent(out Creature body))
        {
            body.SetScale(data.outsideSize);
        }
    }

    // Postfix on WaterParkCreatureMetadataProcessor.ProcessMetadata(GameObject gameObject, WaterParkCreatureMetadata
    // metadata). It gives a creature the size it would have in the containment, also when it is in a bag or swims in the
    // sea. So one that you took out was tiny in every other game, and in yours too after you joined again.
    public static void Metadata_Postfix(GameObject __0)
    {
        try
        {
            if (__0 && __0.TryGetComponent(out WaterParkCreature creature) && !creature.IsInsideWaterPark())
            {
                SetOutsideSize(creature);
            }
        }
        catch (Exception e)
        {
            Trouble.Note(e);
        }
    }

    /// <summary>Another game let an egg hatch.</summary>
    public static void Heard(Guid tank, long extra)
    {
        EggRules.Unpack(extra, out TechType egg, out TechType creature, out bool isNew);
        GameObject place = NitroxBridge.FindObject(tank);
        if (place)
        {
            Announce(place, egg, creature, isNew);
        }
    }

    private static void Announce(GameObject tank, TechType egg, TechType creature, bool isNew)
    {
        Vector3 at = tank.transform.position;
        if (!_crack)
        {
            _crack = GameSounds.Exists(Crack) ? GameSounds.Asset(Crack) : null;
        }
        bool near = MainCamera.camera && (MainCamera.camera.transform.position - at).sqrMagnitude < HeardFrom * HeardFrom;
        if (near && _crack)
        {
            FMODUWE.PlayOneShot(_crack, at);
        }
        if (isNew)
        {
            // The game's own words, which it says when an egg hatches in the containment.
            GameMessages.Show(Language.main.GetFormat("EggDiscovered", Language.main.Get(egg.AsString())));
        }
        if (near || (Player.main && Player.main.currentSub && Player.main.currentSub == tank.GetComponentInParent<SubRoot>()))
        {
            GameMessages.Show($"Hatched in the aquarium: {Language.main.Get(creature.AsString())}");
        }
    }

    // ---------- What it says when you point at it ----------

    /// <param name="fish">What there is to say about the fish in there, or null.</param>
    internal static string Describe(ShipKeeper.Box box, string fish)
    {
        if (!Wanted || !Able())
        {
            return fish;
        }
        Lines.Clear();
        foreach (InventoryItem item in (IEnumerable<InventoryItem>)box.Storage.container)
        {
            if (item.item && item.item.TryGetComponent(out CreatureEgg it) && Eggs.TryGetValue(it, out Egg egg))
            {
                string name = Language.main.Get(item.item.GetTechType().AsString());
                Lines.Add(new KeyValuePair<string, KeyValuePair<EggRules.State, double>>(name,
                    new KeyValuePair<EggRules.State, double>(egg.State, EggRules.Left(egg.Clock.Progress, _length(it)))));
            }
        }
        return Lines.Count == 0 ? fish : fish == null ? EggRules.Describe(Lines) : $"{EggRules.Describe(Lines)}\n{fish}";
    }
}
