using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Dinner is served: when two of you eat or drink aboard, near each other and within a minute, hunger and thirst come more
/// slowly for a while. It doesn't matter how: from your hand, or in the PDA.
///
/// Each game counts for its own player, by the same rules, and only tells the others when somebody eats. So nobody can
/// give a friend anything, and a friend without HundoBuddy just doesn't take part. While it lasts another dinner adds
/// nothing, and a bite that does you no good isn't a meal.
///
/// Nitrox never let you hear a friend eat. Now you do, when you are near.
/// </summary>
internal static class Dinner
{
    private const float LeastMeal = 3f; // Points of food and water together. A cooked fish has 16 or more.
    private const float HeardWithin = 8f;

    // Seconds between the two meals, metres between the two of you, minutes it lasts, and what is left of hunger and thirst.
    private static float _within = 60f, _apart = 3.5f, _minutes = 15f, _slower = 0.8f;

    private struct Meal
    {
        public float At;
        public long Ship;
    }

    private static readonly Dictionary<ushort, Meal> Theirs = new();
    private static readonly HookGuard Eating = new("noticing a meal"), Hunger = new("the good of a dinner together");
    private static ConfigEntry<bool> _on;
    private static Meal _mine = new() { At = float.NegativeInfinity };
    private static float _until = float.NegativeInfinity;

    public static void Bind(ConfigFile config) => _on = config.Bind("Together", "DinnerTogether", true,
        "Eat or drink within a minute of a friend, close together aboard a Cyclops, and you both get hungry and thirsty 20 percent slower for 15 minutes.");

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.Meal, Received);
        Hooks.Add(Hooks.Game, "Survival", "Eat", typeof(Dinner), prefix: nameof(Eat_Prefix), postfix: nameof(Eat_Postfix));
        Hooks.Add(Hooks.Game, "Survival", "UpdateStats", typeof(Dinner), prefix: nameof(UpdateStats_Prefix));
    }

    /// <summary>Whether the last dinner still does you good.</summary>
    internal static bool Lasts => Time.time < _until;

    public static void Reset()
    {
        Theirs.Clear();
        _mine.At = float.NegativeInfinity;
        _until = float.NegativeInfinity;
    }

    // Around Survival.Eat(GameObject), which is behind every way to eat or drink something.
    public static void Eat_Prefix(Survival __instance, out float __state) => __state = __instance.food + __instance.water;

    public static void Eat_Postfix(Survival __instance, GameObject __0, bool __result, float __state)
    {
        if (!__result || !Eating.On || !HandSync.AnyPeer)
        {
            return;
        }
        try
        {
            YouAte(__0, __instance.food + __instance.water - __state);
        }
        catch (Exception e)
        {
            Eating.Failed(e);
        }
    }

    private static void YouAte(GameObject food, float gain)
    {
        SubRoot ship = Player.main.currentSub;
        long number = ShipHome.IsLivingShip(ship) ? ShipId.Of(ship) : 0;
        TechType type = food.TryGetComponent(out Pickupable item) ? item.GetTechType() : TechType.None;
        bool isMeal = gain >= LeastMeal;
        PeerEvents.Send(PeerEvents.Meal, (byte)(isMeal ? 1 : 0), ShipId.Pack(number, (int)type), Quaternion.identity);
        if (!isMeal || number == 0)
        {
            return;
        }
        _mine = new Meal { At = Time.unscaledTime, Ship = number };
        foreach (KeyValuePair<ushort, Meal> theirs in Theirs)
        {
            TryDinner(theirs.Key, theirs.Value);
        }
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        ShipId.Unpack(position, out long ship, out int type);
        FriendBodies.Friend friend = FriendBodies.Find(sender);
        if (friend != null && friend.Eyes && MainCamera.camera)
        {
            float metres = Vector3.Distance(friend.Eyes.position, MainCamera.camera.transform.position);
            if (metres < HeardWithin)
            {
                ItemSounds.Use((TechType)type, friend.Eyes.position, 1f - metres / HeardWithin);
            }
        }
        if (data == 1 && ship != 0)
        {
            var meal = new Meal { At = Time.unscaledTime, Ship = ship };
            Theirs[sender] = meal;
            TryDinner(sender, meal);
        }
    }

    private static void TryDinner(ushort friend, Meal theirs)
    {
        SubRoot ship = Player.main ? Player.main.currentSub : null;
        if (!_on.Value || Lasts || !ship || !MainCamera.camera || ShipId.Of(ship) != theirs.Ship
            || !IsTogether(_mine.At, _mine.Ship, theirs.At, theirs.Ship, _within)
            || !FriendBodies.IsNear(FriendBodies.Find(friend), MainCamera.camera.transform.position, _apart))
        {
            return;
        }
        _until = Time.time + _minutes * 60f;
        Toast.PlayClink(MainCamera.camera.transform.position);
        Haptics.Buzz(Haptics.Hand.Both, 0.2f, 40f, 0.4f);
        GameMessages.Show($"Dinner with {FriendBodies.NameOf(friend)}. For {_minutes:0} minutes you get hungry and thirsty more slowly.",
            "Dinner with a friend.");
    }

    /// <summary>Whether two meals were one dinner. The times are your own clock's, for both.</summary>
    internal static bool IsTogether(float mineAt, long myShip, float theirsAt, long theirShip, float within) =>
        myShip != 0 && myShip == theirShip && Mathf.Abs(mineAt - theirsAt) <= within;

    // Prefix on Survival.UpdateStats(seconds), which makes you hungry and thirsty for that much time.
    public static void UpdateStats_Prefix(ref float __0)
    {
        if (Lasts && Hunger.On && _on.Value)
        {
            __0 *= _slower;
        }
    }
}
