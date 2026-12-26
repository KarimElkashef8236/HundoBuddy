using System;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>Hanging on to things that move, riding on them, and the rope behind the ship.</summary>
internal static class HoldTightTests
{
    private const float Step = 1f / 90f; // SteamVR sets the physics to the headset's pace.
    private const float ShipSpeed = 11f;

    public static void Run()
    {
        Motion();
        Trembling();
        Setting();
        Turning();
        Catching();
        Jumping();
        Arms();
        LettingGo();
        SteppingAside();
        Seats();
        Messages();
        Rope();
        Reeling();
    }

    // ---------- A little world ----------

    /// <summary>Something that moves, and somebody who hangs on to it, in the order in which the game does things.</summary>
    private sealed class World
    {
        public Func<float, Vector3> Where = _ => Vector3.zero;
        public Func<float, float> Yaw = _ => 0f;
        public Vector3 Place, Me, Speed;
        public bool Soft;
        public float Now, Fixed, Worst, WorstJitter, Hardest, Gap;
        public Func<float> FrameTime = () => Step;
        private Vector3 _before, _shown;
        private bool _started;
        private readonly HangMotion _motion = new();

        public Quaternion Turned(float when) => Turn(Yaw(when));

        public Vector3 Spot(float when) => Where(when) + Turned(when) * Place;

        /// <summary>How far you are from your place, at the same moment.</summary>
        public float Off => (Me - Spot(Fixed + Step)).magnitude;

        public void Run(float seconds, bool measure = true)
        {
            for (float end = Now + seconds; Now < end;)
            {
                Now += FrameTime();
                while (Fixed + Step <= Now)
                {
                    Fixed += Step;
                    _before = Me;
                    if (_motion.Sure)
                    {
                        Vector3 gap = _motion.At(Place, Fixed) - Me;
                        Vector3 next = HangRules.Follow(Speed, _motion.SpeedAt(Place), gap, Soft, Step);
                        Hardest = Mathf.Max(Hardest, (next - Speed).magnitude / Step);
                        Speed = next;
                        Gap = Mathf.Max(Gap, gap.magnitude);
                    }
                    Me += Speed * Step;
                }
                _motion.See(Where(Now), Turned(Now), Now);
                // What you see: the body between its last two steps, against the thing where it is drawn.
                Vector3 drawn = Vector3.Lerp(_before, Me, (Now - Fixed) / Step);
                Vector3 off = drawn - Spot(Now);
                if (measure && _started)
                {
                    Worst = Mathf.Max(Worst, off.magnitude);
                    WorstJitter = Mathf.Max(WorstJitter, (off - _shown).magnitude);
                }
                _shown = off;
                _started = true;
            }
        }
    }

    private static Quaternion Turn(float yaw) => new(0f, Mathf.Sin(yaw / 2f), 0f, Mathf.Cos(yaw / 2f));

    private static string Cm(float metres) => $"{metres * 100f:F2} cm";

    // ---------- Tests ----------

    private static void Motion()
    {
        var motion = new HangMotion();
        for (int i = 0; i < 90; i++)
        {
            float now = 5f + i * Step;
            motion.See(new Vector3(3f * now, 0f, 0f), Turn(0.5f * now), now);
        }
        float last = 5f + 89 * Step, soon = last + 0.02f;
        Vector3 place = new(0f, 1f, 10f);
        Vector3 truth = new Vector3(3f * soon, 0f, 0f) + Turn(0.5f * soon) * place;
        Check("hang: how a thing moves and turns is known, and where it is a moment later",
            motion.Sure && (motion.Speed - new Vector3(3f, 0f, 0f)).magnitude < 0.01f && Mathf.Abs(motion.Spin.y - 0.5f) < 0.01f
            && (motion.At(place, soon) - truth).magnitude < 0.002f, $"{Cm((motion.At(place, soon) - truth).magnitude)}, {motion.Spin}");
        Check("hang: the part that only comes from turning", Mathf.Abs(motion.SwingAt(place).magnitude - 5f) < 0.05f);
        motion.See(new Vector3(3f * last + 6f, 0f, 0f), Turn(0.5f * last), last + Step);
        Check("hang: being put somewhere else isn't speed", Mathf.Abs(motion.Speed.x - 3f) < 0.01f && Mathf.Abs(motion.Jump.x - 6f) < 0.1f,
            $"{motion.Speed.x}, {motion.Jump.x}");
        motion.See(new Vector3(3f * (last + Step) + 6f, 0f, 0f), Turn(0.5f * last), last + 2f * Step);
        Check("hang: and it is said once", motion.Jump == Vector3.zero);
        var turn = HangMotion.Turn(Turn(3.0f), Turn(-3.0f));
        Check("hang: a turn goes the short way round", Mathf.Abs(turn.y - (2f * Mathf.PI - 6f)) < 0.001f, turn.y.ToString());
    }

    /// <summary>The hull under your hand must stay where it is, whatever the frames do.</summary>
    private static void Trembling()
    {
        var random = new System.Random(7);
        foreach ((string name, Func<float> frame) in new (string, Func<float>)[]
        {
            ("even frames", () => Step),
            ("uneven frames", () => Step * (0.8f + 0.4f * (float)random.NextDouble())),
            ("half the pace", () => 2f * Step),
            ("a slow PC", () => 0.025f + 0.01f * (float)random.NextDouble()),
        })
        {
            var world = new World { Where = t => new Vector3(ShipSpeed * t, 0f, 0f), Place = new Vector3(0f, 2f, 5f), FrameTime = frame };
            world.Me = world.Spot(0f);
            world.Speed = new Vector3(ShipSpeed, 0f, 0f);
            world.Run(2f, measure: false);
            world.Run(5f);
            Check($"hang: at full speed nothing trembles, with {name}", world.WorstJitter < 0.002f && world.Worst < 0.02f,
                $"{Cm(world.WorstJitter)} from frame to frame, {Cm(world.Worst)} off");
        }
    }

    private static void Setting()
    {
        // The ship reaches its full speed in about eight seconds, and is stopped by a rock in half a second.
        float At(float t) => t < 8f ? ShipSpeed / 16f * t * t : ShipSpeed * 4f + ShipSpeed * (t - 8f);
        var off = new World { Where = t => new Vector3(At(t), 0f, 0f) };
        off.Run(12f);
        Check("hang: you set off with the ship", off.Worst < 0.05f && off.Hardest <= HangRules.Gentle + 0.01f, $"{Cm(off.Worst)} behind");
        var stop = new World { Where = t =>
            new Vector3(t < 3f ? ShipSpeed * t : ShipSpeed * 3f + ShipSpeed * 0.25f * (1f - Mathf.Exp(-(t - 3f) / 0.25f)), 0f, 0f) };
        stop.Speed = new Vector3(ShipSpeed, 0f, 0f);
        stop.Run(6f);
        Check("hang: a ship that stops hard doesn't throw you off", stop.Gap < HangRules.Furthest && stop.Off < 0.02f,
            $"{stop.Gap:F2} m, {stop.Hardest:F0} m/s2");
    }

    private static void Turning()
    {
        // As fast as a Cyclops turns, 25 m from its middle.
        var world = new World { Where = t => new Vector3(5f * t, 0f, 0f), Yaw = t => 0.3f * t, Place = new Vector3(0f, 3f, 25f) };
        world.Me = world.Spot(0f);
        world.Run(2f, measure: false);
        world.Run(10f);
        Check("hang: at the end of a ship that turns, your place stays yours", world.WorstJitter < 0.002f && world.Worst < 0.1f,
            $"{Cm(world.WorstJitter)} from frame to frame, {Cm(world.Worst)} off");
    }

    private static void Catching()
    {
        foreach (float speed in new[] { 3f, 6f, 9f })
        {
            var world = new World { Where = t => new Vector3(speed * t, 0f, 0f) };
            world.Run(4f);
            Check($"hang: something passes at {speed} m/s and you catch it", world.Gap < 2f * HangRules.Furthest && world.Off < 0.02f
                && world.Hardest <= HangRules.Hardest + 0.01f, $"{world.Gap:F2} m apart, {world.Hardest:F0} m/s2");
        }
        Check("hang: when you are somewhere else, it is over at once", !HangRules.MayPass(HangRules.Why(300f, 0f, 0f, 0f, 99f, false), 300f, 0f));
    }

    private static void Jumping()
    {
        // A Prawn Suit jumps: 5 m/s upwards at once, and lands hard.
        float Height(float t) => t < 1f ? 0f : Mathf.Max(0f, 5f * (t - 1f) - 1.5f * (t - 1f) * (t - 1f));
        World Jump(bool soft)
        {
            var world = new World { Where = t => new Vector3(0f, Height(t), 0f), Soft = soft };
            world.Run(7f);
            return world;
        }
        World hard = Jump(false), knees = Jump(true);
        Check("prawn: a jump is softened, and you don't fall off", knees.Hardest < 0.7f * hard.Hardest && knees.Gap < HangRules.Furthest,
            $"{knees.Hardest:F0} instead of {hard.Hardest:F0} m/s2, {knees.Gap:F2} m apart");
        Check("prawn: you are back in your place", knees.Off < 0.02f, Cm(knees.Off));
    }

    private static void Arms()
    {
        Vector3 outward = Vector3.up;
        var arm = new Vector3(0.1f, 0.45f, -0.5f);
        Check("hang: you hang by your arm", HangRules.FromHand(arm, outward, 0.45f) == arm
            && HangRules.FromHand(arm * 1.2f, outward, 0.45f) == arm * 1.2f);
        Vector3 under = HangRules.FromHand(new Vector3(0.1f, -0.3f, -0.5f), outward, 0.45f);
        Check("hang: a hull that turns towards you pushes you", Mathf.Abs(under.y - 0.45f) < 1e-5f && under.x == 0.1f && under.z == -0.5f);
    }

    private static void LettingGo()
    {
        HangEnd Why(float gap, float speed, float swing, float over, float air) =>
            HangRules.Why(gap, speed, swing, over, air, ship: false);
        Check("hang: all is well", Why(0.3f, 11f, 3f, 0f, 60f) == HangEnd.None && Why(0f, 0f, 0f, 0f, float.PositiveInfinity) == HangEnd.None);
        Check("hang: why it ends", Why(0f, 0f, 0f, 0f, 9f) == HangEnd.Air && Why(0f, 0f, 0f, 2f, 60f) == HangEnd.Surface
            && Why(0f, 11f, 8f, 0f, 60f) == HangEnd.Swung && Why(2f, 0f, 0f, 0f, 60f) == HangEnd.Torn
            && Why(0f, 25f, 0f, 0f, 60f) == HangEnd.Torn);
        float bow = 0.225f * 28f; // A Cyclops turns at 13 degrees a second, and its bow is 28 m from its middle.
        Check("hang: the bow of a ship that turns doesn't shake you off",
            HangRules.Why(0f, 11f, 1.2f * bow, 0f, 60f, ship: true) == HangEnd.None
            && HangRules.Why(0f, 11f, 2f * bow, 0f, 60f, ship: true) == HangEnd.Swung);
        Check("hang: a jolt may pass, running out of air doesn't", HangRules.MayPass(HangEnd.Torn, 1.8f, 0f)
            && HangRules.MayPass(HangEnd.Swung, 0f, 0f)
            && !HangRules.MayPass(HangEnd.Air, 0f, 0f) && !HangRules.MayPass(HangEnd.Torn, 5f, 0f));
        Check("hang: a hop out of the water may pass, and takes longer than a jolt. A long way up doesn't",
            HangRules.MayPass(HangEnd.Surface, 0f, 1.8f) && HangRules.Patience(HangEnd.Surface) > 3f * HangRules.Patience(HangEnd.Torn)
            && !HangRules.MayPass(HangEnd.Surface, 0f, 4f));
        Check("hang: far below the surface nothing slows you down, and going down never", HangRules.Rise(11f, 5f) == 11f
            && HangRules.Rise(-11f, 0f) == -11f && HangRules.Rise(11f, -1f) == 0f);
        float up = 11f, room = 6f, over = 0f; // A Seamoth shoots straight up, and you hang on to it.
        for (int i = 0; i < 100; i++)
        {
            up = HangRules.Rise(up, room);
            room -= up * 0.02f;
            over = Mathf.Max(over, -room);
        }
        Check("hang: it doesn't throw you into the air", over < 0.05f && Mathf.Abs(room) < 0.05f);
        // From the speed of the ship down, with the water as the game has it.
        const float Drag = 2.5f;
        float speed = ShipSpeed, hardest = 0f, time = 0f;
        while (!HangRules.HasCoasted(Drag, speed) && time < 5f)
        {
            float slower = speed * HangRules.CoastDrag(Drag, speed);
            hardest = Mathf.Max(hardest, slower);
            speed -= slower * Step;
            time += Step;
        }
        Check("hang: after letting go you glide out", hardest <= HangRules.Coast + 0.01f && time is > 0.7f and < 1.5f,
            $"{hardest:F1} instead of {ShipSpeed * Drag:F0} m/s2, for {time:F1} s");
        bool said = true;
        foreach (HangEnd why in Enum.GetValues(typeof(HangEnd)))
        {
            bool silent = why is HangEnd.None or HangEnd.Opened or HangEnd.Taken or HangEnd.Gone;
            said &= silent == (HangOn.Text(why) == null);
        }
        Check("hang: you are told why, unless you know", said);
        Check("hang: air at depth, as the game counts it", HangOn.AirUse(Ocean.DepthClass.Safe) == 1f
            && HangOn.AirUse(Ocean.DepthClass.Unsafe) == 1.5f
            && HangOn.AirUse(Ocean.DepthClass.Crush) == 2f);
    }

    /// <summary>You let go at the bow, and the rest of the ship, which is wider, comes after you.</summary>
    private static void SteppingAside()
    {
        foreach (float turning in new[] { 0f, 0.225f })
        {
            // The ship goes ahead along its own z. It is 6 m wide to each side in the middle, and only 2.5 m at the bow.
            Vector3 ship = Vector3.zero, me = new(2.9f, 0f, 24f), mine = new(0f, 0f, ShipSpeed);
            float yaw = 0f, time = 0f, ahead = 24f, hardest = 0f, clear = 3f;
            for (; time < 5f && clear < 6.6f; time += Step)
            {
                yaw += turning * Step;
                Vector3 speed = Turn(yaw) * new Vector3(0f, 0f, ShipSpeed);
                ship += speed * Step;
                Vector3 off = me - ship;
                Vector3 its = speed + Vector3.Cross(new Vector3(0f, turning, 0f), off);
                Vector3 next = HangRules.StepAside(mine, its, off, time, 50f, Step);
                hardest = Mathf.Max(hardest, (next - mine).magnitude / Step);
                mine = next;
                me += mine * Step;
                Vector3 at = Turn(-yaw) * (me - ship);
                clear = Mathf.Abs(at.x);
                ahead = Mathf.Min(ahead, at.z);
            }
            Check($"hang: after letting go at the bow, the ship passes you, turning {turning}", clear >= 6.6f && ahead > 12f && time < 4.5f
                && hardest <= HangRules.Gentle + 0.01f, $"{clear:F1} m aside after {time:F1} s, still {ahead:F0} m ahead of its middle");
        }
        Vector3 full = new(0f, 0f, ShipSpeed);
        Check("hang: right after letting go you can still take hold again",
            HangRules.StepAside(full, full, new Vector3(3f, 0f, 5f), 0.3f, 50f, Step) == full);
        Check("hang: straight ahead of it, you go up", HangRules.Aside(new Vector3(0f, 0f, 9f), new Vector3(0f, 0f, 5f), 9f) == Vector3.up
            && HangRules.Aside(new Vector3(0f, -3f, 9f), new Vector3(0f, 0f, 5f), 9f) == Vector3.down);
        Check("hang: but not when the surface is right above you: then to the side, and still down from below",
            HangRules.Aside(new Vector3(0f, 0f, 9f), new Vector3(0f, 0f, 5f), 1f) == Vector3.right
            && HangRules.Aside(new Vector3(0f, 4f, 9f), new Vector3(0f, 0f, 5f), 1f) == Vector3.right
            && HangRules.Aside(new Vector3(-2f, 4f, 9f), new Vector3(0f, 0f, 5f), 1f) == Vector3.left
            && HangRules.Aside(new Vector3(0f, -3f, 9f), new Vector3(0f, 0f, 5f), 1f) == Vector3.down);
    }

    private static void Seats()
    {
        PrawnSeats.Seat left = PrawnSeats.For(new Vector3(-1f, 1.6f, -0.5f)), right = PrawnSeats.For(new Vector3(0.8f, 1.9f, 0.2f)),
            back = PrawnSeats.For(new Vector3(0.1f, 1.5f, -1.4f)), front = PrawnSeats.For(new Vector3(0.1f, 1.9f, 0.5f));
        Check("prawn: two shoulders and a back", left.Eyes.x < -0.5f && right.Eyes.x > 0.5f
            && left.Eyes.x == -right.Eyes.x && back.Eyes.x == 0f
            && back.Eyes.z < right.Eyes.z && front.Eyes.x != 0f);
        bool near = true;
        foreach (PrawnSeats.Seat seat in new[] { left, right, back })
        {
            float arm = (seat.Eyes - seat.Handle).magnitude;
            near &= arm is > 0.4f and < 0.95f;
        }
        Check("prawn: the handle is within an arm's length", near);
        // Leaning forward by half a radian, while looking to the right.
        Quaternion lean = Turn(1.2f) * new Quaternion(Mathf.Sin(0.25f), 0f, 0f, Mathf.Cos(0.25f));
        Quaternion level = PrawnSeats.Level(lean);
        Check("prawn: you don't lean with the suit", (level * Vector3.up - Vector3.up).magnitude < 1e-5f
            && (level * Vector3.forward - Turn(1.2f) * Vector3.forward).magnitude < 1e-5f);
    }

    private static void Messages()
    {
        bool all = true;
        foreach (bool on in new[] { true, false })
        {
            foreach (int hand in new[] { -1, 0, 1 })
            {
                HangFriends.Unpack(HangFriends.Pack(on, hand), out bool isOn, out bool left, out bool byHand);
                all &= isOn == on && byHand == hand >= 0 && (hand < 0 || left == (hand == 0));
            }
            foreach (bool right in new[] { true, false })
            {
                ShipRope.Unpack(ShipRope.Pack(on, right), out bool isOn, out bool isRight);
                all &= isOn == on && isRight == right;
            }
        }
        Check("hang: messages say which hand, which arm, and whether it is over", all);
        bool text = true;
        foreach (HangKind kind in new[] { HangKind.Seamoth, HangKind.Prawn, HangKind.Hull })
        {
            text &= HangFriends.Holding(kind).EndsWith(".");
        }
        Check("hang: the driver is told what is held", text && HangFriends.Holding(HangKind.Seamoth) != HangFriends.Holding(HangKind.Hull));
    }

    // ---------- Water skiing ----------

    private static void Rope()
    {
        foreach (float speed in new[] { 4f, ShipSpeed })
        {
            // The hook hits a ship that is already under way.
            Vector3 suit = new(-20f, -3f, 0f), mine = Vector3.zero;
            float pull = 0f, hardest = 0f, jolt = 0f, longest = 0f, before = 0f, least = float.MaxValue;
            for (float t = 0f; t < 25f; t += Step)
            {
                var hook = new Vector3(speed * t, 0f, 0f);
                Vector3 force = ShipRopeRules.Force(hook - suit, mine, new Vector3(speed, 0f, 0f), 20f, 0.2f, ref pull, Step);
                hardest = Mathf.Max(hardest, force.magnitude);
                jolt = Mathf.Max(jolt, Mathf.Abs(pull - before) / Step);
                before = pull;
                mine += (force + Vector3.down * 4f) * Step; // The weight of the suit in water, roughly.
                mine *= 1f - 0.2f * Step;
                suit += mine * Step;
                longest = Mathf.Max(longest, (hook - suit).magnitude);
                if (t > 15f)
                {
                    least = Mathf.Min(least, mine.x);
                }
            }
            Check($"ski: a ship at {speed} m/s takes the suit along, softly", Mathf.Abs(mine.x - speed) < 0.5f && least > speed - 1f
                && longest < 20f + 0.8f * ShipRopeRules.Slips && hardest <= ShipRopeRules.Hardest + 1f,
                $"{hardest:F0} m/s2 at most, {longest - 20f:F1} m stretched, {mine.x:F1} m/s in the end");
        }
        float none = 0f;
        Check("ski: a slack rope doesn't pull",
            ShipRopeRules.Force(new Vector3(10f, 0f, 0f), Vector3.zero, new Vector3(9f, 0f, 0f), 20f, 0.2f, ref none, Step) == Vector3.zero);
        float some = 0f;
        ShipRopeRules.Force(new Vector3(25f, 0f, 0f), Vector3.zero, Vector3.zero, 20f, 0.2f, ref some, Step);
        Check("ski: the pull builds up", some > 0f && some <= ShipRopeRules.Grows * Step + 1e-5f);
    }

    private static void Reeling()
    {
        float speed = 0f, length = 30f, time = 0f;
        for (; length > 20f && time < 10f; time += Step)
        {
            speed = ShipRopeRules.ReelSpeed(1f, speed, Step);
            length = ShipRopeRules.NewLength(length, 30f, speed, Step);
        }
        Check("ski: stick forward makes the rope shorter", time is > 2f and < 4f, $"10 m in {time:F1} s");
        for (int i = 0; i < 3000; i++)
        {
            speed = ShipRopeRules.ReelSpeed(1f, speed, Step);
            length = ShipRopeRules.NewLength(length, length, speed, Step);
        }
        bool shortest = length == ShipRopeRules.Shortest;
        for (int i = 0; i < 3000; i++)
        {
            speed = ShipRopeRules.ReelSpeed(-1f, speed, Step);
            length = ShipRopeRules.NewLength(length, length, speed, Step);
        }
        Check("ski: neither too short nor too long", shortest && length == ShipRopeRules.Longest);
        float still = ShipRopeRules.ReelSpeed(0.3f, 0f, Step);
        Check("ski: a stick that is hardly moved does nothing", still == 0f);
        Check("ski: a slack rope is first pulled tight", ShipRopeRules.NewLength(30f, 15f, -1f, Step) <= 15f
            && ShipRopeRules.NewLength(30f, 15f, 0f, Step) == 30f);
    }
}
