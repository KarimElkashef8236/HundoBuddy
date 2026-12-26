using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A cuddlefish belongs to one of you.
///
/// Each game made its own player the fish's master, pulled it to within 40 m of them every 5 seconds, and kept "stay"
/// and "follow" to itself. Nitrox only shares where the fish is. So with friends it jumped about, and it forgot what it
/// was told. And after you died or were moved, nobody's game steered your fish any more: it hung still.
///
/// Now it belongs to whoever let it go, or last told it to follow. All games agree on that and on what it was told,
/// a friend who joins later hears it, and it is remembered on each PC. In a friend's game it keeps to your avatar. Your
/// own game asks to steer it, which also works when your friend has no HundoBuddy.
///
/// A fish that a PC has never heard of waits where it is until somebody tells it something. The server lets any game
/// that comes near steer it, so that says nothing about whose it is.
/// </summary>
internal static class PetSync
{
    /// <summary>What everyone knows about a cuddlefish. The one that was said last counts.</summary>
    internal struct Word
    {
        public ushort Owner;
        public int Said; // The game's time in seconds.
        public bool Follows, Farewell;

        public bool IsNewerThan(Word other) => Said != other.Said ? Said > other.Said : Owner > other.Owner;
    }

    internal sealed class Pet
    {
        public CuteFish Fish;
        public Guid Id;
        public bool Named, Known;
        public Word Word;
        public bool Follows, Farewell; // As this game last had it, to notice when you tell it something.
        public bool LetGo; // By this game, just now. Or called.
        public bool Taking;
        public float NextTake, AskUntil;
        public Vector3 Place; // Where it was a second ago.
    }

    private enum Whose
    {
        Mine,
        Friends,
        Unclear,
    }

    private const float LookEvery = 1f, TakeEvery = 5f, NearShip = 5f, Jump = 30f, AskFor = 30f;
    private const int MostSaid = (1 << 24) - 1, MaxFailures = 5;

    private static readonly List<Pet> Pets = new();
    private static readonly HashSet<CuteFish> LetGo = new(); // By this game, and not started yet.
    private static float _nextLook;
    private static int _failures;

    /// <summary>The cuddlefish in this world, apart from those in a tank or a bag.</summary>
    public static List<Pet> All => Pets;

    public static void Register()
    {
        WorldNews.Listen(WorldNews.Pet, Received);
        Hooks.Add(Hooks.Game, "CuteFish", "Start", typeof(PetSync), prefix: nameof(Start_Prefix), postfix: nameof(Start_Postfix));
        Hooks.Add(Hooks.Game, "CuteFish", "OnDrop", typeof(PetSync), postfix: nameof(Drop_Postfix));
        Hooks.Add(Hooks.Game, "CuteFish", "WarpToPlayer", typeof(PetSync), prefix: nameof(Warp_Prefix));
        Hooks.Add(Hooks.Game, "CreatureFollowPlayer", "ScheduledUpdate", typeof(PetSync), prefix: nameof(Follow_Prefix));
    }

    // Postfix on CuteFish.OnDrop. The game only calls it when you let one go, also when you die with it in your bag,
    // and before the fish starts. In a tank it doesn't start.
    public static void Drop_Postfix(CuteFish __instance)
    {
        if (!__instance.waterParkCreature.IsInsideWaterPark())
        {
            LetGo.Add(__instance);
        }
    }

    // Prefix on CuteFish.Start, which puts the fish into the state it was saved with. Nitrox has no such state, and the
    // game's own is to follow. One that isn't remembered here has to wait: a friend may have told it to stay.
    public static void Start_Prefix(CuteFish __instance)
    {
        try
        {
            if (!LetGo.Contains(__instance) && NitroxBridge.TryGetId(__instance.gameObject, out Guid id))
            {
                TryRead(HomeMemory.Mine.Pets.Get(id), out Word word);
                __instance._followingPlayer = word.Follows;
                __instance._goodbyePlayed = word.Farewell;
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    public static void Start_Postfix(CuteFish __instance) => Pets.Add(new Pet
    {
        Fish = __instance,
        LetGo = LetGo.Remove(__instance),
        Follows = __instance.followingPlayer,
        Farewell = __instance.goodbyePlayed,
        Place = __instance.transform.position,
    });

    // Prefix on CuteFish.WarpToPlayer, every 5 seconds.
    public static bool Warp_Prefix(CuteFish __instance)
    {
        if (PetEscort.Has(__instance))
        {
            return false; // It swims next to the ship you are in, which can be more than 40 m from you.
        }
        try
        {
            switch (WhoseIs(__instance, out GameObject friend))
            {
                case Whose.Mine:
                    return true;
                case Whose.Friends:
                    if (friend && __instance.followingPlayer)
                    {
                        WarpTo(__instance, friend.transform.position);
                    }
                    return false;
                default:
                    return !NitroxBridge.InSession(out _) || NitroxBridge.Systems.IsOurs(__instance.gameObject);
            }
        }
        catch (Exception e)
        {
            Failed(e);
            return true;
        }
    }

    // Prefix on CreatureFollowPlayer.ScheduledUpdate, which sets the place the fish keeps to, once a second.
    public static bool Follow_Prefix(CreatureFollowPlayer __instance, ref float ___timeNextUpdate)
    {
        if (Time.time <= ___timeNextUpdate || Pets.Count == 0)
        {
            return true;
        }
        try
        {
            if (!(__instance.creature is CuteFish fish) || WhoseIs(fish, out GameObject friend) != Whose.Friends)
            {
                return true;
            }
            ___timeNextUpdate = Time.time + __instance.updateInterval;
            if (friend)
            {
                Vector3 place = friend.transform.position + friend.transform.forward * __instance.distanceToPlayer;
                place.y = Mathf.Min(place.y, __instance.maxYPos);
                fish.leashPosition = place;
            }
            return false;
        }
        catch (Exception e)
        {
            Failed(e);
            return true;
        }
    }

    /// <summary>The friend is null when the fish is somebody's who isn't here now. Then it waits where it is.</summary>
    private static Whose WhoseIs(CuteFish fish, out GameObject friend)
    {
        friend = null;
        if (NitroxBridge.InSession(out ushort me) && _failures <= MaxFailures)
        {
            foreach (Pet pet in Pets)
            {
                if (ReferenceEquals(pet.Fish, fish) && pet.Known)
                {
                    if (pet.Word.Owner == me)
                    {
                        return Whose.Mine;
                    }
                    friend = NitroxBridge.BodyOf(NitroxBridge.FindRemote(pet.Word.Owner));
                    return Whose.Friends;
                }
            }
        }
        return Whose.Unclear;
    }

    // The game's own rules for the jump, with a friend in your place.
    private static void WarpTo(CuteFish fish, Vector3 friend)
    {
        Vector3 at = fish.transform.position;
        if ((friend - at).sqrMagnitude <= fish.warpDistance * fish.warpDistance
            || (LargeWorld.main && (LargeWorld.main.GetBiome(friend) ?? "").StartsWith("precursor", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }
        int found = UWE.Utils.OverlapSphereIntoSharedBuffer(at, NearShip);
        for (int i = 0; i < found; i++)
        {
            if (UWE.Utils.sharedColliderBuffer[i].GetComponentInParent<SubRoot>())
            {
                return;
            }
        }
        fish.transform.position = Behind(at, friend, fish.warpDistance);
    }

    /// <summary>As far from the friend as the game allows, on the side the fish is on, and below the surface.</summary>
    internal static Vector3 Behind(Vector3 fish, Vector3 friend, float distance)
    {
        Vector3 away = fish - friend;
        Vector3 place = friend + away * (distance / Mathf.Max(away.magnitude, 0.001f));
        place.y = Mathf.Min(place.y, -1f);
        return place;
    }

    public static void Tick()
    {
        if (Time.unscaledTime < _nextLook)
        {
            return;
        }
        _nextLook = Time.unscaledTime + LookEvery;
        if (Pets.Count == 0 || !DayNightCycle.main || !NitroxBridge.InSession(out ushort me))
        {
            return;
        }
        for (int i = Pets.Count - 1; i >= 0; i--)
        {
            if (!Pets[i].Fish)
            {
                Pets.RemoveAt(i);
            }
            else
            {
                Follow(Pets[i], me);
            }
        }
    }

    public static void Reset()
    {
        Pets.Clear();
        LetGo.Clear();
    }

    private static void Follow(Pet pet, ushort me)
    {
        CuteFish fish = pet.Fish;
        // The game stops a dead fish from following. That isn't something you told it.
        if (!fish.gameObject.activeInHierarchy || !fish.liveMixin || !fish.liveMixin.IsAlive() || fish.waterParkCreature.IsInsideWaterPark())
        {
            return;
        }
        if (!pet.Named)
        {
            if (!NitroxBridge.TryGetId(fish.gameObject, out pet.Id))
            {
                return;
            }
            pet.Named = true;
            pet.Known = TryRead(HomeMemory.Mine.Pets.Get(pet.Id), out pet.Word);
        }
        bool follows = fish.followingPlayer, farewell = fish.goodbyePlayed;
        if (IsTold(pet, follows, farewell))
        {
            pet.LetGo = false;
            pet.Word = Next(pet.Known ? pet.Word : (Word?)null, me, Mathf.FloorToInt(DayNightCycle.main.timePassedAsFloat), follows, farewell);
            pet.Known = true;
            pet.Follows = follows;
            pet.Farewell = farewell;
            Remember(pet.Id, pet.Word);
            WorldNews.Send(WorldNews.Pet, pet.Id, Pack(pet.Word, out int flags), flags);
        }
        if (pet.Known && pet.Word.Owner == me && follows)
        {
            Steer(pet);
        }
    }

    /// <summary>You called it, which means the same as telling it to follow you, wherever it is.</summary>
    internal static void Claim(Pet pet)
    {
        if (!pet.Fish.followingPlayer)
        {
            pet.Fish.followingPlayer = true;
        }
        pet.LetGo = true;
        _nextLook = 0f; // Tell the others now.
    }

    /// <summary>Whether it is a friend's by now. Not while the others haven't been told yet that you called it.</summary>
    internal static bool IsFriends(CuteFish fish)
    {
        foreach (Pet pet in Pets)
        {
            if (ReferenceEquals(pet.Fish, fish))
            {
                return pet.Known && !pet.LetGo && NitroxBridge.InSession(out ushort me) && pet.Word.Owner != me;
            }
        }
        return false;
    }

    /// <summary>Whether you told it something, or let it go. Only then does this game say whose it is.</summary>
    internal static bool IsTold(Pet pet, bool follows, bool farewell) => pet.LetGo || follows != pet.Follows || farewell != pet.Farewell;

    // The game that steers it sends its place to everyone. Without this it could be the game of a friend, or nobody's.
    private static void Steer(Pet pet)
    {
        GameObject body = pet.Fish.gameObject;
        bool asks = AsksAgain(pet, body.transform.position, Time.unscaledTime);
        if (NitroxBridge.Systems.IsOurs(body))
        {
            if (pet.Taking || asks)
            {
                pet.Taking = false;
                pet.NextTake = Time.unscaledTime + TakeEvery;
                NitroxBridge.HoldPetLoosely(body); // So that a friend can take it over later.
            }
        }
        else if (Time.unscaledTime >= pet.NextTake)
        {
            pet.NextTake = Time.unscaledTime + TakeEvery;
            pet.Taking = true;
            NitroxBridge.TakePet(body);
        }
    }

    /// <summary>
    /// Whether to ask the server for a fish that seems to be ours. When you die or are moved far away, the place where
    /// the fish is unloads, and the server takes it from you without a word. Then the fish jumps after you, but only in
    /// your game: for everyone else, and after you join again, it would still be at the old place. The server may be
    /// late, so this asks for a while after each jump.
    /// </summary>
    internal static bool AsksAgain(Pet pet, Vector3 place, float now)
    {
        if ((place - pet.Place).sqrMagnitude > Jump * Jump)
        {
            pet.AskUntil = now + AskFor;
        }
        pet.Place = place;
        return now < pet.AskUntil && now >= pet.NextTake;
    }

    /// <summary>
    /// What holds after you told a fish something, or let it go. "Follow" makes it yours, "stay" leaves it with whoever
    /// has it. Always later than what was said before, even when the server went back to an older save.
    /// </summary>
    internal static Word Next(Word? before, ushort me, int now, bool follows, bool farewell) => new()
    {
        Owner = follows || before == null ? me : before.Value.Owner,
        Said = Mathf.Clamp(Mathf.Max(now, before == null ? 0 : before.Value.Said + 1), 0, MostSaid),
        Follows = follows,
        Farewell = farewell,
    };

    private static void Received(ushort sender, int flags, Guid id, long extra)
    {
        Word word = Unpack(extra, flags);
        if (TryRead(HomeMemory.Mine.Pets.Get(id), out Word known) && !word.IsNewerThan(known))
        {
            return;
        }
        Remember(id, word);
        foreach (Pet pet in Pets)
        {
            if (pet.Fish && NitroxBridge.TryGetId(pet.Fish.gameObject, out Guid its) && its == id)
            {
                pet.Id = id;
                pet.Named = pet.Known = true;
                pet.Word = word;
                Obey(pet);
            }
        }
    }

    private static void Obey(Pet pet)
    {
        CuteFish fish = pet.Fish;
        if (!fish.liveMixin || !fish.liveMixin.IsAlive())
        {
            return;
        }
        fish._goodbyePlayed = pet.Farewell = pet.Word.Farewell;
        pet.Follows = pet.Word.Follows;
        if (fish.followingPlayer != pet.Word.Follows)
        {
            fish.followingPlayer = pet.Word.Follows;
        }
    }

    private static void Remember(Guid id, Word word)
    {
        if (HomeMemory.Mine.Pets.Put(id, Write(word)))
        {
            HomeMemory.Changed();
        }
    }

    /// <summary>Tells a newcomer about one of the fish this PC remembers.</summary>
    public static void Tell(int index)
    {
        Guid id = HomeMemory.Mine.Pets.IdAt(index);
        if (TryRead(HomeMemory.Mine.Pets.Get(id), out Word word))
        {
            WorldNews.Send(WorldNews.Pet, id, Pack(word, out int flags), flags);
        }
    }

    internal static long Pack(Word word, out int flags)
    {
        flags = (word.Follows ? 1 : 0) | (word.Farewell ? 2 : 0);
        return word.Owner | (long)word.Said << 16;
    }

    internal static Word Unpack(long extra, int flags) => new()
    {
        Owner = (ushort)(extra & 0xFFFF),
        Said = (int)(extra >> 16) & MostSaid,
        Follows = (flags & 1) != 0,
        Farewell = (flags & 2) != 0,
    };

    internal static string Write(Word word) =>
        string.Format(CultureInfo.InvariantCulture, "{0} {1}{2}{3}", word.Owner, word.Said, word.Follows ? " follows" : "", word.Farewell ? " farewell" : "");

    internal static bool TryRead(string text, out Word word)
    {
        word = default;
        string[] parts = (text ?? "").Split(' ');
        if (parts.Length < 2 || !ushort.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out word.Owner)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out word.Said) || word.Said > MostSaid)
        {
            return false;
        }
        word.Follows = Array.IndexOf(parts, "follows") > 0;
        word.Farewell = Array.IndexOf(parts, "farewell") > 0;
        return true;
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("pet-sync", $"Couldn't keep a cuddlefish the same for everyone: {e}");
    }
}
