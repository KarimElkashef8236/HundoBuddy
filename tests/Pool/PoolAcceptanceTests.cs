using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>
/// The whole way of a shot, from two trembling hands to the balls lying still, against what is published about real tables.
/// Every row has the measured or published number, ours, and how far apart they may be. The sources are named at each part;
/// "TP" and "faq" are billiards.colostate.edu and drdavepoolinfo.com.
///
/// Each stroke is also played from the other hand and, out of its messages, on the friend's PC.
/// </summary>
internal static class PoolAcceptanceTests
{
    private const double Degree = Math.PI / 180, Mph = 0.44704, Foot = 0.3048;
    private static readonly double[] Rates = { 72, 90, 120 };

    private static double _offMirror;
    private static int _strokes, _mirrored, _others, _touched;
    private static string _firstOther;

    public static void Run()
    {
        _offMirror = 0;
        _strokes = _mirrored = _others = _touched = 0;
        _firstOther = null;
        Stun();
        Rolling();
        Follow();
        Draw();
        Rail();
        Swerve();
        Masse();
        Squirt();
        Throw();
        Jump();
        Scoop();
        Miscue();
        DoubleHit();
        NoHoles();
        NothingInFront();
        SoftPush();
        Check("acceptance: the same stroke from the left hand gives the mirrored shot", _mirrored > 100 && _offMirror < 1e-6,
            $"{_mirrored} shots, {_offMirror * 1000:0.000000} mm apart");
        Check("acceptance: out of the messages the friend's PC gets the same balls, to the last bit", _strokes > 300 && _others == 0,
            $"{_strokes} shots, {_touched} of them with further touches, {_others} differ {_firstOther}");
    }

    // ---------- A stroke ----------

    /// <summary>One look at a ball.</summary>
    private struct Look
    {
        public double Time, X, Y, Z, Vx, Vy, Vz, Wx, Wy, Wz;
        public BallMode Mode;

        public readonly double Speed => Math.Sqrt(Vx * Vx + Vy * Vy);
    }

    /// <summary>What he wants to do.</summary>
    private sealed class Wish
    {
        public TableSize Table = TableSize.Pool9;
        public CueKind Cue = CueKind.Usual;
        public double X = -0.6, Way, Speed = 2, Steep = double.NaN, Behind = 0.25;
        /// <summary>Metres beside the middle of the ball at which the tip shall touch it.</summary>
        public double Side, High;
        /// <summary>He holds the grip of the bridge hand, so that the bridge is as high as that hand.</summary>
        public bool IsGripped;
        public bool HasSecondTouch = true;
        public double Tremble = MadeUpHands.Calm;
        public Action<PoolLayout> Balls = _ => { };
        /// <summary>Null: a swing. Else a slow hand that goes on so far.</summary>
        public double? Through;
        public double Until = 60;
    }

    /// <summary>What has come of it.</summary>
    private sealed class Shot
    {
        public CueStrike Strike;
        public int Strikes;
        public PoolRun Run;
        public MadeUpHands Hands;
        public readonly List<PoolTouch> Touches = new();
        public readonly List<Look>[] Way = new List<Look>[PoolBalls.Most];
        public readonly List<ShotNote> Notes = new();

        public Look After(int ball, double time) => Way[ball].FirstOrDefault(look => look.Time >= time) is { Time: > 0 } found ? found : Way[ball][Way[ball].Count - 1];

        public double Hit(int one, int other)
        {
            foreach (ShotNote note in Notes)
            {
                if (note.Kind == NoteKind.Ball && ((note.A == one && note.B == other) || (note.A == other && note.B == one)))
                {
                    return note.Time;
                }
            }
            return double.NaN;
        }

        public double Hit(NoteKind kind, int ball)
        {
            foreach (ShotNote note in Notes)
            {
                if (note.Kind == kind && note.A == ball)
                {
                    return note.Time;
                }
            }
            return double.NaN;
        }

    }

    private static MadeUpHands Hands(Wish wish, int seed, bool isLeft)
    {
        var hands = new MadeUpHands(seed * 7 + 1) { Tremble = wish.Tremble, Rate = Rates[seed % 3], Now = seed % 97 * 0.0013, BridgeBehind = wish.Behind };
        hands.Scene.Table = TablePlan.Of(wish.Table);
        hands.Scene.Cue = wish.Cue;
        hands.Scene.HasSecondTouch = wish.HasSecondTouch;
        hands.Way = new V3(Math.Cos(wish.Way * Degree), Math.Sin(wish.Way * Degree), 0);
        hands.PutBall(wish.X, 0);
        wish.Balls(hands.Scene.Layout);
        double more = (hands.Radius + CueKinds.Of(wish.Table, wish.Cue).TipRadius) / hands.Radius;
        hands.Side = wish.Side * more;
        hands.High = wish.High * more;
        if (!double.IsNaN(wish.Steep))
        {
            double steep = wish.Steep * Degree;
            hands.High /= Math.Cos(steep);
            hands.LineHigh = hands.Radius + hands.High + Math.Tan(steep) * wish.Behind;
            hands.FistBehind = Math.Min(0.9, Math.Max(0.45, 0.32 / Math.Cos(steep)));
        }
        if (isLeft)
        {
            PoolLayout layout = hands.Scene.Layout;
            for (int i = 0; i < PoolBalls.Most; i++)
            {
                layout.Y[i] = -layout.Y[i];
            }
        }
        bool isGripped = wish.IsGripped;
        hands.Disturb = (double time, ref CueInput input) =>
        {
            if (isGripped)
            {
                input.IsHighHeld = true;
                input.Bridge.z += 0.02;
            }
            if (isLeft)
            {
                input.Grip.y *= -1;
                input.GripNow.y *= -1;
                input.Alone.y *= -1;
                input.Bridge.y *= -1;
                input.Eyes.y *= -1;
                input.Look.y *= -1;
            }
        };
        return hands;
    }

    /// <summary>He strikes, and it is seen on his PC, on the friend's, and in the mirror.</summary>
    private static Shot Play(Wish wish, int seed = 0)
    {
        Shot shot = Strike(wish, seed, false);
        if (shot.Strikes != 1)
        {
            return shot;
        }
        Friend(wish, shot);
        if (seed % 4 == 0)
        {
            Shot left = Strike(wish, seed, true);
            _mirrored++;
            for (int i = 0; i < PoolBalls.Most; i++)
            {
                PoolBall a = shot.Run.Ball(i), b = left.Strikes == 1 ? left.Run.Ball(i) : null;
                if (a.Mode < BallMode.Down)
                {
                    _offMirror = Math.Max(_offMirror, b == null ? 1 : Math.Max(Math.Abs(a.x - b.x), Math.Abs(a.y + b.y)));
                }
            }
        }
        return shot;
    }

    private static Shot Strike(Wish wish, int seed, bool isLeft)
    {
        MadeUpHands hands = Hands(wish, seed, isLeft);
        var shot = new Shot { Hands = hands, Run = PoolStrokeTests.Real(hands) };
        Action<PoolTouch> touched = hands.Touched;
        hands.Touched = touch =>
        {
            touched(touch);
            shot.Touches.Add(touch);
        };
        double at = wish.Through is double follow ? PoolPushTests.Through(hands, wish.Speed, follow, true)
            : hands.Swing(wish.Speed, seed % 2 == 0 ? MadeUpHands.Kind.Faster : MadeUpHands.Kind.Even);
        hands.Until(at + (wish.Through is double far ? 0.4 / wish.Speed + 1 : 0.4));
        shot.Strikes = hands.Strikes.Count;
        if (shot.Strikes != 1)
        {
            return shot;
        }
        shot.Strike = hands.Strikes[0];
        return shot;
    }

    /// <summary>The strike and the touches as messages, the touches in the wrong order. There every step of every ball is looked at.</summary>
    private static void Friend(Wish wish, Shot shot)
    {
        PoolLayout layout = shot.Hands.Scene.Layout;
        var sent = new StrikeMessage { Game = 3, Shot = 9, CueX = layout.X[0], CueY = layout.Y[0], Strike = shot.Strike.Round() };
        bool isRight = PoolCodec.TryRead(PoolCodec.Pack(sent), out StrikeMessage got);
        var run = new PoolRun();
        run.Start(wish.Table, ClothSpeed.Normal, layout, got.Strike, null);
        for (int i = shot.Touches.Count - 1; i >= 0; i--)
        {
            Seven floats = PoolCodec.Pack(new TouchMessage { Game = 3, Shot = 9, From = (byte)i, Count = 1, One = shot.Touches[i] }, out byte data);
            isRight &= PoolCodec.TryRead(data, floats, out TouchMessage touch);
            run.Touch(touch.One);
        }
        for (int i = 0; i < PoolBalls.Most; i++)
        {
            shot.Way[i] = new List<Look>();
        }
        double seen = -1;
        while (!run.Work(1))
        {
            double time = run.Watched.Time;
            if (time <= seen || time > wish.Until)
            {
                continue;
            }
            seen = time;
            for (int i = 0; i < PoolBalls.Most; i++)
            {
                if (PoolBalls.Has(layout.On, i))
                {
                    PoolBall b = run.Ball(i);
                    shot.Way[i].Add(new Look
                    {
                        Time = time, X = b.x, Y = b.y, Z = b.z, Vx = b.vx, Vy = b.vy, Vz = b.vz, Wx = b.wx, Wy = b.wy, Wz = b.wz, Mode = b.Mode,
                    });
                }
            }
        }
        PoolSim sim = run.Watched.Sim;
        for (int i = 0; i < sim.NoteCount; i++)
        {
            shot.Notes.Add(sim.Notes[i]);
        }
        isRight &= run.Known == shot.Run.Known;
        for (int i = 0; i < PoolBalls.Most; i++)
        {
            PoolBall a = run.Ball(i), b = shot.Run.Ball(i);
            isRight &= a.x == b.x && a.y == b.y && a.z == b.z && a.Pocket == b.Pocket;
        }
        _strokes++;
        _touched += shot.Touches.Count > 0 ? 1 : 0;
        if (!isRight)
        {
            _others++;
            _firstOther ??= $"({wish.Table} {wish.Cue} {wish.Speed} m/s, {shot.Touches.Count} touches)";
        }
    }

    // ---------- Numbers ----------

    /// <summary>The middle one of nine strokes by hands that tremble.</summary>
    private static double Middle(Func<int, double> stroke, int count = 9)
    {
        double[] all = Enumerable.Range(0, count).Select(stroke).OrderBy(one => double.IsNaN(one) ? double.MaxValue : one).ToArray();
        return all[count / 2];
    }

    /// <summary>One table of rows: a name, what is published, ours, and what may lie between.</summary>
    private static void Rows(string what, string unit, IEnumerable<(string Name, double Real, double Ours, double May)> rows)
    {
        bool isRight = true;
        string found = "";
        foreach ((string name, double real, double ours, double may) in rows)
        {
            bool isIn = Math.Abs(ours - real) <= may;
            isRight &= isIn;
            found += $" {name}: {real:0.##} real, {ours:0.##} ours{(isIn ? "" : " (!)")};";
        }
        Check($"acceptance: {what}", isRight, $"({unit}){found}");
    }

    private static double Turned(double from, double to)
    {
        double turn = to - from;
        return turn > 180 ? turn - 360 : turn < -180 ? turn + 360 : turn;
    }

    private static double WayOf(in Look look) => Math.Atan2(look.Vy, look.Vx) / Degree;

    /// <summary>The first look at which a ball rolls after this moment.</summary>
    private static Look Rolls(Shot shot, int ball, double from)
    {
        double radius = shot.Hands.Radius;
        Look last = default;
        foreach (Look look in shot.Way[ball])
        {
            last = look;
            if (look.Time > from + 0.003 && look.Mode == BallMode.Table && Math.Abs(look.Vx - radius * look.Wy) + Math.Abs(look.Vy + radius * look.Wx) < 1e-5)
            {
                break;
            }
        }
        return last;
    }

    /// <summary>Metres that it goes forward from this place, if no cushion were in its way: until it rolls, and then rolling out.</summary>
    private static double RollsOut(Shot shot, int ball, double from, double place)
    {
        Look rolls = Rolls(shot, ball, from);
        return rolls.X - place + Math.Sign(rolls.Vx) * rolls.Vx * rolls.Vx / (2 * TableBodies.Of(shot.Hands.Scene.Table.Kind, ClothSpeed.Normal).muR * PoolSim.G);
    }

    // ---------- Along and beside the way of the cue ball ----------

    /// <summary>A ball so far in front, met so far beside its middle: 0 is a full hit, 30 degrees a half ball, 90 a miss.</summary>
    private static Action<PoolLayout> Met(double x, double travel, double cut) => layout =>
        layout.Put(1, x + travel + 2 * TableBodies.Of(TableSize.Pool9, ClothSpeed.Normal).R * Math.Cos(cut * Degree),
            2 * TableBodies.Of(TableSize.Pool9, ClothSpeed.Normal).R * Math.Sin(cut * Degree));

    /// <summary>
    /// faq/30-90-rules: a cue ball that slides without spin leaves at a right angle to the other one, a little less because
    /// balls aren't quite springy.
    /// </summary>
    private static void Stun()
    {
        var rows = new List<(string, double, double, double)>();
        foreach (double speed in new[] { 1.5, 3, 5 })
        {
            foreach ((string name, double cut) in new[] { ("quarter", 48.6), ("half", 30.0), ("three quarters", 14.5) })
            {
                double low = -0.5, high = 0.1;
                Wish With(double part) => new() { X = -0.3, Speed = speed, High = part * 0.028575, Balls = Met(-0.3, 0.3, cut), Until = 1 };
                for (int i = 0; i < 9; i++) // As much draw as is used up right at the ball.
                {
                    double middle = 0.5 * (low + high);
                    Wish wish = With(middle);
                    wish.Tremble = 0;
                    Shot shot = Play(wish, 1);
                    bool isLow = shot.After(0, shot.Hit(0, 1) - 0.003).Wy < 0;
                    (low, high) = isLow ? (middle, high) : (low, middle);
                }
                rows.Add(($"{name} ball {speed} m/s", 90, Middle(i =>
                {
                    Shot shot = Play(With(0.5 * (low + high)), i);
                    double after = shot.Hit(0, 1) + 0.04;
                    return Math.Abs(Turned(WayOf(shot.After(0, after)), WayOf(shot.After(1, after))));
                }), 11));
            }
        }
        Rows("a stunned cue ball leaves at a right angle", "degrees", rows);
    }

    /// <summary>TP B.13: a rolling one leaves by about 30 degrees, however it is met.</summary>
    private static void Rolling() => Rows("a rolling cue ball leaves by about 30 degrees", "degrees", new[] { ("quarter ball", 48.6, 27.0), ("half ball", 30, 33.4), ("three quarters", 14.5, 27.5) }
        .Select(row => (row.Item1, row.Item3, Middle(i =>
        {
            Shot shot = Play(new Wish { X = -0.7, Speed = 1.35, High = 0.4 * 0.028575, Balls = Met(-0.7, 0.7, row.Item2) }, i);
            return Math.Abs(WayOf(Rolls(shot, 0, shot.Hit(0, 1))));
        }), 3.0)));

    /// <summary>TP B.5: after a full hit of a rolling ball the other one goes 6.1 times as far, with balls that lose nothing.</summary>
    private static void Follow()
    {
        var rows = new List<(string, double, double, double)>();
        foreach (double speed in new[] { 1.0, 2, 3 })
        {
            double far = 0;
            double ratio = Middle(i =>
            {
                Shot shot = Play(new Wish { X = -0.8, Speed = speed, High = 0.4 * 0.028575, Balls = Met(-0.8, 0.8, 0) }, i);
                double hit = shot.Hit(0, 1);
                far = RollsOut(shot, 0, hit, 0);
                return RollsOut(shot, 1, hit, 2 * shot.Hands.Radius) / far;
            });
            rows.Add(($"{speed} m/s, on by {far:0.00} m", 6.08, ratio, 1.3));
        }
        Rows("follow: the other ball goes about six times as far", "times", rows);
    }

    /// <summary>TP B.8: how far a cue ball comes back from a full hit, by the speed of the cue and where the tip touches it.</summary>
    private static void Draw() => Rows("draw", "feet", new[]
        { (5.263, 1, 0.823, 2.6), (6.579, 1, 0.877, 6.2), (9.211, 1, 0.927, 16.2), (6.579, 4, 0.618, 0.0), (9.211, 4, 0.779, 5.3) }.Select(row =>
        {
            (double mph, double feet, double part, double real) = row;
            double x = feet > 2 ? -0.6 : 0.2;
            return ($"{mph} mph, {feet} ft away, {part:0.00} of the most", real, Middle(i =>
            {
                Shot shot = Play(new Wish { X = x, Speed = mph * Mph, High = -part * 0.5 * 0.028575, Balls = Met(x, feet * Foot, 0), Until = 6 }, i);
                return -RollsOut(shot, 0, shot.Hit(0, 1), x + feet * Foot) / Foot;
            }), 0.6 + 0.2 * real);
        }));

    /// <summary>faq/bank-kick/effects: straight across at a lag's speed, a third of the side is one diamond, two thirds two, all of it three.</summary>
    private static void Rail()
    {
        double Kick(double part)
        {
            double way = 90, x = -0.6;
            Shot Go(int seed, double tremble) => Play(new Wish { X = x, Way = way, Speed = 2, Side = part * 0.5 * 0.028575, Tremble = tremble }, seed);
            for (int i = 0; i < 2; i++) // He knows that side throws the ball off his line, and aims beside it.
            {
                Shot shot = Go(1, 0);
                Look rail = shot.After(0, shot.Hit(NoteKind.Cushion, 0) - 0.002);
                way += Math.Atan2(rail.X - x, rail.Y) / Degree;
            }
            return Middle(i =>
            {
                Shot shot = Go(i, MadeUpHands.Calm);
                double hit = shot.Hit(NoteKind.Cushion, 0), at = shot.After(0, hit).X;
                TableBody body = TableBodies.Of(TableSize.Pool9, ClothSpeed.Normal);
                foreach (Look look in shot.Way[0])
                {
                    if (look.Time > hit + 0.01 && look.Y < body.cR + 0.002 - 0.5 * body.W)
                    {
                        return Math.Abs(look.X - at) / (body.L / 8);
                    }
                }
                return double.NaN;
            });
        }
        Rows("side off a rail", "diamonds", new[] { (0, 0.0), (1, 1.0), (2, 2.0), (3, 3.0) }.Select(row => ($"{row.Item1}/3 of the side", row.Item2, Kick(row.Item1 / 3.0), 0.05 + 0.22 * row.Item2)));
    }

    // ---------- Raised cues and side ----------

    /// <summary>TP A.19, the line of Coriolis: where the ball goes in the end. Real ones stay a little behind it.</summary>
    private static (string, double, double, double) Curve(double steep, double speed, double side, double low, double may)
    {
        double law = Math.Atan2(side * Math.Sin(steep * Degree), Math.Cos(steep * Degree) - low) / Degree;
        return ($"{steep} degrees raised, {side} R aside{(low > 0 ? $", {low} R low" : "")}", law, Middle(i =>
        {
            Shot shot = Play(new Wish { Steep = steep, Behind = steep > 65 ? 0.1 : 0.15, Speed = speed, Side = side * 0.028575, High = -low * 0.028575, IsGripped = true, Until = 6 }, i);
            return shot.Strikes == 1 ? -WayOf(Rolls(shot, 0, 0.02)) : double.NaN;
        }), may);
    }

    private static void Swerve() => Rows("swerve", "degrees off his line", new[] { Curve(10, 2, 0.4, 0, 3), Curve(20, 2.5, 0.4, 0, 3) });

    private static void Masse() => Rows("masse", "degrees off his line", new[]
    {
        Curve(30, 2, 0.4, 0, 3.5), Curve(45, 2, 0.4, 0, 3.5), Curve(45, 2, 0.3, 0.3, 4), Curve(60, 2, 0.3, 0, 4), Curve(60, 2, 0.3, 0.3, 6), Curve(70, 2, 0.2, 0.3, 10),
    });

    /// <summary>Billiards Digest, September 2007, and the robot of faq/squirt/published-data: 15 mph, 50 inches.</summary>
    private static void Squirt()
    {
        double Off(double side, CueKind cue, double speed) => Middle(i =>
        {
            Shot shot = Play(new Wish { X = -0.7, Cue = cue, Speed = speed, Side = side, Until = 0.1 }, i);
            return WayOf(shot.After(0, 0.0075));
        });
        double Robot(CueKind cue) => 50 * 25.4 * 0.5 * (Math.Tan(Off(0.006, cue, 15 * Mph / 1.3) * Degree) + Math.Tan(Off(0.012, cue, 15 * Mph / 1.3) * Degree));
        Rows("squirt", "degrees, and mm for the robot", new[]
        {
            ("0.21 inch aside", 0.85, Off(0.21 * 0.0254, CueKind.Usual, 5), 0.4), ("0.36 inch", 1.45, Off(0.36 * 0.0254, CueKind.Usual, 5), 0.5),
            ("0.51 inch", 2.5, Off(0.51 * 0.0254, CueKind.Usual, 5), 0.5), ("robot, playing cue", 42.3, Robot(CueKind.Usual), 5), ("robot, break cue", 49.5, Robot(CueKind.Break), 5),
        });
    }

    /// <summary>
    /// sfbilliards.com/Misc/throw.gif: two balls that touch, the first one is met full. So much the second one goes beside
    /// the line through both.
    /// </summary>
    private static void Throw()
    {
        double radius = TableBodies.Of(TableSize.Pool9, ClothSpeed.Normal).R;
        double Off(double cut, double mph) => Middle(i =>
        {
            Shot shot = Play(new Wish
            {
                X = -0.12, Speed = mph * Mph / 1.25, Until = 1, Balls = layout =>
                {
                    layout.Put(1, 2 * radius, 0);
                    layout.Put(2, 2 * radius + 2 * radius * Math.Cos(cut * Degree), 2 * radius * Math.Sin(cut * Degree));
                },
            }, i);
            PoolLayout from = shot.Hands.Scene.Layout;
            double line = Math.Atan2(from.YOf(2) - from.YOf(1), from.XOf(2) - from.XOf(1)) / Degree;
            return line - WayOf(shot.After(2, shot.Hit(1, 2) + 0.004));
        });
        Rows("throw", "degrees", new[]
        {
            (6, 2, 1.0), (12, 2, 2.33), (15, 2, 3.25), (27, 1, 6.0), (45, 1, 5.33), (63, 1, 5.23), (27, 2, 4.77), (45, 2, 3.67), (63, 2, 3.45), (27, 4.5, 3.67), (45, 4.5, 2.18),
            (63, 4.5, 1.57),
        }.Select(row => ($"{row.Item1} degrees at {row.Item2} mph", row.Item3, Off(row.Item1, row.Item2), 1.5)));
    }

    // ---------- Jumps, slips and touches ----------

    /// <summary>The cue ball is beyond the ball in its way, and has not touched it.</summary>
    private static bool IsOver(Shot shot, double away)
    {
        double hit = shot.Hit(0, 1);
        return shot.Way[0].Any(look => (double.IsNaN(hit) || look.Time < hit) && look.X > shot.Hands.Ball.x + away + shot.Hands.Radius && look.Mode < BallMode.Down);
    }

    private static int Over(CueKind cue, double steep, double speed, double low, int count) => Enumerable.Range(0, count).Count(i =>
    {
        Shot shot = Play(new Wish
        {
            Table = TableSize.Pool8, Cue = cue, Steep = steep, Behind = 0.15, Speed = speed, High = -low * 0.028575, IsGripped = low != 0, Until = 1.5,
            Balls = layout => layout.Put(1, -0.6 + 0.25, 0),
        }, i);
        return shot.Strikes == 1 && IsOver(shot, 0.25);
    });

    /// <summary>What a jump cue is sold for, and what a playing cue doesn't do: it is too heavy to get out of the way of the ball.</summary>
    private static void Jump()
    {
        string wrong = "";
        int light = 0, heavy = 0, all = 0;
        foreach (double steep in new[] { 35.0, 45, 55 })
        {
            foreach (double speed in new[] { 4.0, 5, 6 })
            {
                foreach (double low in new[] { 0.0, 0.25 })
                {
                    int over = Over(CueKind.Jump, steep, speed, low, 4), usual = Over(CueKind.Usual, steep, speed, low, 4);
                    (light, heavy, all) = (light + over, heavy + usual, all + 4);
                    wrong += over >= 3 && usual == 0 ? "" : $" {steep} degrees {speed} m/s {low} R low: {over} and {usual} of 4;";
                }
            }
        }
        Check("acceptance: over a ball 25 cm away with the jump cue, and not with the playing cue", wrong == "" && light > 0.95 * all,
            $"{light} and {heavy} of {all} from 35 to 55 degrees and 4 to 6 m/s{wrong}");
    }

    /// <summary>
    /// Under the ball with a cue that lies nearly flat: on a real table that is a foul and a hop. Here the cloth stops the
    /// tip, or the bridge rises, and the ball stays low as well.
    /// </summary>
    private static void Scoop()
    {
        double highest = 0;
        int over = 0, strikes = 0, all = 0;
        foreach (double low in new[] { 0.45, 0.6, 0.75, 0.9, 1.05 })
        {
            foreach (double speed in new[] { 1.5, 3, 6 })
            {
                foreach (CueKind cue in new[] { CueKind.Usual, CueKind.Jump })
                {
                    foreach (bool isBallThere in new[] { false, true })
                    {
                        Shot shot = Play(new Wish
                        {
                            Cue = cue, Speed = speed, High = -low * 0.028575, Until = 1, Balls = layout =>
                            {
                                if (isBallThere)
                                {
                                    layout.Put(1, -0.6 + 0.25, 0);
                                }
                            },
                        }, all++);
                        strikes += shot.Strikes;
                        double hop = shot.Way[0].Where(look => look.X < 0.6 && look.Vx > 0).Max(look => look.Z) - shot.Hands.Radius;
                        highest = isBallThere ? highest : Math.Max(highest, hop);
                        over += isBallThere && IsOver(shot, 0.25) ? 1 : 0;
                    }
                }
            }
        }
        Check("acceptance: a scoop under the ball is no jump", strikes == all && over == 0 && highest < 0.025,
            $"{strikes} of {all} strikes, {1000 * highest:0} mm high at the most, {over} over a ball");
    }

    /// <summary>faq/cue-tip/miscue-limit: from half of the radius on, in tests with new chalk at 0.55 to 0.6.</summary>
    private static void Miscue()
    {
        string found = "", wrong = "";
        foreach (double speed in new[] { 1.0, 3, 6 })
        {
            foreach (int hand in new[] { 1, -1 })
            {
                foreach ((double part, bool slips) in new[] { (0.40, false), (0.47, false), (0.57, true), (0.7, true) })
                {
                    int count = Enumerable.Range(0, 6).Count(i =>
                    {
                        Shot shot = Play(new Wish { Speed = speed, Side = hand * part * 0.028575, Until = 0.2 }, i);
                        return shot.Strikes == 1 && shot.Run.IsMiscue && shot.After(0, 0.1).Speed < 0.7 * speed;
                    });
                    wrong += count == (slips ? 6 : 0) ? "" : $" {speed} m/s {hand * part} R: {count} of 6;";
                }
            }
        }
        found = "none at 0.47 of the radius, all at 0.57, from 1 to 6 m/s";
        Check("acceptance: the tip slips at the edge of the ball, published are 0.5 to 0.6 of the radius", wrong == "", wrong == "" ? found : wrong);
    }

    /// <summary>
    /// faq/foul/double-hit: a level cue that goes through strikes a cue ball again that another ball has stopped right in
    /// front of it. Some 10 to 15 cm behind it nobody's cue still gets there at full speed.
    /// </summary>
    private static void DoubleHit()
    {
        string wrong = "";
        int near = 0, far = 0, off = 0, all = 0;
        foreach (double speed in new[] { 1.0, 1.5, 2, 2.5, 3, 3.5, 4, 5, 6 })
        {
            foreach (double high in new[] { -0.3, 0, 0.2 })
            {
                int Twice(double gap, bool hasSecondTouch) => Enumerable.Range(0, 4).Count(i =>
                {
                    Shot shot = Play(new Wish
                    {
                        X = -0.3, Speed = speed, High = high * 0.028575, Until = 0.5, HasSecondTouch = hasSecondTouch, Balls = Met(-0.3, gap, 0),
                    }, i);
                    return shot.Strikes == 1 && shot.Run.Touches > 1;
                });
                int two = Twice(0.05, true), none = Twice(0.15, true), without = Twice(0.05, false);
                (near, far, off, all) = (near + two, far + none, off + without, all + 4);
                wrong += two >= 3 && none == 0 && without == 0 ? "" : $" {speed} m/s {high} R high: {two}, {none}, {without} of 4;";
            }
        }
        Check("acceptance: a ball 5 cm in front makes a double hit, one 15 cm in front doesn't", wrong == "" && near > 0.95 * all,
            $"{near} and {far} of {all}, {off} without the setting{wrong}");
    }

    /// <summary>There is no distance in between at which the second hit is missed: a fast tip is past the ball between two pictures.</summary>
    private static void NoHoles()
    {
        string wrong = "";
        int all = 0;
        foreach (double gap in new[] { 0.01, 0.02, 0.03, 0.04, 0.05, 0.06, 0.07 })
        {
            foreach (double speed in new[] { 1.0, 1.5, 2, 3, 4, 5, 6 })
            {
                int two = Enumerable.Range(0, 6).Count(i => Play(new Wish { X = -0.3, Speed = speed, Until = 0.1, Balls = Met(-0.3, gap, 0) }, 2 * i + 1).Run.Touches > 1);
                all += two;
                wrong += two >= 5 ? "" : $" {100 * gap:0} cm {speed} m/s: {two} of 6;";
            }
        }
        Check("acceptance: every ball from 1 to 7 cm in front makes a double hit", wrong == "", $"{all} of {7 * 7 * 6}{wrong}");
    }

    /// <summary>A ball that nothing stops is struck once, wherever the tip meets it, with whatever cue.</summary>
    private static void NothingInFront()
    {
        var chance = new Random(12);
        int all = 0, twice = 0;
        string first = "";
        for (int i = 0; i < 400; i++)
        {
            double part = 0.65 * Math.Sqrt(chance.NextDouble()), around = 2 * Math.PI * chance.NextDouble();
            var wish = new Wish
            {
                Cue = (CueKind)(i % 3), X = -0.9, Speed = 0.9 + 7 * chance.NextDouble(), Steep = i % 4 == 0 ? 5 + 20 * chance.NextDouble() : double.NaN,
                Side = part * Math.Cos(around) * 0.028575, High = part * Math.Sin(around) * 0.028575, Tremble = MadeUpHands.Rough, Until = 0.1,
            };
            Shot shot = Play(wish, i);
            all += shot.Strikes;
            if (shot.Strikes == 1 && shot.Run.Touches != 1)
            {
                twice++;
                first = first.Length > 0 ? first : $" {wish.Cue} {wish.Speed:0.0} m/s {wish.Steep:0} degrees {part * Math.Cos(around):0.00} {part * Math.Sin(around):0.00} R: {shot.Run.Touches}";
            }
        }
        Check("acceptance: a ball with nothing in front of it is struck once", all > 350 && twice == 0, $"{all} strokes, {twice} touched it again{first}");
    }

    /// <summary>A hand that goes on slowly pushes the ball in front of it, as it does on a table: both go as far.</summary>
    private static void SoftPush() => Rows("a soft push stays with the ball", "of the way of the hand", new[] { 0.08, 0.15, 0.25, 0.35 }.Select(speed =>
        ($"{speed} m/s", 1.0, Middle(i =>
        {
            Shot shot = Play(new Wish { Speed = speed, Through = 0.2 }, i);
            double end = shot.Strike.At + 0.13 / speed;
            return shot.Strikes == 1 ? (shot.Run.CueBall(end - shot.Strike.At + PoolStrike.TouchAt).x - shot.Hands.Ball.x) / (shot.Hands.Forward(end) - 0.03) : 0;
        }), 0.15)));
}
