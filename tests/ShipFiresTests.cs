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
        Credit();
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

    /// <summary>
    /// Who puts a fire out, for the ship's log. Two games, each with its own copy of the fire, a message that takes its
    /// time, and one or two who spray. However the last drops fall, the fire has to be counted once.
    /// </summary>
    private static void Credit()
    {
        var random = new System.Random(6);
        float Between(float least, float most) => least + (float)random.NextDouble() * (most - least);
        int shared = 0, right = 0, wrongNames = 0, alone = 0, rightAlone = 0;
        for (int i = 0; i < 3000; i++)
        {
            float size = Between(14f, 60f), delay = Between(0.02f, 0.15f);
            float[] health = { size, Math.Max(10f, size + Between(-5f, 5f)) };
            bool two = i % 3 != 0;
            int first = random.Next(2);
            float[] from = { 0f, 0f }, until = { 99f, 99f };
            from[1 - first] = two ? Between(0f, size / 40f) : 99f;
            if (i % 7 == 0) until[first] = from[1 - first] + Between(0.5f, 1f); // His extinguisher is empty.
            string counted = Burn(health, from, until, delay, out float over);
            if (!two)
            {
                alone++;
                rightAlone += counted == $"{first} " ? 1 : 0;
            }
            else if (over > from[1 - first] + 0.5f && over < until[first] + 2.5f)
            {
                shared++;
                right += counted.Length == 2 || counted.Length == 3 ? 1 : 0;
                wrongNames += counted.Length == 2 ? 1 : 0;
            }
        }
        Check("fires: one that you put out alone is yours, whichever copy goes out first", rightAlone == alone, $"{rightAlone} of {alone}");
        Check("fires: one that two put out together is counted once", right == shared && shared > 1000, $"{right} of {shared}");
        Check("fires: and both of them are named", wrongNames == 0, $"{wrongNames}");
        const int Ships = 500;
        int nobodys = 0, helped = 0;
        for (int i = 0; i < Ships; i++)
        {
            float size = Between(14f, 60f), delay = Between(0.02f, 0.15f), ship = Between(0.3f, 2f);
            int one = random.Next(2);
            float[] never = { 99f, 99f }, from = { 99f, 99f };
            from[one] = 0f;
            nobodys += Burn(new[] { size, size }, never, never, delay, out _, ship) == "" ? 1 : 0;
            helped += Burn(new[] { size, size }, from, never, delay, out _, ship) == $"{one} " ? 1 : 0;
        }
        Check("fires: one that the ship puts out by itself is nobody's", nobodys == Ships, $"{nobodys} of {Ships}");
        Check("fires: one that you spray while the ship helps is yours, not your friend's", helped == Ships, $"{helped} of {Ships}");
        Check("fires: what you spray in the slowest frame isn't taken for the ship's", 20f / 3f + SprayTally.Enough < SprayTeam.ShipsShare);
        var team = new SprayTeam();
        bool nobody = !team.HasYou(0f) && !team.HasFriend(0f);
        team.YouSpray(0.2f, 10f);
        team.FriendSprays(4f, 20f);
        Check("fires: whoever sprayed one long ago didn't put it out", nobody && team.HasYou(12f) && !team.HasYou(20f) && team.HasFriend(20f));

        // Returns who counts it, each with a + when it was together, and when the first copy was out. As in OnDouse_Prefix.
        // The ship's fire suppression runs in both games, from a moment on and then every two seconds.
        static string Burn(float[] health, float[] from, float[] until, float delay, out float over, float ship = 99f)
        {
            const float frame = 1f / 72f;
            bool[] isOut = new bool[2];
            SprayTally[] tallies = { new(), new() };
            SprayTeam[] teams = { new(), new() };
            var mail = new List<(float at, int to, float amount)>();
            string counted = "";
            float now = 0f, first = 0f;
            for (; now < 20f; now += frame)
            {
                bool shipHelps = now >= ship;
                ship += shipHelps ? 2f : 0f;
                for (int me = 0; me < 2; me++)
                {
                    foreach ((float at, int to, float amount) letter in mail.Where(m => m.to == me && m.at <= now).ToList())
                    {
                        mail.Remove(letter);
                        Douse(me, letter.amount, true);
                    }
                    if (now >= from[me] && now < until[me] && !isOut[me])
                    {
                        Douse(me, 20f * frame, false);
                    }
                    if (shipHelps && !isOut[me])
                    {
                        Douse(me, 20f, false);
                    }
                    float say = tallies[me].Take(now);
                    if (say > 0f)
                    {
                        mail.Add((now + delay, 1 - me, say));
                    }
                }
            }
            over = first;
            return counted;

            void Douse(int me, float amount, bool letter)
            {
                if (letter && amount < SprayTally.Out)
                {
                    teams[me].FriendSprays(amount, now);
                }
                health[me] = Math.Max(0f, health[me] - amount);
                bool isNews = !isOut[me] && health[me] <= 0f, friendSprays = letter && amount < SprayTally.Out;
                isOut[me] |= isNews;
                first = first == 0f && isNews ? now : first;
                if (!letter)
                {
                    teams[me].YouSpray(isOut[me] ? SprayTally.Out : amount, now);
                }
                // Both keep a log, and the first one has the lower number.
                if (isNews && teams[me].HasYou(now) && !(teams[me].HasFriend(now) && me == 1))
                {
                    counted += me + (teams[me].HasFriend(now) ? "+ " : " ");
                }
                if (!letter || (isOut[me] && friendSprays))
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
