using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>One locker, carry-all or vehicle aboard that holds things, or the bag of a player.</summary>
internal sealed class Store : Shelf
{
    private const float FriendStays = 3f; // Seconds.
    private const int LeftForFriend = 3;

    private static readonly List<Vector2int> Nothing = new();
    private static AccessTools.FieldRef<Pickupable, InventoryItem> _entry;

    public readonly ItemsContainer Box;

    /// <summary>What it is part of. Gone when that is taken apart, sunk or undocked. Null for a bag.</summary>
    public readonly Component Thing;

    /// <summary>With the size and middle in its own axes: what lights up, see LockerGlow.</summary>
    public Transform Shape;
    public Vector3 Middle, Size;

    /// <summary>The label of a wall locker or a waterproof one. The other ones have none.</summary>
    public uGUI_SignInput Sign;

    /// <summary>How many it has of the thing that was asked for last, see StoreNet.Find.</summary>
    public int Holds;

    internal bool Seen;
    internal float FriendAt = float.NegativeInfinity; // When a friend last put something in.

    private readonly StoreUse _use;
    private readonly Constructable _built;
    private readonly Pickupable _carryAll;
    private bool _isMachine, _isPrivate;
    private bool? _isOver;

    /// <param name="thing">Null for a bag.</param>
    public Store(ItemsContainer box, Component thing, StoreUse use)
    {
        Box = box;
        Thing = thing;
        _use = use;
        if (thing)
        {
            _built = thing.GetComponent<Constructable>();
            _carryAll = use == StoreUse.CarryAll ? thing as Pickupable : null;
            Sign = use != StoreUse.Vehicle ? thing.GetComponentInChildren<uGUI_SignInput>(true) : null;
            CanBeMachine = Sign && _built && _built.techType == TechType.SmallLocker;
        }
        box.onAddItem += Added;
        box.onRemoveItem += Removed;
        KnownTech.onChanged += Touch; // An unknown egg gets its name where it lies, and nothing goes in or out.
    }

    /// <summary>Nobody asks for it any more.</summary>
    internal void Forget()
    {
        Box.onAddItem -= Added;
        Box.onRemoveItem -= Removed;
        KnownTech.onChanged -= Touch;
    }

    private void Added(InventoryItem item) => Touch();

    private void Removed(InventoryItem item) => Touch();

    private void Touch()
    {
        IsStale = true;
        StoreNet.IsDirty = true;
        StoreNet.Touches++;
    }

    /// <summary>The thing's entry in whatever container it is in. That is how the game knows where it is. Or null.</summary>
    internal static InventoryItem EntryOf(Pickupable thing) =>
        (_entry ??= AccessTools.FieldRefAccess<Pickupable, InventoryItem>("inventoryItem"))(thing);

    public override StoreUse Use
    {
        get
        {
            _ = Inside; // Whether it is a machine changes with what is in it.
            return _isPrivate ? StoreUse.Private : _isMachine ? StoreUse.Machine : _use;
        }
    }

    public override int Spare => Time.unscaledTime - FriendAt < FriendStays ? LeftForFriend : 0;
    public override int Cells => Box.sizeX * Box.sizeY;
    public override bool IsThere => ReferenceEquals(Thing, null)
        || (Thing && (!_built || _built.constructed) && (!_carryAll || !_carryAll.attached));

    public override bool IsOverfull
    {
        get
        {
            int used = UsedCells;
            return _isOver ??= used > Cells || (used > Cells / 2 && !Box.HasRoomFor(Nothing));
        }
    }

    public override bool HasRoomFor(TechType type) => Box.HasRoomFor(type);

    public override bool Has(object thing) => thing is Pickupable item && item && ReferenceEquals(EntryOf(item)?.container, Box);

    public override void List(TechType type, List<Piece> into)
    {
        IList<InventoryItem> all = Box.GetItems(type);
        for (int i = 0; all != null && i < all.Count; i++)
        {
            if (all[i].item && StoreNet.Describe(all[i], out Piece piece))
            {
                into.Add(piece);
            }
        }
    }

    protected override int CountInto(Dictionary<TechType, int> inside)
    {
        int cells = 0;
        foreach (TechType type in Box.GetItemTypes())
        {
            int count = Box.GetCount(type);
            if (count > 0)
            {
                inside[type] = count;
                Vector2int size = TechData.GetItemSize(type);
                cells += count * size.x * size.y;
                StoreNet.Learn(type, Box);
            }
        }
        _isOver = null;
        LookIfMachine(inside);
        return cells;
    }

    /// <summary>Someone may have written on it.</summary>
    internal void ReadLabel()
    {
        if (Sign)
        {
            string text = Sign.text, before = Label;
            SetLabel(text == Language.main.Get(Sign.stringDefaultLabel) ? null : text);
            StoreNet.IsDirty |= Label != before; // It may be private now, or no longer.
            _isPrivate = StockRules.IsPrivate(Label);
            LookIfMachine(Inside);
        }
    }

    // The label goes first: a running burner has fuel in it as well, so it doesn't hold exactly its parts.
    private void LookIfMachine(Dictionary<TechType, int> inside) =>
        _isMachine = CanBeMachine && Sign
            && (MachineRules.ReadLabel(Sign.text, out _) != MachineKind.None || ShipMachines.WouldStart(inside));
}
