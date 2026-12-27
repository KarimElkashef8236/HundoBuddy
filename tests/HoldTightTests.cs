using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using HundoBuddy;
using HundoBuddy.Art;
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
        Handles();
        HandleGone();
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
        Check("hang: when you are somewhere else, it is over at once", !HangRules.MayPass(HangRules.Why(300f, 0f, 0f, 0f, 99f, HangKind.Seamoth), 300f, 0f));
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
        // It steps off a cliff. In the game it is at 20 m/s after 50 metres and doesn't get much faster.
        float Depth(float t) => t < 1f ? 0f : -21f * (t - 1f - 3f * (1f - Mathf.Exp(-(t - 1f) / 3f)));
        var fall = new World { Where = t => new Vector3(0f, Depth(t), 0f), Soft = true };
        fall.Run(16f);
        Check("prawn: you stay on it all the way down a cliff", fall.Gap < 0.5f
            && HangRules.Why(fall.Gap, 21.5f, 0f, 0f, 60f, HangKind.Prawn) == HangEnd.None
            && HangRules.Why(0f, 21.5f, 0f, 0f, 60f, HangKind.Seamoth) == HangEnd.Torn
            && HangRules.Why(0f, 45f, 0f, 0f, 60f, HangKind.Prawn) == HangEnd.Torn, $"{fall.Gap:F2} m apart");
        // And the ground stops it at once, from any speed. Your knees give way, but you don't go through the suit.
        // Being a little too far away for a moment doesn't end it.
        foreach (float speed in new[] { 5f, 10f, 15f, 21f, 32f })
        {
            foreach (float frame in new[] { 1f / 120f, 1f / 72f, 1f / 40f })
            {
                float sink = 0f, up = 0f;
                // Three seconds to get that fast, one at that speed, and then the ground.
                var land = new World { Where = t => new Vector3(0f, t < 3f ? -speed * t * t / 6f : -speed * (Mathf.Min(t, 4f) - 1.5f), 0f), Soft = true, FrameTime = () => frame };
                land.Run(3.9f);
                land.Hardest = 0f;
                for (int i = 0; i < 150; i++)
                {
                    land.Run(0.02f);
                    float off = land.Me.y - land.Where(land.Fixed + 1f / 120f).y;
                    sink = Mathf.Max(sink, -off);
                    up = Mathf.Max(up, off);
                }
                Check($"prawn: it lands at {speed} m/s, {1f / frame:F0} pictures a second", sink < HangRules.Furthest + 0.1f && land.Off < 0.03f && up < 0.3f,
                    $"{sink:F2} m down, {up:F2} m up, {land.Hardest:F0} m/s2, in the end {Cm(land.Off)} off");
            }
        }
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
            HangRules.Why(gap, speed, swing, over, air, HangKind.Seamoth);
        Check("hang: all is well", Why(0.3f, 11f, 3f, 0f, 60f) == HangEnd.None && Why(0f, 0f, 0f, 0f, float.PositiveInfinity) == HangEnd.None);
        Check("hang: why it ends", Why(0f, 0f, 0f, 0f, 9f) == HangEnd.Air && Why(0f, 0f, 0f, 2f, 60f) == HangEnd.Surface
            && Why(0f, 11f, 8f, 0f, 60f) == HangEnd.Swung && Why(2f, 0f, 0f, 0f, 60f) == HangEnd.Torn
            && Why(0f, 25f, 0f, 0f, 60f) == HangEnd.Torn);
        float bow = 0.225f * 28f; // A Cyclops turns at 13 degrees a second, and its bow is 28 m from its middle.
        Check("hang: the bow of a ship that turns doesn't shake you off",
            HangRules.Why(0f, 11f, 1.2f * bow, 0f, 60f, HangKind.Hull) == HangEnd.None
            && HangRules.Why(0f, 11f, 2f * bow, 0f, 60f, HangKind.Hull) == HangEnd.Swung);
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
        foreach (bool hasHandle in new[] { false, true })
        {
            PrawnSeats.Seat At(float x, float y, float z) => PrawnSeats.Of(PrawnSeats.NumberFor(new Vector3(x, y, z)), hasHandle);
            PrawnSeats.Seat left = At(-1f, 1.6f, -0.5f), right = At(0.8f, 1.9f, 0.2f), back = At(0.1f, 1.5f, -1.4f), front = At(0.1f, 1.9f, 0.5f);
            Check("prawn: two shoulders and a back", left.Eyes.x < -0.5f && right.Eyes.x > 0.5f
                && left.Eyes.x == -right.Eyes.x && back.Eyes.x == 0f
                && back.Eyes.z < right.Eyes.z && front.Eyes.x != 0f);
            bool near = true;
            foreach (PrawnSeats.Seat seat in new[] { left, right, back })
            {
                float arm = (seat.Eyes - seat.Handle).magnitude;
                near &= arm is > 0.4f and < 0.95f;
            }
            Check("prawn: what you hold is within an arm's length", near);
            // Closer than this, the hand would be right beside your face for the whole ride.
            float ahead = right.Handle.z - right.Eyes.z;
            Check($"prawn: on a shoulder your hand is an arm ahead of your eyes, {(hasHandle ? "with" : "without")} a handle there",
                Math.Abs(ahead - 0.45f) < 0.01f && Math.Abs(left.Handle.z - left.Eyes.z - 0.45f) < 0.01f, $"{ahead * 100f:0} cm");
        }
        // Leaning forward by half a radian, while looking to the right.
        Quaternion lean = Turn(1.2f) * new Quaternion(Mathf.Sin(0.25f), 0f, 0f, Mathf.Cos(0.25f));
        Quaternion level = PrawnSeats.Level(lean);
        Check("prawn: you don't lean with the suit", (level * Vector3.up - Vector3.up).magnitude < 1e-5f
            && (level * Vector3.forward - Turn(1.2f) * Vector3.forward).magnitude < 1e-5f);
    }

    /// <summary>The yellow handles on the outside of both vehicles.</summary>
    private static void Handles()
    {
        HandleRules.Place[] moth = HandleRules.Moth, suit = HandleRules.Suit;
        const float foot = 0.030f, half = 0.095f + foot; // Of the model: a foot's radius, and from the middle to the far edge of one.
        bool square = true;
        foreach (HandleRules.Place place in moth.Concat(suit))
        {
            square &= Math.Abs(place.Way.magnitude - 1f) < 1e-4f && Math.Abs(place.Out.magnitude - 1f) < 1e-4f && Math.Abs(Vector3.Dot(place.Way, place.Out)) < 1e-4f && place.Out.y > 0.9f;
        }
        Check("grab handles: each stands straight on its hull, and points away from it", square);
        bool Same(HandleRules.Place left, HandleRules.Place right) => left.Middle == new Vector3(-right.Middle.x, right.Middle.y, right.Middle.z)
            && left.Out == new Vector3(-right.Out.x, right.Out.y, right.Out.z);
        Check("grab handles: left and right mirror each other", Same(moth[1], moth[0]) && Same(suit[1], suit[0]));

        // All of this is measured on the game's own models.
        Vector3 wing = moth[0].Middle, shoulder = suit[0].Middle, lid = suit[HandleRules.OnLid].Middle;
        Check("grab handles: the Seamoth's are clear of its flaps, and of the storage boxes that may be on its back",
            wing.x + foot < 1.106f - 0.03f && half < 0.226f - 0.05f);
        Check("grab handles: and of the arms that hold it when it is parked", moth.All(place => Math.Abs(place.Middle.z + 0.25f) > half * Math.Abs(place.Way.z) + 0.06f));
        float inner = shoulder.x - suit[0].Out.x * HandleRules.Clear;
        Check("grab handles: the suit's stand between its hatch and the flap over its modules", inner + foot < 0.713f - 0.02f && shoulder.x - 0.015f > 0.599f + 0.04f, $"{(0.713f - inner - foot) * 1000f:0} mm to the flap");
        Check("grab handles: and in front of its power cells", shoulder.z - half > -0.519f);
        Check("grab handles: the one behind is on the lid of its storage, not under it", lid.y - HandleRules.Clear > 1.80f && lid.z - foot > -1.471f && lid.z + foot < -0.983f);
        bool own = true;
        foreach (Vector3 hand in new[] { new Vector3(0.8f, 1.9f, -0.2f), new Vector3(-1f, 1.6f, -0.5f), new Vector3(0.1f, 1.5f, -1.4f) })
        {
            PrawnSeats.Seat seat = PrawnSeats.Of(PrawnSeats.NumberFor(hand), hasHandle: true);
            Vector3 middle = suit[seat.Number].Middle;
            own &= middle == seat.Handle && (middle - PrawnSeats.Of(seat.Number, hasHandle: false).Handle).magnitude < 0.3f && (seat.Eyes - middle).magnitude is > 0.4f and < 0.8f && middle.x * seat.Eyes.x >= 0f && seat.Eyes.z < middle.z;
        }
        Check("grab handles: every seat on the suit has its own, ahead of you and within your reach", own);

        ModelFile file = ModelFile.Read(ModelStock.Load(GrabHandles.Model));
        ModelFile.Shape shape = file.Shapes[file.Nodes.Single(node => node.Name == "Bar").Shape];
        float least = 1f, most = 0f, room = 1f;
        foreach (Vector3 place in shape.Places)
        {
            float far = new Vector2(place.y, place.z).magnitude;
            if (Math.Abs(place.x) < 0.05f)
            {
                least = Math.Min(least, far);
                most = Math.Max(most, far);
            }
            else if (place.y < -0.03f)
            {
                room = Math.Min(room, Math.Abs(place.x));
            }
        }
        Check("grab handles: the bar is where the fist closes, and as thick", least > 0.012f && most < 0.0165f && Math.Abs(HandleRules.Bar.Thick * 0.5f - 0.015f) < 0.001f, $"{least * 1000f:0.0} to {most * 1000f:0.0} mm");
        Check("grab handles: the feet stand on the hull, a little way in", shape.Low.y < -HandleRules.Clear - 0.002f && shape.Low.y > -HandleRules.Clear - 0.008f, $"{shape.Low.y * 1000f:0.0} mm");
        Check("grab handles: a fist has room between them and under the bar", room > HandleRules.Bar.Room + 0.043f && HandleRules.Clear - most > 0.036f, $"{room * 1000f:0} mm to a foot");
        // It is 45 cm from a rider's eyes for the whole ride, so nobody may count its corners.
        int Around(Func<Vector3, bool> where, Func<Vector3, Vector2> flat) =>
            shape.Places.Where(where).Select(place => Mathf.RoundToInt(Mathf.Atan2(flat(place).y, flat(place).x) * Mathf.Rad2Deg)).Select(angle => (angle + 360) % 360).Distinct().Count();
        int barSides = Around(place => Math.Abs(place.x) < 0.05f, place => new Vector2(place.y, place.z));
        int footSides = Around(place => place.y < -0.050f && new Vector2(Math.Abs(place.x) - 0.095f, place.z).magnitude > 0.025f, place => new Vector2(Math.Abs(place.x) - 0.095f, place.z));
        Check("grab handles: the bar and its feet are round", barSides >= 24 && footSides >= 32, $"{barSides} and {footSides} sides");
        // However a hand comes, it ends up around the bar with its palm towards the hull, and never through it.
        var random = new System.Random(8);
        float Any() => (float)random.NextDouble() * 2f - 1f;
        float worst = 1f, off = 0f;
        for (int i = 0; i < 400; i++)
        {
            bool isLeft = i % 2 == 0;
            Quaternion turn = new Quaternion(Any(), Any(), Any(), Any()).normalized;
            HandleRules.Bar.Fit(isLeft, new Vector3(Any(), Any(), Any()) * 0.2f, turn, out Vector3 wrist, out Quaternion way);
            worst = Math.Min(worst, -(way * new Vector3(0f, isLeft ? -1f : 1f, 0f)).y);
            Vector3 bar = wrist + way * HandBar.InFist(isLeft, HandleRules.Bar.Thick);
            off = Math.Max(off, Math.Max(new Vector2(bar.y, bar.z).magnitude, Math.Abs(bar.x) - HandleRules.Bar.Room));
        }
        Check("grab handles: the palm always lies on the bar from outside", worst > 0.35f && off < 0.001f, $"{worst:0.00}, {off * 1000f:0.0} mm beside it");
    }

    /// <summary>The handle in your hand is taken away while you ride.</summary>
    private static void HandleGone()
    {
        object hand = ((Array)AccessTools.Field(typeof(HangHands), "Hands").GetValue(null)).GetValue(1);
        FieldInfo on = AccessTools.Field(hand.GetType(), "On"), thing = AccessTools.Field(hand.GetType(), "Thing"), holding = AccessTools.Field(hand.GetType(), "Holding");
        // As PutOn leaves it. Without Unity, a Transform that was never made is the same as one that was destroyed.
        thing.SetValue(hand, FormatterServices.GetUninitializedObject(typeof(HangThing)));
        on.SetValue(hand, FormatterServices.GetUninitializedObject(typeof(Transform)));
        HangHands.Keep(1);
        Check("hang: when the handle in your hand is taken away, the hand stays where it was", (bool)holding.GetValue(hand) && on.GetValue(hand) is null);
        HangHands.TakeOff(1);
        HangHands.Keep(1);
        Check("hang: and once you let go, nothing holds it there", !(bool)holding.GetValue(hand));
        HangHands.Reset();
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
