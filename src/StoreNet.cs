using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Everything that is stored in the Cyclops you are in, as one big store, wherever you stand aboard.
///
/// It knows the lockers the ship came with, those you built, and carry-alls that stand aboard. It counts what is in them
/// and moves things between them and your bag. A docked vehicle is only counted. Machines and lockers whose label begins
/// with "Private" or "Mail" are left alone, and so are planters, aquariums and bins.
///
/// There is nothing to see of it here. Whatever shows it reads Rows when Changed is raised, and calls Take, Put,
/// PutAllAway, Undo and Fetch. Each of those begins at once and gives back an order. The order says how far it is and at
/// the end, in its Text, what came of it. Finished is raised then.
///
/// Nitrox shares every move by itself. What goes wrong when both of you move things is put right by StoreWorker and
/// ItemCrossing. The rules are in StockRules, and those three can be tried without the game.
/// </summary>
internal static class StoreNet
{
    private const float LookEvery = 2f, CountEvery = 0.25f; // Seconds.

    private static readonly HookGuard Guard = new("moving things between your bag and the lockers");
    private static readonly World Game = new();
    private static readonly StoreWorker Worker = new(Game);
    private static readonly List<Store> All = new();
    private static readonly List<StockRow> Listed = new(), Low = new();
    private static readonly Dictionary<TechType, StockRow> RowOf = new();
    private static readonly Dictionary<TechType, StoreKind> Kinds = new();
    private static readonly Dictionary<TechType, string[]> Names = new();
    private static readonly List<StorageContainer> BuiltIn = new();
    private static readonly List<IItemsContainer> InVehicle = new();
    private static readonly List<StoreOrder> Done = new();
    private static readonly List<KeyValuePair<TechType, int>> Parts = new();
    private static readonly Dictionary<TechType, int> Wanted = new();
    private static readonly List<ushort> Friends = new();
    private static readonly Func<TechType, int> CountOf = Count;

    private static Store _bag;
    private static VehicleDockingBay _bay;
    private static CyclopsVehicleStorageTerminalManager _terminal;
    private static bool _isAlone;
    private static int _before;
    private static float _lookAt, _countAt, _askAt;

    /// <summary>Something went in or out somewhere, so Rows is behind.</summary>
    internal static bool IsDirty;

    /// <summary>Goes up at once whenever something goes in or out.</summary>
    internal static int Touches;

    // ---------- What there is ----------

    /// <summary>The ship whose stores these are, or null while you are in none.</summary>
    public static SubRoot Ship { get; private set; }

    /// <summary>Goes up when Rows or anything else here has changed. At most four times a second.</summary>
    public static int Version { get; private set; }

    /// <summary>Raised together with Version.</summary>
    public static event Action Changed;

    /// <summary>Raised once for every order, a moment after it ended.</summary>
    public static event Action<StoreOrder> Finished;

    /// <summary>
    /// One row for each kind of thing, by kind and then by name. What ran out while you are aboard stays with a 0, and so
    /// do a few things one always needs.
    /// </summary>
    public static IReadOnlyList<StockRow> Rows => Listed;

    /// <summary>Those rows of which there is less than one wants aboard.</summary>
    public static IReadOnlyList<StockRow> Few => Low;

    /// <summary>The row of this kind of thing, or null when there never was one.</summary>
    public static StockRow Row(TechType type) => RowOf.TryGetValue(type, out StockRow row) ? row : null;

    /// <summary>How many of it can be taken right now. This one is never behind.</summary>
    public static int Count(TechType type)
    {
        int count = 0;
        for (int i = 0; i < All.Count; i++)
        {
            count += All[i].Gives ? All[i].Count(type) : 0;
        }
        return count;
    }

    /// <summary>How many of it are in your bag. What you wear isn't in it.</summary>
    public static int InBag(TechType type) => Bag?.Count(type) ?? 0;

    /// <summary>One new row for each kind of thing in your bag, by kind and then by name.</summary>
    public static void ListBag(List<StockRow> into)
    {
        into.Clear();
        if (Bag == null)
        {
            return;
        }
        foreach (KeyValuePair<TechType, int> kind in Bag.Inside)
        {
            into.Add(new StockRow { Type = kind.Key, Name = Language.main.Get(kind.Key), Kind = Game.KindOf(kind.Key), Count = kind.Value });
        }
        into.Sort(StockRules.Compare);
    }

    /// <summary>How full the lockers are, from 0 to 1. StockRules.FillText puts it into words.</summary>
    public static float Fill { get; private set; }

    /// <summary>Every store of the ship, also those that are only counted. Ask Use before you show one.</summary>
    public static List<Store> Stores => All;

    /// <summary>
    /// Writes into the Holds of every store how many of this it has, for LockerGlow. Private lockers have 0.
    /// </summary>
    /// <returns>How many there are in all.</returns>
    public static int Find(TechType type)
    {
        int all = 0;
        foreach (Store store in All)
        {
            store.Holds = store.IsThere && store.Use != StoreUse.Private && store.Shape ? store.Count(type) : 0;
            all += store.Holds;
        }
        return all;
    }

    // ---------- Moving things ----------

    /// <summary>Takes things out of the lockers into your bag: the fullest batteries and the freshest food first.</summary>
    /// <param name="count">0 for all there are.</param>
    public static StoreOrder Take(TechType type, int count) => Worker.Take(type, count);

    /// <summary>Puts things from your bag into the lockers that suit them best, the worst first.</summary>
    /// <param name="count">0 for all you have, also one in your hand or in a quick slot.</param>
    public static StoreOrder Put(TechType type, int count) => Worker.Put(type, count);

    /// <summary>Puts this very thing from your bag into the locker that suits it best, also out of your hand.</summary>
    public static StoreOrder PutThis(Pickupable thing) => Worker.PutThis(thing, thing.GetTechType());

    /// <summary>
    /// Puts your bag away. Tools, what is in your hands or in a quick slot, a little water, food, first aid and batteries,
    /// and whatever you said with Keep stay with you.
    /// </summary>
    public static StoreOrder PutAllAway() => Worker.PutAllAway();

    /// <summary>Takes back what was put away last. Works for a minute, and in the middle of it too.</summary>
    public static StoreOrder Undo() => Worker.Undo();

    /// <summary>Whether things can be taken and used right now: you are aboard, alive, and not still loading.</summary>
    public static bool CanMove => Game.IsAboard;

    /// <summary>How many things Undo would take back.</summary>
    public static int CanUndo => Worker.CanUndo;

    /// <summary>What is being moved right now, or null.</summary>
    public static StoreOrder Current => Worker.Current;

    /// <summary>Takes what your bag doesn't have yet of all these parts.</summary>
    public static StoreOrder Fetch(IEnumerable<KeyValuePair<TechType, int>> parts) => Worker.Fetch(parts);

    /// <summary>Takes what your bag doesn't have yet of what these recipes need, all of them together.</summary>
    public static StoreOrder FetchFor(params TechType[] recipes)
    {
        var parts = new List<KeyValuePair<TechType, int>>();
        foreach (TechType recipe in recipes)
        {
            AddParts(recipe, parts);
        }
        return Worker.Fetch(parts);
    }

    /// <summary>The same for the recipes you have pinned.</summary>
    public static StoreOrder FetchPinned()
    {
        var parts = new List<KeyValuePair<TechType, int>>();
        for (IEnumerator<TechType> pins = PinManager.GetPins(); pins.MoveNext();)
        {
            AddParts(pins.Current, parts);
        }
        return Worker.Fetch(parts);
    }

    /// <summary>How many things FetchPinned would look for: what your bag still lacks for all of these recipes together.</summary>
    /// <param name="pinned">How many recipes there are.</param>
    public static int MissingParts(out int pinned)
    {
        pinned = 0;
        Parts.Clear();
        Wanted.Clear();
        for (IEnumerator<TechType> pins = PinManager.GetPins(); pins.MoveNext(); pinned++)
        {
            AddParts(pins.Current, Parts);
        }
        foreach (KeyValuePair<TechType, int> part in Parts)
        {
            Wanted[part.Key] = (Wanted.TryGetValue(part.Key, out int before) ? before : 0) + part.Value;
        }
        int missing = 0;
        foreach (KeyValuePair<TechType, int> part in Wanted)
        {
            missing += Math.Max(0, part.Value - InBag(part.Key));
        }
        return missing;
    }

    private static void AddParts(TechType recipe, List<KeyValuePair<TechType, int>> into)
    {
        ReadOnlyCollection<Ingredient> parts = TechData.GetIngredients(recipe);
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            into.Add(new KeyValuePair<TechType, int>(parts[i].techType, parts[i].amount));
        }
    }

    /// <summary>
    /// Uses up one of these right where it lies, for a crafter: the emptiest battery first. See StoreWorker.UseUp.
    /// </summary>
    /// <returns>The locker it was in, or null when there is none that can be used.</returns>
    public static Store UseUp(TechType type) => (Store)Worker.UseUp(type);

    // ---------- What stays with you ----------

    /// <summary>Whether you said that this kind of thing stays in your bag.</summary>
    public static bool IsKept(TechType type) => HomeMemory.Mine.Kept.Get(KeptId(type)) != null;

    /// <summary>Says so, for this PC and from now on.</summary>
    public static void Keep(TechType type, bool stays)
    {
        if (stays ? HomeMemory.Mine.Kept.Put(KeptId(type), type.AsString()) : HomeMemory.Mine.Kept.Remove(KeptId(type)))
        {
            HomeMemory.Changed();
            IsDirty = true;
        }
    }

    /// <summary>The file lists everything under an id. The number of a kind never changes.</summary>
    internal static Guid KeptId(TechType type) => new((int)type, 0x6B65, 0x7074, 1, 0, 0, 0, 0, 0, 0, 0);

    // ---------- Running ----------

    /// <summary>Called every frame, once Nitrox has loaded.</summary>
    public static void Tick()
    {
        SubRoot ship = Guard.On ? ShipLife.Aboard() : null;
        ship = ship && MayRun() ? ship : null;
        if (!ReferenceEquals(ship, Ship))
        {
            Reset();
            Ship = ship;
        }
        if (!ship)
        {
            return;
        }
        float now = Time.unscaledTime;
        if (now >= _lookAt)
        {
            _lookAt = now + LookEvery;
            LookAround(ship);
        }
        Worker.Tick(Time.unscaledDeltaTime);
        if (IsDirty && now >= _countAt)
        {
            _countAt = now + CountEvery;
            IsDirty = false;
            CountAll();
            Version++;
            Changed?.Invoke();
        }
        Report();
    }

    /// <summary>In a session, or when you play alone. Not while you are still joining one.</summary>
    private static bool MayRun()
    {
        if (ShipHome.InSession)
        {
            _isAlone = false;
        }
        else if (Time.unscaledTime >= _askAt)
        {
            _askAt = Time.unscaledTime + LookEvery;
            _isAlone = NitroxBridge.Stores.IsAlone();
        }
        return ShipHome.InSession || _isAlone;
    }

    /// <summary>You left the ship, or the session ended.</summary>
    public static void Reset()
    {
        Worker.Reset();
        Report();
        foreach (Store store in All)
        {
            store.Forget();
        }
        All.Clear();
        _bag?.Forget();
        _bag = null;
        BuiltIn.Clear();
        Listed.Clear();
        Low.Clear();
        RowOf.Clear();
        Names.Clear();
        _bay = null;
        _terminal = null;
        Ship = null;
        Fill = 0f;
        _lookAt = _countAt = 0f;
        IsDirty = false;
        Version++;
    }

    private static void Report()
    {
        Worker.TakeFinished(Done);
        for (int i = 0; i < Done.Count; i++)
        {
            Finished?.Invoke(Done[i]);
        }
        Done.Clear();
    }

    private static Store Bag
    {
        get
        {
            ItemsContainer box = Inventory.main ? Inventory.main.container : null;
            if (!ReferenceEquals(_bag?.Box, box))
            {
                _bag?.Forget();
                _bag = box == null ? null : new Store(box, null, StoreUse.Open);
            }
            return _bag;
        }
    }

    // ---------- Looking for stores ----------

    /// <summary>Every two seconds: what holds things in this ship now, what is written on it, and who is there.</summary>
    private static void LookAround(SubRoot ship)
    {
        if (BuiltIn.Count == 0)
        {
            foreach (CyclopsLocker locker in ship.GetComponentsInChildren<CyclopsLocker>(true))
            {
                if (locker.TryGetComponent(out StorageContainer storage))
                {
                    BuiltIn.Add(storage);
                }
            }
            _bay = ship.GetComponentInChildren<VehicleDockingBay>(true);
            _terminal = ship.GetComponentInChildren<CyclopsVehicleStorageTerminalManager>(true);
        }
        foreach (Store store in All)
        {
            store.Seen = false;
        }
        foreach (StorageContainer storage in BuiltIn)
        {
            if (storage)
            {
                See(storage.container, storage, StoreUse.Open);
            }
        }
        LookIn(ship.transform);
        Transform modules = ship.GetModulesRoot();
        if (modules && modules != ship.transform)
        {
            LookIn(modules);
        }
        LookInVehicle();
        for (int i = All.Count - 1; i >= 0; i--)
        {
            if (All[i].Seen)
            {
                All[i].ReadLabel();
            }
            else
            {
                All[i].Forget();
                All.RemoveAt(i);
                IsDirty = true;
            }
        }
        LookWhoComesBefore();
    }

    /// <summary>
    /// What the players built, and the carry-alls they put down. Plants grow in a storage as well, fish swim in one, and a
    /// bin eats what is in it.
    /// </summary>
    private static void LookIn(Transform parent)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.TryGetComponent(out Constructable built))
            {
                if (built.TryGetComponent(out StorageContainer storage) && IsWhole(built, storage.container)
                    && !built.TryGetComponent(out Planter _) && !built.TryGetComponent(out Aquarium _) && !built.TryGetComponent(out Trashcan _))
                {
                    See(storage.container, storage, StoreUse.Open);
                }
            }
            else if (child.TryGetComponent(out Pickupable loose)
                && child.GetComponentInChildren<PickupableStorage>(true) is var carryAll && carryAll && carryAll.storageContainer)
            {
                See(carryAll.storageContainer.container, loose, StoreUse.CarryAll);
            }
        }
    }

    /// <summary>One that was whole and is being taken apart stays until it is gone. A thing in it would have to be saved.</summary>
    private static bool IsWhole(Constructable built, ItemsContainer box) => built.constructed || StoreOf(box) != null;

    private static void LookInVehicle()
    {
        Vehicle vehicle = _bay ? _bay.GetDockedVehicle() : null;
        if (!vehicle)
        {
            return;
        }
        vehicle.GetAllStorages(InVehicle);
        foreach (IItemsContainer inside in InVehicle)
        {
            See(inside as ItemsContainer, vehicle, StoreUse.Vehicle);
        }
        InVehicle.Clear();
        if (vehicle is Exosuit suit && suit.storageContainer)
        {
            See(suit.storageContainer.container, vehicle, StoreUse.Vehicle);
        }
    }

    private static void See(ItemsContainer box, Component thing, StoreUse use)
    {
        if (box == null)
        {
            return;
        }
        Store store = StoreOf(box);
        if (store == null)
        {
            store = new Store(box, thing, use);
            Measure(store);
            All.Add(store);
            IsDirty = true;
        }
        store.Seen = true;
    }

    private static Store StoreOf(ItemsContainer box)
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (ReferenceEquals(All[i].Box, box))
            {
                return All[i];
            }
        }
        return null;
    }

    /// <summary>What lights up: the door of a built-in locker, the whole of one that was built, and for a vehicle the
    /// screen in the bay where you open its storage.</summary>
    private static void Measure(Store store)
    {
        store.Shape = store.Thing.transform;
        store.Size = new Vector3(0.6f, 0.8f, 0.4f);
        if (store.Thing is Vehicle)
        {
            if (_terminal)
            {
                store.Shape = _terminal.seamothVehicleScreen.transform;
                Vector3 scale = store.Shape.lossyScale;
                store.Size = new Vector3(0.9f / scale.x, 0.6f / scale.y, 0.1f / scale.z);
            }
            return;
        }
        MeshFilter door = store.Thing.TryGetComponent(out CyclopsLocker locker) && locker.rotateTarget
            ? locker.rotateTarget.GetComponentInChildren<MeshFilter>(true) : null;
        if (door && door.sharedMesh)
        {
            store.Shape = door.transform;
            store.Middle = door.sharedMesh.bounds.center;
            store.Size = door.sharedMesh.bounds.size;
            return;
        }
        float largest = 0f;
        foreach (BoxCollider box in store.Thing.GetComponentsInChildren<BoxCollider>(true))
        {
            Vector3 size = Vector3.Scale(box.size, box.transform.lossyScale);
            float room = Mathf.Abs(size.x * size.y * size.z);
            if (!box.isTrigger && room > largest)
            {
                largest = room;
                store.Shape = box.transform;
                store.Middle = box.center;
                store.Size = box.size;
            }
        }
    }

    /// <summary>The two of you take from different ends, so that you rarely reach for the same battery.</summary>
    private static void LookWhoComesBefore()
    {
        _before = 0;
        if (NitroxBridge.InSession(out ushort me))
        {
            NitroxBridge.RemotePlayerIds(Friends);
            foreach (ushort friend in Friends)
            {
                _before += friend < me ? 1 : 0;
            }
        }
    }

    // ---------- Counting ----------

    private static void CountAll()
    {
        foreach (StockRow row in Listed)
        {
            row.Count = row.Lockers = row.Elsewhere = 0;
        }
        int known = Listed.Count, used = 0, cells = 0;
        foreach (Store store in All)
        {
            StoreUse use = store.Use;
            if (use == StoreUse.Private || !store.IsThere)
            {
                continue;
            }
            if (use == StoreUse.Open)
            {
                used += store.UsedCells;
                cells += store.Cells;
            }
            foreach (KeyValuePair<TechType, int> kind in store.Inside)
            {
                StockRow row = RowFor(kind.Key);
                if (store.Gives)
                {
                    row.Count += kind.Value;
                    row.Lockers++;
                }
                else
                {
                    row.Elsewhere += kind.Value;
                }
            }
        }
        Fill = cells > 0 ? (float)used / cells : 0f;
        foreach (Need need in StockRules.Needs)
        {
            if (need.Shown != TechType.None)
            {
                RowFor(need.Shown);
            }
        }
        if (Listed.Count != known)
        {
            Listed.Sort(StockRules.Compare);
        }
        Low.Clear();
        foreach (StockRow row in Listed)
        {
            row.IsFew = StockRules.NeedOf(row.Type) is Need need && StockRules.IsFew(need, CountOf);
            if (row.IsFew)
            {
                Low.Add(row);
            }
        }
    }

    private static StockRow RowFor(TechType type)
    {
        if (!RowOf.TryGetValue(type, out StockRow row))
        {
            row = new StockRow { Type = type, Name = Language.main.Get(type), Kind = Game.KindOf(type) };
            RowOf.Add(type, row);
            Listed.Add(row);
        }
        return row;
    }

    /// <summary>What kind of thing it is, worked out from the first one that is seen of it.</summary>
    internal static void Learn(TechType type, ItemsContainer box)
    {
        if (!Kinds.ContainsKey(type) && box.GetItems(type) is IList<InventoryItem> some && some.Count > 0 && some[0].item)
        {
            GameObject one = some[0].item.gameObject;
            Kinds[type] = StockRules.KindOf(type, new ThingTraits
            {
                Group = GroupOf(type),
                IsWearable = TechData.GetEquipmentType(type) != EquipmentType.None,
                IsEatable = one.GetComponent<Eatable>(),
                IsAlive = one.GetComponent<Creature>() || one.GetComponent<CreatureEgg>() || one.GetComponent<WaterParkCreature>(),
                IsPlant = one.GetComponent<Plantable>(),
                IsPlaced = one.GetComponent<PlaceTool>(),
            });
        }
    }

    private static TechGroup? GroupOf(TechType type) =>
        CraftData.GetBuilderIndex(type, out TechGroup group, out _, out _) ? group : null;

    /// <summary>One thing as the rules want to know it. False for one that can't be moved, because Nitrox doesn't know it.</summary>
    internal static bool Describe(InventoryItem entry, out Piece piece)
    {
        Pickupable item = entry.item;
        TechType type = item.GetTechType();
        Guid id = default;
        bool isKnown = _isAlone || NitroxBridge.TryGetId(item.gameObject, out id);
        Inventory mine = Inventory.main;
        bool isMine = ReferenceEquals(entry.container, mine.container);
        piece = new Piece
        {
            Thing = item,
            Type = type,
            Worth = WorthOf(item),
            Order = BitConverter.ToUInt64(id.ToByteArray(), 0),
            InUse = isMine && (mine.GetHeld() == item || mine.quickSlots.GetSlotByItem(entry) >= 0
                || HandCarry.Item(0) == item || HandCarry.Item(1) == item || Throws.IsLoose(item)),
            IsTool = Game.KindOf(type) == StoreKind.Tools && item.GetComponent<PlayerTool>(),
        };
        return isKnown;
    }

    private static float WorthOf(Pickupable item)
    {
        if (item.GetComponent<IBattery>() is IBattery battery)
        {
            return battery.charge;
        }
        if (item.TryGetComponent(out EnergyMixin energy))
        {
            return energy.charge;
        }
        if (item.TryGetComponent(out Oxygen tank))
        {
            return tank.oxygenAvailable;
        }
        if (item.TryGetComponent(out FireExtinguisher foam))
        {
            return foam.fuel;
        }
        return item.TryGetComponent(out Eatable food) ? food.GetFoodValue() + food.GetWaterValue() : 0f;
    }

    // ---------- What ItemCrossing sees ----------

    /// <summary>You put this somewhere, with a button or by hand, or this game said once more that it lies there.</summary>
    internal static void NotePut(Pickupable thing, ItemsContainer box)
    {
        if (StoreOf(box) is Store store)
        {
            Worker.NotePut(thing, thing.GetTechType(), store);
        }
    }

    /// <summary>A friend put this somewhere.</summary>
    internal static void NoteTold(Pickupable thing, ItemsContainer box, bool isMyBag)
    {
        if (isMyBag && Ship)
        {
            Worker.NoteGiven(thing, thing.GetTechType());
        }
        else if (StoreOf(box) is Store store)
        {
            store.FriendAt = Time.unscaledTime;
        }
    }

    /// <summary>A friend leaves with something in their bag that was yours in their game, see StoreWorker.TakeBack.</summary>
    /// <param name="mine">Where you had it.</param>
    internal static void TakeBack(Pickupable thing, ItemsContainer theirBag, ItemsContainer mine)
    {
        var from = new Store(theirBag, null, StoreUse.Open);
        Worker.TakeBack(thing, thing.GetTechType(), from, mine == null ? null : StoreOf(mine));
        from.Forget();
    }

    // ---------- What the worker needs from the game ----------

    private sealed class World : IStoreWorld
    {
        public IReadOnlyList<Shelf> Shelves => All;
        Shelf IStoreWorld.Bag => Bag;
        public bool IsAboard => Guard.On && Ship && Bag != null && Player.main && Player.main.IsAlive() && !WaitScreen.IsWaiting;
        public bool WouldShare => _isAlone || NitroxBridge.Machines.WouldShare();
        public int Before => _before;
        public string NameOf(TechType type) => Language.main.Get(type);
        public int CellsOf(TechType type) => TechData.GetItemSize(type) is var size ? size.x * size.y : 1;
        public bool IsKept(TechType type) => StoreNet.IsKept(type);
        public bool MakesMachine(Dictionary<TechType, int> inside) => ShipMachines.WouldStart(inside);

        // A kind of thing that nobody has seen here yet has only its place in the game's lists.
        public StoreKind KindOf(TechType type) => Kinds.TryGetValue(type, out StoreKind kind) ? kind
            : StockRules.KindOf(type, new ThingTraits
            {
                Group = GroupOf(type), IsWearable = TechData.GetEquipmentType(type) != EquipmentType.None,
            });

        public string[] WordsOf(TechType type)
        {
            if (!Names.TryGetValue(type, out string[] words))
            {
                Names[type] = words = StockRules.WordsOf(NameOf(type));
            }
            return words;
        }

        public bool Move(object thing, Shelf from, Shelf to, bool force)
        {
            var item = thing as Pickupable;
            if (!Guard.On || !item || !(from is Store source) || !(to is Store target) || !source.Has(item))
            {
                return false;
            }
            try
            {
                return Move(item, source, target, force);
            }
            catch (Exception e)
            {
                Guard.Failed(e);
                return target.Has(item);
            }
        }

        private static bool Move(Pickupable item, Store source, Store target, bool force)
        {
            IItemsContainer from = source.Box, to = target.Box;
            if (!force && (!from.AllowedToRemove(item, false) || !to.AllowedToAdd(item, false) || !target.Box.HasRoomFor(item)))
            {
                return false;
            }
            Inventory mine = Inventory.main;
            if (ReferenceEquals(source.Box, mine.container))
            {
                LetGo(item);
            }
            bool isToMe = ReferenceEquals(target.Box, mine.container);
            if (isToMe)
            {
                item.destroyOnDeath = false; // The same the game does with everything in your bag when you come aboard.
            }
            int slot = mine.quickSlots.GetActiveSlotID();
            if (force)
            {
                target.Box.UnsafeAdd(new InventoryItem(item)); // A new entry takes the thing out of where it was.
            }
            else if (!to.AddItem(Store.EntryOf(item)))
            {
                return false;
            }
            if (isToMe && mine.quickSlots.GetActiveSlotID() != slot)
            {
                // The game draws the first tool of its kind when your hand is empty. With a button it only goes into the bag.
                if (slot < 0)
                {
                    mine.quickSlots.Deselect();
                }
                else
                {
                    mine.quickSlots.Select(slot);
                }
            }
            return true;
        }

        // Nitrox tells the others only about things it knows. Another one would be back after the next start, so it isn't
        // in any list, see Describe.
        public bool UseUp(object thing, Shelf from)
        {
            var item = thing as Pickupable;
            if (!Guard.On || !item || !(from is Store store) || !store.Has(item)
                || !((IItemsContainer)store.Box).AllowedToRemove(item, false)
                || (!_isAlone && !(NitroxBridge.TryGetId(item.gameObject, out Guid id) && NitroxBridge.Stores.SayUsedUp(id))))
            {
                return false;
            }
            try
            {
                store.Box.RemoveItem(item, true);
            }
            catch (Exception e)
            {
                Guard.Failed(e);
            }
            UnityEngine.Object.Destroy(item.gameObject); // In any case. For everyone else it is gone by now.
            return true;
        }

        /// <summary>Out of your hands before it leaves your bag, and a tank says how much air is in it.</summary>
        private static void LetGo(Pickupable item)
        {
            if (Inventory.main.GetHeld() == item)
            {
                Inventory.main.quickSlots.DeselectImmediate();
            }
            for (int hand = 0; hand < 2; hand++)
            {
                if (InHand.Carried(hand) == item)
                {
                    InHand.PutAway(hand);
                }
            }
            if (item.TryGetComponent(out Oxygen tank))
            {
                TankAir.TakenOff_Postfix(tank);
            }
        }
    }
}
