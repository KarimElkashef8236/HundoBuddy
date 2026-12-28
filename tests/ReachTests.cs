using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using HundoBuddy;
using HundoBuddy.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>
/// Everything aboard that a hand takes hold of, for bodies of all heights: sitting low, standing tall, and standing after
/// a recentring that was made on a chair. And hands as they are: early, late, shaking, beside the thing, out of sight.
/// The places were read from the ship as the game loads it, in the ship's axes.
/// </summary>
internal static class ReachTests
{
    // Metres. The floors of the two decks, and the raised one over the docking bay.
    private const float Upper = -0.82f, Lower = -6.01f, Raised = -0.39f;
    private const float Lowest = 1.15f, Highest = 2.10f; // Eyes over the floor.

    public static void Run()
    {
        EverySpot();
        NotTheOtherDeck();
        WheelInTheFloor();
        HatchByHand();
        WristOnly();
        Pace();
        LostHands();
        Heights();
        Recentred();
        AtTheHelm();
        OnTheWall();
        Laser();
    }

    private static bool Near(float a, float b, float by = 0.001f) => Math.Abs(a - b) <= by;

    // Not fields: the test runner would need Unity to load this class, before it has told the runtime where Unity is.
    private static Vector3 Dive => new(-0.05f, -5.62f, -21.32f);

    private static Vector3 Bay => new(-0.05f, -0.08f, -7f);

    // ---------- All spots, all heights ----------

    private readonly struct Spot
    {
        public readonly string Name;
        public readonly float Floor;
        public readonly Vector3 Middle, From;                // From: the side you come from.
        public readonly Func<Vector3, float, float> Distance; // Of a palm, for eyes at this height.

        public Spot(string name, float floor, Vector3 middle, Vector3 from, Func<Vector3, float, float> distance)
        {
            Name = name;
            Floor = floor;
            Middle = middle;
            From = from;
            Distance = distance;
        }
    }

    private static Spot Boxed(string name, float floor, Vector3 least, Vector3 most, Vector3 from, float margin, bool? down = null)
    {
        Vector3 middle = (least + most) * 0.5f;
        var box = new ReachBox(middle, new Quaternion(0f, 0f, 0f, 1f), (most - least) * 0.5f);
        return new Spot(name, floor, middle, from,
            (palm, eyes) => box.Distance(down.HasValue ? LadderSpot.Sunk(palm, most.y, down.Value, eyes) : palm, margin));
    }

    private static Spot Bar(string name, float floor, Vector3 middle, Vector3 from) =>
        new(name, floor, middle, from, (palm, eyes) => HandReach.Within(HandReach.FromUpright(SpotZone.Lowered(palm, middle.y, eyes), middle, 0.285f), 0.22f));

    private static IEnumerable<Spot> Spots()
    {
        Vector3 bow = new(0f, 0f, -1f), left = new(1f, 0f, 0f), right = new(-1f, 0f, 0f), stern = new(0f, 0f, 1f);
        yield return new Spot("dive hatch", Lower, Dive, stern, (palm, eyes) => HatchSpot.Reach(palm, Dive, eyes));
        yield return new Spot("dive hatch, from its other side", Lower, Dive, left, (palm, eyes) => HatchSpot.Reach(palm, Dive, eyes));
        yield return new Spot("bay hatch", Raised, Bay, stern, (palm, eyes) => DoorSpot.OverHatchIn(palm, Bay, eyes));
        yield return Boxed("long ladder down", Upper, new(-2.02f, -0.9f, -18.7f), new(-1.42f, 0.18f, -18.1f), left, 0.2f, down: true);
        yield return Boxed("left engine room ladder down", Upper, new(-2.04f, -0.9f, 11.8f), new(-1.59f, -0.10f, 12.4f), left, 0.2f, down: true);
        yield return Boxed("right engine room ladder down", Upper, new(1.56f, -0.9f, 11.8f), new(1.92f, 0.11f, 12.4f), right, 0.2f, down: true);
        yield return Boxed("long ladder up", Lower, new(-2.02f, -6f, -18.7f), new(-1.42f, -3.78f, -18.1f), left, 0.2f, down: false);
        yield return Boxed("short ladder up", -3.45f, new(-2.04f, -3.55f, 11.8f), new(-1.59f, -1.01f, 12.4f), left, 0.2f, down: false);
        yield return Bar("door on the upper deck", Upper, new(0.9f, 0.24f, -11f), stern);
        yield return Bar("door on the lower deck", Lower, new(0.4f, -4.95f, -13f), stern);
        yield return Bar("low door on the lower deck", Lower, new(0.4f, -5.13f, -8f), bow);
        yield return Boxed("locker", Lower, new(1.13f, -5.6f, -15.2f), new(1.18f, -4f, -14.6f), right, 0.1f);
        yield return Boxed("extinguisher at the bow", Upper, new(2.42f, 0.08f, -18.9f), new(3.08f, 0.78f, -18.4f), right, 0.12f);
        yield return Boxed("extinguisher at the stern", Upper, new(2.18f, -0.06f, 3.6f), new(2.84f, 0.64f, 4.1f), right, 0.12f);
        foreach (float along in new[] { 4.33f, 4.83f, 5.34f })
        {
            Vector3 one = new(1.14f, 0.07f, along), other = new(-1.22f, 0.07f, along);
            yield return new Spot("power cell on the left", Upper, one, left, (palm, eyes) => HandReach.Within(PowerCellSpot.From(palm, one, eyes), 0.28f));
            yield return new Spot("power cell on the right", Upper, other, right, (palm, eyes) => HandReach.Within(PowerCellSpot.From(palm, other, eyes), 0.28f));
        }
        yield return Boxed("decoy tube", Upper, new(-0.5f, -0.01f, 0.44f), new(0.5f, 0.99f, 1.44f), stern, 0f);
    }

    /// <summary>How many places a palm can be in where it has this, without bending down and with a bent elbow.</summary>
    private static int Places(Spot spot, float height)
    {
        const float arm = 0.58f, step = 0.08f; // Stretched it is 0.65.
        int places = 0;
        for (float away = 0.35f; away <= 0.95f; away += 0.15f) // Nobody has to stand in the hole, or in the wall.
        {
            Vector3 eyes = spot.Middle + spot.From * away;
            eyes.y = spot.Floor + height;
            Vector3 shoulder = eyes - new Vector3(0f, 0.2f, 0f);
            for (float x = -arm; x <= arm; x += step)
            for (float y = -arm; y <= arm; y += step)
            for (float z = -arm; z <= arm; z += step)
            {
                var off = new Vector3(x, y, z);
                Vector3 palm = shoulder + off;
                places += off.magnitude <= arm && spot.Distance(palm, eyes.y) < float.MaxValue ? 1 : 0;
            }
        }
        return places;
    }

    private static void EverySpot()
    {
        foreach (Spot spot in Spots())
        {
            int least = int.MaxValue;
            float worst = 0f;
            for (float height = Lowest; height <= Highest + 0.001f; height += 0.05f)
            {
                int places = Places(spot, height);
                if (places < least)
                {
                    least = places;
                    worst = height;
                }
            }
            // 20 of these places are a room as large as a football. A hand that is 10 cm off is still in it.
            Check($"reach: {spot.Name}, by a bent arm at every height", least >= 20, $"{least} places with the eyes at {worst:F2} m");
        }
    }

    private static void NotTheOtherDeck()
    {
        bool above = false, high = false;
        for (float eyes = Upper + 0.3f; eyes <= Upper + 2.4f; eyes += 0.1f)
        {
            above |= HatchSpot.Reach(new Vector3(Dive.x, Upper + 0.1f, Dive.z), Dive, eyes) < float.MaxValue;
        }
        for (float eyes = Lower + Lowest; eyes <= Lower + Highest; eyes += 0.05f)
        {
            high |= eyes > -4.4f && HatchSpot.Reach(new Vector3(Dive.x, eyes - 0.3f, Dive.z), Dive, eyes) < float.MaxValue;
        }
        Check("reach: nobody turns the dive hatch from the deck above it", !above);
        Check("reach: a hand at your chest isn't meant for it", !high);
        Check("reach: nor one a metre beside it", HatchSpot.Reach(Dive + new Vector3(1f, 0.6f, 0f), Dive, -4.4f) == float.MaxValue);
        Vector3 over = Dive + new Vector3(0.1f, 0f, 0f);
        over.y = HatchSpot.TopFor(-4.4f) + 0.1f;
        float outside = SpotZone.OutsideWheel(over - Dive, over.y, 0.4f, -6.1f, HatchSpot.TopFor(-4.4f));
        Check("reach: 10 cm over the zone is 10 cm beside it", Near(outside, 0.1f), $"{outside:F3}");
        Check("reach: and in it is 0", SpotZone.OutsideWheel(new Vector3(0.3f, 0f, 0f), -5f, 0.4f, -6.1f, -4.85f) == 0f);
        // The usual eyes on the upper deck. A palm at its waist is not on a ladder that goes up.
        Check("reach: only a ladder that leads down has air above it",
            LadderSpot.Sunk(new Vector3(0f, 0.3f, 0f), 0f, down: false, eyes: 0.83f).y == 0.3f
            && LadderSpot.Sunk(new Vector3(0f, 0.3f, 0f), 0f, down: true, eyes: 0.83f).y == 0f
            && LadderSpot.Sunk(new Vector3(0f, 0.6f, 0f), 0f, down: true, eyes: 0.83f).y == 0.6f);
    }

    // ---------- The hatch over the docking bay ----------

    /// <summary>Somebody runs across it with closed fists and swinging arms, again and again.</summary>
    private static void WheelInTheFloor()
    {
        foreach (float fps in new[] { 30f, 72f, 90f })
        {
            bool opens = false;
            float pace = 0f, body = 0f;
            for (int frame = 0; frame < fps * 20f; frame++)
            {
                float now = frame / fps, moved = 0f;
                // The game moves the body fifty times a second, not in every picture.
                if ((int)(now * 50f) != (int)((frame - 1) / fps * 50f))
                {
                    float next = 4f * now;
                    moved = next - body;
                    body = next;
                }
                pace = ShipSpot.NextPace(pace, moved, 1f / fps);
                opens |= now > 0.2f && DoorSpot.Lifts(0.35f * (float)Math.Sin(now * 9f), pace);
            }
            Check($"bay hatch: running over it never opens it, at {fps} pictures a second", !opens);
            float stops = 0f;
            while (!ShipSpot.IsStill(pace) && stops < 5f)
            {
                pace = ShipSpot.NextPace(pace, 0f, 1f / fps);
                stops += 1f / fps;
            }
            Check($"bay hatch: soon after you stop, a lift counts, at {fps}", stops < 0.4f && DoorSpot.Lifts(0.2f, pace), $"{stops:F2} s");
        }
        Check("bay hatch: a small lift or a push does nothing", !DoorSpot.Lifts(0.15f, 0f) && !DoorSpot.Lifts(-0.5f, 0f));
        Check("bay hatch: a real one opens it", DoorSpot.Lifts(0.21f, 0.1f));
    }

    private static void Pace()
    {
        Check("pace: a ladder that puts you elsewhere isn't a run for long", ShipSpot.NextPace(0f, 5f, 0.011f) < 1f);
        Check("pace: a picture without time changes nothing", ShipSpot.NextPace(2f, 1f, 0f) == 2f);
    }

    // ---------- The dive hatch ----------

    private static Vector3 Around(Vector3 middle, float radius, double degrees, float y) =>
        new(middle.x + radius * (float)Math.Sin(degrees * Math.PI / 180), y, middle.z + radius * (float)Math.Cos(degrees * Math.PI / 180));

    /// <summary>One whole try with a hand: it comes, closes, turns, and maybe gets lost on the way. Seconds until it opens, or -1.</summary>
    /// <param name="closes">When the grip closes. The hand is there after 0.3 seconds.</param>
    /// <param name="lostFrom">When the headset loses sight of it, for half a second. Below 0: never.</param>
    private static float Turn(float eyes, float fps, float closes, float shake, float lostFrom, float opensHandAt = 9f)
    {
        var grip = new WheelGrip();
        var turn = new HatchTurn();
        var random = new System.Random(7);
        float height = eyes - 0.5f, frozen = 0f;
        Vector3 there = Around(Dive, 0.2f, 20, height), took = default, from = default, last = new(0f, 99f, 0f);
        for (int frame = 0; frame < fps * 4f; frame++)
        {
            float now = frame / fps;
            // Half a metre away at first. Then it turns by 80 degrees a second.
            Vector3 hand = now < 0.3f ? there + new Vector3(0f, 0.15f, 0.9f) * (1f - now / 0.3f) : Around(Dive, 0.2f, 20 + Math.Max(0f, now - 0.45f) * 80f, height);
            hand += new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * (2f * shake);
            bool seen = lostFrom < 0f || now < lostFrom || now > lostFrom + 0.5f;
            Vector3 palm = seen ? hand : last;
            float moved = (palm - last).magnitude;
            if (seen && ShipHands.WasPut(moved, frozen, 1f / fps))
            {
                from += palm - last;
            }
            frozen = seen && moved > 0.0005f ? 0f : frozen + 1f / fps;
            last = palm;
            bool closed = now >= closes && now < opensHandAt;
            bool near = seen && !grip.Holding && HatchSpot.Reach(palm, Dive, eyes) < float.MaxValue;
            if (grip.Step(closed, near, grip.Holding, now, 0.35f))
            {
                turn.Start(0f);
                turn.Take(1, palm);
                took = from = palm;
            }
            else if (grip.Holding && turn.Move(1, took + (palm - from)) == HatchTurn.Feel.Open)
            {
                return now;
            }
        }
        return -1f;
    }

    private static void HatchByHand()
    {
        foreach (float height in new[] { 1.15f, 1.2f, 1.62f, 2.05f })
        foreach (float fps in new[] { 30f, 72f, 90f })
        {
            float eyes = Lower + height;
            float good = Turn(eyes, fps, closes: 0.4f, shake: 0f, lostFrom: -1f), early = Turn(eyes, fps, closes: 0.02f, shake: 0.01f, lostFrom: -1f);
            float late = Turn(eyes, fps, closes: 0.9f, shake: 0.01f, lostFrom: -1f), lost = Turn(eyes, fps, closes: 0.4f, shake: 0.005f, lostFrom: 0.8f);
            Check($"dive hatch: eyes at {height} m, {fps} pictures a second", good > 1f && good < 2.2f && early > 1f && early < 2.2f && late > 1f && late < 2.8f && lost > 1f && lost < 2.6f,
                $"calm {good:F2}, early {early:F2}, late {late:F2}, out of sight {lost:F2} s");
        }
        Check("dive hatch: a hand that lets go halfway opens nothing", Turn(Lower + 1.62f, 72f, 0.4f, 0f, -1f, opensHandAt: 1.2f) < 0f);
        Check("dive hatch: less than half a turn is enough, but not a nudge", HatchTurn.Needed is > 60f and <= 100f);
    }

    /// <summary>A turn around the upright way, as Unity makes it.</summary>
    private static Quaternion Upright(double degrees) =>
        new(0f, (float)Math.Sin(degrees * Math.PI / 360), 0f, (float)Math.Cos(degrees * Math.PI / 360));

    private static void WristOnly()
    {
        Check("wrist: clockwise from above grows", Near(HatchTurn.Twist(Upright(5), 0.0139f), 5f, 0.01f) && Near(HatchTurn.Twist(Upright(-5), 0.0139f), -5f, 0.01f));
        Check("wrist: a new view isn't a turn", HatchTurn.Twist(Upright(30), 0.0139f) == 0f);
        // Tilting a wrist that hangs down turns nothing.
        Check("wrist: a nod isn't one either", Near(HatchTurn.Twist(new Quaternion(0.05f, 0f, 0f, 0.99875f), 0.0139f), 0f, 0.01f));
        foreach (float way in new[] { 1f, -1f })
        {
            var turn = new HatchTurn();
            turn.Start(0f);
            Vector3 palm = Around(Dive, 0.1f, 40, -5f);
            turn.Take(1, palm);
            var random = new System.Random(3);
            int opened = -1;
            for (int i = 1; i <= 72 && opened < 0; i++)
            {
                Vector3 shaken = palm + new Vector3((float)random.NextDouble() - 0.5f, 0f, (float)random.NextDouble() - 0.5f) * 0.02f;
                opened = turn.Move(1, shaken, way * 1.6f) == HatchTurn.Feel.Open ? i : -1;
            }
            Check("wrist: turning only the wrist opens it", opened > 45 && opened < 72, $"after {opened} of 72 pictures");
        }
        var still = new HatchTurn();
        still.Start(0f);
        still.Take(1, Around(Dive, 0.1f, 40, -5f));
        float most = 0f;
        for (int i = 0; i < 2000; i++)
        {
            still.Move(1, Around(Dive, 0.1f, 40, -5f), i % 2 == 0 ? 2f : -2f);
            most = Math.Max(most, Math.Abs(still.Turned));
        }
        Check("wrist: one that trembles doesn't", most < 5f, $"{most:F1}");
        Check("wrist: arm and wrist together don't count twice", HatchTurn.Together(50f, 45f) == 50f && HatchTurn.Together(-50f, -60f) == -60f);
        Check("wrist: against each other, what is left counts", HatchTurn.Together(60f, -10f) == 50f && HatchTurn.Together(0f, 0f) == 0f);
        bool smooth = true;
        for (float a = -100f; a <= 100f; a += 5f)
        for (float b = -100f; b <= 100f; b += 0.5f)
        {
            smooth &= Math.Abs(HatchTurn.Together(a, b + 0.5f) - HatchTurn.Together(a, b)) <= 0.51f;
        }
        Check("wrist: and it never jumps", smooth);
    }

    // ---------- Hands out of sight ----------

    private static void LostHands()
    {
        Check("lost: a quick pull is a pull", !ShipHands.WasPut(0.03f, 0f, 1f / 72f));
        Check("lost: a hand that is suddenly elsewhere was put there", ShipHands.WasPut(0.3f, 0f, 1f / 72f));
        Check("lost: one that comes back has really moved", !ShipHands.WasPut(0.3f, 0.5f, 1f / 72f));
        Check("lost: unless no arm is that long", ShipHands.WasPut(0.6f, 0.5f, 1f / 72f));
    }

    // ---------- How tall you are ----------

    /// <summary>Runs a while at one height, or on the way to it, and counts what happens.</summary>
    private static (int Moves, int Offers) For(StandingHeight stand, float seconds, Func<float, float> head, bool free = true, bool smoke = false, float fps = 72f)
    {
        int moves = 0, offers = 0;
        for (int frame = 1; frame <= seconds * fps; frame++)
        {
            StandingHeight.Then then = stand.Step(1f / fps, head(frame / fps), free, smoke);
            moves += then == StandingHeight.Then.Move ? 1 : 0;
            offers += then == StandingHeight.Then.Offer ? 1 : 0;
        }
        return (moves, offers);
    }

    private static float Sway(float t) => 0.02f * (float)Math.Sin(t * 5f) + 0.01f * (float)Math.Sin(t * 23f);

    private static void Heights()
    {
        foreach (float fps in new[] { 30f, 72f, 90f })
        {
            var stand = new StandingHeight();
            stand.Restart();
            var sits = For(stand, 30f, Sway, fps: fps);
            var rises = For(stand, 6f, t => Math.Min(1f, t) * 0.45f + Sway(t), fps: fps);
            Check($"height: after the helm, standing up puts it right once, at {fps}", sits == (0, 0) && rises == (1, 0) && Near(stand.Offset, -0.45f, 0.03f), $"{rises}, {stand.Offset:F2}");
            var goes = For(stand, 60f, t => 0.45f + Sway(t), fps: fps);
            var ducks = For(stand, 7f, _ => 0f, fps: fps);
            var hides = For(stand, 60f, _ => 0f, smoke: true, fps: fps);
            Check("height: then it stays, also while you duck", goes == (0, 0) && ducks == (0, 0) && hides == (0, 0) && Near(stand.Offset, -0.45f, 0.03f));
        }

        var chairs = new StandingHeight();
        chairs.Restart();
        For(chairs, 3f, _ => 0.45f);
        var again = For(chairs, 25f, Sway);
        Check("height: sitting down again takes that back, without any button", again == (1, 0) && chairs.Offset == 0f, $"{again} {chairs.Offset}");
        var up2 = For(chairs, 3f, _ => 0.45f);
        Check("height: and standing up once more puts it right again", up2 == (1, 0) && Near(chairs.Offset, -0.45f, 0.01f));

        var other = new StandingHeight();
        other.Restart();
        var chair = For(other, 19f, _ => -0.45f);
        var longer = For(other, 120f, _ => -0.45f);
        Check("height: on a real chair it is offered once after 20 seconds, and the view stays", chair == (0, 0) && longer == (0, 1) && other.Offset == 0f, $"{chair} {longer}");
        other.Restart(); // They held the button.
        var fine = For(other, 60f, Sway);
        var up = For(other, 3f, _ => 0.45f);
        Check("height: and after that, standing up works as at the helm", fine == (0, 0) && up == (1, 0));

        var busy = new StandingHeight();
        busy.Restart();
        var swims = For(busy, 60f, _ => 0.5f, free: false);
        var ladder = For(busy, 1.4f, _ => 0.5f);
        Check("height: not while swimming, and the time starts again after that", swims == (0, 0) && ladder == (0, 0));
        var tiptoe = new StandingHeight();
        tiptoe.Restart();
        var jumps = For(tiptoe, 60f, t => t % 2f < 1.2f ? 0.35f : 0.05f);
        var upright = For(tiptoe, 60f, _ => 0.2f);
        Check("height: neither for a hop nor for sitting up straight", jumps == (0, 0) && upright == (0, 0));
        var slouched = new StandingHeight();
        slouched.Restart();
        For(slouched, 3f, _ => 0.32f);
        var taller = For(slouched, 3f, _ => 0.65f);
        Check("height: it can go further when there is more", taller == (1, 0) && Near(slouched.Offset, -0.65f, 0.01f), $"{slouched.Offset:F2}");
    }

    private static void Recentred()
    {
        Check("recentred: all at once the head is where everything is counted from",
            StandingHeight.IsRecentring(new Vector3(0.3f, 0.42f, -0.1f), new Vector3(0.01f, -0.02f, 0.01f)));
        Check("recentred: not by walking there", !StandingHeight.IsRecentring(new Vector3(0.05f, 0f, 0f), new Vector3(0.02f, 0f, 0f)));
        Check("recentred: nor when the headset was lost and found", !StandingHeight.IsRecentring(new Vector3(0.05f, 0f, 0f), new Vector3(0.5f, 0.3f, 0.2f)));
    }

    // ---------- At the helm ----------

    private static void AtTheHelm()
    {
        const float touches = 0.12f, lever = 0.16f, screen = 0.25f;
        int tried = 0, stolen = 0;
        // Everywhere around the wheel where a closing hand takes it: nothing beside it may be faster, unless the hand touches it.
        for (float x = -0.6f; x <= 0.6f; x += 0.04f)
        for (float y = -0.4f; y <= 0.4f; y += 0.04f)
        for (float z = -0.4f; z <= 0.5f; z += 0.04f)
        {
            Vector3 palm = HelmWheelShape.Centre + new Vector3(x, y, z);
            if (!HelmWheelShape.Near(HelmWheelShape.Place(palm), 0f))
            {
                continue;
            }
            tried++;
            stolen += SpotZone.AtHelm(palm, touches, lever) > touches || SpotZone.AtHelm(palm, touches, screen) > touches ? 1 : 0;
        }
        Check("helm: where a hand takes the wheel, it gets the wheel", tried > 100 && stolen == 0, $"{stolen} of {tried}");
        Vector3 knob = LeverRules.Pivot + LeverRules.Way(0f) * LeverRules.Arm;
        Check("helm: elsewhere the lever comes from further away", SpotZone.AtHelm(knob + new Vector3(0.15f, 0f, 0f), touches, lever) == lever);

        // The horn, with the hand at 0.2 m short of the rim and no nearer: as far as an arm gets from the seat.
        var slap = new HornSlap();
        int honks = 0;
        for (int frame = 0; frame < 90; frame++)
        {
            float t = frame / 90f, reach = t < 0.5f ? Mathf.Lerp(0.45f, 0.2f, t / 0.25f) : 0.45f;
            honks += slap.Step(new RimPlace { Across = 0.03f, Up = 0f, Reach = reach }, true, 1f / 90f) ? 1 : 0;
        }
        Check("helm: the horn sounds without leaning forward", honks == 1, $"{honks}");
    }

    // ---------- The laser ----------

    private static void Laser()
    {
        var target = AccessTools.Method(typeof(GUIHand), "UpdateActiveTarget");
        List<CodeInstruction> before = PatchProcessor.GetOriginalInstructions(target), after = LaserReach.Target_Transpiler(before.Select(i => new CodeInstruction(i))).ToList();
        int looks = after.Count(i => i.operand is MethodInfo to && to.DeclaringType == typeof(LaserReach)), changed = 0;
        for (int i = 0; i < Math.Min(before.Count, after.Count); i++)
        {
            changed += Equals(before[i].operand, after[i].operand) ? 0 : 1;
        }
        Check("laser: the game looks ahead once, and that is the one that goes further", looks == 1 && changed == 1 && before.Count == after.Count, $"{looks} looks, {changed} changes");
    }

    // ---------- Bats and cues, for the laser ----------

    private static void OnTheWall()
    {
        var file = GamesWallTests.Open(FoldedTable.Model);
        // How far the model sticks out of its box.
        float Outside(string node, Vector3 middle, Vector3 size, Vector3 joint) => GamesWallTests.Corners(file, node, isOwn: true)
            .Select(corner => HandReach.Beyond(corner - joint - middle, size * 0.5f)).Max(beyond => Math.Max(beyond.x, Math.Max(beyond.y, beyond.z)));
        for (int i = 1; i <= 2; i++)
        {
            float bat = Outside("Bat" + i, WallTouch.BatMiddle, WallTouch.BatSize, FoldedTable.Handle), cue = Outside("Cue" + i, WallTouch.CueMiddle, WallTouch.CueSize, Vector3.zero);
            Check($"wall: the laser finds all of bat {i}", bat <= 0.02f, $"{bat:F3} m outside");
            Check($"wall: and all of cue {i} but its tip", cue <= FoldedTable.CueFrom + 0.01f, $"{cue:F3} m outside");
        }
        Vector3 Hook(string node) => GamesWallTests.Out(file, GamesWallTests.Find(file, node), Vector3.zero);
        float bats = (Hook("Bat1") - Hook("Bat2")).magnitude, cues = Math.Abs(Hook("Cue1").y - Hook("Cue2").y);
        Check("wall: no box reaches into the next one", bats > WallTouch.BatSize.x && cues > WallTouch.CueSize.y, $"{bats:F3} and {cues:F3} m apart");
    }
}
