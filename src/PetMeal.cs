using System;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Feed the cuddlefish: hold a live fish out to it. It comes to your hand and eats it.
///
/// The game can do that, but only when your body bumps into the mouth of the creature, and it told nobody. For the
/// others, and for the server, the fish was still in your bag, and it came back when you joined again. So here the
/// hand counts, the game's own way of eating does the rest, and then the server hears that the fish is gone. That last
/// part goes for every creature you feed, such as a Stalker.
/// </summary>
internal static class PetMeal
{
    private const string Munch = "event:/creature/cute_fish/interact_feed";
    private const float SeesFrom = 12f, FriendsSeesFrom = 5f, OnMonitorFrom = 6f, ChewsFor = 4.1f, NextAfter = 6f, LookFor = 0.8f;

    // How far you have to hold it out, from your eyes, and how near the mouth it has to be. In metres. Less, and it would
    // eat every fish you carry past it.
    private static float _heldOut = 0.42f, _notBelow = 0.45f, _bite = 0.4f, _biteOnMonitor = 0.75f;
    private static float _mouthAhead = 0.3f; // From the middle of the cuddlefish to its mouth.

    private static readonly ShipSystems.Faults Trouble = new("pet-meal", "Couldn't feed a cuddlefish from your hand");

    private static ConfigEntry<bool> _on;
    private static Func<MeleeAttack, GameObject, bool, bool> _eat;
    private static float _nextMeal, _lookedSince = -1f;

    public static void Bind(ConfigFile config) => _on = config.Bind("World", "FeedTheCuddlefish", true,
        "Hold a small live fish out to a cuddlefish. It comes to your hand and eats it.");

    public static void Register()
    {
        var eat = AccessTools.Method(typeof(MeleeAttack), "TryEat");
        if (eat == null)
        {
            return;
        }
        _eat = (Func<MeleeAttack, GameObject, bool, bool>)Delegate.CreateDelegate(typeof(Func<MeleeAttack, GameObject, bool, bool>), eat);
        Hooks.Add(Hooks.Game, "MeleeAttack", "TryEat", typeof(PetMeal), prefix: nameof(TryEat_Prefix), postfix: nameof(TryEat_Postfix));
    }

    // Prefix on MeleeAttack.TryEat(GameObject preyGameObject, bool holdingByPlayer). Afterwards the fish is destroyed.
    public static void TryEat_Prefix(GameObject __0, bool __1, out Guid __state)
    {
        __state = default;
        if (__1 && __0 && !Trouble.Off)
        {
            try
            {
                NitroxBridge.TryGetId(__0, out __state);
            }
            catch (Exception e)
            {
                Trouble.Note(e);
            }
        }
    }

    // It only says "held by a player" for the player of this game.
    public static void TryEat_Postfix(MeleeAttack __instance, bool __1, bool __result, Guid __state)
    {
        if (!__result || !__1 || __state == default)
        {
            return; // Without an id it isn't a multiplayer game.
        }
        try
        {
            NitroxBridge.SendGone(__state);
            if (__instance.creature is CuteFish fish)
            {
                Fed(fish);
            }
        }
        catch (Exception e)
        {
            Trouble.Note(e);
        }
    }

    private static void Fed(CuteFish fish)
    {
        _nextMeal = Time.unscaledTime + NextAfter;
        PetTouch.HoldOff(ChewsFor + 1f); // Your hand is right at its face.
        Haptics.Buzz(Haptics.Hand.Right, 0.3f, 45f, 0.5f); // It nibbles.
        Chew(fish);
        if (NitroxBridge.TryGetId(fish.gameObject, out Guid id))
        {
            ShipPet.Send(ShipPet.Fed, id);
        }
    }

    /// <summary>A friend fed one.</summary>
    public static void Heard(Guid id)
    {
        GameObject body = NitroxBridge.FindObject(id);
        if (body && body.TryGetComponent(out CuteFish fish))
        {
            Chew(fish);
        }
    }

    private static void Chew(CuteFish fish) => PetTouch.Play(fish, Munch, "feed", ChewsFor);

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (_eat == null || Trouble.Off || PetSync.All.Count == 0 || !_on.Value || Time.unscaledTime < _nextMeal)
        {
            return;
        }
        try
        {
            Offer();
        }
        catch (Exception e)
        {
            Trouble.Note(e);
        }
    }

    public static void Reset() => _lookedSince = -1f;

    private static void Offer()
    {
        Player player = Player.main;
        Camera eyes = MainCamera.camera;
        if (!ShipHome.InSession || !Inventory.main || !player || !eyes || player.cinematicModeActive || WaitScreen.IsWaiting || !HelmControls.HandsFree()
            || player.currentSub || player.currentEscapePod) // It is outside, and would swim against the wall.
        {
            return;
        }
        Pickupable food = Inventory.main.GetHeld();
        if (!food || !food.gameObject.activeInHierarchy || !food.TryGetComponent(out LiveMixin life) || !life.IsAlive() || !food.GetComponent<Creature>())
        {
            _lookedSince = -1f;
            return;
        }
        Vector3 meat = food.transform.position;
        CuteFish fish = Nearest(meat, out PetSync.Pet pet);
        if (!fish || !fish.TryGetComponent(out MeleeAttack jaws) || !jaws.CanEat(CreatureData.GetBehaviourType(food.gameObject), true)
            || !IsOffered(eyes.transform, meat, fish.transform.position))
        {
            return;
        }
        Vector3 toFish = fish.transform.position - meat;
        bool mine = NitroxBridge.InSession(out ushort me) && (!pet.Known || pet.Word.Owner == me);
        PetCall.LetBe(fish); // It came when you called, and now it comes to your hand.
        if (mine) // A friend's fish is moved by their game. It eats from your hand, but you have to go to it.
        {
            Vector3 side = toFish.sqrMagnitude > 0.04f ? toFish.normalized : eyes.transform.forward;
            PetSteer.To(fish, meat + side * 0.1f, -side, 3f, 0.1f); // Right into your hand, as its mouth comes first.
        }
        Vector3 mouth = jaws.mouth ? jaws.mouth.transform.position : fish.transform.position + fish.transform.forward * _mouthAhead;
        float reach = Hooks.SubmersedVr ? _bite : _biteOnMonitor;
        if (Mathf.Min((mouth - meat).magnitude, toFish.magnitude) < reach)
        {
            _eat(jaws, food.gameObject, true); // The rest happens in the postfix, as when the game itself does it.
        }
    }

    private static CuteFish Nearest(Vector3 meat, out PetSync.Pet found)
    {
        found = null;
        float best = float.MaxValue;
        foreach (PetSync.Pet pet in PetSync.All)
        {
            if (!pet.Fish || !PetCall.IsLoose(pet.Fish) || PetEscort.Has(pet.Fish))
            {
                continue;
            }
            float away = (pet.Fish.transform.position - meat).sqrMagnitude;
            float sees = PetSync.IsFriends(pet.Fish) ? FriendsSeesFrom : SeesFrom; // Your own swims around you, often further off.
            if (away < sees * sees && away < best)
            {
                best = away;
                found = pet;
            }
        }
        return found?.Fish;
    }

    /// <summary>With a headset: your arm is stretched out. On a monitor: you look at the cuddlefish for a moment.</summary>
    private static bool IsOffered(Transform eyes, Vector3 meat, Vector3 fish)
    {
        if (Hooks.SubmersedVr)
        {
            return IsHeldOut(eyes.position, meat);
        }
        if (!IsLookedAt(eyes.forward, fish - eyes.position))
        {
            _lookedSince = -1f;
            return false;
        }
        _lookedSince = _lookedSince < 0f ? Time.unscaledTime : _lookedSince;
        return Time.unscaledTime - _lookedSince >= LookFor;
    }

    /// <summary>Whether the hand is out in front. One that hangs down at your side is right below your eyes.</summary>
    internal static bool IsHeldOut(Vector3 eyes, Vector3 hand)
    {
        Vector3 arm = hand - eyes;
        return arm.x * arm.x + arm.z * arm.z > _heldOut * _heldOut && arm.y > -_notBelow;
    }

    internal static bool IsLookedAt(Vector3 look, Vector3 way) => way.sqrMagnitude < OnMonitorFrom * OnMonitorFrom && Vector3.Dot(look.normalized, way.normalized) > 0.9f;
}
