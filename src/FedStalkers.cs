using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A stalker you fed is your friend, whichever game moves it.
///
/// When you hold out a fish and a stalker eats it, it likes you for a minute. But only your own game knew. Nitrox lets
/// one player's game decide what a creature does, and when that was your friend's, the stalker went on attacking you.
///
/// Now your game says who fed which stalker, and the others make it your avatar's friend, as the game does with you.
/// The game knows one friend at a time, so when both of you fed it, it follows the first and leaves both alone.
/// </summary>
internal static class FedStalkers
{
    private sealed class Meal
    {
        public Creature Eater;
        public GameObject From;
        public float Until;
    }

    private const float LikesFor = 60f; // As in the game's Stalker.Befriend.
    private const int MaxFailures = 5;

    private static readonly List<Meal> Meals = new();
    private static int _failures;

    public static void Register()
    {
        WorldNews.Listen(WorldNews.Fed, Received);
        Hooks.Add(Hooks.Game, "Stalker", "OnFishEat", typeof(FedStalkers), postfix: nameof(Ate_Postfix));
        Hooks.Add(Hooks.Game, "Creature", "IsFriendlyTo", typeof(FedStalkers), postfix: nameof(Friendly_Postfix));
    }

    // Postfix on Stalker.OnFishEat. The fish can only be in the hand of this game's own player.
    public static void Ate_Postfix(Stalker __instance, GameObject __0)
    {
        if (_failures > MaxFailures)
        {
            return;
        }
        try
        {
            if (__0 && __0.GetComponentInParent<Player>() && NitroxBridge.TryGetId(__instance.gameObject, out Guid id))
            {
                WorldNews.Send(WorldNews.Fed, id);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // Postfix on Creature.IsFriendlyTo, which the game asks before it goes for someone.
    public static void Friendly_Postfix(Creature __instance, GameObject __0, ref bool __result)
    {
        if (Meals.Count == 0 || __result || !__0)
        {
            return;
        }
        foreach (Meal meal in Meals)
        {
            if (ReferenceEquals(meal.Eater, __instance) && ReferenceEquals(meal.From, __0) && Time.time < meal.Until)
            {
                __result = true;
                return;
            }
        }
    }

    private static void Received(ushort sender, int flags, Guid id, long extra)
    {
        GameObject body = NitroxBridge.FindObject(id), friend = NitroxBridge.BodyOf(NitroxBridge.FindRemote(sender));
        if (!body || !friend || !body.TryGetComponent(out Stalker stalker))
        {
            return;
        }
        Meals.RemoveAll(m => !m.Eater || !m.From || Time.time >= m.Until || (m.Eater == stalker && m.From == friend));
        Meals.Add(new Meal { Eater = stalker, From = friend, Until = Time.time + LikesFor });
        stalker.Friendliness.Add(stalker.feedFriendlinessIncrement);
        GameObject current = stalker.GetFriend();
        if (!current || current == friend)
        {
            stalker.SetFriend(friend, LikesFor);
        }
    }

    public static void Reset() => Meals.Clear();

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("fed-stalkers", $"Couldn't tell your friends that you fed a stalker: {e}");
    }
}
