using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx.Configuration;
using HarmonyLib;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of WorldTogether can be tried without the game.</summary>
internal static class WorldTogetherTests
{
    private enum Colour { DeepBlue, Red }

    public static void Run()
    {
        WireTests.LoadNitrox();
        string missing = "";
        try { NitroxBridge.ResolveWorld(); } catch (Exception e) { missing = e.Message; }
        Check("world: everything needed from Nitrox was found", missing == "", missing);
        News();
        Doors();
        Boxes();
        Pets();
        LostPets();
        Memory();
        AirMessages();
        Breathing();
        Settings();
    }

    private static void News()
    {
        var random = new System.Random(5);
        bool same = true, exact = true;
        for (int i = 0; i < 2000; i++)
        {
            var bytes = new byte[16];
            random.NextBytes(bytes);
            var id = new Guid(bytes);
            long extra = i == 0 ? 0 : i == 1 ? WorldNews.MostExtra : (long)(random.NextDouble() * WorldNews.MostExtra);
            WorldNews.Pack(id, extra, out Vector3 position, out Quaternion rotation);
            // As it travels: every number as four bytes.
            float Sent(float number) => BitConverter.ToSingle(BitConverter.GetBytes(number), 0);
            exact &= Sent(rotation.w) == rotation.w && !float.IsNaN(position.x + position.y + position.z + rotation.x + rotation.y + rotation.z + rotation.w);
            same &= WorldNews.TryUnpack(position, rotation, out Guid back, out long extraBack) && back == id && extraBack == extra;
        }
        Check("world: an id and five more bytes arrive as they were sent", same && exact);
        bool junk = WorldNews.TryUnpack(new Vector3(0.5f, 0f, 0f), new Quaternion(0f, 0f, 0f, 1f), out _, out _)
            || WorldNews.TryUnpack(new Vector3(-1f, 0f, 0f), new Quaternion(0f, 0f, 0f, 1f), out _, out _)
            || WorldNews.TryUnpack(new Vector3(0f, 1 << 24, 0f), new Quaternion(0f, 0f, 0f, 1f), out _, out _)
            || WorldNews.TryUnpack(new Vector3(0f, 0f, float.NaN), new Quaternion(0f, 0f, 0f, 1f), out _, out _);
        Check("world: numbers that no message can have are refused", !junk);
        byte[] kinds = { WorldNews.Opened, WorldNews.Pet, WorldNews.Petted, WorldNews.Fed, WorldNews.AirOffer, WorldNews.AirTaken };
        Check("world: every kind of message fits beside the flags", kinds.Distinct().Count() == kinds.Length && kinds.All(k => k > 0 && k < 16));
    }

    private static void Doors()
    {
        Check("doors: an open door isn't sealed again", SealedDoors.KeepsOurs(false, 100f, true, 80f));
        Check("doors: a cut doesn't get shorter", SealedDoors.KeepsOurs(true, 60f, true, 40f));
        Check("doors: a longer cut is taken over", !SealedDoors.KeepsOurs(true, 40f, true, 60f) && !SealedDoors.KeepsOurs(true, 40f, true, 40f));
        Check("doors: open wins", !SealedDoors.KeepsOurs(true, 90f, false, 0f) && !SealedDoors.KeepsOurs(false, 100f, false, 0f));
    }

    private static void Boxes()
    {
        FieldInfo known = AccessTools.Field(typeof(KnownTech), "knownTech");
        object before = known.GetValue(null);
        try
        {
            known.SetValue(null, new HashSet<TechType> { TechType.Seaglide });
            static BlueprintHandTarget Box(TechType blueprint)
            {
                var box = (BlueprintHandTarget)FormatterServices.GetUninitializedObject(typeof(BlueprintHandTarget)); // Unity isn't running.
                box.unlockTechType = blueprint;
                return box;
            }

            BlueprintHandTarget closed = Box(TechType.Beacon), open = Box(TechType.Seaglide);
            Check("boxes: a friend's word doesn't shut one whose blueprint you still need", !OpenedThings.IsDone(closed));
            Check("boxes: with the blueprint it shows as opened", OpenedThings.IsDone(open));
            open.used = true;
            Check("boxes: one that is open already is left alone", !OpenedThings.IsDone(open));
        }
        finally
        {
            known.SetValue(null, before);
        }
    }

    private static void Pets()
    {
        PetSync.Word first = PetSync.Next(null, 3, 100, false, false);
        Check("pets: a new fish belongs to whoever let it go, even when it stays", first.Owner == 3 && first.Said == 100 && !first.Follows);
        PetSync.Word follow = PetSync.Next(first, 8, 100, true, false), stay = PetSync.Next(follow, 3, 90, false, true);
        Check("pets: follow makes it yours, stay leaves it with whoever has it", follow.Owner == 8 && follow.Follows && stay.Owner == 8 && !stay.Follows && stay.Farewell);
        Check("pets: what was said last counts, also after the clock went back", follow.IsNewerThan(first) && stay.IsNewerThan(follow) && !first.IsNewerThan(stay));
        PetSync.Word mine = PetSync.Next(first, 8, 200, true, false), theirs = PetSync.Next(first, 9, 200, true, false);
        Check("pets: said at the same moment, all games pick the same one", theirs.IsNewerThan(mine) && !mine.IsNewerThan(theirs) && !mine.IsNewerThan(mine));

        bool sent = true, kept = true;
        foreach (PetSync.Word word in new[] { first, follow, stay, new PetSync.Word { Owner = ushort.MaxValue, Said = (1 << 24) - 1, Follows = true, Farewell = true } })
        {
            long extra = PetSync.Pack(word, out int flags);
            sent &= extra <= WorldNews.MostExtra && flags < 16 && PetSync.Unpack(extra, flags).Equals(word);
            kept &= PetSync.TryRead(PetSync.Write(word), out PetSync.Word back) && back.Equals(word);
        }
        Check("pets: what is known of a fish arrives, and is remembered", sent && kept);
        Check("pets: a broken line in the file is ignored", new[] { null, "", "5", "x 5", "5 x", "70000 5", "5 -1", "5 99999999" }.All(t => !PetSync.TryRead(t, out _)));

        Vector3 place = PetSync.Behind(new Vector3(100f, -50f, 0f), new Vector3(0f, -50f, 0f), 40f);
        Check("pets: a fish left behind comes to the edge of the friend's range", Near(place, new Vector3(40f, -50f, 0f)));
        Vector3 up = PetSync.Behind(new Vector3(0f, 90f, 0f), new Vector3(0f, -10f, 0f), 40f);
        Vector3 on = PetSync.Behind(new Vector3(0f, -10f, 0f), new Vector3(0f, -10f, 0f), 40f);
        Check("pets: never above the surface, and always somewhere", up.y == -1f && Near(on, new Vector3(0f, -10f, 0f)));

        PetSync.TryRead(null, out PetSync.Word nothing);
        var strange = new PetSync.Pet { Follows = nothing.Follows };
        Check("pets: one that this PC has never heard of waits, and isn't claimed", !nothing.Follows && !PetSync.IsTold(strange, false, false));
        Check("pets: it is claimed once you tell it something", PetSync.IsTold(strange, true, false) && PetSync.IsTold(strange, false, true));
        Check("pets: one that you let go is yours at once", PetSync.IsTold(new PetSync.Pet { LetGo = true, Follows = true }, true, false));
    }

    private static void LostPets()
    {
        var pet = new PetSync.Pet { Place = new Vector3(0f, -10f, 0f) };
        string Asked(float from, float to, Func<float, Vector3> place)
        {
            var times = new List<float>();
            for (float now = from; now < to; now++)
            {
                if (PetSync.AsksAgain(pet, place(now), now))
                {
                    times.Add(now);
                    pet.NextTake = now + 5f; // As Steer does.
                }
            }
            return string.Join(" ", times);
        }

        string calm = Asked(0f, 60f, now => new Vector3(now * 10f, -10f, 0f));
        Check("pets: one that swims along isn't asked for again", calm == "", calm);
        string far = Asked(60f, 200f, _ => new Vector3(900f, -10f, 0f));
        Check("pets: after a jump the server is asked for it, for a while", far == "60 65 70 75 80 85", far);

        // What is needed so that a creature from the bag can be let go only once.
        var creature = (WaterParkCreature)FormatterServices.GetUninitializedObject(typeof(WaterParkCreature));
        var carry = (Pickupable)FormatterServices.GetUninitializedObject(typeof(Pickupable));
        BagCreatures.MakeCarried(creature, carry);
        Check("bag: the game finds what it has to take away when you let a creature go", ReferenceEquals(creature.pickupable, carry) && creature.bornInside);
    }

    private static bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-4f;

    private static void Memory()
    {
        Guid crate = Guid.NewGuid(), fish = Guid.NewGuid();
        var memory = new HomeMemory();
        memory.Opened.Put(crate, "");
        memory.Pets.Put(fish, "3 100 follows");
        HomeMemory back = HomeMemory.Read(memory.Write());
        Check("world: opened crates and pets are remembered", back.Opened.Get(crate) == "" && back.Pets.Get(fish) == "3 100 follows" && back.Write() == memory.Write());
        HomeMemory old = HomeMemory.Read("{\"places\": [\"" + crate + "\"]}");
        Check("world: a file from an older version is still read", old.Places.Count == 1 && old.Opened.Count == 0 && old.Pets.Count == 0);
    }

    private static void AirMessages()
    {
        bool fine = true;
        foreach (ushort to in new ushort[] { 0, 1, 300, ushort.MaxValue })
        {
            foreach (float amount in new[] { 0f, 0.25f, 1.337f, 2.5f })
            {
                foreach (float mine in new[] { 0f, 12.34f, 225f, 5000f })
                {
                    long extra = SharedAir.Pack(to, amount, mine);
                    SharedAir.Unpack(extra, out ushort toBack, out float amountBack, out float mineBack);
                    fine &= extra >= 0 && extra <= WorldNews.MostExtra && toBack == to
                        && amountBack <= amount + 1e-4f && amount - amountBack < 0.011f && mineBack <= mine + 1e-4f && (mine > 400f || mine - mineBack < 0.11f);
                }
            }
        }
        Check("air: an offer arrives, and never as more than it was", fine);
    }

    private static void Breathing()
    {
        Check("air: nobody gives their last 10 seconds", SharedAir.ToOffer(10f) == 0f && SharedAir.ToOffer(3f) == 0f && SharedAir.ToOffer(11f) == 1f && SharedAir.ToOffer(200f) == 2.5f);
        Check("air: a friend who has enough takes none", SharedAir.ToTake(40f, 75f, 200f, 2.5f, false) == 0f);
        Check("air: a tank that is less than half full counts as not enough", SharedAir.ToTake(37f, 75f, 200f, 2.5f, false) == 2.5f
            && SharedAir.ToTake(38f, 75f, 200f, 2.5f, false) == 0f);
        Check("air: you read what is in both tanks", SharedAir.Tanks(84.4f, 30.6f, "Ben") == " You 84 s, Ben 31 s." && SharedAir.Tanks(84.4f, 0f, "Ben") == " You 84 s.");
        Check("air: a friend without any gets it", SharedAir.ToTake(0f, 45f, 60f, 2.5f, false) == 2.5f);
        Check("air: it goes on once it has begun", SharedAir.ToTake(40f, 75f, 200f, 2.5f, true) == 2.5f);
        Check("air: not more than fits in the tank", SharedAir.ToTake(44f, 45f, 200f, 2.5f, true) == 1f && SharedAir.ToTake(45f, 45f, 200f, 2.5f, true) == 0f);
        Check("air: never from the one who has less", SharedAir.ToTake(8f, 45f, 6f, 2.5f, false) == 0f);

        // A minute of holding on, with both breathing.
        float giver = 60f, taker = 1f, start = giver + taker, breathed = 0f, lowest = giver;
        bool sharing = false;
        for (int step = 0; step < 120; step++)
        {
            float took = SharedAir.ToTake(taker, 45f, giver, SharedAir.ToOffer(giver), sharing);
            sharing = took > 0f;
            taker += took;
            giver -= took;
            lowest = Mathf.Min(lowest, giver);
            if (step % 6 == 5 && giver >= 3f && taker >= 3f) // Once in 3 seconds.
            {
                giver -= 3f;
                taker -= 3f;
                breathed += 6f;
            }
        }
        Check("air: no air is lost or made up", Mathf.Abs(giver + taker + breathed - start) < 0.01f, $"{giver:F1} and {taker:F1} left");
        Check("air: both end with about the same", Mathf.Abs(giver - taker) < 7f && breathed >= 40f, $"{breathed:F0} seconds breathed");
    }

    private static void Settings()
    {
        Check("options: a setting's name becomes words", OptionsPage.Words("ShareMyHands") == "Share my hands" && OptionsPage.Words("Knock") == "Knock"
            && OptionsPage.Words("YouTubeAgreed") == "YouTube agreed"
            && OptionsPage.Words("ShowVRHands") == "Show VRHands" && OptionsPage.Words("") == "");
        bool nice = true;
        foreach ((float from, float to) in new[] { (-0.5f, 0.5f), (0f, 1f), (-0.3f, 0.3f), (0f, 10f), (5f, 60f), (0f, 0.2f) })
        {
            float step = OptionsPage.Step(from, to), steps = (to - from) / step;
            nice &= steps > 19.9f && steps < 50.1f;
        }
        Check("options: a slider has 20 to 50 steps", nice);
        Check("options: a slider's crumbs are gone", OptionsPage.OnStep(0.14999f, 0.02f) == 0.14f && OptionsPage.OnStep(-0.30000004f, 0.05f) == -0.3f);
        float line = OptionsPage.LineHeight(10, 733f, 10f, 70f);
        Check("options: ten pages fit above the Back button, nine stay as they are", 10 * line + 9 * 10f <= 733.01f && line > 60f && OptionsPage.LineHeight(9, 733f, 10f, 70f) == 70f);

        string folder = Path.Combine(Path.GetTempPath(), "HundoBuddyTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "test.cfg");
            var config = new ConfigFile(path, false);
            config.Bind("Diagnostics", "Verbose", false, "Write more.");
            config.Bind("Newer", "Something", true, "New.");
            config.Bind("Together", "Greet", true, "Says hello.");
            ConfigEntry<float> height = config.Bind("Hands", "OffsetUp", 0f, new ConfigDescription("Higher.", new AcceptableValueRange<float>(-0.5f, 0.5f)));
            config.Bind("Hands", "Colour", Colour.DeepBlue, "Which colour.");
            config.Bind("Hands", "Name", "x", "Needs a keyboard.");
            config.Bind("Hands", "Endless", 1f, "Has no limits.");
            config.Bind("World", "SettingsInOptionsMenu", true, "The page itself.");
            config.Bind("Input", "KeepNitroxHotkeys", true, "Keeps them.");
            List<List<ConfigEntryBase>> sections = OptionsPage.Sections(config);
            string order = string.Join(" ", sections.Select(s => s[0].Definition.Section + ":" + string.Join(",", s.Select(e => e.Definition.Key))));
            Check("options: every setting that a laser can change is there, in a sensible order",
                order == "Together:Greet Hands:OffsetUp,Colour Input:KeepNitroxHotkeys Newer:Something Diagnostics:Verbose", order);
            Check("options: the help says what is usual, and what needs a restart",
                OptionsPage.Help(height) == "Higher.\n\nUsually: 0" && OptionsPage.Help(sections[2][0]) == "Keeps them. Counts after a restart.\n\nUsually: on"
                && OptionsPage.Help(sections[1][1]) == "Which colour.\n\nUsually: Deep blue");
            height.Value = OptionsPage.OnStep(0.23999f, OptionsPage.Step(-0.5f, 0.5f));
            Check("options: a change is in the file at once", File.ReadAllText(path).Contains("OffsetUp = 0.24"));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
