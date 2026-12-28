using System;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Eat and drink with your hands: hold it to your mouth.
///
/// A bottle or cooked food goes down by itself after a short moment, and you feel it coming, so there is time to take the
/// hand away. A live fish may be your bait or your lunch, and a melon may be meant for the garden. Those wait for the
/// trigger. A cuddlefish can't be eaten, because the game has no such thing.
///
/// Nothing is wasted: when you are nearly full it isn't eaten by itself, and what has gone bad not at all. Everything else is
/// the game's own doing, so all numbers are the ones you know, and Nitrox takes the thing out of the world for everyone.
/// </summary>
internal static class EatByHand
{
    /// <summary>What happens to a thing at your mouth.</summary>
    internal enum Bite
    {
        /// <summary>It wouldn't do you any good.</summary>
        Never,
        /// <summary>Most of it would be wasted now. Only when you ask for it.</summary>
        Full,
        /// <summary>It may be there for something else. Only when you ask for it.</summary>
        Ask,
        /// <summary>By itself, after a moment.</summary>
        Soon,
    }

    private const float MostFood = 200f, MostWater = 100f, FoodUpTo = 99f; // As in the game: above 99 nothing more goes in.
    private const float WorthIt = 0.25f; // How much of its good must do you good.
    internal const float Hurt = 10f; // So much health has to be missing for a first aid kit.
    private const float SayAgain = 12f;

    // Metres. From your eyes to your mouth, and how near a hand has to come. A headset sticks out, so it can't come close.
    private static float _down = 0.1f, _forward = 0.06f, _reach = 0.17f, _letGo = 0.24f;

    // Seconds until something goes down by itself.
    private static float _after = 0.6f;

    // Metres per second. Somebody who throws a fish may pull the trigger while it flies past their face. And a hand that brings
    // something to a mouth comes to rest there, while one that winds up for a throw goes on.
    private static float _swing = 1f, _calm = 0.3f;

    private sealed class Hand
    {
        public Pickupable Item; // At your mouth, or null.
        public InventoryItem Entry;
        public Bite Bite;
        public float There; // Seconds that it was held there calmly.
        public readonly PaceMeter Pace = new();
        public Vector3 At; // Where the palm was, seen from the eyes.
        public bool Swings;
        public int Ticks;
        public bool Done; // It has to leave your mouth before anything else happens.
    }

    private static readonly Hand[] Hands = { new(), new() };
    private static readonly HookGuard Trigger = new("eating a fish from your hand");
    private static ConfigEntry<bool> _on;
    private static float _sayAt;

    public static void Bind(ConfigFile config) => _on = config.Bind("Together", "EatWithYourHands", true,
        "VR: hold food, a drink or a first aid kit in your hand to your mouth to use it. For a live fish, or something you could plant, also pull the trigger.");

    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Game, "GUIHand", "OnUpdate", typeof(EatByHand), prefix: nameof(HandUpdate_Prefix));
        }
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (!Hooks.SubmersedVr)
        {
            return;
        }
        Player player = Player.main;
        Camera camera = MainCamera.camera;
        bool able = _on.Value && ShipHome.InSession && player && camera && Inventory.main && !WaitScreen.IsWaiting && player.IsAlive()
            && HelmControls.HandsFree();
        if (!able || (!InHand.Thing(0) && !InHand.Thing(1)) || !HandSync.LocalHands(out Transform left, out Transform right))
        {
            Leave(Hands[0]);
            Leave(Hands[1]);
            return;
        }
        Transform eyes = camera.transform;
        Follow(0, eyes.InverseTransformPoint(left.position + left.rotation * HelmWheelHands.Palm(0)));
        Follow(1, eyes.InverseTransformPoint(right.position + right.rotation * HelmWheelHands.Palm(1)));
    }

    public static void Reset()
    {
        Leave(Hands[0]);
        Leave(Hands[1]);
        _sayAt = 0f;
    }

    private static void Leave(Hand hand)
    {
        hand.Item = null;
        hand.Entry = null;
        hand.Done = false;
    }

    private static void Follow(int index, Vector3 palm)
    {
        Hand hand = Hands[index];
        hand.Swings = IsSwing(hand.At, palm, Time.unscaledDeltaTime, _swing);
        hand.At = palm;
        float now = Time.unscaledTime, pace = hand.Pace.Add(now, palm).magnitude;
        Pickupable item = InHand.Thing(index);
        float distance = Vector3.Distance(palm, new Vector3(0f, -_down, _forward));
        if (!item || distance > (hand.Item ? _letGo : _reach))
        {
            Leave(hand);
            return;
        }
        if (item != hand.Item)
        {
            hand.Item = item;
            hand.Entry = HandCarry.InBag(item);
            hand.There = 0f;
            hand.Ticks = 0;
            hand.Done = ActionFor(hand.Entry) == ItemAction.None;
            hand.Bite = hand.Done ? Bite.Never : Judge(item);
        }
        if (hand.Done)
        {
            return;
        }
        if (MeansIt(palm, pace, ThrowHands.IsFirm(index), _calm))
        {
            hand.There += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        }
        if (hand.There >= _after)
        {
            hand.Done = hand.Bite != Bite.Ask; // The trigger may still come.
            if (hand.Bite == Bite.Soon)
            {
                Swallow(index);
            }
            else
            {
                Say(Why(item, hand.Bite), now);
            }
        }
        else if (hand.Bite == Bite.Soon && hand.There >= _after * 0.3f * (hand.Ticks + 1))
        {
            hand.Ticks++;
            Haptics.Buzz((Haptics.Hand)index, 0.03f, 90f, 0.2f + 0.15f * hand.Ticks);
        }
    }

    /// <summary>
    /// Whether a hand at your mouth is there for that. The hand that throws winds up beside the ear, and that is as near as the
    /// mouth. So a moving hand doesn't count, and neither does one that is closed for a throw and is behind your eyes.
    /// </summary>
    /// <param name="palm">Seen from the eyes.</param>
    internal static bool MeansIt(Vector3 palm, float pace, bool firm, float calm) => pace < calm && !(firm && palm.z < 0f);

    /// <summary>Whether a hand goes faster than anybody eats.</summary>
    internal static bool IsSwing(Vector3 from, Vector3 to, float seconds, float speed) => Vector3.Distance(from, to) > speed * seconds;

    /// <summary>What the game would do with it, if you chose it in the PDA. Nothing for a tool, or without hunger and thirst.</summary>
    private static ItemAction ActionFor(InventoryItem entry)
    {
        ItemAction all = entry == null ? ItemAction.None : Inventory.main.GetAllItemActions(entry);
        return (all & ItemAction.Use) != 0 ? ItemAction.Use : all & ItemAction.Eat;
    }

    private static Bite Judge(Pickupable item)
    {
        if (item.GetTechType() == TechType.FirstAidKit)
        {
            LiveMixin body = Player.main.liveMixin;
            return body.maxHealth - body.health < Hurt ? Bite.Full : Bite.Soon;
        }
        Survival stomach = Player.main.GetComponent<Survival>();
        Eatable food = item.GetComponent<Eatable>();
        if (!stomach || !food)
        {
            return Bite.Never;
        }
        bool isKept = item.GetComponent<LiveMixin>() || item.GetComponent<Plantable>();
        return Judge(stomach.food, stomach.water, food.GetFoodValue(), food.GetWaterValue(), isKept);
    }

    /// <param name="isKept">People also keep these for something else than eating.</param>
    internal static Bite Judge(float food, float water, float foodValue, float waterValue, bool isKept)
    {
        if (foodValue <= 0f && waterValue <= 0f)
        {
            return Bite.Never; // It has gone bad.
        }
        if (isKept)
        {
            return Bite.Ask;
        }
        float good = Mathf.Max(0f, foodValue) + Mathf.Max(0f, waterValue);
        return Gain(food, water, foodValue, waterValue) < good * WorthIt ? Bite.Full : Bite.Soon;
    }

    /// <summary>What you really get out of it, by the game's own sums. What it takes from you doesn't count against it.</summary>
    internal static float Gain(float food, float water, float foodValue, float waterValue)
    {
        float eaten = food > FoodUpTo ? 0f : Mathf.Clamp(foodValue, 0f, MostFood - food);
        return eaten + Mathf.Clamp(waterValue, 0f, Mathf.Max(0f, MostWater - water));
    }

    private static string Why(Pickupable item, Bite bite)
    {
        bool isKit = item.GetTechType() == TechType.FirstAidKit;
        return bite switch
        {
            Bite.Ask => "Pull the trigger to eat it.",
            Bite.Full => isKit ? "You are not hurt enough for a first aid kit." : "You are full. Pull the trigger to have it anyway.",
            _ => "That has gone bad.",
        };
    }

    private static void Say(string text, float now)
    {
        if (now >= _sayAt)
        {
            _sayAt = now + SayAgain;
            GameMessages.Show(text);
        }
    }

    /// <summary>The trigger, while something is at your mouth. True when it was meant for that.</summary>
    private static bool AskedFor(int index)
    {
        Hand hand = Hands[index];
        Pickupable item = InHand.Thing(index);
        if (!item || item != hand.Item || hand.Swings || hand.Bite == Bite.Never || ActionFor(hand.Entry) == ItemAction.None)
        {
            return false;
        }
        if (WouldHelp(item))
        {
            Swallow(index);
        }
        else
        {
            RefusedPress.Buzz(); // It would be gone for nothing.
        }
        return true;
    }

    private static bool WouldHelp(Pickupable item)
    {
        Player player = Player.main;
        switch (item.GetTechType())
        {
            case TechType.FirstAidKit:
                return player.liveMixin.health < player.liveMixin.maxHealth - 1f;
            case TechType.Bladderfish when player.GetOxygenAvailable() < player.GetOxygenCapacity() - 1f:
                return true; // Its air counts too.
        }
        Survival stomach = player.GetComponent<Survival>();
        Eatable food = item.GetComponent<Eatable>();
        return stomach && food && Gain(stomach.food, stomach.water, food.GetFoodValue(), food.GetWaterValue()) >= 1f;
    }

    private static void Swallow(int index)
    {
        Hand hand = Hands[index];
        InventoryItem entry = hand.Entry;
        Pickupable item = hand.Item;
        ItemAction action = ActionFor(entry);
        hand.Done = true;
        if (action == ItemAction.None || HandCarry.InBag(item) != entry || FirstAid.Uses(item))
        {
            return; // One kit can't heal a friend and you.
        }
        QuickSlots slots = Inventory.main.quickSlots;
        int slot = slots.heldItem == entry ? slots.activeSlot : -1;
        if (slot >= 0)
        {
            slots.DeselectImmediate(); // Your friend's game has to put it away before it is gone.
        }
        Inventory.main.ExecuteItemAction(action, entry);
        if (HandCarry.InBag(item) == null)
        {
            InHand.PutAway(index);
            Haptics.Buzz((Haptics.Hand)index, 0.18f, 45f, 0.8f);
        }
        else if (slot >= 0)
        {
            slots.Select(slot);
        }
    }

    // Prefix on GUIHand.OnUpdate(). The right trigger would let go of the fish in your hand there, and the left one would
    // click whatever the right hand points at, such as a locker.
    public static bool HandUpdate_Prefix()
    {
        if ((!Hands[0].Item && !Hands[1].Item) || !Trigger.On)
        {
            return true;
        }
        try
        {
            bool left = Hands[0].Item && HelmInput.LeftTriggerDown() && AskedFor(0);
            // The game isn't told of the trigger while the hand is closed around something, see ButtonReferee.
            bool pulls = GameInput.GetButtonDown(GameInput.Button.RightHand) || (HandDesk.Has(1) && HelmInput.RightTrigger.Down());
            bool right = Hands[1].Item && pulls && AskedFor(1);
            return !left && !right;
        }
        catch (Exception e)
        {
            Trigger.Failed(e);
            return true;
        }
    }
}
