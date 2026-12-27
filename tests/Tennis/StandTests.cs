using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HundoBuddy;
using HundoBuddy.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

/// <summary>Standing at the table, both hands and their buttons, as far as that works without the game.</summary>
internal static class StandTests
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly Vector3 Up = new(0f, 1f, 0f), Ahead = new(0f, 0f, 1f), Right = new(1f, 0f, 0f);
    private static readonly Vector3 Table = new(-0.05f, -0.05f, -1.43f);
    private static readonly Side[] Ends = { Side.A, Side.B };
    private static readonly bool[] Both = { false, true };

    private static System.Random _random;

    public static void Run()
    {
        _random = new System.Random(4711);
        Height();
        Places();
        Heading();
        WalkingCopy();
        Stick();
        Lock();
        Menu();
        Grips();
        GripText();
        Tuning();
        InTheHand();
        Palm();
        FreeHand();
        Buzzing();
        Outside();
        NobodyThere();
    }

    // ---------- Standing ----------

    private static void Height()
    {
        float Eyes(float zero, float head, float table = 0f) => StandSums.Height(zero, head, table) + head - StandSums.Floor;
        Check("stand: your eyes are as high over the ship's floor as over your own", Near(Eyes(1.62f, 0.03f), 1.65f) && Near(Eyes(1.62f, -0.4f), 1.22f));
        Check("stand: a headset that lay on a desk at the start doesn't matter", Near(Eyes(0.75f, 0.9f), 1.65f));
        Check("stand: a zero on the floor itself is fine, too", Near(Eyes(0f, 1.7f), 1.7f));
        Check("stand: without a known floor you are of usual height", new[] { float.NaN, 0f, -3f, 7f, float.PositiveInfinity }.All(zero => Near(Eyes(zero, 0.05f), StandSums.UsualEyes)));
        Check("stand: a higher table puts you lower", Near(Eyes(1.62f, 0f, 0.1f), 1.52f) && Near(Eyes(1.62f, 0f, -0.2f), 1.82f));
    }

    private static void Places()
    {
        bool onSpot = true, ownEnd = true, facing = true, right = true, high = true;
        foreach (Side end in Ends)
        {
            foreach (bool changed in Both)
            {
                for (int i = 0; i < 100; i++)
                {
                    bool isLeft = StandSums.IsLeft(end, changed);
                    Quaternion way = StandSums.Turn(StandSums.Yaw(isLeft));
                    var head = new Vector3(Between(-1.5f, 1.5f), Between(-0.5f, 0.3f), Between(-1.5f, 1.5f));
                    Vector3 rig = StandSums.RigFor(StandSums.Spot(isLeft), head, way, StandSums.Height(1.6f, head.y, 0f));
                    Vector3 there = rig + way * head, spot = StandSums.Spot(isLeft);
                    onSpot &= Near(there.x, spot.x) && Near(there.z, spot.z);
                    // The same in the axes of the table, which has turned round with the ends.
                    var toTable = new ToTable(rig, way, Table, StandSums.Turn(changed ? 270f : 90f));
                    V3 court = TennisAxes.ToCourt(toTable.Point(head)), ahead = TennisAxes.ToCourt(toTable.Direction(Ahead));
                    V3 aside = TennisAxes.ToCourt(toTable.Direction(Right));
                    double sign = Sides.Sign(end);
                    ownEnd &= Math.Abs(court.x - sign * 2.12) < 1e-4 && Math.Abs(court.y) < 1e-4;
                    facing &= Math.Abs(ahead.x + sign) < 1e-5;
                    right &= Math.Abs(aside.y + sign) < 1e-5;
                    // The table top is 0.76 m over the floor, and the court's zero.
                    high &= Math.Abs(court.z - (1.6 + head.y - 0.76)) < 1e-4;
                }
            }
        }
        Check("stand: the head comes to its spot from everywhere in your room", onSpot);
        Check("stand: everybody is at the own end, also after the ends were changed", ownEnd);
        Check("stand: straight ahead is the friend's end", facing);
        Check("stand: your right is the table's right", right);
        Check("stand: the table is 76 cm high, as measured with your own eyes", high);
    }

    private static void Heading()
    {
        bool good = true;
        foreach (float yaw in new[] { 0f, 35f, 90f, 179f, -120f })
        {
            foreach (float pitch in new[] { 0f, 40f, 80f, 90f, -60f, -90f })
            {
                Quaternion head = StandSums.Turn(yaw) * About(Right, pitch);
                double off = (StandSums.Heading(head) - yaw) * Math.PI / 180;
                good &= Math.Abs(Math.Sin(off)) < 0.001 && Math.Cos(off) > 0;
            }
        }
        Check("stand here: the way you look counts, also when you look at the floor", good);
    }

    private static void WalkingCopy()
    {
        bool inside = true, eyes = true;
        for (int i = 0; i < 2000; i++)
        {
            bool isLeft = i % 2 == 0;
            var head = new Vector3(Between(-6f, 6f), 0.8f, Between(-9f, 6f));
            foreach (Vector3 place in new[] { StandSums.OnFloor(head.x, head.z, isLeft), StandSums.ToSend(head, isLeft) })
            {
                inside &= place.y == StandSums.StandInHeight && place.z >= -3.2f && place.z <= 0.3f
                    && (isLeft ? place.x >= -2.56f && place.x <= -1.45f : place.x >= 1.35f && place.x <= 2.34f);
            }
        }
        foreach (bool isLeft in Both)
        {
            Vector3 head = StandSums.Spot(isLeft), sent = StandSums.ToSend(head, isLeft);
            Vector3 seen = sent + StandSums.Turn(StandSums.Yaw(isLeft)) * new Vector3(0f, 0f, HandSync.AvatarEyes.z);
            eyes &= Near(seen.x, head.x) && Near(seen.z, head.z);
        }
        Check("stand: your walking copy is never in a wall or in the table", inside);
        Check("stand: friends see your avatar's eyes where yours are", eyes);
    }

    private static void Stick()
    {
        float Way(int fps, float seconds, out float fastest)
        {
            Vector2 speed = Vector2.zero;
            float way = fastest = 0f;
            for (int i = 0; i < seconds * fps; i++)
            {
                speed = StandSums.Ease(speed, new Vector2(0f, 1f), 1f / fps);
                way += speed.y / fps;
                fastest = Math.Max(fastest, speed.y);
            }
            return way;
        }
        float slow = Way(36, 1f, out float slowTop), fast = Way(120, 1f, out float fastTop);
        Check("stick: at most 1.2 m/s, and nearly the same way at any frame rate", Near(slowTop, 1.2f) && Near(fastTop, 1.2f)
            && Math.Abs(slow - fast) < 0.02f && Math.Abs(fast - 1.14f) < 0.02f, $"{slow:0.000} and {fast:0.000} m in a second");
        Check("stick: a stick that doesn't quite rest does nothing", StandSums.Ease(Vector2.zero, new Vector2(0.1f, -0.12f), 0.01f) == Vector2.zero);
        Vector2 stopping = new(1.2f, 0f);
        for (int i = 0; i < 10; i++)
        {
            stopping = StandSums.Ease(stopping, Vector2.zero, 0.011f);
        }
        Check("stick: letting go stops you within a tenth of a second", stopping == Vector2.zero);

        bool inside = true, back = true;
        for (int i = 0; i < 400; i++)
        {
            bool isLeft = i % 2 == 0;
            Vector3 head = StandSums.Spot(isLeft), step = new(Between(-0.05f, 0.05f), 0f, Between(-0.05f, 0.05f));
            for (int k = 0; k < 200; k++)
            {
                head += StandSums.Step(head, step, isLeft);
            }
            inside &= head.z >= -3.2001f && head.z <= 0.3001f && (isLeft ? head.x >= -3.0201f && head.x <= -1.4499f : head.x >= 1.3499f && head.x <= 2.9201f);
            var outside = new Vector3(isLeft ? -0.9f : 0.8f, 0f, 1.5f);
            Vector3 in1 = StandSums.Step(outside, new Vector3(isLeft ? -0.02f : 0.02f, 0f, -0.02f), isLeft);
            Vector3 out1 = StandSums.Step(outside, new Vector3(isLeft ? 0.02f : -0.02f, 0f, 0.02f), isLeft);
            back &= Near(Math.Abs(in1.x), 0.02f) && Near(in1.z, -0.02f) && out1 == Vector3.zero && StandSums.Step(outside, Vector3.zero, isLeft) == Vector3.zero;
        }
        Check("stick: never into the wall or the table", inside);
        Check("stick: somebody who leans over the table isn't pushed back, only not further", back);
    }

    // ---------- Never locked in ----------

    private static void Lock()
    {
        Check("lock: only while all is well", StandSums.MayLock(true, false, false, true));
        Check("lock: one thing that isn't, and the buttons are free", !StandSums.MayLock(false, false, false, true) && !StandSums.MayLock(true, true, false, true)
            && !StandSums.MayLock(true, false, true, true) && !StandSums.MayLock(true, false, false, false));
    }

    private static void Menu()
    {
        // Holds a button from one second to another, and says when and how often the menu opened.
        int Opens(int fps, Func<double, bool> held, Func<double, bool> pressed, Func<double, bool> locked, out double at, double until = 4)
        {
            var menu = new MenuHold();
            int opened = 0;
            at = -1;
            for (double t = 0; t < until; t += 1.0 / fps)
            {
                if (menu.Step(held(t), pressed(t), locked(t), 1.0 / fps))
                {
                    opened++;
                    at = t;
                }
            }
            return opened;
        }
        bool Never(double t) => false;
        bool Always(double t) => true;
        bool good = true;
        foreach (int fps in new[] { 36, 72, 90, 120 })
        {
            good &= Opens(fps, t => t > 1, Never, Always, out double at) == 1 && at > 1.55 && at < 1.66;
        }
        Check("menu: Y or B held for 0.6 seconds opens it once, at any frame rate", good);
        Check("menu: a short press in the heat of a rally doesn't", Opens(90, t => t % 0.7 < 0.5, Never, Always, out _) == 0);
        Check("menu: the B that closes the menu doesn't open it again", Opens(90, t => t > 0.5 && t < 3, Never, t => t < 0.2 || t > 1, out _) == 0);
        Check("menu: but the next one does", Opens(90, t => (t > 0.5 && t < 1.5) || t > 2, Never, t => t < 0.2 || t > 1, out double next) == 1 && next > 2.5);
        Check("menu: SteamVR's own menu button needs no holding", Opens(90, Never, t => t > 1, Always, out double now) == 1 && now < 1.05);
        Check("menu: while the game has its buttons, it is the game's business", Opens(90, t => t > 1, t => t > 1, Never, out _) == 0);
        var hitch = new MenuHold();
        hitch.Step(false, false, true, 0.01);
        Check("menu: one long frame isn't holding a button", !hitch.Step(true, false, true, 5) && hitch.Share > 0.1f && hitch.Share < 0.2f);

        // The pool waited for a full ring, which never came: it is empty again in the very step that says so.
        var hold = new MenuHold();
        hold.Step(false, false, true, 0.01);
        float most = 0f;
        int opened = 0;
        for (int i = 0; i < 100; i++)
        {
            opened += hold.Step(true, false, true, 0.01) ? 1 : 0;
            most = Math.Max(most, hold.Share);
        }
        Check("menu: only Step says that it was held long enough, and the ring is never quite full", opened == 1 && most > 0.95f && most < 1f && !hold.WasPressed);
        hold.Step(false, false, true, 0.01);
        Check("menu: SteamVR's own menu button is told apart from Y and B", hold.Step(false, true, true, 0.01) && hold.WasPressed);

        // The hand that holds the cue's bridge presses Y as well.
        var tight = new MenuHold();
        tight.Step(false, false, true, 0.01, true);
        bool isQuiet = true;
        for (int i = 0; i < 300; i++)
        {
            isQuiet &= !tight.Step(true, false, true, 0.01, i < 150) && tight.Share == 0f; // The bridge is gone after half of it.
        }
        Check("menu: what a tight hand presses counts for nothing, also when it is still held afterwards", isQuiet);
        tight.Step(false, false, true, 0.01);
        opened = 0;
        for (int i = 0; i < 100; i++)
        {
            opened += tight.Step(true, false, true, 0.01) ? 1 : 0;
        }
        Check("menu: once it was let go, it counts again", opened == 1);
        tight.Step(false, false, true, 0.01, true);
        tight.Step(true, false, true, 0.01, true);
        Check("menu: SteamVR's own menu button works even then", tight.Step(true, true, true, 0.01, true) && tight.WasPressed);
    }

    // ---------- The bat in the hand ----------

    private static void Grips()
    {
        BatGrip right = BatGrip.Start(false), left = BatGrip.Start(true);
        Vector3 tip = right.Way * Up, red = right.Way * Ahead;
        Check("grip: the handle points ahead and a little up", Near(tip.x, 0f) && Math.Abs(tip.y - 0.352f) < 0.001f && Math.Abs(tip.z - 0.936f) < 0.001f, tip.ToString("0.000"));
        Check("grip: the red side is where the palm faces", Near(red, new Vector3(-1f, 0f, 0f)) && Near(left.Way * Ahead, new Vector3(1f, 0f, 0f)));
        Check("grip: the left hand is the mirror image", Near(left.Handle.x, -right.Handle.x) && Near(left.Way * Up, tip) && Near(left.Blade.y, right.Blade.y));
        Check("grip: the blade is 11 cm from the middle of the handle, its end 5 cm the other way",
            Near((right.Blade - right.Handle).magnitude, 0.11f) && Near((right.HandleEnd - right.Blade).magnitude, 0.164f));

        // Like a pen: the same side to the palm, the tip down past the fingers, and the neck between thumb and first finger.
        foreach (bool isLeft in Both)
        {
            BatGrip fist = isLeft ? left : right, pen = fist.AsPen(isLeft);
            Vector3 thumb = fist.Way * Up, ahead = pen.Way * Up - thumb * Vector3.Dot(pen.Way * Up, thumb), neck = pen.Handle + pen.Way * Up * 0.045f - fist.Handle;
            Check($"grip: like a pen it points down past the fingers, {(isLeft ? "left" : "right")}", Near(pen.Way * Ahead, fist.Way * Ahead)
                && Math.Abs(Vector3.Dot(pen.Way * Up, thumb) + 0.5f) < 1e-3f && ahead.y < -0.7f && ahead.z > 0.2f && Near((pen.Blade - pen.Handle).magnitude, 0.11f),
                $"{pen.Way * Up:0.00}");
            Check($"grip: and is held at its neck, {(isLeft ? "left" : "right")}", Math.Abs(Vector3.Dot(neck, thumb) - 0.045f) < 1e-3f && Near(neck.magnitude, 0.0492f), $"{neck:0.000}");
        }

        bool good = true;
        for (int i = 0; i < 3000; i++)
        {
            Vector3 up = Arrow(), ahead = Arrow();
            Quaternion way = BatGrip.Facing(up, ahead);
            good &= Near(way * Up, up, 1e-4f) && Math.Abs(Vector3.Dot(way * Ahead, up)) < 1e-4f
                && (Vector3.Dot(way * Ahead, ahead) > 0f || Math.Abs(Vector3.Dot(up, ahead)) > 0.999f);
        }
        Check("grip: any two directions make a turning", good);

        bool Takes(Vector3 fist, Vector3 thumb) => BatGrip.TryFrom(fist, thumb, false, out _);
        float s = (float)Math.Sin(0.5), c = (float)Math.Cos(0.5);
        Check("grip: SteamVR's place for a fist counts when it can be one", Takes(new Vector3(-0.007f, -0.002f, -0.102f), new Vector3(0f, s, c)));
        Check("grip: and doesn't when it can't", !Takes(new Vector3(0f, 0f, -0.2f), new Vector3(0f, s, c)) && !Takes(Vector3.zero, new Vector3(0f, -s, c))
            && !Takes(Vector3.zero, new Vector3(0f, 1f, 0f)) && !Takes(Vector3.zero, new Vector3(0f, s, -c)) && !Takes(Vector3.zero, Vector3.zero)
            && !Takes(new Vector3(float.NaN, 0f, 0f), new Vector3(0f, s, c)) && !Takes(Vector3.zero, new Vector3(0f, float.NaN, c)));
    }

    private static void GripText()
    {
        BatGrip start = BatGrip.Start(false), moved = start.Moved(new Vector3(0.01f, -0.02f, 0.015f), About(Up, 25f), start);
        System.Globalization.CultureInfo before = System.Threading.Thread.CurrentThread.CurrentCulture;
        System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
        string text = moved.ToString();
        bool read = BatGrip.TryParse(text, start, out BatGrip again);
        System.Threading.Thread.CurrentThread.CurrentCulture = before;
        Check("grip: kept in the file and read again, in any language", read && Near(again.Handle, moved.Handle) && Near(again.Way * Up, moved.Way * Up), text);
        string[] broken = { null, "", "1 2 3", "0 0 0 0 0 0 0", "0 0 0 0 0 0 NaN", "0 0 9 0 0 0 1", "0 0 0 0 0 0 x", "0 0 0 1 1 0 1", "0 0 0 0 0 0 1 0" };
        Check("grip: text that isn't one leaves the bat as it was", broken.All(t => !BatGrip.TryParse(t, start, out BatGrip same) && Near(same.Handle, start.Handle)));
        Check("grip: a bat far away in the file comes back into the hand", BatGrip.TryParse("0.5 0.5 0.5 1 0 0 0", start, out BatGrip far)
            && (far.Handle - start.Handle).magnitude < 0.0601f && BatGrip.Degrees(far.Way * BatGrip.Back(start.Way)) < 60.1f);
    }

    private static void Tuning()
    {
        BatGrip start = BatGrip.Start(false), grip = start;
        var tuning = new GripTuning();
        Quaternion none = new(0f, 0f, 0f, 1f);
        Vector3 from = new(-0.3f, 0.1f, 0f);
        grip = tuning.Step(grip, start, false, from, none);
        grip = tuning.Step(grip, start, true, from, none);
        Check("tuning: closing the hand moves nothing", Near(grip.Handle, start.Handle));
        grip = tuning.Step(grip, start, true, from + new Vector3(0.09f, 0f, -0.03f), About(Up, 30f));
        Check("tuning: the bat follows at a third", Near(grip.Handle - start.Handle, new Vector3(0.03f, 0f, -0.01f))
            && Math.Abs(BatGrip.Degrees(grip.Way * BatGrip.Back(start.Way)) - 10f) < 0.05f);
        BatGrip first = grip;
        grip = tuning.Step(grip, start, false, from + new Vector3(0.5f, 0.5f, 0.5f), none);
        Check("tuning: opening the hand ends it", Near(grip.Handle, first.Handle));
        grip = tuning.Step(grip, start, true, Vector3.zero, none);
        grip = tuning.Step(grip, start, true, new Vector3(0f, 0.03f, 0f), none);
        grip = tuning.Step(grip, start, false, Vector3.zero, none);
        Check("tuning: Undo takes back the last change, then the one before, then nothing", Near((grip = tuning.Undo(grip)).Handle, first.Handle)
            && Near((grip = tuning.Undo(grip)).Handle, start.Handle) && Near(tuning.Undo(grip).Handle, start.Handle));

        bool near = true;
        for (int i = 0; i < 300; i++)
        {
            grip = tuning.Step(grip, start, true, Arrow() * Between(0f, 1f), About(Arrow(), Between(-180f, 180f)));
            grip = tuning.Step(grip, start, true, Arrow() * Between(0f, 1f), About(Arrow(), Between(-180f, 180f)));
            grip = tuning.Step(grip, start, false, Vector3.zero, none);
            near &= (grip.Handle - start.Handle).magnitude < 0.0601f && BatGrip.Degrees(grip.Way * BatGrip.Back(start.Way)) < 60.1f;
        }
        Check("tuning: never further than 6 cm and 60 degrees from where it started", near);
        grip = tuning.Step(grip, start, true, Vector3.zero, none);
        BatGrip same = tuning.Undo(grip);
        Check("tuning: Undo while the hand is closed ends the change, too", Near(tuning.Step(same, start, true, Vector3.one, none).Handle, same.Handle));

        // Set well, then a fist with a pointing finger reaches for the button, and the bat follows it.
        tuning.Restart();
        grip = tuning.Step(first, start, true, Vector3.zero, none);
        grip = tuning.Step(grip, start, true, new Vector3(0f, 0.12f, 0f), none);
        bool isMoved = !Near(grip.Handle, first.Handle);
        tuning.Remember(grip); // Reset.
        grip = tuning.Step(start, start, true, new Vector3(0f, 0.15f, 0f), none);
        Check("tuning: Reset with a closed hand goes back to the start and stays there", isMoved && Near(grip.Handle, start.Handle));
        Check("tuning: Undo after it, as Save does it, gives the bat from before the reach", Near(tuning.Undo(grip).Handle, first.Handle));
        tuning.Restart();
        tuning.Remember(first);
        Check("tuning: with an open hand it gives the bat as it is", Near(tuning.Undo(start).Handle, first.Handle));
    }

    /// <summary>From a controller to the bat over the court, as the hub does it.</summary>
    private static void InTheHand()
    {
        BatGrip grip = BatGrip.Start(false);
        Quaternion rig = StandSums.Turn(90f);
        var table = new ToTable(new Vector3(-2.17f, 0.79f, -1.43f), rig, Table, StandSums.Turn(90f));
        // A controller held out to the right and ahead, as in a forehand: the thumb up, so the handle stands.
        Quaternion hand = About(Right, -69.4f);
        Rot way = TennisAxes.ToCourt(table.Turn(hand * grip.Way));
        V3 tip = Turned(way, new V3(0, 0, 1)), red = Turned(way, new V3(1, 0, 0));
        Check("hand: with the thumb up, the bat stands on its handle", Math.Abs(tip.z - 1) < 1e-4, $"{tip.x:0.000} {tip.y:0.000} {tip.z:0.000}");
        Check("hand: and shows its red side to the left, where the palm faces", Math.Abs(red.y + 1) < 1e-4, $"{red.x:0.000} {red.y:0.000} {red.z:0.000}");
        V3 place = TennisAxes.ToCourt(table.Point(new Vector3(0.4f, -0.5f, 0.3f)));
        Check("hand: 30 cm ahead and 40 cm to the right of the head is there on the court, too",
            Math.Abs(place.x + 1.82) < 1e-4 && Math.Abs(place.y - 0.4) < 1e-4 && Math.Abs(place.z - 0.34) < 1e-4);

        bool open = true;
        foreach (bool isLeft in Both)
        {
            Vector3 palm = BatGrip.Palm(isLeft), thumb = BatGrip.Start(isLeft).Way * Up;
            Quaternion flat = TennisHands.OpenHand(palm, thumb, isLeft);
            open &= Near(flat * Up, palm) && Near(flat * Right, isLeft ? -thumb : thumb) && (flat * Ahead).y < -0.9f;
        }
        Check("hand: the fingers of the free hand point away from the thumb, on both sides", open);
    }

    private static void Palm()
    {
        var path = new PalmPath();
        // Throwing the ball up: the speed grows all the time, and has to be right at the last place, not between two.
        double worst = 0, simple = 0;
        Vector3 before = Vector3.zero;
        for (int i = 0; i < 40; i++)
        {
            double t = i / 72.0;
            var place = new Vector3(0.2f, (float)(4 * t * t), 0f);
            Vector3 speed = path.Step(t, place);
            if (i > 2)
            {
                worst = Math.Max(worst, Math.Abs(speed.y - 8 * t));
                simple = Math.Max(simple, Math.Abs((place.y - before.y) * 72 - 8 * t));
            }
            before = place;
        }
        Check("palm: its speed is the one at the last place, also while it gets faster", worst < 0.002 && simple > 0.05, $"off by {worst:0.0000} m/s, without the curve {simple:0.000}");
        Vector3 still = path.Step(39 / 72.0, before);
        Check("palm: the same moment again changes nothing", !float.IsNaN(still.y) && !float.IsInfinity(still.y));
        Check("palm: after a gap it starts anew, without a jump", path.Step(3, new Vector3(5f, 5f, 5f)) == Vector3.zero
            && path.Step(3.01, new Vector3(5f, 5.01f, 5f)).magnitude < 1.01f);
    }

    private static void FreeHand()
    {
        var hand = new HandThere();
        hand.Restart(true);
        for (int i = 0; i < 100; i++)
        {
            hand.Step(i % 90 == 89, 0.02); // Out of sight for 1.8 s, twice.
        }
        Check("free hand: away for a moment isn't gone", hand.IsThere);
        for (int i = 0; i < 101; i++)
        {
            hand.Step(false, 0.02);
        }
        Check("free hand: gone after two seconds", !hand.IsThere);
        hand.Step(true, 0.1);
        hand.Step(false, 0.02);
        hand.Step(true, 0.45);
        bool early = hand.IsThere;
        hand.Step(true, 0.06);
        Check("free hand: back when it is really back", !early && hand.IsThere);
    }

    // ---------- What it feels like ----------

    private static void Buzzing()
    {
        News At(NewsKind kind, double strength, bool isRim = false) => new() { Kind = kind, At = 10, Strength = strength, IsRim = isRim };
        bool Feel(News news, out Buzz buzz) => BuzzLine.TryFeel(in news, BatKind.AllRound, 0.022, out buzz);
        Check("buzz: a stroke is longer and stronger the harder it is, up to a limit",
            Feel(At(NewsKind.MyStroke, 5), out Buzz soft) && Near(soft.Seconds, 0.015f) && Near(soft.Strength, 0.50f) && !soft.IsInFreeHand
            && Feel(At(NewsKind.MyStroke, 40), out Buzz hard) && Near(hard.Seconds, 0.025f) && Near(hard.Strength, 1f));
        bool isAsBefore = true, isFelt = true;
        for (double v = 0.0; v < 25.0; v += 0.5)
        {
            News news = At(NewsKind.MyStroke, v);
            news.Ring = 0.6;
            Feel(news, out Buzz one);
            isAsBefore &= Near(one.Seconds, (float)Math.Min(0.025, 0.012 + 0.0006 * v)) && Near(one.Strength, (float)Math.Min(1.0, 0.25 + 0.05 * v)) && one.After == AfterBuzz.None;
            for (news.Ring = 0.2; news.Ring < 1.01; news.Ring += 0.1)
            {
                Feel(news, out one);
                isFelt &= one.Strength >= 0.2f && one.Seconds >= 0.012f;
            }
        }
        Check("buzz: in the middle of the bat it is what it was in 0.7.0, to the last bit", isAsBefore);
        // Held against a ball of 6 m/s, and pushed: sweet spot, middle, edge. When nobody says where it hit, it is the middle.
        string felt = "";
        foreach (double strength in new[] { 6.0, 12.0 })
        {
            foreach (double ring in new[] { 0.2, 0.6, 1.0, 0.0 })
            {
                News news = At(NewsKind.MyStroke, strength);
                news.Ring = ring;
                Feel(news, out Buzz one);
                felt += $"{100 * one.Strength:0}/{1000 * one.Seconds:0} ";
            }
        }
        Check("buzz: the sweet spot is felt for the shortest time, the edge longest", felt == "50/12 55/16 61/24 55/16 77/12 85/19 94/27 85/19 ", felt);
        Check("buzz: when the bat is seen to touch the ball, and a little later", Math.Abs(soft.At - (10 - 0.022 + 0.025)) < 1e-9);
        Check("buzz: the rim feels different", Feel(At(NewsKind.MyStroke, 40, isRim: true), out Buzz rim) && Near(rim.Seconds, 0.030f) && Near(rim.Strength, 0.5f));
        Check("buzz: the blade on the table is felt lightly and shortly, in the bat's hand", Feel(At(NewsKind.BladeOnTable, 1), out Buzz wood) && !wood.IsInFreeHand
            && Near(wood.Seconds, 0.010f) && wood.Strength is >= 0.2f and < 0.3f && Feel(At(NewsKind.BladeOnTable, 20), out Buzz bang) && Near(bang.Strength, 0.5f));
        Check("buzz: the ball in the free hand", Feel(At(NewsKind.BallTaken, 0), out Buzz ball) && ball.IsInFreeHand && Near(ball.Strength, 0.2f)
            && Feel(At(NewsKind.BallThrown, 1), out _));
        // Bat left or right, with one controller or two.
        string Hands(Buzz buzz) => string.Concat(new[] { (true, true), (false, true), (true, false), (false, false) }
            .Select(one => BuzzLine.IsLeft(in buzz, one.Item1, one.Item2) ? "L" : "R"));
        Check("buzz: with one controller everything is felt in that one", Hands(soft) == "LRLR" && Hands(ball) == "RLLR", $"{Hands(soft)} {Hands(ball)}");
        Check("buzz: nothing else is felt", Enum.GetValues(typeof(NewsKind)).Cast<NewsKind>()
            .Where(k => k != NewsKind.MyStroke && k != NewsKind.BallTaken && k != NewsKind.BallThrown && k != NewsKind.BladeOnTable).All(k => !Feel(At(k, 9), out _)));

        bool good = true;
        foreach (int fps in new[] { 36, 72, 90, 120 })
        {
            var line = new BuzzLine();
            double due = 1.0123, frame = 1.0 / fps, at = -1;
            line.Add(new Buzz { At = due });
            line.Add(new Buzz { At = due + 0.5 });
            int count = 0;
            for (double now = 1; now < 1.3; now += frame)
            {
                while (line.TryNext(now, frame, out _))
                {
                    count++;
                    at = now;
                }
            }
            good &= count == 1 && Math.Abs(at - due) <= frame / 2 + 1e-9;
        }
        Check("buzz: once, in the frame that is nearest to its time", good);
        // What comes after the blow, at 72 to 120 pictures a second: nothing in the middle, a rough one near the edge and at the
        // rim, a soft one when the ball was brushed. Smooth rubbers don't drag at it.
        string follows = "";
        foreach ((double ring, double brush, bool isRim, BatKind rubber, double v) in new[]
        {
            (0.6, 0.0, false, BatKind.AllRound, 6.0), (0.8, 0.0, false, BatKind.AllRound, 6.0), (1.0, 0.0, false, BatKind.AllRound, 6.0), (1.0, 0.8, false, BatKind.AllRound, 0.0),
            (0.6, 0.0, true, BatKind.AllRound, 6.0), (0.6, 0.8, false, BatKind.Spinny, 6.0), (0.6, 0.8, false, BatKind.LongPimples, 6.0), (0.6, 0.8, false, BatKind.Anti, 6.0),
        })
        {
            News news = At(NewsKind.MyStroke, v, isRim);
            news.Ring = ring;
            news.Brush = brush;
            BuzzLine.TryFeel(in news, rubber, 0.022, out Buzz blow);
            var line = new BuzzLine();
            line.Add(in blow);
            string after = "-";
            for (double now = 9.9; now < 10.3; now += 1.0 / 90.0)
            {
                while (line.TryNext(now, 1.0 / 90.0, out Buzz one))
                {
                    after = one.Hertz == blow.Hertz && one.Strength == blow.Strength ? after : $"{one.Hertz:0}Hz/{100 * one.Strength:0}/{1000 * one.Seconds:0}";
                    isFelt &= one.Strength >= 0.2f;
                }
            }
            follows += after + " ";
        }
        Check("buzz: near the edge a second, rougher one follows, and a smooth rubber has no tail", follows == "- - 80Hz/42/14 80Hz/20/14 80Hz/35/14 160Hz/20/20 - - ", follows);
        Check("buzz: nothing is weaker than 0.2, or it gets lost over a stream", isFelt);
        good = true;
        string tails = "";
        foreach (int fps in new[] { 36, 72, 90, 120 })
        {
            News news = At(NewsKind.MyStroke, 6);
            news.Brush = 0.8;
            Feel(news, out Buzz brushed);
            var line = new BuzzLine();
            line.Add(in brushed);
            double frame = 1.0 / fps, began = -1, tail = -1;
            int count = 0;
            for (double now = 9.9; now < 10.3; now += frame)
            {
                while (line.TryNext(now, frame, out Buzz one))
                {
                    count++;
                    began = count == 1 ? now : began;
                    tail = count == 2 ? now : tail;
                    good &= count == 1 ? one.Strength > 0.4f : one.Strength < 0.25f && Near(one.Seconds, 0.020f);
                }
            }
            good &= count == 2 && tail - began >= brushed.Seconds && tail - began < brushed.Seconds + frame + 1e-9;
            tails += $"{1000 * (tail - began):0} ";
        }
        Check("buzz: a brushed ball has a soft tail, in the first frame after the blow", good, tails + "ms");
        News little = At(NewsKind.MyStroke, 6);
        little.Brush = 0.4;
        Check("buzz: and one that is hit more than brushed has none", Feel(little, out Buzz plain) && plain.After == AfterBuzz.None && soft.After == AfterBuzz.None);
        var late = new BuzzLine();
        late.Add(new Buzz { At = 1 });
        Check("buzz: one that comes far too late is left out", !late.TryNext(2, 0.01, out _) && !late.TryNext(1, 0.01, out _));
    }

    // ---------- SteamVR, SubmersedVR and Unity as they are installed ----------

    private static void Outside()
    {
        WireTests.LoadNitrox();
        Check("SteamVR: both controllers and their buttons were found", TennisSteam.Resolve());
        Check("SteamVR: how high the floor is can be asked", typeof(TennisSteam).GetField("_zero", Any).GetValue(null) != null);

        Type source = Hooks.FindType("SteamVR", "Valve.VR.SteamVR_Action_Pose_Source");
        object pose = FormatterServices.GetUninitializedObject(source);
        void Put(string property, object value) => source.GetProperty(property).GetSetMethod(true).Invoke(pose, new[] { value });
        Put("localPosition", new Vector3(1f, 2f, 3f));
        Put("localRotation", new Quaternion(0f, 0.6f, 0f, 0.8f));
        Put("velocity", new Vector3(4f, 5f, 6f));
        Put("angularVelocity", new Vector3(7f, 8f, 9f));
        FieldInfo data = source.GetField("poseActionData", Any);
        object raw = data.GetValue(pose), tracked = raw.GetType().GetField("pose").GetValue(raw);
        tracked.GetType().GetField("eTrackingResult").SetValue(tracked, Enum.ToObject(tracked.GetType().GetField("eTrackingResult").FieldType, 200));
        tracked.GetType().GetField("bPoseIsValid").SetValue(tracked, true);
        raw.GetType().GetField("pose").SetValue(raw, tracked);
        data.SetValue(pose, raw);
        var hand = new TennisSteam.Controller();
        TennisSteam.BindPose(hand, pose);
        Check("SteamVR: a controller is read without a detour", hand.Place() == new Vector3(1f, 2f, 3f) && hand.Way().y == 0.6f
            && hand.Speed() == new Vector3(4f, 5f, 6f) && hand.Turning() == new Vector3(7f, 8f, 9f) && hand.Tracking() == 200 && hand.IsValid() && !hand.IsConnected());
        TennisSteam.Controller Says(bool isActive, bool isValid, bool isConnected, int tracking) =>
            new() { IsActive = () => isActive, IsValid = () => isValid, IsConnected = () => isConnected, Tracking = () => tracking };
        Check("SteamVR: a controller counts when it is on, connected and seen", Says(true, true, true, 200).IsTracked);
        Check("SteamVR: and not when one of these is missing, or it was never found", !Says(false, true, true, 200).IsTracked && !Says(true, false, true, 200).IsTracked
            && !Says(true, true, false, 200).IsTracked && !Says(true, true, true, 201).IsTracked && !new TennisSteam.Controller().IsTracked);
        Check("SteamVR: a look further ahead can be asked for", hand.Ahead != null);
        for (int i = 0; i < 100; i++)
        {
            Reads(hand); // So that everything is compiled.
        }
        long before = GC.GetTotalMemory(false);
        for (int i = 0; i < 100000; i++)
        {
            Reads(hand);
        }
        long left = GC.GetTotalMemory(false) - before;
        Check("SteamVR: and leaves no garbage", left < 100000, $"{left} bytes after 100000 readings");
        Check("SteamVR: a driver's name is safe in the file", TennisSteam.Clean("lighthouse: Quest 3 \"Pro\"\n-{x}") == "lighthouseQuest3Pro-x" && TennisSteam.Clean("-") == "unknown");
        Check("SteamVR: a re-centre is noticed, trembling isn't", new TennisSteam.Zero(1f, 1.6f, 0f, 0f, 1f).IsSame(new TennisSteam.Zero(1.004f, 1.603f, 0f, 0.01f, 1f))
            && !new TennisSteam.Zero(1f, 1.6f, 0f, 0f, 1f).IsSame(new TennisSteam.Zero(1f, 0.9f, 0f, 0f, 1f))
            && !new TennisSteam.Zero(1f, 1.6f, 0f, 0f, 1f).IsSame(new TennisSteam.Zero(1f, 1.6f, 0f, 0.1f, 0.995f)));

        Assembly submersed = Assembly.LoadFrom(Path.Combine(GameDir, @"BepInEx\plugins\SubmersedVR.dll"));
        typeof(Hooks).GetMethod("Remember", Any).Invoke(null, new object[] { submersed });
        bool found = TennisStand.Resolve();
        FieldInfo locked = Hooks.FindType(Hooks.Submersed, "SubmersedVR.SteamVrGameInput").GetField("InputLocked", Any);
        Check("SubmersedVR: the switch for its buttons was found", found);
        var ours = (HarmonyLib.AccessTools.FieldRef<bool>)typeof(TennisStand).GetField("_locked", Any).GetValue(null);
        ours() = true;
        bool isOn = (bool)locked.GetValue(null);
        ours() = false;
        Check("SubmersedVR: and is the one that is switched", isOn && !(bool)locked.GetValue(null));

        MethodInfo handler = typeof(TennisHub).GetMethod("BeforeRender", Any);
        MethodInfo theirs = Hooks.FindType("SteamVR", "Valve.VR.SteamVR_Behaviour").GetMethod("OnBeforeRender", Any);
        Check("hub: Unity calls it after SteamVR, and it is a handler without an object", handler.IsStatic && theirs != null
            && handler.GetCustomAttribute<BeforeRenderOrderAttribute>()?.order == 100 && theirs.GetCustomAttribute<BeforeRenderOrderAttribute>() == null);
        BeforeRender();
    }

    private static string _called;

    [BeforeRenderOrder(100)]
    private static void Ours() => _called += "ours ";

    private static void SteamVrs() => _called += "SteamVR's ";

    private static void Broken() => throw new InvalidOperationException();

    /// <summary>Unity's own list of handlers, which works without Unity running. The hub and its fallback rely on these rules.</summary>
    private static void BeforeRender()
    {
        Type list = typeof(Application).Assembly.GetType("UnityEngine.BeforeRenderHelper");
        void Call(string method, params object[] args) => list.GetMethod(method, Any).Invoke(null, args);
        UnityEngine.Events.UnityAction ours = Ours, steamVrs = SteamVrs, broken = Broken;
        _called = "";
        Call("RegisterCallback", ours);
        Call("RegisterCallback", steamVrs);
        Call("Invoke");
        Check("hub: a handler with order 100 is called last, even when it was there first", _called == "SteamVR's ours ", _called);
        _called = "";
        Call("RegisterCallback", broken);
        bool threw = false;
        try
        {
            Call("Invoke");
        }
        catch (TargetInvocationException e)
        {
            threw = e.InnerException is InvalidOperationException;
        }
        Check("hub: one that throws in between stops it, so the way behind SteamVR's is needed", threw && _called == "SteamVR's ", _called);
        Call("UnregisterCallback", broken);
        Call("UnregisterCallback", steamVrs);
        Call("UnregisterCallback", ours);
    }

    private static float Reads(TennisSteam.Controller hand) =>
        hand.Place().x + hand.Way().x + hand.Speed().x + hand.Turning().x + hand.Tracking() + (hand.IsValid() ? 1f : 0f);

    private static void NobodyThere()
    {
        string wrong = "";
        void Safe(string name, Action call)
        {
            try
            {
                call();
                call();
            }
            catch (Exception e)
            {
                wrong += $"{name}: {e.GetType().Name} ";
            }
        }
        bool isSent = true;
        int jumps = TennisStand.Jumps;
        Safe("Give", TennisStand.Give);
        Safe("Nail", TennisStand.Nail);
        Safe("OpenMenu", TennisStand.OpenMenu);
        Safe("FaceHead", TennisStand.FaceHead);
        Safe("ToEnd", () => TennisStand.ToEnd(Side.A, false));
        Safe("Stop", TennisHub.Stop);
        Safe("Place", () => isSent = TennisStand.TryPlaceAboard(out _));
        Check("stand: leaving and moving can be called when nobody stands there, twice", wrong == "", wrong);
        Check("stand: and does nothing then", !isSent && !TennisStand.IsHeld && !TennisStand.IsLocked && TennisStand.Jumps == jumps && TennisStand.QuickSlots_Prefix());
        TennisStand.TableHeight = 0.7f;
        bool high = Near(TennisStand.TableHeight, 0.2f);
        TennisStand.TableHeight = float.NaN;
        high &= Near(TennisStand.TableHeight, 0.2f);
        TennisStand.TableHeight = 0f;
        Check("stand: the table goes 20 cm up at most", high && TennisStand.TableHeight == 0f);
    }

    // ---------- Sums ----------

    private static float Between(float low, float high) => low + (float)_random.NextDouble() * (high - low);

    private static Vector3 Arrow()
    {
        while (true)
        {
            var v = new Vector3(Between(-1f, 1f), Between(-1f, 1f), Between(-1f, 1f));
            float length = v.magnitude;
            if (length > 0.1f && length < 1f)
            {
                return v * (1f / length);
            }
        }
    }

    internal static Quaternion About(Vector3 axis, float degrees)
    {
        double half = degrees * Math.PI / 360;
        var s = (float)Math.Sin(half);
        return new Quaternion(axis.x * s, axis.y * s, axis.z * s, (float)Math.Cos(half));
    }

    /// <summary>A turning in court axes, written out here so that it doesn't depend on what is being tested.</summary>
    private static V3 Turned(Rot q, V3 v)
    {
        double tx = 2 * (q.y * v.z - q.z * v.y), ty = 2 * (q.z * v.x - q.x * v.z), tz = 2 * (q.x * v.y - q.y * v.x);
        return new V3(v.x + q.w * tx + q.y * tz - q.z * ty, v.y + q.w * ty + q.z * tx - q.x * tz, v.z + q.w * tz + q.x * ty - q.y * tx);
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) < 0.0005f;

    private static bool Near(Vector3 a, Vector3 b, float within = 0.0005f) => (a - b).magnitude < within;
}
