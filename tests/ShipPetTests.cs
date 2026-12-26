using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of the eggs aboard and the cuddlefish can be tried without the game.</summary>
internal static class ShipPetTests
{
    private const float Day = 1200f;

    public static void Run()
    {
        Growing();
        Telling();
        Texts();
        Tank();
        Course();
        Routes();
        Hands();
    }

    private static void Growing()
    {
        EggRules.Clock egg = EggRules.Begin(5000, 0f, Day);
        Check("eggs: a new one takes a whole day",
            Near(EggRules.Grow(egg, 5600, 0f, Day).Progress, 0.5f) && EggRules.Grow(egg, 6199, 0f, Day).Progress < 1f
            && EggRules.Grow(egg, 6200, 0f, Day).Progress >= 1f);

        egg = EggRules.Begin(90000, 0.4f, Day);
        Check("eggs: one that was in a bag goes on where it was", Near(EggRules.Grow(egg, 90000 + 0.1 * Day, 0.4f, Day).Progress, 0.5f));
        Check("eggs: a night slept through counts, as in the containment", EggRules.Grow(egg, 90000 + 2 * Day, 0.4f, Day).Progress == 1f);

        EggRules.Clock grown = EggRules.Grow(egg, 90000 + 0.1 * Day, 0.4f, Day);
        EggRules.Clock back = EggRules.Grow(grown, 80000, grown.Progress, Day);
        Check("eggs: when the clock is set back, it doesn't shrink", Near(back.Progress, 0.5f), back.Progress.ToString());
        Check("eggs: and goes on growing from there", Near(EggRules.Grow(back, 80000 + 0.25 * Day, back.Progress, Day).Progress, 0.75f));

        Check("eggs: a game that is further is believed", Near(EggRules.Grow(egg, 90000, 0.8f, Day).Progress, 0.8f));
        Check("eggs: old news don't throw it back", Near(EggRules.Grow(grown, 90000 + 0.1 * Day, 0.45f, Day).Progress, 0.5f));

        // Two games, one of which joined late and only knows what the keeper last told the server.
        EggRules.Clock keeper = EggRules.Begin(0, 0f, Day), late = default;
        float told = 0f, since = 99f;
        double hatches = -1;
        float most = 0f;
        for (int t = 0; t <= 1300; t++, since++)
        {
            keeper = EggRules.Grow(keeper, t, keeper.Progress, Day);
            if (EggRules.ShouldTell(keeper.Progress, told, since))
            {
                told = keeper.Progress;
                since = 0f;
            }
            if (t == 500)
            {
                late = EggRules.Begin(t, told, Day);
            }
            else if (t > 500)
            {
                late = EggRules.Grow(late, t, told, Day);
                most = Mathf.Max(most, Mathf.Abs(late.Progress - keeper.Progress));
            }
            if (keeper.Progress >= 1f && hatches < 0)
            {
                hatches = t;
            }
        }
        Check("eggs: a game that joins late knows it to half a minute", most < 0.027f, most.ToString());
        Check("eggs: after a day of game time it hatches", hatches is >= 1199 and <= 1201, hatches.ToString());
        Check("eggs: what is left", Near((float)EggRules.Left(0.75f, Day), 300f) && EggRules.Left(1f, Day) == 0);
    }

    private static void Telling()
    {
        Check("eggs: the server hears nothing new when nothing grew", !EggRules.ShouldTell(0.5f, 0.5f, 100f));
        Check("eggs: not twice in a few seconds", !EggRules.ShouldTell(0.9f, 0.5f, 3f));
        Check("eggs: a big step at once, a small one after a while",
            EggRules.ShouldTell(0.53f, 0.5f, 6f) && !EggRules.ShouldTell(0.505f, 0.5f, 6f) && EggRules.ShouldTell(0.505f, 0.5f, 31f));

        EggRules.Unpack(EggRules.Pack(TechType.CutefishEgg, TechType.Cutefish, true), out TechType shell, out TechType young, out bool isNew);
        Check("eggs: what hatched arrives", shell == TechType.CutefishEgg && young == TechType.Cutefish && isNew);
        long extra = EggRules.Pack(TechType.Databox, TechType.ReefbackBaby, false);
        EggRules.Unpack(extra, out shell, out young, out isNew);
        Check("eggs: also the largest numbers, and it fits into a message",
            shell == TechType.Databox && young == TechType.ReefbackBaby && !isNew && extra >= 0 && extra <= WorldNews.MostExtra);

        Guid egg = new("5a4d3cbb-6a51-4bb3-94c3-0f6f6f1d2c11");
        Check("eggs: every game works out the same id for the young one",
            MachineRules.ItemId(egg, (int)TechType.Cutefish, 0) == MachineRules.ItemId(egg, (int)TechType.Cutefish, 0)
            && MachineRules.ItemId(egg, (int)TechType.Cutefish, 0) != egg);
        Check("eggs: cuddlefish and spadefish aren't dangerous, stalkers and crabsquids are",
            !EggRules.IsDangerous(TechType.Cutefish) && !EggRules.IsDangerous(TechType.Spadefish) && !EggRules.IsDangerous(TechType.Reefback)
            && EggRules.IsDangerous(TechType.Stalker) && EggRules.IsDangerous(TechType.CrabSquid));
        Check("eggs: both took it, one keeps it", EggRescue.IsMine(1, 2, true) != EggRescue.IsMine(2, 1, true)
            && EggRescue.IsMine(2, 1, false));
    }

    private static void Texts()
    {
        static KeyValuePair<string, KeyValuePair<EggRules.State, double>> Egg(string name, EggRules.State state, double left) =>
            new(name, new KeyValuePair<EggRules.State, double>(state, left));

        var eggs = new List<KeyValuePair<string, KeyValuePair<EggRules.State, double>>> { Egg("Cuddlefish Egg", EggRules.State.Grows, 700) };
        Check("eggs: the text says how long", EggRules.Describe(eggs) == "Cuddlefish Egg: hatches in 12 min", EggRules.Describe(eggs));
        eggs.Add(Egg("Stalker Egg", EggRules.State.NoRoom, 0));
        eggs.Add(Egg("Mesmer Egg", EggRules.State.NotWanted, 0));
        eggs.Add(Egg("Jumper Egg", EggRules.State.Grows, 30));
        eggs.Add(Egg("Jumper Egg", EggRules.State.Grows, 30));
        string text = EggRules.Describe(eggs);
        Check("eggs: with many of them it stays short", text.Split('\n').Length == 4 && text.EndsWith("and 2 more"), text.Replace("\n", " / "));
        Check("eggs: it says when there is no room", text.Contains("Stalker Egg: ready, but needs more room"));
        eggs = new List<KeyValuePair<string, KeyValuePair<EggRules.State, double>>> { Egg("Cuddlefish Egg", EggRules.State.Ready, 0) };
        Check("eggs: one that only waits for its moment doesn't say one minute forever",
            EggRules.Describe(eggs) == "Cuddlefish Egg: about to hatch", EggRules.Describe(eggs));
    }

    private static void Tank()
    {
        bool still = Enumerable.Range(0, 600).All(t => EggRules.Rock(0.85f, t * 0.1, 3) == 0f);
        float most = Enumerable.Range(0, 6000).Max(t => Mathf.Abs(EggRules.Rock(0.99f, t * 0.01, 3)));
        int calm = Enumerable.Range(0, 6000).Count(t => EggRules.Rock(0.95f, t * 0.01, 3) == 0f);
        Check("eggs: one rocks only when it is nearly time", still && most > 4f && most <= 9f, most.ToString());
        Check("eggs: and in bursts", calm > 1000 && calm < 5000, calm.ToString());

        int taken = 0;
        var spots = new HashSet<int>();
        for (int i = 0; i < 8; i++)
        {
            int spot = TankView.FreeSpot(taken, 60000 + i % 3, 8);
            taken |= 1 << spot;
            spots.Add(spot);
        }
        Check("eggs: each has a spot of its own", spots.Count == 8 && !spots.Contains(-1));
        Check("eggs: with all of them taken there is none", TankView.FreeSpot(taken, 5, 8) == -1);

        // The glass is 1.65 m to either side, 0.34 m deep and 2 m high, and the sand 0.5 m.
        float farthest = 0f, fastest = 0f, lowest = 9f, highest = 0f, deepest = 0f;
        foreach (int seed in new[] { 0, 1, 7, 1234, 65535 })
        {
            for (int t = 0; t < 1200; t++)
            {
                Vector3 at = TankView.PathAt(4000000 + t * 0.05, seed), next = TankView.PathAt(4000000 + t * 0.05 + 0.05, seed);
                farthest = Mathf.Max(farthest, Mathf.Abs(at.x));
                deepest = Mathf.Max(deepest, Mathf.Abs(at.z));
                lowest = Mathf.Min(lowest, at.y);
                highest = Mathf.Max(highest, at.y);
                fastest = Mathf.Max(fastest, (next - at).magnitude / 0.05f);
            }
        }
        Check("eggs: the young swim inside the glass and above the sand", farthest < 1.2f && deepest < 0.15f && lowest > 0.65f && highest < 1.6f,
            $"{farthest} {deepest} {lowest} {highest}");
        Check("eggs: smoothly, also late in the game", fastest < 0.4f, fastest.ToString());
    }

    private static void Course()
    {
        float fastest = 0f, highest = 0f;
        bool outside = true, inFront = true, joined = true;
        Vector3 before = PetCourse.Goal(0, 0, 0.25f);
        double seenIn = 0;
        for (int i = 1; i <= 13800; i++)
        {
            Vector3 at = PetCourse.Goal(0, i * 0.01, 0.25f);
            outside &= !PetCourse.InHull(at);
            inFront &= at.z < -8f;
            highest = Mathf.Max(highest, Mathf.Abs(at.y));
            fastest = Mathf.Max(fastest, (at - before).magnitude / 0.01f);
            joined &= (at - before).magnitude < 0.1f;
            seenIn += at.z < PetCourse.Front && Mathf.Abs(at.x) < 7f ? 0.01 : 0;
            before = at;
        }
        Check("pet: it never swims through the ship", outside);
        Check("pet: it stays at the front half, far from the propeller", inFront && highest < 4f);
        Check("pet: its line has no gaps, and it needn't hurry", joined && fastest < 2.6f, fastest.ToString());
        Check("pet: a good part of the time it is where you see it", seenIn > 65, seenIn.ToString());
        Check("pet: the same clock gives the same place, also after days", (PetCourse.Goal(0, 138 * 5000 + 12, 0) - PetCourse.Goal(0, 12, 0)).magnitude < 0.01f);
        bool beaten = true;
        for (int place = 1; place < PetCourse.Places; place++)
        {
            beaten &= Enumerable.Range(0, 200).All(t => !PetCourse.InHull(PetCourse.Goal(place, t * 0.1, 0.9f)));
        }
        Check("pet: neither do the places it goes to when there is rock", beaten);
        Check("pet: called from inside, it waits in front of the window",
            Enumerable.Range(0, 100).All(t => !PetCourse.InHull(PetCourse.AtWindow(t * 0.1, 0.9f)) && (PetCourse.AtWindow(t * 0.1, 0.9f) - PetCourse.Window).magnitude < 6f));

        var since = new[] { 0f, 0f, 0f, 0f };
        Check("pet: rock in front of the bow, so it goes above the deck", PetCourse.Choose(0, 0b1110, since, 100f, 2.5f) == 1);
        since[0] = 99f;
        Check("pet: it doesn't go back at once", PetCourse.Choose(1, 0b1111, since, 100f, 2.5f) == 1);
        Check("pet: but after a while", PetCourse.Choose(1, 0b1111, since, 102f, 2.5f) == 0);
        Check("pet: with no room above, it takes a side", PetCourse.Choose(1, 0b1100, since, 100f, 2.5f) == 2);
        Check("pet: with no room anywhere it stays where it is", PetCourse.Choose(2, 0, since, 100f, 2.5f) == 2);
    }

    private static void Routes()
    {
        // From all around the ship to its line, also from right under the hull.
        int stuck = 0, inside = 0, late = 0;
        for (int start = 0; start < 400; start++)
        {
            float turn = start * 0.7f, far = 5f + start % 9 * 3f;
            Vector3 at = new(Mathf.Sin(turn) * far, Mathf.Cos(turn) * far, -45f + start % 20 * 5f), speed = default;
            bool wasOut = !PetCourse.InHull(at);
            double now = start * 11.0;
            int steps = 0;
            for (; steps < 60 * 40; steps++, now += 1 / 60.0)
            {
                Vector3 goal = PetCourse.Goal(start % PetCourse.Places, now, 0f);
                if ((goal - at).magnitude < 0.9f)
                {
                    break;
                }
                float most = PetCourse.Speed((goal - at).magnitude);
                Vector3 ahead = PetCourse.Toward(at, goal, Mathf.Max(2.5f, most * 0.45f));
                at = Vector3.SmoothDamp(at, ahead, ref speed, 0.45f, most, 1f / 60f);
                bool isOut = !PetCourse.InHull(at);
                inside += wasOut && !isOut ? 1 : 0;
                wasOut |= isOut;
            }
            stuck += steps >= 60 * 40 ? 1 : 0;
            late += steps >= 60 * 25 ? 1 : 0;
        }
        Check("pet: from anywhere it finds its place at the ship", stuck == 0 && late == 0, $"{stuck} never, {late} late");
        Check("pet: and never through the hull once it is outside", inside == 0, inside.ToString());

        Vector3 window = new(0f, 0f, 5f);
        Check("pet: it looks in when it hardly moves", PetEscort.Facing(new Vector3(0.2f, 0f, 0f), window, Vector3.right) == window);
        Check("pet: and ahead when it swims", PetEscort.Facing(new Vector3(3f, 0f, 0f), window, Vector3.up) == new Vector3(3f, 0f, 0f));
        Check("pet: straight up it keeps the way it looked", PetEscort.Facing(new Vector3(0f, 3f, 0f), window, Vector3.right) == Vector3.right);
        Check("pet: two at one ship keep apart", PetEscort.OffsetOf(new Guid("00000001-0000-0000-0000-000000000000")) != PetEscort.OffsetOf(default));
    }

    private static void Hands()
    {
        Check("pet: the key can be changed, and a wrong one is no key",
            PetCall.KeyName(" k ") == "K" && PetCall.KeyName("capslock") == "CapsLock" && PetCall.KeyName("17") == null && PetCall.KeyName("Knob") == null
            && PetCall.KeyName(null) == null);
        Vector3 down = PetCall.Ahead(Vector3.down);
        Check("pet: it comes in front of you, not over your head", PetCall.Ahead(new Vector3(0f, 0.9f, 0.4f)).z > 0.5f && Near(down.magnitude, 1f));
        Vector3 away = new(3f, 1f, 0f);
        Check("pet: it comes from the side it is on, or else from around you",
            (PetCall.Around(away, 0) - Vector3.right).magnitude < 0.01f
            && Enumerable.Range(0, 8).Select(i => PetCall.Around(away, i)).All(a => Near(a.magnitude, 1f))
            && Enumerable.Range(0, 8).SelectMany(i => Enumerable.Range(0, i).Select(j => (PetCall.Around(away, i) - PetCall.Around(away, j)).magnitude)).All(d => d > 0.5f));
        Check("pet: you call your own, also when a friend's is nearer",
            PetCall.IsBetter(true, 900f, false, 4f) && !PetCall.IsBetter(false, 4f, true, 900f));
        Check("pet: and of two that are equally yours, the nearer one", PetCall.IsBetter(true, 4f, true, 9f) && !PetCall.IsBetter(false, 9f, false, 4f));
        Check("pet: a hand that wipes the mask isn't still, one that only trembles is",
            !PetCall.IsStill(new Vector3(-0.06f, 0f, 0.05f), new Vector3(0.06f, 0f, 0.05f)) && PetCall.IsStill(new Vector3(0.02f, 0f, 0f), new Vector3(0f, 0.03f, 0.01f)));
        Check("pet: it slows down before it reaches you", PetSteer.Speed(10f, 5f) == 5f && PetSteer.Speed(0.5f, 5f) < 1f && PetSteer.Speed(0f, 5f) > 0f);

        Vector3 fish = new(0f, 0f, 0.5f);
        Check("pet: a quick hand is a high five", PetFive.IsClap(new Vector3(0f, 0f, 0.15f), new Vector3(0f, 0f, 0.22f), fish, fish, 0.05f));
        Check("pet: a slow one, one that goes away or one that is too far isn't",
            !PetFive.IsClap(new Vector3(0f, 0f, 0.2f), new Vector3(0f, 0f, 0.22f), fish, fish, 0.05f)
            && !PetFive.IsClap(new Vector3(0f, 0f, 0.35f), new Vector3(0f, 0f, 0.25f), fish, fish, 0.05f)
            && !PetFive.IsClap(new Vector3(0f, -0.5f, 0f), new Vector3(0f, -0.4f, 0f), fish, fish, 0.05f)
            && !PetFive.IsClap(new Vector3(0f, 0f, 0.15f), new Vector3(0f, 0f, 0.4f), fish, fish, 5f));
        Check("pet: a hand that keeps up with a swimming fish strokes it",
            !PetFive.IsClap(new Vector3(0f, 0f, 0.15f), new Vector3(0f, 0f, 0.22f), new Vector3(0f, 0f, 0.32f), new Vector3(0f, 0f, 0.38f), 0.05f)
            && PetFive.IsClap(new Vector3(0f, 0f, 0.1f), new Vector3(0f, 0f, 0.2f), new Vector3(0f, 0f, 0.42f), new Vector3(0f, 0f, 0.4f), 0.05f));
        Check("pet: a hand that hangs down offers nothing", PetMeal.IsHeldOut(default, new Vector3(0.1f, -0.4f, 0.45f)) && !PetMeal.IsHeldOut(default, new Vector3(0.2f, -0.7f, 0.1f)));
        Check("pet: on a monitor you look at it", PetMeal.IsLookedAt(Vector3.forward, new Vector3(0.1f, 0f, 1.5f)) && !PetMeal.IsLookedAt(Vector3.forward, new Vector3(2f, 0f, 1f))
            && !PetMeal.IsLookedAt(Vector3.forward, new Vector3(0f, 0f, 7f)));
    }

    private static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.002f;
}
