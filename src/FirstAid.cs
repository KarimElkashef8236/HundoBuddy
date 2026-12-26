using System;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// First aid for a friend: hold the kit in your hand against them until it is done.
///
/// How a friend feels is something only their own game knows for sure. So yours only asks, theirs decides and heals them
/// as if they had used a kit, and only when it says so, the one in your hand is used up. A friend who is fine keeps you from
/// wasting it. A friend without VR can be helped too.
/// </summary>
internal static class FirstAid
{
    private const int Ask = 1, Healed = 2, Fine = 3, No = 4, Out = 5; // What a message says. These numbers travel.
    private const float KitHeals = 50f; // As in the game, see Survival.Use.
    private const float AnswerWithin = 4f, SayAgain = 10f;

    // Metres: from your palm to the middle of their body, and how much further it goes from the chest down to the belly.
    private static float _reach = 0.3f, _letGo = 0.35f, _belly = 0.4f;

    // Seconds to hold it there.
    private static float _holdFor = 0.8f;

    private sealed class Hand
    {
        public int Friend = -1; // Who it is held against.
        public float Since;
        public int Ticks;
        public bool Done; // It has to be taken away before it can help again.
    }

    private static readonly Hand[] Hands = { new(), new() };
    private static ConfigEntry<bool> _on;
    private static Pickupable _kit; // The one that is used up if the answer is yes.
    private static int _to, _hand;
    private static float _askedAt, _sayAt;

    public static bool IsOn => _on.Value;

    public static void Bind(ConfigFile config)
    {
        _on = config.Bind("Together", "FirstAidForFriends", true,
            "VR: hold a first aid kit in your hand against a hurt friend's body for a moment to heal them. The kit is only used up when it helped.");
        _on.SettingChanged += (_, _) => HandOver.TellAgain();
    }

    public static void Register() => PeerEvents.Listen(PeerEvents.Medic, Received);

    /// <summary>Whether this is the kit a friend may be healed with at this very moment.</summary>
    public static bool Uses(Pickupable item) => _kit && _kit == item;

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (!Hooks.SubmersedVr)
        {
            return;
        }
        float now = Time.unscaledTime;
        if (_kit && now - _askedAt > AnswerWithin)
        {
            _kit = null;
        }
        bool left = IsKit(InHand.Carried(0)), right = IsKit(InHand.Carried(1));
        if ((!left && !right) || !_on.Value || !HandSync.AnyPeer || !HandSync.LocalHands(out Transform leftHand, out Transform rightHand))
        {
            Leave(Hands[0]);
            Leave(Hands[1]);
            return;
        }
        Follow(0, left, leftHand, now);
        Follow(1, right, rightHand, now);
    }

    public static void Reset()
    {
        Leave(Hands[0]);
        Leave(Hands[1]);
        _kit = null;
        _sayAt = 0f;
    }

    private static bool IsKit(Pickupable item) => item && item.GetTechType() == TechType.FirstAidKit;

    private static void Leave(Hand hand)
    {
        hand.Friend = -1;
        hand.Done = false;
    }

    private static void Follow(int index, bool hasKit, Transform wrist, float now)
    {
        Hand hand = Hands[index];
        int friend = hasKit ? Nearest(hand, wrist.position + wrist.rotation * HelmWheelHands.Palm(index)) : -1;
        if (friend < 0)
        {
            Leave(hand);
            return;
        }
        if (friend != hand.Friend)
        {
            hand.Friend = friend;
            hand.Since = now;
            hand.Ticks = 0;
            hand.Done = false;
        }
        if (hand.Done || _kit)
        {
            return;
        }
        if (now - hand.Since >= _holdFor)
        {
            hand.Done = true;
            Help(index, (ushort)friend, now);
        }
        else if (now - hand.Since >= _holdFor * 0.25f * (hand.Ticks + 1))
        {
            hand.Ticks++;
            Haptics.Buzz((Haptics.Hand)index, 0.03f, 90f, 0.2f + 0.15f * hand.Ticks);
        }
    }

    private static int Nearest(Hand hand, Vector3 palm)
    {
        int nearest = -1;
        float best = float.MaxValue;
        foreach (FriendBodies.Friend friend in FriendBodies.All)
        {
            if (!friend.Eyes || !friend.Chest)
            {
                continue;
            }
            float distance = FromBody(palm, friend.Eyes.position, friend.Chest.position, _belly);
            if (distance < best && distance < (friend.Id == hand.Friend ? _letGo : _reach))
            {
                best = distance;
                nearest = friend.Id;
            }
        }
        return nearest;
    }

    /// <summary>
    /// How far a hand is from the middle of a body. The body is a line from the eyes through the chest to the belly, so it is
    /// right for somebody who stands and for somebody who swims.
    /// </summary>
    internal static float FromBody(Vector3 palm, Vector3 eyes, Vector3 chest, float belly)
    {
        Vector3 down = chest - eyes;
        float neck = down.magnitude;
        if (neck < 0.01f)
        {
            return Vector3.Distance(palm, chest);
        }
        down /= neck;
        float along = Mathf.Clamp(Vector3.Dot(palm - eyes, down), 0f, neck + belly);
        return Vector3.Distance(palm, eyes + down * along);
    }

    private static void Help(int index, ushort friend, float now)
    {
        if (!HandOver.Can(friend, HandOver.TakesFirstAid))
        {
            Say($"{FriendBodies.NameOf(friend)}'s game can't take first aid from you.", "A friend's game can't take first aid.", now);
            RefusedPress.Buzz();
            return;
        }
        _kit = InHand.Carried(index);
        _hand = index;
        _to = friend;
        _askedAt = now;
        Tell(Ask, friend);
    }

    private static void Tell(int kind, ushort to) =>
        PeerEvents.Send(PeerEvents.Medic, (byte)kind, new Vector3(to, 0f, 0f), Quaternion.identity);

    private static void Say(string text, string logged, float now)
    {
        if (now >= _sayAt)
        {
            _sayAt = now + SayAgain;
            GameMessages.Show(text, logged);
        }
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!NitroxBridge.InSession(out ushort me) || position.x != me || !Player.main || !Inventory.main)
        {
            return;
        }
        if (data == Ask)
        {
            Tell(Answer(sender), sender);
        }
        else if (_kit && sender == _to)
        {
            Pickupable kit = _kit;
            _kit = null;
            Answered(data, kit, sender);
        }
    }

    // In the game of whoever is hurt.
    private static int Answer(ushort helper)
    {
        LiveMixin body = Player.main.liveMixin;
        if (!_on.Value || WaitScreen.IsWaiting || !body.IsAlive())
        {
            return No;
        }
        if (Blackout.IsOut)
        {
            return Out; // Waking up sets the health anew, so a kit would be wasted now.
        }
        if (!NeedsHelp(body.health, body.maxHealth))
        {
            return Fine;
        }
        body.AddHealth(KitHeals);
        PlayUse();
        Haptics.Buzz(Haptics.Hand.Both, 0.25f, 40f, 0.5f);
        GameMessages.Show($"{FriendBodies.NameOf(helper)} gave you first aid.", "A friend gave you first aid.");
        return Healed;
    }

    internal static bool NeedsHelp(float health, float whole) => whole - health >= EatByHand.Hurt;

    // Back in the game of whoever holds the kit.
    private static void Answered(int answer, Pickupable kit, ushort friend)
    {
        string name = FriendBodies.NameOf(friend);
        float now = Time.unscaledTime;
        switch (answer)
        {
            case Healed:
                UseUp(kit);
                PlayUse();
                Haptics.Buzz((Haptics.Hand)_hand, 0.25f, 40f, 0.8f);
                GameMessages.Show($"You gave {name} first aid.", "You gave a friend first aid.");
                break;
            case Fine:
                Haptics.Buzz((Haptics.Hand)_hand, 0.08f, 50f, 0.4f);
                Say($"{name} is fine. Keep it for later.", "A friend didn't need first aid.", now);
                break;
            case Out:
                RefusedPress.Buzz();
                Say($"{name} needs air first. Keep the kit until then.", "A friend needed air before first aid.", now);
                break;
            default:
                RefusedPress.Buzz();
                break;
        }
    }

    // As the game and Nitrox do it when you use one yourself.
    private static void UseUp(Pickupable kit)
    {
        if (!kit)
        {
            return;
        }
        NitroxBridge.Giving.SendUsedUp(kit.gameObject);
        Inventory.main.TryRemoveItem(kit);
        UnityEngine.Object.Destroy(kit.gameObject);
    }

    private static void PlayUse() => ItemSounds.Use(TechType.FirstAidKit, Player.main.transform.position);
}
