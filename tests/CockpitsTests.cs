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

/// <summary>Hands on the Seamoth's handles, the buttons in the two cockpits, and fists of steel.</summary>
internal static class CockpitsTests
{
    private const float Frame = 1f / 72f;

    public static void Run()
    {
        Sums();
        Steady();
        Turning();
        Nose();
        Driving();
        TwoHands();
        Triggers();
        PullsNearAHandle();
        Looking();
        Torpedoes();
        Layout();
        Fists();
        Rewrites();
    }

    // ---------- The handles ----------

    /// <summary>A hand's place in metres, and how far it is turned right, tilted right and tipped up, in degrees.</summary>
    private struct Pose
    {
        public Vector3 Place;
        public float Yaw, Roll, Up;
    }

    /// <summary>A Seamoth that turns the way the game's does: how hard a full stick pulls, and how the water brakes it.</summary>
    private sealed class Flight
    {
        private const float Pull = 202.5f * 8.5f * 0.0045f, Brake = 4f;

        public readonly StickSteering Hands = new();
        public Vector2 Heading, Speed; // Degrees, and degrees a second. To the right and up.
        public float Time;
        public bool RightRests; // It does something else, such as choosing a module.

        public void Take(int hand, Pose pose) => Hands.Take(hand, At(hand, pose), Turn(pose));

        public void Fly(float seconds, Func<float, Pose> left, Func<float, Pose> right)
        {
            for (float end = Time + seconds; Time < end; Time += Frame)
            {
                if (left != null) Hands.Move(0, At(0, left(Time)), Turn(left(Time)), false, Frame);
                if (right != null) Hands.Move(1, At(1, right(Time)), Turn(right(Time)), RightRests, Frame);
                Hands.Step(Frame);
                Speed = (Speed + Hands.Look * (Pull * Mathf.Rad2Deg * Frame)) * (1f - Brake * Frame);
                Heading += Speed * Frame;
            }
        }

        private static Vector3 At(int hand, Pose pose) => new Vector3(hand == 0 ? -0.28f : 0.28f, -0.25f, 0.36f) + pose.Place;

        private static Quaternion Turn(Pose pose) =>
            Around(Vector3.up, pose.Yaw) * Around(Vector3.forward, -pose.Roll) * Around(Vector3.right, -pose.Up) * Around(new Vector3(0.6f, 0.8f, 0f), 70f);
    }

    private static Quaternion Around(Vector3 axis, float degrees)
    {
        double half = degrees * Math.PI / 360;
        float sin = (float)Math.Sin(half);
        return new Quaternion(axis.x * sin, axis.y * sin, axis.z * sin, (float)Math.Cos(half));
    }

    /// <summary>A forearm that swings to the side on a resting elbow, 27 cm from the palm.</summary>
    private static Pose Swing(float degrees) =>
        new() { Place = new Vector3(0.27f * (float)Math.Sin(degrees * Math.PI / 180), 0f, 0.27f * ((float)Math.Cos(degrees * Math.PI / 180) - 1f)), Yaw = degrees };

    /// <summary>One that is raised on a resting elbow.</summary>
    private static Pose Raise(float degrees) =>
        new() { Place = new Vector3(0f, 0.27f * (float)Math.Sin(degrees * Math.PI / 180), 0f), Up = degrees };

    private static Flight Holding(params int[] hands)
    {
        var flight = new Flight();
        foreach (int hand in hands) flight.Take(hand, default);
        return flight;
    }

    private static float Over(float time, float seconds) => Mathf.Clamp01(time / seconds);

    private static void Sums()
    {
        Vector3 turned = StickSteering.Degrees(Around(Vector3.up, 30f));
        Quaternion q = Around(Vector3.right, -20f);
        Check("handles: a turn comes out in degrees, also when it is written the long way round", (turned - new Vector3(0f, 30f, 0f)).magnitude < 0.01f
            && (StickSteering.Degrees(new Quaternion(-q.x, -q.y, -q.z, -q.w)) - new Vector3(-20f, 0f, 0f)).magnitude < 0.01f
            && StickSteering.Degrees(Quaternion.identity) == Vector3.zero, turned.ToString("F2"));
        Check("handles: nothing happens near the middle, then it starts gently and grows", StickSteering.Curve(0.13f) == 0f && StickSteering.Curve(-0.13f) == 0f
            && StickSteering.Curve(0.2f) is > 0f and < 0.05f && StickSteering.Curve(-1f) == -StickSteering.Curve(1f) && StickSteering.Curve(5f) == StickSteering.Curve(1f));
        float was = 0f;
        bool grows = true;
        for (float push = 0f; push < 1f; push += 0.01f)
        {
            grows &= StickSteering.Curve(push) >= was && StickSteering.Curve(push) - was < 0.03f;
            was = StickSteering.Curve(push);
        }
        Check("handles: it never jumps on the way", grows);
        Check("handles: what something else explains doesn't count", StickSteering.Beyond(5f, 3f) == 2f && StickSteering.Beyond(-5f, -3f) == -2f
            && StickSteering.Beyond(2f, 3f) == 0f && StickSteering.Beyond(5f, -3f) == 5f && StickSteering.Beyond(5f, 0f) == 5f);
        Check("handles: hands that agree don't add up, and hands that disagree cancel", StickSteering.Both(0.5f, 0.3f) == 0.5f
            && StickSteering.Both(-0.3f, -0.5f) == -0.5f && StickSteering.Both(0.5f, -0.5f) == 0f && StickSteering.Both(0f, 0.4f) == 0.4f);
    }

    private static void Steady()
    {
        // Half a minute of a hand in mid-air: noise, a tremor of ten a second, and an arm that slowly wanders off.
        float worst = 0f, worstWander = 0f;
        for (int seed = 1; seed <= 6; seed++)
        {
            foreach (bool wanders in new[] { false, true })
            {
                var random = new System.Random(seed);
                float Noise(float size) => (float)((random.NextDouble() + random.NextDouble() + random.NextDouble() - 1.5) * 1.6 * size);
                Vector3 off = Vector3.zero;
                Flight flight = Holding(0);
                bool drove = false;
                flight.Fly(30f, time =>
                {
                    if (wanders) off += new Vector3(Noise(0.00025f), Noise(0.00025f), Noise(0.00025f));
                    drove |= flight.Hands.Ahead != 0f || flight.Hands.Up != 0f;
                    float tremor = (float)Math.Sin(60 * time);
                    return new Pose
                    {
                        Place = off + new Vector3(Noise(0.002f) + 0.001f * tremor, Noise(0.002f), Noise(0.002f)),
                        Yaw = Noise(0.5f) + 0.4f * tremor, Roll = Noise(0.5f), Up = Noise(0.5f) - 0.4f * tremor,
                    };
                }, null);
                float moved = drove ? 999f : flight.Heading.magnitude;
                if (wanders) worstWander = Mathf.Max(worstWander, moved);
                else worst = Mathf.Max(worst, moved);
            }
        }
        Check("handles: a trembling hand flies straight for half a minute", worst < 0.5f, $"{worst:F2} degrees");
        Check("handles: also when the arm slowly sinks", worstWander < 5f, $"{worstWander:F2} degrees");
    }

    private static void Turning()
    {
        Flight flight = Holding(1);
        float quarter = 0f;
        for (int i = 0; i < 30 && flight.Heading.x < 90f; i++)
        {
            flight.Fly(0.05f, null, time => Swing(14f * Over(time, 0.25f)));
            quarter = flight.Time;
        }
        Check("handles: a quarter turn takes about a second and a small swing of the forearm", quarter is > 0.8f and < 1.35f, $"{quarter:F2} s");
        Check("handles: turning like that doesn't drive, dive or lift the nose", flight.Hands.Ahead == 0f && flight.Hands.Up == 0f && Math.Abs(flight.Heading.y) < 0.5f);
        flight.Fly(0.25f, null, time => Swing(14f * (1f - Over(time - quarter, 0.25f))));
        float straight = flight.Heading.x;
        flight.Fly(1.5f, null, _ => default);
        Check("handles: back in the middle it stops turning", Math.Abs(flight.Speed.x) < 0.5f && flight.Hands.Look == Vector2.zero, $"{flight.Heading.x - straight:F0} degrees more");

        Flight little = Holding(1), wrist = Holding(1), left = Holding(0);
        little.Fly(2f, null, time => Swing(6f * Over(time, 0.2f)));
        wrist.Fly(2f, null, time => new Pose { Roll = 30f * Over(time, 0.2f) });
        left.Fly(2f, time => Swing(-14f * Over(time, 0.2f)), null);
        Check("handles: a small swing only turns a little", little.Speed.x is > 5f and < 40f, $"{little.Speed.x:F0} degrees a second");
        Check("handles: tilting only the fist turns as well", wrist.Speed.x is > 45f and < 110f, $"{wrist.Speed.x:F0} degrees a second");
        Check("handles: the other hand turns to the other side", left.Speed.x < -90f, $"{left.Speed.x:F0} degrees a second");

        Flight jump = Holding(1);
        jump.Fly(0.5f, null, _ => default);
        jump.Fly(1f, null, _ => new Pose { Place = new Vector3(0.2f, 0.1f, 0.1f), Yaw = 40f });
        Check("handles: a view that is turned to the front doesn't steer", jump.Heading == Vector2.zero && jump.Hands.Ahead == 0f && jump.Hands.Up == 0f);
    }

    private static void Nose()
    {
        Flight up = Holding(1), down = Holding(0);
        up.Fly(2f, null, time => new Pose { Up = 15f * Over(time, 0.2f) });
        down.Fly(2f, time => new Pose { Up = -15f * Over(time, 0.2f) }, null);
        Check("handles: tipping the fist lifts or lowers the nose, and nothing else", up.Speed.y is > 35f and < 90f && down.Speed.y is < -35f and > -90f
            && up.Heading.x == 0f && up.Hands.Up == 0f, $"{up.Speed.y:F0} and {down.Speed.y:F0} degrees a second");
        Flight lift = Holding(1);
        lift.Fly(2f, null, time => Raise(14f * Over(time, 0.3f)));
        Check("handles: a hand that is raised rises, with the nose about level", lift.Hands.Up == 1f && Math.Abs(lift.Speed.y) < 12f, $"{lift.Speed.y:F0} degrees a second");
    }

    private static void Driving()
    {
        static Pose Push(float metres) => new() { Place = new Vector3(0f, 0f, metres) };
        Flight flight = Holding(1);
        flight.Fly(0.3f, null, time => Push(0.04f * Over(time, 0.2f)));
        bool early = flight.Hands.Ahead != 0f;
        flight.Fly(0.3f, null, _ => Push(0.06f));
        bool goes = flight.Hands.Ahead == 1f;
        flight.Fly(5f, null, _ => Push(0.04f));
        bool stays = flight.Hands.Ahead == 1f;
        flight.Fly(0.3f, null, _ => Push(0.02f));
        Check("handles: pushing drives, and stops only near the middle", !early && goes && stays && flight.Hands.Ahead == 0f);
        Flight back = Holding(0);
        back.Fly(0.5f, time => new Pose { Place = new Vector3(0f, -0.07f * Over(time, 0.2f), -0.07f * Over(time, 0.2f)) }, null);
        Check("handles: pulled back and down goes back and down", back.Hands.Ahead == -1f && back.Hands.Up == -1f);
        back.Hands.LetGo(0);
        back.Fly(0.6f, null, null);
        Check("handles: letting go stops everything", back.Hands.Ahead == 0f && back.Hands.Up == 0f && back.Hands.Look == Vector2.zero);
        Flight starts = Holding(1);
        starts.Hands.Move(1, new Vector3(0.28f, -0.25f, 0.43f), Quaternion.identity, false, 0.05f);
        bool first = starts.Hands.Step(Frame), second = starts.Hands.Step(Frame);
        Check("handles: the hand feels it start once", first && !second);
    }

    private static void TwoHands()
    {
        Flight flight = Holding(0);
        flight.Fly(1f, time => Swing(12f * Over(time, 0.2f)), null);
        float before = flight.Speed.x;
        flight.Take(1, default);
        flight.Fly(1f, _ => Swing(12f), _ => default);
        Check("handles: a second hand changes nothing by taking hold", Math.Abs(flight.Speed.x - before) < 12f, $"{before:F0} to {flight.Speed.x:F0}");
        flight.Hands.LetGo(1);
        flight.Fly(1f, _ => Swing(12f), null);
        Check("handles: when one hand lets go, the other keeps steering", flight.Speed.x > 60f && flight.Hands.Holds(0) && !flight.Hands.Holds(1));

        // The right hand chooses in the wheel of modules, and stays where it was led.
        static Pose Chooses(float time) => new()
        {
            Place = new Vector3(0.08f * (float)Math.Sin(5 * time), 0.08f * (1f - (float)Math.Cos(5 * time)), 0.06f),
            Yaw = 25f * (float)Math.Sin(3 * time), Up = 20f,
        };
        Flight alone = Holding(0), chooses = Holding(0, 1);
        alone.Fly(1.5f, _ => Swing(-12f), null);
        chooses.RightRests = true;
        bool drove = false;
        chooses.Fly(1.5f, _ => Swing(-12f), time =>
        {
            drove |= chooses.Hands.Ahead != 0f || chooses.Hands.Up != 0f;
            return Chooses(time);
        });
        Check("handles: a hand that chooses a module doesn't steer meanwhile, but the other one does", !drove && alone.Heading.x < -60f
            && (chooses.Heading - alone.Heading).magnitude < 0.01f, $"{alone.Heading.x:F0} and {chooses.Heading.x:F0} degrees");
        chooses.RightRests = false;
        float last = chooses.Time, speed = chooses.Speed.x;
        chooses.Fly(1f, _ => Swing(-12f), _ => Chooses(last));
        Check("handles: and it steers from where it is afterwards", Math.Abs(chooses.Speed.x - speed) < 5f
            && chooses.Hands.Ahead == 0f && chooses.Hands.Up == 0f, $"{speed:F0} to {chooses.Speed.x:F0}");

        // Like the wheel of a car: the left hand goes up while the right one goes down.
        static Pose Wheel(int hand, float degrees)
        {
            float a = (float)(degrees * Math.PI / 180), side = hand == 0 ? -0.26f : 0.26f;
            return new Pose { Place = new Vector3(side * ((float)Math.Cos(a) - 1f), -side * (float)Math.Sin(a), 0f), Roll = degrees };
        }
        Flight wheel = Holding(0, 1), one = Holding(1);
        wheel.Fly(2f, time => Wheel(0, 30f * Over(time, 0.3f)), time => Wheel(1, 30f * Over(time, 0.3f)));
        one.Fly(2f, null, time => Wheel(1, 30f * Over(time, 0.3f)));
        Check("handles: turned like a wheel it turns, with both hands or one, and doesn't sink", wheel.Speed.x > 45f && one.Speed.x > 45f
            && wheel.Hands.Up == 0f && one.Hands.Up == 0f && Math.Abs(one.Speed.y) < 5f, $"{wheel.Speed.x:F0} and {one.Speed.x:F0} degrees a second");
    }

    // ---------- The buttons ----------

    private static void Triggers()
    {
        var trigger = new PointedTrigger();
        bool rests = !trigger.Step(false, true) && !trigger.Hides(false, true);
        bool hiddenFirst = trigger.Hides(true, true); // The game may ask before our own step.
        bool presses = trigger.Step(true, true), once = !trigger.Step(true, true);
        bool held = trigger.Hides(true, false) && !trigger.Step(true, false) && trigger.Hides(true, false);
        bool goingUp = trigger.Hides(false, false);
        trigger.Step(false, false);
        bool upLate = trigger.Hides(false, false);
        trigger.Step(false, false);
        Check("cockpit: a trigger on a button presses it once, and the game hears nothing until it is up again",
            rests && hiddenFirst && presses && once && held && goingUp && upLate && !trigger.Hides(false, false));
        bool plain = !trigger.Hides(true, false) && !trigger.Step(true, false) && !trigger.Hides(true, false);
        Check("cockpit: a trigger pulled beside a button stays the game's, also when the laser slides over one", plain
            && !trigger.Step(true, true) && !trigger.Hides(true, true) && !trigger.Hides(false, true));

        // The game asks first, and in our step of the same frame the laser is somewhere else already.
        PointedTrigger slidOn = new(), slidOff = new();
        Check("cockpit: a pull while the laser slides on or off a button does one thing, not both",
            !slidOn.Hides(true, false) && !slidOn.Step(true, true) && !slidOn.Hides(true, true)
            && slidOff.Hides(true, true) && slidOff.Step(true, false) && slidOff.Hides(true, false));
    }

    /// <summary>A whole pull, as the game and the buttons get it.</summary>
    private static string Pull(bool fist, bool atHandle, bool pointed, float seconds)
    {
        var trigger = new CockpitTrigger();
        var story = new List<string>();
        float now = 5f;
        bool was = false;
        for (int i = 0; i < 80; i++, now += Frame)
        {
            bool down = i >= 5 && i < 5 + seconds / Frame;
            // The game asks before our step.
            if (down != was && !trigger.Hides(down, pointed)) story.Add(down ? "down" : "up");
            CockpitTrigger.Does does = trigger.Step(down, fist, atHandle, pointed, now);
            if (does != CockpitTrigger.Does.Nothing) story.Add(does.ToString());
            was = down;
        }
        return string.Join(" ", story);
    }

    private static void PullsNearAHandle()
    {
        string plain = Pull(false, false, false, 0.4f), waits = Pull(false, true, false, 0.4f), tap = Pull(false, true, false, 0.08f);
        Check("cockpit: a pull goes to the game, near a handle a little later", plain == "down up" && waits == "GoesDown up"
            && tap == "GoesDown GoesUp", $"{plain}, {waits}, {tap}");
        string button = Pull(false, false, true, 0.4f), beside = Pull(false, true, true, 0.4f), quick = Pull(false, true, true, 0.08f);
        Check("cockpit: one that presses a button does nothing else, also with that hand beside a handle",
            button == "PressesButton" && beside == "PressesButton" && quick == "PressesButton", $"{button}, {beside}, {quick}");
        string fist = Pull(true, false, false, 0.4f), both = Pull(true, false, true, 0.4f);
        Check("cockpit: a fist that closes around a handle does neither", fist == string.Empty && both == string.Empty, $"'{fist}' '{both}'");
    }

    private static void Looking()
    {
        float within = (float)AccessTools.Field(typeof(CockpitButtons), "_looks").GetValue(null);
        Vector3 moth = (CockpitLayout.SeamothRight - CockpitLayout.SeamothEyes).normalized;
        Vector3 suit = (CockpitLayout.PrawnRight - CockpitLayout.PrawnEyes).normalized;
        static Vector3 Down(float degrees) => new(0f, -(float)Math.Sin(degrees * Math.PI / 180), (float)Math.Cos(degrees * Math.PI / 180));
        Check("cockpit: the laser presses nothing while you look ahead, or down at what the arms do",
            !CockpitLayout.LooksAt(Vector3.forward, moth, within) && !CockpitLayout.LooksAt(Vector3.forward, suit, within) && !CockpitLayout.LooksAt(Down(45f), suit, within));
        // Nobody turns the head all the way: the eyes do the rest.
        Check("cockpit: a glance is enough", CockpitLayout.LooksAt(Vector3.Lerp(Vector3.forward, moth, 0.5f).normalized, moth, within)
            && CockpitLayout.LooksAt(Vector3.Lerp(Down(45f), suit, 0.5f).normalized, suit, within) && CockpitLayout.LooksAt(suit, suit, within));
    }

    private static void Torpedoes()
    {
        string[] kinds = { "gas", "whirl", "third" };
        string Order(string[] list) => string.Join(",", list);
        var loaded = new HashSet<string> { "gas", "third" };
        string[] once = TorpedoChoice.Turned(kinds, loaded.Contains), twice = TorpedoChoice.Turned(once, loaded.Contains);
        Check("torpedo choice: the next loaded kind comes first, and all kinds stay on the list", Order(once) == "third,gas,whirl" && Order(twice) == "gas,whirl,third"
            && Order(kinds) == "gas,whirl,third", Order(once));
        loaded.Remove("gas");
        Check("torpedo choice: with one kind, or none, nothing changes", ReferenceEquals(TorpedoChoice.Turned(kinds, loaded.Contains), kinds)
            && ReferenceEquals(TorpedoChoice.Turned(kinds, _ => false), kinds) && TorpedoChoice.Turned(new string[0], _ => true).Length == 0);
        Check("torpedo choice: both arms and the Seamoth's tubes go by that list", UsesList("SeaMoth", "OnUpgradeModuleUse") && UsesList("ExosuitTorpedoArm", "TryShoot"));
    }

    private static bool UsesList(string type, string method) =>
        PatchProcessor.GetOriginalInstructions(InGame(type, method)).Any(i => Equals(i.operand, typeof(Vehicle).GetField(nameof(Vehicle.torpedoTypes))));

    private static void Layout()
    {
        HelmPadLayout.Spot[] spots = CockpitLayout.Spots;
        bool apart = true;
        for (int i = 0; i < spots.Length; i++)
        {
            for (int k = 0; k < i; k++)
            {
                apart &= Math.Abs(spots[i].X - spots[k].X) >= (spots[i].Width + spots[k].Width) / 2f + 10f
                         || Math.Abs(spots[i].Y - spots[k].Y) >= (spots[i].Height + spots[k].Height) / 2f + 10f;
            }
        }
        Check("cockpit: a button for each of the Seamoth's modules, and none touches another", spots.Length == 4 && apart);
        Check("cockpit: every button is wide enough for a finger", spots.All(s => s.Width * HelmPadLayout.UnitSize >= 0.045f && s.Height * HelmPadLayout.UnitSize >= 0.045f));
        // Where the driver's palms are on the handles, measured on the game's model.
        var palm = new Vector3(-0.277f, -0.249f, 0.363f);
        float half = 150f * HelmPadLayout.UnitSize;
        Check("cockpit: the buttons are well away from hands on the handles", (CockpitLayout.SeamothLeft - palm).magnitude - half > 0.15f);
        static float Below(Vector3 panel, Vector3 eyes) =>
            (float)(Math.Atan2(eyes.y - panel.y, new Vector2(panel.x - eyes.x, panel.z - eyes.z).magnitude) * 180 / Math.PI);
        Check("cockpit: they are within reach and below where you look out", (CockpitLayout.SeamothLeft - CockpitLayout.SeamothEyes).magnitude < 0.75f
            && (CockpitLayout.PrawnLeft - CockpitLayout.PrawnEyes).magnitude < 0.75f && Below(CockpitLayout.SeamothLeft, CockpitLayout.SeamothEyes) > 25f
            && Below(CockpitLayout.PrawnLeft, CockpitLayout.PrawnEyes) > 45f);
        Check("cockpit: left and right mirror each other", Mirrors(CockpitLayout.SeamothLeft, CockpitLayout.SeamothRight)
            && Mirrors(CockpitLayout.PrawnLeft, CockpitLayout.PrawnRight));
    }

    private static bool Mirrors(Vector3 left, Vector3 right) => left.x == -right.x && left.y == right.y && left.z == right.z;

    // ---------- Fists ----------

    private static void Fists()
    {
        float crossed = FistContact.Apart(new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 0.3f, -1f), new Vector3(0f, 0.3f, 1f), out Vector3 between);
        float ends = FistContact.Apart(Vector3.zero, new Vector3(0f, 0f, 2f), new Vector3(0f, 0f, 5f), new Vector3(0f, 0f, 2.5f), out Vector3 middle);
        float side = FistContact.Apart(Vector3.zero, new Vector3(0f, 0f, 2f), new Vector3(1f, 0f, 0f), new Vector3(1f, 0f, 2f), out _);
        Check("fists: how far two arms are apart, crossed, end to end and side by side", Math.Abs(crossed - 0.3f) < 0.001f && (between - new Vector3(0f, 0.15f, 0f)).magnitude < 0.001f
            && Math.Abs(ends - 0.5f) < 0.001f && (middle - new Vector3(0f, 0f, 2.25f)).magnitude < 0.001f && Math.Abs(side - 1f) < 0.001f,
            $"{crossed:F2} {ends:F2} {side:F2}");

        // Every try against points all along both arms.
        var random = new System.Random(5);
        Vector3 Any() => new((float)random.NextDouble() * 4f - 2f, (float)random.NextDouble() * 4f - 2f, (float)random.NextDouble() * 4f - 2f);
        float worst = 0f;
        for (int i = 0; i < 200; i++)
        {
            Vector3 a = Any(), b = Any(), c = Any(), d = Any();
            float nearest = float.MaxValue;
            for (int s = 0; s <= 40; s++)
            {
                for (int t = 0; t <= 40; t++)
                {
                    nearest = Mathf.Min(nearest, (Vector3.Lerp(a, b, s / 40f) - Vector3.Lerp(c, d, t / 40f)).magnitude);
                }
            }
            worst = Mathf.Max(worst, Math.Abs(FistContact.Apart(a, b, c, d, out _) - nearest));
        }
        Check("fists: that is right for arms in any position", worst < 0.08f, $"{worst:F3} m off");

        int Meets(FistContact contact, float from, float to, float speed, ref float now)
        {
            int count = 0;
            for (float at = from; speed > 0f ? at > to : at < to; at -= speed * Frame, now += Frame)
            {
                if (contact.Step(now, at)) count++;
            }
            return count;
        }
        float time = 10f;
        var fists = new FistContact();
        int met = Meets(fists, 2f, 0.2f, 3f, ref time), rest = 0;
        for (int i = 0; i < 300; i++, time += Frame) rest += fists.Step(time, 0.3f + 0.2f * (float)Math.Sin(i)) ? 1 : 0;
        Meets(fists, 0.2f, 1.2f, -3f, ref time);
        int again = Meets(fists, 1.2f, 0.2f, 3f, ref time);
        Check("fists: arms that meet clang once, and again after they parted", met == 1 && rest == 0 && again == 1, $"{met} {rest} {again}");
        var slow = new FistContact();
        Check("fists: arms that drift together make no sound", Meets(slow, 1.2f, 0.3f, 0.15f, ref time) == 0);
        var late = new FistContact();
        Meets(late, 2f, 0.8f, 3f, ref time);
        bool told = late.Count(time);
        Check("fists: when the friend's game was first, this one doesn't count the same punch again", told && Meets(late, 0.8f, 0.2f, 3f, ref time) == 0 && !late.Count(time));
        time += 1f;
        Check("fists: the next punch counts", late.Count(time));
        var moved = new FistContact();
        moved.Step(time, 9f);
        Check("fists: a suit that appears arm in arm with yours hasn't hit it", !moved.Step(time + Frame, 0.3f) && !moved.Step(time + 2 * Frame, 0.3f)
            && !new FistContact().Step(time, 0.3f));
    }

    private static MethodInfo InGame(string type, string method) => AccessTools.Method(typeof(Vehicle).Assembly.GetType(type), method);

    private static void Rewrites()
    {
        MethodInfo hurt = AccessTools.Method(typeof(LiveMixin), nameof(LiveMixin.TakeDamage)), ours = AccessTools.Method(typeof(SteelFist), nameof(SteelFist.Hurt));
        foreach (string arm in new[] { "ExosuitClawArm", "ExosuitDrillArm" })
        {
            List<CodeInstruction> code = PatchProcessor.GetOriginalInstructions(InGame(arm, "OnHit"));
            int length = code.Count, at = code.FindIndex(i => Equals(i.operand, hurt)), labels = code[at].labels.Count;
            List<CodeInstruction> changed = SteelFist.OnHit_Transpiler(code).ToList();
            Check($"fists: what the {arm} hits goes by HundoBuddy", changed.Count == length && changed[at].opcode == OpCodes.Call && Equals(changed[at].operand, ours)
                && changed[at].labels.Count == labels && !changed.Any(i => Equals(i.operand, hurt)));
        }
        Check("fists: with the same values in the same order", ours.IsStatic && ours.ReturnType == hurt.ReturnType
            && ours.GetParameters().Select(p => p.ParameterType).SequenceEqual(new[] { typeof(LiveMixin) }.Concat(hurt.GetParameters().Select(p => p.ParameterType))));
        var other = new List<CodeInstruction> { new(OpCodes.Ldc_I4_0), new(OpCodes.Ret) };
        Check("fists: a game that works differently is left alone", SteelFist.OnHit_Transpiler(other.ToList()).SequenceEqual(other));
    }
}
