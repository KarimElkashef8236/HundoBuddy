using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using HundoBuddy;
using HundoBuddy.Halls;
using UnityEngine;

namespace HundoBuddyTests;

/// <summary>What the Quest 3 profile takes and gives back, how it finds the picture's size, and the line about the frame rate.</summary>
internal static class QuestProfileTests
{
    private static void Check(string name, bool ok, string detail = "") => Program.Check("Quest 3: " + name, ok, detail);

    public static void Run()
    {
        Names();
        Values();
        File();
        Sizes();
        Meter();
        Hints();
        Places();
        Sense();
        Rewritten();
        NoGarbage();
    }

    private static void Names()
    {
        const string plus = "oculus_quest_plus_controller_left oculus_quest_plus_controller_right", touch = "oculus_quest2_controller_left oculus_quest2_controller_right";
        string[] his = { "Oculus Meta Quest 3 oculus", "Oculus Quest3", "Quest 3", "META_QUEST_3", "Virtual Desktop Quest 3", "Meta Quest 3S", "eureka" };
        Check("each program's name for it is known", his.All(n => QuestProfile.IsQuest3(n, "")));
        Check("its controllers give it away when the name doesn't", QuestProfile.IsQuest3("Oculus Rift S", plus));
        string[] others = { "Oculus Quest2", "Meta Quest Pro", "Valve Index", "HTC Vive Pro 3", "Oculus Rift S", "", null };
        Check("no other headset is taken for one", others.All(n => !QuestProfile.IsQuest3(n, touch) && !QuestProfile.IsQuest3(n, null)));
        Check("what was left alone comes back from the file", QuestProfile.ReadLeft(" Water, RenderScale,, ").SequenceEqual(new[] { "Water", "RenderScale" }) && !QuestProfile.ReadLeft(null).Any());
    }

    private static void Values()
    {
        float there = 50f;
        int writes = 0;
        var value = new QuestProfileValue("Shadows", () => there, v => { there = v; writes++; });
        value.Take(35f);
        Check("a value is lowered", there == 35f && value.IsOurs && value.Theirs == 50f && !value.WasChanged);
        value.Take(35f);
        value.Set(35f);
        Check("and only written once", writes == 1);
        value.Set(12f);
        value.Set(80f);
        Check("never above what the player has", there == 50f);
        value.Set(35f);
        value.Give();
        Check("and given back", there == 50f && !value.IsOurs);

        there = 20f;
        writes = 0;
        value.Take(35f);
        value.Give();
        Check("a value that is lower already isn't touched", there == 20f && writes == 0);

        there = 50f;
        value.Take(35f);
        there = 70f;
        Check("a change by the player is seen", value.WasChanged);
        value.Give();
        Check("and stays when the profile goes", there == 70f && !value.IsOurs);
        value.Take(35f);
        there = 70f;
        value.Drop();
        value.Set(35f);
        Check("a value that isn't ours is never written", there == 70f);
    }

    private sealed class Written : GameSettings.ISerializer
    {
        public readonly Dictionary<string, object> All = new();

        private T Put<T>(string name, T value)
        {
            All[name] = value;
            return value;
        }

        public bool IsReading() => false;
        public bool Serialize(string name, bool value) => Put(name, value);
        public int Serialize(string name, int value) => Put(name, value);
        public float Serialize(string name, float value) => Put(name, value);
        public string Serialize(string name, string value) => Put(name, value);
        public Color32 Serialize(string name, Color32 value) => Put(name, value);
    }

    private static void File()
    {
        var file = new Written();
        var honest = new QuestProfileFile.Honest(file, (name, now) => name == "VR/RenderScale" ? 1f : name == "Graphics/WaterSurfaceQuality" ? 1f : now);
        float scale = honest.Serialize("VR/RenderScale", 0.85f);
        int water = honest.Serialize("Graphics/WaterSurfaceQuality", 0), other = honest.Serialize("Graphics/Quality", 2);
        Check("the game's file gets what the player has", (float)file.All["VR/RenderScale"] == 1f && (int)file.All["Graphics/WaterSurfaceQuality"] == 1);
        Check("and the game goes on with what is in force", scale == 0.85f && water == 0);
        Check("everything else goes through", other == 2 && (int)file.All["Graphics/Quality"] == 2 && honest.Serialize("a", true) && honest.Serialize("b", "c") == "c"
            && file.All.Count == 5 && !honest.IsReading());
        // The names are the game's. If an update writes them differently, the profile's numbers would end up in the file.
        string[] names = PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(GameSettings), "SerializeGraphicsSettings"))
            .Concat(PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(GameSettings), "SerializeVRSettings")))
            .Select(i => i.operand as string).ToArray();
        Check("the game still uses these names", new[] { "VR/RenderScale", "Graphics/WaterSurfaceQuality", "Graphics/AntiAliasingQuality" }.All(n => names.Any(s => s == n)));
    }

    /// <summary>A graphics card for which a part of the work follows the number of pixels.</summary>
    private sealed class Card
    {
        public readonly QuestProfileScale Size = new();
        private readonly float _fixed, _pixels;
        public int Changes;

        /// <param name="whole">Milliseconds at the full size.</param>
        public Card(float whole, float own = 1f, float share = 0.8f)
        {
            _fixed = whole * (1f - share);
            _pixels = whole * share;
            Size.Start(own);
            Dark();
        }

        public float Time(float heavier = 1f) => (_fixed + _pixels * Size.Now * Size.Now) * heavier;

        public void Dark()
        {
            if (Size.IsWaiting)
            {
                Size.Done();
                Changes++;
            }
        }

        public Card Play(float hertz, int looks, float heavier = 1f, bool isDark = true)
        {
            for (int i = 0; i < looks; i++)
            {
                Size.See(Time(heavier), 1000f / hertz);
                if (isDark)
                {
                    Dark();
                }
            }
            return this;
        }
    }

    private static bool Is(float a, float b) => Mathf.Abs(a - b) < 0.001f;

    private static void Sizes()
    {
        // The evening's numbers: 16 ms at the full size.
        var start = new QuestProfileScale();
        start.Start(1f);
        start.See(16f, 8.3f);
        start.See(16f, 8.3f);
        start.See(16f, 8.3f);
        Check("it starts at 0.85, whatever was measured before", Is(start.Now, 1f) && Is(start.Wanted, 0.85f));
        Check("at 72 Hz 0.85 is enough", Is(new Card(16f).Play(72f, 20).Size.Now, 0.85f), new Card(16f).Time().ToString("0.0"));
        Card ninety = new Card(16f).Play(90f, 2);
        Check("at 90 Hz it takes two looks for a step", Is(ninety.Size.Now, 0.80f));
        ninety.Play(90f, 40);
        Check("and ends at 0.70, without going up and down", Is(ninety.Size.Now, 0.70f) && ninety.Changes == 4, $"{ninety.Size.Now:0.00}, {ninety.Changes} changes, {ninety.Time():0.0} ms");
        Check("at 120 Hz nothing is blurred in vain: half the rate is all there is", Is(new Card(16f).Play(120f, 60).Size.Now, 0.85f));
        Card light = new Card(8f).Play(72f, 9);
        Check("a calm card waits for five minutes", Is(light.Size.Now, 0.85f));
        light.Play(72f, 1);
        Check("then the picture gets better by one step", Is(light.Size.Now, 0.90f));
        light.Play(72f, 100);
        Check("up to the player's own", Is(light.Size.Now, 1f));
        Check("and never above it", Is(new Card(4f, own: 0.8f).Play(72f, 100).Size.Now, 0.8f) && Is(new Card(4f, own: 0.93f).Play(72f, 100).Size.Now, 0.93f));
        Check("an own size between the steps goes to the next round one", Is(new Card(20f, own: 0.78f).Play(72f, 2).Size.Now, 0.75f));

        // One that looks as if it could be reached, and can't, because less follows the pixels than was hoped.
        Card vain = new Card(14.5f, share: 0.6f).Play(120f, 12);
        Check("it notices early that the full rate is out of reach", vain.Changes == 2 && Is(vain.Size.Now, 0.80f), $"{vain.Changes} changes, {vain.Time():0.0} ms");
        Card nearly = new Card(12.4f, share: 0.5f).Play(120f, 12);
        Check("a card that needs little is only tried down to the smallest", nearly.Size.Now >= 0.699f, $"{nearly.Size.Now:0.00}, {nearly.Time():0.0} ms");
        nearly.Play(120f, 100);
        int tried = nearly.Changes;
        nearly.Play(120f, 1200);
        Check("and what was in vain isn't tried over and over", nearly.Changes - tried <= 40, $"{nearly.Changes - tried} changes in 10 hours, {nearly.Size.Now:0.00}");

        Card waiting = new Card(16f).Play(90f, 4, isDark: false);
        Check("without a dark moment nothing changes", Is(waiting.Size.Now, 0.85f) && Is(waiting.Size.Wanted, 0.80f));
        waiting.Play(90f, 2, heavier: 0.6f, isDark: false);
        Check("and it is forgotten when it got lighter meanwhile", !waiting.Size.IsWaiting);
        Card hitch = new Card(10f).Play(72f, 1, heavier: 3f).Play(72f, 1).Play(72f, 1, heavier: 3f).Play(72f, 5);
        Check("a single heavy half minute changes nothing", hitch.Changes == 1);
        Card unknown = new Card(16f);
        unknown.Size.See(0f, 11f);
        unknown.Size.See(0f, 11f);
        unknown.Size.See(16f, 0f);
        Check("without numbers nothing changes", !unknown.Size.IsWaiting);
        int most = 0;
        bool isRound = Enumerable.Range(0, 200).All(n =>
        {
            var card = new Card(6f + n * 0.1f, own: 0.7f + n % 7 * 0.05f);
            card.Play(n % 3 == 0 ? 72f : n % 3 == 1 ? 90f : 120f, 150);
            int before = card.Changes;
            card.Play(n % 3 == 0 ? 72f : n % 3 == 1 ? 90f : 120f, 240); // Two hours.
            most = Math.Max(most, card.Changes - before);
            return card.Size.Now is >= 0.699f and <= 1.001f;
        });
        Check("whatever the card, it stays between 0.70 and 1, and mostly as it is", isRound && most <= 16, $"at most {most} changes in 2 hours");
    }

    private static void Meter()
    {
        var meter = new FrameRateMeter(5);
        for (int i = 0; i < 120; i++)
        {
            meter.Frame(i == 7 ? 0.1f : 1f / 60f);
        }
        foreach (float gpu in new[] { 14f, 15f, 80f, 14.8f, 15.2f, 1f, 1f })
        {
            meter.Times(new FrameTimes(gpu, 0f, 0f, 0f, 2f, 12f));
        }
        Check("the rate and the middle of the times", Mathf.Abs(meter.Rate - 57.6f) < 0.2f && meter.Gpu == 15f && meter.Cpu == 10f && meter.Longest == 0.1f, $"{meter.Rate} {meter.Gpu} {meter.Cpu}");
        string line = FrameRateLog.Line(meter, 120f, 12, 0.85f, "aboard", 3, 40);
        Check("the line of a minute", line == "Pictures: 58 of 120 a second, graphics card 15.0 ms, game 10.0 ms, 12 dropped, longest 100 ms, size 0.85, aboard. "
            + "Memory cleaned 3 times, 40 pieces of sea put away while loading.", line);
        meter.Clear();
        Check("a new minute starts from nothing", meter.Seconds == 0f && meter.Rate == 0f && meter.Gpu == 0f && meter.Longest == 0f);
        Check("four times have a middle as well", FrameRateMeter.Middle(new[] { 9f, 1f, 3f, 5f, 0f }, 4) == 4f);
        Check("time spent waiting for the game isn't the card's", new FrameTimes(15f, 7f, 1f, 1f, 0f, 0f).Gpu == 9f && new FrameTimes(8f, 9f, 1f, 1f, 0f, 0f).Gpu == 8f);
        Check("numbers that are missing don't count", new FrameTimes(0f, 7f, 1f, 1f, 0f, 0f).Gpu == 9f && new FrameTimes(12f, 0f, 0f, 1f, 5f, 3f).Gpu == 12f && default(FrameTimes).Gpu == 0f
            && new FrameTimes(1f, 1f, 1f, 1f, 5f, 3f).Cpu == 0f);
    }

    private static void Hints()
    {
        Check("16 ms: 72 Hz, with a smaller picture", FrameRateHint.Better(120f, 16f, 10f, 0.49f) == 72);
        Check("not when the picture can't get smaller", FrameRateHint.Better(120f, 16f, 10f, 1f) == 0);
        Check("9 ms: 90 Hz", FrameRateHint.Better(120f, 9f, 9f, 1f) == 90);
        Check("no rate that would be halved again", FrameRateHint.Better(120f, 30f, 10f, 0.49f) == 0 && FrameRateHint.Better(120f, 9f, 14f, 1f) == 0);
        Check("at 72 Hz there is nothing better", FrameRateHint.Better(72f, 16f, 10f, 0.49f) == 0 && FrameRateHint.Better(90f, 12f, 10f, 1f) == 72);
        Check("without numbers nothing is said", FrameRateHint.Better(120f, 0f, 0f, 1f) == 0);
    }

    private static void Places()
    {
        Check("where you are", FrameRatePlace.Word(false, false, false, false, false) == "outside" && FrameRatePlace.Word(true, true, false, false, false) == "aboard"
            && FrameRatePlace.Word(true, true, true, false, false) == "at the helm" && FrameRatePlace.Word(true, false, false, false, false) == "in a base"
            && FrameRatePlace.Word(true, true, false, true, false) == "in a small vehicle" && FrameRatePlace.Word(false, false, false, false, true) == "in the lifepod");
        Check("which room is around a game", FrameRatePlace.Room(true, Surroundings.GamesRoom) == "the games room" && FrameRatePlace.Room(false, Surroundings.GamesRoom) == "the ship"
            && FrameRatePlace.Room(true, Surroundings.DarkHall) == "the dark hall" && FrameRatePlace.Room(true, Surroundings.Cyclops) == "the ship");
    }

    // ---------- SteamVR's numbers ----------

#pragma warning disable 0649 // Set through the compiled calls.
    public struct FakeTiming
    {
        public uint m_nSize;
        public float m_flTotalRenderGpuMs, m_flPreSubmitGpuMs, m_flPostSubmitGpuMs, m_flCompositorRenderGpuMs, m_flNewPosesReadyMs, m_flNewFrameReadyMs;
    }

    public struct FakeStats
    {
        public uint m_nPid, m_nNumDroppedFrames;
    }
#pragma warning restore 0649

    public class FakeCompositor
    {
        public bool GetFrameTiming(ref FakeTiming timing, uint ago)
        {
            timing.m_flTotalRenderGpuMs = timing.m_nSize; // 28 bytes.
            timing.m_flPreSubmitGpuMs = 9f;
            timing.m_flPostSubmitGpuMs = 1f;
            timing.m_flCompositorRenderGpuMs = 2f;
            timing.m_flNewPosesReadyMs = 1f;
            timing.m_flNewFrameReadyMs = 1f + ago;
            return true;
        }

        public void GetCumulativeStats(ref FakeStats stats, uint size) => stats.m_nNumDroppedFrames = 100 + size;
    }

    public class FakeSystem
    {
        public bool IsInputAvailable() => true;
    }

    public static class FakeVr
    {
        public static FakeCompositor Compositor { get; set; }
        public static FakeSystem System { get; set; }
    }

    private static void Sense()
    {
        Func<FrameTimes> times = FrameRateSense.Times(typeof(FakeVr));
        Func<uint> dropped = FrameRateSense.Dropped(typeof(FakeVr));
        Func<bool> input = FrameRateSense.InputAsked(typeof(FakeVr));
        Check("without a headset there are no times", times().Gpu == 0f && dropped() == 0 && !input());
        FakeVr.Compositor = new FakeCompositor();
        FakeVr.System = new FakeSystem();
        FrameTimes one = times();
        Check("the times come through", one.Whole == 28f && one.Gpu == 12f && one.Cpu == 3f, $"{one.Whole} {one.Gpu} {one.Cpu}");
        Check("so do the others", dropped() == 108 && input());
        long before = GC.CollectionCount(0);
        for (int i = 0; i < 200000; i++)
        {
            times();
            dropped();
        }
        Check("and asking makes no garbage", GC.CollectionCount(0) - before <= 1);
        Check("another SteamVR is noticed", FrameRateSense.Times(typeof(Program)) == null && FrameRateSense.Dropped(typeof(Program)) == null && FrameRateSense.InputAsked(typeof(Program)) == null);
        Type real = Assembly.Load("SteamVR").GetType("Valve.VR.OpenVR");
        Check("the real SteamVR has them all", FrameRateSense.Times(real) != null && FrameRateSense.Dropped(real) != null && FrameRateSense.InputAsked(real) != null);
    }

    // ---------- What the game and Nitrox write into the log ----------

    private static void Rewritten()
    {
        MethodInfo reset = AccessTools.Method(typeof(EntityCell), "Reset");
        List<CodeInstruction> before = PatchProcessor.GetOriginalInstructions(reset), after = QuietCells.Reset_Transpiler(PatchProcessor.GetOriginalInstructions(reset)).ToList();
        MethodInfo noted = AccessTools.Method(typeof(QuietCells), nameof(QuietCells.Noted));
        int changed = Enumerable.Range(0, before.Count).Count(i => !Equals(before[i].operand, after[i].operand) && !(before[i].operand is System.Reflection.Emit.Label));
        Check("one of the two warnings about pieces of sea is counted, the other stays", before.Count == after.Count && changed == 1 && after.Count(i => Equals(i.operand, noted)) == 1
            && after.FindIndex(i => Equals(i.operand, noted)) > after.FindIndex(i => i.operand as string == "Resetting cell with {0} waiters {1}")
            && after.Count(i => i.operand is MethodInfo m && m.Name == "LogWarningFormat") == 1);
        int count = QuietCells.Count;
        QuietCells.Noted(null, "", null);
        Check("it is counted", QuietCells.Count == count + 1);

        MethodInfo scanned = AccessTools.Method(Hooks.FindType(Hooks.Client, "NitroxClient.GameLogic.StoryManager") ?? Assembly.Load("NitroxClient").GetType("NitroxClient.GameLogic.StoryManager"), "ScanCompleted");
        MethodInfo tell = AccessTools.Method(typeof(ScannedAway), nameof(ScannedAway.Tell));
        List<CodeInstruction> told = ScannedAway.Completed_Transpiler(PatchProcessor.GetOriginalInstructions(scanned)).ToList();
        Check("a friend's scan is told with what was scanned", told.Count(i => Equals(i.operand, tell)) == 1 && !told.Any(i => i.operand is MethodInfo m && m.Name == "SendMessage"));
    }

    // ---------- Asking Nitrox without leaving anything behind ----------

    private static void NoGarbage()
    {
        Check("the real Nitrox can be asked this way", NitroxBridge.Ready && NitroxBridge.RemoteReady);
        var friend = new Holder();
        var manager = new Holder { Friends = { [3] = friend } };
        PropertyInfo number = typeof(Holder).GetProperty(nameof(Holder.Number));
        Func<object, ushort, object> find = Compiled.Finder<ushort>(typeof(Holder).GetMethod(nameof(Holder.TryFind)));
        Action<object, List<ushort>> list = Compiled.Lister<ushort>(typeof(Holder).GetMethod(nameof(Holder.GetAll)), number);
        Func<object, ushort> id = Compiled.Getter<ushort>(number);
        var ids = new List<ushort>();
        list(manager, ids);
        Check("a friend is found by his number, and nobody else", ReferenceEquals(find(manager, 3), friend) && find(manager, 8) == null && ids.SequenceEqual(new ushort[] { 3 }) && id(friend) == 3);
        long before = GC.CollectionCount(0);
        for (int i = 0; i < 300000; i++)
        {
            ids.Clear();
            list(manager, ids);
            find(manager, 3);
        }
        Check("asking for him leaves nothing behind", GC.CollectionCount(0) - before <= 1 && ids.Count == 1, $"{GC.CollectionCount(0) - before} collections");

        PropertyInfo maybe = typeof(Holder).GetProperty(nameof(Holder.Maybe));
        Check("a number that may be missing", Compiled.Getter<ushort?>(maybe)(friend) == null && Compiled.Getter<ushort?>(number)(friend) == 3);
        var mail = new Holder { Speed = Vector3.one };
        PropertyInfo speed = typeof(Holder).GetProperty(nameof(Holder.Speed));
        Compiled.Setter<Vector3>(speed)(mail, Vector3.up);
        Check("a property is written and read", mail.Speed == Vector3.up && Compiled.Getter<Vector3>(speed)(mail) == Vector3.up);
        var odd = new Holder();
        ids.Clear();
        Compiled.Lister<ushort>(typeof(Holder).GetMethod(nameof(Holder.All)), typeof(Holder).GetProperty(nameof(Holder.Number)))(odd, ids);
        Check("also when they come as a list with a hole", ids.SequenceEqual(new ushort[] { 3, 3 }));
    }

    public class Holder
    {
        public Vector3 Speed { get; set; }
        public ushort Number => 3;
        public ushort? Maybe => null;
        public Dictionary<ushort, Holder> Friends { get; } = new();
        public bool TryFind(ushort id, out Holder friend) => Friends.TryGetValue(id, out friend);
        public IEnumerable<Holder> GetAll() => Friends.Values;
        public IEnumerable<Holder> All() => new[] { this, null, this };
    }
}
