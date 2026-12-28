using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;
using Word = HundoBuddy.Throws.Word;

namespace HundoBuddyTests;

internal static class ThrowsTests
{
    public static void Run()
    {
        Grips();
        Arms();
        Speeds();
        Paths();
        Friends();
        Catching();
        Messages();
        Kinds();
        WindingUp();
    }

    // ---------- The hand ----------

    private static void Grips()
    {
        object bottle = new(), other = new();
        Check("throw: opening a hand that was closed on purpose lets go", Opens(bottle, (0f, false), (0.5f, true), (0.8f, false)));
        Check("throw: an open hand that moves about keeps its thing", !Opens(bottle, (0f, false), (3f, false)));
        Check("throw: a twitch of the grip is no throw", !Opens(bottle, (0f, false), (0.5f, true), (0.55f, false)));
        Check("throw: the hand that has just caught something opens and keeps it", !Opens(bottle, (0f, true), (0.4f, false)));
        Check("throw: but it can throw it on without closing again", Opens(bottle, (0f, true), (0.8f, false)));
        var belt = new ThrowGrip();
        belt.Step(bottle, true, 0f);
        bool came = belt.CameClosed;
        belt.Step(bottle, false, 1f);
        belt.Step(bottle, true, 1.2f);
        Check("throw: a hand that drew its tool from the belt has to close again", came && !belt.CameClosed);
        Check("throw: after a catch a new fist counts at once", Opens(bottle, (0f, true), (0.2f, false), (0.4f, true), (0.6f, false)));

        var grip = new ThrowGrip();
        grip.Step(bottle, false, 0f);
        grip.Step(bottle, true, 0.1f);
        grip.Step(other, true, 1f);
        Check("throw: a thing that has come into the closed hand meanwhile stays", !grip.Step(other, false, 1.2f));
        grip.Step(bottle, false, 2f);
        grip.Step(bottle, true, 2.1f);
        bool held = grip.Holds;
        grip.Step(null, true, 2.5f);
        Check("throw: when it is gone the hand holds nothing", held && !grip.Holds && !grip.Step(null, false, 2.6f));
        grip.Step(bottle, false, 3f);
        grip.Step(bottle, true, 3.1f);
        grip.Clear();
        Check("throw: after a menu the hand has to close again", !grip.Step(bottle, false, 3.5f));
    }

    /// <summary>Plays a grip at 72 pictures a second and says whether it let go at the end.</summary>
    private static bool Opens(object thing, params (float At, bool Closed)[] plan)
    {
        var grip = new ThrowGrip();
        bool opened = false;
        for (float now = plan[0].At; now <= plan[plan.Length - 1].At + 0.02f; now += 1f / 72f)
        {
            bool closed = plan.Last(p => p.At <= now).Closed;
            opened |= grip.Step(thing, closed, now);
        }
        return opened;
    }

    /// <summary>
    /// A whole throw as an arm does it: back, forward, slowing down again, with the shaking of a real controller. The finger
    /// opens some time after the fastest moment.
    /// </summary>
    /// <param name="fastest">Metres per second.</param>
    /// <param name="stopsIn">Seconds from its fastest moment until the arm is slow again.</param>
    private static Vector3 Arm(float fastest, float opensAfter, int frames, int seed, float shakes = 0.003f, float lostFor = 0f, float stopsIn = 0.18f)
    {
        var random = new System.Random(seed);
        var trail = new SwingTrail();
        const float Peak = 1f, Half = 0.18f; // Seconds: when it is fastest, and how long it takes to get there.
        float place = 0f, last = 0f, start = (float)random.NextDouble() / frames;
        for (float now = start; ; now += (0.8f + 0.4f * (float)random.NextDouble()) / frames)
        {
            for (float t = last; t < now; t += 0.001f)
            {
                float off = (t - Peak) / (t < Peak ? Half : stopsIn);
                place += 0.001f * (Mathf.Abs(off) < 1f ? fastest * (1f - off * off) : t < Peak && off > -3f ? -0.25f * fastest : 0f);
            }
            last = now;
            float Shake() => shakes * (2f * (float)random.NextDouble() - 1f);
            if (now < Peak + opensAfter - lostFor || lostFor == 0f)
            {
                trail.Add(now, new Vector3(Shake(), 1.2f + 0.3f * place + Shake(), place + Shake()));
            }
            if (now >= Peak + opensAfter)
            {
                return trail.Fastest(now, ThrowRules.Counts(trail.Picture));
            }
        }
    }

    private static void Arms()
    {
        foreach (int frames in new[] { 30, 45, 72, 90 })
        {
            int thrown = 0, straight = 0, tools = 0, toolsSlow = 0, gentle = 0, lost = 0, all = 0;
            var way = new Vector3(0f, 0.3f, 1f);
            for (int seed = 0; seed < 200; seed++)
            {
                foreach (float late in new[] { -0.05f, 0f, 0.05f, 0.09f })
                {
                    Vector3 swing = Arm(1.6f, late, frames, seed);
                    all++;
                    thrown += ThrowRules.IsThrow(swing.magnitude, false) ? 1 : 0;
                    straight += Vector3.Dot(swing.normalized, way.normalized) > Mathf.Cos(15f * Mathf.Deg2Rad) ? 1 : 0;
                    tools += ThrowRules.IsThrow(Arm(2.6f, late, frames, seed).magnitude, true) ? 1 : 0;
                    toolsSlow += ThrowRules.IsThrow(Arm(1.3f, late, frames, seed).magnitude, true) ? 1 : 0;
                    gentle += ThrowRules.IsThrow(Arm(0.6f, late, frames, seed).magnitude, false) ? 1 : 0;
                    lost += ThrowRules.IsThrow(Arm(2.6f, late, frames, seed, lostFor: 0.3f).magnitude, false) ? 1 : 0;
                }
            }
            int slow = 0, slowGentle = 0;
            for (int seed = 0; seed < 200; seed++)
            {
                float known = 0.105f + 1.9f / Mathf.Max(frames, 45); // The finger opens late, and the game hears of it two pictures later.
                slow += ThrowRules.IsThrow(Arm(1.4f, known, frames, seed, stopsIn: 0.03f).magnitude, false) ? 1 : 0;
                slowGentle += ThrowRules.IsThrow(Arm(0.6f, known, frames, seed, stopsIn: 0.03f).magnitude, false) ? 1 : 0;
            }
            Check($"throw: it counts at {frames} pictures as well when the game hears of the finger two pictures late, of an arm that stops at once", slow == 200 && slowGentle == 0, $"{slow}, {slowGentle} of 200");
            Check($"throw: a swing counts at {frames} pictures, with a finger that opens early or late", thrown == all, $"{thrown} of {all}");
            Check($"throw: it goes where the arm went at {frames} pictures", straight >= all * 0.98f, $"{straight} of {all}");
            Check($"throw: a tool needs a real swing at {frames} pictures", tools == all && toolsSlow == 0, $"{tools}, {toolsSlow} of {all}");
            Check($"throw: a hand that only moves keeps it at {frames} pictures", gentle == 0, $"{gentle} of {all}");
            Check($"throw: a hand that the headset lost keeps it at {frames} pictures", lost == 0, $"{lost} of {all}");
        }
    }

    private static void Speeds()
    {
        Check("throw: a swing that was a little too slow is told so, for a thing and for a tool", ThrowRules.WasMeant(0.8f, false) && !ThrowRules.IsThrow(0.8f, false)
            && ThrowRules.WasMeant(1.4f, true) && !ThrowRules.IsThrow(1.4f, true));
        Check("throw: a hand that only opens hears nothing", !ThrowRules.WasMeant(0.3f, false) && !ThrowRules.WasMeant(0.9f, true));
        Check("throw: there are words for what you can do better, and only for that", ThrowRules.Words(ThrowNo.Slow) != null
            && ThrowRules.Words(ThrowNo.Trigger) != null && ThrowRules.Words(ThrowNo.Alone) != null && ThrowRules.Words(ThrowNo.None) == null
            && ThrowRules.Words(ThrowNo.NotOurs) == null && ThrowRules.Words(ThrowNo.CameClosed) == null && ThrowRules.Words(ThrowNo.InUse) == null);
        Check("throw: in the water an arm gets more help than inside", Near(ThrowRules.Leaves(new Vector3(0f, 0f, 2f), true).z, 4.4f)
            && Near(ThrowRules.Leaves(new Vector3(0f, 0f, 2f), false).z, 2.8f));
        Check("throw: nothing leaves like a bullet", Near(ThrowRules.Leaves(new Vector3(0f, 0f, 20f), true).magnitude, 14f)
            && Near(ThrowRules.Leaves(new Vector3(0f, 0f, 20f), false).magnitude, 8f));
        Check("throw: the trigger throw has no jump in it", Near(ToolThrow.HelpFor(0.4f, 0.4f, 1.3f, 2.2f), 1f)
            && Near(ToolThrow.HelpFor(1.3f, 0.4f, 1.3f, 2.2f), 2.2f) && Near(ToolThrow.HelpFor(3f, 0.4f, 1.3f, 2.2f), 2.2f)
            && ToolThrow.HelpFor(0.85f, 0.4f, 1.3f, 2.2f) is > 1.4f and < 1.8f);
    }

    // ---------- The path ----------

    /// <summary>A room: a floor at 0, a ceiling at 2.4, and a wall in front.</summary>
    private static FlightPath.WallBetween Room(float wall) => (Vector3 from, Vector3 to, out Vector3 at, out Vector3 normal) =>
    {
        float first = 2f;
        Vector3 turned = default;
        void Try(float before, float after, float limit, Vector3 away)
        {
            float into = after - before, share = Mathf.Abs(into) < 1e-7f ? 2f : (limit - before) / into;
            if (share >= 0f && share <= 1f && share < first && Vector3.Dot(to - from, away) < 0f)
            {
                first = share;
                turned = away;
            }
        }
        Try(from.y, to.y, Flights.Radius, Vector3.up);
        Try(from.y, to.y, 2.4f - Flights.Radius, Vector3.down);
        Try(from.z, to.z, wall - Flights.Radius, Vector3.back);
        at = from + (to - from) * Mathf.Min(first, 1f);
        normal = turned;
        return first <= 1f;
    };

    private static void Paths()
    {
        const float Inside = float.NegativeInfinity;
        FlightPath one = new(), two = new();
        Vector3 hand = new(0f, 1.4f, 0f), speed = new(0.3f, 1.5f, 3f);
        one.Begin(hand, speed, Inside, Room(4f));
        two.Begin(hand, speed, Inside, Room(4f));
        for (float t = 0f; t < 5f; t += 1f / 30f)
        {
            one.Know(t);
        }
        for (float t = 0f; t < 5f; t += 1f / 144f)
        {
            two.Know(t);
        }
        bool same = true;
        for (float t = 0f; t < 5f; t += 0.013f)
        {
            same &= one.At(t) == two.At(t);
        }
        Check("flight: the same path at 30 and 144 pictures a second", same && one.Length == two.Length);
        Check("flight: it ends on the floor, in front of the wall", one.Rests && Near(one.End.y, Flights.Radius, 0.02f) && one.End.z is > 1f and < 4f, $"{one.End} after {one.Length:F2} s");
        bool inRoom = true;
        for (float t = 0f; t < one.Length; t += 0.01f)
        {
            Vector3 at = one.At(t);
            inRoom &= at.y is > 0.04f and < 2.4f && at.z < 4f;
        }
        Check("flight: it never leaves the room", inRoom);

        int never = 0, outside = 0;
        var random = new System.Random(5);
        for (int i = 0; i < 300; i++)
        {
            Vector3 wild = new((float)random.NextDouble() * 6f - 3f, (float)random.NextDouble() * 12f - 6f, (float)random.NextDouble() * 12f - 4f);
            one.Begin(hand, wild, Inside, Room(2f));
            one.Know(10f);
            never += one.Rests && one.Length <= 6.1f && one.End.y < 0.1f ? 0 : 1;
            outside += one.End.y > 0f && one.End.z < 2f ? 0 : 1;
        }
        Check("flight: whatever you throw, it comes to rest on the floor", never == 0 && outside == 0, $"{never} never, {outside} outside");

        one.Begin(new Vector3(0f, -10f, 0f), new Vector3(0f, 0f, 6f), 0f, null);
        one.Know(2.5f);
        Check("flight: in the water it slows down and doesn't sink", Near(one.End.y, -10f) && Near(one.End.z, 6f * (1f - Mathf.Exp(-2.5f)), 0.05f)
            && Near(one.Speed.z, 6f * Mathf.Exp(-2.5f), 0.05f) && !one.Rests, $"{one.End} {one.Speed}");
        one.Begin(new Vector3(0f, -2f, 0f), new Vector3(0f, 0f, 6f), 0f, Room(1f));
        one.Know(2.5f);
        Check("flight: in the water a wall is the end of it", one.Rests && one.HitAt < 0.3f && one.End.z < 1f, $"{one.HitAt}");
        one.Begin(new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, 3f), 0f, null);
        one.Know(2f);
        Check("flight: thrown over the sea it falls in, and the water takes its speed", one.End.y < 0f && one.Speed.z < 1.5f, $"{one.End} {one.Speed}");

        one.Begin(hand, speed, Inside, Room(4f));
        one.Know(1f);
        one.Lie(new Vector3(1f, 0.05f, 2f));
        one.Know(9f);
        Check("flight: where it lies it stays", one.At(0f) == one.At(5f) && one.At(5f) == new Vector3(1f, 0.05f, 2f) && one.Rests);
    }

    // ---------- To a friend ----------

    private static void Friends()
    {
        int missed = 0, slow = 0;
        foreach (bool wet in new[] { false, true })
        {
            foreach (float far in new[] { 1f, 2f, 4f, 7f, 11f })
            {
                foreach (float fast in new[] { 1.4f, 3f, 8f })
                {
                    foreach (float high in new[] { -0.4f, 0f, 0.4f })
                    {
                        if (!wet && far > 8f)
                        {
                            continue;
                        }
                        var way = new Vector3(0f, high, far);
                        bool meant = ThrowRules.Bend(new Vector3(0f, 0.2f, 1f).normalized * fast, way, wet, out Vector3 bent, out float time);
                        var path = new FlightPath();
                        path.Begin(new Vector3(0f, wet ? -20f : 1.3f, 0f), bent, wet ? 0f : float.NegativeInfinity, null);
                        path.Know(time + 0.1f);
                        missed += meant && Vector3.Distance(path.At(time) - path.At(0f), way) < 0.35f ? 0 : 1;
                        slow += time is >= 0.59f and <= 2.01f ? 0 : 1;
                    }
                }
            }
        }
        Check("aim: a throw to a friend arrives in their hand", missed == 0, $"{missed} missed");
        Check("aim: it takes long enough to be seen, and not for ever", slow == 0, $"{slow}");

        var friend = new Vector3(0f, 0f, 3f);
        bool Meant(float aside, float up, float distance = 3f, bool wet = false)
        {
            float a = aside * Mathf.Deg2Rad, u = up * Mathf.Deg2Rad;
            Vector3 speed = new Vector3(Mathf.Sin(a) * Mathf.Cos(u), Mathf.Sin(u), Mathf.Cos(a) * Mathf.Cos(u)) * 3f;
            return ThrowRules.Bend(speed, friend.normalized * distance, wet, out _, out _);
        }
        Check("aim: 20 degrees beside a friend is meant for them", Meant(20f, 0f) && Meant(-20f, 10f) && Meant(20f, 0f, wet: true));
        Check("aim: 40 degrees beside isn't, and neither is behind you", !Meant(40f, 0f) && !Meant(180f, 0f) && !Meant(-90f, 0f));
        Check("aim: a finger that opens a little early or late still is", Meant(0f, 30f) && Meant(0f, -20f));
        Check("aim: what goes to the floor or straight up isn't", !Meant(0f, -70f) && !Meant(0f, 88f));
        Check("aim: 8 m inside, 12 m in the water", Meant(0f, 10f, 7.9f) && !Meant(0f, 10f, 8.1f) && Meant(0f, 0f, 11.9f, true) && !Meant(0f, 0f, 12.1f, true));
        Check("aim: a friend above or below you is one too", ThrowRules.Bend(new Vector3(0.1f, -3f, 0f), new Vector3(0f, -4f, 0f), true, out _, out _)
            && !ThrowRules.Bend(new Vector3(0f, 3f, 0f), new Vector3(0f, -4f, 0f), true, out _, out _));
        Check("aim: a friend in your arms isn't thrown at", !ThrowRules.Bend(new Vector3(0f, 0f, 2f), new Vector3(0f, 0f, 0.2f), false, out Vector3 as2, out _)
            && as2 == new Vector3(0f, 0f, 2f));
    }

    // ---------- Catching ----------

    /// <summary>A thing flies past a hand at 3 m/s, this far beside the palm. The hand closes this long after it was nearest.</summary>
    private static bool Caught(float beside, float closes, int frames, float shakes, int seed)
    {
        var random = new System.Random(seed);
        var path = new FlightPath();
        path.Begin(new Vector3(0f, -5f, 0f), new Vector3(0f, 0f, 3.5f), 0f, null);
        path.Know(3f);
        const float Passes = 0.7f;
        Vector3 palm = path.At(Passes) + Vector3.right * beside;
        var grip = new WheelGrip();
        for (float now = (float)random.NextDouble() / frames; now < 2.5f; now += 1f / frames)
        {
            float Shake() => shakes * (2f * (float)random.NextDouble() - 1f);
            float distance = path.FromPath(palm + new Vector3(Shake(), Shake(), Shake()), now - 0.25f, now);
            if (grip.Step(now >= Passes + closes && now < Passes + closes + 1f, distance <= 0.25f, false, now, 0.6f))
            {
                return true;
            }
        }
        return false;
    }

    private static void Catching()
    {
        foreach (int frames in new[] { 30, 45, 72, 90 })
        {
            int early = 0, late = 0, never = 0, far = 0;
            for (int seed = 0; seed < 50; seed++)
            {
                early += Caught(0.1f, -0.25f, frames, 0.01f, seed) ? 1 : 0;
                late += Caught(0.1f, 0.2f, frames, 0.01f, seed) ? 1 : 0;
                never += Caught(0.1f, 0.6f, frames, 0.01f, seed) ? 1 : 0;
                far += Caught(0.45f, 0f, frames, 0.01f, seed) ? 1 : 0;
            }
            Check($"catch: 10 cm beside it and a quarter of a second early, at {frames} pictures", early == 50, $"{early} of 50");
            Check($"catch: or late", late == 50, $"{late} of 50");
            Check($"catch: not when it is long gone, nor half a metre beside it", never == 0 && far == 0, $"{never}, {far}");
        }
        Check("catch: between two pictures it doesn't slip through", Near(ThrowRules.FromWay(new Vector3(0.1f, 0f, 1f), Vector3.zero, new Vector3(0f, 0f, 2f)), 0.1f));
        Check("catch: before the throw it was in the other hand", Near(ThrowRules.FromWay(new Vector3(0f, 0f, -1f), Vector3.zero, new Vector3(0f, 0f, 2f)), 1f)
            && Near(ThrowRules.FromWay(Vector3.one, Vector3.zero, Vector3.zero), Mathf.Sqrt(3f)));

        Vector3 floor = new(2f, 0.05f, 3f);
        Check("floor: in a chair a hand that reaches down over it has it", ThrowRules.OverIt(new Vector3(2.1f, 1.1f, 3f), floor, 0.5f) < 0.2f);
        Check("floor: a hand in front of you hasn't", ThrowRules.OverIt(new Vector3(2.1f, 1.4f, 3f), floor, 0.2f) == float.MaxValue);
        Check("floor: nor one beside it, over the deck above or under the table", ThrowRules.OverIt(new Vector3(2.5f, 1f, 3f), floor, 0.6f) == float.MaxValue
            && ThrowRules.OverIt(new Vector3(2f, 3.5f, 3f), floor, 0.6f) == float.MaxValue && ThrowRules.OverIt(new Vector3(2f, 0f, 3f), floor, 0.6f) == float.MaxValue);
    }

    // ---------- What is sent ----------

    private static void Messages()
    {
        bool same = true;
        foreach (Word word in Enum.GetValues(typeof(Word)))
        {
            foreach (FlightRoom room in Enum.GetValues(typeof(FlightRoom)))
            {
                foreach (bool dry in new[] { true, false })
                {
                    same &= Throws.Unpack(Throws.Pack(word, room, dry), out Word read, out FlightRoom where, out bool isDry)
                        && read == word && where == room && isDry == dry;
                }
            }
        }
        Check("throw: what a message says arrives", same);
        // These numbers travel, so they can't change any more.
        Check("throw: the numbers stay as they are", Throws.Pack(Word.Flies, FlightRoom.Ship, true) == 41 && Throws.Pack(Word.Lies, FlightRoom.Pod, false) == 18
            && (int)Word.Gone == 3 && (int)Word.Caught == 4 && (int)Word.Real == 5 && (int)Word.Yours == 6 && PeerEvents.Throw == 0x7C && HandOver.Catches == 4);
        Check("throw: what a newer version may say is left alone", !Throws.Unpack(7, out _, out _, out _) && !Throws.Unpack(0, out _, out _, out _)
            && !Throws.Unpack(3 << 3 | 1, out _, out _, out _));

        same = true;
        foreach (TechType type in Enum.GetValues(typeof(TechType)))
        {
            foreach (int ticket in type == TechType.None ? Array.Empty<int>() : new[] { 0, 1, 127 })
            {
                float number = ThrowRules.Pack(type, ticket);
                same &= number == (int)number && ThrowRules.Unpack(number, out TechType read, out int which) && read == type && which == ticket;
            }
        }
        Check("throw: every kind of thing fits into the one number", same);
        Check("throw: anything else is nothing", !ThrowRules.Unpack(0f, out _, out _) && !ThrowRules.Unpack(-3f, out _, out _)
            && !ThrowRules.Unpack(1.5f, out _, out _) && !ThrowRules.Unpack(1 << 24, out _, out _) && !ThrowRules.Unpack(1 << 14, out _, out _));
        Check("give: nobody in the water loses their Seaglide", HandOver.Swims(false, false, -20f) && HandOver.Swims(false, false, 0.3f)
            && !HandOver.Swims(true, false, -20f) && !HandOver.Swims(false, true, -5f) && !HandOver.Swims(false, false, 4f));
    }

    private static void Kinds()
    {
        ThrowKind Of(Type tool) => ThrowHands.KindOf(tool);
        Check("kinds: knives are swung, not thrown", Of(typeof(Knife)) == ThrowKind.Never && Of(typeof(HeatBlade)) == ThrowKind.Never);
        Check("kinds: what has a place to be put isn't thrown", new[] { typeof(Beacon), typeof(DeployableStorage), typeof(OxygenPipe), typeof(PipeSurfaceFloater),
            typeof(Constructor), typeof(LEDLight), typeof(DiveReel) }.All(t => Of(t) == ThrowKind.Never));
        Check("kinds: flares, floaters and gravity traps go the game's own way in the water",
            Of(typeof(Flare)) == ThrowKind.Own && Of(typeof(Floater)) == ThrowKind.Own && Of(typeof(Gravsphere)) == ThrowKind.Own);
        Type[] tools = { typeof(ScannerTool), typeof(Welder), typeof(LaserCutter), typeof(FlashLight), typeof(BuilderTool), typeof(StasisRifle),
            typeof(PropulsionCannonWeapon), typeof(RepulsionCannon), typeof(Seaglide), typeof(FireExtinguisher), typeof(AirBladder) };
        Check("kinds: every other tool comes back", tools.All(t => Of(t) == ThrowKind.Tool));
    }

    private static void WindingUp()
    {
        Vector3 mouth = new(0.03f, -0.1f, 0.08f), ear = new(0.12f, -0.05f, -0.05f);
        Check("eat: a bottle at your mouth is drunk, also with a closed hand", EatByHand.MeansIt(mouth, 0.1f, false, 0.3f) && EatByHand.MeansIt(mouth, 0.1f, true, 0.3f));
        Check("eat: a hand that winds up beside your ear is not", !EatByHand.MeansIt(ear, 0.1f, true, 0.3f));
        Check("eat: and neither is one that goes past", !EatByHand.MeansIt(mouth, 1.5f, true, 0.3f) && !EatByHand.MeansIt(mouth, 0.6f, false, 0.3f));

        // An overhand throw, back past the mouth and forward again, with a shaking hand. Nothing may be eaten on the way.
        float most = 0f;
        foreach (int frames in new[] { 30, 45, 72, 90 })
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var random = new System.Random(seed);
                var pace = new PaceMeter();
                float there = 0f;
                for (float now = 0f; now < 2.2f; now += 1f / frames)
                {
                    float back = now < 0.6f ? Mathf.SmoothStep(0f, 1f, now / 0.6f) : now < 1.8f ? 1f : Mathf.SmoothStep(1f, -1f, (now - 1.8f) / 0.4f);
                    float Shake() => 0.004f * (2f * (float)random.NextDouble() - 1f);
                    Vector3 palm = new Vector3(0.14f, -0.05f, 0.35f - 0.42f * back) + new Vector3(Shake(), Shake(), Shake());
                    float speed = pace.Add(now, palm).magnitude;
                    bool near = Vector3.Distance(palm, new Vector3(0f, -0.1f, 0.06f)) < 0.24f;
                    there = !near ? 0f : there + (EatByHand.MeansIt(palm, speed, true, 0.3f) ? 1f / frames : 0f);
                    most = Mathf.Max(most, there);
                }
            }
        }
        Check("eat: a wind-up with a pause in it eats nothing", most < 0.3f, $"{most:F2} s");
    }

    private static bool Near(float a, float b, float within = 0.001f) => Mathf.Abs(a - b) < within;
}
