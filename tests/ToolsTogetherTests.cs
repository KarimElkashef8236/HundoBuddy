using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of ToolsTogether can be tried without the game.</summary>
internal static class ToolsTogetherTests
{
    public static void Run()
    {
        Parts();
        Ids();
        Sounds();
        Air();
        AirOfTwo();
        Closing();
        Trails();
        Doctor();
    }

    private static void Parts()
    {
        string missing = "";
        try { if (!NitroxBridge.ResolveTools()) missing = "not resolved"; } catch (Exception e) { missing = e.Message; }
        Check("tools: everything needed from Nitrox was found", missing == "", missing);
        Check("tools: when a tool makes sparks or foam can be read", ToolEffects.Resolve());
        Check("tools: a friend's flare can be lit", FlareLook.Resolve());
        // Another player can have an older or a newer version.
        Check("tools: the numbers in the messages stay what they are",
            Enum.GetValues(typeof(ToolNews.Work)).Cast<ToolNews.Work>().Select(w => $"{(byte)w}{w}").SequenceEqual(new[] { "0Nothing", "1Holding", "2Building" })
            && Enum.GetValues(typeof(ToolNews.Shot)).Cast<ToolNews.Shot>().Select(s => $"{(byte)s}{s}")
                .SequenceEqual(new[] { "1Propulsion", "2Repulsion", "3Stasis", "4TrailDisc", "5TrailGone", "6HowAreYou", "7ThisIsHow" }));
    }

    private static void Ids()
    {
        var ids = new List<Guid> { new("ffffffff-ffff-ffff-ffff-ffffffffffff"), new("00000000-0000-0000-0000-000000000001"), new("01000000-0000-0000-0000-000000000000") };
        for (int i = 0; i < 200; i++) ids.Add(Guid.NewGuid());
        int same = 0;
        foreach (Guid id in ids)
        {
            ItemId.Pack(id, 87.5f, out Vector3 p, out Quaternion r);
            object packet = NitroxBridge.EventPacket(HandCodec.EncodeEvent(PeerEvents.ToolWork, 2, 0), p, r);
            NitroxBridge.ReadEvent(packet, out Vector3 gotP, out Quaternion gotR);
            if (ItemId.Unpack(gotP, gotR, out Guid got, out float value) && got == id && value == 87.5f) same++;
        }
        Check("tools: a thing's id and a number survive the way through Nitrox", same == ids.Count, $"{same} of {ids.Count}");
        ItemId.Pack(ids[5], 0f, out Vector3 place, out Quaternion rest);
        Check("tools: no id is made of what isn't one",
            !ItemId.Unpack(new Vector3(-place.x - 1f, place.y, place.z), rest, out _, out _)
            && !ItemId.Unpack(new Vector3(0.5f, place.y, place.z), rest, out _, out _)
            && !ItemId.Unpack(place, new Quaternion(rest.x, rest.y, 256f, 0f), out _, out _)
            && !ItemId.Unpack(new Vector3(1 << 24, place.y, place.z), rest, out _, out _)
            && !ItemId.Unpack(Vector3.zero, new Quaternion(0f, 0f, 0f, 0f), out _, out _));
    }

    private static void Sounds()
    {
        bool falls = true;
        for (float d = 0f; d < 30f; d += 0.5f) falls &= FriendSound.Loudness(d + 0.5f) <= FriendSound.Loudness(d);
        Check("tools: a friend's tool is loud next to you, and silent far away",
            FriendSound.Loudness(0f) == 1f && FriendSound.Loudness(2f) == 1f && FriendSound.Loudness(20f) == 0f && FriendSound.Loudness(500f) == 0f && falls);
    }

    private static TankAir.Note Note(int air, int at) => new() { Air = air, At = at };

    private static void Air()
    {
        const LargeWorldEntity.CellLevel World = LargeWorldEntity.CellLevel.Global, Near = LargeWorldEntity.CellLevel.Near;
        Check("light stick: only one made for the whole world that lies in a patch of sea needs its place put right",
            TorchFixes.NeedsItsPlace(World, Near) && !TorchFixes.NeedsItsPlace(World, World)
            && !TorchFixes.NeedsItsPlace(Near, Near) && !TorchFixes.NeedsItsPlace(Near, World));

        TankAir.Note Told(TankAir.Note note) => TankAir.Read(TankAir.Write(note), out TankAir.Note back) ? back : Note(-1, -1);
        Check("tanks: air is remembered in whole seconds, and never more than there was",
            Told(TankAir.Next(null, 44.9f, 500)).Equals(Note(44, 500)) && Told(TankAir.Next(null, 0f, 0)).Equals(Note(0, 0))
            && Told(TankAir.Next(null, -3f, 7)).Equals(Note(0, 7)) && Told(TankAir.Next(null, 1e9f, int.MaxValue)).Equals(Note(0xFFFF, 0xFFFFFF)));
        Check("tanks: nonsense in the file is no air note at all",
            new[] { null, "", " ", "x", "-5", "1.5", "99999999999", "5000000", "75 ", "75 x", "75 -1", "75 99999999", "75 1 2" }.All(text => !TankAir.Read(text, out _)));
        Check("tanks: a note without a time is older than any other",
            TankAir.Read("75", out TankAir.Note old) && old.Equals(Note(75, 0)) && Note(80, 1).IsNewerThan(old));
        Guid id = Guid.NewGuid();
        var memory = new HomeMemory();
        memory.Tanks.Put(id, TankAir.Write(Note(75, 4321)));
        HomeMemory back = HomeMemory.Read(memory.Write());
        Check("tanks: the note is there again the next time", back.Tanks.Get(id) == "75 4321" && back.Pictures.Count == 0);
        Check("tanks: a file from before there were any still opens",
            HomeMemory.Read("{\n  \"places\": [\n    \"" + id + "\"\n  ],\n  \"cabinets\": [],\n  \"pictures\": []\n}\n") is { } before && before.Places.Count == 1 && before.Tanks.Count == 0);

        bool same = true;
        foreach (TankAir.Note note in new[] { Note(0, 0), Note(75, 4321), Note(0xFFFF, 0xFFFFFF), Note(0, 0xFFFFFF), Note(0xFFFF, 0) })
        {
            WorldNews.Pack(id, TankAir.Pack(note), out Vector3 p, out Quaternion r);
            NitroxBridge.ReadEvent(NitroxBridge.EventPacket(HandCodec.EncodeEvent(PeerEvents.TankAir, 2, 0), p, r), out p, out r);
            same &= WorldNews.TryUnpack(p, r, out Guid got, out long extra) && got == id && TankAir.Unpack(extra).Equals(note);
        }
        Check("tanks: a note survives the way through Nitrox", same);
    }

    private static void AirOfTwo()
    {
        // Both tell what they know when they meet, and both must end up with the same.
        static (TankAir.Note A, TankAir.Note B) Meet(TankAir.Note a, TankAir.Note b) => (b.IsNewerThan(a) ? b : a, a.IsNewerThan(b) ? a : b);
        TankAir.Note empty = Note(5, 100), full = Note(75, 900);
        Check("tanks: the newest note wins for both, whoever made it",
            Meet(empty, full).Equals((full, full)) && Meet(full, empty).Equals((full, full))
            && Meet(Note(75, 100), Note(5, 900)).Equals((Note(5, 900), Note(5, 900))));
        Check("tanks: of two notes from the same moment both take the smaller one",
            Meet(Note(75, 100), Note(5, 100)).Equals((Note(5, 100), Note(5, 100))) && !empty.IsNewerThan(empty));
        TankAir.Note next = TankAir.Next(full, 30f, 400);
        Check("tanks: a new note counts, even after the server went back to an older save", next.IsNewerThan(full) && next.Air == 30);
    }

    // Nitrox closes the game at once when you leave. Nothing else runs after that.
    private static void Closing()
    {
        FieldInfo mine = typeof(HomeMemory).GetField("_mine", BindingFlags.Static | BindingFlags.NonPublic);
        FieldInfo writeAt = typeof(HomeMemory).GetField("_writeAt", BindingFlags.Static | BindingFlags.NonPublic);
        PropertyInfo config = typeof(BepInEx.Paths).GetProperty("ConfigPath");
        object mineBefore = mine.GetValue(null), configBefore = config.GetValue(null);
        string folder = Path.Combine(Path.GetTempPath(), "HundoBuddyTests-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(folder, "HundoBuddy-home.json");
        Directory.CreateDirectory(folder);
        try
        {
            Guid id = Guid.NewGuid();
            var memory = new HomeMemory();
            memory.Tanks.Put(id, TankAir.Write(Note(74, 150)));
            config.SetValue(null, folder);
            mine.SetValue(null, memory);
            ShipHome.Closing();
            bool quiet = !File.Exists(path);
            writeAt.SetValue(null, float.MaxValue); // Something changed, and the time to write it hasn't come.
            ShipHome.Closing();
            Check("tanks: what still waits to be written is on the disk when the game has closed, and nothing else is written",
                quiet && File.Exists(path) && HomeMemory.Load(path).Tanks.Get(id) == "74 150" && float.IsPositiveInfinity((float)writeAt.GetValue(null)));
        }
        finally
        {
            writeAt.SetValue(null, float.PositiveInfinity);
            mine.SetValue(null, mineBefore);
            config.SetValue(null, configBefore);
            Directory.Delete(folder, true);
        }
    }

    private static void Trails()
    {
        bool same = true;
        foreach (int reel in new[] { 0, 1, 2, 500, 65535 })
        {
            for (int disc = 0; disc < SharedTrail.MostDiscs; disc++)
            {
                same &= SharedTrail.ReadCode(SharedTrail.Code(reel, disc), out int gotReel, out int gotDisc) && gotReel == reel && gotDisc == disc;
            }
        }
        Check("trail: which disc it is survives in one float", same);
        Check("trail: nonsense is no disc", new[] { -1f, 0.5f, float.NaN, float.PositiveInfinity, 1e9f }.All(code => !SharedTrail.ReadCode(code, out _, out _)));
        Check("trail: a disc is told once, and again only when it really moved",
            SharedTrail.IsNews(null, Vector3.zero) && !SharedTrail.IsNews(Vector3.zero, new Vector3(0.3f, 0f, 0.3f)) && SharedTrail.IsNews(Vector3.zero, new Vector3(0f, 0.6f, 0f)));
    }

    private static void Doctor()
    {
        Check("doctor: the report has the friend's own numbers",
            DoctorScanner.Report(new Vector3(79.6f, 60.2f, 12f), 44.7f, 135f) == "health 80, air 45 of 135, food 60, water 12.");
        Check("doctor: no food and water in a game without hunger", DoctorScanner.Report(new Vector3(100f, -1f, -1f), 45f, 45f) == "health 100, air 45 of 45.");
        string Say(float health, float food, float water, float air, int pick = 0) => DoctorScanner.Opinion(new Vector3(health, food, water), air, 100f, pick);
        Check("doctor: what is urgent comes first",
            Say(20f, 5f, 5f, 5f).Contains("first aid") && Say(100f, 5f, 5f, 5f).Contains("blue") && Say(100f, 5f, 5f, 90f).Contains("water") && Say(100f, 5f, 90f, 90f).Contains("Feed"));
        var healthy = new HashSet<string>();
        for (int pick = 0; pick < 6; pick++) healthy.Add(Say(100f, 90f, 90f, 90f, pick));
        Check("doctor: there is an opinion about the healthy, too", healthy.Count == 6 && Say(100f, -1f, -1f, 90f, 1) == Say(100f, 90f, 90f, 90f, 1));
    }
}
