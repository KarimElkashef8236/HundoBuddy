using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Hand it over: close your hand on what a friend holds, and it is yours.
///
/// Two games can't both decide who has a thing, or one day you both have it, or nobody. So only the game of whoever
/// holds it decides. Yours asks. Theirs looks whether it is still in that hand, puts it into your bag in one message to
/// the server (see NitroxBridge.Giving), and says which thing it was. Your game waits for it to arrive and puts it in the
/// hand you reached out with. When the question gets lost, nothing happened. When the answer does, it is in your bag.
///
/// With a full bag nothing is asked for: it stays where it is, and both of you feel it. Whoever holds the trigger of a tool
/// keeps it. It works for all that InHand shows and for every tool, with the battery, the air and the label it has.
/// </summary>
internal static class HandOver
{
    // What a message says. These numbers travel.
    internal const int Ask = 1, Given = 2, No = 3, Full = 4, Able = 5;

    /// <summary>What a friend's game can do, in a message that says Able.</summary>
    internal const int Gives = 1, TakesFirstAid = 2, Catches = 4;

    private const int KindBits = 7, GiversLeft = 8, TakersLeft = 16;
    internal const int MostTickets = 128;
    private const float TellAfter = 2f; // Seconds. A newcomer's game has to load first.
    private const float AnswerWithin = 3f, ArriveWithin = 8f;

    // Metres: from palm to palm, how near a friend has to be to be looked at, and how far away they may be to be given it.
    private static float _reach = 0.24f, _near = 2.5f, _farthest = 3f;

    private static readonly Dictionary<ushort, int> Abilities = new();
    private static readonly HookGuard Trade = new("handing things to a friend");
    private static ConfigEntry<bool> _on;
    private static float _tellAt = float.PositiveInfinity;

    // Taking. One question at a time.
    private static int _ticket;
    private static bool _waiting;
    private static float _askedAt;
    private static Guid _coming;
    private static int _comingTo;
    private static float _comingUntil;

    public static void Bind(ConfigFile config)
    {
        _on = config.Bind("Together", "HandThingsOver", true,
            "VR: close your grip on a tool, a bottle or anything else in a friend's hand to take it. Turn it off and nobody can take things out of your hand.");
        _on.SettingChanged += (_, _) => _tellAt = Time.unscaledTime;
    }

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.Give, Received);
        HandSync.PeerFound += () => _tellAt = Time.unscaledTime + TellAfter;
        if (Hooks.SubmersedVr)
        {
            HandDesk.Add("what a friend holds out", new FriendsThing());
        }
    }

    /// <summary>Whether this friend's game said that it can do this.</summary>
    public static bool Can(ushort friend, int what) => Abilities.TryGetValue(friend, out int able) && (able & what) != 0;

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now >= _tellAt)
        {
            _tellAt = float.PositiveInfinity;
            int able = (_on.Value ? Gives : 0) | (FirstAid.IsOn ? TakesFirstAid : 0) | (Throws.IsOn ? Catches : 0);
            PeerEvents.Send(PeerEvents.Give, Able, new Vector3(able, 0f, 0f), Quaternion.identity);
        }
        if (_waiting && now - _askedAt > AnswerWithin)
        {
            _waiting = false; // Whoever was asked is gone, or their game is busy loading.
        }
        if (_coming != default)
        {
            LookForIt(now);
        }
    }

    public static void Reset()
    {
        Abilities.Clear();
        _waiting = false;
        _coming = default;
        _tellAt = float.PositiveInfinity;
    }

    /// <summary>Another part changed what this game can do.</summary>
    public static void TellAgain() => _tellAt = Time.unscaledTime;

    // ---------- Messages ----------

    internal static byte Pack(int kind, bool giversLeft, bool takersLeft) =>
        (byte)(kind | (giversLeft ? GiversLeft : 0) | (takersLeft ? TakersLeft : 0));

    internal static int Unpack(byte data, out bool giversLeft, out bool takersLeft)
    {
        giversLeft = (data & GiversLeft) != 0;
        takersLeft = (data & TakersLeft) != 0;
        return data & KindBits;
    }

    /// <summary>Who it is for and which question it is about, in the one number that travels with an id.</summary>
    internal static float Address(ushort to, int ticket) => to | (ticket % MostTickets) << 16;

    internal static bool ReadAddress(float address, out ushort to, out int ticket)
    {
        bool isOne = address >= 0f && address < MostTickets << 16 && address == (int)address;
        to = isOne ? (ushort)(int)address : (ushort)0;
        ticket = isOne ? (int)address >> 16 : 0;
        return isOne;
    }

    private static void Tell(int kind, bool giversLeft, bool takersLeft, ushort to, int ticket, TechType type) =>
        PeerEvents.Send(PeerEvents.Give, Pack(kind, giversLeft, takersLeft), new Vector3(Address(to, ticket), (int)type, 0f), Quaternion.identity);

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        int kind = Unpack(data, out bool giversLeft, out bool takersLeft);
        if (kind == Able)
        {
            Abilities[sender] = (int)position.x;
            return;
        }
        if (!NitroxBridge.InSession(out ushort me) || !Player.main || !Inventory.main)
        {
            return;
        }
        ushort to;
        int ticket;
        if (kind == Given)
        {
            if (ItemId.Unpack(position, rotation, out Guid id, out float address) && ReadAddress(address, out to, out _) && to == me)
            {
                _waiting = false;
                _coming = id;
                _comingTo = takersLeft ? 0 : 1;
                _comingUntil = Time.unscaledTime + ArriveWithin;
            }
            return;
        }
        if (!ReadAddress(position.x, out to, out ticket) || to != me)
        {
            return;
        }
        var type = (TechType)(int)position.y;
        switch (kind)
        {
            case Ask:
                AskedFor(sender, giversLeft, takersLeft, ticket, type);
                break;
            case No when _waiting && ticket == _ticket:
                _waiting = false;
                RefusedPress.Buzz();
                break;
            case Full when InThisHand(giversLeft ? 0 : 1):
                RefusedPress.Buzz();
                GameMessages.Show($"{FriendBodies.NameOf(sender)}'s bag is full.", "A friend's bag is full.");
                break;
        }
    }

    // ---------- In the game of whoever holds it ----------

    private static void AskedFor(ushort friend, bool giversLeft, bool takersLeft, int ticket, TechType type)
    {
        int hand = giversLeft ? 0 : 1;
        try
        {
            Pickupable item = InThisHand(hand);
            if (Trade.On && MayGo(friend, item, hand, type) && Give(friend, item, hand, out Guid id))
            {
                ItemId.Pack(id, Address(friend, ticket), out Vector3 position, out Quaternion rotation);
                PeerEvents.Send(PeerEvents.Give, Pack(Given, giversLeft, takersLeft), position, rotation);
                Haptics.Buzz((Haptics.Hand)hand, 0.08f, 70f, 0.6f);
                ItemSounds.PickUp(type, Player.main.transform.position);
                return;
            }
        }
        catch (Exception e)
        {
            Trade.Failed(e);
        }
        Tell(No, giversLeft, takersLeft, friend, ticket, type);
    }

    /// <summary>What your friend sees in this hand. That can also be a power cell you just pulled out, see ShipHands.</summary>
    private static Pickupable InThisHand(int hand)
    {
        Pickupable carried = HandCarry.Item(hand);
        return carried ? carried : InHand.Thing(hand);
    }

    private static bool MayGo(ushort friend, Pickupable item, int hand, TechType type)
    {
        Player player = Player.main;
        if (!_on.Value || !item || item.GetTechType() != type || HandCarry.InBag(item) == null || WaitScreen.IsWaiting || !player.IsAlive()
            || FirstAid.Uses(item) || !FriendBodies.IsNear(FriendBodies.Find(friend), player.transform.position, _farthest))
        {
            return false;
        }
        if (type == TechType.Seaglide && Swims(player.currentSub, player.currentEscapePod, player.transform.position.y - Ocean.GetOceanLevel()))
        {
            return false; // Their game may be too old to know that.
        }
        // Whoever pulls the trigger is working with it, or about to throw it. A Seaglide also runs by the stick.
        bool isTool = hand == 1 && Inventory.main.GetHeld() == item;
        return !isTool || (!GameInput.GetButtonHeld(GameInput.Button.RightHand) && !GlideTogether.MotorRuns
            && !(item.GetComponent<PlayerTool>() is { isInUse: true }));
    }

    /// <summary>
    /// Somebody in the water is not asked for their Seaglide. Without it they are left behind, and a hand that closes there
    /// wants to be pulled along (see GlideTow).
    /// </summary>
    /// <param name="height">Metres over the sea. A swimmer's hand can come out of it a little.</param>
    internal static bool Swims(bool inShip, bool inPod, float height) => !inShip && !inPod && height < 1f;

    private static bool Give(ushort friend, Pickupable item, int hand, out Guid id)
    {
        bool gone = Give(friend, item, out id);
        if (gone)
        {
            InHand.PutAway(hand); // ShipHands sees by itself that its power cell has left the bag.
        }
        return gone;
    }

    /// <summary>Puts a thing from your bag into a friend's, wherever they are. False when nothing has changed.</summary>
    internal static bool Give(ushort friend, Pickupable item, out Guid id)
    {
        id = default;
        object remote = NitroxBridge.FindRemote(friend);
        if (remote == null || !NitroxBridge.Giving.Resolve())
        {
            return false;
        }
        if (Inventory.main.GetHeld() == item)
        {
            Inventory.main.quickSlots.DeselectImmediate(); // Every game has to put it away before it changes hands.
        }
        if (item.TryGetComponent(out Oxygen tank))
        {
            TankAir.TakenOff_Postfix(tank); // Says how much air is left in it.
        }
        return NitroxBridge.Giving.Give(remote, item, out id);
    }

    // ---------- In the game of whoever takes it ----------

    /// <summary>It comes through the server, a moment after the answer. Only then can the hand have it.</summary>
    private static void LookForIt(float now)
    {
        InventoryItem entry = Arrived(_coming);
        if (entry == null)
        {
            if (now > _comingUntil)
            {
                _coming = default; // Never mind the hand. When it comes, it is in the bag.
            }
            return;
        }
        _coming = default;
        IntoHand(_comingTo, entry);
    }

    /// <summary>The bag's entry for a thing that a friend gave you, or null while it is still on its way.</summary>
    internal static InventoryItem Arrived(Guid id)
    {
        GameObject thing = NitroxBridge.FindObject(id);
        return thing && thing.TryGetComponent(out Pickupable item) ? HandCarry.InBag(item) : null;
    }

    /// <summary>Puts what has just come into your bag from a friend into the hand it was meant for.</summary>
    internal static void IntoHand(int hand, InventoryItem entry)
    {
        Haptics.Buzz((Haptics.Hand)hand, 0.08f, 100f, 0.8f);
        ItemSounds.PickUp(entry.item.GetTechType(), Player.main.transform.position);
        QuickSlots slots = Inventory.main.quickSlots;
        int slot = slots.GetSlotByItem(entry);
        bool isDrawn = slot >= 0 && slots.GetActiveSlotID() == slot; // The game draws a new tool when it holds nothing itself.
        if (isDrawn && (hand == 0 || HandDesk.Holds(1)))
        {
            // But in the right hand, which knows nothing of the bottle that may be there. Chosen or already drawn: put it away.
            slots.Deselect();
            slots.DeselectImmediate();
            isDrawn = false;
        }
        if (!isDrawn)
        {
            InHand.PutBest(hand, entry);
        }
    }

    /// <summary>What is in a friend's hand, for one of yours to close on.</summary>
    private sealed class FriendsThing : Grab
    {
        private struct Offer
        {
            public ushort Friend;
            public bool Left;
            public TechType Type;
        }

        private readonly Offer[] _offers = new Offer[2];

        public override int Rank => HandDesk.Friend;

        public override string Hint(int hand, out string key)
        {
            key = "friend-thing";
            return "Close your grip to take it from your friend";
        }

        public override bool Ready(Player player) =>
            _on.Value && Trade.On && !_waiting && _coming == default && Abilities.Count > 0 && !player.currentMountedVehicle && MainCamera.camera;

        public override float Distance(int hand, HandPlace at)
        {
            float best = float.MaxValue;
            Vector3 eyes = MainCamera.camera.transform.position;
            foreach (FriendBodies.Friend friend in FriendBodies.All)
            {
                if (!FriendBodies.IsNear(friend, eyes, _near) || !Can(friend.Id, Gives))
                {
                    continue;
                }
                for (int side = 0; side < 2; side++)
                {
                    float distance = Look(friend, side == 0, at.Palm, out TechType type);
                    if (distance < best)
                    {
                        best = distance;
                        _offers[hand] = new Offer { Friend = friend.Id, Left = side == 0, Type = type };
                    }
                }
            }
            // Nearer than it is, so that the thing wins against the hand that holds it.
            return best < float.MaxValue ? best * 0.5f : best;
        }

        private static float Look(FriendBodies.Friend friend, bool left, Vector3 palm, out TechType type)
        {
            type = TechType.None;
            Vector3 place;
            if (!HandSync.DrawnHands.TryGetValue(friend.Id, out RemoteVrHands hands) || !hands || !hands.TryPalm(left, out place))
            {
                if (left || !friend.Hand)
                {
                    return float.MaxValue;
                }
                place = friend.Hand.position; // A friend without VR.
            }
            float distance = HandReach.Within(Vector3.Distance(place, palm), _reach);
            if (distance == float.MaxValue)
            {
                return distance; // Before asking what it is, which takes longer.
            }
            type = FriendCarry.Shows(friend.Id, left);
            Pickupable tool = type == TechType.None && !left ? FriendBodies.Held(friend) : null;
            if (tool && tool.GetTechType() == TechType.Seaglide
                && Swims(NitroxBridge.SubRootOf(friend.Remote), NitroxBridge.Rescues.PodOf(friend.Remote), place.y - Ocean.GetOceanLevel()))
            {
                tool = null;
            }
            type = tool ? tool.GetTechType() : type;
            return type == TechType.None ? float.MaxValue : distance;
        }

        public override bool Take(int hand, HandPlace at)
        {
            Offer offer = _offers[hand];
            _ticket = (_ticket + 1) % MostTickets;
            if (!Inventory.main.HasRoomFor(offer.Type))
            {
                Tell(Full, offer.Left, hand == 0, offer.Friend, _ticket, offer.Type);
                ErrorMessage.AddError(Language.main.Get("InventoryFull")); // As the game itself says it.
                RefusedPress.Buzz();
                return false;
            }
            _waiting = true;
            _askedAt = Time.unscaledTime;
            Tell(Ask, offer.Left, hand == 0, offer.Friend, _ticket, offer.Type);
            return false; // It stays in the hand without the grip.
        }

        public override bool Hold(int hand, HandPlace at) => false;

        public override void LetGo(int hand, bool opened)
        {
        }
    }
}
