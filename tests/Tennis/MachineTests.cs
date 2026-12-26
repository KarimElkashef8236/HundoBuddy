using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have one, too.

/// <summary>The ball machine: what it throws, what it counts, and what it tells.</summary>
internal static class MachineTests
{
    private const double Frame = 1.0 / 90.0;

    /// <summary>Somebody at the machine: the computer player's arm, or a bat that stays where it is.</summary>
    private sealed class Practice
    {
        public readonly Machine Machine;
        public readonly List<News> News = new();
        public readonly Robot Robot;
        public double Shown = 10.0;
        public bool IsReady = true;
        /// <summary>The bat is suddenly somewhere else.</summary>
        public bool IsGone;
        public RawBat Bat = new RawBat { Place = new V3(0, 0, -5), Way = Rot.None, IsValid = true };
        /// <summary>From when to when the controller can't be seen.</summary>
        public double LostFrom = double.NaN, LostUntil = double.NaN;
        /// <summary>For a hand that isn't quite still.</summary>
        public Random Trembling;
        private RawBat _seen;
        private readonly Side _me;
        private Flight _ball;
        private double _zero;

        public Practice(MachineProgram program, Side me, Robot robot = null, int seed = 1)
        {
            Machine = new Machine(program, me, HelpLevel.Off, BatKind.AllRound, seed);
            Robot = robot;
            _me = me;
        }

        public void Step(double frame = Frame)
        {
            Shown += frame;
            var input = new FrameInput { Now = Shown, Shown = Shown, Rate = 90, Bat = Bat, IsReady = IsReady };
            if (Robot != null)
            {
                var view = new RobotView { Me = _me, Word = _me, Phase = Phase.In, Incoming = _ball, IncomingZero = _zero };
                Robot.Play(view, Shown, Shown, 90, out input);
                input.IsReady = IsReady;
            }
            if (Trembling != null)
            {
                input.Bat.Place += new V3(Arm.Normal(Trembling), Arm.Normal(Trembling), Arm.Normal(Trembling)) * 0.001;
            }
            if (IsGone)
            {
                input.Bat.Place = new V3(0, 0, -5);
                input.IsNewPath = true;
            }
            if (Shown >= LostFrom && Shown < LostUntil)
            {
                input.Bat = _seen;
                input.Bat.IsValid = false;
            }
            _seen = input.Bat;
            Machine.Frame(input);
            while (Machine.TryNews(out News news))
            {
                News.Add(news);
                if (news.Kind == NewsKind.FriendStroke)
                {
                    // What anybody can see: the ball that has just come out.
                    Picture seen = Machine.Picture;
                    _ball = new Flight();
                    _ball.Compute(new Launch { P = seen.Ball, V = seen.BallSpeed, W = seen.BallSpin, By = Sides.Other(_me), Kind = HitKind.Return });
                    _zero = Shown;
                }
                else if (news.Kind == NewsKind.MyStroke)
                {
                    _ball = null;
                }
            }
        }

        public int Count(NewsKind kind) => News.FindAll(n => n.Kind == kind).Count;
    }

    public static void Run()
    {
        Balls();
        ASeries();
        Counting();
        Pauses();
        SomethingElse();
        LastBalls();
        BlindStrokes();
        Garbage();
    }

    private static void Balls()
    {
        foreach (MachineProgram program in new[] { MachineProgram.Easy, MachineProgram.Topspin, MachineProgram.Backspin, MachineProgram.Mixed })
        {
            foreach (Side me in new[] { Side.A, Side.B })
            {
                var practice = new Practice(program, me) { Machine = { IsEndless = true } };
                double end = Sides.Sign(me), least = 99.0, most = 0.0, sum = 0.0, leastTop = 99.0, mostTop = -99.0;
                double near = 9.0, far = 0.0, wide = 0.0, lastFeed = 0.0, worstWait = 0.0;
                int fed = 0, landed = 0, late = 0, wrong = 0, wanted = TableTennisTests.IsLong ? 400 : 25;
                while (practice.Machine.Fed < wanted || practice.Shown < lastFeed + 1.5)
                {
                    practice.News.Clear();
                    practice.Step();
                    foreach (News news in practice.News)
                    {
                        if (news.Kind == NewsKind.FriendStroke)
                        {
                            Picture seen = practice.Machine.Picture;
                            double speed = Math.Abs(seen.BallSpeed.x), top = end * seen.BallSpin.y / (2.0 * Math.PI);
                            sum += speed;
                            least = Math.Min(least, speed);
                            most = Math.Max(most, speed);
                            leastTop = Math.Min(leastTop, top);
                            mostTop = Math.Max(mostTop, top);
                            wrong += seen.Ball.x * end < 0.0 && seen.BallSpeed.x * end > 0.0 ? 0 : 1;
                            worstWait = Math.Max(worstWait, fed > 0 ? Math.Abs(news.At - lastFeed - 2.5) : 0.0);
                            lastFeed = news.At;
                            fed++;
                        }
                        else if (news.Kind == NewsKind.TableBounce && landed < fed)
                        {
                            landed++;
                            wrong += news.Place.x * end > 0.0 ? 0 : 1;
                            near = Math.Min(near, news.Place.x * end);
                            far = Math.Max(far, news.Place.x * end);
                            wide = Math.Max(wide, Math.Abs(news.Place.y));
                            late += news.At - practice.Shown > 0.105 ? 0 : 1;
                        }
                        wrong += news.Kind is NewsKind.NetTouch or NewsKind.EdgeBounce ? 1 : 0;
                    }
                }
                double[] speeds = { 6, 8, 5 }, tops = { 5, 30, -30 };
                bool isMixed = program == MachineProgram.Mixed;
                bool isRight = isMixed || Math.Abs(sum / fed / speeds[(int)program] - 1) < 0.05;
                double slow = isMixed ? 5 : speeds[(int)program], fast = isMixed ? 8 : slow, low = isMixed ? -30 : tops[(int)program], high = isMixed ? 30 : low;
                Check($"tennis machine: {program} for {me}: every ball lands where it should, every 2.5 s", landed == fed && wrong == 0 && late == 0 && worstWait < 1e-6 && isRight
                    && Math.Abs(least / slow - 1) < 0.2 && Math.Abs(most / fast - 1) < 0.2 && Math.Abs(leastTop - low) < 0.5 && Math.Abs(mostTop - high) < 0.5
                    && near > 0.55 && far < 1.15 && far - near > 0.25 && wide < (isMixed ? 0.52 : 0.27) && wide > (isMixed ? 0.27 : 0.15),
                    $"{landed} of {fed}, {least:F1} to {most:F1} m/s, {leastTop:F0} to {mostTop:F0} turns, x {near:F2} to {far:F2}, y up to {wide:F2}, "
                    + $"{late} bounces told late, wait off by {worstWait:F6}");
            }
        }
    }

    private static void ASeries()
    {
        foreach (MachineProgram program in new[] { MachineProgram.Easy, MachineProgram.Topspin, MachineProgram.Backspin, MachineProgram.Mixed })
        {
            Side me = program == MachineProgram.Mixed ? Side.B : Side.A;
            var practice = new Practice(program, me, new Robot(RobotLevel.Club, 4) { Errors = 0.5 });
            while (!practice.Machine.IsOver && practice.Shown < 100.0)
            {
                practice.Step();
            }
            double length = practice.Shown;
            for (int i = 0; i < 400; i++)
            {
                practice.Step();
            }
            // Every early sound of a stroke has either the stroke itself or its silence.
            int soon = practice.Count(NewsKind.MyStrokeSoon), kept = 0, taken = 0, strokes = practice.Count(NewsKind.MyStroke);
            double worst = 0.0;
            for (int i = 0; i < practice.News.Count; i++)
            {
                if (practice.News[i].Kind != NewsKind.MyStrokeSoon)
                {
                    continue;
                }
                double at = practice.News[i].At;
                News end = practice.News.Find(n => (n.Kind == NewsKind.MyStroke && Math.Abs(n.At - at) < 0.03) || (n.Kind == NewsKind.Silence && n.At == at));
                kept += end.Kind == NewsKind.MyStroke ? 1 : 0;
                taken += end.Kind == NewsKind.Silence ? 1 : 0;
                worst = end.Kind == NewsKind.MyStroke ? Math.Max(worst, Math.Abs(end.At - at)) : worst;
            }
            Machine machine = practice.Machine;
            Check($"tennis machine: a series of {program} has 20 balls, and counts the ones that come back", machine.IsOver && machine.Fed == 20 && length < 65.0
                && practice.Count(NewsKind.FriendStroke) == 20 && machine.Landed is >= 15 and <= 20 && machine.Landed <= strokes,
                $"{machine.Landed} of {machine.Fed}, {strokes} strokes, {length - 10:F0} s");
            Check($"tennis machine: tells strokes of {program} ahead, and is right", soon >= 0.6 * strokes && kept + taken == soon && kept >= 0.9 * soon && worst < 0.010,
                $"{soon} of {strokes}, {taken} taken back, off by {1000 * worst:F1} ms at most");
        }
    }

    private static void Counting()
    {
        var early = new Practice(MachineProgram.Easy, Side.A, new Robot(RobotLevel.Club, 4) { Errors = 0, Volleys = 1 });
        var good = new Practice(MachineProgram.Easy, Side.A, new Robot(RobotLevel.Club, 4) { Errors = 0 });
        while (!early.Machine.IsOver)
        {
            early.Step();
            good.Step();
        }
        Check("tennis machine: a ball that was struck before its bounce doesn't count", early.Count(NewsKind.MyStroke) >= 10 && early.Machine.Landed == 0 && good.Machine.Landed >= 19,
            $"{early.Machine.Landed} of {early.Count(NewsKind.MyStroke)} early strokes, {good.Machine.Landed} in time");

        // A stroke that was told and then doesn't come.
        var away = new Practice(MachineProgram.Easy, Side.A, new Robot(RobotLevel.Club, 4) { Errors = 0 });
        while (away.Count(NewsKind.MyStrokeSoon) == 0 && away.Shown < 20.0)
        {
            away.Step();
        }
        away.IsGone = true;
        for (int i = 0; i < 4; i++)
        {
            away.Step();
        }
        News soon = away.News.Find(n => n.Kind == NewsKind.MyStrokeSoon), silence = away.News.Find(n => n.Kind == NewsKind.Silence);
        Check("tennis machine: a stroke that was told ahead and doesn't come is taken back", soon.At > 0.0 && silence.At == soon.At && away.Count(NewsKind.MyStroke) == 0,
            $"told for {soon.At:F3}, taken back for {silence.At:F3}, {away.Count(NewsKind.MyStroke)} strokes");

        // It isn't taken back a moment too soon, or one hears the bat twice: the picture is at that time, but the ball only nearly.
        int twice = 0, told = 0;
        for (int seed = 0; seed < 6; seed++)
        {
            var hand = new Practice((MachineProgram)(seed % 3), Side.A, new Robot(RobotLevel.Club, seed) { Errors = 0 }, seed) { Trembling = new Random(seed) };
            while (!hand.Machine.IsOver)
            {
                hand.Step(1.0 / (seed < 3 ? 72 : 120));
            }
            told += hand.Count(NewsKind.MyStrokeSoon);
            twice += hand.News.FindAll(n => n.Kind == NewsKind.Silence && hand.News.Exists(s => s.Kind == NewsKind.MyStrokeSoon && s.At == n.At)
                && hand.News.Exists(s => s.Kind == NewsKind.MyStroke && Math.Abs(s.At - n.At) < 0.03)).Count;
        }
        Check("tennis machine: no stroke is heard twice, however the hand trembles", told > 60 && twice == 0, $"{twice} of {told}");

        // A bounce that was told and then doesn't come is taken back.
        int bounces = 0, silent = 0;
        foreach (News news in early.News)
        {
            bounces += news.Kind == NewsKind.TableBounce ? 1 : 0;
            silent += news.Kind == NewsKind.Silence && early.News.Exists(n => n.Kind == NewsKind.TableBounce && n.At == news.At) ? 1 : 0;
        }
        Check("tennis machine: a bounce that the bat prevents is silent", silent >= 10 && bounces > silent, $"{silent} of {bounces}");
    }

    private static void Pauses()
    {
        var practice = new Practice(MachineProgram.Easy, Side.A) { IsReady = false };
        for (int i = 0; i < 900; i++)
        {
            practice.Step();
        }
        bool isWaiting = practice.Machine.Fed == 0 && !practice.Machine.Picture.HasBall;
        practice.IsReady = true;
        double from = practice.Shown;
        while (practice.Machine.Fed == 0 && practice.Shown < from + 5.0)
        {
            practice.Step();
        }
        double wait = practice.Shown - from;
        practice.Step(60.0); // The game stood still. It doesn't throw everything that it has missed.
        bool isCalm = practice.Machine.Fed == 1;
        for (int i = 0; i < 80; i++)
        {
            practice.Step();
        }
        Check("tennis machine: throws nothing while somebody isn't ready, and nothing in a hurry after a pause", isWaiting && wait is > 0.9 and < 1.2 && isCalm && practice.Machine.Fed == 1,
            $"first ball {wait:F2} s after the sign, {practice.Machine.Fed} thrown");

        var one = new Practice(MachineProgram.Mixed, Side.A, seed: 7);
        var two = new Practice(MachineProgram.Mixed, Side.A, seed: 7);
        bool isSame = true, isHeld = false;
        for (int i = 0; i < 1500; i++)
        {
            one.Step();
            two.Step();
            isSame &= Same(one.Machine.Picture.Ball, two.Machine.Picture.Ball);
            isHeld |= one.Machine.Picture.IsBallHeld;
        }
        Check("tennis machine: the same seed throws the same balls, and one sees them before they come", isSame && isHeld && one.Machine.Fed > 4);
    }

    /// <summary>The whole game with the machine in it. A match pauses for all of these, and so has the machine to wait.</summary>
    private static void SomethingElse()
    {
        string wrong = "";
        foreach (bool isTuning in new[] { false, true })
        {
            var game = new TennisGame(() => 5);
            game.PlayMachine(MachineProgram.Easy, Side.A, HelpLevel.Off, BatKind.AllRound, 3);
            game.TryOut(isTuning, 3);
            game.IsReady = true;
            double shown = 10;
            int Fed(double seconds, bool isShip, bool isHeadsetOff, bool isAway)
            {
                int fed = 0;
                for (double until = shown + seconds; shown < until;)
                {
                    shown += Frame;
                    game.StopFor(isShip, isHeadsetOff, isAway);
                    var input = new FrameInput { Now = shown, Shown = shown, Rate = 90, IsReady = true, Bat = { Place = new V3(0, 0, -5), Way = Rot.None, IsValid = true } };
                    game.Play(ref input, out _);
                    while (game.TryNews(out News news))
                    {
                        fed += news.Kind == NewsKind.FriendStroke ? 1 : 0;
                    }
                }
                return fed;
            }
            string fed = $"{Fed(5.5, false, false, false)}{Fed(8, true, false, false)}{Fed(2, false, false, false)}{Fed(8, false, true, false)}"
                + $"{Fed(2, false, false, false)}{Fed(8, false, false, true)}{Fed(2, false, false, false)}";
            wrong += fed == "2010101" ? "" : $" {(isTuning ? "tuning" : "a series")}: {fed}";
        }
        Check("tennis machine: throws nothing in an alarm, without the headset or while the menu is open, and goes on after it", wrong == "", wrong);
    }

    // As in a match: the controller is lost in the middle of each stroke and seen again shortly before the ball.
    private static void BlindStrokes()
    {
        var random = new Random(4);
        int strokes = 0, landed = 0, tooSoon = 0, fed = 0;
        foreach (RobotLevel level in new[] { RobotLevel.Friendly, RobotLevel.Club })
        {
            var practice = new Practice(MachineProgram.Easy, Side.A, new Robot(level, 4) { Errors = 0 });
            double meets = double.NaN;
            for (double over = 0.0; over < 2.0; over += practice.Machine.IsOver ? Frame : 0.0)
            {
                if (practice.Robot.StrikeAt > practice.Shown && practice.Robot.StrikeAt < practice.Shown + 0.3 && practice.Robot.StrikeAt != meets)
                {
                    meets = practice.Robot.StrikeAt;
                    practice.LostUntil = meets - Between(random, 0.005, 0.05);
                    practice.LostFrom = practice.LostUntil - Between(random, 0.05, 0.11);
                }
                int before = practice.Count(NewsKind.MyStrokeSoon);
                practice.Step();
                tooSoon += practice.Shown >= practice.LostFrom && practice.Shown < practice.LostUntil + 0.02 ? practice.Count(NewsKind.MyStrokeSoon) - before : 0;
            }
            strokes += practice.Count(NewsKind.MyStroke);
            landed += practice.Machine.Landed;
            fed += practice.Machine.Fed;
        }
        Check("tennis machine: a bat that slides back to its controller strikes no ball away", landed == strokes && landed > 0.7 * fed, $"{landed} of {strokes} strokes land, {fed} balls");
        Check("tennis machine: and its sound isn't told ahead", tooSoon == 0, $"{tooSoon}");
    }

    // Nothing replaces the last ball of a series. It once vanished 4 s after the stroke, wherever it was.
    private static void LastBalls()
    {
        int gone = 0, hangs = 0, count = 0;
        foreach (int seed in new[] { 1, 2, 3, 4, 5, 6 })
        {
            var practice = new Practice(MachineProgram.Easy, Side.A, new Robot(RobotLevel.Friendly, seed) { Errors = 3 }, seed);
            double still = 0.0;
            for (double over = 0.0; over < 8.0; over += practice.Machine.IsOver ? Frame : 0.0)
            {
                Picture before = practice.Machine.Picture;
                practice.Step();
                Picture now = practice.Machine.Picture;
                gone += before.HasBall && !now.HasBall && !Watcher.IsLying(before.Ball) ? 1 : 0;
                still = now.HasBall && !now.IsBallHeld && (now.Ball - before.Ball).Len < 1e-5 && !Watcher.IsLying(now.Ball) ? still + Frame : 0.0;
                hangs += still > 0.03 ? 1 : 0;
            }
            count += practice.Machine.Picture.HasBall ? 1 : 0;
        }
        Check("tennis machine: no ball vanishes in the air or hangs there, not even the last one", gone == 0 && hangs == 0 && count == 6, $"{gone} vanished, {hangs} pictures with one that hangs, {count} lie there");
    }

    private static void Garbage()
    {
        var machine = new Machine(MachineProgram.Mixed, Side.A, HelpLevel.ALittle, BatKind.AllRound, 3) { IsEndless = true };
        double shown = 5.0;
        double bytes = FlightTests.Allocates(() =>
        {
            shown += 0.02;
            // Up and down through the balls' way.
            var bat = new RawBat { Place = new V3(-1.6 + 0.3 * Math.Sin(9.0 * shown), 0, 0.25), Way = Rot.None, IsValid = true };
            machine.Frame(new FrameInput { Now = shown, Shown = shown, Rate = 50, Bat = bat, IsReady = true });
            while (machine.TryNews(out _))
            {
            }
        });
        Check("tennis machine: leaves no garbage", bytes == 0 && machine.Fed > 2, $"{bytes:F0} bytes a frame");
    }
}
