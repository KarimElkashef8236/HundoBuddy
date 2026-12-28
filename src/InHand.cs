using System;
using System.Text;
using BepInEx.Configuration;
using HarmonyLib;
using HundoBuddy.Tennis;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Anything from your bag in your hand: a bottle of water, a first aid kit, a battery, a tank.
///
/// The game only holds tools and live fish. Everything else exists only as a picture in the PDA, so there was nothing to
/// hand over, to drink from or to clink with. Now you pull a thing off the PDA: point at it, hold the trigger, move the
/// pointer away from the PDA and let go. The PDA closes and the thing is in your right hand.
///
/// The game drops into the water what is let go left or right of the PDA. In VR your hand gets it instead. The PDA still
/// has a button for dropping, and shows it wherever that is allowed.
///
/// It stays there without holding a button, because the grips swim up and down. B puts it away. So does everything that
/// needs the hand: drawing a tool, opening the PDA (for the left one), a steering wheel or a table tennis bat. The thing
/// itself never leaves your bag (see HandCarry), so putting it away can't fail and nothing can get lost.
/// </summary>
internal static class InHand
{
    private static readonly object Me = new(); // Who sits in the hand, for the desk.
    private static readonly bool[] Mine = new bool[2];
    private static readonly HookGuard Pulling = new("pulling a thing off the PDA"), Hint = new("the hint in the PDA");

    // From one palm to the other, in metres, to pass a thing from hand to hand.
    private static float _reach = 0.2f;

    private static ConfigEntry<bool> _on;
    private static AccessTools.FieldRef<PDA, int> _drawnLater; // The slot the PDA draws again when it closes.
    private static InventoryItem _pulled;
    private static int _lastSlot; // The quick slot that was used last.

    public static void Bind(ConfigFile config) => _on = config.Bind("Together", "ThingsInYourHand", true,
        "VR: pull anything off the PDA to take it in your hand. Point at it, hold the trigger, move off the PDA and let go. B puts it back in your bag. "
        + "To drop something into the water, use the button that the PDA shows for it.");

    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Game, "uGUI_ItemIcon", "OnEndDrag", typeof(InHand), prefix: nameof(EndDrag_Prefix));
            Hooks.Add(Hooks.Game, "uGUI_ItemDropTarget", "OnDrop", typeof(InHand), prefix: nameof(Drop_Prefix));
            Hooks.Add(Hooks.Game, "uGUI_ItemDropTarget", "OnDragHoverStay", typeof(InHand), prefix: nameof(DropSign_Prefix));
            Hooks.Add(Hooks.Game, "TooltipFactory", "ItemActions", typeof(InHand), postfix: nameof(ItemActions_Postfix));
            HandDesk.Add("a thing in your other hand", new OtherHand());
            DragStart.Register();
        }
    }

    /// <summary>Whether this version of the game has what's needed.</summary>
    internal static bool Resolve()
    {
        _drawnLater ??= AccessTools.FieldRefAccess<PDA, int>("prevQuickSlot");
        return _drawnLater != null;
    }

    // ---------- What is in your hands ----------

    /// <summary>What this hand carries of the things the game can't hold, or null.</summary>
    public static Pickupable Carried(int hand) => Mine[hand] ? HandCarry.Item(hand) : null;

    public static bool Carries(int hand) => Mine[hand];

    /// <summary>For your friends: fingers around what you carry, though no button is pressed.</summary>
    public static void CloseFingers(FingerCurls mine)
    {
        for (int hand = 0; hand < Mine.Length; hand++)
        {
            if (Mine[hand])
            {
                Array.Copy(HelmWheelHands.Grip, hand == 0 ? mine.Left : mine.Right, FingerCurls.PerHand);
                mine.Flags |= hand == 0 ? HandCodec.FlagLeft : HandCodec.FlagRight;
            }
        }
    }

    /// <summary>What is in this hand: something carried or, in the right one, what the game itself holds. Or null.</summary>
    public static Pickupable Thing(int hand)
    {
        Pickupable carried = Carried(hand);
        return carried || hand == 0 || !Inventory.main ? carried : Inventory.main.GetHeld();
    }

    /// <summary>Whether this hand is empty and could keep something. What it holds on to comes first.</summary>
    public static bool IsFree(int hand) =>
        HandDesk.Occupant(hand) == null && !HandDesk.Holds(hand) && !ShipHands.IsHolding(hand == 0)
        && !HelmWheel.IsHolding(hand == 0) && MayCarry(hand) && HandCarry.Free(hand);

    /// <summary>Puts something from your bag into a hand, where it stays. False when that hand has no room for it.</summary>
    public static bool Put(int hand, Pickupable item)
    {
        if (!IsFree(hand) || HandCarry.InBag(item) == null || !HandDesk.Occupy(hand, Me))
        {
            return false;
        }
        HandCarry.Take(hand, item);
        Mine[hand] = true;
        return true;
    }

    /// <summary>
    /// Puts something from your bag into a hand the best way there is. What the game can hold it holds itself, in the right
    /// hand, or a tool in it would do nothing.
    /// </summary>
    public static void PutBest(int hand, InventoryItem entry)
    {
        if (HandDesk.Holds(hand))
        {
            return; // It stays in the bag.
        }
        if (hand == 1 && !Inventory.main.GetHeld() && FindSlot(entry, out int slot))
        {
            QuickSlots slots = Inventory.main.quickSlots;
            if (slots.GetActiveSlotID() != slot) // Choosing it a second time would put it away.
            {
                slots.Select(slot);
            }
        }
        else
        {
            Put(hand, entry.item);
        }
    }

    /// <summary>The hand is empty again. The thing is still in your bag, unless somebody took it out.</summary>
    public static void PutAway(int hand)
    {
        if (!Mine[hand])
        {
            return;
        }
        Mine[hand] = false;
        HandCarry.Drop(hand);
        HandDesk.Vacate(hand, Me);
    }

    private static bool MayCarry(int hand)
    {
        Player player = Player.main;
        if (!ShipHome.InSession || !player || !Inventory.main || !XRSettings.enabled || WaitScreen.IsWaiting || !player.IsAlive()
            || player.currentMountedVehicle || TennisStand.IsHeld) // One hand has the bat there, and the other one the ball.
        {
            return false;
        }
        Player.Mode mode = player.GetMode();
        return mode is Player.Mode.Normal or Player.Mode.Sitting && !(hand == 0 && UsesPda(player));
    }

    private static bool UsesPda(Player player)
    {
        PDA pda = player.GetPDA();
        return pda && pda.isInUse;
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (!Hooks.SubmersedVr || !Inventory.main || !Player.main)
        {
            return;
        }
        int slot = Inventory.main.quickSlots.GetActiveSlotID();
        _lastSlot = slot >= 0 ? slot : _lastSlot;
        if (_pulled != null)
        {
            InventoryItem pulled = _pulled;
            _pulled = null;
            TakeOff(pulled);
        }
        if ((Mine[0] || Mine[1]) && PressesB())
        {
            for (int hand = 0; hand < Mine.Length; hand++)
            {
                if (Mine[hand])
                {
                    PutAway(hand);
                    Haptics.Buzz((Haptics.Hand)hand, 0.04f, 60f, 0.4f);
                }
            }
        }
        for (int hand = 0; hand < Mine.Length; hand++)
        {
            if (Mine[hand] && (!ReferenceEquals(HandDesk.Occupant(hand), Me) || !MayCarry(hand) || !HandCarry.Item(hand)
                || HandCarry.Item(hand) == Inventory.main.GetHeld() || !HandCarry.Keep(hand)))
            {
                PutAway(hand);
            }
        }
    }

    // On a chair B stands up, and in the PDA it goes back. The game doesn't hear of this press (see ButtonReferee), so the
    // tool in your other hand stays there until the next one.
    private static bool PressesB() =>
        Player.main.GetMode() == Player.Mode.Normal && HelmControls.HandsFree() && !UsesPda(Player.main) && HelmInput.B.Down();

    public static void Reset()
    {
        PutAway(0);
        PutAway(1);
        _pulled = null;
    }

    // ---------- Off the PDA ----------

    /// <summary>Whether your hand gets what is dragged off the PDA now. From a locker it has to go into your bag first.</summary>
    private static bool ComesToHand(InventoryItem item)
    {
        if (item == null || !Pulling.On || !_on.Value || !ShipHome.InSession || !XRSettings.enabled)
        {
            return false;
        }
        try
        {
            return Inventory.main && item.container == Inventory.main.container && MayCarry(1);
        }
        catch (Exception e)
        {
            Pulling.Failed(e);
            return false;
        }
    }

    // Prefix on uGUI_ItemDropTarget.OnDrop(eventData). To the left and right of the PDA the game has an invisible surface,
    // each as wide as the PDA itself, and what is let go there falls into the water. So that is where your pointer is.
    public static bool Drop_Prefix()
    {
        InventoryItem item = ItemDragManager.draggedItem;
        if (!ComesToHand(item))
        {
            return true;
        }
        _pulled = item; // Closing the PDA in the middle of its own work would confuse it.
        ItemDragManager.DragStop();
        return false;
    }

    // Prefix on uGUI_ItemDropTarget.OnDragHoverStay(eventData), which shows the sign for dropping there.
    public static bool DropSign_Prefix() => !ComesToHand(ItemDragManager.draggedItem);

    // Prefix on uGUI_ItemIcon.OnEndDrag(eventData): the trigger opens after a thing was dragged. The game forgets which one
    // it was in there. Whatever takes things that are dropped on it has had its turn already. Above and below the PDA, and
    // further out to the sides, there is nothing.
    public static void EndDrag_Prefix(PointerEventData __0)
    {
        InventoryItem item = ItemDragManager.draggedItem;
        if (!ComesToHand(item))
        {
            return;
        }
        try
        {
            if (IsBesidePda(__0.pointerCurrentRaycast.gameObject))
            {
                _pulled = item;
            }
        }
        catch (Exception e)
        {
            Pulling.Failed(e);
        }
    }

    // The whole PDA catches the pointer, also between two icons. So a pointer that hits nothing is not on it.
    private static bool IsBesidePda(GameObject pointsAt)
    {
        PDA pda = Player.main.GetPDA();
        return pda && pda.isInUse && (!pointsAt
            || (!pointsAt.transform.IsChildOf(pda.ui.transform) && !ExecuteEvents.GetEventHandler<IDropHandler>(pointsAt)));
    }

    private static void TakeOff(InventoryItem entry)
    {
        PDA pda = Player.main.GetPDA();
        if (!entry.item || entry.container != Inventory.main.container || !pda || !pda.isInUse || !MayCarry(1) || !Resolve())
        {
            return;
        }
        if (HandDesk.Holds(1)) // You hang on to something with it, or pull a friend.
        {
            RefusedPress.Buzz();
            return;
        }
        PutAway(1);
        if (FindSlot(entry, out int slot))
        {
            _drawnLater(pda) = slot;
        }
        else if (Put(1, entry.item))
        {
            _drawnLater(pda) = -1; // Not the tool from before: there is something in that hand.
        }
        else
        {
            RefusedPress.Buzz();
            return;
        }
        pda.Close();
        Haptics.Buzz(Haptics.Hand.Right, 0.06f, 100f, 0.6f);
    }

    /// <summary>
    /// The quick slot of something the game itself can hold. It gets an empty one when it has none. With all of them full it
    /// gets the one that was used last: without a slot a tool in your hand would be a picture that does nothing. A live fish
    /// can wait for an empty one. It is as good without.
    /// </summary>
    private static bool FindSlot(InventoryItem entry, out int slot)
    {
        slot = -1;
        if (!entry.isBindable)
        {
            return false;
        }
        QuickSlots slots = Inventory.main.quickSlots;
        slot = slots.GetSlotByItem(entry);
        for (int i = 0; slot < 0 && i < slots.GetSlotCount(); i++)
        {
            if (slots.GetSlotItem(i) == null)
            {
                slots.Bind(i, entry);
                slot = slots.GetSlotByItem(entry);
            }
        }
        if (slot < 0 && slots.GetSlotCount() > 0 && !entry.item.GetComponent<Creature>())
        {
            int used = Mathf.Clamp(_lastSlot, 0, slots.GetSlotCount() - 1);
            Pickupable before = slots.GetSlotItem(used)?.item;
            slots.Bind(used, entry);
            slot = slots.GetSlotByItem(entry);
            if (slot >= 0 && before)
            {
                string name = Language.main.Get(before.GetTechType().AsString());
                GameMessages.Show($"Your quick slots were full. {name} made room for this.");
            }
        }
        return slot >= 0;
    }

    // Postfix on TooltipFactory.ItemActions(text, item), which lists what the buttons do with it. In the game's own style.
    public static void ItemActions_Postfix(StringBuilder __0, InventoryItem __1)
    {
        if (!Hint.On || !_on.Value || !ShipHome.InSession)
        {
            return;
        }
        try
        {
            if (__1 != null && XRSettings.enabled && Inventory.main && __1.container == Inventory.main.container)
            {
                __0.Append(__0.Length > 0 ? "\n" : "")
                    .Append("<size=20><color=#ffffffff>Drag it off the PDA</color> - <color=#00ffffff>Take it in your hand</color></size>");
            }
        }
        catch (Exception e)
        {
            Hint.Failed(e);
        }
    }

    // ---------- From hand to hand ----------

    /// <summary>What your other hand carries. Close your grip on it, and this hand has it.</summary>
    private sealed class OtherHand : Grab
    {
        public override int Rank => HandDesk.Thing;

        public override bool Ready(Player player) => Mine[0] || Mine[1];

        public override float Distance(int hand, HandPlace at) =>
            Mine[1 - hand] && HelmWheelHands.TryWrist(1 - hand, out Vector3 wrist, out Quaternion turn)
                ? HandReach.Within(Vector3.Distance(wrist + turn * HelmWheelHands.Palm(1 - hand), at.Palm), _reach)
                : float.MaxValue;

        public override bool Take(int hand, HandPlace at)
        {
            InventoryItem entry = HandCarry.InBag(Carried(1 - hand));
            if (entry != null)
            {
                PutAway(1 - hand);
                PutBest(hand, entry);
                Haptics.Buzz((Haptics.Hand)hand, 0.05f, 100f, 0.6f);
            }
            return false; // It stays in the hand without the grip.
        }

        public override bool Hold(int hand, HandPlace at) => false;

        public override void LetGo(int hand, bool opened)
        {
        }
    }
}
