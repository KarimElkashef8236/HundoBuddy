using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy;

/// <summary>
/// "Where did we put the titanium?" A list of everything in the Cyclops's lockers, on the wall right after the last
/// locker of the lower deck. Touch a line, and the lockers that hold it light up.
///
/// It counts the built-in lockers, those the players built, and the storage of a vehicle in the bay. The things in them
/// are in every game anyway, because Nitrox shares them, so each game makes its own list, and there is nothing to send.
/// The list only looks. It never moves anything.
///
/// Counting everything takes a moment. So each locker says when something in it changes, and only then it is done again.
/// </summary>
internal static class LockerList
{
    /// <summary>One thing that holds items.</summary>
    internal sealed class Store
    {
        public ItemsContainer Box;
        public Component Thing;    // What it is part of. Gone when that is taken apart, sunk or undocked.
        public Transform Shape;    // With the size and middle in its own axes: what lights up.
        public Vector3 Middle, Size;
        public uGUI_SignInput Sign;
        public bool Seen;
        public int Holds;          // How many of the thing that is looked for.
    }

    private const int Columns = 2, Lines = 5, PerPage = Columns * Lines;
    private const float CountEvery = 0.25f, LookEvery = 2f; // Seconds.
    private const string Hint = "Touch a thing to see where it is.";

    // Metres. From how far away it is kept up to date, and from how near you can touch it.
    private static float _reads = 5f, _touches = 1.6f;

    /// <summary>
    /// Where it hangs, in the ship's axes: the first place where nobody has built something. The bow is at -z.
    ///
    /// On the far side of the corridor, the wall you see is 30 cm behind the one you walk against. Laser and crosshair
    /// stop at that one, so the list hangs in front of it. What the players build stands there as well.
    /// </summary>
    internal static readonly Vector3[] Places =
    {
        new(1.1f, -4.65f, -12.95f), new(-1.24f, -4.65f, -12.95f), new(-1.24f, -4.65f, -14.2f),
        new(-1.24f, -4.65f, -15.5f), new(-1.24f, -4.65f, -16.8f),
    };
    internal static readonly Vector3 Half = new(0.42f, 0.33f, 0.12f);
    internal const float Lean = 0.15f; // The walls lean back a little.

    // In the panel's units of 0.4 mm.
    private const float Width = 2100f, Height = 1700f, RowWidth = 1005f, RowHeight = 212f, RowStep = 232f;

    private sealed class Line
    {
        public WallButton Button;
        public Image Icon;
        public TextMeshProUGUI Name, Count;
        public StoreRow Row;
        public string Hint; // Null when there is nothing on it.
    }

    private static readonly WallPanel Panel = new("HundoBuddyLockerList");
    private static readonly List<Store> Stores = new();
    private static readonly List<StoreRow> Rows = new(), Shown = new();
    private static readonly Dictionary<TechType, StoreRow> Counts = new();
    private static readonly List<Line> LinesShown = new();
    private static readonly List<WallButton> Tabs = new();
    private static readonly List<StorageContainer> BuiltIn = new();
    private static readonly List<IItemsContainer> InVehicle = new();
    private static readonly Collider[] InTheWay = new Collider[32];
    private static readonly OnAddItem Added = Changed;
    private static readonly OnRemoveItem Removed = Changed;

    private static ConfigEntry<bool> _on;
    private static SubRoot _ship;
    private static VehicleDockingBay _bay;
    private static CyclopsVehicleStorageTerminalManager _terminal;
    private static TextMeshProUGUI _foot, _pageText;
    private static StoreGroup _group;
    private static TechType _wanted;
    private static int _page, _place = -1;
    private static bool _dirty, _moved, _failed;
    private static float _countAt, _lookAt, _findAt;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Cyclops", "LockerList", true,
            "Show a list of everything in the Cyclops's lockers on the wall beside them. Touch or click a thing, and the lockers that hold it light up for 15 seconds.");

    public static void Tick()
    {
        SubRoot ship = _on.Value && ShipHome.InSession ? ShipLife.Aboard() : null;
        if (!ReferenceEquals(ship, _ship))
        {
            Reset();
            _ship = ship;
        }
        if (!ship || _failed || !ShipLife.EyesIn(ship, out Vector3 eyes))
        {
            return;
        }
        float now = Time.unscaledTime;
        if (_moved && now >= _findAt)
        {
            _findAt = now + CountEvery;
            _moved = false;
            FindAgain();
        }
        LockerGlow.Tick(now);
        float far = _place < 0 ? NearestPlace(eyes) : (eyes - Places[_place]).magnitude;
        if (far > _reads)
        {
            if (Panel.Exists)
            {
                Panel.Tick(now, near: false);
            }
            return;
        }
        if (now >= _lookAt)
        {
            _lookAt = now + LookEvery;
            LookAround(ship);
            int free = FreePlace(ship);
            if (free != _place || (free >= 0 && !Panel.Exists))
            {
                _place = free;
                _failed = true; // Until you come back aboard. Only when building it throws.
                Build(ship);
                _failed = false;
            }
        }
        if (!Panel.Exists)
        {
            return;
        }
        if (_dirty && now >= _countAt)
        {
            _countAt = now + CountEvery;
            _dirty = false;
            Count();
            Write();
        }
        if (_wanted != TechType.None && !LockerGlow.Shows)
        {
            _wanted = TechType.None;
            Write();
        }
        Panel.Tick(now, far < _touches);
    }

    /// <summary>You left the ship, or the session ended.</summary>
    public static void Reset()
    {
        LockerGlow.Remove();
        Panel.Remove();
        foreach (Store store in Stores)
        {
            Forget(store);
        }
        Stores.Clear();
        BuiltIn.Clear();
        LinesShown.Clear();
        Tabs.Clear();
        Rows.Clear();
        Shown.Clear();
        _ship = null;
        _bay = null;
        _terminal = null;
        _wanted = TechType.None;
        _group = StoreGroup.All;
        _page = 0;
        _place = -1;
        _moved = _failed = false;
        _lookAt = _countAt = _findAt = 0f;
    }

    // ---------- What there is ----------

    private static float NearestPlace(Vector3 eyes)
    {
        float best = float.MaxValue;
        foreach (Vector3 place in Places)
        {
            best = Mathf.Min(best, (eyes - place).magnitude);
        }
        return best;
    }

    /// <summary>The first of the places with nothing built in front of it, or -1.</summary>
    private static int FreePlace(SubRoot ship)
    {
        for (int i = 0; i < Places.Length; i++)
        {
            int hits = Physics.OverlapBoxNonAlloc(ship.transform.TransformPoint(Places[i]), Half, InTheWay,
                ship.transform.rotation * Turn(Places[i]), ~0, QueryTriggerInteraction.Ignore);
            bool free = true;
            for (int hit = 0; hit < hits && free; hit++)
            {
                free = !InTheWay[hit].GetComponentInParent<Constructable>();
            }
            Array.Clear(InTheWay, 0, hits);
            if (free)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>Looks from the middle of the corridor at the wall. Both walls lean back.</summary>
    private static Quaternion Turn(Vector3 place) =>
        Quaternion.LookRotation(new Vector3(place.x > 0f ? 1f : -1f, -Lean, 0f), Vector3.up);

    /// <summary>Every two seconds while you are near: what holds things in this ship now.</summary>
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
        foreach (Store store in Stores)
        {
            store.Seen = false;
        }
        foreach (StorageContainer storage in BuiltIn)
        {
            if (storage)
            {
                See(storage.container, storage);
            }
        }
        LookIn(ship.transform);
        Transform modules = ship.GetModulesRoot();
        if (modules && modules != ship.transform)
        {
            LookIn(modules);
        }
        LookInVehicle();
        for (int i = Stores.Count - 1; i >= 0; i--)
        {
            if (!Stores[i].Seen)
            {
                Forget(Stores[i]);
                Stores.RemoveAt(i);
                _dirty = true;
            }
        }
    }

    /// <summary>What the players built. Plants grow in a storage as well, fish swim in one, and a bin eats what is in it.</summary>
    private static void LookIn(Transform parent)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            if (parent.GetChild(i).TryGetComponent(out Constructable built) && built.constructed
                && built.TryGetComponent(out StorageContainer storage) && !built.TryGetComponent(out Planter _)
                && !built.TryGetComponent(out Aquarium _) && !built.TryGetComponent(out Trashcan _))
            {
                See(storage.container, storage);
            }
        }
    }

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
            See(inside as ItemsContainer, vehicle);
        }
        InVehicle.Clear();
        if (vehicle is Exosuit suit && suit.storageContainer)
        {
            See(suit.storageContainer.container, vehicle);
        }
    }

    private static void See(ItemsContainer box, Component thing)
    {
        if (box == null)
        {
            return;
        }
        foreach (Store known in Stores)
        {
            if (ReferenceEquals(known.Box, box))
            {
                known.Seen = true;
                return;
            }
        }
        var store = new Store { Box = box, Thing = thing, Seen = true };
        Measure(store);
        box.onAddItem += Added;
        box.onRemoveItem += Removed;
        Stores.Add(store);
        _dirty = true;
    }

    private static void Changed(InventoryItem item)
    {
        _dirty = true;
        _moved |= item != null && item.techType == _wanted; // Only then the light has to change.
    }

    private static void Forget(Store store)
    {
        store.Box.onAddItem -= Added;
        store.Box.onRemoveItem -= Removed;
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
        store.Sign = store.Thing.GetComponentInChildren<uGUI_SignInput>(true);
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

    private static void Count()
    {
        Rows.Clear();
        Counts.Clear();
        foreach (Store store in Stores)
        {
            foreach (TechType type in store.Box.GetItemTypes())
            {
                int count = store.Box.GetCount(type);
                if (count <= 0)
                {
                    continue;
                }
                if (!Counts.TryGetValue(type, out StoreRow row))
                {
                    row = new StoreRow { Type = type, Name = Language.main.Get(type), Group = GroupOf(type, store.Box) };
                    Counts.Add(type, row);
                    Rows.Add(row);
                }
                row.Count += count;
            }
        }
        Rows.Sort(StoreRules.Compare);
    }

    private static StoreGroup GroupOf(TechType type, ItemsContainer box)
    {
        CraftData.GetBuilderIndex(type, out TechGroup group, out _, out _);
        IList<InventoryItem> some = box.GetItems(type);
        bool eatable = some != null && some.Count > 0 && some[0].item && some[0].item.TryGetComponent(out Eatable _);
        return StoreRules.GroupOf(type, group, TechData.GetEquipmentType(type) != EquipmentType.None, eatable);
    }

    // ---------- The panel ----------

    private static void Build(SubRoot ship)
    {
        Panel.Remove();
        LinesShown.Clear();
        Tabs.Clear();
        if (_place < 0)
        {
            Plugin.LogOnce("locker-list-place", "There is something on every wall where the list of what is in the lockers could hang, so it isn't shown.");
            return;
        }
        Panel.Open(ship, Places[_place], Turn(Places[_place]), Width, Height);
        const float TabWidth = 325f, TabStep = 341f;
        for (int i = 0; i <= (int)StoreGroup.Other; i++)
        {
            var group = (StoreGroup)i;
            string hint = $"Show: {group}";
            WallButton tab = Panel.Button(new HelmPadLayout.Spot((i - 2.5f) * TabStep, 730f, TabWidth, 175f),
                () => hint, () => Choose(group));
            WallPanel.Text(tab.Plate.Copy.transform, new HelmPadLayout.Spot(0f, 0f, TabWidth - 30f, 150f), 84f, TextAlignmentOptions.Center).text = group.ToString();
            Tabs.Add(tab);
        }
        for (int i = 0; i < PerPage; i++)
        {
            AddLine((i / Lines - 0.5f) * (Width / 2f - 17f), 500f - i % Lines * RowStep);
        }
        AddArrow(-890f, "<", -1);
        AddArrow(890f, ">", 1);
        _foot = WallPanel.Text(Panel.Root, new HelmPadLayout.Spot(0f, -690f, 1450f, 190f), 72f, TextAlignmentOptions.Center);
        _pageText = WallPanel.Text(Panel.Root, new HelmPadLayout.Spot(0f, -815f, 600f, 50f), 44f, TextAlignmentOptions.Center);
        _pageText.color = WallPanel.Faint;
        _dirty = true;
    }

    private static void AddLine(float x, float y)
    {
        var line = new Line();
        line.Button = Panel.Button(new HelmPadLayout.Spot(x, y, RowWidth, RowHeight),
            () => line.Hint, () => Find(line.Row));
        Transform root = line.Button.Plate.Copy.transform;
        line.Icon = WallPanel.Box(root, new HelmPadLayout.Spot(-395f, 0f, 180f, 180f), Color.white);
        line.Icon.preserveAspect = true;
        line.Name = WallPanel.Text(root, new HelmPadLayout.Spot(5f, 0f, 580f, 195f), 80f, TextAlignmentOptions.Left);
        line.Count = WallPanel.Text(root, new HelmPadLayout.Spot(395f, 0f, 185f, 150f), 100f, TextAlignmentOptions.Right);
        LinesShown.Add(line);
    }

    private static void AddArrow(float x, string sign, int by)
    {
        WallButton arrow = Panel.Button(new HelmPadLayout.Spot(x, -715f, 270f, 210f),
            () => StoreRules.Pages(Shown.Count, PerPage) < 2 ? null : by > 0 ? "Next page" : "Page before", () => TurnPage(by));
        WallPanel.Text(arrow.Plate.Copy.transform, new HelmPadLayout.Spot(0f, 0f, 250f, 200f), 150f, TextAlignmentOptions.Center).text = sign;
    }

    private static void Choose(StoreGroup group)
    {
        _group = group;
        _page = 0;
        Write();
    }

    private static void TurnPage(int by)
    {
        _page = StoreRules.Turn(_page, by, StoreRules.Pages(Shown.Count, PerPage));
        Write();
    }

    private static void Write()
    {
        Shown.Clear();
        foreach (StoreRow row in Rows)
        {
            if (StoreRules.IsIn(row, _group))
            {
                Shown.Add(row);
            }
        }
        int pages = StoreRules.Pages(Shown.Count, PerPage);
        _page = Mathf.Min(_page, pages - 1);
        for (int i = 0; i < LinesShown.Count; i++)
        {
            int at = _page * PerPage + i;
            Fill(LinesShown[i], at < Shown.Count ? Shown[at] : null);
        }
        for (int i = 0; i < Tabs.Count; i++)
        {
            Tabs[i].IsChosen = i == (int)_group;
        }
        if (_wanted == TechType.None)
        {
            _foot.text = Rows.Count == 0 ? "The lockers are empty." : Shown.Count == 0 ? "Nothing of this kind." : Hint;
        }
        _pageText.text = pages > 1 ? $"Page {_page + 1} of {pages}" : "";
    }

    private static void Fill(Line line, StoreRow row)
    {
        line.Row = row;
        line.Hint = row == null ? null : $"Where is it? ({row.Name})";
        GameObject root = line.Button.Plate.Copy.gameObject;
        if (root.activeSelf != (row != null))
        {
            root.SetActive(row != null);
        }
        if (row != null)
        {
            line.Icon.sprite = SpriteManager.Get(row.Type);
            line.Name.text = row.Name;
            line.Count.text = row.Count.ToString(CultureInfo.InvariantCulture);
            line.Button.IsChosen = row.Type == _wanted;
        }
    }

    // ---------- Where is it? ----------

    private static void Find(StoreRow row)
    {
        if (row != null && !LightUp(row.Type, row.Name, again: false))
        {
            _dirty = true; // Someone was faster.
        }
    }

    /// <summary>Things were moved while the lockers light up, by you or a friend, wherever you are aboard by now.</summary>
    private static void FindAgain()
    {
        if (LockerGlow.Shows && Panel.Exists && !LightUp(_wanted, Language.main.Get(_wanted), again: true))
        {
            LockerGlow.Remove(); // That was the last one.
        }
    }

    /// <summary>False when there is none left.</summary>
    /// <param name="again">The light goes out when it would have anyway.</param>
    private static bool LightUp(TechType type, string name, bool again)
    {
        if (!ShipLife.EyesIn(_ship, out Vector3 eyes))
        {
            return false;
        }
        Store nearest = null;
        int places = 0, all = 0;
        float best = float.MaxValue, metres = 0f, up = 0f;
        foreach (Store store in Stores)
        {
            store.Holds = store.Thing && store.Shape ? store.Box.GetCount(type) : 0;
            if (store.Holds <= 0)
            {
                continue;
            }
            places++;
            all += store.Holds;
            Vector3 off = _ship.transform.InverseTransformPoint(store.Shape.TransformPoint(store.Middle)) - eyes;
            float walk = StoreRules.Walk(off.magnitude, off.y);
            if (walk < best)
            {
                best = walk;
                nearest = store;
                metres = off.magnitude;
                up = off.y;
            }
        }
        if (nearest == null)
        {
            return false;
        }
        LockerGlow.Show(_ship, Stores, nearest, Panel.Root.position, again);
        _wanted = type;
        string label = nearest.Sign ? ChatText.Literal(ChatText.Clean(nearest.Sign.text ?? "")) : null;
        Write();
        _foot.text = StoreRules.Found(name, all, places, metres, up, label);
        return true;
    }
}
