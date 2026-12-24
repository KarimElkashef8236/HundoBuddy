using System;
using System.Collections.Generic;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>The decisions and sums behind the smaller fixes: vehicle seats, crafting, and friends walking inside a Cyclops.</summary>
internal static class SmallFixTests
{
    private const float Walk = 2.6f;            // metres a second
    private const float SenderFrame = 0.0192f;  // 52 frames a second

    public static void Run()
    {
        Seats();
        Crafting();
        WalkSpeed();
        WalkFollows();
    }

    private static void Seats()
    {
        object friend = new(), other = new();
        VehicleSeats.Note(friend, true, 100f);
        Check("seats: a packet just after getting in is late", VehicleSeats.JustSeated(friend, 100f) && VehicleSeats.JustSeated(friend, 100.4f));
        Check("seats: a third player isn't held", !VehicleSeats.JustSeated(other, 100.1f));
        Check("seats: packets count again after a moment", !VehicleSeats.JustSeated(friend, 100f + VehicleSeats.SettleTime + 0.01f));
        VehicleSeats.Note(friend, false, 100.1f);
        Check("seats: getting out isn't delayed", !VehicleSeats.JustSeated(friend, 100.1f));
        VehicleSeats.Note(friend, true, 200f);
        VehicleSeats.Clear();
        Check("seats: forgotten when the session ends", !VehicleSeats.JustSeated(friend, 200f));
    }

    private static void Crafting()
    {
        Check("crafting: a new craft starts the machine", CrafterFix.Working(true, 3.1) == true);
        Check("crafting: a craft that is as good as done starts nothing", CrafterFix.Working(true, 0.11) == null);
        Check("crafting: an emptied machine stops, even before the craft would end here", CrafterFix.Working(false, 0.2) == false);
        Check("crafting: a finished craft stops", CrafterFix.Working(false, -5) == false);
        CrafterFix.ResolveSetter();
        Check("crafting: the game still has the machine's working mark", true);
    }

    // When packets sent every sender frame are handled here: up to 25 ms late, so unevenly and sometimes two at once.
    private static List<(float at, Vector3 position)> Packets(Vector3 velocity, float seconds)
    {
        var random = new System.Random(7);
        var packets = new List<(float, Vector3)>();
        float last = 0f;
        for (float sent = 0f; sent < seconds; sent += SenderFrame)
        {
            last = Math.Max(last, 50f + sent + (float)random.NextDouble() * 0.025f);
            packets.Add((last, velocity * sent));
        }
        return packets;
    }

    private static void WalkSpeed()
    {
        var walk = new CyclopsWalk();
        float lowest = float.MaxValue, highest = 0f, sideways = 0f, end = 0f;
        foreach ((float at, Vector3 position) in Packets(new Vector3(0f, 0f, Walk), 5f))
        {
            Vector3 speed = walk.Measure(position, at);
            end = at;
            if (at < 50.3f) continue;
            lowest = Math.Min(lowest, speed.z);
            highest = Math.Max(highest, speed.z);
            sideways = Math.Max(sideways, Math.Abs(speed.x) + Math.Abs(speed.y));
        }
        // Nitrox divides one packet's step by one physics step: 6 m/s here at 120 Hz.
        Check("cyclops: walking speed is the real one", lowest > Walk * 0.7f && highest < Walk * 1.4f, $"{lowest:F2} to {highest:F2} m/s for {Walk}");
        Check("cyclops: walking straight has no sideways speed", sideways < 0.001f);

        var stopped = new Vector3(0f, 0f, Walk * 5f);
        Vector3 after = Vector3.one;
        for (float t = SenderFrame; t < 0.3f; t += SenderFrame) after = walk.Measure(stopped, end + t);
        Check("cyclops: standing still means no speed", after == Vector3.zero, after.ToString());
        Check("cyclops: a ladder isn't a sprint", walk.Measure(stopped + new Vector3(0f, 3f, 0f), end + 0.32f) == Vector3.zero);
        Check("cyclops: nor is the first packet after a pause", walk.Measure(Vector3.zero, end + 5f) == Vector3.zero);
    }

    private static void WalkFollows()
    {
        const float frame = 1f / 90f;
        List<(float at, Vector3 position)> packets = Packets(new Vector3(Walk, 0f, 0f), 5f);
        Vector3 received = Vector3.zero, shown = Vector3.zero, receivedBefore = Vector3.zero, shownBefore = Vector3.zero;
        float shownAt = -100f, rawStep = 0f, step = 0f, behind = 0f;
        bool ahead = false;
        int next = 0;
        for (float now = 50f; now < 54.5f; now += frame)
        {
            while (next < packets.Count && packets[next].at <= now) received = packets[next++].position;
            shown = CyclopsWalk.Continues(shown, shownAt, received, now)
                ? Vector3.Lerp(shown, received, CyclopsWalk.Share(frame, CyclopsWalk.FollowTime))
                : received;
            shownAt = now;
            ahead |= shown.x > received.x + 0.0001f;
            if (now > 51f)
            {
                rawStep = Math.Max(rawStep, received.x - receivedBefore.x);
                step = Math.Max(step, shown.x - shownBefore.x);
                behind = Math.Max(behind, received.x - shown.x);
            }
            receivedBefore = received;
            shownBefore = shown;
        }
        float even = Walk * frame;
        Check("cyclops: no more jolts", step < even * 1.6f && rawStep > even * 2.5f, $"largest step {step * 100f:F1} cm, was {rawStep * 100f:F1}, even is {even * 100f:F1}");
        Check("cyclops: shown close behind, never ahead", !ahead && behind < 0.4f, $"{behind:F2} m");

        Check("cyclops: a ladder is shown at once", !CyclopsWalk.Continues(Vector3.zero, 10f, new Vector3(0f, 3f, 0f), 10.01f));
        Check("cyclops: so is coming back after a while", !CyclopsWalk.Continues(Vector3.zero, 10f, Vector3.zero, 11f));
        float half = CyclopsWalk.Share(0.05f, 0.1f), whole = CyclopsWalk.Share(0.1f, 0.1f);
        Check("cyclops: the same at any frame rate", Math.Abs(1f - (1f - half) * (1f - half) - whole) < 1e-5f && CyclopsWalk.Share(0f, 0.1f) == 0f);
    }
}
