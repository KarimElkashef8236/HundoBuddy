using System;
using System.Collections.Generic;
using HundoBuddy;
using UnityEngine;

namespace HundoBuddyTests;

/// <summary>
/// Holding on to a friend in the water: hands that come late, early, from behind or beside the mark, and two games that hear
/// of each other a tenth of a second late.
/// </summary>
internal static class FriendHoldTests
{
    // Where the bones are, seen from the friend's eyes: y up, z where they swim. Averages over the game's own clips.
    private static readonly FriendShape Swimming = Shape(new(0f, -0.03f, -0.21f), new(0f, -0.05f, -0.78f), new(0.2f, -0.12f, -1.43f)),
        Floating = Shape(new(0f, -0.15f, -0.09f), new(0f, -0.71f, -0.04f), new(0.12f, -1.43f, -0.07f)),
        Gliding = Shape(new(0f, -0.11f, -0.18f), new(0f, -0.15f, -0.69f), new(0.2f, -0.05f, -1.51f));

    private const float Never = float.MaxValue;

    public static void Run()
    {
        Reach();
        Catching();
        Placing();
        Pulled();
        Trembling();
        GettingFree();
        BothHold();
        TwoMotors();
        Rope();
        Messages();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("friend hold: " + name, ok, detail);

    private static FriendShape Shape(Vector3 chest, Vector3 hips, Vector3 ankle) =>
        new(Vector3.zero, chest, hips, new Vector3(-ankle.x, ankle.y, ankle.z), ankle);

    private static FriendPart PartAt(Vector3 palm, in FriendShape body, bool isOut = false, float toHand = Never)
    {
        FriendHoldRules.Touch(palm, body, toHand, isOut, out FriendPart part);
        return part;
    }

    // ---------- Reach ----------

    private static void Reach()
    {
        foreach ((string how, FriendShape body) in new[] { ("swimming", Swimming), ("floating", Floating), ("on a Seaglide", Gliding) })
        {
            Vector3 back = (body.Chest + body.Hips) / 2f, thigh = Vector3.Lerp(body.Hips, body.LeftAnkle, 0.4f);
            bool all = true;
            foreach (Vector3 off in new[] { new Vector3(0.25f, 0f, 0f), new Vector3(-0.25f, 0f, 0f), new Vector3(0f, 0.18f, 0.17f) }) // On the skin, and 10 cm off.
            {
                all &= PartAt(body.Chest + off, body) == FriendPart.Body && PartAt(back + off, body) == FriendPart.Body
                    && PartAt(body.Hips + off, body) == FriendPart.Body && PartAt(thigh + off, body) != FriendPart.None
                    && PartAt(body.RightAnkle + off, body) == FriendPart.Legs;
            }
            Check($"the back, the hips and the legs of a friend {how} are all in reach, also 10 cm beside them", all);
            Check($"half a metre beside a friend {how} is not", PartAt(back + Vector3.right * 0.5f, body) == FriendPart.None
                && PartAt(body.LeftAnkle + Vector3.left * 0.4f, body) == FriendPart.None);
        }
        Check("whoever has passed out can be taken from further away", PartAt(new Vector3(0.55f, -0.4f, 0f), Floating) == FriendPart.None
            && PartAt(new Vector3(0.55f, -0.4f, 0f), Floating, isOut: true) == FriendPart.Body);
        Check("an outstretched hand can be taken", PartAt(new Vector3(0f, -0.2f, 0.7f), Swimming, toHand: 0.12f) == FriendPart.Hand);
        Check("a hand in front of the chest doesn't get in the way", PartAt(new Vector3(0f, -0.1f, 0f), Swimming, toHand: 0.02f) == FriendPart.Body);
        float missed = FriendHoldRules.Touch(new Vector3(0f, 0.9f, -0.5f), Swimming, Never, false, out FriendPart none);
        Check("a miss says by how much", none == FriendPart.None && missed > 0.8f && missed < 1f, $"{missed:0.00}");
        Check("a body without bones does no harm", FriendHoldRules.ToLine(Vector3.up, Vector3.zero, Vector3.zero) == 1f);
    }

    /// <summary>One hand on its way to a friend. True when it has hold of them in the end.</summary>
    /// <param name="closes">Seconds after it is in reach. Below zero for too early.</param>
    private static bool Comes(Vector3 from, Vector3 to, float pace, float closes, float frame, float shakes, float blindFrom, float blindFor)
    {
        var grip = new WheelGrip();
        FriendShape body = Swimming;
        Vector3 way = to - from;
        float arrives = 0f;
        while (PartAt(from + way.normalized * (pace * arrives), body) == FriendPart.None && arrives < 5f)
        {
            arrives += 0.001f;
        }
        for (float now = 0f; now < arrives + 2f; now += frame)
        {
            Vector3 palm = from + Vector3.ClampMagnitude(way.normalized * (pace * now), way.magnitude)
                + new Vector3((float)Math.Sin(now * 31f), (float)Math.Cos(now * 37f), (float)Math.Sin(now * 29f)) * shakes;
            bool sees = now < blindFrom || now > blindFrom + blindFor;
            bool near = sees && PartAt(palm, body) != FriendPart.None;
            bool closed = now >= arrives + closes;
            if (grip.Step(closed, near, grip.Holding, now, 0.6f))
            {
                return true;
            }
        }
        return false;
    }

    private static void Catching()
    {
        Vector3 chest = Swimming.Chest, hips = Swimming.Hips;
        bool early = true, late = true, behind = true, shaky = true, seen = true;
        foreach (float frame in new[] { 1f / 30f, 1f / 72f, 1f / 120f })
        {
            Vector3 aside = hips + new Vector3(0.8f, 0.2f, 0f), above = chest + Vector3.up * 0.8f, back = Swimming.LeftAnkle + Vector3.back * 0.8f;
            early &= Comes(aside, hips, 1f, -0.25f, frame, 0f, 9f, 0f) && Comes(above, chest, 1f, -0.25f, frame, 0f, 9f, 0f)
                && Comes(aside + Vector3.right * 0.4f, hips, 1f, -0.5f, frame, 0f, 9f, 0f);
            late &= Comes(aside, hips, 1f, 0.4f, frame, 0f, 9f, 0f);
            behind &= Comes(back, hips, 1f, -0.25f, frame, 0f, 9f, 0f) && Comes(back, hips, 1f, 0.1f, frame, 0f, 9f, 0f);
            shaky &= Comes(aside, hips + Vector3.right * 0.12f, 0.6f, -0.2f, frame, 0.05f, 9f, 0f);
            seen &= Comes(aside, hips, 1f, -0.25f, frame, 0f, 0.2f, 0.45f);
        }
        Check("a hand from 0.8 m that closes a quarter or half a second too early has them", early);
        Check("one that closes late as well", late);
        Check("from behind, along the legs", behind);
        Check("a hand that shakes and ends 12 cm beside them", shaky);
        Check("a controller that is lost on the way, for half a second", seen);
        Check("a fist that has been closed for long takes nothing", !Comes(hips + Vector3.right * 1.5f, hips, 0.6f, -1f, 1f / 72f, 0f, 9f, 0f));
    }

    // ---------- Where they belong ----------

    private static void Placing()
    {
        Vector3 eyes = new(3f, -20f, 5f);
        bool never = true;
        foreach (Vector3 arm in new[] { new Vector3(0f, -0.2f, 0.1f), new Vector3(0.3f, 0f, 0.4f), new Vector3(0f, 0f, 4f), Vector3.zero })
        {
            foreach (Vector3 on in new[] { new Vector3(0f, 0.2f, 0f), new Vector3(0f, 0f, -0.3f), Vector3.zero })
            {
                float far = Vector3.Distance(FriendHoldRules.Place(eyes, arm, on, 0f), eyes);
                never &= far > FriendHoldRules.Nearest - 0.001f && far < FriendHoldRules.LongestArm + 0.31f;
            }
        }
        Check("they are never in your face, and never further away than an arm", never);
        Check("nor pulled out of the water", FriendHoldRules.Place(Vector3.zero, new Vector3(0f, 0.6f, 0.4f), Vector3.up * 0.2f, 0.05f).y == 0.05f);

        // Wherever the hand took hold, it ends up at the upper back, and lies on it.
        bool fine = true, still = true, turns = true;
        float worst = 0f;
        foreach (FriendShape body in new[] { Swimming, Floating, Gliding })
        {
            foreach (float share in new[] { 0f, 0.5f, 1f, 2f })
            {
                Vector3 palm = Vector3.LerpUnclamped(body.Chest, body.Hips, share) + new Vector3(0.3f, 0f, 0f);
                FriendAnchor anchor = FriendHoldRules.Anchor(palm, body, byHand: false);
                foreach (FriendShape now in new[] { Swimming, Floating, Gliding })
                {
                    Vector3 toEyes = FriendHoldRules.ToEyes(anchor, now);
                    float onThem = FriendHoldRules.ToLine(-toEyes, now.Chest, now.Hips); // The palm, seen from their eyes.
                    fine &= onThem < FriendHoldRules.SkinFar + 0.01f && onThem > FriendHoldRules.SkinNear - 0.06f;
                    worst = Mathf.Max(worst, toEyes.magnitude);
                    still &= Vector3.Distance(toEyes, FriendHoldRules.ToEyes(anchor, body)) < 0.35f;
                    var other = new FriendShape(Vector3.zero, Turned(now.Chest), Turned(now.Hips), Turned(now.LeftAnkle), Turned(now.RightAnkle));
                    turns &= Vector3.Distance(FriendHoldRules.ToEyes(anchor, other), toEyes) < 0.7f;
                }
            }
        }
        Check("your hand lies on their body, however they lie in the water", fine);
        Check("also when it took them by the feet, they end up an arm away", worst < 0.75f, $"{worst:0.00} m from the palm");
        Check("they aren't flung about when they stop swimming or turn round", still && turns);
        FriendAnchor hand = FriendHoldRules.Anchor(new Vector3(0f, -0.3f, 0.9f), Swimming, byHand: true);
        Check("hand in hand keeps them where they are", Near(FriendHoldRules.ToEyes(hand, Swimming).magnitude, 0.75f, 0.001f)
            && FriendHoldRules.ToEyes(hand, Swimming).z < -0.6f);
        Check("nonsense from another game becomes nothing", FriendHoldRules.Sane(new Vector3(float.NaN, 0f, 0f), 1f) == Vector3.zero
            && FriendHoldRules.Sane(new Vector3(0f, float.PositiveInfinity, 0f), 1f) == Vector3.zero
            && Near(FriendHoldRules.Sane(new Vector3(500f, 0f, 0f), 1f).magnitude, 1f, 0.001f));
    }

    private static Vector3 Turned(Vector3 v) => new(-v.x, v.y, -v.z); // By 180 degrees.

    // ---------- Two games ----------

    /// <summary>What comes over the net, some time later.</summary>
    private sealed class Net
    {
        private readonly Queue<(float At, Vector3 Place, Vector3 Speed)> _way = new();
        private (float At, Vector3 Place, Vector3 Speed) _last;

        public void Send(float at, Vector3 place, Vector3 speed) => _way.Enqueue((at, place, speed));

        /// <summary>Where an avatar is drawn: its last place, moved on at its speed for the age of the packet, as RemoteMotion does.</summary>
        public Vector3 Drawn(float now, float delay)
        {
            while (_way.Count > 0 && _way.Peek().At + delay <= now)
            {
                _last = _way.Dequeue();
            }
            return _last.Place + _last.Speed * Mathf.Clamp(now - _last.At - delay, 0f, 0.2f);
        }
    }

    /// <summary>A friend swims, races, turns round, stops and comes up, and you are in their hand.</summary>
    private static void Pulled()
    {
        foreach (float pace in new[] { 6.6f, 14.6f })
        {
            foreach (float delay in new[] { 0.04f, 0.1f })
            {
                foreach (int fps in new[] { 45, 120 })
                {
                    Simulate(pace, delay, fps, tremor: 0f, out float gap, out float real, out float hardest, out float rest, out _);
                    string at = $"at {pace} m/s, {delay * 1000f:0} ms, {fps} pictures: ";
                    Check(at + "you are at their hand as you see it", gap < (pace > 10f ? 3f : 1.1f), $"{gap:0.00} m off at worst");
                    Check(at + "and never far from them in truth", real < (pace > 10f ? 6f : 3f), $"{real:0.00} m");
                    Check(at + "it never pulls harder than an arm", hardest <= HangRules.Hardest + 0.1f, $"{hardest:0} m/s2");
                    Check(at + "you stop where they stop", rest < 0.03f, $"{rest:0.000} m");
                }
            }
        }
        // Up to the surface, and out of it: they stay in.
        Vector3 me = new(0f, -0.8f, 0f), mine = Vector3.up * 6f;
        float highest = -9f;
        for (int i = 0; i < 300; i++)
        {
            Vector3 place = FriendHoldRules.Place(new Vector3(0f, 0.8f, 1f), new Vector3(0f, 0f, -0.6f), Vector3.up * 0.2f, 0.05f);
            mine = FriendHoldRules.Follow(me, mine, place, Vector3.up * 5f, 0.05f, 0.01f);
            me += mine * 0.01f;
            highest = Mathf.Max(highest, me.y);
        }
        Check("nobody is thrown out of the water", highest < 0.12f && me.y > -0.1f, $"{highest:0.00} m");
    }

    private static void Simulate(float pace, float delay, int fps, float tremor, out float gap, out float real, out float hardest, out float rest,
        out float sway)
    {
        float frame = 1f / fps, push = pace > 10f ? 36.56f : 20f;
        const float Step = 1f / 120f;
        Vector3 friend = new(0f, -40f, 0f), theirs = Vector3.zero, arm = new(0.1f, -0.2f, 0.55f), on = new(-0.16f, 0.12f, 0.1f);
        Vector3 me = friend + arm + on, mine = Vector3.zero, smooth = arm;
        var net = new Net();
        var motion = new HangMotion();
        var stepped = 0f;
        gap = real = hardest = sway = 0f;
        var random = new System.Random(7);
        float nextSend = 0f;
        for (float now = 0f; now < 18f; now += frame)
        {
            Vector3 way = now < 0.5f ? Vector3.zero : now < 6f ? Vector3.forward : now < 9f ? Vector3.back : now < 12f ? new Vector3(0.7f, 0.7f, 0f) : Vector3.zero;
            theirs += Vector3.ClampMagnitude(way * pace - theirs, push * frame);
            friend += theirs * frame;
            if (now >= nextSend) // Nitrox sends sixty times a second, and not evenly.
            {
                nextSend = now + 0.016f + 0.004f * (float)random.NextDouble();
                net.Send(now, friend, theirs);
            }
            Vector3 drawn = net.Drawn(now, delay);
            motion.See(drawn, Quaternion.identity, now);
            Vector3 shaken = arm + new Vector3((float)Math.Sin(now * 31f), (float)Math.Cos(now * 37f), (float)Math.Sin(now * 29f)) * tremor;
            smooth = Vector3.Lerp(smooth, shaken, 1f - Mathf.Exp(-frame / 0.15f));
            for (; stepped <= now; stepped += Step)
            {
                Vector3 place = FriendHoldRules.Place(motion.At(Vector3.zero, stepped), smooth, on, 0f);
                if (now > 0.3f)
                {
                    gap = Mathf.Max(gap, Vector3.Distance(place, me));
                    real = Mathf.Max(real, Vector3.Distance(friend, me));
                }
                Vector3 next = FriendHoldRules.Follow(me, mine, place, motion.Speed, 0f, Step);
                hardest = Mathf.Max(hardest, (next - mine).magnitude / Step);
                sway = now > 14f ? Mathf.Max(sway, next.magnitude) : sway;
                mine = next;
                me += mine * Step;
            }
        }
        rest = Vector3.Distance(me, FriendHoldRules.Place(friend, arm, on, 0f));
    }

    private static void Trembling()
    {
        Simulate(6.6f, 0.1f, 72, tremor: 0.03f, out _, out _, out _, out float rest, out float sway);
        // Three centimetres to and fro, five times a second, is a metre a second at the hand.
        Check("a hand that trembles doesn't shake your view", sway < 0.3f && rest < 0.03f, $"{sway:0.00} m/s, {rest * 100f:0.0} cm");
    }

    // ---------- Getting free ----------

    private static float FreeAfter(float restFor, float push, float frame)
    {
        var struggle = new FriendStruggle();
        struggle.Begin();
        for (float now = 0f; now < 4f; now += frame)
        {
            if (struggle.Step(now < restFor ? 0.1f : push, frame))
            {
                return now - restFor;
            }
        }
        return Never;
    }

    private static void GettingFree()
    {
        bool fine = true, swimming = true;
        foreach (float frame in new[] { 1f / 30f, 1f / 120f })
        {
            float quick = FreeAfter(1f, 0.8f, frame), slow = FreeAfter(0f, 1f, frame);
            fine &= quick > 0.2f && quick < 0.4f;
            swimming &= slow > 1f && slow < 1.4f;
        }
        Check("a push of the stick sets you free within a third of a second", fine);
        Check("whoever is swimming when they are taken isn't free at once", swimming);
        Check("a resting thumb doesn't do it", FreeAfter(1f, 0.4f, 0.01f) == Never);
        var knocked = new FriendStruggle();
        knocked.Begin();
        bool free = false;
        for (int i = 0; i < 400; i++)
        {
            free |= knocked.Step(i % 40 < 15 ? 1f : 0f, 0.01f); // Knocked for 0.15 s, again and again.
        }
        Check("nor a stick that is knocked now and then", !free);
    }

    // ---------- Both hold each other ----------

    /// <summary>Two games that each hear of the other's hold late. The answer is which of them leads in the end, in each game.</summary>
    private static void Decide(ushort one, ushort two, float oneAt, float twoAt, float delay, out bool oneLeads, out bool twoLeads)
    {
        oneLeads = twoLeads = true;
        for (float now = 3f; now < 5f; now += 0.5f) // They say it twice a second.
        {
            float ageOne = now - oneAt, ageTwo = now - twoAt;
            bool saidOne = oneLeads, saidTwo = twoLeads;
            // What arrives is a delay old, and the start is worked out from when it arrives.
            oneLeads = FriendHoldRules.Leads(one, two, ageOne + delay, ageTwo, saidTwo);
            twoLeads = FriendHoldRules.Leads(two, one, ageTwo + delay, ageOne, saidOne);
        }
    }

    /// <summary>One of two games in which both hold each other and both have a Seaglide.</summary>
    private sealed class Glider
    {
        public bool Trigger, Rope, Motor, Leads;
        public int Changes;
        private readonly Queue<(float At, bool Motor, bool Holds)> _news = new();
        private bool _theyRun, _theyHold;

        public void Say(Glider to, float now, float delay) => to._news.Enqueue((now + delay, Motor, true));

        public void Step(float now)
        {
            while (_news.Count > 0 && _news.Peek().At <= now)
            {
                (_, _theyRun, _theyHold) = _news.Dequeue();
            }
            bool leads = !_theyHold || Leads, rope = Rope, motor = Motor;
            FriendRope next = FriendHoldRules.RopeOf(!(_theyHold && leads && (Motor || Trigger)), _theyRun, _theyHold ? FriendAnswer.Stays : FriendAnswer.None,
                false, _theyHold, leads, Trigger);
            Rope = next == FriendRope.Pulls || (next == FriendRope.Stays && Rope);
            Motor = Trigger && !Rope;
            Changes += (rope != Rope ? 1 : 0) + (motor != Motor ? 1 : 0);
        }
    }

    /// <summary>Which motor runs in the end, and how often something changed after the first second.</summary>
    private static string Glides(float delay, bool firstLeads, Func<float, bool> first, Func<float, bool> second)
    {
        var one = new Glider { Leads = firstLeads };
        var two = new Glider { Leads = !firstLeads };
        for (float now = 0f; now < 4f; now += 1f / 72f)
        {
            one.Trigger = first(now);
            two.Trigger = second(now);
            one.Step(now);
            two.Step(now);
            one.Say(two, now, delay);
            two.Say(one, now, delay);
            if (now < 3f)
            {
                one.Changes = two.Changes = 0;
            }
        }
        return $"{(one.Motor ? "runs" : one.Rope ? "rope" : "rests")} {(two.Motor ? "runs" : two.Rope ? "rope" : "rests")} {one.Changes + two.Changes}";
    }

    private static void TwoMotors()
    {
        foreach (float delay in new[] { 0.02f, 0.1f, 0.4f })
        {
            string both = Glides(delay, true, _ => true, _ => true), other = Glides(delay, false, _ => true, _ => true);
            Check("two Seaglides: both triggers at once, and the one who leads pulls both", both == "runs rope 0" && other == "rope runs 0", $"{both}, {other} at {delay} s");
            string late = Glides(delay, true, _ => false, now => now > 1f), after = Glides(delay, true, now => now < 1.5f, _ => true);
            Check("two Seaglides: the other one may drive as well", late == "rope runs 0", late);
            Check("two Seaglides: when the first trigger comes up, the second drives on without a new pull", after == "rope runs 0", after);
            string takes = Glides(delay, true, now => now > 1.5f, _ => true);
            Check("two Seaglides: the one who leads takes over with the trigger", takes == "runs rope 0", takes);
        }
        Check("two Seaglides: nobody pulls while a friend comes along with your hand",
            FriendHoldRules.RopeOf(true, false, FriendAnswer.Follows, true, false, true, false) == FriendRope.Off);
        Check("two Seaglides: the rope waits for an answer", FriendHoldRules.RopeOf(true, false, FriendAnswer.Stays, false, false, true, true) == FriendRope.Stays);
        Check("two Seaglides: from a friend who doesn't want to be pulled you drive away", FriendHoldRules.RopeOf(true, false, FriendAnswer.Off, false, false, true, true) == FriendRope.Off
            && FriendHoldRules.RopeOf(true, false, FriendAnswer.Off, false, false, true, false) == FriendRope.Stays);
    }

    private static void BothHold()
    {
        bool agree = true;
        var random = new System.Random(3);
        for (int i = 0; i < 2000; i++)
        {
            float at = 1f + (float)random.NextDouble() * 0.8f, delay = 0.01f + 0.2f * (float)random.NextDouble();
            Decide(3, 8, 1.4f, at, delay, out bool one, out bool two);
            agree &= one != two;
            Decide(8, 3, 1.4f, at, delay, out one, out two);
            agree &= one != two;
        }
        Check("of two who hold each other, exactly one leads, in both games", agree);
        Decide(3, 8, 0.5f, 2f, 0.1f, out bool first, out bool second);
        Decide(3, 8, 2f, 0.5f, 0.1f, out bool later, out bool earlier);
        Check("and it is the one who took hold first", first && !second && !later && earlier);
    }

    // ---------- On a Seaglide ----------

    private static void Rope()
    {
        Check("brushing a rock doesn't tear you off a Seaglide", !GlideTow.IsHeldBack(0.3f, 0.9f) && !GlideTow.IsHeldBack(3f, 1.2f)
            && !GlideTow.IsHeldBack(0.5f, 2.5f));
        Check("one that keeps you back does", GlideTow.IsHeldBack(0.9f, 1.8f));
        // Letting go at full speed: no harder than the coasting of HangRules.
        Vector3 speed = Vector3.forward * 14.6f;
        float hardest = 0f, time = 0f;
        while (!HangRules.HasCoasted(2.5f, speed.magnitude) && time < 5f)
        {
            float drag = HangRules.CoastDrag(2.5f, speed.magnitude);
            hardest = Mathf.Max(hardest, drag * speed.magnitude);
            speed *= 1f - drag * 0.01f;
            time += 0.01f;
        }
        Check("after letting go you coast to a stop", hardest < HangRules.Coast + 0.1f && time > 1f && time < 4f, $"{hardest:0.0} m/s2 for {time:0.0} s");
    }

    // ---------- Messages ----------

    private static void Messages()
    {
        bool fine = true;
        foreach (ushort to in new ushort[] { 0, 1, 700, ushort.MaxValue })
        {
            foreach (float age in new[] { 0f, 0.34f, 7.7f, 25.5f, 9999f })
            {
                float number = FriendHoldRules.PackWho(to, age);
                fine &= FriendHoldRules.UnpackWho(number, out ushort who, out float old) && who == to && old <= age + 1e-3f
                    && (age > 25.5f || age - old < 0.11f);
            }
        }
        Check("whom it is for and since when comes back whole", fine);
        Check("nonsense is no message", !FriendHoldRules.UnpackWho(-3f, out _, out _) && !FriendHoldRules.UnpackWho(1e9f, out _, out _)
            && !FriendHoldRules.UnpackWho(1.5f, out _, out _) && !FriendHoldRules.UnpackWho(float.NaN, out _, out _));
        byte left = FriendHoldRules.PackHold(true, false), right = FriendHoldRules.PackHold(false, true);
        Check("which hand, and who leads", FriendHoldRules.KindOf(left) == FriendHoldRules.Hold && FriendHoldRules.IsLeft(left) && !FriendHoldRules.SaysLeads(left)
            && FriendHoldRules.KindOf(right) == FriendHoldRules.Hold && !FriendHoldRules.IsLeft(right) && FriendHoldRules.SaysLeads(right));
        bool answers = true;
        foreach (FriendAnswer answer in new[] { FriendAnswer.Follows, FriendAnswer.Stays, FriendAnswer.Freed, FriendAnswer.Stuck, FriendAnswer.Off })
        {
            byte data = FriendHoldRules.PackAnswer(answer);
            answers &= FriendHoldRules.KindOf(data) == FriendHoldRules.Answer && FriendHoldRules.AnswerOf(data) == answer;
        }
        Check("every answer comes back as itself", answers);
    }

    private static bool Near(float a, float b, float off) => Mathf.Abs(a - b) <= off;
}
