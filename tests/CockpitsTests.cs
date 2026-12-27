using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using HundoBuddy;
using HundoBuddy.Art;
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
        Grips();
        Torpedoes();
        Layout();
        Boxes();
        Keys();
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
        static float Within(string name) => (float)AccessTools.Field(typeof(CockpitButtons), name).GetValue(null);
        float within = Within("_looks"), suitWithin = Within("_looksInSuit");
        Vector3 moth = (CockpitLayout.SeamothRight - CockpitLayout.SeamothEyes).normalized;
        Vector3 suit = (CockpitLayout.PrawnRight - CockpitLayout.PrawnEyes).normalized;
        static Vector3 Down(float degrees) => new(0f, -(float)Math.Sin(degrees * Math.PI / 180), (float)Math.Cos(degrees * Math.PI / 180));
        Check("cockpit: the laser presses nothing while you look ahead, or down at what the arms do", !CockpitLayout.LooksAt(Vector3.forward, moth, within)
            && !CockpitLayout.LooksAt(Vector3.forward, suit, suitWithin) && !CockpitLayout.LooksAt(Down(45f), suit, suitWithin));
        // An arm at work on something beside you and a little below: the laser of that hand may well cross the box.
        var beside = new Vector3(0.52f, -0.24f, 0.82f);
        Check("cockpit: nor while you look at what an arm does beside you", !CockpitLayout.LooksAt(beside.normalized, suit, suitWithin));
        // Nobody turns the head all the way: the eyes do the rest.
        Check("cockpit: a glance is enough", CockpitLayout.LooksAt(Vector3.Lerp(Vector3.forward, moth, 0.5f).normalized, moth, within)
            && CockpitLayout.LooksAt(Vector3.Lerp(Down(45f), suit, 0.5f).normalized, suit, suitWithin) && CockpitLayout.LooksAt(suit, suit, suitWithin));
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

    // ---------- The grips on the yoke ----------

    private static void Grips()
    {
        // Where the game itself puts the driver's wrists, in the axes of the yoke. Its own hands close around the rim there.
        (bool IsLeft, Vector3 Wrist, Quaternion Turn)[] own =
        {
            (true, new Vector3(-0.265f, -0.070f, -0.067f), FromSeamoth(new Quaternion(-0.4082f, 0.4228f, 0.4828f, 0.6492f))),
            (false, new Vector3(0.265f, -0.061f, -0.069f), FromSeamoth(new Quaternion(0.6579f, -0.5157f, 0.3972f, 0.3787f))),
        };
        foreach ((bool isLeft, Vector3 wrist, Quaternion turn) in own)
        {
            GripRules.Bar(isLeft, true).Fit(isLeft, wrist, turn, out Vector3 held, out Quaternion way);
            float moved = (held - wrist).magnitude;
            float turned = 2f * Mathf.Acos(Mathf.Clamp(Math.Abs(turn.x * way.x + turn.y * way.y + turn.z * way.z + turn.w * way.w), 0f, 1f)) * Mathf.Rad2Deg;
            Check($"grips: the {(isLeft ? "left" : "right")} hand lies on them about as the game's own hand does", moved < 0.02f && turned < 12f, $"{moved * 1000f:0} mm, {turned:0.0} degrees");
        }
        HandBar left = GripRules.Bar(true, true), right = GripRules.Bar(false, true);
        Check("grips: left and right mirror each other", Mirrors(left.Middle, right.Middle) && Mirrors(left.Way, right.Way) && Mirrors(left.Palm, right.Palm));

        // The model has to be where the hand looks for it, and as thick.
        ModelFile file = ModelFile.Read(ModelStock.Load(SeamothGrips.Model));
        ModelFile.Shape body = file.Shapes[file.Nodes.Single(node => node.Name == "Sleeve").Shape];
        foreach (HandBar bar in new[] { left, right })
        {
            float least = 1f, most = 0f;
            int count = 0;
            foreach (Vector3 place in body.Places)
            {
                Vector3 to = place - bar.Middle;
                float along = Vector3.Dot(to, bar.Way), far = (to - bar.Way * along).magnitude;
                if (Math.Abs(along) < 0.02f && far < 0.05f)
                {
                    least = Math.Min(least, far);
                    most = Math.Max(most, far);
                    count++;
                }
            }
            Check("grips: the rubber lies all around where the fist closes", count > 100 && least > 0.0185f && most < 0.0245f && Math.Abs(bar.Thick * 0.5f - 0.0202f) < 0.001f,
                $"{count} corners, {least * 1000f:0.0} to {most * 1000f:0.0} mm");
        }
        string[] wanted = { "TriggerL", "TriggerR", "RingL", "RingR", "LampLights" };
        Check("grips: the model has everything that moves or shines", wanted.Concat(Enum.GetNames(typeof(GripRules.Sign)).Select(sign => "Lamp" + sign))
            .All(name => file.Nodes.Any(node => node.Name == name)));

        Check("grips: the left lamp shows what the left trigger would do", GripRules.SignOf(TechType.SeamothSonarModule) == GripRules.Sign.Sonar
            && GripRules.SignOf(TechType.SeamothElectricalDefense) == GripRules.Sign.Shock && GripRules.SignOf(TechType.SeamothTorpedoModule) == GripRules.Sign.Torpedo
            && GripRules.SignOf(TechType.None) == GripRules.Sign.None && GripRules.SignOf(TechType.VehicleStorageModule) == GripRules.Sign.None);
        float almost = GripRules.Ready(0.99f, 1f, false), ready = GripRules.Ready(1f, 1f, false), begins = GripRules.Ready(1f, 0f, true), full = GripRules.Ready(1f, 1f, true);
        Check("grips: it is far brighter once the module is ready, and grows with the charge", ready > almost * 2f && GripRules.Ready(0f, 1f, false) < almost && begins < full && begins > almost);
        Check("grips: a dark sign can still be read", GripRules.Shine(0f, 0f).g is > 0.03f and < 0.15f && GripRules.Shine(1f, 0f).g > 0.9f);
        Check("grips: the finger goes in with the trigger", GripRules.Index(1f) > GripRules.Index(0f));
    }

    /// <summary>From the axes of a Seamoth to those of its yoke, which is tipped forward by 18 degrees.</summary>
    private static Quaternion FromSeamoth(Quaternion turn) => new Quaternion(-0.15596f, 0f, 0f, 0.98776f) * turn;

    private static bool UsesList(string type, string method) =>
        PatchProcessor.GetOriginalInstructions(InGame(type, method)).Any(i => Equals(i.operand, typeof(Vehicle).GetField(nameof(Vehicle.torpedoTypes))));

    /// <summary>A place in the vehicle, seen from the box: x right, y up, z away from the reader.</summary>
    private static Vector3 InBox(Vector3 place, Vector3 centre, Vector3 eyes)
    {
        Vector3 away = (centre - eyes).normalized, right = Vector3.Cross(Vector3.up, away).normalized;
        Vector3 to = place - centre;
        return new Vector3(Vector3.Dot(to, right), Vector3.Dot(to, Vector3.Cross(away, right)), Vector3.Dot(to, away));
    }

    /// <summary>Metres between a place in the vehicle and the box, which is 15 cm high and 5 cm deep with its mount.</summary>
    private static float Gap(Vector3 place, Vector3 centre, Vector3 eyes, float wide)
    {
        Vector3 at = InBox(place, centre, eyes);
        return new Vector3(Math.Max(0f, Math.Abs(at.x) - wide * 0.5f), Math.Max(0f, Math.Abs(at.y + 0.004f) - 0.075f), Math.Max(0f, Math.Abs(at.z - 0.026f) - 0.026f)).magnitude;
    }

    private static void Layout()
    {
        foreach (bool isSuit in new[] { false, true })
        {
            HelmPadLayout.Spot[] spots = CockpitLayout.Spots(isSuit);
            bool apart = true;
            for (int i = 0; i < spots.Length; i++)
            {
                for (int k = 0; k < i; k++)
                {
                    apart &= Math.Abs(spots[i].X - spots[k].X) >= (spots[i].Width + spots[k].Width) / 2f + 10f
                             || Math.Abs(spots[i].Y - spots[k].Y) >= (spots[i].Height + spots[k].Height) / 2f + 10f;
                }
            }
            Check($"cockpit: {(isSuit ? "two buttons on each side of the suit" : "a button for each of the Seamoth's modules")}, and none touches another", spots.Length == (isSuit ? 2 : 4) && apart);
            Check("cockpit: every button is wide enough for a finger", spots.All(s => s.Width * HelmPadLayout.UnitSize >= 0.045f && s.Height * HelmPadLayout.UnitSize >= 0.045f));
        }
        // Where the driver's palm is in the axes of the yoke, measured on the game's model. The yoke turns by up to 32 degrees.
        Vector3 moth = CockpitLayout.SeamothRight, suit = CockpitLayout.PrawnRight, palm = new(0.277f, -0.068f, -0.002f);
        float least = 1f;
        for (float turn = -32f; turn <= 32f; turn += 4f)
        {
            Vector3 at = Around(Vector3.forward, turn) * palm;
            var inside = new Vector3(at.x, -0.185f + at.y * 0.951f - at.z * 0.308f, 0.386f + at.y * 0.308f + at.z * 0.951f);
            least = Math.Min(least, Gap(inside, moth, CockpitLayout.SeamothEyes, 0.142f));
        }
        Check("cockpit: the buttons are well away from hands on the yoke, however it turns", least > 0.14f, $"{least * 1000f:0} mm");
        // How far the knob on the suit's right lever goes in the game's own animations, and where its window is.
        float lever = 1f, window = 0f;
        for (int corner = 0; corner < 8; corner++)
        {
            var knob = new Vector3(corner % 2 == 0 ? 0.147f : 0.260f, corner / 2 % 2 == 0 ? 0.959f : 1.053f, corner / 4 == 0 ? 0.577f : 0.700f);
            lever = Math.Min(lever, Gap(knob, suit, CockpitLayout.PrawnEyes, 0.082f));
            Vector3 away = (suit - CockpitLayout.PrawnEyes).normalized, right = Vector3.Cross(Vector3.up, away).normalized, up = Vector3.Cross(away, right);
            window = Math.Max(window, (suit + right * (corner % 2 == 0 ? -0.041f : 0.041f) + up * (corner / 2 % 2 == 0 ? -0.079f : 0.071f) + away * (corner / 4 == 0 ? 0f : 0.036f)).x);
        }
        Check("cockpit: the suit's box is clear of its lever and of the window", lever > 0.15f && window < 0.44f, $"{lever * 1000f:0} mm from the lever, x up to {window:0.000}");
        // The frame around its window goes through this place. The line of sight through the middle of the box has to end there.
        Vector3 frame = InBox(new Vector3(0.4445f, 0.800f, 0.9985f), suit, CockpitLayout.PrawnEyes);
        Check("cockpit: the suit's box hides the frame and not the view", frame.z > 0f && Math.Abs(frame.x) < 0.02f && Math.Abs(frame.y) < 0.04f, $"{frame.x * 1000f:0} {frame.y * 1000f:0} mm beside it");
        static float Below(Vector3 panel, Vector3 eyes) =>
            (float)(Math.Atan2(eyes.y - panel.y, new Vector2(panel.x - eyes.x, panel.z - eyes.z).magnitude) * 180 / Math.PI);
        Check("cockpit: they are within reach of the right shoulder", (moth - new Vector3(0.19f, -0.12f, -0.10f)).magnitude < 0.63f && (suit - new Vector3(0.19f, 1.12f, 0.34f)).magnitude < 0.63f);
        Check("cockpit: they are below where you look out", Below(moth, CockpitLayout.SeamothEyes) > 25f && Below(suit, CockpitLayout.PrawnEyes) > 35f);
        Check("cockpit: left and right mirror each other", Mirrors(CockpitLayout.SeamothLeft, CockpitLayout.SeamothRight)
            && Mirrors(CockpitLayout.PrawnLeft, CockpitLayout.PrawnRight));
    }

    /// <summary>The model of the box against the numbers in the code.</summary>
    private static void Boxes()
    {
        ModelFile file = ModelFile.Read(ModelStock.Load(CockpitBox.Model));
        ModelFile.Node Node(string name) => file.Nodes.Single(node => node.Name == name);
        ModelFile.Shape Shape(string name) => file.Shapes[Node(name).Shape];
        string[] signs = Enum.GetNames(typeof(BoxRules.Sign)).Skip(1).Select(sign => "Sign" + sign).ToArray();
        string[] parts = signs.Concat(new[] { "Box", "Slim", "Key", "Cover", "Guard", "Bar", "MothArm", "PrawnArm" }).ToArray();
        Check("box: the model has every part, and all of them start in the middle of the panel", parts.All(name => file.Nodes.Count(node => node.Name == name && node.Shape >= 0) == 1
            && Node(name).Place.magnitude < 0.0001f && (Node(name).Size - Vector3.one).magnitude < 0.0001f && Math.Abs(Node(name).Turn.w) > 0.99999f));
        // The arms were made for these places. Whoever moves a panel has to make the model again.
        (string Arm, Vector3 Panel, Vector3 Eyes, Vector3 Bolted)[] arms =
        {
            ("MothArm", CockpitLayout.SeamothRight, CockpitLayout.SeamothEyes, new Vector3(0.716f, -0.483f, 0.600f)),
            ("PrawnArm", CockpitLayout.PrawnRight, CockpitLayout.PrawnEyes, new Vector3(0.4445f, 0.800f, 0.9985f)),
        };
        foreach ((string arm, Vector3 panel, Vector3 eyes, Vector3 bolted) in arms)
        {
            float off = (Node(arm + "End").Place - InBox(bolted, panel, eyes)).magnitude;
            Check($"box: {arm} ends where it is bolted on", off < 0.002f, $"{off * 1000f:0.0} mm");
        }
        ModelFile.Shape key = Shape("Key");
        Vector3 low = key.Low, high = key.Low + key.Size;
        Check("box: a key stands out as far as the code says, and is as wide as its button", Math.Abs(low.z + BoxRules.Proud) < 0.0002f && Math.Abs(low.x + 0.0238f) < 0.0005f
            && Math.Abs(high.x - 0.0238f) < 0.0005f && Math.Abs(high.y - 0.0238f) < 0.0005f, $"{low.z * 1000f:0.0} mm");
        Check("box: the signs lie on the key, not in it", signs.Append("Bar").All(name => Shape(name).Low.z < low.z && Shape(name).Low.z > low.z - 0.001f
            && Shape(name).Low.x > low.x && Shape(name).Low.x + Shape(name).Size.x < high.x && Shape(name).Low.y + Shape(name).Size.y < high.y));
        foreach (bool isSuit in new[] { false, true })
        {
            ModelFile.Shape box = Shape(isSuit ? "Slim" : "Box");
            Check($"box: {(isSuit ? "the suit's" : "the Seamoth's")} goes around all its keys", CockpitLayout.Spots(isSuit).All(spot =>
                spot.X * HelmPadLayout.UnitSize + low.x > box.Low.x + 0.005f && spot.X * HelmPadLayout.UnitSize + high.x < box.Low.x + box.Size.x - 0.005f
                && spot.Y * HelmPadLayout.UnitSize + low.y > box.Low.y + 0.005f && spot.Y * HelmPadLayout.UnitSize + high.y < box.Low.y + box.Size.y - 0.005f));
        }
    }

    private static void Keys()
    {
        Check("keys: one goes in from the touch on, to its end, and no further", BoxRules.Pushed(-0.01f) == 0f && BoxRules.Pushed(-0.001f) is > 0.0005f and < 0.002f
            && BoxRules.Pushed(0f) is > 0.001f and < BoxRules.Travel && BoxRules.Pushed(0.01f) == BoxRules.Travel);
        Check("keys: a box with nothing but covers isn't shown, and with the first module it is", !BoxRules.HasKey(new[] { true, true, true, true })
            && Enumerable.Range(0, 4).All(key => BoxRules.HasKey(Enumerable.Range(0, 4).Select(place => place != key).ToArray())));
        Check("keys: a hand that reached through it holds nothing down", BoxRules.Pushed(0.1f) == 0f);
        float down = BoxRules.Follow(0f, BoxRules.Travel, Frame), up = down;
        int frames = 0;
        for (; up > 0f && frames < 100; frames++)
        {
            up = BoxRules.Follow(up, 0f, Frame);
        }
        Check("keys: down at once with the finger, and up on its spring", down == BoxRules.Travel && frames * Frame is > 0.04f and < 0.15f, $"{frames * Frame * 1000f:0} ms");
        TechType[] known =
        {
            TechType.Flashlight, TechType.BaseHatch, TechType.VehicleStorageModule, TechType.GasTorpedo, TechType.WhirlpoolTorpedo, TechType.SeamothTorpedoModule, TechType.SeamothSonarModule,
            TechType.SeamothElectricalDefense, TechType.VehicleHullModule1, TechType.VehicleHullModule2, TechType.VehicleHullModule3, TechType.SeamothSolarCharge, TechType.VehiclePowerUpgradeModule,
            TechType.VehicleArmorPlating,
        };
        Check("keys: every module of the game has a sign and a word that fits", known.All(type => BoxRules.SignOf(type, out string word) != BoxRules.Sign.None && word.Length is > 2 and < 8));
        Check("keys: one from another mod has the game's picture instead", BoxRules.SignOf(TechType.Titanium, out string none) == BoxRules.Sign.None && none.Length == 0);
        static float Bright(Color colour) => Math.Max(colour.r, Math.Max(colour.g, colour.b));
        Color on = BoxRules.Shine(BoxRules.Sign.Lights, true, 1f, false), ready = BoxRules.Shine(BoxRules.Sign.Lights, false, 1f, false), dead = BoxRules.Shine(BoxRules.Sign.Lights, false, 0.3f, false);
        Check("keys: on, ready and useless can be told apart, and all can be read", Bright(on) > Bright(ready) * 1.3f && Bright(ready) > Bright(dead) * 2f && Bright(dead) > 0.12f && on.g > on.r * 2f);
        Check("keys: the little light is only on with the thing itself", BoxRules.Bar(true, 1f).g > 0.9f && BoxRules.Bar(false, 1f) == Color.black);
        Color leave = BoxRules.Shine(BoxRules.Sign.GetOut, false, 1f, false);
        Check("keys: getting out has a colour of its own", leave.r > leave.g * 2f && leave.g > leave.b);
        Check("keys: one that works brightens under your finger, others don't", Bright(BoxRules.Shine(BoxRules.Sign.Lights, false, 1f, true)) > Bright(ready) * 1.1f
            && BoxRules.Shine(BoxRules.Sign.Lights, false, 0.3f, true) == dead);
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
