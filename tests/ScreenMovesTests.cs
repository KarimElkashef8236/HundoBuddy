using System;
using System.Linq;
using HundoBuddy;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddyTests;

/// <summary>How the video screen moves, who sees it, and that it has room in the halls of the games.</summary>
internal static class ScreenMovesTests
{
    private static readonly Vector3 Pilot = new(-0.05f, 1.09f, -23.66f);

    public static void Run()
    {
        ModelFile file = ModelFile.Read(ModelStock.Load(ScreenArm.Model));
        Places();
        ByItself(file);
        InAHand(file);
        Faces(file);
        Readers();
        Halls(file);
    }

    private static void Check(string what, bool ok, string more = "") => Program.Check("video screen: " + what, ok, more);

    private static float Near(System.Random dice, float low, float high) => low + (float)dice.NextDouble() * (high - low);

    private static void Places()
    {
        int place = ScreenArm.Rest;
        string way = ScreenArm.Places[place].Name;
        for (int i = 0; i < ScreenArm.Places.Length; i++)
        {
            place = ScreenArm.After(place);
            way += " " + ScreenArm.Places[place].Name;
        }
        Check("a click goes through all places in turn", way == "Rest Near Behind Both Away Rest" && ScreenArm.Places[ScreenArm.Away].Name == "Away"
            && ScreenArm.Places[ScreenArm.Near].Name == "Near", way);
        Check("after a place of your own it goes to the first one", ScreenArm.After(-1) == ScreenArm.Rest);
        for (place = 0; place < ScreenArm.Places.Length; place++)
        {
            Check($"{ScreenArm.Places[place].Name}: in a headset it is the place that was tried out",
                ScreenArm.PictureOf(place, false) == ScreenArm.Places[place].Picture);
        }
        foreach (int one in new[] { ScreenArm.Rest, ScreenArm.Near })
        {
            Vector3 wanted = ScreenArm.PictureOf(one, true);
            foreach (float z in new[] { -23.66f, -24.0f })
            {
                Vector3 at = ScreenArm.PictureAt(ScreenArm.Towards(wanted, new Vector3(-0.05f, 1.05f, z)));
                float off = new Vector2(at.x - wanted.x, at.z - wanted.z).magnitude;
                Check($"on a monitor the arm brings it further to the bow: {one}, eyes at {z}", off < 0.03f && at.z < -23.8f, off.ToString("0.000"));
            }
        }
        Check("on a monitor the other places are the same", ScreenArm.PictureOf(2, true) == ScreenArm.Places[2].Picture
            && ScreenArm.PictureOf(ScreenArm.Away, true) == ScreenArm.Places[ScreenArm.Away].Picture);
    }

    private static ArmPose PoseOf(int place) => ScreenArm.Towards(ScreenArm.Places[place].Picture, ScreenArm.Places[place].Eyes);

    // ---------- By itself ----------

    private static void ByItself(ModelFile file)
    {
        const float Fastest = 40f, Gain = 45f;
        float longest = 0f, jump = 0f, jerk = 0f, closest = 9f, over = 0f;
        bool arrives = true;
        string nearest = "";
        foreach (float rate in new[] { 45f, 90f })
        {
            for (int from = 0; from < ScreenArm.Places.Length; from++)
            {
                for (int to = 0; to < ScreenArm.Places.Length; to++)
                {
                    ArmPose pose = PoseOf(from), goal = PoseOf(to), start = pose;
                    float speed = 0f, time = 0f, before = 0f;
                    while (ScreenMoves.Apart(pose, goal) > 0f && time < 20f)
                    {
                        ArmPose next = ScreenMoves.Swing(pose, goal, ref speed, 1f / rate, Fastest, Gain);
                        float went = ScreenMoves.Apart(pose, next) * rate;
                        jump = Mathf.Max(jump, went);
                        jerk = Mathf.Max(jerk, Mathf.Abs(went - before) * rate);
                        over = Mathf.Max(over, ScreenMoves.Apart(start, next) - ScreenMoves.Apart(start, goal));
                        before = went;
                        pose = next;
                        time += 1f / rate;
                        float gap = ScreenMoves.Gap(pose, Pilot);
                        if (gap < closest)
                        {
                            (closest, nearest) = (gap, $"{ScreenArm.Places[from].Name} to {ScreenArm.Places[to].Name}");
                        }
                    }
                    ScreenMoves.Swing(pose, goal, ref speed, 1f / rate, Fastest, Gain);
                    arrives &= time < 20f && speed == 0f;
                    longest = Mathf.Max(longest, time);
                }
            }
        }
        Check("by itself it comes to every place from every other one, and rests there", arrives && over < 0.01f, over.ToString());
        Check("slowly, but nobody waits long for it", jump <= Fastest + 0.1f && longest is > 2f and < 7f, $"{jump:0.0} degrees a second, {longest:0.0} s");
        Check("with a soft start and end", jerk < Gain * 2.5f, jerk.ToString("0"));
        Check("on the way it stays out of the pilot's face, so it never gets stuck before it", closest > 0.35f, $"{closest:0.00} m, {nearest}");
        // From wherever a hand has left it, a click brings it to every place, whoever's face is about.
        System.Random dice = new(5);
        int stuck = 0, tried = 0, round = 0;
        float least = 9f;
        string where = "";
        for (int i = 0; i < 1500; i++)
        {
            Vector3 eyes = i % 2 == 0 ? Pilot : new Vector3(Near(dice, -0.6f, 0.4f), Near(dice, 1.2f, 1.6f), Near(dice, -23.0f, -21.8f));
            Vector3 bar = new(Near(dice, 0f, 1.7f), 1.25f, Near(dice, -24.3f, -22.4f));
            ArmPose pose = ScreenArm.Towards(ScreenMoves.Pulled(bar, i % 4 < 2 ? -1 : 1, eyes), eyes, Near(dice, -165f, 30f)), before = pose;
            ArmPose goal = PoseOf(i % ScreenArm.Places.Length);
            if (ScreenMoves.Gap(pose, eyes) < 0.3f || ScreenMoves.Gap(pose, Pilot) < 0.3f || ScreenMoves.Gap(goal, eyes) < 0.3f)
            {
                continue;
            }
            tried++;
            bool hasStopped = false;
            var arm = new ScreenSwing();
            arm.Start(pose);
            for (int step = 0; step < 1800 && ScreenMoves.Apart(arm.Pose, goal) > 0f; step++)
            {
                hasStopped |= !arm.Step(goal, eyes, 1f / 60f);
                least = Mathf.Min(least, Mathf.Min(ScreenMoves.Gap(arm.Pose, eyes), ScreenMoves.Gap(arm.Pose, Pilot)));
            }
            round += hasStopped ? 1 : 0;
            if (ScreenMoves.Apart(arm.Pose, goal) > 0f)
            {
                stuck++;
                where = $"{before.Shoulder:0}/{before.Elbow:0} to {ScreenArm.Places[i % ScreenArm.Places.Length].Name}, eyes {eyes}";
            }
        }
        // One in a thousand waits: stretched out as far as it goes, right beside a head that never moves.
        Check("from wherever a hand has left it, it finds a way to every place", stuck * 1000 < tried && tried > 700 && round > 20,
            $"{stuck} of {tried} stuck, {round} went round, {where}");
        Check("and on none of them does it come into a face", least >= 0.3f, least.ToString("0.000"));

        // Somebody stands right where it belongs. It waits before them, and comes when they go.
        var waits = new ScreenSwing();
        ArmPose there = PoseOf(ScreenArm.Near);
        Vector3 inTheWay = ScreenArm.PictureAt(there) + new Vector3(0f, 0.1f, 0f);
        waits.Start(ScreenArm.Folded);
        float nearestFace = 9f, paces = 0f;
        for (int step = 0; step < 3600; step++)
        {
            ArmPose was = waits.Pose;
            waits.Step(there, inTheWay, 1f / 60f);
            paces += step > 1800 ? ScreenMoves.Apart(was, waits.Pose) : 0f;
            nearestFace = Mathf.Min(nearestFace, ScreenMoves.Gap(waits.Pose, inTheWay));
        }
        Check("it waits for somebody who stands where it belongs, and doesn't go to and fro before them", nearestFace >= 0.3f && paces < 1f,
            $"{nearestFace:0.00} m, {paces:0.0} degrees");
        for (int step = 0; step < 900; step++)
        {
            waits.Step(there, Pilot, 1f / 60f);
        }
        Check("and comes when they have gone", ScreenMoves.Apart(waits.Pose, there) == 0f);
        float still = 0f;
        ArmPose rest = PoseOf(0), same = ScreenMoves.Swing(rest, rest, ref still, 0.01f, Fastest, Gain);
        Check("where it belongs it doesn't move at all", ScreenMoves.Apart(rest, same) == 0f && still == 0f);
        still = 30f;
        ArmPose late = ScreenMoves.Swing(rest, PoseOf(4), ref still, 3f, Fastest, Gain);
        Check("a picture that took three seconds doesn't throw it past its place",
            ScreenMoves.Apart(late, PoseOf(4)) <= ScreenMoves.Apart(rest, PoseOf(4)) && ScreenArmTests.IsAllowed(late));
    }

    // ---------- In a hand ----------

    private static void InAHand(ModelFile file)
    {
        System.Random dice = new(9);
        float off = 0f, missed = 0f, aside = 0f;
        int asked = 0;
        for (int i = 0; i < 6000; i++)
        {
            ArmPose any = new(Near(dice, -165f, 30f), Near(dice, 20f, 168f), Near(dice, -95f, 95f), Near(dice, -10f, 18f));
            int side = i % 2 == 0 ? -1 : 1;
            off = Mathf.Max(off, (ScreenMoves.BarAt(any, side) - ScreenArmTests.Placed(file, side < 0 ? "GripLeft" : "GripRight", any).Single()).magnitude);

            // Where that bar is, somebody pulls it who looks at it from a place of their own.
            Vector3 bar = ScreenMoves.BarAt(any, side), eyes = new(Near(dice, -0.8f, 0.6f), Near(dice, 0.9f, 1.5f), Near(dice, -24.2f, -22.2f));
            ArmPose pose = ScreenArm.Towards(ScreenMoves.Pulled(bar, side, eyes), eyes, any.Shoulder);
            bool isFree = pose.Shoulder is > ScreenArm.ShoulderLow and < ScreenArm.ShoulderHigh && Mathf.Abs(pose.Pan) < ScreenArm.PanMost
                && pose.Elbow is > ScreenArm.ElbowLow + 0.01f and < ScreenArm.ElbowHigh - 0.01f;
            Vector3 there = ScreenMoves.BarAt(pose, side);
            if (!isFree || new Vector2(eyes.x - bar.x, eyes.z - bar.z).magnitude < 0.60f)
            {
                continue;
            }
            asked++;
            missed = Mathf.Max(missed, new Vector2(there.x - bar.x, there.z - bar.z).magnitude);
            Vector3 way = eyes - ScreenArm.PictureAt(pose);
            way.y = 0f;
            aside = Mathf.Max(aside, 1f - Vector3.Dot(ScreenArm.Way(ScreenArm.Facing + pose.Shoulder + pose.Elbow + pose.Pan), way.normalized));
        }
        Check("the bars are where the model has them", off < 1e-3f, off.ToString("0.0000"));
        Check("a hand that pulls a bar has it in the hand, wherever it goes", missed < 0.012f && asked > 800, $"{missed:0.000} m, {asked} places");
        Check("and the picture looks at whoever pulls", aside < 1e-4f, aside.ToString("0.00000"));
        Vector3 at = new(0.6f, 1.25f, -23.4f);
        Check("the palm may be anywhere along the bar", ScreenMoves.Miss(at + new Vector3(0f, 0.04f, 0f), at) == 0f
            && Mathf.Abs(ScreenMoves.Miss(at + new Vector3(0.1f, 0f, 0f), at) - 0.1f) < 1e-5f && ScreenMoves.Miss(at + new Vector3(0f, -0.3f, 0f), at) > 0.2f);

        // Behind the post, where the arm can't go. A hand that trembles there doesn't throw it from one side to the other.
        ArmPose now = PoseOf(ScreenArm.Away);
        float without = now.Shoulder;
        int sides = 0, thrown = 0;
        for (int i = 0; i < 1440; i++)
        {
            float round = i * 0.25f * Mathf.Deg2Rad, trembles = i % 2 * 0.03f;
            Vector3 hand = ScreenArm.Ceiling + new Vector3(Mathf.Cos(round) * 0.6f + trembles, 0f, Mathf.Sin(round) * 0.6f - trembles);
            Vector3 eyes = new(-0.05f, 1.09f, -22.9f);
            ArmPose next = ScreenArm.Towards(hand, eyes, now.Shoulder), plain = ScreenArm.Towards(hand, eyes);
            sides += Mathf.Abs(next.Shoulder - now.Shoulder) > 100f ? 1 : 0;
            thrown += Mathf.Abs(plain.Shoulder - without) > 100f ? 1 : 0;
            (now, without) = (next, plain.Shoulder);
        }
        Check("a trembling hand behind the post doesn't throw the arm to and fro", sides <= 1 && thrown > 2, $"{sides}, else {thrown}");

        ArmPose slow = PoseOf(4), goal = PoseOf(1);
        ArmPose one = ScreenMoves.Follow(slow, goal, 1f / 90f, 0.06f, 400f);
        Check("in a hand it is never faster than it may be", ScreenMoves.Apart(slow, one) <= 400f / 90f + 0.01f);
        for (int i = 0; i < 90; i++)
        {
            slow = ScreenMoves.Follow(slow, goal, 1f / 90f, 0.06f, 400f);
        }
        Check("and within a second it is where the hand is", ScreenMoves.Apart(slow, goal) < 0.1f, ScreenMoves.Apart(slow, goal).ToString());
    }

    // ---------- Faces ----------

    private static void Faces(ModelFile file)
    {
        System.Random dice = new(33);
        float tooFar = 0f, tooNear = 0f;
        for (int i = 0; i < 120; i++)
        {
            ArmPose pose = new(Near(dice, -165f, 30f), Near(dice, 20f, 168f), Near(dice, -95f, 95f), Near(dice, -10f, 18f));
            Vector3[] all = new[] { "Case", "Head", "Link1", "Link2", "Drop" }.SelectMany(part => ScreenArmTests.Placed(file, part, pose)).ToArray();
            for (int k = 0; k < 5; k++)
            {
                Vector3 face = ScreenArm.PictureAt(pose) + new Vector3(Near(dice, -0.6f, 0.6f), Near(dice, -0.4f, 0.4f), Near(dice, -0.6f, 0.6f));
                float real = all.Min(p => (p - face).magnitude), said = ScreenMoves.Gap(pose, face);
                tooFar = Mathf.Max(tooFar, said - real);
                tooNear = Mathf.Max(tooNear, real - said);
            }
        }
        Check("how far a face is from it is as with the model, or a little on the safe side", tooFar < 0.02f && tooNear < 0.16f, $"{tooFar:0.000} {tooNear:0.000}");

        ArmPose rest = PoseOf(ScreenArm.Rest), near = PoseOf(ScreenArm.Near);
        Vector3 before = ScreenArm.PictureAt(near) + new Vector3(-0.1f, 0f, 0f);
        Check("it stops before a face, and may always go away from one", !ScreenMoves.IsClear(rest, near, before, 0.3f)
            && ScreenMoves.IsClear(near, rest, before, 0.3f) && ScreenMoves.IsClear(rest, near, Pilot, 0.3f));

        // Whatever the pilot does with the hand, the case never comes into their face.
        float least = 9f;
        for (int i = 0; i < 4000; i++)
        {
            Vector3 bar = new(Near(dice, -0.6f, 1.6f), 1.25f, Near(dice, -24.3f, -22.4f));
            ArmPose pose = ScreenArm.Towards(ScreenMoves.Pulled(bar, i % 2 == 0 ? -1 : 1, Pilot), Pilot, rest.Shoulder);
            if (ScreenMoves.IsClear(rest, pose, Pilot, 0.3f))
            {
                least = Mathf.Min(least, ScreenMoves.Gap(pose, Pilot));
            }
        }
        Check("a pulled screen never comes into the pilot's face", least >= 0.3f, least.ToString("0.00"));
    }

    // ---------- Whom it looks at, and who sees it ----------

    private static void Readers()
    {
        Vector3 rest = ScreenArm.Places[0].Picture;
        Check("it turns after the pilot and after whoever stands behind", ScreenMoves.IsReader(rest, Pilot)
            && ScreenMoves.IsReader(rest, new Vector3(-0.1f, 1.5f, -22.2f)));
        Check("but not after somebody in it, on the deck below or behind the bridge", !ScreenMoves.IsReader(rest, rest + new Vector3(0.1f, 1.2f, 0.1f))
            && !ScreenMoves.IsReader(rest, new Vector3(-0.1f, -1.4f, -22.2f)) && !ScreenMoves.IsReader(rest, new Vector3(-0.1f, 1.5f, -16f)));
        float off = ScreenMoves.Off(rest, Pilot, new Vector3(rest.x, ScreenArm.Height, rest.z + 1f));
        Check("a quarter of the way round is about 90 degrees", off is > 80f and < 100f, off.ToString("0"));
        Check("a head that only looks about doesn't turn it", ScreenMoves.Off(rest, Pilot, Pilot + new Vector3(0.05f, 0.06f, 0.08f)) < 12f);

        Vector3 eyes = Vector3.zero, picture = new(0f, 0f, 2f), here = new(0f, 0f, -1f);
        bool Sees(float turn, Vector3 front) =>
            ScreenMoves.IsInView(eyes, new Vector3(Mathf.Sin(turn * Mathf.Deg2Rad), 0f, Mathf.Cos(turn * Mathf.Deg2Rad)), picture, front, 0.24f);
        Check("a picture before you is in view, also at the edge", Sees(0f, here) && Sees(50f, here) && Sees(-50f, here));
        Check("one beside or behind you isn't, and neither is one that you see from behind", !Sees(75f, here) && !Sees(180f, here)
            && !Sees(0f, new Vector3(0f, 0f, 1f)) && !Sees(0f, new Vector3(1f, 0f, 0f)));
        (_, Vector3 wall, float turned) = ScreenArm.Walls[0];
        Check("on the wall it turns to whoever stands before it", ScreenMoves.IsBeforeWall(wall, turned, new Vector3(0.5f, 1.5f, -13f)));
        Check("not to somebody behind that wall or on the lower deck", !ScreenMoves.IsBeforeWall(wall, turned, new Vector3(0.5f, 1.5f, -18f))
            && !ScreenMoves.IsBeforeWall(wall, turned, new Vector3(0.5f, -1.2f, -13f)));

        Vector3 onMonitor = new(-0.05f, 1.05f, -23.9f);
        Vector3 Way(float port, float up) => new(Mathf.Sin(port * Mathf.Deg2Rad) * Mathf.Cos(up * Mathf.Deg2Rad), Mathf.Sin(up * Mathf.Deg2Rad),
            -Mathf.Cos(port * Mathf.Deg2Rad) * Mathf.Cos(up * Mathf.Deg2Rad));
        Vector3 there = ScreenArm.PictureAt(ScreenArm.Towards(ScreenArm.PictureOf(ScreenArm.Rest, true), onMonitor));
        Check("the pilot on a monitor means it when they look as far to port as they can", ScreenMoves.LooksAside(onMonitor, Way(60f, 0f), there));
        Check("and not when they look ahead, at the radio or to starboard", !ScreenMoves.LooksAside(onMonitor, Way(0f, 0f), there)
            && !ScreenMoves.LooksAside(onMonitor, Way(45f, -35f), there) && !ScreenMoves.LooksAside(onMonitor, Way(-60f, 0f), there)
            && !ScreenMoves.LooksAside(onMonitor, Way(60f, -40f), there));
    }

    // ---------- The halls ----------

    private static void Halls(ModelFile file)
    {
        Vector3[] shell = ScreenArmTests.Shape(file, "Case").Places;
        Vector3 floor = new(HallRoom.MiddleX, HallRoom.Floor, HallRoom.MiddleZ);
        // Behind the housing there is only what holds the screen. That is in the wall.
        float beside = shell.Where(p => p.z > -ScreenMoves.Housing + 0.004f).Max(p => Mathf.Abs(p.x));
        float back = shell.Where(p => Mathf.Abs(p.x) > 0.06f).Max(p => p.z);
        Check("only the neck and the cable are behind the housing", beside < 0.045f && Mathf.Abs(back + ScreenMoves.Housing) < 0.003f, $"{beside:0.000} {back:0.0000}");

        for (int end = 0; end < 2; end++)
        {
            float way = end == 0 ? 1f : -1f;
            foreach (bool isOnWall in new[] { true, false })
            {
                ScreenMoves.Spot spot = ScreenMoves.InHall(end, isOnWall);
                // Unity turns about x first and then about y.
                Vector3 Put(Vector3 p) => spot.At + ScreenArmTests.Turned(ScreenArmTests.Tilted(p * spot.Size, spot.Lean), spot.Turn);
                Vector3[] all = shell.Select(Put).ToArray();
                Vector3 picture = Put(new Vector3(0f, 0f, -ScreenArm.Before)), look = Put(new Vector3(0f, 0f, -1f)) - Put(Vector3.zero);
                string name = $"the hall, end {end}, {(isOnWall ? "on the wall" : "in the air")}";
                Check($"{name}: it looks at the table", look.x * way < 0f && Mathf.Abs(look.z) < 1e-3f && look.y <= 1e-4f, look.ToString("0.00"));
                float low = all.Min(p => p.y), high = all.Max(p => p.y), left = all.Min(p => p.z), right = all.Max(p => p.z);
                if (isOnWall)
                {
                    // The painted field beside the score board goes from 1.045 to 2.72 m from the middle, and from 0.96 to 2.28 m over the floor.
                    Check($"{name}: it is in the free field beside the board", low > 0.96f && high < 2.28f && Mathf.Min(Mathf.Abs(left), Mathf.Abs(right)) > 0.97f
                        && Mathf.Max(Mathf.Abs(left), Mathf.Abs(right)) < 2.72f, $"{low:0.00}..{high:0.00}, {left:0.00}..{right:0.00}");
                    for (int board = 0; board < 2; board++)
                    {
                        V3 other = PoolBoardLayout.Place(TablePlan.Of(TableSize.Pool9), board, false, out _);
                        bool isHere = other.x * way > 0;
                        Check($"{name}: and not on the pool's score board {board}", !isHere || other.y * spot.At.z < 0, $"{other.y:0.00} {spot.At.z:0.00}");
                    }
                    float wall = (HallRoom.Right - HallRoom.Left) * 0.5f, hollow = wall - Mathf.Abs(Put(new Vector3(0f, 0f, -ScreenMoves.Housing)).x);
                    Check($"{name}: its housing touches the wall", hollow is > -0.001f and < 0.02f, hollow.ToString("0.000"));
                    Check($"{name}: the picture is before the wall, and not far", wall - Mathf.Abs(picture.x) is > 0.1f and < 0.2f, picture.ToString("0.00"));
                    Check($"{name}: it is below the slope of the dark hall", high + HallRoom.Floor < TennisShapes.HallEaves, high.ToString("0.00"));
                    continue;
                }
                float inside = all.Min(p =>
                {
                    Vector3 at = p + floor;
                    float side = Mathf.Abs(at.x) - TennisShapes.HallSlope, reach = (at.x < 0f ? -TennisShapes.HallLeft : TennisShapes.HallRight) - TennisShapes.HallSlope;
                    float ceiling = TennisShapes.HallTop - (TennisShapes.HallTop - TennisShapes.HallEaves) * Mathf.Max(0f, side / reach);
                    float walls = Mathf.Min(Mathf.Min(at.x - TennisShapes.HallLeft, TennisShapes.HallRight - at.x),
                        Mathf.Min(at.z - TennisShapes.HallBack, TennisShapes.HallFront - at.z));
                    return Mathf.Min(walls, ceiling - at.y);
                });
                Check($"{name}: all of it is within the small dark hall", inside > 0.03f, inside.ToString("0.000"));
                Check($"{name}: nobody bumps their head, and it is beside the score board", low > 1.9f && Mathf.Min(Mathf.Abs(left), Mathf.Abs(right)) > 0.68f,
                    $"{low:0.00}, {left:0.00}..{right:0.00}");
            }
            ScreenMoves.Spot here = ScreenMoves.InHall(end, true), across = ScreenMoves.InHall(1 - end, true);
            Check($"the hall, end {end}: the other one is opposite", (here.At + across.At - new Vector3(0f, 2f * here.At.y, 0f)).magnitude < 1e-4f);
        }
        // The table at 2960, what lies on it at 2966, the walls of the room at 2972, flat shadows after that, the dark halls at 2990.
        int film = ScreenLook.FilmOrder, its = ScreenLook.HallOrder + 2, sheet = ScreenLook.SheetOrder;
        Check("the film is drawn after the game's fog and its own case, and before the walls of the halls",
            film > 2500 && film < 2972 && its < film && sheet > 2000 && sheet < 2500, $"{sheet} {its} {film}");
    }
}
