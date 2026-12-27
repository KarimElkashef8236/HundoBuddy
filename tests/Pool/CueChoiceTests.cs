using System;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>Three cues hang on the wall: for playing, for jumps and for the break. What a hand takes is what strikes, and what both see.</summary>
internal static class CueChoiceTests
{
    private const double Degree = Math.PI / 180;
    private static readonly double[] Rates = { 72, 90, 120 };

    public static void Run()
    {
        Takes();
        Strikes();
        InTheHand();
        Jumps();
        Breaks();
        OnBoth();
        Mirrored();
        Seen();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("choice of cue: " + name, ok, detail);

    private static PoolMatch Practice(byte number) => new(number, Side.A, Side.None, new PoolRules { Game = PoolGame.Practice, Table = TableSize.Pool8 }, Side.A, 5,
        null);

    /// <summary>Pictures of two hands that hold the cue in the air.</summary>
    private static void Hold(MyCue mine, PoolMatch match, MadeUpHands hands, int pictures)
    {
        hands.PlantAt = double.PositiveInfinity;
        hands.Disturb = (double _, ref CueInput input) => mine.Step(input, default, match, new CueHabits { MayJump = true, HasSecondTouch = true }, true);
        for (int i = 0; i < pictures; i++)
        {
            hands.Picture();
        }
    }

    private static void Takes()
    {
        var mine = new MyCue();
        PoolMatch match = Practice(1);
        var hands = new MadeUpHands(3);
        Hold(mine, match, hands, 5);
        string found = mine.View.Cue.ToString();
        for (int i = 0; i < 4; i++)
        {
            bool isTaken = mine.TryNextCue();
            Hold(mine, match, hands, 5);
            found += $" {(isTaken ? "" : "not ")}{mine.View.Cue}";
        }
        Check("one after the other, and round again", found == "Usual Jump Break Usual Jump", found);
        Hold(mine, Practice(2), hands, 5);
        Check("a new match begins with the playing cue", mine.View.Cue == CueKind.Usual, mine.View.Cue.ToString());
        mine.TryNextCue();
        mine.Arrive();
        Hold(mine, match, hands, 5);
        Check("so does everybody who comes to the table", mine.View.Cue == CueKind.Usual, mine.View.Cue.ToString());
    }

    /// <summary>All the way from the hands to the match, with each of them.</summary>
    private static void Strikes()
    {
        string found = "";
        bool isRight = true;
        foreach (CueKind cue in PoolArt.Held)
        {
            var mine = new MyCue();
            PoolMatch match = Practice(1);
            match.Put(Side.A, PoolBalls.Cue, -0.6, 0);
            var hands = new MadeUpHands(8);
            hands.PutBall(-0.6, 0);
            hands.Scene.MayStrike = false; // Its own stroke is for other tests.
            Hold(mine, match, hands, 1);
            while (mine.Scene.Cue != cue)
            {
                mine.TryNextCue();
            }
            hands.PlantAt = hands.Now + 0.2;
            double touch = hands.Swing(3, MadeUpHands.Kind.Even, hands.Now + 0.7);
            int changed = 0, struck = 0;
            hands.Seen = (_, _, _) =>
            {
                changed += mine.IsPlanted && mine.TryNextCue() ? 1 : 0;
                struck += mine.HasStruck ? 1 : 0;
            };
            hands.Until(touch + 0.1);
            isRight &= struck == 1 && match.LastStrike.Cue == cue && changed == 0 && mine.Scene.Cue == cue;
            found += $" {match.LastStrike.Cue} {match.LastStrike.MetresPerSecond:0.0} m/s,";
        }
        Check("it is the one that strikes, and it stays while the bridge stands", isRight, found);
    }

    /// <summary>However far apart the hands are, the fist is on the cue, and the cue comes out in front of the other hand.</summary>
    private static void InTheHand()
    {
        string wrong = null;
        double least = 10, longest = 0;
        int both = 0, changes = 0;
        foreach (TableSize size in new[] { TableSize.Pool8, TableSize.Snooker12 })
        {
            foreach (CueKind cue in PoolArt.Held)
            {
                for (int i = 0; i < 40; i++)
                {
                    var hands = new MadeUpHands(i + 1) { PlantAt = double.PositiveInfinity, FistBehind = 0.35 + 0.02 * i, Rate = Rates[i % 3] };
                    hands.Scene.Table = TablePlan.Of(size);
                    hands.Scene.Cue = cue;
                    double length = hands.Scene.Table.LengthOf(cue);
                    var last = CueState.Lost;
                    hands.Seen = (input, view, _) =>
                    {
                        double fist = (view.Tip - view.Grip).Len;
                        longest = cue == CueKind.Jump ? Math.Max(longest, fist) : longest;
                        wrong ??= fist > length - 0.049 ? $"{size} {cue} #{i}: the fist is {fist:0.00} m from the tip" : null;
                        changes += input.Shown > 0.5 && view.State != last ? 1 : 0;
                        last = view.State;
                        if (view.State == CueState.InBothHands && input.Shown > 0.5)
                        {
                            both++;
                            least = Math.Min(least, fist - (input.Bridge - input.Grip).Len);
                        }
                    };
                    hands.Until(1.2);
                }
            }
        }
        Check("the fist never goes over the end of it", wrong == null, wrong ?? $"at most {longest:0.00} m from the tip of the short one");
        Check("and in both hands it comes out in front", both > 5000 && least > 0.05 && changes < 260, $"{100 * least:0} cm at least, {both} pictures, {changes} changes");
    }

    /// <summary>Somebody who has lifted the butt, with the bridge hand 15 cm behind the cue ball.</summary>
    private static MadeUpHands Steep(int seed, CueKind cue, double degrees)
    {
        var hands = new MadeUpHands(seed * 7 + 1) { Tremble = MadeUpHands.Rough / 2, Rate = Rates[seed % 3], Now = seed % 97 * 0.0013, BridgeBehind = 0.15 };
        hands.PutBall(-0.6, 0);
        hands.Scene.Cue = cue;
        hands.LineHigh = hands.Radius + Math.Tan(degrees * Degree) * hands.BridgeBehind;
        hands.FistBehind = 0.5;
        return hands;
    }

    /// <summary>The cue ball gets to the other side of a ball in its way without touching it.</summary>
    private static bool IsOver(MadeUpHands hands, double away, double speed, MadeUpHands.Kind kind)
    {
        hands.Scene.Layout.Put(1, hands.Ball.x + away, 0);
        PoolRun run = PoolStrokeTests.Real(hands);
        hands.Until(hands.Swing(speed, kind) + 0.3);
        if (hands.Strikes.Count != 1)
        {
            return false;
        }
        while (run.TryNote(3, out ShotNote note))
        {
            if (note.Kind == NoteKind.Ball)
            {
                return note.At.x > hands.Ball.x + away + hands.Radius; // Coming back it may hit it.
            }
        }
        double furthest = -10;
        for (double time = 0; time < 1; time += 0.01)
        {
            furthest = Math.Max(furthest, run.CueBall(time).x);
        }
        return furthest > hands.Ball.x + away + hands.Radius;
    }

    /// <summary>What it is for: over a ball 25 cm away, for which the long cue is too heavy.</summary>
    private static void Jumps()
    {
        int light = 0, heavy = 0, weak = 0, all = 0;
        foreach (double degrees in new[] { 40.0, 45, 50 })
        {
            foreach (double speed in new[] { 3.5, 4, 5 })
            {
                for (int i = 0; i < 16; i++)
                {
                    MadeUpHands.Kind kind = i % 2 == 0 ? MadeUpHands.Kind.Faster : MadeUpHands.Kind.Even;
                    all++;
                    light += IsOver(Steep(i, CueKind.Jump, degrees), 0.25, speed, kind) ? 1 : 0;
                    heavy += IsOver(Steep(i, CueKind.Usual, degrees), 0.25, speed, kind) ? 1 : 0;
                    weak += IsOver(Steep(i, CueKind.Jump, degrees), 0.25, 2, kind) ? 1 : 0;
                }
            }
        }
        Check("the short cue jumps over a ball 25 cm away, the long one never does", light > 0.8 * all && heavy == 0 && weak == 0,
            $"{light} of {all} with 3.5 to 5 m/s and 40 to 50 degrees, {heavy} with the playing cue, {weak} with 2 m/s");
    }

    private static void Breaks()
    {
        double Fast(CueKind cue)
        {
            double sum = 0;
            for (int i = 0; i < 12; i++)
            {
                var hands = new MadeUpHands(i + 1) { Rate = Rates[i % 3] };
                hands.Scene.Cue = cue;
                PoolRun run = PoolStrokeTests.Real(hands);
                hands.Until(hands.Swing(6, MadeUpHands.Kind.Faster) + 0.2);
                sum += hands.Strikes.Count == 1 ? (run.CueBall(0.06) - run.CueBall(0.04)).Len / 0.02 / hands.Strikes[0].Speed : 0;
            }
            return sum / 12;
        }
        double usual = Fast(CueKind.Usual), hard = Fast(CueKind.Break), jump = Fast(CueKind.Jump);
        Check("the ball leaves the cue for the break faster, and the light one more slowly", hard > 1.04 * usual && jump < 0.96 * usual,
            $"{usual:0.00}, {hard:0.00} and {jump:0.00} times the speed of the tip");
    }

    /// <summary>The strike goes to the other PC, and there the same balls fly the same way, to the last bit.</summary>
    private static void OnBoth()
    {
        string wrong = null;
        int frames = 0;
        foreach (CueKind cue in PoolArt.Held)
        {
            for (int i = 0; i < 6; i++)
            {
                MadeUpHands hands = Steep(i, cue, 20 + 7 * i);
                hands.Scene.Layout.Put(1, -0.3, 0.01);
                hands.Scene.Layout.Put(2, 0.4, -0.1);
                hands.Until(hands.Swing(4, MadeUpHands.Kind.Even) + 0.2);
                if (hands.Strikes.Count != 1)
                {
                    wrong ??= $"{cue} #{i} doesn't strike";
                    continue;
                }
                var sent = new StrikeMessage { Game = 3, Shot = 9, CueX = hands.Scene.Layout.X[0], CueY = hands.Scene.Layout.Y[0], Strike = hands.Strikes[0].Round() };
                bool isRead = PoolCodec.TryRead(PoolCodec.Pack(sent), out StrikeMessage got);
                PoolRun here = new(), there = new();
                here.Start(TableSize.Pool8, ClothSpeed.Normal, hands.Scene.Layout, sent.Strike, null);
                there.Start(TableSize.Pool8, ClothSpeed.Normal, hands.Scene.Layout, got.Strike, null);
                while (!here.Work(1000) | !there.Work(700))
                {
                }
                wrong ??= !isRead || got.Strike.Cue != cue ? $"{cue} #{i} arrives as {got.Strike.Cue}" : null;
                for (int ball = 0; ball < 3; ball++)
                {
                    PoolBall a = here.Ball(ball), b = there.Ball(ball);
                    bool isSame = a.x == b.x && a.y == b.y && a.z == b.z && here.Known == there.Known;
                    wrong ??= isSame ? null : $"{cue} #{i}: ball {ball} ends somewhere else";
                }
                frames++;
            }
        }
        Check("both PCs see the same shot", wrong == null && frames == 18, wrong ?? $"{frames} shots");
    }

    private static void Mirrored()
    {
        double worst = 0;
        int strikes = 0;
        for (int i = 0; i < 24; i++)
        {
            var found = new CueStrike[2];
            var ends = new V3[2];
            for (int left = 0; left < 2; left++)
            {
                MadeUpHands hands = Steep(i, i % 2 == 0 ? CueKind.Jump : CueKind.Break, 5 + 2 * i);
                hands.Side = 0.3 * hands.Radius;
                bool isLeft = left == 1;
                hands.Disturb = (double _, ref CueInput input) =>
                {
                    if (isLeft)
                    {
                        input.Grip.y *= -1;
                        input.GripNow.y *= -1;
                        input.Bridge.y *= -1;
                        input.Alone.y *= -1;
                    }
                };
                PoolRun run = PoolStrokeTests.Real(hands);
                hands.Until(hands.Swing(3.5, MadeUpHands.Kind.Even) + 0.2);
                strikes += hands.Strikes.Count;
                found[left] = hands.Strikes.Count > 0 ? hands.Strikes[0] : default;
                ends[left] = run.CueBall(0.5);
            }
            worst = Math.Max(worst, Math.Max(Math.Abs(found[0].Side + found[1].Side), Math.Abs(found[0].High - found[1].High)));
            worst = Math.Max(worst, Math.Abs(ends[0].y + ends[1].y) + Math.Abs(ends[0].x - ends[1].x) + Math.Abs(ends[0].z - ends[1].z));
        }
        Check("from the left hand they are the same in a mirror", strikes == 48 && worst < 1e-6, $"{strikes} strikes, {1000 * worst:0.000} mm off");
    }

    /// <summary>The friend takes another cue: here it is that one from then on, and no cue lies halfway between a long and a short one.</summary>
    private static void Seen()
    {
        var trail = new FriendCue();
        var way = new V3(1, 0, 0);
        int pictures = 0, others = 0;
        string wrong = null, order = "";
        CueKind last = CueKind.LowSquirt;
        for (int i = 0; i < 90; i++)
        {
            CueKind cue = PoolArt.Held[i / 30];
            double fist = TablePlan.Of(TableSize.Pool8).LengthOf(cue) - 0.3;
            var sent = new CueMessage { Tip = V3.Add(new V3(-1, 0, 0.1), way, fist), Way = way, State = CueState.InBothHands, Cue = cue, Fist = fist, Sequence = (byte)i };
            bool isRead = PoolCodec.TryRead(PoolCodec.Pack(sent), out CueMessage got);
            wrong ??= isRead ? null : "it doesn't arrive";
            trail.Hear(10 + i / 30.0, got, 20 + i / 30.0);
            for (int k = 0; k < 3; k++)
            {
                if (!trail.TryCue(20 + i / 30.0 + k / 90.0, out CueMessage seen))
                {
                    continue;
                }
                pictures++;
                double wanted = TablePlan.Of(TableSize.Pool8).LengthOf(seen.Cue) - 0.3;
                others += Math.Abs(seen.Fist - wanted) > 0.01 || Math.Abs(seen.Tip.x + 1 - wanted) > 0.01 ? 1 : 0;
                order += seen.Cue != last ? " " + seen.Cue : "";
                last = seen.Cue;
            }
        }
        Check("the friend sees which one it is", wrong == null && order == " Usual Jump Break" && others == 0 && pictures > 250, wrong ?? $"{order}, {others} of {pictures} pictures");
        CueMessage strange = new() { Way = way, State = CueState.Planted, Cue = CueKind.LowSquirt };
        Check("a cue that nobody can hold isn't one of ours", !PoolCodec.TryRead(PoolCodec.Pack(strange), out CueMessage _));
    }
}
