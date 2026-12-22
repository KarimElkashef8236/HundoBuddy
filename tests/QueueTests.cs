using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>Which "drew an item" messages are applied, when, and in what order.</summary>
internal static class QueueTests
{
    private static readonly Guid Knife = Guid.NewGuid(), Light = Guid.NewGuid();

    private sealed class World
    {
        public readonly HashSet<string> Spawned = new();
        public readonly List<string> Applied = new();
        public readonly List<ushort> GaveUp = new();
        public readonly HeldItemQueue Queue = new(10f);

        public void Send(ushort player, Guid item, bool draw, string message, float now)
        {
            if (Queue.Offer(player, item, draw, message, m => Spawned.Contains((string)m), now)) Applied.Add(message);
        }

        public void Tick(float now) => Queue.Tick(now, m => Spawned.Contains((string)m), m => Applied.Add((string)m), GaveUp.Add);
        public bool Is(params string[] expected) => Applied.SequenceEqual(expected);
    }

    public static void Run()
    {
        var w = new World();
        w.Spawned.Add("draw knife");
        w.Send(1, Knife, true, "draw knife", 0);
        w.Send(1, Knife, false, "holster knife", 1);
        Check("held item: normal draw and holster pass straight through", w.Is("draw knife", "holster knife") && w.Queue.Count == 0);

        w = new World();
        w.Send(1, Knife, true, "draw knife", 0);
        w.Tick(0.1f);
        bool waited = w.Is() && w.Queue.Count == 1;
        w.Spawned.Add("draw knife");
        w.Tick(0.2f);
        w.Tick(0.3f);
        Check("held item: a tool that spawns late is shown once, when it appears", waited && w.Is("draw knife") && w.Queue.Count == 0);

        w = new World();
        w.Send(1, Knife, true, "draw knife", 0);
        w.Send(1, Knife, false, "holster knife", 1);
        w.Spawned.Add("draw knife");
        w.Tick(2);
        Check("held item: put away before it appeared shows nothing", w.Is() && w.Queue.Count == 0);

        w = new World();
        w.Send(1, Knife, true, "draw knife", 0);
        w.Spawned.Add("draw light");
        w.Send(1, Light, true, "draw light", 1);
        w.Spawned.Add("draw knife");
        w.Tick(2);
        Check("held item: only the newest of two draws is shown", w.Is("draw light"));

        w = new World();
        w.Send(1, Knife, true, "draw knife", 0);
        w.Send(1, Light, false, "holster light", 1);
        w.Spawned.Add("draw knife");
        w.Tick(2);
        Check("held item: putting away another item doesn't cancel the wait", w.Is("holster light", "draw knife"));

        w = new World();
        w.Send(1, Knife, true, "draw knife", 0);
        w.Tick(9.9f);
        bool stillWaiting = w.Queue.Count == 1 && w.GaveUp.Count == 0;
        w.Tick(10f);
        w.Spawned.Add("draw knife");
        w.Tick(11);
        Check("held item: gives up after 10 seconds", stillWaiting && w.GaveUp.SequenceEqual(new ushort[] { 1 }) && w.Is());

        w = new World();
        w.Send(1, Knife, true, "p1", 0);
        w.Send(2, Light, true, "p2", 0);
        w.Spawned.Add("p2");
        w.Tick(1);
        Check("held item: players don't block each other", w.Is("p2") && w.Queue.Count == 1);
        w.Queue.Clear();
        w.Spawned.Add("p1");
        w.Tick(2);
        Check("held item: nothing carries over to the next session", w.Is("p2"));

        var q = new HeldItemQueue(10f);
        int attempts = 0;
        bool ready = false;
        q.Offer(1, Knife, true, "x", _ => ready, 0);
        ready = true;
        for (int i = 0; i < 3; i++)
        {
            try { q.Tick(i, _ => ready, _ => { attempts++; throw new InvalidOperationException(); }, _ => { }); } catch (InvalidOperationException) { }
        }
        Check("held item: a failure isn't repeated every frame", attempts == 1 && q.Count == 0);
    }
}
