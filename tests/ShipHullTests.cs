using System;
using System.Linq;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of ShipHull can be tried without the game.</summary>
internal static class ShipHullTests
{
    // The ten places where the hull can break, in the ship's axes, as read from the game.
    private static readonly Vector3[] Holes =
    {
        new(1.73f, -3.56f, -20.06f), new(2.68f, 3.30f, -19.16f), new(3.20f, 2.59f, -8.21f), new(1.61f, -3.84f, -2.96f),
        new(2.45f, 1.49f, 13.51f), new(1.06f, 6.19f, -1.99f), new(-2.84f, 3.36f, -4.71f), new(-1.70f, -2.65f, 5.90f),
        new(-1.74f, -3.84f, -11.49f), new(-1.54f, -5.14f, -20.96f),
    };

    public static void Run()
    {
        var holes = new HoleNews();
        bool old = holes.IsNews(3, 100f) || holes.IsNews(3, 101f), torn = holes.IsNews(4, 110f) && holes.IsNews(4, 165f);
        Check("trouble: a hole counts while it is news, not for hours", !old && torn && !holes.IsNews(4, 175f), $"{old} {torn}");
        Check("trouble: one that is patched isn't news, the next one is", !holes.IsNews(2, 180f) && holes.IsNews(3, 185f) && !holes.IsNews(0, 186f));
        holes.Forget();
        Check("trouble: nor are the holes of the next ship", !holes.IsNews(5, 190f));

        Members();
        Health();
        Voice();
        Leaks();
        Notes();
    }

    private static void Members()
    {
        string missing = "";
        try { ShipHull.ResolveGame(); } catch (Exception e) { missing = e.Message; }
        Check("hull: the game's own rules for holes were found", missing == "", missing);
        WireTests.LoadNitrox();
        missing = "";
        try { if (!NitroxBridge.ResolveHull()) missing = "not resolved"; } catch (Exception e) { missing = e.Message; }
        Check("hull: everything Nitrox shares about the ship was found", missing == "", missing);
    }

    private static void Health()
    {
        const float Full = 1500f, Step = 0.25f;
        var news = new HealthNews();
        news.Start(1500f, 0f);
        Check("hull: nothing is sent while the health stays the same", !news.Due(1500f, Full, 5f));

        // A bite every 0.25 s for ten seconds, then nothing.
        float health = 1500f, last = -10f, shared = 1500f, closest = float.MaxValue;
        int sent = 0;
        for (float now = 10f; now < 25f; now += Step)
        {
            if (now < 20f) health -= 20f;
            if (!news.Due(health, Full, now)) continue;
            closest = Math.Min(closest, now - last);
            last = now;
            shared = health;
            sent++;
            news.Done(now);
        }
        Check("hull: never more than one message a second", closest >= 1f && sent >= 9 && sent <= 12, $"{sent} messages in 10 s");
        Check("hull: the last change always arrives", shared == health, $"{shared} of {health}");

        // The last tenth fills up by 3 every second.
        sent = 0;
        for (float now = 30f; now < 90f; now += Step)
        {
            health = Math.Min(Full, 1350f + 3f * (float)Math.Floor(now - 30f));
            if (!news.Due(health, Full, now)) continue;
            shared = health;
            sent++;
            news.Done(now);
        }
        Check("hull: refilling slowly takes few messages, and ends right", sent <= 13 && shared == Full, $"{sent} messages, {shared}");

        news.Start(1000f, 100f);
        bool small = news.Due(998f, Full, 100.25f);
        Check("hull: a small change is sent once it stays", !small && !news.Due(998f, Full, 101.5f) && news.Due(998f, Full, 101.75f));
        news.Done(101.75f); // It came from someone else.
        Check("hull: what others sent is not sent back", !news.Due(998f, Full, 200f));
    }

    private static void Voice()
    {
        Check("hull: the ship speaks when the health crosses a half and a quarter",
            HullRules.Warning(0.51f, 0.49f) == HullWarning.Low && HullRules.Warning(0.26f, 0.24f) == HullWarning.Critical
            && HullRules.Warning(0.9f, 0.1f) == HullWarning.Critical);
        Check("hull: it doesn't repeat itself, or speak after a repair",
            HullRules.Warning(0.49f, 0.4f) == HullWarning.None && HullRules.Warning(0.2f, 0.1f) == HullWarning.None
            && HullRules.Warning(0.2f, 0.6f) == HullWarning.None && HullRules.Warning(0.5f, 0.5f) == HullWarning.None);
        Check("hull: a lost ship is left to 'abandon ship'",
            HullRules.Warning(0.6f, 0f) == HullWarning.None && HullRules.Warning(0.6f, float.NaN) == HullWarning.None);
        Check("hull: the seconds left fit what is really left",
            HullRules.SecondsLeft(118f, 100f) == 18 && HullRules.SecondsLeft(118f, 110.4f) == 8 && HullRules.SecondsLeft(118f, 119f) == 1
            && HullRules.SecondsLeft(500f, 100f) == ShipHull.SecondsToLeave);
    }

    private static void Leaks()
    {
        var leaks = new LeakNews();
        leaks.Start(0b1);
        Check("leaks: old holes are no news", leaks.Update(0b1, 10f) == 0 && leaks.Update(0b1, 20f) == 0);
        bool early = leaks.Update(0b11, 20.25f) != 0;
        early |= leaks.Update(0b111, 20.5f) != 0;
        Check("leaks: several at once become one note", !early && leaks.Update(0b111, 20.75f) == 0b110);
        early = leaks.Update(0b1111, 22f) != 0;
        for (float now = 22.25f; now < 26.75f; now += 0.25f) early |= leaks.Update(0b1111, now) != 0;
        Check("leaks: at most one note every few seconds, and none is lost", !early && leaks.Update(0b1111, 26.75f) == 0b1000);
        leaks.Update(0b11111, 28f);
        early = false;
        for (float now = 28.25f; now < 60f; now += 0.25f) early |= leaks.Update(0b1111, now) != 0;
        Check("leaks: one that was welded before the note is left out", !early);
        leaks.Update(0b1110, 60f);
        leaks.Update(0b1111, 61f);
        Check("leaks: the same place can break again", leaks.Update(0b1111, 61.5f) == 0b1);
    }

    private static void Notes()
    {
        string[] rooms = Holes.Select(HullRules.RoomAt).ToArray();
        Check("leaks: each hole is at the right room", rooms.SequenceEqual(new[]
        {
            "the locker room", "the helm", "the vehicle bay", "the lower engine room", "the engine room",
            "the vehicle bay", "the vehicle bay", "the lower engine room", "the locker room", "the locker room",
        }), string.Join(", ", rooms));
        Check("leaks: and on the right side", Holes.Select(HullRules.SideOf).SequenceEqual(new[]
        {
            "left side", "left side", "left side", "left side", "left side", "on top", "right side", "right side", "right side", "right side",
        }));
        Says(1 << 4, true, "Leak at the engine room, left side. Weld it from outside.");
        Says(1 << 4, false, "Leak at the engine room, left side.");
        Says(1 << 0 | 1 << 8, false, "2 leaks at the locker room.");
        Says(1 << 1 | 1 << 4, true, "Leaks at the helm and the engine room. Weld them from outside.");
        Says(1 << 0 | 1 << 1 | 1 << 4 | 1 << 8, false, "Leaks at the locker room, the helm and the engine room.");
        Says(1023, true, "10 leaks all over the ship. Weld them from outside.");
        Check("leaks: no holes, no note", HullRules.LeakNote(0, Holes, true) == null);
        Check("hull: the last notes say how long there is",
            HullRules.AbandonNote(18, true).Contains("18 seconds") && HullRules.AbandonNote(9, false).Contains("9 seconds")
            && HullRules.LastCall(7).StartsWith("7 seconds") && !HullRules.LastCall(1).Contains("1"));
    }

    private static void Says(int holes, bool explain, string expected)
    {
        string note = HullRules.LeakNote(holes, Holes, explain);
        Check($"leaks: \"{expected}\"", note == expected, note);
    }
}
