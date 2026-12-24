using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using HundoBuddy;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of ShipHome can be tried without the game.</summary>
internal static class ShipHomeTests
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    public static void Run()
    {
        WireTests.LoadNitrox();
        SpawnLoop();
        SpawnSlices();
        Members();
        Messages();
        Memory();
        MemoryFile();
        CabinetTimes();
        InBed();
        TimeSkips();
    }

    private static void SpawnLoop()
    {
        MethodBase loop = Hooks.FindMember(Assembly.Load("NitroxClient").GetType("NitroxClient.GameLogic.Entities", true), "SpawnBatchAsync.MoveNext");
        List<CodeInstruction> before = PatchProcessor.GetOriginalInstructions(loop);
        List<OpCode> codes = before.Select(i => i.opcode).ToList();
        int labels = before.Sum(i => i.labels.Count), blocks = before.Sum(i => i.blocks.Count);
        MethodInfo left = AccessTools.Method(typeof(SpawnPace), nameof(SpawnPace.Left));

        List<CodeInstruction> after = SpawnPace.SpawnBatch_Transpiler(before).ToList();
        int calls = after.Count(i => i.Calls(left));
        Check("home: loading asks for its slice at the start and after every frame", calls == 2, $"{calls} places");
        bool shape = after.Count == codes.Count + 2;
        for (int i = 0, was = 0; shape && i < after.Count; i++, was++)
        {
            if (after[i].Calls(left))
            {
                // One value taken off the stack and one put on, as before. It must still be added to the time.
                shape &= after[i - 1].opcode == OpCodes.Pop && after[i + 1].opcode == OpCodes.Add;
                was--;
            }
            else
            {
                shape &= after[i].opcode == codes[was] || (after[i].opcode == OpCodes.Pop && codes[was] == OpCodes.Ldfld && after[i + 1].Calls(left));
            }
        }
        Check("home: nothing else in Nitrox's loading changes", shape && after.Sum(i => i.labels.Count) == labels && after.Sum(i => i.blocks.Count) == blocks);

        var other = new List<CodeInstruction> { new(OpCodes.Ldc_R4, 0.4f), new(OpCodes.Ret) };
        Check("home: a Nitrox that loads differently is left alone", SpawnPace.SpawnBatch_Transpiler(other).Select(i => i.opcode).SequenceEqual(new[] { OpCodes.Ldc_R4, OpCodes.Ret }));
    }

    private static void SpawnSlices()
    {
        const float frame = 1f / 90;
        float slice = 0.002f, least = 1f;
        int late = 0;
        for (int i = 0; i < 8; i++)
        {
            slice = SpawnPace.NextSlice(slice, frame * 2, frame, ref late);
            least = Math.Min(least, slice);
        }
        Check("home: loading steps back while frames come late, but never stops", least > 0f && least < 0.0005f, $"{least * 1000:F2} ms");
        int frames = 0;
        for (; slice < 0.002f && frames < 1000; frames++) slice = SpawnPace.NextSlice(slice, frame * 1.1f, frame, ref late);
        Check("home: and picks up again within a second", frames > 5 && frames < 72, $"{frames} frames");
        Check("home: loading never takes more than 2 ms of a frame in VR", SpawnPace.NextSlice(0.002f, frame, frame, ref late) <= 0.002f && SpawnPace.SliceFor(false, -1, 0.002f) <= 0.002f);

        // A headset waits for its next picture, so a frame that takes a little too long takes twice as long.
        float Play(float work, int count, out float loaded)
        {
            int onTime = 0;
            loaded = 0f;
            for (int i = 0; i < count; i++)
            {
                float took = (float)Math.Ceiling((work + slice) / frame) * frame;
                onTime += took < frame * 1.5f ? 1 : 0;
                loaded += slice / count;
                slice = SpawnPace.NextSlice(slice, took, frame, ref late);
            }
            return (float)onTime / count;
        }
        Play(0.016f, 600, out float atHalfRate);
        Check("home: loading goes on where the game only reaches half the headset's rate", atHalfRate > 0.0008f, $"{atHalfRate * 1000:F2} ms");
        Play(0.0105f, 100, out _);
        float back = Play(0.0105f, 300, out _);
        Check("home: and doesn't hold it at half the rate afterwards", back > 0.7f, $"{back:P0} on time");

        Check("home: behind the loading screen it takes more", SpawnPace.SliceFor(true, -1, 0.0003f) >= 0.01f && SpawnPace.SliceFor(true, 30, 0.002f) > 0.013f);
        Check("home: with a frame limit Nitrox's own slice stays", Math.Abs(SpawnPace.SliceFor(false, 60, 0.001f) - 0.4f / 60) < 1e-6f);
        Check("home: a headset that doesn't say its rate gets a common one", SpawnPace.Rate(0f) == 72f && SpawnPace.Rate(float.NaN) == 72f && SpawnPace.Rate(120f) == 120f);
    }

    /// <summary>The private parts of the game that are used by name.</summary>
    private static void Members()
    {
        Type Of(string name) => Hooks.FindType("Assembly-CSharp", name);
        var missing = new List<string>();
        void Field(string type, string name, Type kind)
        {
            if (Of(type)?.GetField(name, Any)?.FieldType != kind) missing.Add($"{type}.{name}");
        }
        void Method(string type, string name, params string[] args)
        {
            ParameterInfo[] found = Of(type)?.GetMethod(name, Any)?.GetParameters();
            if (found == null || !found.Select(p => p.ParameterType.Name).SequenceEqual(args)) missing.Add($"{type}.{name}");
        }
        Field("Player", "lastValidSub", Of("SubRoot"));
        Field("SubRoot", "subModulesDirty", typeof(bool));
        Method("SubRoot", "SetExtraDepth");
        Field("MedicalCabinet", "doorOpen", typeof(bool));
        Method("Bed", "ExitInUseMode", "Player", "Boolean");
        Method("Bed", "ResetAnimParams", "Animator");
        Check("home: everything private in the game is still there", missing.Count == 0, string.Join(", ", missing));
    }

    private static void Messages()
    {
        string missing = "";
        try { if (!NitroxBridge.ResolveHome()) missing = "not resolved"; } catch (Exception e) { missing = e.Message; }
        Check("home: everything needed from Nitrox was found", missing == "", missing);

        object command = NitroxBridge.ServerCommandPacket("time day");
        Check("home: the command to change the time is as Nitrox sends it", (string)command.GetType().GetProperty("Cmd").GetValue(command) == "time day");

        Guid id = Guid.NewGuid();
        object cabinet = NitroxBridge.CabinetPacket(id, true, false, 1234.5f);
        object Get(string name) => cabinet.GetType().GetProperty(name).GetValue(cabinet);
        Check("home: a cabinet's message has everything in its place",
            Get("Id").ToString() == id.ToString() && (bool)Get("DoorOpen") && !(bool)Get("HasMedKit") && (float)Get("NextSpawnTime") == 1234.5f);
    }

    private static void Memory()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        var shelf = new HomeMemory.Shelf(2);
        bool put = shelf.Put(a, "") && shelf.Put(b, "") && !shelf.Put(b, "") && shelf.Put(a, "");
        Check("home: the last ship you were in comes first, and only a change counts as one", put && shelf.IdAt(0) == a && shelf.IdAt(1) == b && shelf.Count == 2);
        shelf.Put(c, "x");
        Check("home: the oldest is forgotten when there are too many", shelf.Count == 2 && shelf.Get(b) == null && shelf.Get(a) == "" && shelf.Get(c) == "x");

        var memory = new HomeMemory();
        memory.Places.Put(a, "");
        memory.Places.Put(b, "");
        memory.Cabinets.Put(c, 98765.43f.ToString("R", CultureInfo.InvariantCulture));
        memory.Pictures.Put(a, "screenshots/2026-12-24_00001.jpg");
        memory.Pictures.Put(b, @"odd ""name"" with \ and ], in it.jpg");
        string text = memory.Write();
        HomeMemory back = HomeMemory.Read(text);
        Check("home: what is remembered comes back the same, in the same order",
            back.Write() == text && back.Places.IdAt(0) == b && back.Places.IdAt(1) == a && back.Pictures.Get(a) == "screenshots/2026-12-24_00001.jpg"
            && back.Pictures.Get(b) == @"odd ""name"" with \ and ], in it.jpg" && back.Cabinets.Get(c) == "98765.43");
        Check("home: an empty memory comes back empty", HomeMemory.Read(new HomeMemory().Write()).Write() == new HomeMemory().Write());

        int most = 0;
        bool fine = true;
        for (int cut = 0; cut <= text.Length; cut++)
        {
            try { most = Math.Max(most, HomeMemory.Read(text.Substring(0, cut)).Places.Count); } catch (Exception) { fine = false; }
        }
        HomeMemory junk = HomeMemory.Read("{\"places\": [\"no id\", 5, \"\"], \"cabinets\": {}, \"pictures\": [\"" + a + "\"]}");
        Check("home: a broken file does no harm", fine && most == 2 && junk.Places.Count == 0 && junk.Cabinets.Count == 0);
    }

    private static void MemoryFile()
    {
        string folder = Path.Combine(Path.GetTempPath(), "HundoBuddyTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "home.json");
            bool none = HomeMemory.Load(path).Places.Count == 0;
            Guid id = Guid.NewGuid();
            var memory = new HomeMemory();
            HomeMemory.Save(path, memory.Write());
            memory.Places.Put(id, "");
            HomeMemory.Save(path, memory.Write());
            Check("home: the file is written, replaced and read", none && HomeMemory.Load(path).Places.Get(id) == "" && Directory.GetFiles(folder).Length == 1);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static void CabinetTimes()
    {
        bool known = MedicalCabinets.TryRead("5300.25", 5000f, 600f, out float at);
        Check("home: a medical cabinet goes on where it was", known && at == 5300.25f);
        MedicalCabinets.TryRead("5300.25", 1000f, 600f, out at);
        Check("home: after the server went back to an older save, it takes one whole wait at most", at == 1600f);
        Check("home: a cabinet nobody knows about is left alone", !MedicalCabinets.TryRead(null, 5000f, 600f, out _)
            && !MedicalCabinets.TryRead("soon", 5000f, 600f, out _) && !MedicalCabinets.TryRead("-1", 5000f, 600f, out _) && !MedicalCabinets.TryRead("NaN", 5000f, 600f, out _));
    }

    private static void InBed()
    {
        const byte up = 0, lying = 1, may = 2;
        var roster = new List<ushort> { 3, 7 };
        var missing = new List<ushort>();
        var heard = new Dictionary<ushort, SleepTogether.Word>();
        SleepTogether.Crew Judge(float now) => SleepTogether.Judge(roster, heard, now, missing);

        heard[3] = new SleepTogether.Word(lying, 100f);
        Check("sleep: someone whose HundoBuddy never answered isn't waited for", Judge(101f) == SleepTogether.Crew.SomeSilent && missing.SequenceEqual(new ushort[] { 7 }));
        heard[7] = new SleepTogether.Word(up, 100f);
        Check("sleep: it knows who is still up", Judge(101f) == SleepTogether.Crew.SomeUp && missing.SequenceEqual(new ushort[] { 7 }));
        heard[7] = new SleepTogether.Word(lying | may, 101f);
        Check("sleep: everyone is in bed", Judge(102f) == SleepTogether.Crew.AllInBed && missing.Count == 0);
        Check("sleep: someone whose game no longer says so isn't in bed", Judge(112.5f) == SleepTogether.Crew.SomeUp && missing.SequenceEqual(new ushort[] { 3 }));
        roster.Remove(7);
        Check("sleep: someone who left isn't waited for", Judge(102f) == SleepTogether.Crew.AllInBed);

        roster = new List<ushort> { 3, 7 };
        Check("sleep: only one asks for the time to change", SleepTogether.WhoSkips(5, true, roster, heard) == 5 && SleepTogether.WhoSkips(9, true, roster, heard) == 7
            && SleepTogether.WhoSkips(5, false, roster, heard) == 7);
        heard[7] = new SleepTogether.Word(lying, 101f);
        Check("sleep: and nobody when nobody may", SleepTogether.WhoSkips(5, false, roster, heard) == -1);
        Check("sleep: names are put together as one would say them", SleepTogether.Joined(new[] { "Ann" }) == "Ann" && SleepTogether.Joined(new[] { "Ann", "Ben" }) == "Ann and Ben"
            && SleepTogether.Joined(new[] { "Ann", "Ben", "Cem" }) == "Ann, Ben and Cem" && SleepTogether.Joined(new string[0]) == "");
    }

    /// <summary>What Nitrox's server makes of the command, see TimeKeeper.ChangeTime.</summary>
    private static void TimeSkips()
    {
        double least = double.MaxValue, most = 0;
        bool wakes = true;
        for (double time = 0; time < 2400; time += 0.5)
        {
            double skip = SleepTogether.Command(time) switch
            {
                "time day" => 1200 - time % 1200 + 600,
                "time night" => 1200 - time % 1200,
                _ => 600 - time % 600,
            };
            least = Math.Min(least, skip);
            most = Math.Max(most, skip);
            double ofDay = time % 1200, woke = (time + skip) % 1200;
            wakes &= ofDay < 300 || ofDay >= 900 ? Math.Abs(woke - 600) < 1e-6 : woke < 1e-6 || woke > 1200 - 1e-6;
        }
        Check("sleep: at night until noon, during the day until midnight", wakes);
        Check("sleep: always a proper sleep, and never more than a night", least > 299 && most <= 900, $"{least:F0} to {most:F0} seconds");
    }
}
