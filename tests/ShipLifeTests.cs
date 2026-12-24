using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of ShipLife can be tried without the game.</summary>
internal static class ShipLifeTests
{
    public static void Run()
    {
        Ids();
        CreakRules();
        CreakRates();
        CreakTogether();
        CreakPlaces();
        Motion();
        Hum();
        Memory();
        MemoryFile();
        Moods();
        Switch();
        Power();
        GameParts();
    }

    private static void Ids()
    {
        var random = new System.Random(1);
        bool same = true, different = true;
        var seen = new HashSet<long>();
        for (int i = 0; i < 2000; i++)
        {
            long ship = ShipId.From(Guid.NewGuid());
            int number = random.Next(ShipId.Limit);
            different &= seen.Add(ship);
            same &= ShipId.Unpack(ShipId.Pack(ship, number), out long got, out int gotNumber) && got == ship && gotNumber == number;
        }
        Check("life: a ship's id and a time arrive exactly", same);
        Check("life: ships have different ids", different);
        bool refused = true;
        foreach (float bad in new[] { -1f, 0.5f, 16777216f, float.NaN, float.PositiveInfinity })
        {
            refused &= !ShipId.Unpack(new Vector3(bad, 1, 1), out _, out _) & !ShipId.Unpack(new Vector3(1, bad, 1), out _, out _)
                & !ShipId.Unpack(new Vector3(1, 1, bad), out _, out _);
        }
        Check("life: nonsense isn't taken for a ship", refused && !ShipId.Unpack(new Vector3(0, 0, 5), out _, out _));
    }

    // ---------- The groaning hull ----------

    private static void CreakRules()
    {
        Check("creaks: silent in the upper half of what the ship can take", float.IsInfinity(CreakClock.Gap(0f))
            && float.IsInfinity(CreakClock.Gap(0.499f)));
        bool falling = true;
        for (float share = 0.5f; share < 1f; share += 0.01f)
        {
            falling &= CreakClock.Gap(share + 0.01f) < CreakClock.Gap(share);
        }
        Check("creaks: more often the deeper", falling && Math.Abs(CreakClock.Gap(1f) - 75f) < 0.01f && CreakClock.Gap(3f) == CreakClock.Gap(1f));
        bool noHeavy = true;
        for (float chance = 0f; chance < 1f; chance += 0.01f)
        {
            noHeavy &= CreakClock.Level(0.75f, false, chance) < 2 && CreakClock.Level(0.5f, false, chance) == 0;
        }
        Check("creaks: heavy groans only near the limit", noHeavy && CreakClock.Level(1f, false, 0.1f) == 2 && CreakClock.Level(0.75f,
            true, 0.05f) == 2);
    }

    /// <summary>Groans in an hour at one depth, averaged over many hours.</summary>
    private static double PerHour(float share, bool moving, out float least)
    {
        var random = new System.Random(5);
        var clock = new CreakClock();
        const float crush = 1000f;
        clock.Board(share * crush, false, (float)random.NextDouble());
        int groans = 0;
        float since = 1000f;
        least = 1000f;
        const int hours = 200;
        for (int second = 0; second < hours * 3600; second++)
        {
            since++;
            // Up and down by a few metres more than counts as the same depth, too slowly for a dive.
            float depth = share * crush + (moving ? 12f * (second / 120 % 2 == 0 ? 1 : -1) : 0f);
            if (clock.Tick(1f, depth, crush, 0f, false))
            {
                groans++;
                least = Math.Min(least, since);
                since = 0f;
                clock.Restart(false, (float)random.NextDouble());
            }
        }
        return groans / (double)hours;
    }

    private static void CreakRates()
    {
        var moving = new List<double>();
        var resting = new List<double>();
        float least = 1000f;
        foreach (float share in new[] { 0.4f, 0.52f, 0.75f, 0.9f, 1f })
        {
            moving.Add(PerHour(share, true, out float a));
            resting.Add(PerHour(share, false, out float b));
            least = Math.Min(least, Math.Min(a, b));
        }
        string Text(List<double> list) => string.Join(" / ", list.Select(n => n.ToString("F1")));
        Check("creaks: an hour at 40, 52, 75, 90 and 100 percent, changing depth", moving[0] == 0 && moving[1] > 5 && moving[1] < 10
            && moving[4] > 40 && moving[4] < 50, Text(moving));
        Check("creaks: an hour at the same depth", resting[0] == 0 && resting[4] < 18 && resting[2] < 8, Text(resting));
        Check("creaks: never two within 20 seconds", least >= 20f, $"{least} s");

        var clock = new CreakClock();
        clock.Board(100f, false, 1f);
        var times = new List<int>();
        for (int second = 1; second <= 57; second++) // From 100 to 499 metres at 7 metres a second.
        {
            if (clock.Tick(1f, 100f + 7f * second, 1700f, 7f, false))
            {
                times.Add(second);
                clock.Restart(false, 0.5f);
            }
        }
        Check("creaks: a fast dive is heard, even in water that is shallow for the ship", times.Count is >= 1 and <= 2, string.Join(", ", times));

        var crushed = new CreakClock();
        crushed.Board(1200f, false, 0f);
        bool silent = true;
        for (int second = 0; second < 7200; second++)
        {
            silent &= !crushed.Tick(1f, 1200f, 1000f, 0f, true);
        }
        Check("creaks: nothing on top of the game's own sound of a hull being crushed", silent);
    }

    // Two games aboard the same ship. The first moves it. What one decides reaches the other a tenth of a second later.
    private static void CreakTogether()
    {
        var random = new System.Random(9);
        float Chance() => (float)random.NextDouble();
        var mover = new CreakClock();
        var rider = new CreakClock();
        mover.Board(850f, false, Chance());
        rider.Board(850f, true, Chance());
        int byMover = 0, byRider = 0;
        for (int second = 0; second < 100 * 3600; second++)
        {
            if (mover.Tick(1f, 850f, 1000f, 0f, false))
            {
                byMover++;
                mover.Restart(false, Chance());
                rider.Restart(true, Chance());
            }
            if (rider.Tick(1f, 850f, 1000f, 0f, false))
            {
                byRider++;
                rider.Restart(false, Chance());
                mover.Restart(false, Chance());
            }
        }
        Check("creaks: one game decides for both", byMover > 500 && byRider == 0, $"{byMover} and {byRider}");

        var alone = new CreakClock();
        alone.Board(850f, true, Chance());
        int groans = 0;
        for (int second = 0; second < 100 * 3600; second++)
        {
            if (alone.Tick(1f, 850f, 1000f, 0f, false))
            {
                groans++;
                alone.Restart(false, Chance());
            }
        }
        Check("creaks: as often as always when the friend who moves the ship can't decide", Math.Abs(groans - byMover) < 0.1 * byMover,
            $"{groans} and {byMover}");
    }

    private static void CreakPlaces()
    {
        bool same = ShipCreaks.Spots.Length == 16;
        for (int spot = 0; spot < ShipCreaks.Spots.Length; spot++)
        {
            for (int level = 0; level < ShipCreaks.Sounds.Length; level++)
            {
                same &= ShipCreaks.Unpack(ShipCreaks.Pack(spot, level), out int gotSpot, out int gotLevel) && gotSpot == spot && gotLevel == level;
            }
        }
        Check("creaks: place and strength arrive", same && !ShipCreaks.Unpack(0x30, out _, out _) && !ShipCreaks.Unpack(255, out _, out _));
        bool near = true, direction = true;
        foreach (Vector3 ears in new[] { new Vector3(0, 1, -24), new Vector3(0, 1, 12), new Vector3(1, -4, -8) })
        {
            foreach (Vector3 spot in ShipCreaks.Spots)
            {
                Vector3 heard = ShipCreaks.Nearer(ears, spot, 9f);
                near &= (heard - ears).magnitude <= 9.001f;
                direction &= Vector3.Dot((heard - ears).normalized, (spot - ears).normalized) > 0.9999f;
            }
        }
        Check("creaks: every groan is near enough to hear, from the right side", near && direction);
        Check("creaks: a sound and three to fall back on, each", ShipCreaks.Sounds.All(s => s.Length == 4 && s.Distinct().Count() == 4
            && s.All(p => p.StartsWith("event:/sub/"))));
    }

    // ---------- Feeling the ship ----------

    /// <summary>Lets the ship move at a given velocity, in its own axes, and lists what is felt when.</summary>
    private static List<(float At, ShipMotion.Touch Touch)> Drive(float seconds, float hz, Func<float, Vector3> velocity,
        Func<float, Vector3> jump = null)
    {
        var motion = new ShipMotion();
        var felt = new List<(float, ShipMotion.Touch)>();
        Vector3 place = new(100, -300, 50);
        for (int i = 1; i <= seconds * hz; i++)
        {
            float time = i / hz;
            place += velocity(time) / hz;
            ShipMotion.Touch touch = motion.Tick(time, place + (jump?.Invoke(time) ?? Vector3.zero), Vector3.right, Vector3.up, Vector3.forward);
            if (touch != ShipMotion.Touch.None)
            {
                felt.Add((time, touch));
            }
        }
        return felt;
    }

    private static string Felt(List<(float At, ShipMotion.Touch Touch)> felt) => felt.Count == 0 ? "nothing" : string.Join(", ",
        felt.Select(f => $"{f.Touch} at {f.At:F1}"));

    private static void Motion()
    {
        bool quiet = true, setsOff = true, stops = true, scrapes = true, drifts = true, snaps = true, hangs = true;
        string worst = "";
        void Expect(ref bool ok, List<(float At, ShipMotion.Touch Touch)> felt, params ShipMotion.Touch[] wanted)
        {
            bool right = felt.Select(f => f.Touch).SequenceEqual(wanted);
            ok &= right;
            worst = right ? worst : Felt(felt);
        }
        foreach (float hz in new[] { 60f, 72f, 90f, 120f })
        {
            // Off at 6 s as hard as flank speed can, full speed, then full reverse at 20 s, the hardest it can do itself.
            Expect(ref setsOff, Drive(40, hz, t => new Vector3(0,
                0, -(t < 6 ? 0 : t < 20 ? 10.95f * (1 - Mathf.Exp(-(t - 6) / 2)) : Mathf.Max(-4, 10.95f - 11 * (t - 20))))), ShipMotion.Touch.SetOff);
            // Straight up and down the same way, and a tight turn that swings the ship sideways by 3 m/s in 2 s.
            Expect(ref quiet, Drive(20, hz, t => new Vector3(1.5f * Mathf.Sin(t * 1.5f), Mathf.Clamp(11 * Mathf.Sin(t), -10, 10), -9)));
            Expect(ref stops, Drive(12, hz, t => new Vector3(0, 0, t < 8 ? -7 : 0)), ShipMotion.Touch.Stop);
            Expect(ref stops, Drive(12, hz, t => new Vector3(0, t < 8 ? -6 : 0, 0)), ShipMotion.Touch.Stop);
            Expect(ref scrapes, Drive(12, hz, t => new Vector3(t < 8 ? 0 : 1.6f, 0, -6)), ShipMotion.Touch.Scrape);
            Expect(ref drifts, Drive(60, hz, t => new Vector3(0.1f, 0, 0.1f)));
            // A parked ship that is put back by half a metre, and a picture that hangs for 0.35 s while the ship moves on.
            Expect(ref snaps, Drive(20, hz, _ => Vector3.zero, t => t > 10 ? new Vector3(0.5f, 0, 0) : Vector3.zero));
            Expect(ref snaps, Drive(20, hz, _ => Vector3.zero, t => t > 10 ? new Vector3(200, 0, 0) : Vector3.zero));
        }
        // The pilot's own ship moves 50 times a second, whatever the headset does. Full speed, then full reverse.
        bool even = true;
        foreach (float hz in new[] { 60f, 72f, 90f, 120f })
        {
            var steps = new ShipMotion();
            float Way(float t) => t < 10 ? 10.95f * t : 109.5f + 10.95f * (t - 10) - 5.5f * (t - 10) * (t - 10);
            for (int i = 1; i < 12 * hz; i++)
            {
                float step = Mathf.Floor(i / hz / 0.02f) * 0.02f;
                even &= steps.Tick(step, new Vector3(0, 0, -Way(step)), Vector3.right, Vector3.up, Vector3.forward) == ShipMotion.Touch.None;
            }
        }
        Check("feel: nothing from the steps in which the pilot's game moves the ship", even);
        // Into a tight turn at full speed: 15 degrees a second within half a second, while the ship still slides straight on.
        var turning = new ShipMotion();
        bool turns = true;
        float yaw = 0f;
        for (int i = 1; i <= 90 * 12; i++)
        {
            float t = i / 90f;
            yaw += Mathf.Clamp01((t - 8f) / 0.5f) * 0.262f / 90f;
            var ahead = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw));
            var right = new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw));
            turns &= turning.Tick(t, new Vector3(0, 0, -10.95f * t), right, Vector3.up, ahead) == ShipMotion.Touch.None;
        }
        Check("feel: nothing in a tight turn at full speed", turns);
        var hung = new ShipMotion();
        for (float t = 0; t < 20; t += t is > 10 and < 10.02f ? 0.35f : 0.0125f)
        {
            hangs &= hung.Tick(t, new Vector3(0, 0, -7 * t), Vector3.right, Vector3.up, Vector3.forward) == ShipMotion.Touch.None;
        }
        Check("feel: a touch when the ship sets off, none for anything its engine can do", setsOff, setsOff ? "" : worst);
        Check("feel: nothing while it dives, climbs and turns", quiet, quiet ? "" : worst);
        Check("feel: a hard stop, ahead or on the sea floor", stops, stops ? "" : worst);
        Check("feel: a scrape that pushes the ship aside", scrapes, scrapes ? "" : worst);
        Check("feel: nothing while it drifts", drifts, drifts ? "" : worst);
        Check("feel: nothing when the ship is only put back in place", snaps, snaps ? "" : worst);
        Check("feel: nothing when the picture hangs", hangs);
    }

    private static void Hum()
    {
        var hum = new FadingHum();
        float Stay(float seconds, bool here)
        {
            float last = 0;
            for (float t = 0; t < seconds; t += 0.01f)
            {
                last = hum.Tick(here, 0.01f);
            }
            return last;
        }
        bool ok = Stay(3, true) == 1f;
        ok &= Stay(5, true) is > 0.4f and < 0.6f;
        ok &= Stay(5, true) == 0f && Stay(3600, true) == 0f;
        Check("feel: the hum fades within 12 seconds and stays away all evening", ok);
        Stay(20, false);
        bool soon = Stay(1, true) == 0f;
        Stay(61, false);
        Check("feel: it is back after a minute somewhere else, not before", soon && Stay(1, true) == 1f);
    }

    // ---------- Lights ----------

    private static void Memory()
    {
        const long ship = 0x123456789ABC;
        byte evening = LightMemory.Pack(1, false), red = LightMemory.Pack(3, true);
        Check("lights: mood and high beams fit in one byte", LightMemory.Mood(red) == 3 && LightMemory.Beams(red)
            && LightMemory.Mood(evening) == 1 && !LightMemory.Beams(evening));

        // Three games, changes at random moments, messages that arrive late and in any order. Then a last hello.
        var random = new System.Random(3);
        bool agree = true;
        for (int round = 0; round < 300; round++)
        {
            LightMemory[] games = { new(), new(), new() };
            var post = new List<(int To, byte State, int Since)>();
            int now = random.Next(1, 1000000);
            for (int step = 0; step < 40; step++)
            {
                now += random.Next(0, 2);
                int me = random.Next(3);
                if (random.Next(3) == 0)
                {
                    games[me].Change(ship, LightMemory.Pack(random.Next(4), random.Next(2) == 0), now);
                    for (int to = 0; to < 3; to++)
                    {
                        if (to != me)
                        {
                            post.Add((to, games[me].State(ship), games[me].Since(ship)));
                        }
                    }
                }
                else if (post.Count > 0)
                {
                    var letter = post[random.Next(post.Count)];
                    post.Remove(letter);
                    games[letter.To].Hear(ship, letter.State, letter.Since);
                }
            }
            foreach (var letter in post)
            {
                games[letter.To].Hear(ship, letter.State, letter.Since);
            }
            agree &= games.All(g => g.State(ship) == games[0].State(ship) && g.Since(ship) == games[0].Since(ship));
        }
        Check("lights: everyone ends up with the same, in whatever order messages arrive", agree);

        var memory = new LightMemory();
        memory.Change(ship, evening, 5000);
        memory.Change(ship, red, 3000);
        Check("lights: your change counts after the world was set back to an older save", memory.State(ship) == red && memory.Since(ship) == 5001);
        Check("lights: old news is no news", !memory.Hear(ship, evening, 4000) && !memory.Hear(ship, red, 5001) && !memory.Hear(0, evening,
            9000) && memory.State(ship) == red);
        for (int i = 1; i <= 100; i++)
        {
            memory.Change(i, evening, 6000 + i);
        }
        Check("lights: only the latest ships are remembered", memory.Count == LightMemory.MostShips && memory.State(100) == evening
            && memory.State(ship) == 0);
    }

    private static void MemoryFile()
    {
        var memory = new LightMemory();
        memory.Change(0xABC, LightMemory.Pack(2, true), 77);
        memory.Change(0xFFFFFFFFFFFF, LightMemory.Pack(3, false), 16777215);
        string text = memory.ToText();
        var back = new LightMemory();
        back.FromText(text);
        Check("lights: remembered after a restart", back.Count == 2 && back.ToText() == text && back.State(0xABC) == LightMemory.Pack(2, true));

        bool safe = true;
        for (int cut = 0; cut < text.Length; cut++)
        {
            var part = new LightMemory();
            part.FromText(text.Substring(0, cut));
            safe &= part.Count <= 2 && (part.Count == 0 || part.State(0xABC) == LightMemory.Pack(2, true));
        }
        var broken = new LightMemory();
        broken.FromText("\0\0{]\"000000000abc\": { \"mood\": 9, \"highBeams\": maybe, \"since\": 99999999999 }");
        broken.FromText("\"000000000abc\": { \"mood\": 1, \"highBeams\": true, \"since\": 99999999 }");
        Check("lights: a broken file is ignored", safe && broken.Count == 0);

        string folder = Path.Combine(Path.GetTempPath(), "HundoBuddyTests"), path = Path.Combine(folder, "lights-test.json");
        Directory.CreateDirectory(folder);
        File.Delete(path);
        LightMemory.Write(path, "old");
        LightMemory.Write(path, text);
        var read = new LightMemory();
        read.Load(path);
        bool clean = !File.Exists(path + ".new");
        File.Delete(path);
        read.Load(path);
        Check("lights: written, replaced and read again", read.ToText() == text && clean);
    }

    private static void Moods()
    {
        int mood = 0;
        for (int i = 0; i < MoodLook.All.Length; i++)
        {
            mood = MoodLook.Next(mood);
        }
        Check("lights: holding the switch goes round", MoodLook.All.Length == 4 && mood == 0 && MoodLook.Known(7) == 0 && MoodLook.Next(7) == 1);
        float Brightness(MoodLook look) => look.Light * (0.2126f * look.Tint.r + 0.7152f * look.Tint.g + 0.0722f * look.Tint.b);
        float[] light = MoodLook.All.Select(Brightness).ToArray();
        Check("lights: every mood is darker than the last, and none is black", light[0] > light[1] && light[1] > light[2]
            && light[2] > light[3] && light[3] > 0.1f,
            string.Join(" / ", light.Select(l => l.ToString("F2"))));

        // The ship's own nine colours, tinted back and forth many times, must come back exactly.
        Type type = Assembly.Load("Assembly-CSharp").GetType("mset.SHEncoding");
        object own = Activator.CreateInstance(type);
        var numbers = (float[])type.GetField("c").GetValue(own);
        var colours = (Vector4[])type.GetField("cBuffer").GetValue(own);
        void WorkOut() => type.GetMethod("copyToBuffer").Invoke(own, null);
        for (int i = 0; i < 27; i++)
        {
            numbers[i] = 0.332f / (i + 1);
        }
        WorkOut();
        var before = (Vector4[])colours.Clone();
        for (int i = 0; i < 1000; i++)
        {
            WorkOut();
            MoodPainter.Tint(colours, MoodLook.All[i % 4].Tint);
        }
        bool tinted = colours[0].y < 0.2f * before[0].y && colours[0].x == before[0].x;
        WorkOut();
        bool exact = Enumerable.Range(0, 9).All(i => colours[i].x == before[i].x && colours[i].y == before[i].y && colours[i].z == before[i].z);
        Check("lights: the ship's own colours come back exactly", tinted && exact);
        Check("lights: the high beams point ahead and a little outwards", HeadlightPair.Heading(2.76f) == 173f
            && HeadlightPair.Heading(-2.86f) == 187f);
    }

    private static void Switch()
    {
        Check("lights: a short press is a press, a long one changes the mood",
            ShipLights.Judge(false, true, 0.1f) == ShipLights.Hold.Short && ShipLights.Judge(true, true, 0.3f) == ShipLights.Hold.Waiting
            && ShipLights.Judge(true, true, 0.51f) == ShipLights.Hold.Long);
        Check("lights: the hint says what holding does, and nothing when it does nothing",
            ShipLights.HintFor(0, true, true) == MoodLook.All[1].Hint && ShipLights.HintFor(LightMemory.Pack(3,
                true), true, true) == MoodLook.All[0].Hint
            && ShipLights.HintFor(0, true, false) == null && ShipLights.HintFor(0, false, false) != null
            && ShipLights.HintFor(LightMemory.Pack(0, true), false, false) == null
            && ShipLights.HintFor(LightMemory.Pack(0, true), false, true) != ShipLights.HintFor(0, false, true));
        Check("lights: looking away while you hold is a normal press", ShipLights.Judge(true, false, 0.3f) == ShipLights.Hold.Short
            && ShipLights.Judge(true, false, 2f) == ShipLights.Hold.Short);
    }

    private static void Power()
    {
        var rule = new LowPower();
        var said = new List<int>();
        for (int second = 0; second < 4000; second++)
        {
            // Slowly empty, then hovering around 20 percent, then charged, and empty again soon after.
            float share = second < 1000 ? 1f - second * 0.0008f : second < 2000 ? 0.2f + 0.03f * (second % 2 == 0 ? 1 : -1)
                : second < 2100 ? 0.6f : second < 3000 ? 0.1f : 0f;
            if (rule.Tick(share, second))
            {
                said.Add(second);
            }
        }
        Check("voice: power low is said once below 20 percent, and again only after charging", said.Count == 2
            && said[0] is >= 1000 and < 1003 && said[1] == 2100, string.Join(", ", said));
        var fast = new LowPower();
        int times = Enumerable.Range(0, 3600).Count(second => fast.Tick(second % 20 < 10 ? 0.5f : 0.1f, second));
        Check("voice: at most once in five minutes", times == 12, times.ToString());
        Check("voice: nothing without power cells", !new LowPower().Tick(float.NaN, 0) && !new LowPower().Tick(0f, 0));
    }

    // Names that are looked up at run time in the real game and the real Nitrox.
    private static void GameParts()
    {
        Check("life: the game's list of sounds can be asked", GameSounds.Resolve());
        Check("life: Nitrox's mark on a ship that a friend moves is there",
            typeof(Component).IsAssignableFrom(Assembly.Load("NitroxClient").GetType("NitroxClient.MonoBehaviours.Vehicles.CyclopsMovementReplicator")));
    }
}
