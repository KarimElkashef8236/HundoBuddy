using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>From the contacts of a shot to what the referee has to know, with the real physics.</summary>
internal static class ShotLogTests
{
    private static readonly PoolRun Shot = new();
    private static readonly ShotLog Log = new();

    public static void Run()
    {
        SingleShots();
        Notes();
        BesideAPocket();
        Watched();
        Aimed();
        Costs();
        RealMatches.Run();
    }

    internal static PoolLayout Lay(params (int Ball, double X, double Y)[] balls)
    {
        var layout = new PoolLayout();
        foreach ((int ball, double x, double y) in balls)
        {
            layout.Put(ball, x, y);
        }
        return layout;
    }

    /// <param name="down">How steep the cue is: down against along.</param>
    private static PoolStrike Strike(double x, double y, double speed, double down = 0.03, CueKind cue = CueKind.Usual) =>
        PoolStrike.Round(new V3(x, y, -down * Math.Sqrt(x * x + y * y)), speed, 0, 0, cue, false);

    private static PoolFacts Play(TableSize table, PoolLayout layout, in PoolStrike strike)
    {
        Shot.Start(table, ClothSpeed.Normal, layout, in strike, Log);
        while (!Shot.Work(1000))
        {
        }
        return Log.Facts;
    }

    internal static string Show(uint balls) => balls == 0 ? "-" : string.Join("+", Enumerable.Range(0, 22).Where(ball => PoolBalls.Has(balls, ball)));

    internal static string Show(in PoolFacts f)
    {
        string text = "first " + Show(f.First);
        void Add(string name, uint balls) => text += balls == 0 ? "" : ", " + name + " " + Show(balls);
        Add("driven", f.Driven);
        Add("potted", f.Potted);
        Add("plain", f.Plain);
        Add("off", f.Off);
        Add("over", f.Over);
        Add("moved", f.Moved);
        Add("jumped", f.Jumped);
        Add("early", f.JumpedEarly);
        return text + (f.CueRailsAfter > 0 ? ", cue rails " + f.CueRailsAfter : "") + (f.HasRailAfter ? ", rail after" : f.HasAnyRail ? ", rail before" : "")
            + (f.IsCueBallPotted ? ", scratch" : "") + (f.IsCueBallOff ? ", cue ball off" : "") + (f.IsBehindLine ? ", behind the line" : "") + (f.IsDouble ? ", double" : "") + (f.IsPush ? ", push" : "");
    }

    /// <summary>At snooker a foul costs what the ball was worth that the cue pointed at.</summary>
    private static void Aimed()
    {
        const double R = 0.02625;
        PoolLayout both = Lay((0, 0, 0), (3, 0.5, 0.03), (PoolBalls.Blue, 1, 0)), only = Lay((0, 0, 0), (3, 0.5, 0.03), (PoolBalls.Blue, 1, 0.2)),
            two = Lay((0, 0, 0), (PoolBalls.Pink, 1, 0), (PoolBalls.Blue, 0.6, 0.01));
        int At(PoolLayout lies, uint on, double x = 1) => RefereeWatch.Aimed(lies, on, x, 0, R);
        Program.Check("shot log: a red at the edge of the way to the blue: he aimed at the blue", At(both, PoolBalls.Colours) == PoolBalls.Blue);
        Program.Check("shot log: only a red is on the line: he aimed at the red", At(only, PoolBalls.Colours) == 3);
        Program.Check("shot log: with reds on, the red counts", At(both, PoolBalls.Reds) == 3);
        Program.Check("shot log: of two that are on, the nearer one", At(two, PoolBalls.Colours) == PoolBalls.Blue);
        Program.Check("shot log: nothing is behind the cue ball", At(both, PoolBalls.Colours, -1) == 0);
    }

    // ---------- Shots that everybody can see through ----------

    private static void SingleShots()
    {
        var wrong = new List<string>();
        int count = 0;
        void Is(string name, PoolFacts f, string want)
        {
            count++;
            string got = Show(in f);
            if (got != want)
            {
                wrong.Add($"{name}: {got}. Expected {want}");
            }
        }
        const TableSize T = TableSize.Pool8;
        TablePlan plan = TablePlan.Of(T);
        PocketPlan pocket = plan.Pockets[0];
        double s = Math.Sqrt(0.5), r = plan.Radius, rail = plan.Width / 2 - TableBodies.Of(T, ClothSpeed.Normal).cR;
        Is("straight pot", Play(T, Lay((0, pocket.MouthX - 0.8 * s, pocket.MouthY - 0.8 * s), (3, pocket.MouthX - 0.4 * s, pocket.MouthY - 0.4 * s)), Strike(1, 1, 2)),
            "first 3, driven 3, potted 3, plain 3, rail after");
        Program.Check("shot log: the pocket it fell into", Log.Facts.PocketOf(3) == 0 && Log.Facts.CalledPocket == 7);
        Is("a ball that lies at the cushion, played into it", Play(T, Lay((0, 0.5, 0.3), (3, 0.5, rail)), Strike(0, 1, 0.8)), "first 3");
        Is("the same 5 mm away from it", Play(T, Lay((0, 0.5, 0.3), (3, 0.5, rail - 0.005)), Strike(0, 1, 0.8)), "first 3, driven 3, rail after");
        Is("a ball that lies at the cushion, along it into the corner", Play(T, Lay((0, 0.3, rail - 0.002), (3, 0.7, rail)), Strike(1, 0, 1.5)),
            "first 3, driven 3, potted 3, plain 3, rail after");
        PoolFacts two = Play(T, Lay((0, 0, 0), (3, 0.5, 0.03125), (4, 0.5, -0.03125)), Strike(1, 0, 1.5));
        Is("two balls in the same moment", two, "first 3+4, driven 3+4, rail after");
        two = Play(T, Lay((0, 0, 0), (3, 0.5, 0.03125), (4, 0.501, -0.03125)), Strike(1, 0, 1.5));
        Is("one of them a millimetre further away", two, "first 3, driven 3+4, rail after");
        Is("scratch without a ball", Play(T, Lay((0, 0.5, pocket.MouthY - (pocket.MouthX - 0.5))), Strike(1, 1, 1.5)), "first -, rail before, scratch");
        Is("the first ball is behind the line", Play(T, Lay((0, -0.9, 0), (3, -0.7, 0)), Strike(1, 0, 0.8)), "first 3, behind the line");
        Is("a ball behind the line, by way of the foot cushion", Play(T, Lay((0, -0.75, 0.1), (3, -0.75, 0)), Strike(1.918, -0.05, 2.6)),
            "first 3, driven 3, cue rails 1, rail after");

        // Touching balls.
        Is("into the touching ball", Play(T, Lay((0, 0, 0), (3, 2 * r, 0)), Strike(1, 0, 0.5)), "first 3, moved 3");
        Is("away from it", Play(T, Lay((0, 0, 0), (3, 2 * r, 0)), Strike(-1, 0.2, 0.3)), "first -");
        Is("just beside it", Play(T, Lay((0, 0, 0), (3, 2 * r, 0)), Strike(-0.05, 1, 0.3)), "first -");
        bool isKnown = Log.Facts.TouchingBefore == 8;
        Program.Check("shot log: a touching ball is found by itself", isKnown);

        // The cue ball by way of a cushion onto a ball in front of a pocket: it falls easily, but nobody could know that he meant it.
        int kicks = 0, plainKicks = 0;
        for (double aim = -1.2; aim < -0.4; aim += 0.01)
        {
            PoolFacts f = Play(T, Lay((0, 0.2, 0), (3, pocket.MouthX - 0.05, pocket.MouthY - 0.05)), Strike(0.6, aim, 2.2));
            bool isKick = f.First == 8 && f.HasAnyRail && f.Potted == 8;
            kicks += isKick ? 1 : 0;
            plainKicks += isKick && f.Plain != 0 ? 1 : 0;
        }
        Program.Check("shot log: a pot by way of a cushion isn't plain", kicks > 2 && plainKicks == 0, $"{kicks} pots, {plainKicks} plain");

        // Over a ball without touching it, and onto the next one.
        PoolFacts jump = default;
        int jumps = 0, late = 0, back = 0;
        for (double speed = 3; speed < 7; speed += 0.25)
        {
            for (double down = 0.5; down < 1.5; down += 0.1)
            {
                PoolFacts f = Play(T, Lay((0, -0.3, 0), (3, 0.1, 0), (5, 0.75, 0)), Strike(1, 0, speed, down, CueKind.Jump));
                if (f.Jumped == 8 && f.First == 32)
                {
                    jump = f;
                    jumps++;
                }
                late += (f.Jumped & 32) != 0 && f.First == 8 && (f.JumpedEarly & 32) == 0 ? 1 : 0;
                back += f.First == 8 && f.Jumped == 0 ? 1 : 0;
            }
        }
        Program.Check("shot log: jumps", jumps > 3 && jump.JumpedEarly == 8 && back > 10, $"{jumps} clean over the first ball, {late} over the second one after the first, " +
            $"{back} hit it and stay; {Show(in jump)}");
        PoolFacts off = Play(T, Lay((0, 0.6, 0), (3, 0.3, 0.3)), Strike(1, 0, 9, 0.5));
        Is("the cue ball leaves the table", off, "first -, rail before, cue ball off");
        PoolFacts asked = ShotLog.Nothing;
        asked.CalledPocket = 4;
        asked.SightBefore = 1;
        asked.Clock = 77;
        asked.IsLate = asked.IsSafety = true;
        Log.Before = asked;
        PoolFacts told = Play(T, Lay((0, 0, 0), (3, 0.3, 0)), Strike(1, 0, 1));
        Log.Before = ShotLog.Nothing;
        Program.Check("shot log: what was said before the shot comes with it", told.CalledPocket == 4 && told.SightBefore == 1 && told.Clock == 77
            && told.IsLate && told.IsSafety);
        Program.Check("shot log: single shots", wrong.Count == 0, wrong.Count == 0 ? count + " shots" : string.Join(" | ", wrong));
    }

    // ---------- Notes that are made up ----------

    /// <summary>In whatever order the notes of one moment come, and however late, they mean the same.</summary>
    private static void Notes()
    {
        const TableSize T = TableSize.Pool8;
        TableBody body = TableBodies.Of(T, ClothSpeed.Normal);
        int foot = Array.FindIndex(body.Segs, seg => Math.Abs(seg[0] - body.L / 2) < 1e-6 && Math.Abs(seg[2] - body.L / 2) < 1e-6);
        PoolLayout layout = Lay((0, 0, 0), (3, 0.6, 0), (4, 0.6, 0.3));
        // Nothing moves, so all that is known comes from the notes.
        Shot.Start(T, ClothSpeed.Normal, layout, Strike(1, 0, 0.001), null);
        Shot.Work(100000);
        string Hear(params ShotNote[] notes)
        {
            Log.Start(T, layout, Shot);
            foreach (ShotNote note in notes)
            {
                Log.Hear(in note);
            }
            Log.Finish();
            return Show(Log.Facts);
        }
        static ShotNote Note(double time, NoteKind kind, int a, int b, double speed = 1) => new() { Time = time, Kind = kind, A = a, B = b, Speed = speed };
        ShotNote cue = Note(0.004, NoteKind.Cue, 0, 1), first = Note(0.4, NoteKind.Ball, 0, 3), second = Note(0.40005, NoteKind.Ball, 4, 0),
            later = Note(0.4002, NoteKind.Ball, 0, 4),
            rail = Note(0.39995, NoteKind.Cushion, 0, foot), early = Note(0.3, NoteKind.Cushion, 0, foot), again = Note(0.2, NoteKind.Cue, 0, 2),
                late = Note(0.6, NoteKind.Cue, 0, 2);
        var wrong = new List<string>();
        void Is(string got, string want)
        {
            if (got != want)
            {
                wrong.Add($"{got}, expected {want}");
            }
        }
        Is(Hear(cue, first, second), "first 3+4");
        Is(Hear(second, first, cue), "first 3+4");
        Is(Hear(cue, first, later), "first 3");
        Is(Hear(later, cue, first), "first 3");
        Is(Hear(cue, rail, first), "first 3, cue rails 1, rail after"); // Ball and rubber in the same moment: the ball was first.
        Is(Hear(cue, first, early), "first 3, rail before");
        Is(Hear(cue, again, first), "first 3, push");
        Is(Hear(cue, first, late), "first 3, double");
        Is(Hear(late, first, cue, first), "first 3, double");
        Is(Hear(cue, first, Note(0.7, NoteKind.Pocket, 3, 0), Note(0.8, NoteKind.Off, 4, -1)), "first 3"); // They lie on the table in the end.
        Program.Check("shot log: the order of the notes in one moment doesn't matter", wrong.Count == 0, string.Join(" | ", wrong));
        ShotNote[] many = Enumerable.Range(0, 20000).Select(i => Note(0.5 + 0.0001 * (i % 1000), NoteKind.Ball, 3, 4)).ToArray();
        Is(Hear(new[] { cue, first }.Concat(many).ToArray()), "first 3");
        Program.Check("shot log: more notes than it has room for do no harm", wrong.Count == 0, string.Join(" | ", wrong));
    }

    /// <summary>
    /// A ball on its way into a corner, and a contact with the cushion that is made up. Right beside the pocket it is only
    /// the jaw, and the pot is as plain as before. A tenth of a second earlier it was a bank, also when that is heard late.
    /// </summary>
    private static void BesideAPocket()
    {
        const TableSize T = TableSize.Pool8;
        TablePlan plan = TablePlan.Of(T);
        TableBody body = TableBodies.Of(T, ClothSpeed.Normal);
        PocketPlan pocket = plan.Pockets[0];
        int nose = Array.FindIndex(body.Segs, seg => Math.Abs(seg[1] - body.W / 2) < 1e-6 && Math.Abs(seg[3] - body.W / 2) < 1e-6 && seg[0] + seg[2] > 0);
        double end = Math.Max(body.Segs[nose][0], body.Segs[nose][2]);
        PoolLayout layout = Lay((0, pocket.MouthX - 0.6, pocket.MouthY - 0.6), (3, pocket.MouthX - 0.4, pocket.MouthY - 0.4));
        var got = new List<string>();
        foreach (double late in new[] { 0, 0.1 })
        {
            Shot.Start(T, ClothSpeed.Normal, layout, Strike(1, 1, 2.5), null);
            while (Shot.Ball(3).x < end - 0.04)
            {
                Shot.Work(1);
            }
            Log.Start(T, layout, Shot);
            Log.Look(Shot.Known);
            Log.Hear(new ShotNote { Time = 0.05, Kind = NoteKind.Ball, A = 0, B = 3, Speed = 1 });
            Log.Hear(new ShotNote { Time = Shot.Known - late, Kind = NoteKind.Cushion, A = 3, B = nose, Speed = 1 });
            while (!Shot.Work(1000))
            {
            }
            Log.Finish();
            got.Add(Show(Log.Facts));
        }
        Program.Check("shot log: a jaw doesn't spoil a plain pot, a bank does",
            got[0] == "first 3, driven 3, potted 3, plain 3, rail after" && got[1] == "first 3, driven 3, potted 3, rail after", string.Join(" | ", got));
    }

    // ---------- Against somebody who only watches the balls ----------

    /// <summary>
    /// 400 shots by chance. Here is another witness, who hears no contact but looks at places and speeds in every step: who
    /// begins to move first, who turns round in front of a cushion, who gets where. What the log says has to fit.
    /// </summary>
    private static void Watched()
    {
        var chance = new Random(21);
        var wrong = new List<string>();
        int plain = 0, potted = 0, rails = 0, over = 0, jumped = 0, off = 0, behind = 0, bothFirst = 0, unplain = 0;
        var x0 = new double[PoolBalls.Most];
        var speedX = new double[PoolBalls.Most];
        var speedY = new double[PoolBalls.Most];
        for (int i = 0; i < 400; i++)
        {
            TableSize size = (TableSize)(i % 5);
            TablePlan table = TablePlan.Of(size);
            TableBody body = TableBodies.Of(size, ClothSpeed.Normal);
            double width = 2 * table.Radius, x = table.Length / 2 - body.cR, y = table.Width / 2 - body.cR, line = table.Balls == BallSet.Blackball ? 0 : table.LineX;
            var layout = new PoolLayout();
            foreach (int ball in new[] { 0, 1, 2, 3, 4, 5 })
            {
                double bx, by;
                do
                {
                    bx = (chance.NextDouble() - 0.5) * 1.9 * (x - 0.02);
                    by = (chance.NextDouble() - 0.5) * 1.9 * (y - 0.02);
                }
                while (layout.Nearest(bx, by, 0, out _) < width + 0.01);
                layout.Put(ball, bx, by);
            }
            int aim = chance.Next(1, 6), target = chance.Next(6);
            double aimX = layout.XOf(aim), aimY = layout.YOf(aim);
            if (i % 2 == 0) // At the place where the ball has to be met to go into a pocket.
            {
                PocketPlan pocket = table.Pockets[target];
                double px = pocket.MouthX - aimX, py = pocket.MouthY - aimY, far = Math.Sqrt(px * px + py * py);
                aimX -= width * px / far;
                aimY -= width * py / far;
            }
            PoolStrike strike = Strike(aimX - layout.XOf(0), aimY - layout.YOf(0), 0.7 + 5 * chance.NextDouble() * chance.NextDouble(),
                i % 7 == 0 ? 0.8 * chance.NextDouble() : 0.03, i % 7 == 0 ? CueKind.Jump : CueKind.Usual);
            uint movedFirst = 0, turned = 0, maybe = 0, crossed = 0, above = 0, close = 0;
            int cueTurns = 0;
            Shot.Start(size, ClothSpeed.Normal, layout, in strike, Log);
            for (int ball = 0; ball < 6; ball++)
            {
                x0[ball] = layout.XOf(ball);
                speedX[ball] = speedY[ball] = 0;
            }
            bool hasCrossed = x0[0] >= table.LineX, hadCrossed = false;
            while (!Shot.IsDone)
            {
                Shot.Work(1);
                PoolBall cue = Shot.Ball(0);
                uint moving = 0;
                for (int ball = 0; ball < 6; ball++)
                {
                    PoolBall now = Shot.Ball(ball);
                    if (now.Mode >= BallMode.Down)
                    {
                        continue;
                    }
                    uint bit = 1u << ball;
                    moving |= ball > 0 && now.Speed > 0 ? bit : 0;
                    double px = Math.Abs(now.x), py = Math.Abs(now.y), reach = 0.001 + 0.0011 * now.Speed;
                    maybe |= px > x - reach || py > y - reach ? bit : 0;
                    bool isAtX = px > x - 0.02 && py < y - 3 * width, isAtY = py > y - 0.02 && px < x - 3 * width && px > 3 * width;
                    bool isTurned = (isAtX && speedX[ball] * now.x > 0.03 && now.vx * now.x < 0) || (isAtY && speedY[ball] * now.y > 0.03 && now.vy * now.y < 0);
                    bool isAlone = true;
                    for (int other = 0; other < 6; other++)
                    {
                        PoolBall there = Shot.Ball(other);
                        double dx = there.x - now.x, dy = there.y - now.y, distance = Math.Sqrt(dx * dx + dy * dy);
                        isAlone &= other == ball || there.Mode >= BallMode.Down || distance > width + 0.02;
                        close |= other != ball && other != 0 && ball != 0 && there.Mode < BallMode.Down && distance < width + 0.02 ? bit : 0;
                    }
                    if (isTurned && isAlone)
                    {
                        turned |= bit;
                        cueTurns += ball == 0 && movedFirst != 0 ? 1 : 0;
                    }
                    crossed |= ball > 0 && x0[ball] >= line && now.x < line ? bit : 0;
                    double overX = cue.x - now.x, overY = cue.y - now.y;
                    above |= ball > 0 && cue.Mode < BallMode.Down && cue.z > now.z && overX * overX + overY * overY < (width - 0.0015) * (width - 0.0015) ? bit : 0;
                    speedX[ball] = now.vx;
                    speedY[ball] = now.vy;
                }
                if (movedFirst == 0 && moving != 0)
                {
                    movedFirst = moving;
                    hadCrossed = hasCrossed;
                }
                hasCrossed |= cue.x >= table.LineX;
            }
            PoolFacts f = Log.Facts;
            uint gone = 0x3Eu & ~Shot.End.On, driven = f.Driven | (f.CueRailsAfter > 0 || (f.HasAnyRail && !f.HasRailAfter) ? 1u : 0);
            void Expect(bool isRight, string what)
            {
                if (!isRight && wrong.Count < 6)
                {
                    wrong.Add($"shot {i}: {what}; {Show(in f)}");
                }
                else if (!isRight)
                {
                    wrong.Add("more");
                }
            }
            bool isOne = f.First != 0 && (f.First & (f.First - 1)) == 0;
            bothFirst += f.First != 0 && !isOne ? 1 : 0;
            Expect((f.First & movedFirst) == f.First && f.First != 0 == (movedFirst != 0), "first moved " + Show(movedFirst));
            Expect((f.Potted | f.Off) == gone && (f.Potted & f.Off) == 0 && f.IsCueBallPotted | f.IsCueBallOff == !PoolBalls.Has(Shot.End.On, 0), "gone " + Show(gone));
            Expect((turned & 0x3E & ~f.Driven) == 0, "turned at a cushion " + Show(turned));
            Expect((f.Driven & ~maybe & ~gone) == 0, "was near a cushion " + Show(maybe));
            Expect(f.CueRailsAfter >= cueTurns, "the cue ball turned " + cueTurns + " times");
            Expect(f.Over == crossed, "over the line " + Show(crossed));
            Expect((f.Jumped & ~above) == 0, "was under the cue ball " + Show(above));
            Expect((f.Plain & ~(f.Potted & f.First)) == 0 && (f.Plain & turned) == 0, "plain");
            // Alone all the way, without a cushion, by the first ball: nothing could be plainer.
            uint simple = isOne && (f.HasAnyRail && f.CueRailsAfter == 0 && !f.HasRailAfter ? 0 : f.First) != 0 ? f.First & f.Potted & ~close : 0;
            if (simple != 0 && (turned & (simple | 1)) == 0 && (f.Plain & simple) == 0)
            {
                unplain++;
            }
            bool isBehind = isOne && x0[0] < table.LineX && !hadCrossed && x0[PoolBalls.Lowest(f.First)] < table.LineX;
            Expect(f.IsBehindLine == isBehind || !isOne, "behind the line");
            for (int ball = 0; ball < 6; ball++)
            {
                Expect(!PoolBalls.Has(f.Potted | (f.IsCueBallPotted ? 1u : 0), ball) || f.PocketOf(ball) == Shot.PocketOf(ball), "pocket of " + ball);
            }
            plain += f.Plain != 0 ? 1 : 0;
            potted += f.Potted != 0 ? 1 : 0;
            rails += PoolBalls.Count(turned);
            over += PoolBalls.Count(crossed);
            jumped += f.Jumped != 0 ? 1 : 0;
            off += f.Off != 0 || f.IsCueBallOff ? 1 : 0;
            behind += f.IsBehindLine ? 1 : 0;
        }
        Program.Check("shot log: 400 shots by chance, the same as somebody saw who only watched", wrong.Count == 0 && unplain <= 3,
            wrong.Count > 0 ? string.Join(" | ", wrong) : $"{potted} with a pot, {plain} plain ({unplain} doubtful), {rails} balls turned at a cushion, {over} over the line, " +
            $"{jumped} jumps, {off} off, {behind} behind the line, {bothFirst} two at once");
    }

    private static void Costs()
    {
        var run = new PoolRun();
        var alone = new PoolRun();
        var log = new ShotLog();
        PoolLayout layout = new();
        PoolRacks.Set(PoolGame.EightBall, TablePlan.Of(TableSize.Pool8), 15, new Random(3), layout);
        PoolStrike strike = Strike(1, 0.01, 7);
        double with = double.MaxValue, without = double.MaxValue;
        void Break(PoolRun one, ShotLog ear, ref double best)
        {
            var clock = Stopwatch.StartNew();
            one.Start(TableSize.Pool8, ClothSpeed.Normal, layout, in strike, ear);
            while (!one.Work(1000))
            {
            }
            best = Math.Min(best, clock.Elapsed.TotalMilliseconds);
        }
        long garbage = PoolRefereeTests.Garbage(() =>
        {
            for (int i = 0; i < 5; i++)
            {
                Break(run, log, ref with);
                Break(alone, null, ref without);
            }
        });
        Program.Check("shot log: no garbage, and a break costs little more with it", garbage == 0 && with < 1.5 * without + 2,
            $"{garbage} bytes; a break {with:0.0} ms with it, {without:0.0} without; {Show(log.Facts)}");
    }
}
