using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using HundoBuddyTests.Tennis;
using static HundoBuddyTests.Pool.PoolPagesTests;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>The lines on the board: every number has words, nothing is too long, and what is on is right.</summary>
internal static class PoolWordsTests
{
    private const string Ann = "Ann", Ben = "Ben", Long = "Bartholomew the Second of Lost River";
    private static readonly PoolGame[] Games = { PoolGame.EightBall, PoolGame.NineBall, PoolGame.TenBall, PoolGame.Straight, PoolGame.Blackball,
        PoolGame.Snooker, PoolGame.Killer, PoolGame.Speed };

    private static byte[] _codes;

    public static void Run()
    {
        _codes = typeof(PoolCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral
            && f.Name != nameof(PoolCodes.LastFoul))
            .Select(f => (byte)f.GetRawConstantValue()).ToArray();
        Func<byte, string> real = PoolWords.Of;
        Codes();
        try
        {
            // How a line is put together doesn't depend on how the referee words it.
            PoolWords.Of = Mine;
            Sentences();
            Ons();
            Turns();
            Warnings();
            Scores();
            Helps();
            Sums();
        }
        finally
        {
            PoolWords.Of = real;
        }
    }

    private static string Mine(byte code) => code switch
    {
        PoolCodes.Scratch => "Cue ball potted",
        PoolCodes.WrongBall => "Wrong ball first",
        PoolCodes.BallOff => "Ball off the table",
        PoolCodes.EightEarly => "8 potted too early",
        PoolCodes.WeakBreak => "Weak break",
        PoolCodes.AgreedFoul => "Foul, as you both agreed",
        _ => "Number " + code,
    };

    /// <summary>The referee's table is another part.</summary>
    private static bool HasReferee()
    {
        try
        {
            return PoolCodes.Words(PoolCodes.Scratch) != null;
        }
        catch (NullReferenceException)
        {
            return false;
        }
    }

    private static PoolSituation Now(PoolGame game, PoolPhase phase = PoolPhase.Shot) => new()
    {
        Game = game, Phase = phase, Turn = Side.A, Breaker = Side.A, Winner = phase >= PoolPhase.Over ? Side.A : Side.None, Left = 0xFFFF,
            On = 0xFE, TimeA = -1, TimeB = -1,
    };

    private static PoolWords.Lines Say(in PoolSituation now, Side striker = Side.A, params byte[] codes) => PoolWords.Say(now, codes, striker,
        PoolRules.Usual(now.Game), Ann, Ben);

    private static void Codes()
    {
        if (!HasReferee())
        {
            PoolWords.Of = _ => new string('x', 32); // As long as the longest one.
        }
        string none = null, large = null;
        foreach (byte code in _codes)
        {
            string words = PoolWords.Of(code);
            none = string.IsNullOrEmpty(words) ? $"{code}" : none;
            large = words != null && (words.Length > 40 || words.Any(c => c is < ' ' or > '~')) ? words : large;
        }
        Check("pool board: every number of the referee has words", none == null && _codes.Length > 50, none ?? $"{_codes.Length}");
        None("pool board: none of them is too long", large);
        string bad = null;
        foreach (PoolGame game in Games)
        {
            foreach (PoolPhase phase in Enum.GetValues(typeof(PoolPhase)))
            {
                foreach (byte code in _codes)
                {
                    foreach (byte second in _codes)
                    {
                        PoolSituation now = Now(game, phase);
                        now.Hand = (CueBallHand)(second % 4);
                        PoolWords.Lines lines = PoolWords.Say(now, new[] { code, second }, Side.B, PoolRules.Usual(game), Long, Long);
                        bad = IsBad(lines.Main, 1) || IsBad(lines.Small, 0) || IsBad(lines.Score, 5) || IsBad(lines.ScoreWord, 5)
                            ? $"{game} {phase} {code} {second}: {lines.Main} / {lines.Small}" : bad;
                    }
                }
            }
        }
        None("pool board: with any two of them and very long names no line is longer than 60 letters", bad);
    }

    private static bool IsBad(string line, int least) => line == null || line.Length < least || line.Length > PoolWords.Longest
        || line.Contains("  ") || line.EndsWith(": ");

    private static void Sentences()
    {
        PoolSituation now = Now(PoolGame.EightBall);
        now.Turn = Side.B;
        now.Hand = CueBallHand.Anywhere;
        PoolWords.Lines foul = Say(now, Side.A, PoolCodes.WrongBall);
        Check("pool board: a foul says whose it is, and what the other one may do", foul.Main == "Ann: wrong ball first"
            && foul.Small == "Ben: cue ball anywhere", $"{foul.Main} / {foul.Small}");
        PoolWords.Lines two = Say(now, Side.B, PoolCodes.Scratch, PoolCodes.BallOff);
        Check("pool board: of two fouls the first is large", two.Main == "Ben: cue ball potted" && two.Small == "Ben: ball off the table",
            $"{two.Main} / {two.Small}");
        PoolSituation won = Now(PoolGame.EightBall, PoolPhase.Over);
        won.Winner = Side.B;
        PoolWords.Lines rack = Say(won, Side.A, PoolCodes.EightEarly, PoolCodes.RackWon);
        Check("pool board: who has won is large, and why is small", rack.Main == "Ben wins the rack" && rack.Small == "Ann: 8 potted too early",
            $"{rack.Main} / {rack.Small}");
        won.Phase = PoolPhase.Match;
        won.Winner = Side.A;
        PoolWords.Lines match = Say(won, Side.A, PoolCodes.RackWon, PoolCodes.MatchWon);
        Check("pool board: a match that is won", match.Main == "Ann wins the match" && match.Small == "", $"{match.Main} / {match.Small}");
        PoolSituation frame = Now(PoolGame.Snooker, PoolPhase.Over);
        Check("pool board: snooker has frames", Say(frame, Side.A, PoolCodes.RackWon).Main == "Ann wins the frame");
        PoolWords.Lines given = Say(won, Side.B, PoolCodes.GivenUp, PoolCodes.MatchWon);
        Check("pool board: whoever gives up is the one who lost", given.Main == "Ann wins the match" && given.Small == "Ben gives up",
            $"{given.Main} / {given.Small}");
        PoolSituation black = Now(PoolGame.Blackball);
        Check("pool board: blackball has reds and yellows", Say(black, Side.A, PoolCodes.Solids).Main == "Ann: reds"
            && Say(black, Side.A, PoolCodes.Stripes).Main == "Ann: yellows");
        Check("pool board: a foul of both has no name", !Say(now, Side.A, PoolCodes.AgreedFoul).Main.Contains(Ann));
        PoolWords.Lines odd = PoolWords.Say(now, null, Side.None, PoolRules.Usual(PoolGame.EightBall), null, "");
        Check("pool board: a name that isn't known yet", odd.Main == "Player's turn", odd.Main);
        now.Phase = PoolPhase.Choice;
        Check("pool board: after a foul with a choice", Say(now, Side.A, PoolCodes.WeakBreak).Small == "Ben chooses",
            Say(now, Side.A, PoolCodes.WeakBreak).Small);
    }

    private static string On(PoolGame game, uint on, Action<Box> more = null)
    {
        var box = new Box { Now = Now(game) };
        box.Now.On = on;
        more?.Invoke(box);
        return PoolWords.WhatIsOn(box.Now);
    }

    private sealed class Box
    {
        public PoolSituation Now;
    }

    private static void Ons()
    {
        uint eight = PoolBalls.Bit(PoolBalls.Eight);
        (string Wanted, string Got)[] all =
        {
            ("Solids or stripes, still open", On(PoolGame.EightBall, 0xFEFE)),
            ("Solids", On(PoolGame.EightBall, PoolBalls.Low, b => b.Now.Group = BallGroup.Low)),
            ("Stripes. Bank? Point at the pocket", On(PoolGame.EightBall, PoolBalls.High,
                b => { b.Now.Group = BallGroup.High; b.Now.NeedsCall = true; })),
            ("Stripes", On(PoolGame.EightBall, PoolBalls.High, b => { b.Now.Group = BallGroup.Low; b.Now.Turn = Side.B; })),
            ("On the 8. Bank? Point at the pocket", On(PoolGame.EightBall, eight, b => { b.Now.Group = BallGroup.Low; b.Now.NeedsCall = true; })),
            ("On the black", On(PoolGame.Blackball, eight, b => b.Now.Group = BallGroup.Low)),
            ("Yellows", On(PoolGame.Blackball, PoolBalls.High, b => b.Now.Group = BallGroup.High)),
            ("Free shot: any ball", On(PoolGame.Blackball, 0xFFFE, b => b.Now.IsFree = true)),
            ("On the 5", On(PoolGame.NineBall, PoolBalls.Bit(5))),
            ("On the 2, or push out", On(PoolGame.NineBall, PoolBalls.Bit(2), b => b.Now.MayPushOut = true)),
            ("Hit the 1 first", On(PoolGame.NineBall, PoolBalls.Bit(1), b => b.Now.Phase = PoolPhase.Break)),
            ("On red", On(PoolGame.Snooker, PoolBalls.Reds)),
            ("On red", On(PoolGame.Snooker, PoolBalls.Bit(7))),
            ("On a colour", On(PoolGame.Snooker, PoolBalls.Colours)),
            ("On the yellow", On(PoolGame.Snooker, PoolBalls.Bit(PoolBalls.Yellow))),
            ("On the black", On(PoolGame.Snooker, PoolBalls.Bit(PoolBalls.Black))),
            ("Free ball: any ball", On(PoolGame.Snooker, 0x3FFFFE, b => b.Now.IsFree = true)),
            ("Any ball. Bank? Point at the pocket", On(PoolGame.Straight, 0xFFFE, b => b.Now.NeedsCall = true)),
        };
        foreach ((string wanted, string got) in all)
        {
            Check($"pool board: \"{wanted}\"", wanted == got, got ?? "nothing");
        }
        foreach (PoolGame game in Games)
        {
            Check($"pool board: nothing on doesn't break {game}", On(game, 0) is null or { Length: > 0 });
        }
        Check("pool board: what may be done with the cue ball", PoolWords.WhatMayBeDone(CueBallHand.No, PoolGame.EightBall) == null
            && PoolWords.WhatMayBeDone(CueBallHand.Anywhere, PoolGame.NineBall) == "Cue ball anywhere"
                && PoolWords.WhatMayBeDone(CueBallHand.Line, PoolGame.EightBall) == "Behind the line"
            && PoolWords.WhatMayBeDone(CueBallHand.Line, PoolGame.Snooker) == "Cue ball in the D"
            && PoolWords.WhatMayBeDone(CueBallHand.Optional, PoolGame.EightBall) == "Where it lies or behind the line");
    }

    private static void Turns()
    {
        PoolSituation now = Now(PoolGame.EightBall);
        now.On = PoolBalls.Bit(PoolBalls.Eight);
        now.Group = BallGroup.Low;
        now.NeedsCall = true;
        now.Hand = CueBallHand.Optional;
        PoolWords.Lines lines = Say(now);
        Check("pool board: too much for one line leaves the hint about the bank out", lines.Main == "Ann's turn"
            && lines.Small == "On the 8. Where it lies or behind the line", lines.Small);
        string bad = null;
        foreach (PoolGame game in Games)
        {
            foreach (PoolPhase phase in Enum.GetValues(typeof(PoolPhase)))
            {
                foreach (CueBallHand hand in Enum.GetValues(typeof(CueBallHand)))
                {
                    foreach (Side winner in new[] { Side.None, Side.B })
                    {
                        now = Now(game, phase);
                        now.Hand = hand;
                        now.NeedsCall = true;
                        now.Winner = winner;
                        lines = PoolWords.Say(now, Array.Empty<byte>(), Side.A, PoolRules.Usual(game), Long, Long);
                        bad = IsBad(lines.Main, 3) || IsBad(lines.Small, 0) ? $"{game} {phase} {hand}: {lines.Main} / {lines.Small}" : bad;
                    }
                }
            }
        }
        None("pool board: whose turn it is always fits", bad);
    }

    private static void Warnings()
    {
        PoolSituation now = Now(PoolGame.NineBall);
        now.IsWarned = true;
        now.FoulsA = 2;
        bool isMine = PoolWords.Warning(now, Side.A) == "Third foul loses!" && PoolWords.Warning(now, Side.B) == null;
        now.Turn = Side.B;
        now.IsWarned = false;
        Check("pool board: two fouls stay on the board all the time, also while the other one plays", isMine
            && PoolWords.Warning(now, Side.A) == "Two fouls" && PoolWords.Warning(now, Side.B) == null);
        now = Now(PoolGame.Snooker);
        now.IsWarned = true;
        Check("pool board: before a third miss", PoolWords.Warning(now, Side.A) != null && PoolWords.Warning(now, Side.B) == null);
        now.Phase = PoolPhase.Match;
        Check("pool board: after the match nobody is warned", PoolWords.Warning(now, Side.A) == null);
        now = Now(PoolGame.EightBall);
        now.FoulsA = 2;
        Check("pool board: 8-ball doesn't count fouls", PoolWords.Warning(now, Side.A) == null);
        now.Group = BallGroup.High;
        Check("pool board: the group stands below the name", PoolWords.Group(now, Side.A) == "Stripes"
            && PoolWords.Group(now, Side.B) == "Solids" && PoolWords.Group(Now(PoolGame.NineBall), Side.A) == null);
    }

    private static void Scores()
    {
        PoolSituation now = Now(PoolGame.EightBall);
        now.RacksA = 2;
        now.RacksB = 1;
        now.PointsA = 77;
        PoolWords.Lines lines = Say(now);
        Check("pool board: racks", lines.Score == "2 : 1" && lines.ScoreWord == "First to 3", $"{lines.Score} {lines.ScoreWord}");
        PoolRules rules = PoolRules.Usual(PoolGame.EightBall);
        rules.RaceB = 5;
        lines = PoolWords.Say(now, null, Side.A, rules, Ann, Ben);
        Check("pool board: a handicap is seen", lines.ScoreWord == "First to 3 and 5", lines.ScoreWord);
        now = Now(PoolGame.Snooker);
        now.PointsA = 34;
        now.PointsB = 7;
        now.Run = 24;
        lines = Say(now);
        Check("pool board: points of snooker, and the break", lines.Score == "34 : 7" && lines.ScoreWord == "Points, run 24",
            $"{lines.Score} {lines.ScoreWord}");
        now = Now(PoolGame.Killer);
        now.LivesA = 3;
        now.LivesB = 1;
        Check("pool board: lives", Say(now).Score == "3 : 1" && Say(now).ScoreWord == "Lives");
        now = Now(PoolGame.Speed);
        now.TimeA = 423;
        Check("pool board: seconds", Say(now).Score == "42.3 : -", Say(now).Score);
        now = Now(PoolGame.Straight);
        now.PointsA = -1;
        Check("pool board: less than nothing", Say(now).Score == "-1 : 0", Say(now).Score);
    }

    private static void Helps()
    {
        var seen = new HashSet<string>();
        foreach (LineHelp line in Enum.GetValues(typeof(LineHelp)))
        {
            foreach (SteadyHelp steady in Enum.GetValues(typeof(SteadyHelp)))
            {
                foreach (bool hasDot in new[] { false, true })
                {
                    seen.Add(PoolWords.Help(new PoolHelp { Line = line, Steady = steady, HasTipDot = hasDot }));
                }
            }
        }
        Check("pool board: how somebody plays has other words each time", seen.Count == 18 && seen.All(w => w.Length is > 5 and <= 20),
            string.Join("; ", seen.Take(4)));
        Check("pool board: with the cue line and the dot", PoolWords.Help(new PoolHelp { Line = LineHelp.CueLine,
            HasTipDot = true }) == "cue line, tip dot"
            && PoolWords.Help(default) == "no help");
        Check("pool board: every game has a name", Games.Select(PoolWords.Name).Distinct().Count() == Games.Length
            && PoolWords.Name(PoolGame.Practice).Length > 0);
    }

    private static void Sums()
    {
        PoolSituation now = Now(PoolGame.Snooker);
        now.PointsA = 12;
        var said = new List<byte> { PoolCodes.WrongBall, PoolCodes.FoulAndMiss };
        PoolRules rules = PoolRules.Usual(PoolGame.Snooker);
        PoolWords.Say(now, said, Side.A, rules, Ann, Ben);
        double used = FlightTests.Allocates(() => PoolWords.Say(now, said, Side.A, rules, Ann, Ben));
        Check("pool board: the same again in every picture makes no garbage", used == 0, $"{used} bytes");
        now.PointsB = 4;
        Check("pool board: and a change is seen", PoolWords.Say(now, said, Side.A, rules, Ann, Ben).Score == "12 : 4");
        said[0] = PoolCodes.Scratch;
        Check("pool board: also one in what was said", PoolWords.Say(now, said, Side.A, rules, Ann, Ben).Main == "Ann: cue ball potted");
        Check("pool board: and another name", PoolWords.Say(now, said, Side.B, rules, Ann, "Cat").Main == "Cat: cue ball potted");
    }
}
