using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using HundoBuddy.Art;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of the vehicles on the hull can be tried without the game.</summary>
internal static class HullDockTests
{
    public static void Run()
    {
        Places();
        WayIn();
        Held();
        WayOut();
        Order();
        Joining();
        News();
        Memory();
        AtTheHelm();
        Afterwards();
        Depth();
        Looks();
    }

    // ---------- Where ----------

    // The solid parts of both vehicles, as balls in their own axes: middle and radius.
    private static readonly Vector4[] Moth =
    {
        new(0f, -0.18f, 0.31f, 0.99f), new(0f, -0.13f, -0.93f, 0.72f), new(1.07f, -0.58f, -0.44f, 0.32f), new(1.07f, -0.58f, 1.71f, 0.32f),
        new(-1.07f, -0.58f, -0.44f, 0.32f), new(-1.07f, -0.58f, 1.71f, 0.32f),
    };
    private static readonly Vector4[] Suit = { new(0f, 1.01f, -0.15f, 0.96f), new(0f, -1.77f, 0f, 0.65f), new(0f, -0.9f, 0f, 0.65f), new(0f, 0.04f, 0f, 0.65f) };

    private static void Places()
    {
        float doors = 99f, apart = 99f, lowest = 0f;
        for (int place = 0; place < HullPlaces.Count; place++)
        {
            foreach (bool suit in new[] { false, true })
            {
                Vector3 at = HullPlaces.At(place, suit);
                foreach (Vector4 ball in suit ? Suit : Moth)
                {
                    Vector3 middle = at + new Vector3(-ball.x, ball.y, -ball.z); // It faces the bow.
                    doors = Mathf.Min(doors, (middle - new Vector3(-0.07f, -9.13f, -7f)).magnitude - 10.64f - ball.w);
                }
                lowest = Mathf.Min(lowest, at.y - (suit ? 2.45f : 1.25f));
                for (int other = 0; other < place; other++)
                {
                    apart = Mathf.Min(apart, (at - HullPlaces.At(other, suit)).magnitude);
                }
            }
        }
        Check("park: every place is well outside what opens the bay doors", doors > 1.5f, doors.ToString("F2"));
        Check("park: nothing hangs lower than the keel", lowest > -7f, lowest.ToString("F2"));
        Check("park: the places are far enough apart", apart > 9f, apart.ToString("F1"));
        Check("park: left is the pilot's left", HullPlaces.At(0, false).x > 5f && HullPlaces.At(1, false).x < -5f
            && HullPlaces.Name(0) == "front left" && HullPlaces.Name(3) == "back right");

        Vector3 slot = HullPlaces.At(1, false), exit = HullPlaces.Exit(1, false);
        Check("park: it is found at its place and all the way out", HullPlaces.Miss(slot, 1, false) == 0f && HullPlaces.Miss(exit, 1, false) == 0f
            && HullPlaces.Miss(exit + new Vector3(-2f, 0f, 0f), 1, false) < 0.01f);
        Check("park: not from above the wing, from behind or from far out", HullPlaces.Miss(new Vector3(-8f, 1.2f, -18.4f), 1, false) > HullPlaces.Reach
            && HullPlaces.Miss(slot + new Vector3(0f, 0f, 3f), 1, false) > HullPlaces.Reach
            && HullPlaces.Miss(exit + new Vector3(-5f, 0f, 0f), 1, false) > HullPlaces.Reach);
        Check("park: a Prawn Suit that stands next to a ship on the sea floor is found, too",
            HullPlaces.Miss(new Vector3(7f, -7f + 2.45f, -18.4f), 0, true) < HullPlaces.Reach);
    }

    private static void WayIn()
    {
        var random = new System.Random(5);
        float highest = -9f, ends = 0f, starts = 0f;
        for (int i = 0; i < 4000; i++)
        {
            int place = i % HullPlaces.Count;
            bool suit = i / 4 % 2 == 0;
            Vector3 to = HullPlaces.At(place, suit);
            float side = HullPlaces.Side(place), roof = suit ? 2.6f : 1.1f, wide = 1.95f, wing = HullPlaces.IsBack(place) ? 3.7f : 6.4f;
            var from = new Vector3(to.x + side * (float)(random.NextDouble() * 6.5 - 0.3), to.y + (float)(random.NextDouble() * 4.6 - 2.3), to.z + (float)(random.NextDouble() * 4 - 2));
            if (HullPlaces.Miss(from, place, suit) > HullPlaces.Reach || (side * from.x - wide < wing && from.y + roof > -0.05f))
            {
                continue; // It can't be there, the wing is.
            }
            starts = Mathf.Max(starts, (HullPlaces.GlideIn(from, place, suit, 0f) - from).magnitude);
            ends = Mathf.Max(ends, (HullPlaces.GlideIn(from, place, suit, 1f) - to).magnitude);
            for (float share = 0f; share <= 1f; share += 0.02f)
            {
                Vector3 at = HullPlaces.GlideIn(from, place, suit, share);
                if (side * at.x - wide < wing)
                {
                    highest = Mathf.Max(highest, at.y + roof);
                }
            }
        }
        Check("park: the glide starts where the vehicle is and ends at the place", starts < 0.001f && ends < 0.001f);
        Check("park: on the way in it goes under the wing, not through it", highest < 0.12f, highest.ToString("F2"));
    }

    // ---------- Riding along ----------

    private const float Sails = 11f, Turns = 13f * Mathf.Deg2Rad;

    /// <summary>A ship at full speed in its tightest turn. The bow is -z.</summary>
    private static Pose Ship(double time)
    {
        double heading = Turns * time;
        return new Pose(new Vector3(300f + (float)(Sails / Turns * (Math.Cos(heading) - 1)), -80f, -500f - (float)(Sails / Turns * Math.Sin(heading))),
            new Quaternion(0f, (float)Math.Sin(heading / 2), 0f, (float)Math.Cos(heading / 2)));
    }

    /// <summary>What Unity draws of a body that physics moves 50 times a second.</summary>
    private static Pose Drawn(double time)
    {
        const double Step = 0.02;
        double last = Math.Floor(time / Step) * Step;
        return Mix(Ship(last - Step), Ship(last), (float)((time - last) / Step));
    }

    private static Pose Mix(Pose a, Pose b, float share) =>
        new(Vector3.Lerp(a.position, b.position, share), HullRide.Between(a.rotation, b.rotation, share));

    /// <summary>What a friend sees: a moment later, from thirty messages a second.</summary>
    private static Pose Late(Func<double, Pose> thing, double time)
    {
        const double Step = 1d / 30;
        double shown = time - 0.23, last = Math.Floor(shown / Step) * Step;
        return Mix(thing(last), thing(last + Step), (float)((shown - last) / Step));
    }

    private static IEnumerable<float> Frames(float rate, int count)
    {
        var random = new System.Random((int)rate);
        for (int i = 0; i < count; i++)
        {
            yield return (random.Next(20) == 0 ? 2f : 1f) / rate; // Every now and then one is dropped.
        }
    }

    private static float Angle(Quaternion a, Quaternion b) =>
        2f * Mathf.Rad2Deg * Mathf.Acos(Mathf.Min(1f, Mathf.Abs(a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w)));

    private static void Held()
    {
        foreach (float rate in new[] { 72f, 90f, 120f })
        {
            HullRide mine = HullRide.Hold(0, false), friends = HullRide.Hold(0, false);
            Pose inMine = Ship(0), inFriends = Ship(0);
            Vector3 slot = HullPlaces.At(0, false);
            float worstMine = 0f, worstFriends = 0f, nitrox = 0f, physics = 0f;
            double time = 1;
            foreach (float frame in Frames(rate, 600))
            {
                time += frame;
                Pose ship = Drawn(time), late = Late(Ship, time);
                inMine = mine.Step(ship, inMine, frame);
                worstMine = Mathf.Max(worstMine, (HullRide.Inside(ship, inMine.position) - slot).magnitude);
                // In the friend's game, Nitrox has first put it where the messages say.
                Pose message = Late(t => new Pose(HullRide.Outside(Drawn(t), slot), Drawn(t).rotation * HullPlaces.Facing), time);
                inFriends = friends.Step(late, message, frame);
                worstFriends = Mathf.Max(worstFriends, (HullRide.Inside(late, inFriends.position) - slot).magnitude);
                // For comparison: what it would be with the messages alone, and placed in the steps of the physics.
                nitrox = Mathf.Max(nitrox, (HullRide.Inside(late, message.position) - slot).magnitude);
                Pose step = Ship(Math.Floor(time / 0.02) * 0.02);
                physics = Mathf.Max(physics, (HullRide.Inside(ship, HullRide.Outside(step, slot)) - slot).magnitude);
            }
            Check($"park: no gap and no trembling at full speed in a turn, {rate:0} frames a second", worstMine < 0.0005f && worstFriends < 0.0005f,
                $"{worstMine * 1000f:F2} mm, in the friend's game {worstFriends * 1000f:F2} mm; with the messages alone {nitrox * 100f:F0} cm, moved by physics {physics * 100f:F0} cm");
            Check("park: it faces the bow", (inMine.rotation * new Vector3(0f, 0f, 1f) - Drawn(time).rotation * new Vector3(0f, 0f, -1f)).magnitude < 0.001f);
        }
    }

    private static void WayOut()
    {
        foreach (float rate in new[] { 72f, 90f, 120f })
        {
            HullRide ride = HullRide.Hold(0, false);
            double time = 1;
            Pose ship = Drawn(time), at = ride.Step(ship, ship, 0f);
            Quaternion looks = at.rotation;
            ride.Leave(ship, at);
            float turned = 0f, inwards = 0f, last = HullPlaces.At(0, false).x, fastest = 0f, slowest = 99f, roof = -9f;
            foreach (float frame in Frames(rate, (int)(rate * 4)))
            {
                time += frame;
                ship = Drawn(time);
                at = ride.Step(ship, at, frame);
                Vector3 inside = HullRide.Inside(ship, at.position);
                turned = Mathf.Max(turned, Angle(looks, at.rotation));
                inwards = Mathf.Max(inwards, last - inside.x);
                fastest = Mathf.Max(fastest, (inside.x - last) / frame);
                roof = Mathf.Max(roof, inside.y);
                last = inside.x;
                if (ride.Phase == HullPhase.Free) break;
                slowest = Mathf.Min(slowest, ride.Closed);
            }
            Vector3 exit = HullPlaces.Exit(0, false);
            Vector3 speed = (HullRide.Outside(Ship(time), exit) - HullRide.Outside(Ship(time - 0.01), exit)) / 0.01f;
            Check($"park: getting in never turns your view, though the ship turns, {rate:0} frames a second", turned < 0.05f, turned.ToString("F3"));
            Check("park: it slides out to the side, softly and never back", ride.Phase == HullPhase.Free && inwards < 0.001f && fastest < 3f
                && Mathf.Abs(last - exit.x) < 0.01f && roof < -2f && slowest == 0f, $"{fastest:F1} m/s, back {inwards * 1000f:F1} mm");
            Check("park: then it goes on as fast as the ship", (ride.Speed - speed).magnitude < 0.6f, $"{(ride.Speed - speed).magnitude:F2} of {speed.magnitude:F1} m/s");
        }
        HullRide tight = HullRide.Hold(0, false);
        Pose rests = Ship(0), stands = tight.Step(rests, rests, 0f);
        tight.Leave(rests, stands, 1.5f);
        for (int i = 0; i < 300 && tight.Phase != HullPhase.Free; i++) stands = tight.Step(rests, stands, 0.011f);
        Check("park: with a rock beside the ship it only goes as far as there is room", Mathf.Abs(HullRide.Inside(rests, stands.position).x - HullPlaces.At(0, false).x - 1.5f) < 0.01f);

        // While the clamps are still pulling it in.
        Pose still = Ship(0);
        HullRide early = HullRide.Arrive(1, true, still, new Pose(HullRide.Outside(still, new Vector3(-9f, -3f, -17f)), Quaternion.identity));
        Pose now = still;
        for (int i = 0; i < 60; i++) now = early.Step(still, i == 0 ? still : now, 0.011f);
        Pose before = now;
        early.Leave(still, now);
        now = early.Step(still, now, 0.011f);
        Check("park: getting in while it is still being pulled in goes on from there", (now.position - before.position).magnitude < 0.01f && early.Phase == HullPhase.Leaving);
        Check("park: and the clamps, which weren't out yet, stay inside the hull", early.Closed == 0f, early.Closed.ToString("F2"));
    }

    /// <summary>
    /// The jaws only close around a vehicle that hangs still, wherever you got out of it, and never jump when you change your
    /// mind. A pad goes deeper into the vehicle than its rubber gives when the vehicle is further off than the jaw is open.
    /// </summary>
    private static void Order()
    {
        Pose ship = Ship(0);
        float deepIn = 0f, deepOut = 0f, jump = 0f;
        string whereIn = "";
        for (int place = 0; place < HullPlaces.Count; place++)
        {
            foreach (bool suit in new[] { false, true })
            {
                HullClampFit.Arm arm = HullClampFit.ArmOf(place, suit, 0);
                Vector3 slot = HullPlaces.At(place, suit);
                float Open(float closed) => HullClampFit.PadBall(arm, HullClampFit.At(arm, closed).Right).x - HullClampFit.PadBall(arm, HullClampFit.At(arm, 1f).Right).x;
                float Deep(HullRide ride, Pose at)
                {
                    HullClampFit.Steps(ride.Closed, out _, out float grip);
                    return grip > 0f ? (HullRide.Inside(ship, at.position) - slot).magnitude - Open(ride.Closed) : 0f;
                }
                foreach (float off in new[] { -0.5f, 0f, 0.5f, 1f, 1.6f, 4.2f, 6.2f })
                {
                    foreach (float down in new[] { 0f, -2f })
                    {
                        Vector3 from = slot + new Vector3(HullPlaces.Side(place) * off, down, -0.5f * down);
                        // Until it is held, and at every tenth of a second on the way there you change your mind.
                        for (float until = 0.1f; until < 4f; until += 0.1f)
                        {
                            Pose at = new(HullRide.Outside(ship, from), ship.rotation);
                            HullRide ride = HullRide.Arrive(place, suit, ship, at);
                            for (float time = 0f; time < until; time += 0.01f)
                            {
                                at = ride.Step(ship, at, 0.01f);
                                if (Deep(ride, at) > deepIn)
                                {
                                    deepIn = Deep(ride, at);
                                    whereIn = $"place {place}, from {off} m out";
                                }
                            }
                            ride.Leave(ship, at);
                            for (float last = ride.Closed; ride.Phase == HullPhase.Leaving && last > 0f; last = ride.Closed)
                            {
                                at = ride.Step(ship, at, 0.01f);
                                jump = Mathf.Max(jump, Mathf.Abs(ride.Closed - last));
                                deepOut = Mathf.Max(deepOut, Deep(ride, at));
                            }
                        }
                    }
                }
            }
        }
        Check("park: the jaws close around a vehicle that hangs still already", deepIn < 0.003f, $"{deepIn * 1000f:F0} mm, {whereIn}");
        Check("park: and let go of it before it moves away", deepOut < 0.003f, $"{deepOut * 1000f:F0} mm");
        Check("park: the clamps open from where they are, also when you get in again on the way", jump < 0.05f, jump.ToString("F2"));

        // The lid of a Seamoth's hatch, in every moment of the game's own animations of getting in and out: it turns forwards,
        // and never comes further back than this. The arm ahead stands behind it.
        const float LidEnds = 0.178f;
        ModelFile file = ModelFile.Read(ModelStock.Load(HullClamps.Model));
        float ahead = 0f;
        foreach (string part in new[] { "BeamMoth", "JawMoth", "Pad", "Tube1", "Tube2", "Tube3", "RamBody", "RamRod", "LampMoves" })
        {
            ModelFile.Shape shape = file.Shapes[file.Nodes.Single(node => node.Name == part).Shape];
            ahead = Mathf.Max(ahead, HullClampFit.ArmOf(0, false, 0).Bar.z + shape.Low.z + shape.Size.z);
        }
        Check("park: a Seamoth's hatch opens freely in front of the clamps", ahead < LidEnds - 0.05f, $"{(LidEnds - ahead) * 1000f:F0} mm");
    }

    private static void Joining()
    {
        // In the friend's game: it slides out here, too, and then has to get over to where the messages have it by now.
        HullRide ride = HullRide.Hold(2, false);
        double time = 1;
        Vector3 slot = HullPlaces.At(2, false), exit = HullPlaces.Exit(2, false);
        // The driver's own game: he slides out, a moment earlier than it is seen here, and then steers away upwards.
        Pose Driven(double t)
        {
            float gone = (float)(t - 1);
            Vector3 inside = Vector3.Lerp(slot, exit, HullPlaces.Smooth(gone / HullRide.SlideTime));
            Vector3 place = HullRide.Outside(Ship(t), inside);
            float free = Mathf.Max(0f, gone - HullRide.SlideTime);
            return new Pose(place + new Vector3(0f, free * free * 1.5f, 0f), Ship(1).rotation * HullPlaces.Facing);
        }
        Pose late = Late(Ship, time), at = ride.Step(late, Late(Driven, time), 0f);
        ride.Leave(late, at);
        Vector3 speed = Vector3.zero;
        float jerk = 0f, end = 99f;
        bool joined = false;
        int n = 0;
        for (; n < 600 && ride.Phase != HullPhase.Free; n++)
        {
            time += 1 / 90d;
            Pose message = Late(Driven, time), was = at;
            at = ride.Step(Late(Ship, time), message, 1 / 90f);
            Vector3 now = (at.position - was.position) * 90f;
            if (n > 0) jerk = Mathf.Max(jerk, (now - speed).magnitude);
            speed = now;
            joined |= ride.Phase == HullPhase.Joining;
            end = (at.position - message.position).magnitude;
        }
        Check("park: a friend's vehicle glides from the clamps to where he steers it, without a jump", joined && end < 0.01f && jerk < 1f,
            $"{n / 90f:F1} s, speed never changes by more than {jerk:F2} m/s, ends {end * 100f:F1} cm off");

        HullRide torn = HullRide.Hold(0, false);
        at = torn.Step(Ship(0), Ship(0), 0f);
        for (int i = 0; i < 60; i++) at = torn.Step(Ship(0), at, 0.011f);
        torn.LetGo();
        Check("park: let go by a game that has it to itself, it is free at once", torn.Phase == HullPhase.Free && torn.Speed == Vector3.zero);
    }

    // ---------- What the others are told ----------

    private static void News()
    {
        var random = new System.Random(9);
        bool same = true;
        var bytes = new byte[16];
        for (int i = 0; i < 500; i++)
        {
            random.NextBytes(bytes);
            long vehicle = ShipId.From(new Guid(bytes));
            random.NextBytes(bytes);
            var sent = new HullNews(vehicle, ShipId.From(new Guid(bytes)), i % HullPlaces.Count, HullNews.Thousandths(random.NextDouble() * 9e6));
            var kind = (HullNews.Kind)(1 + i % 4);
            sent.Pack(kind, out byte data, out Vector3 position, out Quaternion rotation);
            same &= HullNews.Unpack(data, position, rotation, out HullNews.Kind got, out HullNews news) && got == kind && news.Equals(sent);
        }
        Check("park: what is parked where arrives exactly, whatever the ids and the time are", same);

        default(HullNews).Pack(HullNews.Kind.Hello, out byte hello, out Vector3 nothing, out Quaternion none);
        Check("park: a greeting is understood", HullNews.Unpack(hello, nothing, none, out HullNews.Kind greeting, out _) && greeting == HullNews.Kind.Hello);
        new HullNews(77, 88, 1, 5000).Pack(HullNews.Kind.Leaves, out _, out Vector3 at, out Quaternion rest);
        Check("park: news of a later HundoBuddy is left alone", !HullNews.Unpack(9 << 4, at, rest, out _, out _) && !HullNews.Unpack(1 << 4 | 7, at, rest, out _, out _)
            && !HullNews.Unpack(1 << 4, new Vector3(0.5f, 1f, 1f), rest, out _, out _));

        HullNews first = new(5, 88, 2, 1000), second = new(4, 88, 2, 1001), tie = new(4, 88, 2, 1000);
        Check("park: of two at one place both games keep the same one", first.SamePlace(second) && first.Outranks(second) && !second.Outranks(first)
            && tie.Outranks(first) && !first.Outranks(tie));
        Check("park: another place or another ship is no conflict", !first.SamePlace(new HullNews(4, 88, 3, 1000)) && !first.SamePlace(new HullNews(4, 89, 2, 1000)));

        // A friend's game says that this one is parked since 1000.
        Check("park: news of a vehicle that never left, or left before that, is believed", first.LeftSince(0, false) == 0 && first.LeftSince(999, false) == 0);
        long later = first.LeftSince(4000, false), then = first.LeftSince(1000, false), mine = first.LeftSince(0, true);
        Check("park: whoever still holds one that has left is told so, and has to believe it", later == 4000 && then > first.Time && mine > first.Time);
        Check("park: that answer is never answered again, and parking it anew later still counts",
            new HullNews(5, 88, 2, 4001).LeftSince(later, false) == 0 && new HullNews(5, 88, 2, 1002).LeftSince(Math.Max(then, mine), false) == 0);
    }

    private static void Memory()
    {
        var id = new Guid("5b6d3a52-0c1e-4b7e-9a35-6d1f0e2c4b7a");
        var news = new HullNews(ShipId.From(id), 0xFEDCBA987654, 3, 123456789012);
        var memory = new HomeMemory();
        memory.Parked.Put(id, news.Write());
        HomeMemory read = HomeMemory.Read(memory.Write());
        Check("park: the next evening it is still known what was parked", read.Parked.Count == 1 && HullNews.Read(ShipId.From(id), read.Parked.Get(id), out HullNews again)
            && again.Equals(news), news.Write());
        bool broken = false;
        foreach (string line in new[] { null, "", "x", "ab 9 5", "ab 1", "zz 1 5", "ab -1 5", "0 1 5", "ab 1 5 6" })
        {
            broken |= HullNews.Read(1, line, out _);
        }
        Check("park: a broken line in the file is ignored", !broken);

        HullMemoryCheck alone = new(), friend = new(), both = new();
        int Until(HullMemoryCheck check, bool anyFriend, int toldAfter)
        {
            int seconds = 0;
            while (seconds < 100 && !check.Tick(1f, anyFriend && seconds > 2, ++seconds > toldAfter)) { }
            return seconds;
        }
        int one = Until(alone, false, 999), two = Until(friend, true, 5), three = Until(both, true, 999);
        Check("park: a friend who was here may speak before your file does, but nobody waits forever", one is >= 9 and <= 11 && two == 6 && three is > 11 and < 20,
            $"{one} s alone, {two} s with a friend, {three} s together");
    }

    private static void AtTheHelm()
    {
        var helm = new HullHelm();
        Check("park: a friend whose game can hold it may steer for as long as he likes",
            !Enumerable.Range(0, 100).Any(_ => helm.IsDanger(1, steers: true, can: true, lacks: false, 1f)));
        Check("park: with an older version at the helm everything is let go at once", helm.IsDanger(2, true, false, true, 1f)
            && !helm.IsDanger(2, false, false, true, 1f));
        int waited = 0;
        while (waited < 100 && !helm.IsDanger(3, true, false, false, 1f)) waited++;
        Check("park: who hasn't answered yet gets a moment, because his game may only just have loaded", waited is > 5 and < 20, $"{waited} s");
        bool again = helm.IsDanger(3, false, false, false, 1f) || helm.IsDanger(3, true, false, false, 1f);
        Check("park: that moment starts anew when he sits down again, and is another one's own", !again && !helm.IsDanger(4, true, false, false, 1f));
        ModVersion old = new(0, 6, 0);
        bool before = PeerCheck.Lacks(7, HullHelm.First);
        PeerCheck.Heard(7, old, sameProtocol: true);
        PeerCheck.Heard(8, ModVersion.Mine, sameProtocol: true);
        ((HashSet<ushort>)HarmonyLib.AccessTools.Field(typeof(PeerCheck), "CalledSilent").GetValue(null)).UnionWith(new ushort[] { 8, 9 });
        Check("park: an older version lacks it, and so does who never answers, but not who answered late",
            !before && PeerCheck.Lacks(7, HullHelm.First) && !PeerCheck.Lacks(8, HullHelm.First) && PeerCheck.Lacks(9, HullHelm.First));
        PeerCheck.Clear();
        Check("park: the message says who, what and what helps", HullHelm.Text("Anna", "the Seamoth").StartsWith("Anna's game can't hold the Seamoth on the hull")
            && HullHelm.Text("Anna", "the vehicles").Contains("HundoBuddy 0.7.0") && HullApproach.Text(HullApproach.State.FriendCant, false).Contains("every player needs HundoBuddy 0.7.0"));
    }

    private static void Afterwards()
    {
        Check("park: after loading it is still taken for parked where the server has it", HullMemoryCheck.IsThere(new Vector3(2f, -1f, -3f), false)
            && !HullMemoryCheck.IsThere(new Vector3(2f, -20f, 0f), false) && !HullMemoryCheck.IsThere(new Vector3(9f, 0f, 0f), false));
        Check("park: a Prawn Suit may have sunk a bit while the world was loading", HullMemoryCheck.IsThere(new Vector3(1f, -40f, 2f), true)
            && !HullMemoryCheck.IsThere(new Vector3(1f, 9f, 2f), true) && !HullMemoryCheck.IsThere(new Vector3(0f, -200f, 0f), true));
    }

    // ---------- What you are told ----------

    private static void Depth()
    {
        var depth = new HullDepth();
        string said = "";
        for (float left = 80f; left > -20f; left -= 1f) said += depth.Next(left, 1f);
        Check("park: a dive warns early, late and when it is too deep", said.Replace("0", "") == "123", said.Replace("0", ""));
        said = "";
        for (int i = 0; i < 45; i++) said += depth.Next(-20f, 1f);
        Check("park: as long as it is being crushed it says so again now and then", said.Replace("0", "") == "333", said.Replace("0", ""));
        said = "";
        foreach (float left in new[] { 5f, -1f, 12f, 8f, 15f }) said += depth.Next(left, 1f);
        Check("park: going up and down a little says nothing new", said == "00000", said);
        foreach (float left in new[] { 25f, 35f, 75f }) depth.Next(left, 1f);
        Check("park: after coming up it warns again", depth.Next(45f, 1f) == 1);

        HullApproach.State Is(float miss, float ship, float speed, bool suit, bool room) => HullApproach.Judge(miss, ship, speed, suit, room);
        Check("park: only slowly, at a slow ship and where there is room", Is(1f, 0.5f, 1f, false, true) == HullApproach.State.Ready
            && Is(9f, 0f, 0f, false, true) == HullApproach.State.Far && Is(1f, 8f, 1f, false, true) == HullApproach.State.ShipTooFast
            && Is(1f, 0f, 5f, false, true) == HullApproach.State.TooFast && Is(1f, 0f, 1f, false, false) == HullApproach.State.NoRoom);
        Check("park: a Prawn Suit that falls past is still caught", Is(1f, 0f, 5f, true, true) == HullApproach.State.Ready);
        Check("park: the line says what getting out will do", HullApproach.Text(HullApproach.State.Ready, true) == "Get out here to park the Prawn Suit on the hull"
            && HullApproach.Text(HullApproach.State.TooFast, false).Contains("Seamoth"));
    }

    private static void Looks()
    {
        bool above = true, straight = true;
        for (int place = 0; place < HullPlaces.Count; place++)
        {
            foreach (bool suit in new[] { false, true })
            {
                for (int i = 0; i < 2; i++)
                {
                    HullClampFit.Arm arm = HullClampFit.ArmOf(place, suit, i);
                    above &= arm.Root.y > arm.Bar.y + 0.4f && arm.Bar.y > (suit ? 2.55f : 0.8f);
                    straight &= HullPlaces.IsBack(place) ? Mathf.Sign(arm.Root.x) == HullPlaces.Side(place) && Mathf.Abs(arm.Root.x) < 1.6f : Mathf.Abs(arm.Root.x) < 0.01f;
                }
            }
        }
        Check("park: the clamps come down from the hull to above the roof", above);
        Check("park: at the back they come from the ship's side of the vehicle", straight);
        HullClampFit.Steps(0f, out float reach, out float grip);
        HullClampFit.Steps(1f, out float out1, out float grip1);
        Check("park: the arms reach out before the jaws close", reach == 0f && grip == 0f && out1 == 1f && grip1 == 1f);

        Clamps();

        float longest = 0f, widest = 0f;
        for (int i = 0; i < 48; i++)
        {
            Vector3 lying = HullOutline.Point(false, true, i / 48f), standing = HullOutline.Point(true, false, i / 48f);
            longest = Mathf.Max(longest, Mathf.Abs(lying.z));
            widest = Mathf.Max(widest, Mathf.Abs(standing.y));
        }
        Check("park: the outlines are as large as the vehicles", longest is > 2.3f and < 2.6f && widest is > 2.4f and < 2.7f, $"{longest:F2} {widest:F2}");
    }

    // How far each vehicle's side is from its middle, at these heights and at the two places where an arm holds it: measured
    // on the game's own shapes. The Prawn Suit isn't quite the same on both sides.
    private static readonly float[] MothHeights = { -0.15f, 0f, 0.15f, 0.30f, 0.45f }, SuitHeights = { 1.35f, 1.5f, 1.65f };
    private const float PadRound = 0.121f;
    private static readonly float[][] MothSides = { new[] { 0.946f, 0.925f, 0.877f, 0.798f, 0.677f }, new[] { 0.859f, 0.835f, 0.783f, 0.695f, 0.553f } };
    private static readonly float[][] SuitRight = { new[] { 1.15f, 1.14f, 0.96f }, new[] { 1.24f, 1.25f, 1.06f } };
    private static readonly float[][] SuitLeft = { new[] { 1.17f, 1.16f, 0.98f }, new[] { 1.26f, 1.27f, 1.09f } };

    private static float SideAt(float[] heights, float[] sides, float y)
    {
        int i = 0;
        while (i < heights.Length - 2 && y > heights[i + 1])
        {
            i++;
        }
        return sides[i] + (sides[i + 1] - sides[i]) * (y - heights[i]) / (heights[i + 1] - heights[i]);
    }

    /// <summary>What is drawn of the clamps from far away: every part has one, as large as the fine one, and far cheaper.</summary>
    private static void SimpleOnes(ModelFile file)
    {
        ModelFile.Shape Find(string name) => file.Nodes.Where(node => node.Name == name && node.Shape >= 0).Select(node => file.Shapes[node.Shape]).SingleOrDefault();
        int Triangles(string name) => Find(name) is { } shape ? shape.Parts.Sum(part => part.Length) / 3 : 0;
        // Of a whole arm. Jaw, pad and ram are there twice.
        (string Name, int Times)[] Arm(string kind) => new[] { ("Mount", 1), ("Tube1", 1), ("Tube2", 1), ("Tube3", 1), ("Beam" + kind, 1), ("Jaw" + kind, 2), ("Pad", 2), ("RamBody", 2), ("RamRod", 2) };
        foreach (string kind in new[] { "Moth", "Suit" })
        {
            float off = 0f;
            string worst = "";
            foreach ((string name, _) in Arm(kind))
            {
                ModelFile.Shape fine = Find(name), simple = Find(HullClamps.Simple + name);
                float by = simple == null ? 9f : Mathf.Max((fine.Low - simple.Low).magnitude, (fine.Low + fine.Size - simple.Low - simple.Size).magnitude);
                if (by > off)
                {
                    off = by;
                    worst = name;
                }
            }
            Check("park: from far away every part of the clamps is as large as close by", off < 0.03f, $"{worst}: {off * 1000f:F0} mm");
            int near = Arm(kind).Sum(part => part.Times * Triangles(part.Name)), far = Arm(kind).Sum(part => part.Times * Triangles(HullClamps.Simple + part.Name)), lamp = Triangles("LampHolds");
            Check("park: and an arm costs a sixth of it at most", far > 0 && far + lamp <= 1500 && far * 6 <= near, $"{far + lamp} triangles instead of {near + lamp}");
        }
        bool isFar = false;
        int swaps = 0;
        for (int i = 0; i < 400; i++)
        {
            bool now = HullClampFit.IsFar(14.9f + 0.5f * Mathf.Sin(i), isFar); // Swaying about at the border.
            swaps += now != isFar ? 1 : 0;
            isFar = now;
        }
        Check("park: they swap at 15 m, and don't flicker there", swaps == 1 && HullClampFit.IsFar(15.1f, false) && !HullClampFit.IsFar(13.9f, true)
            && !HullClampFit.IsFar(5f, false) && HullClampFit.IsFar(40f, true), $"{swaps} swaps");
    }

    /// <summary>The model's arms: whether they really hold, and whether their parts stay together on the way there.</summary>
    private static void Clamps()
    {
        float gap = -1f, deep = 1f, lean = 0f, furthest = 0f, shortest = 9f, longRam = 0f, shortRam = 9f, jump = 0f, crooked = 0f;
        bool startsInside = true, isMirrored = true;
        for (int place = 0; place < HullPlaces.Count; place++)
        {
            foreach (bool suit in new[] { false, true })
            {
                for (int i = 0; i < 2; i++)
                {
                    HullClampFit.Arm arm = HullClampFit.ArmOf(place, suit, i), opposite = HullClampFit.ArmOf(place ^ 1, suit, i);
                    isMirrored &= (arm.Root - new Vector3(-opposite.Root.x, opposite.Root.y, opposite.Root.z)).magnitude < 1e-5f;
                    HullClampFit.Moment held = HullClampFit.At(arm, 1f), hidden = HullClampFit.At(arm, 0f);
                    foreach (bool right in new[] { true, false })
                    {
                        float jaw = right ? held.Right : held.Left, pad = right ? held.PadRight : held.PadLeft;
                        // The middle of the rubber, before it gives: from the ball straight towards the vehicle.
                        Vector2 rubber = new Vector2(0f, arm.Bar.y) + HullClampFit.PadBall(arm, jaw) - HullClampFit.Way(jaw + pad) * HullClampFit.PadDeep;
                        float[] sides = !suit ? MothSides[i] : right ? SuitRight[i] : SuitLeft[i], heights = suit ? SuitHeights : MothHeights;
                        float over = rubber.x - SideAt(heights, sides, rubber.y);
                        gap = Mathf.Max(gap, over);
                        deep = Mathf.Min(deep, over);
                        float slope = (SideAt(heights, sides, rubber.y + 0.02f) - SideAt(heights, sides, rubber.y - 0.02f)) / 0.04f;
                        crooked = Mathf.Max(crooked, Mathf.Abs(Mathf.Atan(-slope) * Mathf.Rad2Deg - (jaw + pad)));
                    }
                    Vector3 mast = arm.Ball - arm.Root;
                    lean = Mathf.Max(lean, Mathf.Acos(Vector3.Dot(mast / mast.magnitude, arm.Off)) * Mathf.Rad2Deg);
                    furthest = Mathf.Max(furthest, mast.magnitude);
                    shortest = Mathf.Min(shortest, mast.magnitude);
                    startsInside &= hidden.Mount == 0f && hidden.Mast < -0.2f && Mathf.Abs(held.Mast - mast.magnitude) < 1e-4f && held.Mount == 1f;
                    HullClampFit.Moment before = hidden;
                    for (int step = 0; step <= 200; step++)
                    {
                        HullClampFit.Moment now = HullClampFit.At(arm, step / 200f);
                        jump = Mathf.Max(jump, Mathf.Abs(now.Right - before.Right) + Mathf.Abs(now.PadRight - before.PadRight) + 100f * Mathf.Abs(now.Mast - before.Mast));
                        before = now;
                        HullClampFit.Ram(arm, now.Left, out Vector2 onBeam, out Vector2 onJaw, out _);
                        longRam = Mathf.Max(longRam, (onJaw - onBeam).magnitude);
                        shortRam = Mathf.Min(shortRam, (onJaw - onBeam).magnitude);
                    }
                }
            }
        }
        // The Seamoth's glass ends 10 cm ahead of its middle, and its fin rises above the beam 92 cm behind it.
        foreach (int place in new[] { 0, 2 })
        {
            HullClampFit.Arm ahead = HullClampFit.ArmOf(place, false, 0), behind = HullClampFit.ArmOf(place, false, 1);
            Check("park: the pads hold a Seamoth's paint, not its glass", ahead.Bar.z + PadRound < 0.10f && behind.Bar.z < ahead.Bar.z - 0.4f, ahead.Bar.z.ToString("F2"));
            Check("park: its fin stays free", behind.Bar.z - 0.15f > -0.92f, behind.Bar.z.ToString("F2"));
            Check("park: every arm comes out of the hull above its beam", ahead.Root.z == ahead.Bar.z && behind.Root.z == behind.Bar.z);
        }
        Check("park: the pads turn with a Seamoth's hull, once they close", HullClampFit.At(HullClampFit.ArmOf(0, false, 1), 1f).Taper is > 10f and < 16f
            && HullClampFit.At(HullClampFit.ArmOf(0, false, 1), 0.3f).Taper == 0f && HullClampFit.At(HullClampFit.ArmOf(0, true, 1), 1f).Taper == 0f);
        Check("park: the pads touch the vehicle, all sixteen", gap < 0f, $"{gap * 1000f:F1} mm");
        Check("park: but not so far that they would go into it", deep > -0.015f, $"{deep * 1000f:F1} mm");
        Check("park: they lie flat on it", crooked < 6f, $"{crooked:F1} degrees");
        Check("park: the arms start inside the hull and come out all the way", startsInside);
        Check("park: left and right are the same", isMirrored);
        Check("park: nothing jumps on the way", jump < 6f, jump.ToString("F1"));

        ModelFile file = ModelFile.Read(ModelStock.Load(HullClamps.Model));
        ModelFile.Shape Shape(string name) => file.Shapes[file.Nodes.Single(node => node.Name == name).Shape];
        Check("park: every part of the model turns around its own origin", file.Nodes.All(node => node.Place.magnitude < 1e-5f && node.Parent < 0));
        SimpleOnes(file);
        Check("park: the foot lets the mast lean as far as it does", lean < 40f, $"{lean:F0} degrees");
        float tube = Shape("Tube1").Low.y + Shape("Tube1").Size.y;
        Check("park: the tubes of the mast never come apart", furthest / 3f < tube - 0.05f, $"{furthest:F2}, tubes of {tube:F2}");
        Check("park: the mast is there at all", shortest > 0.6f, shortest.ToString("F2"));
        ModelFile.Shape body = Shape("RamBody"), rod = Shape("RamRod");
        float bodyEnd = body.Low.x + body.Size.x, rodEnd = -rod.Low.x;
        Check("park: the ram's rod stays in its barrel", bodyEnd + rodEnd > longRam + 0.02f, $"{bodyEnd + rodEnd:F3} for {longRam:F3}");
        Check("park: and doesn't come out of its other end", shortRam > rodEnd + 0.02f && shortRam > bodyEnd + 0.02f, $"{shortRam:F3}");
        Check("park: the pads are as deep as the sums say", Mathf.Abs(Shape("Pad").Low.x + HullClampFit.PadDeep) < 0.001f, Shape("Pad").Low.x.ToString("F4"));
        foreach (bool suit in new[] { false, true })
        {
            HullClampFit.Arm arm = HullClampFit.ArmOf(0, suit, 0);
            ModelFile.Shape jaw = Shape(suit ? "JawSuit" : "JawMoth"), beam = Shape(suit ? "BeamSuit" : "BeamMoth");
            Check("park: jaw and beam of the model are as long as the sums say", Mathf.Abs(jaw.Low.y + arm.Jaw) is > 0.02f and < 0.06f
                && beam.Size.x * 0.5f - arm.Half is > 0.02f and < 0.08f, $"{jaw.Low.y:F3} {beam.Size.x * 0.5f:F3}");
        }
    }
}
