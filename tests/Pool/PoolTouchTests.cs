using System;
using System.Collections.Generic;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>
/// The tip meets the cue ball again while it rolls: pushing, holding still and hitting twice. And the film goes back for
/// it without a single bit that depends on when the touch was heard of.
/// </summary>
internal static class PoolTouchTests
{
    public static void Run()
    {
        Rounding();
        Pushes();
        HeldStill();
        NoTouch();
        AnyOrder();
        Late();
        OnceHeard();
        AfterTheEnd();
        TouchesThatCannotBe();
        Garbage();
    }

    private static PoolLayout Alone(double x, double y)
    {
        var layout = new PoolLayout();
        layout.Put(PoolBalls.Cue, x, y);
        return layout;
    }

    private static PoolStrike Straight(double speed, double high = 0) => PoolStrike.Round(new V3(1, 0, 0), speed, 0, high, CueKind.Usual, false);

    private static void Finish(PoolRun run)
    {
        while (!run.Work(1000))
        {
        }
    }

    private static void Rounding()
    {
        var chance = new Random(4);
        bool isSame = true;
        for (int i = 0; i < 2000; i++)
        {
            PoolTouch one = PoolTouch.Round(9 * chance.NextDouble(), 13 * chance.NextDouble() - 0.5, 0.07 * (chance.NextDouble() - 0.5), 0.07 * (chance.NextDouble() - 0.5)),
                two = PoolTouch.Round(one.Seconds, one.MetresPerSecond, one.SideMetres, one.HighMetres);
            isSame &= one.CompareTo(in two) == 0 && one.Time >> PoolTouch.TimeBits == 0 && one.Speed >> PoolTouch.SpeedBits == 0 && one.Speed >= 0
                && Math.Abs(one.Side) < 1 << (PoolTouch.OffsetBits - 1) && Math.Abs(one.High) < 1 << (PoolTouch.OffsetBits - 1);
        }
        PoolTouch none = PoolTouch.Round(double.NaN, double.NaN, double.NaN, double.NaN);
        Check("pool: rounding a rounded touch changes nothing, and it fits its bits", isSame && none.Time == 0 && none.Speed == 0);
    }

    // ---------- Pushing ----------

    /// <summary>
    /// A hand that goes on at an even speed for half a second, looked at 90 times a second as in the game: whenever the
    /// drawn tip has caught the drawn ball, that is a touch. The ball has to go along with the hand.
    /// </summary>
    private static void Pushes()
    {
        string wrong = "", all = "";
        int most = 0;
        foreach (TableSize table in new[] { TableSize.Pool8, TableSize.Snooker12, TableSize.English7 })
        {
            foreach (double speed in new[] { 0.05, 0.1, 0.2, 0.4, 0.7, 1.0 })
            {
                var run = new PoolRun();
                var views = new BallView[PoolBalls.Most];
                double start = -0.6, radius = TablePlan.Of(table).Radius, before = 0, gap = 0, jump = 0, last = start, touched = 0;
                run.Start(table, ClothSpeed.Normal, Alone(start, 0), Straight(speed), null);
                for (int picture = 1; picture <= 45; picture++)
                {
                    double time = PoolStrike.TouchAt + picture / 90.0, hand = start - radius + speed * picture / 90.0;
                    run.Work(300);
                    run.At(time, views);
                    double now = hand - (run.CueBall(time).x - radius), drawn = views[0].Place.x;
                    if (now > 0 && time > touched + PoolTouch.Apart)
                    {
                        touched = time;
                        // Between two pictures it was where the gap was 0.
                        run.Touch(PoolTouch.Round(time - now / Math.Max(now - before, 1e-9) / 90, speed + now / PoolTouch.Apart, 0, 0));
                        run.Work(100);
                        run.At(time, views);
                        jump = Math.Max(jump, Math.Abs(views[0].Place.x - drawn));
                        now = hand - (run.CueBall(time).x - radius);
                    }
                    before = now;
                    gap = Math.Max(gap, hand - (views[0].Place.x - radius));
                    last = picture == 22 ? views[0].Place.x : last;
                }
                // As fast as the hand in the second half of it, and the tip is never seen deeper than 2 mm in the ball.
                double share = (views[0].Place.x - last) / (speed * 23 / 90);
                most = Math.Max(most, run.Touches);
                all += $" {share:0.00} ({run.Touches})";
                wrong += share is > 0.8 and < 1.2 && gap < 0.002 && jump < 1e-9 && (run.Touches > 2 || speed > 0.3) ? "" : $" {table} {speed}: {share:0.00}, {run.Touches} touches, {1000 * gap:0.0} mm, jump {1000 * jump:0.000} mm;";
            }
            all += ",";
        }
        Check("pool: a slow push carries the ball at the speed of the hand", wrong.Length == 0 && most <= 13, wrong.Length > 0 ? wrong : $"share of it (touches) at 0.05 to 1 m/s:{all}");
    }

    /// <summary>A ball that rolls against a cue that is held still, in the middle, and one that comes back from the cushion.</summary>
    private static void HeldStill()
    {
        (double In, double Out)[] known = { (0.3, 0.06), (1, 0.29), (3, 0.79) };
        string all = "";
        bool isGood = true;
        var shot = new PoolShot(false);
        PoolBall ball = shot.Balls[0];
        var touches = new PoolTouch[1];
        TableBody body = TableBodies.Of(TableSize.Pool8, ClothSpeed.Normal);
        PoolStrike strike = Straight(1);
        foreach ((double speed, double wanted) in known)
        {
            shot.Start(TableSize.Pool8, body, Alone(-0.5, 0), in strike);
            while (shot.Time < 0.1 && shot.Step(touches, 0))
            {
            }
            ball.vx = -speed;
            ball.wy = -speed / body.R;
            touches[0] = PoolTouch.Round(0.12, 0, 0, 0);
            while (shot.Time < 0.128 && shot.Step(touches, 1))
            {
            }
            all += $" {speed:0.0} -> {ball.vx:0.000},";
            isGood &= Math.Abs(ball.vx - wanted) < 0.02 + 0.03 * wanted && shot.Touches == 2;
        }
        var run = new PoolRun();
        run.Start(TableSize.Pool8, ClothSpeed.Normal, Alone(0.3, 0), Straight(4), null);
        Finish(run);
        double back = 0;
        while (back < run.Known && !(run.CueBall(back + 0.01).x < run.CueBall(back).x && run.CueBall(back).x < 0.6))
        {
            back += 0.01;
        }
        double end = run.End.XOf(0), at = run.CueBall(back).x;
        run.Touch(PoolTouch.Round(back, 0, 0, 0));
        Finish(run);
        isGood &= end < at - 0.3 && run.End.XOf(0) > at && run.Touches == 2;
        Check("pool: a ball comes back from a cue that is held still", isGood, $"m/s:{all} and from the cushion it is stopped at {run.End.XOf(0):0.00} instead of {end:0.00} m");
    }

    // ---------- The same bits ----------

    /// <summary>The balls and all contacts of a shot as one number.</summary>
    private sealed class Result
    {
        public long Bits;
        public int Notes, Touches;
        public double Length;

        public bool Is(Result other) => Bits == other.Bits && Notes == other.Notes && Touches == other.Touches && Length == other.Length;
    }

    private static Result Of(PoolSim sim, PoolBall[] balls, int touches)
    {
        var result = new Result { Notes = sim.NoteCount, Touches = touches, Length = sim.Tick };
        void Add(double value) => result.Bits = unchecked((result.Bits ^ BitConverter.DoubleToInt64Bits(value)) * 1099511628211L + 17);
        foreach (PoolBall ball in balls)
        {
            Add(ball.x);
            Add(ball.y);
            Add(ball.z);
            Add((int)ball.Mode);
            Add(ball.Pocket);
        }
        for (int i = 0; i < sim.NoteCount; i++)
        {
            ShotNote note = sim.Notes[i];
            Add(note.Time);
            Add(note.Speed);
            Add((int)note.Kind * 10000 + note.A * 100 + note.B);
            Add(note.At.x);
            Add(note.At.y);
        }
        return result;
    }

    private static Result Of(PoolRun run) => Of(run.Watched.Sim, run.Watched.Balls, run.Touches);

    private static PoolLayout Racked(PoolGame game, Random chance)
    {
        var layout = new PoolLayout();
        PoolRacks.Set(game, TablePlan.Of(TablePlan.Usual(game)), 15, chance, layout);
        return layout;
    }

    /// <summary>Without a touch the film is the plain physics, with the stick taken away once it has let go of the ball.</summary>
    private static void NoTouch()
    {
        var chance = new Random(21);
        int same = 0;
        const int shots = 12;
        for (int i = 0; i < shots; i++)
        {
            PoolGame game = i % 2 == 0 ? PoolGame.EightBall : PoolGame.Snooker;
            TableSize table = TablePlan.Usual(game);
            PoolLayout layout = Racked(game, chance);
            PoolStrike strike = PoolStrike.Round(new V3(1, 0.05 * (chance.NextDouble() - 0.5), -0.05 * chance.NextDouble()), 1 + 7 * chance.NextDouble(), 0.004, -0.004, CueKind.Usual, i % 3 == 0);
            TableBody body = TableBodies.Of(table, ClothSpeed.Normal);
            var balls = new PoolBall[PoolBalls.Most];
            for (int ball = 0; ball < balls.Length; ball++)
            {
                balls[ball] = new PoolBall { Id = ball, x = layout.XOf(ball), y = layout.YOf(ball), z = body.R, Mode = PoolBalls.Has(layout.On, ball) ? BallMode.Rest : BallMode.Off };
            }
            PoolSim.Loosen(body, balls);
            var stick = new CueStick(8);
            strike.ToStick(stick, table, body, balls[0]);
            var sim = new PoolSim(body);
            sim.Start(balls, stick);
            do
            {
                sim.Stick = sim.Stick != null && !strike.HasSecondTouch && stick.Touches > 0 && !stick.Touch ? null : sim.Stick;
            }
            while (sim.Step());
            var run = new PoolRun();
            run.Start(table, ClothSpeed.Normal, layout, in strike, null);
            Finish(run);
            same += Of(sim, balls, stick.Touches).Is(Of(run)) ? 1 : 0;
        }
        Check("pool: a stroke without a second touch is the plain physics, bit for bit", same == shots, $"{same} of {shots}");
    }

    /// <summary>
    /// The same touches in five ways: all known before the shot begins, one after the other in small and large pieces,
    /// and in any order up to half a second late while the film is looked at.
    /// </summary>
    private static void AnyOrder()
    {
        var chance = new Random(77);
        int same = 0, count = 0, met = 0;
        string wrong = "";
        for (int i = 0; i < 24; i++)
        {
            PoolGame game = i % 3 == 0 ? PoolGame.Snooker : PoolGame.EightBall;
            TableSize table = TablePlan.Usual(game);
            PoolLayout layout = i % 2 == 0 ? Racked(game, chance) : Alone(-0.4, 0.1);
            PoolStrike strike = PoolStrike.Round(new V3(1, 0.05 * (chance.NextDouble() - 0.5), -0.05), i % 4 < 2 ? 0.1 + chance.NextDouble() : 5, 0, 0, CueKind.Usual, i % 5 == 0);
            var touches = new List<PoolTouch>();
            double time = 0.002;
            for (int n = 3 + chance.Next(9); n > 0; n--)
            {
                time += 0.08 * chance.NextDouble();
                touches.Add(PoolTouch.Round(time, chance.Next(4) == 0 ? 0 : 0.2 + 4 * chance.NextDouble(), 0.01 * (chance.NextDouble() - 0.5), 0.01 * (chance.NextDouble() - 0.5)));
            }
            var shot = new PoolShot(false);
            shot.Start(table, TableBodies.Of(table, ClothSpeed.Normal), layout, in strike);
            PoolTouch[] known = touches.ToArray();
            while (shot.Step(known, known.Length))
            {
            }
            shot.Sim.EndNotes();
            Result wanted = Of(shot.Sim, shot.Balls, shot.Touches);
            met += shot.Touches - 1;
            for (int way = 0; way < 4; way++)
            {
                var run = new PoolRun();
                var views = new BallView[PoolBalls.Most];
                run.Start(table, ClothSpeed.Normal, layout, in strike, null);
                var late = new double[known.Length];
                for (int n = 0; n < late.Length; n++)
                {
                    late[n] = known[n].Seconds + (way == 0 ? 0 : 0.5 * chance.NextDouble());
                }
                var order = new int[known.Length];
                for (int n = 0; n < order.Length; n++)
                {
                    order[n] = n;
                }
                Array.Sort((double[])late.Clone(), order);
                int next = 0;
                for (double now = 0; next < order.Length; now += 0.011)
                {
                    run.Work(way == 1 ? 1 + chance.Next(5) : 400);
                    if (run.Known > now)
                    {
                        run.At(now, views);
                    }
                    for (; next < order.Length && late[order[next]] <= now; next++)
                    {
                        run.Touch(in known[order[next]]);
                        if (way == 3)
                        {
                            run.Touch(in known[order[chance.Next(next + 1)]]); // The message has come twice.
                        }
                    }
                }
                Finish(run);
                count++;
                bool isSame = Of(run).Is(wanted);
                same += isSame ? 1 : 0;
                wrong += isSame ? "" : $" {i}/{way}";
            }
        }
        Check("pool: the same touches give the same bits in any order and in any pieces", same == count && met > 30, $"{same} of {count}, {met} touches met the ball{wrong}");
    }

    // ---------- The picture ----------

    /// <summary>A touch from the friend that comes 0.3 s late: the picture doesn't jump, and is right after a tenth of a second.</summary>
    private static void Late()
    {
        var run = new PoolRun();
        var views = new BallView[PoolBalls.Most];
        run.Start(TableSize.Pool8, ClothSpeed.Normal, Alone(-0.6, 0), Straight(0.4), null);
        Finish(run);
        double now = 0.6, before = 0, most = 0;
        run.At(now - 0.001, views);
        double x = views[0].Place.x;
        run.At(now, views);
        before = views[0].Place.x;
        double speed = (before - x) / 0.001;
        bool isTaken = run.Touch(PoolTouch.Round(0.3, 1.0, 0, 0)), isAgain = !run.IsDone;
        for (double time = now; time < now + 0.1; time += 0.001)
        {
            run.Work(2);
            run.At(time, views);
            most = Math.Max(most, Math.Abs(views[0].Place.x - before));
            before = views[0].Place.x;
        }
        Finish(run);
        run.At(now + 0.11, views);
        var straight = new PoolRun();
        var plain = new BallView[PoolBalls.Most];
        straight.Start(TableSize.Pool8, ClothSpeed.Normal, Alone(-0.6, 0), Straight(0.4), null);
        straight.Touch(PoolTouch.Round(0.3, 1.0, 0, 0));
        Finish(straight);
        straight.At(now + 0.11, plain);
        double off = Math.Abs(plain[0].Place.x - views[0].Place.x) + Math.Abs(plain[0].Way.w - views[0].Way.w), led = Math.Abs(plain[0].Place.x - x);
        Check("pool: a late touch bends the picture softly", isTaken && isAgain && most < 0.008 && off < 1e-6 && led > 0.1 && speed > 0,
            $"{1000 * most:0.0} mm in a millisecond at most, on the way over {1000 * led:0} mm, {off:0.0e0} off after it");
    }

    /// <summary>What was heard before the touch isn't heard again, what is new is, and the times never go back within one film.</summary>
    private static void OnceHeard()
    {
        var chance = new Random(5);
        PoolLayout layout = Racked(PoolGame.EightBall, chance);
        var run = new PoolRun();
        run.Start(TableSize.Pool8, ClothSpeed.Normal, layout, PoolStrike.Round(new V3(1, 0, -0.05), 5, 0, 0, CueKind.Usual, false), null);
        var heard = new List<ShotNote>();
        run.Work(400);
        while (run.TryNote(0.35, out ShotNote note))
        {
            heard.Add(note);
        }
        int before = heard.Count;
        run.Touch(PoolTouch.Round(0.1, 9, 0, 0)); // The cue ball is still on its way to the rack: 1.2 m at 6.6 m/s.
        Finish(run);
        while (run.TryNote(99, out ShotNote note))
        {
            heard.Add(note);
        }
        int cues = 0, twice = 0;
        for (int i = 0; i < heard.Count; i++)
        {
            cues += heard[i].Kind == NoteKind.Cue ? 1 : 0;
            for (int k = Math.Max(0, i - 40); k < i; k++)
            {
                twice += heard[i].Kind == heard[k].Kind && heard[i].A == heard[k].A && heard[i].B == heard[k].B && Math.Abs(heard[i].Time - heard[k].Time) < 0.0001 ? 1 : 0;
            }
        }
        Check("pool: after a touch only new contacts are heard", before > 5 && heard.Count > before && twice == 0 && cues == 2 && run.Touches == 2, $"{before} before it, {heard.Count - before} after it, {twice} twice, {cues} of the cue, {run.Touches} touches");
    }

    /// <summary>A hand that goes on after the ball has stopped pushes it on.</summary>
    private static void AfterTheEnd()
    {
        var run = new PoolRun();
        run.Start(TableSize.Pool8, ClothSpeed.Normal, Alone(-0.6, 0), Straight(0.05), null);
        Finish(run);
        double stopped = run.End.XOf(0), length = run.Known;
        bool isTaken = run.Touch(PoolTouch.Round(length + 0.2, 0.3, 0, 0));
        Finish(run);
        double pushed = run.End.XOf(0);
        run.Touch(PoolTouch.Round(run.Known + 0.1, 0, 0, 0)); // A cue that is held against a ball at rest does nothing.
        Finish(run);
        Check("pool: a ball that has stopped can be pushed on in the same shot", isTaken && pushed > stopped + 0.1 && run.End.XOf(0) == pushed && run.Touches == 2,
            $"{stopped + 0.6:0.000} m, then {pushed + 0.6:0.000} m");
    }

    /// <summary>Touches that make no sense: none may stop the film or make it endless.</summary>
    private static void TouchesThatCannotBe()
    {
        var chance = new Random(3);
        var run = new PoolRun();
        bool isFalse = !run.Touch(default), isGood = true;
        for (int i = 0; i < 20; i++)
        {
            PoolLayout layout = Racked(PoolGame.EightBall, chance);
            run.Start(TableSize.Pool8, ClothSpeed.Normal, layout, PoolStrike.Round(new V3(1, chance.NextDouble() - 0.5, 0), 8 * chance.NextDouble(), 0, 0, CueKind.Usual, i % 2 == 0), null);
            for (int n = 0; n < PoolRun.MostTouches; n++)
            {
                isGood &= run.Touch(new PoolTouch { Time = chance.Next(1 << (n % PoolTouch.TimeBits + 1)), Speed = chance.Next(1 << PoolTouch.SpeedBits), Side = chance.Next(1023) - 511, High = chance.Next(1023) - 511 });
                run.Work(chance.Next(200));
            }
            isGood &= !run.Touch(new PoolTouch { Time = 77, Speed = 77, Side = 77, High = 77 });
            Finish(run);
            isGood &= run.Known < 60 && PoolBalls.Count(run.End.On | run.Off) <= 16;
            while (run.TryNote(run.Known, out ShotNote note))
            {
                isGood &= note.Speed > 0 || note.Kind == NoteKind.Free || note.Kind == NoteKind.Off;
            }
        }
        Check("pool: touches without sense do no harm", isFalse && isGood);
    }

    private static void Garbage()
    {
        var chance = new Random(6);
        PoolLayout layout = Racked(PoolGame.EightBall, chance);
        PoolStrike strike = Straight(5);
        var run = new PoolRun();
        var views = new BallView[PoolBalls.Most];
        int collected = 0;
        for (int i = 0; i < 30; i++)
        {
            collected = i == 2 ? GC.CollectionCount(0) : collected;
            run.Start(TableSize.Pool8, ClothSpeed.Normal, layout, in strike, null);
            for (int n = 1; n < 20; n++)
            {
                run.Work(100);
                run.At(0.02 * n, views);
                run.Touch(PoolTouch.Round(0.02 * n, 1, 0, 0));
                while (run.TryNote(0.02 * n, out _))
                {
                }
            }
            Finish(run);
        }
        int more = GC.CollectionCount(0) - collected;
        Check("pool: a shot with touches makes no garbage", more == 0, $"{more} collections in 28 shots");
    }
}
