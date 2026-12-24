using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of ShipFires, ShipSmoke and EngineCooling can be tried without the game.</summary>
internal static class ShipFiresTests
{
    public static void Run()
    {
        Spraying();
        Together();
        Wire();
        Smoke();
        Ducking();
        Cooling();
    }

    private static Type Game(string name) => Assembly.Load("Assembly-CSharp").GetType(name, true);

    private static void Spraying()
    {
        foreach (float hz in new[] { 30f, 72f, 120f })
        {
            var tally = new SprayTally();
            float sprayed = 0, told = 0, now = 0;
            int messages = 0;
            bool small = false;
            for (; now < 2f; now += 1f / hz)
            {
                sprayed += 20f / hz;
                tally.Add(20f / hz, now);
                Tell();
            }
            int during = messages;
            for (int i = 0; i < hz; i++, now += 1f / hz)
            {
                Tell();
            }
            Check($"fires: everything you spray is told, at {hz:F0} frames a second", sprayed - told < SprayTally.Least && told <= sprayed + 0.01f && !small, $"{told:F2} of {sprayed:F2}");
            Check($"fires: spraying takes few messages, at {hz:F0} frames a second", during <= 12, $"{during} in two seconds");

            void Tell()
            {
                float amount = tally.Take(now);
                if (amount > 0f)
                {
                    told += amount;
                    messages++;
                    small |= amount < SprayTally.Least;
                }
            }
        }

        var dying = new SprayTally();
        dying.Add(2f, 0f);
        dying.Add(SprayTally.Out, 0.01f);
        dying.Add(SprayTally.Out, 0.02f);
        Check("fires: that a fire is out is told at once, and once", dying.Take(0.02f) == SprayTally.Out && dying.Take(0.03f) == 0f && dying.Take(9f) == 0f);
        var known = new SprayTally();
        known.Add(9f, 0f);
        known.KnownOut();
        known.Add(SprayTally.Out, 0.1f);
        Check("fires: nothing is told about a fire a friend said is out", known.Take(0.2f) == 0f && known.Take(9f) == 0f);
        Check("fires: nothing sprayed, nothing told", new SprayTally().Take(100f) == 0f);
        Check("fires: the last drop of an unmodified Nitrox counts for all of it",
            SprayTally.Meant(0.17f) == SprayTally.StockShare && SprayTally.Meant(0.66f) == SprayTally.StockShare);
        Check("fires: amounts from HundoBuddy, and a fire that is out, are left as they are",
            SprayTally.Meant(SprayTally.Least) == SprayTally.Least && SprayTally.Meant(4.1f) == 4.1f && SprayTally.Meant(SprayTally.Out) == SprayTally.Out && SprayTally.Meant(0f) == 0f);
    }

    /// <summary>Two games, each with its own copy of one fire, and messages that take a tenth of a second.</summary>
    private static void Together()
    {
        float alone = Burn(false, out _), both = Burn(true, out bool same);
        Check("fires: two players put a fire out in about half the time", both < alone * 0.6f, $"{alone:F2} s alone, {both:F2} s together");
        Check("fires: a fire that is out is out in both games", same);

        static float Burn(bool two, out bool bothOut)
        {
            const float frame = 1f / 72f, delay = 0.1f;
            float[] health = { 50f, 47f };
            bool[] isOut = new bool[2];
            SprayTally[] tallies = { new(), new() };
            var mail = new List<(float at, int to, float amount)>();
            float now = 0f, first = 0f;
            for (; now < 10f; now += frame)
            {
                for (int me = 0; me < 2; me++)
                {
                    if ((me == 0 || two) && !isOut[me])
                    {
                        Douse(me, 20f * frame, false);
                    }
                    foreach ((float at, int to, float amount) letter in mail.Where(m => m.to == me && m.at <= now).ToList())
                    {
                        mail.Remove(letter);
                        Douse(me, letter.amount, true);
                    }
                    float say = tallies[me].Take(now);
                    if (say > 0f)
                    {
                        mail.Add((now + delay, 1 - me, say));
                    }
                }
                if (first == 0f && isOut[0] && isOut[1])
                {
                    first = now;
                }
            }
            bothOut = isOut[0] && isOut[1];
            return first;

            void Douse(int me, float amount, bool letter)
            {
                health[me] = Math.Max(0f, health[me] - amount);
                isOut[me] |= health[me] <= 0f;
                if (!letter || (isOut[me] && amount < SprayTally.Out))
                {
                    tallies[me].Add(isOut[me] ? SprayTally.Out : amount, now);
                }
                else if (isOut[me])
                {
                    tallies[me].KnownOut();
                }
            }
        }
    }

    /// <summary>The packets themselves, with the installed Nitrox.</summary>
    private static void Wire()
    {
        WireTests.LoadNitrox();
        string missing = "";
        try { if (!NitroxBridge.ResolveFires()) missing = "not resolved"; } catch (Exception e) { missing = e.Message; }
        Check("Nitrox: everything for shared fires was found", missing == "", missing);
        if (missing != "")
        {
            return;
        }
        Assembly model = Assembly.Load("Nitrox.Model.Subnautica");
        Type idType = Assembly.Load("Nitrox.Model").GetType("Nitrox.Model.DataStructures.NitroxId", true);
        Type doused = model.GetType("Nitrox.Model.Subnautica.Packets.FireDoused", true);
        Type data = model.GetType("Nitrox.Model.Subnautica.DataStructures.GameLogic.CyclopsFireData", true);
        object packet = Activator.CreateInstance(doused, Activator.CreateInstance(idType, Guid.NewGuid()), 0.2f);
        NitroxBridge.ChangeDoused(packet, 5f);
        Check("Nitrox: the amount in a friend's message can be put right", (float)doused.GetProperty("DouseAmount").GetValue(packet) == 5f);
        Check("Nitrox: a fire's room is the game's own list of rooms", data.GetProperty("Room").PropertyType == Game("CyclopsRooms") && data.GetProperty("NodeIndex").PropertyType == typeof(int));

        Type suppressor = Assembly.Load("NitroxClient").GetType("NitroxClient.Communication.PacketSuppressor`1", true).MakeGenericType(doused);
        bool before = NitroxBridge.FireDousedByPacket();
        var suppressed = (IDisposable)suppressor.GetMethod("Suppress").Invoke(null, null);
        bool during = NitroxBridge.FireDousedByPacket();
        suppressed.Dispose();
        Check("Nitrox: what a message sprays is told apart from what you spray", !before && during && !NitroxBridge.FireDousedByPacket());
    }

    private static void Smoke()
    {
        Type living = Game("LiveMixin");
        MethodInfo hurt = AccessTools.Method(living, "TakeDamage");
        MethodInfo note = AccessTools.Method(typeof(ShipSmoke), nameof(ShipSmoke.NoteDamage));
        List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(AccessTools.Method(Game("SubFire"), "SmokeSimulation"));
        int length = original.Count, calls = original.Count(i => Equals(i.operand, hurt));
        List<CodeInstruction> changed = ShipSmoke.Smoke_Transpiler(original).ToList();
        Check("smoke: the game's damage is caught, and nothing else changes",
            calls == 1 && changed.Count == length && changed.Count(i => Equals(i.operand, note) && i.opcode == OpCodes.Call) == 1 && !changed.Any(i => Equals(i.operand, hurt)));
        Type[] wanted = new[] { living }.Concat(hurt.GetParameters().Select(p => p.ParameterType)).ToArray();
        Check("smoke: what catches it takes the same arguments", note.IsStatic && note.ReturnType == hurt.ReturnType && note.GetParameters().Select(p => p.ParameterType).SequenceEqual(wanted));
        var other = new List<CodeInstruction> { new(OpCodes.Ldc_I4_0), new(OpCodes.Ret) };
        Check("smoke: a game that works differently is left alone", ShipSmoke.Smoke_Transpiler(other).SequenceEqual(other));
    }

    private static void Ducking()
    {
        bool never = true, ordered = true;
        float last = 0;
        for (float head = -1f; head < 3f; head += 0.01f)
        {
            float share = ShipSmoke.SmokeShare(head);
            never &= share <= 1f && share >= ShipSmoke.LeastSmoke - 1e-5f;
            ordered &= share >= last - 1e-5f;
            last = share;
        }
        Check("duck: smoke is never thicker than the game makes it, and never gone", never);
        Check("duck: lower is never worse", ordered);
        Check("duck: sitting or standing upright changes nothing", ShipSmoke.SmokeShare(1.5f) == 1f && ShipSmoke.SmokeShare(ShipSmoke.SmokeAbove) == 1f);
        Check("duck: leaning down as far as a chair allows is enough", ShipSmoke.SmokeShare(ShipSmoke.ClearBelow) <= ShipSmoke.LeastSmoke + 1e-5f && 1.5f - ShipSmoke.ClearBelow <= 0.46f);

        double worst = 0, jump = 0;
        foreach (float hz in new[] { 45f, 72f, 90f, 120f })
        {
            float share = 1f;
            for (int i = 0; i < (int)(hz / 2); i++)
            {
                float next = ShipSmoke.Follow(share, 0.2f, 1f / hz);
                jump = Math.Max(jump, share - next);
                share = next;
            }
            worst = Math.Max(worst, Math.Abs(share - (0.2 + 0.8 * Math.Exp(-(int)(hz / 2) / hz / 0.3))));
        }
        Check("duck: the smoke glides, equally fast in every headset", worst < 1e-3 && jump < 0.06, $"{jump:F3} at most in a frame");
        Check("duck: a paused game changes nothing", ShipSmoke.Follow(0.6f, 0.2f, 0f) == 0.6f);
    }

    private static void Cooling()
    {
        Check("engine: how hot it is was found", EngineCooling.Resolve());
        // In the ship's axes. The engine room's deck is at -0.83, a tool is held about a metre above it.
        Vector3 aft = new(0f, 0f, 1f), down = new(0f, -1f, 0f), port = new(-1f, 0f, 0f);
        Check("engine: spraying it from the door, and from its side", EngineCooling.HitsEngine(new Vector3(0f, 0.3f, 2.2f), aft) && EngineCooling.HitsEngine(new Vector3(2f, 0.3f, 9f), port));
        Check("engine: spraying away from it, or past it, does nothing",
            !EngineCooling.HitsEngine(new Vector3(0f, 0.3f, 2.2f), -aft) && !EngineCooling.HitsEngine(new Vector3(2f, 0.3f, 9f), -port) && !EngineCooling.HitsEngine(new Vector3(2f, 0.3f, 9f), aft)
            && !EngineCooling.HitsEngine(new Vector3(2f, 0.3f, 9f), down));
        Check("engine: the deck below and the helm are too far", !EngineCooling.HitsEngine(new Vector3(0f, -2.5f, 9f), -down) && !EngineCooling.HitsEngine(new Vector3(0f, 0.5f, -20f), aft));
    }
}
