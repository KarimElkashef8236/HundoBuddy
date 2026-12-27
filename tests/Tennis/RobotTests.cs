using System;
using System.Threading.Tasks;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have one, too.

/// <summary>The computer player: that it plays by the rules and by its eyes, strikes what it plans, and is as strong as it should be.</summary>
internal static partial class RobotTests
{
    private static bool IsLong => TableTennisTests.IsLong;

    private static readonly RobotLevel[] Levels = { RobotLevel.KnockUp, RobotLevel.Friendly, RobotLevel.Club, RobotLevel.Strong };

    public static void Run()
    {
        Aims();
        Serves();
        Eyes();
        Manners();
        Smashes();
        Moves();
        Strength();
        Friendly();
        Rates();
        KnockUp();
        LikePeople();
        Garbage();
        MachineTests.Run();
        RobotMatchTests.Run();
    }

    // ---------- One ball ----------

    /// <summary>A robot at end B that has nothing to do yet, and one ball for it.</summary>
    private sealed class OneBall
    {
        public readonly Robot Robot;
        public readonly Flight Ball = new();
        public readonly Swing Swing = new();
        public readonly double Zero = 101.0, Frame;
        public BatPose Bat;
        public Contact Contact;
        public Launch Answer;
        public byte Card;
        private double _shown = 100.0;

        public OneBall(RobotLevel level, int seed, in Launch ball, double rate = 90)
        {
            Robot = new Robot(level, seed) { Errors = 0 };
            Frame = 1.0 / rate;
            Ball.Compute(ball);
        }

        /// <summary>One picture. True when the ball was struck in it.</summary>
        public bool Step()
        {
            _shown += Frame;
            bool isThere = _shown >= Zero;
            var view = new RobotView { Me = Side.B, Word = Side.B, Phase = Phase.In, Incoming = isThere ? Ball : null, IncomingZero = Zero, HasBall = isThere };
            Robot.Play(view, _shown, _shown, 90, out FrameInput input);
            Bat = new BatPose { Place = input.Bat.Place, Way = input.Bat.Way };
            Swing.Push(_shown, ref Bat, false);
            if (!isThere || !Swing.Find(Ball, Zero, TennisNumbers.Rim(HelpLevel.ALittle), 0.0, out Contact)
                || !Stroke.Strike(Contact, Robot.Bat, Side.B, HitKind.Return, HelpLevel.Off, out Answer, out StrokeFacts facts))
            {
                return false;
            }
            Card = facts.Card;
            return true;
        }

        public bool PlayAll()
        {
            while (_shown < Zero + 2.0)
            {
                if (Step())
                {
                    return true;
                }
            }
            return false;
        }

        public double Now => _shown - Zero;
    }

    private static Launch From(double x, double y, double z, double vx, double vy, double vz, double top) => new Launch
    {
        P = new V3(x, y, z), V = new V3(vx, vy, vz), W = new V3(0, top * 2.0 * Math.PI, 0), By = Side.A,
    };

    // ---------- What it does with the ball ----------

    private static void Aims()
    {
        var results = new string[Levels.Length * 3];
        var isFine = new bool[results.Length];
        Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            RobotLevel level = Levels[i / 3];
            int strokes = 0, good = 0, balls = 0;
            for (int k = 0; k < (IsLong ? 12 : 1); k++)
            {
                var table = new RobotTable(new Robot(level, 11 + k) { Errors = 0 }, new Robot(level, 21 + k) { Errors = 0 }, 1, new[] { 36.0, 90.0, 120.0 }[i % 3]);
                while (table.Time < (IsLong ? 120.0 : 25.0))
                {
                    table.Step();
                }
                strokes += table.A.Strokes + table.B.Strokes;
                good += table.A.Good + table.B.Good;
                balls += table.A.Balls + table.B.Balls;
            }
            isFine[i] = strokes > 15 && good >= 0.98 * strokes && strokes >= 0.95 * balls;
            results[i] = $"{good} of {strokes} strokes, {balls} balls";
        });
        for (int i = 0; i < results.Length; i += 3)
        {
            Check($"tennis robot: {Levels[i / 3]} without mistakes lands what it strikes, at 36, 90 and 120 pictures", isFine[i] && isFine[i + 1] && isFine[i + 2],
                $"{results[i]}; {results[i + 1]}; {results[i + 2]}");
        }
    }

    private static void Serves()
    {
        foreach (RobotLevel level in Levels)
        {
            int serves = 0, good = 0, faults = 0;
            // At both ends, without mistakes and with the ones that it usually makes. Nobody brings them back.
            RobotTable[] tables = Matches(IsLong ? 240 : 12, k =>
            {
                var robot = new Robot(level, k) { Errors = k / 2 % 2 };
                var table = new RobotTable(k % 2 == 0 ? robot : null, k % 2 == 0 ? null : robot, k, new[] { 36, 72, 120 }[k % 3], serve: ServeRules.Strict);
                table.A.Returns = table.B.Returns = 0.0;
                return table;
            }, IsLong ? 40 : 14);
            for (int k = 0; k < tables.Length; k++)
            {
                RobotTable.Seat seat = k % 2 == 0 ? tables[k].A : tables[k].B;
                serves += seat.Serves;
                good += seat.GoodServes;
                faults += seat.Faults;
            }
            Check($"tennis robot: every serve of {level} is legal by the strictest rules, and nearly all go in", serves >= 50 && faults == 0 && good >= 0.93 * serves,
                $"{good} of {serves} in, {faults} against the rules");
        }
    }

    private static void Eyes()
    {
        // Two balls that begin at the same place. Until it can have seen the difference, it must not move differently.
        var left = new OneBall(RobotLevel.Strong, 3, From(-1.5, 0, 0.25, 7, 1.0, 1.4, 15));
        var right = new OneBall(RobotLevel.Strong, 3, From(-1.5, 0, 0.25, 7, -1.0, 1.4, 15));
        double differs = double.NaN;
        while (left.Now < 0.45)
        {
            left.Step();
            right.Step();
            if (double.IsNaN(differs) && !Same(left.Bat.Place, right.Bat.Place))
            {
                differs = left.Now;
            }
        }
        Check("tennis robot: sees a ball a fifth of a second after it was struck, and then moves", differs >= 0.2 && differs < 0.23, $"{differs:F3} s");
    }

    private static void Manners()
    {
        int struck = 0, balls = 0;
        foreach (Launch ball in new[]
        {
            From(-1.5, 0, 0.25, 12, 0, 2, 0), From(-1.5, 0.3, 0.3, 9, 0.5, 2.5, 0), From(-1.5, 0, 0.25, 7, 5, 1.4, 15), From(-1.5, 0, 0.2, 7, 0, 0.7, 0),
        })
        {
            for (int seed = 0; seed < 8; seed++)
            {
                var one = new OneBall(Levels[seed % 4], seed, ball);
                balls += one.Ball.Card > 1 ? 1 : 0;
                struck += one.PlayAll() ? 1 : 0;
            }
        }
        Check("tennis robot: lets a ball go that isn't good", balls == 32 && struck == 0, $"{struck} of {balls} struck");
    }

    private static void Smashes()
    {
        // A lob that comes down in the middle of its half and rises to the shoulder.
        Launch lob = From(-1.5, 0, 0.3, 2.9, 0, 4.6, 0);
        int smashes = 0, good = 0;
        double fastest = 0.0, slowest = 99.0;
        for (int seed = 0; seed < 20; seed++)
        {
            var one = new OneBall(RobotLevel.Strong, seed, lob);
            if (one.PlayAll())
            {
                double speed = -one.Answer.V.x;
                fastest = Math.Max(fastest, speed);
                slowest = Math.Min(slowest, speed);
                smashes += speed > 9.0 && one.Answer.V.z < 0.8 ? 1 : 0;
                good += one.Card == 0 ? 1 : 0;
            }
        }
        Check("tennis robot: the strong one smashes a lob", smashes >= 18 && good >= 19, $"{smashes} smashes and {good} good ones of 20, {slowest:F1} to {fastest:F1} m/s");

        int loops = 0, strokes = 0;
        for (int seed = 0; seed < 20; seed++)
        {
            var one = new OneBall(RobotLevel.Strong, seed, From(-1.5, 0.2, 0.25, 7, -0.3, 1.6, 10));
            if (one.PlayAll())
            {
                strokes++;
                loops += -one.Answer.W.y > 18 * 2.0 * Math.PI && one.Card == 0 ? 1 : 0;
            }
        }
        Check("tennis robot: the strong one loops a long ball", strokes == 20 && loops >= 18, $"{loops} of {strokes} with more than 18 turns a second");
    }

    // ---------- Its arm ----------

    private static void Moves()
    {
        // Every movement in a long game, looked at very often: no jump, and no speed that no arm has.
        const int Rate = 500;
        double fastest = 0.0, quickest = 0.0, jump = 0.0;
        int breaks = 0, inTable = 0, frames = 0;
        foreach (RobotLevel level in Levels)
        {
            var table = new RobotTable(new Robot(level, 5), new Robot(level, 6), 1, Rate);
            V3 last = default, lastSpeed = default;
            Rot lastWay = Rot.None;
            for (int i = 0; i < (IsLong ? 600 : 80) * Rate; i++)
            {
                table.Step();
                FrameInput input = table.B.Input;
                breaks += input.IsNewPath && i > 0 ? 1 : 0;
                V3 speed = (input.Bat.Place - last) * Rate;
                if (i > 1)
                {
                    fastest = Math.Max(fastest, speed.Len);
                    jump = Math.Max(jump, (speed - lastSpeed).Len);
                    quickest = Math.Max(quickest, input.Bat.Way.After(lastWay.Back()).ToVector().Len * Rate);
                }
                last = input.Bat.Place;
                frames++;
                inTable += Math.Abs(last.x) < Ball.HalfLength && Math.Abs(last.y) < Ball.HalfWidth && last.z > -0.10 && last.z < 0.0 ? 1 : 0;
                lastSpeed = speed;
                lastWay = input.Bat.Way;
            }
        }
        Check("tennis robot: its bat moves like an arm, without a jump", breaks == 0 && fastest < 16.0 && jump < 1.5 && quickest < 60.0,
            $"up to {fastest:F1} m/s, {quickest:F0} rad/s, {jump:F2} m/s more from one picture to the next, {breaks} breaks");
        Check("tennis robot: its bat goes round the table, not through it", inTable <= 0.0005 * frames, $"{inTable} of {frames} pictures");
    }

    // ---------- What goes wrong with people ----------

    private static void LikePeople()
    {
        var early = new RobotTable(new Robot(RobotLevel.Club, 1), new Robot(RobotLevel.Club, 2) { Volleys = 1 }, 1);
        early.PlayRallies(30);
        Check("tennis robot: strikes before the bounce when a test wants it", early.Reasons[7] >= 12, $"{early.Reasons[7]} of {early.Rallies} rallies end that way");

        var table = new RobotTable(new Robot(RobotLevel.Club, 1), new Robot(RobotLevel.Club, 2) { NotReady = 1 }, 1);
        int away = 0, tosses = 0;
        bool wasTossed = false, wasAway = false;
        while (table.Rallies < 12)
        {
            table.Step();
            bool isTossed = table.A.Serve.State == BallHand.Tossed;
            tosses += !isTossed && wasTossed ? 1 : 0;
            away += !isTossed && wasTossed && wasAway ? 1 : 0;
            wasAway = isTossed && (wasAway || !table.B.Input.IsReady);
            wasTossed = isTossed;
        }
        Check("tennis robot: takes its ready sign away during the friend's toss when a test wants it", tosses > 3 && away == tosses, $"{away} of {tosses}");

        var lost = new RobotTable(new Robot(RobotLevel.Club, 1) { LosesTracking = 0.5 }, new Robot(RobotLevel.Club, 2), 1);
        int losses = 0, frames = 0, longest = 0, now = 0;
        while (lost.Time < (IsLong ? 1200 : 200))
        {
            lost.Step();
            bool isLost = !lost.A.Input.Bat.IsValid;
            losses += isLost && now == 0 ? 1 : 0;
            now = isLost ? now + 1 : 0;
            frames += isLost ? 1 : 0;
            longest = Math.Max(longest, now);
        }
        double average = 1000.0 * frames * lost.Frame / losses, perSecond = losses / lost.Time;
        Check("tennis robot: its controller is lost as often as a test wants, for 20 to 300 ms", perSecond is > 0.3 and < 0.7 && average is > 100 and < 220 && longest * lost.Frame < 0.32,
            $"{perSecond:F2} a second, {average:F0} ms on average, {1000 * longest * lost.Frame:F0} ms at most");

        bool isSame = true;
        var one = new RobotTable(new Robot(RobotLevel.Strong, 1), new Robot(RobotLevel.Club, 2), 1);
        var two = new RobotTable(new Robot(RobotLevel.Strong, 1), new Robot(RobotLevel.Club, 2), 1);
        for (int i = 0; i < 3000; i++)
        {
            one.Step();
            two.Step();
            isSame &= Same(one.A.Input.Bat.Place, two.A.Input.Bat.Place) && Same(one.B.Input.Hand.Palm, two.B.Input.Hand.Palm);
        }
        Check("tennis robot: the same seed plays the same", isSame && one.Rallies > 2);
    }

    private static void Garbage()
    {
        // A stroke, and then its own serve, again and again.
        var one = new OneBall(RobotLevel.Strong, 3, From(-1.5, 0.2, 0.25, 7, -0.3, 1.6, 10));
        var view = new RobotView { Me = Side.B, Word = Side.B, Phase = Phase.In, Incoming = one.Ball };
        double shown = 200.0;
        double bytes = FlightTests.Allocates(() =>
        {
            shown += 0.011;
            int part = (int)(shown / 0.011) % 200;
            view.Incoming = part < 100 ? one.Ball : null;
            view.IncomingZero = shown - part * 0.011;
            view.Phase = part < 100 ? Phase.In : Phase.Hold;
            view.HasBall = view.IsBallHeld = part > 100;
            one.Robot.Play(view, shown, shown, 90, out _);
        });
        Check("tennis robot: leaves no garbage", bytes == 0, $"{bytes:F0} bytes a frame");
    }
}
