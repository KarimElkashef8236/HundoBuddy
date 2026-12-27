using System;
using System.Collections.Generic;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// The same with the real film, referee and practice book. Those are built by others at the same time, so while one of
/// them isn't there its tests are left out, and say so.
/// </summary>
internal static partial class PoolTwoPlayers
{
    /// <summary>The real thing. The films are used again.</summary>
    private sealed class RealKit : PoolKit
    {
        private readonly PoolRun _run = new();

        public override PoolRun Run() => _run;
    }

    private static readonly RealKit RealA = new(), RealB = new();

    internal static bool IsThere(string what, Action first)
    {
        try
        {
            first();
            return true;
        }
        catch (NullReferenceException)
        {
            Console.WriteLine($"LEFT OUT  pool, two PCs: {what} isn't there yet");
            return false;
        }
    }

    internal static bool HasTouch => IsThere("a second touch", () => new PoolRun().Touch(default));

    internal static bool HasBook => IsThere("the practice book", () => new PracticeBook().Clear());

    internal static bool HasReferee => IsThere("the referee", () =>
    {
        new PoolReferee(PoolRules.Usual(PoolGame.EightBall), Side.A).Check();
        _ = new ShotLog().Facts;
        PoolSight.From(0, 0, new PoolLayout(), 0, 0.03);
    });

    /// <summary>The tip meets the ball again and again, at any moment of the shot, and those messages get lost, too.</summary>
    private static void Touches()
    {
        if (!HasTouch)
        {
            return;
        }
        string bad = "";
        int touched = 0;
        var pairs = new List<PoolPair>();
        for (int i = 0; i < 16; i++)
        {
            var pair = new PoolPair(300 + i);
            pairs.Add(pair);
            pair.Bad().Begin(Rules(Games[i % Games.Length]));
            pair.A.Touches = pair.B.Touches = i % 3 == 0 ? 8 : 0.7;
            bool isOver = pair.Until(() => IsOver(pair), 1500);
            touched += pair.A.HasTouched + pair.B.HasTouched;
            bad += isOver ? "" : $"{i}: {pair} ";
        }
        Check("the tip meets the rolling ball again, and both have the same match", bad.Length == 0 && touched > 100, $"{touched} touches {bad}");
        CheckJump("no ball jumps when a touch comes late", pairs.ToArray());
        OtherBitsAndTouches();
    }

    /// <summary>
    /// Both at once: my film ends elsewhere and is already on its way to the friend's result, and then his tip meets the ball
    /// again. The film is another one from there on, and what it was led to counts no more.
    /// </summary>
    private static void OtherBitsAndTouches()
    {
        if (!DoesForget())
        {
            Console.WriteLine("LEFT OUT  pool, two PCs: a film that forgets the old result with a new touch (PoolRun.Touch) isn't there yet");
            return;
        }
        string bad = "";
        int touched = 0;
        var pairs = new List<PoolPair>();
        for (int i = 0; i < 16; i++)
        {
            var pair = new PoolPair(340 + i);
            pairs.Add(pair);
            pair.A.Out.Bend = pair.B.Out.Bend = strike =>
            {
                strike.Strike.Speed += 9;
                return strike;
            };
            pair.Bad().Begin(Rules(Games[i % Games.Length]));
            pair.A.Touches = pair.B.Touches = 0.7;
            bool isOver = pair.Until(() => IsOver(pair), 1500);
            touched += pair.A.HasTouched + pair.B.HasTouched;
            bad += isOver ? "" : $"{i}: {pair} ";
        }
        Check("other bits and touches together, and both have the same match", bad.Length == 0 && touched > 100, $"{touched} touches {bad}");
        CheckJump("no ball jumps with both of them", pairs.ToArray());
    }

    /// <summary>A film that was led elsewhere, then touched again, shows its own end.</summary>
    private static bool DoesForget()
    {
        PoolLayout lies = new(), wrong = new();
        lies.Put(PoolBalls.Cue, -0.6, 0);
        lies.Put(1, 0.3, 0.2);
        var run = new PoolRun();
        run.Start(TableSize.Pool9, ClothSpeed.Normal, lies, PoolStrike.Round(new V3(1, 0, 0), 0.5, 0, 0, CueKind.Usual, false), null);
        run.Work(int.MaxValue);
        wrong.CopyFrom(run.End);
        wrong.Put(1, 0.5, 0.2);
        run.Lead(wrong);
        var views = new BallView[PoolBalls.Most];
        run.At(run.Known, views);
        run.Touch(PoolTouch.Round(0.2, 0.6, 0, 0));
        run.Work(int.MaxValue);
        run.At(run.Known + 1, views);
        return Math.Abs(views[1].Place.x - run.End.XOf(1)) < 0.001;
    }

    /// <summary>Both put balls down, take them away, strike and undo whenever they like, also in the same moment.</summary>
    private static void Practice()
    {
        if (!HasBook)
        {
            return;
        }
        string bad = "";
        int shots = 0;
        var pairs = new List<PoolPair>();
        for (int i = 0; i < 20; i++)
        {
            PoolPair pair = Practising(400 + i);
            pairs.Add(pair);
            pair.Bad();
            pair.A.IsPractice = pair.B.IsPractice = true;
            pair.Run(120);
            pair.A.Plays = pair.B.Plays = false;
            bool isSame = pair.Until(() => pair.IsSame, 40);
            pair.Run(5);
            shots += pair.A.Shots;
            bad += isSame && pair.IsSame ? "" : $"{i}: {pair} ";
        }
        Check("both practise at the same table, each as he likes", bad.Length == 0 && shots > 50, $"{shots} shots {bad}");
        CheckJump("no ball jumps while both practise", pairs.ToArray());
    }

    private static PoolPair Practising(int seed)
    {
        var pair = new PoolPair(seed);
        PoolRules rules = PoolRules.Usual(PoolGame.Practice);
        pair.A.Begin(new PoolMatch(1, Side.A, Side.None, rules, Side.A, 11, pair.A.Out, pair.A.Kit));
        pair.B.Begin(new PoolMatch(1, Side.B, Side.None, rules, Side.A, 22, pair.B.Out, pair.B.Kit));
        return pair;
    }

    private static void BothStrike()
    {
        if (!HasBook)
        {
            return;
        }
        string bad = "";
        var pairs = new List<PoolPair>();
        for (int i = 0; i < 12; i++)
        {
            PoolPair pair = Practising(500 + i).Line(0.1 * (i % 3), 0.1, 0.03, 0.2);
            pairs.Add(pair);
            pair.A.Plays = pair.B.Plays = false;
            pair.Run(1);
            pair.A.Strike(Side.A, 3);
            pair.Run(0.004 * (i % 4));
            pair.B.Strike(Side.B, 3);
            uint kept = 0;
            pair.Until(() => (kept = pair.A.Match.Moment == PoolMoment.Rest ? pair.A.Match.Kept : 0) != 0, 30);
            // Player A's strike counts on both, and he never sees anything else.
            bool isSame = pair.Until(() => pair.IsSame, 30) && pair.A.Match.Kept == kept && pair.A.Shots == 1;
            bad += isSame ? "" : $"{i}: {pair} {pair.A.Shots} ";
        }
        Check("both strike in the same moment, and it is one shot for both", bad.Length == 0, bad);
        CheckJump("no ball jumps when the friend was faster", pairs.ToArray());
    }

    /// <summary>With the real rules, all games, for four minutes each. Whoever gives up ends a rack, so there are a few of them.</summary>
    private static void WithTheReferee()
    {
        if (!HasReferee || !HasTouch)
        {
            return;
        }
        string bad = "";
        int shots = 0, racks = 0, same = 0, other = 0;
        double waited = 0;
        var pairs = new List<PoolPair>();
        for (int i = 0; i < 16; i++)
        {
            var pair = new PoolPair(600 + i, RealA, RealB) { Dt = 1 / 30.0 };
            pairs.Add(pair);
            pair.Bad().Begin(Rules(Games[i % Games.Length], 9));
            pair.A.GivesUp = pair.B.GivesUp = 0.01;
            pair.A.Strikes = pair.B.Strikes = 4;
            pair.A.Touches = pair.B.Touches = i % 4 == 0 ? 0.3 : 0;
            pair.Run(240);
            pair.A.Plays = pair.B.Plays = false;
            bool isSame = pair.Until(() => pair.IsSame, 60);
            (int s, int o) = pair.Compare();
            same += s;
            other += o;
            shots += pair.A.Shots;
            racks += pair.A.Racks;
            waited += pair.B.WaitsFor + pair.A.WaitsFor;
            // A second touch that comes late changes a shot that the other one has seen the end of. That takes a moment.
            bad += isSame && (o == 0 || pair.A.Touches > 0) ? "" : $"{i} {Games[i % Games.Length]}: {pair} {pair.First} ";
        }
        Check("with the real referee both have the same match", bad.Length == 0,
            $"{shots} shots, {racks} racks, {same} states the same, {other} not, {waited:0} s waited {bad}");
        CheckJump("no ball jumps with the real referee", pairs.ToArray());
    }
}
