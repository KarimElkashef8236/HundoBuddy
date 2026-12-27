using System;
using System.Collections.Generic;
using System.Diagnostics;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// Whole evenings: all parts together, without the game. Two PCs with the real referee, film, computer player and wire, and
/// everything that can happen to two friends in a submarine while they play.
/// </summary>
internal static partial class PoolEveningTests
{
    public static void Run()
    {
        Meeting();
        Alone();
        FriendGoes();
        BothGo();
        Stops();
        Stalls();
        AloneMeanwhile();
        PracticeMeanwhile();
        OverMeanwhile();
        AsksMeanwhile();
        OneHasIt();
        FriendDisturbs();
        Kept();
        LeftAtBall();
        Apart();
        Settings();
        Safety();
        BesideTheComputer();
        SameMoment();
        GoneAtOnce();
        DoubleHits();
        BareTip();
        Rooms();
        Switches();
        NoTennis();
        Together();
        Monkeys();
    }

    private static readonly Stopwatch Since = Stopwatch.StartNew();

    private static void Check(string name, bool isRight, string detail = "") => Program.Check("pool, evening: " + name, isRight, $"{Since.Elapsed.TotalSeconds:0.0} s {detail}");

    /// <summary>The friend comes to the balls that are there, whoever was first and whoever has the lower number.</summary>
    private static void Meeting()
    {
        string bad = "";
        double longest = 0;
        for (int i = 0; i < 24; i++)
        {
            var pair = new EveningPair(10 + i, isLowerFirst: i % 2 == 0);
            if (i % 3 != 0)
            {
                pair.Bad();
            }
            pair.Run(2);
            (EveningPc first, EveningPc second) = i % 4 < 2 ? (pair.A, pair.B) : (pair.B, pair.A);
            first.Take();
            pair.Run(i % 6 < 3 ? 5 : 0); // Every second time both take a cue in the same moment.
            uint balls = 0;
            if (i % 6 < 3)
            {
                first.Match.Put(Side.A, 3, -0.5, 0.1);
                balls = first.Match.Kept;
            }
            second.Take();
            double from = pair.Time;
            bool isSame = pair.Until(() => pair.IsSame, 30);
            longest = Math.Max(longest, pair.Time - from);
            bad += !isSame ? $"{i}: {pair} " : balls != 0 && second.Match.Kept != first.Match.Kept ? $"{i}: other balls " : "";
            bad += pair.Wrong;
        }
        Check("a friend who comes shares the balls that are there, without a button", bad.Length == 0, $"after {longest:0.0} s at the most {bad}");
    }

    /// <summary>All games against the computer, on their usual tables, from the buttons to the winner.</summary>
    private static void Alone()
    {
        PoolButton[] games = { PoolButton.EightBall, PoolButton.NineBall, PoolButton.TenBall, PoolButton.Straight, PoolButton.Blackball, PoolButton.Snooker,
            PoolButton.Killer, PoolButton.Speed };
        string bad = "";
        int shots = 0;
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < games.Length; i++)
        {
            var pair = new EveningPair(50 + i);
            pair.B.IsOn = false;
            EveningPc me = pair.A;
            me.Evening.Wants = new PoolWants { Length = MatchLength.Short, Cloth = ClothSpeed.Normal, IsCalled = true };
            me.Take();
            pair.Run(1);
            me.Press(PoolButton.OtherGame);
            if (games[i] is not (PoolButton.EightBall or PoolButton.NineBall or PoolButton.Snooker))
            {
                me.Press(HundoBuddy.Tennis.PanelButton.NextPage);
            }
            me.Press(games[i], i % 3 == 0 ? PoolButton.Easy : i % 3 == 1 ? PoolButton.Normal : PoolButton.Hard);
            if (games[i] != PoolButton.Blackball)
            {
                me.Press(PoolButton.Start);
            }
            bool isOver = pair.Until(() => me.Match.Now.Phase == PoolPhase.Match, 3600);
            shots += me.Shots;
            bad += isOver ? "" : $"{games[i]}: {pair} ";
            pair.Run(3);
            bad += me.Page == PoolPage.MatchOver ? "" : $"{games[i]}: page {me.Page} ";
            me.Press(PoolButton.OneMore);
            bool goesOn = pair.Until(() => me.Match.Now.Phase == PoolPhase.Shot, 60);
            bad += goesOn ? "" : $"{games[i]}: no new match {pair} ";
            bad += pair.Wrong;
        }
        Check("every game against the computer, from the buttons to the winner, and once more", bad.Length == 0,
            $"{shots} shots, {clock.Elapsed.TotalSeconds:0} s {bad}");
    }
}
