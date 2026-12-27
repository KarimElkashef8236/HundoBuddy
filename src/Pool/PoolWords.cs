using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// The lines on the board. All of them follow from the match, so both players read the same without anything being sent
/// for it.
/// </summary>
internal static class PoolWords
{
    /// <summary>Letters that a line may have at most, and what is left of a very long name.</summary>
    internal const int Longest = 60, LongestName = 18;

    private const string Bank = ". Bank? Point at the pocket", Open = ", still open";

    internal struct Lines
    {
        /// <summary>What happened or whose turn it is, large. What is on and what may be done, small.</summary>
        public string Main, Small;
        /// <summary>"3 : 1", or lives, or points.</summary>
        public string Score, ScoreWord;
    }

    /// <summary>What the numbers of the referee mean.</summary>
    internal static Func<byte, string> Of = PoolCodes.Words;

    // The last answer. The board is written from the same facts for many seconds, and that must not make garbage.
    private static PoolSituation _now;
    private static PoolRules _rules;
    private static Side _striker;
    private static string _nameA, _nameB;
    private static readonly List<byte> Said = new(8);
    private static Lines _lines;

    /// <param name="said">What the referee has said, as numbers of <see cref="PoolCodes"/>. Empty: whose turn it is and what is on.</param>
    public static Lines Say(in PoolSituation now, IReadOnlyList<byte> said, Side striker, in PoolRules rules, string nameA, string nameB)
    {
        if (_lines.Main != null && striker == _striker && nameA == _nameA && nameB == _nameB && IsSame(said) && IsSame(now, _now)
            && rules.RaceA == _rules.RaceA && rules.RaceB == _rules.RaceB && rules.TargetA == _rules.TargetA && rules.TargetB == _rules.TargetB)
        {
            return _lines;
        }
        _now = now;
        _rules = rules;
        _striker = striker;
        _nameA = nameA;
        _nameB = nameB;
        Said.Clear();
        for (int i = 0; said != null && i < said.Count; i++)
        {
            Said.Add(said[i]);
        }
        string a = Short(nameA), b = Short(nameB);
        _lines = default;
        if (Said.Count > 0)
        {
            Event(now, striker == Side.B ? b : a, a, b);
        }
        else
        {
            Turn(now, a, b);
        }
        Score(now, rules);
        return _lines;
    }

    private static bool IsSame(IReadOnlyList<byte> said)
    {
        int count = said?.Count ?? 0;
        if (count != Said.Count)
        {
            return false;
        }
        for (int i = 0; i < count; i++)
        {
            if (said[i] != Said[i])
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Compares only what the board shows. In the same order as in <see cref="PoolSituation"/>.</summary>
    internal static bool IsSame(in PoolSituation x, in PoolSituation y) => x.Game == y.Game && x.Phase == y.Phase && x.Turn == y.Turn
        && x.Winner == y.Winner && x.Hand == y.Hand && x.Left == y.Left && x.On == y.On && x.Group == y.Group && x.Choices == y.Choices
        && x.MayPushOut == y.MayPushOut && x.IsFree == y.IsFree && x.NeedsCall == y.NeedsCall && x.IsWarned == y.IsWarned
        && x.PointsA == y.PointsA && x.PointsB == y.PointsB && x.RacksA == y.RacksA && x.RacksB == y.RacksB && x.FoulsA == y.FoulsA
        && x.FoulsB == y.FoulsB && x.LivesA == y.LivesA && x.LivesB == y.LivesB && x.Run == y.Run && x.TimeA == y.TimeA && x.TimeB == y.TimeB;

    internal static string Short(string name) => string.IsNullOrEmpty(name) ? "Player"
        : name.Length <= LongestName ? name : name.Substring(0, LongestName - 2) + "..";

    // ---------- What happened ----------

    // The end of a match says who has won, and below it why. Everything else says it in the referee's order, the fouls first.
    private static void Event(in PoolSituation now, string striker, string a, string b)
    {
        string winner = now.Winner == Side.B ? b : a, loser = now.Winner == Side.B ? a : b;
        int first = Said.IndexOf(PoolCodes.MatchWon);
        if (first < 0)
        {
            first = Said.IndexOf(PoolCodes.RackWon);
        }
        bool isEnd = first >= 0 && now.Winner != Side.None;
        _lines.Main = isEnd ? Won(now, Said[first], winner) : Sentence(now, Said[0], striker, loser);
        string small = null;
        for (int i = 0; i < Said.Count; i++)
        {
            if (i == (isEnd ? first : 0) || isEnd && Said[i] == PoolCodes.RackWon)
            {
                continue;
            }
            string next = Sentence(now, Said[i], striker, loser);
            // After the reason why, only as much as still fits.
            small = small == null ? next : small.Length + 2 + next.Length <= Longest ? small + ", " + next : small;
        }
        if (small == null && !isEnd && now.Phase is PoolPhase.Break or PoolPhase.Shot or PoolPhase.Choice)
        {
            // What it means for whoever comes next.
            string who = now.Turn == Side.B ? b : a;
            string may = now.Phase == PoolPhase.Choice ? "chooses" : WhatMayBeDone(now.Hand, now.Game);
            small = may == null ? null : now.Phase == PoolPhase.Choice ? who + " " + may : who + ": " + Lower(may);
        }
        _lines.Small = small ?? "";
    }

    private static string Won(in PoolSituation now, byte code, string winner) => winner
        + (code == PoolCodes.MatchWon ? " wins the match" : now.Game == PoolGame.Snooker ? " wins the frame" : " wins the rack");

    private static string Sentence(in PoolSituation now, byte code, string striker, string loser)
    {
        string words = Words(now.Game, code);
        return code switch
        {
            PoolCodes.AgreedFoul => words,
            PoolCodes.GivenUp when now.Winner != Side.None => loser + " gives up",
            _ when PoolCodes.IsFoul(code) || IsHis(code) => striker + ": " + Lower(words),
            _ => words,
        };
    }

    /// <summary>It has to be said whose it is, or it could mean both.</summary>
    private static bool IsHis(byte code) => code is >= PoolCodes.WeakBreak and <= PoolCodes.ThreeFouls and not PoolCodes.BlackOnBreak
        or PoolCodes.Potted or PoolCodes.Missed or PoolCodes.Safety or PoolCodes.Solids or PoolCodes.Stripes or PoolCodes.LifeLost
        or PoolCodes.LifeWon or PoolCodes.TimeSet;

    private static string Words(PoolGame game, byte code) => game == PoolGame.Blackball && code == PoolCodes.Solids ? "Reds"
        : game == PoolGame.Blackball && code == PoolCodes.Stripes ? "Yellows" : Of(code) ?? "";

    private static string Lower(string words) => words.Length == 0 || !char.IsUpper(words[0]) ? words : char.ToLowerInvariant(words[0])
        + words.Substring(1);

    // ---------- Whose turn it is ----------

    private static void Turn(in PoolSituation now, string a, string b)
    {
        string who = now.Turn == Side.B ? b : a, winner = now.Winner == Side.B ? b : a;
        string on = WhatIsOn(now), may = WhatMayBeDone(now.Hand, now.Game);
        switch (now.Phase)
        {
            case PoolPhase.Lot:
                _lines.Main = "Heads or tails: who breaks?";
                _lines.Small = "";
                break;
            case PoolPhase.Choice:
                _lines.Main = who + " chooses";
                _lines.Small = "On the panel. A shot means: I play on";
                break;
            case PoolPhase.Over:
                _lines.Main = now.Winner == Side.None ? "Nobody wins this one" : Won(now, PoolCodes.RackWon, winner);
                _lines.Small = "The next one waits on the panel";
                break;
            case PoolPhase.Match:
                _lines.Main = now.Winner == Side.None ? "A draw!" : Won(now, PoolCodes.MatchWon, winner);
                _lines.Small = "One more?";
                break;
            default:
                _lines.Main = who + (now.Phase == PoolPhase.Break ? " breaks" : "'s turn");
                _lines.Small = on == null ? may ?? "" : may == null ? on : on.Length + 2 + may.Length <= Longest ? on + ". " + may
                    : on.Replace(Bank, "").Replace(Open, "") + ". " + may;
                break;
        }
    }

    /// <summary>"On red", "Solids", "On the 8. Bank? Point at the pocket". Null: any ball will do, as at the break.</summary>
    public static string WhatIsOn(in PoolSituation now)
    {
        if (now.Phase == PoolPhase.Break)
        {
            return now.Game is PoolGame.NineBall or PoolGame.TenBall ? "Hit the 1 first" : now.Game == PoolGame.Snooker ? "On red" : null;
        }
        if (now.IsFree)
        {
            return now.Game == PoolGame.Snooker ? "Free ball: any ball" : "Free shot: any ball";
        }
        string on = now.Game switch
        {
            PoolGame.EightBall => IsOnEight(now) ? "On the 8" : GroupOf(now) switch
            {
                BallGroup.Low => "Solids",
                BallGroup.High => "Stripes",
                _ => "Solids or stripes" + Open,
            },
            PoolGame.Blackball => IsOnEight(now) ? "On the black" : GroupOf(now) switch
            {
                BallGroup.Low => "Reds",
                BallGroup.High => "Yellows",
                _ => "Reds or yellows" + Open,
            },
            PoolGame.NineBall or PoolGame.TenBall => Number(PoolBalls.Lowest(now.On)),
            PoolGame.Snooker => Colour(now.On),
            PoolGame.Straight => "Any ball",
            PoolGame.Killer => "Pot any ball",
            PoolGame.Speed => "Pot them all",
            _ => null,
        };
        return now.MayPushOut && on != null ? on + ", or push out" : now.NeedsCall && on != null ? on + Bank : on;
    }

    private static bool IsOnEight(in PoolSituation now) => now.On == PoolBalls.Bit(PoolBalls.Eight);

    private static BallGroup GroupOf(in PoolSituation now) => now.GroupOf(now.Turn);

    private static string Number(int ball) => ball is >= 1 and <= 15 ? "On the " + TennisWords.Number(ball) : null;

    private static string Colour(uint on) => (on & PoolBalls.Reds) != 0 ? "On red" : (on & (on - 1)) != 0 ? "On a colour"
        : PoolBalls.Lowest(on) switch
    {
        PoolBalls.Yellow => "On the yellow",
        PoolBalls.Green => "On the green",
        PoolBalls.Brown => "On the brown",
        PoolBalls.Blue => "On the blue",
        PoolBalls.Pink => "On the pink",
        PoolBalls.Black => "On the black",
        _ => null,
    };

    /// <summary>"Cue ball anywhere", "Behind the line", "Where it lies or behind the line". Null: nothing to say.</summary>
    public static string WhatMayBeDone(CueBallHand hand, PoolGame game) => hand switch
    {
        CueBallHand.Anywhere => "Cue ball anywhere",
        CueBallHand.Line => game == PoolGame.Snooker ? "Cue ball in the D" : "Behind the line",
        CueBallHand.Optional => game == PoolGame.Snooker ? "Where it lies or in the D" : "Where it lies or behind the line",
        _ => null,
    };

    /// <summary>"1:05".</summary>
    public static string Clock(int seconds) => TennisWords.Number(seconds / 60) + ":" + (seconds % 60 < 10 ? "0" : "")
        + TennisWords.Number(seconds % 60);

    /// <summary>What a referee has to say before the next shot, and what stays on the board all the time. Null: nothing.</summary>
    public static string Warning(in PoolSituation now, Side side)
    {
        if (now.Phase >= PoolPhase.Over)
        {
            return null;
        }
        if (now.IsWarned && now.Turn == side)
        {
            return now.Game == PoolGame.Snooker ? "Next miss loses!" : now.Game == PoolGame.Straight ? "Third foul costs 16"
                : "Third foul loses!"; // Short, or nobody could read it from the other end of the table.
        }
        bool doesCount = now.Game is PoolGame.NineBall or PoolGame.TenBall or PoolGame.Straight;
        return doesCount && (side == Side.A ? now.FoulsA : now.FoulsB) == 2 ? "Two fouls" : null;
    }

    /// <summary>"Solids" below a name, for the whole rack. Null: the game has no groups, or they are still open.</summary>
    public static string Group(in PoolSituation now, Side side)
    {
        BallGroup group = now.GroupOf(side);
        bool isBlackball = now.Game == PoolGame.Blackball;
        return group == BallGroup.None || !isBlackball && now.Game != PoolGame.EightBall ? null
            : group == BallGroup.Low ? isBlackball ? "Reds" : "Solids" : isBlackball ? "Yellows" : "Stripes";
    }

    // ---------- How it stands ----------

    private static void Score(in PoolSituation now, in PoolRules rules)
    {
        bool isRace = rules.RaceA > 1 || rules.RaceB > 1;
        switch (now.Game)
        {
            case PoolGame.Snooker:
                _lines.Score = Pair(now.PointsA, now.PointsB);
                _lines.ScoreWord = isRace ? "Frames " + Pair(now.RacksA, now.RacksB) : "Points";
                AddRun(now);
                break;
            case PoolGame.Straight:
                _lines.Score = Pair(now.PointsA, now.PointsB);
                _lines.ScoreWord = FirstTo(rules.TargetA, rules.TargetB);
                AddRun(now);
                break;
            case PoolGame.Killer:
                _lines.Score = Pair(now.LivesA, now.LivesB);
                _lines.ScoreWord = "Lives";
                break;
            case PoolGame.Speed:
                _lines.Score = Time(now.TimeA) + " : " + Time(now.TimeB);
                _lines.ScoreWord = isRace ? "Racks " + Pair(now.RacksA, now.RacksB) : "Seconds";
                break;
            default:
                _lines.Score = Pair(now.RacksA, now.RacksB);
                _lines.ScoreWord = isRace ? FirstTo(rules.RaceA, rules.RaceB) : "One rack";
                break;
        }
    }

    private static void AddRun(in PoolSituation now)
    {
        if (now.Run > 1)
        {
            _lines.ScoreWord += ", run " + TennisWords.Number(now.Run);
        }
    }

    private static string FirstTo(int a, int b) => "First to " + (a == b ? TennisWords.Number(a) : TennisWords.Number(a) + " and "
        + TennisWords.Number(b));

    private static string Pair(int a, int b) => TennisWords.Number(a) + " : " + TennisWords.Number(b);

    private static string Time(int tenths) => tenths < 0 ? "-" : TennisWords.Number(tenths / 10) + "." + TennisWords.Number(tenths % 10);

    // ---------- Names ----------

    /// <summary>For whoever has just taken it.</summary>
    public static string Cue(CueKind cue) => cue switch
    {
        CueKind.Jump => "Jump cue: lift your cue hand and strike.",
        CueKind.Break => "Break cue: hard and lively.",
        _ => "Playing cue",
    };

    private static readonly string[] Helps = new string[3 * 2 * 3];

    /// <summary>"cue line, tip dot", so that both know how the other one plays.</summary>
    public static string Help(in PoolHelp help)
    {
        int number = ((int)help.Line * 2 + (help.HasTipDot ? 1 : 0)) * 3 + (int)help.Steady;
        if (number < 0 || number >= Helps.Length)
        {
            return "";
        }
        return Helps[number] ??= HelpOf(help);
    }

    private static string HelpOf(in PoolHelp help)
    {
        // At most twenty letters, so that the board can have them in a size that one can read.
        bool isAll = help.Line != LineHelp.Off && help.HasTipDot && help.Steady != SteadyHelp.Off;
        string words = help.Line == LineHelp.Path ? help.Steady != SteadyHelp.Off ? "paths" : "ball paths" : help.Line == LineHelp.CueLine ? isAll ? "line" : "cue line" : "";
        words += !help.HasTipDot ? "" : words.Length > 0 ? isAll ? ", dot" : ", tip dot" : "tip dot";
        string steady = help.Steady == SteadyHelp.Lock ? isAll ? "locked" : "locked aim" : help.Steady == SteadyHelp.Half ? isAll ? "steady" : "steady aim" : "";
        words += steady.Length == 0 ? "" : words.Length > 0 ? ", " + steady : steady;
        return words.Length == 0 ? "no help" : words;
    }

    public static string Name(PoolGame game) => game switch
    {
        PoolGame.EightBall => "8-ball",
        PoolGame.NineBall => "9-ball",
        PoolGame.TenBall => "10-ball",
        PoolGame.Straight => "Straight pool",
        PoolGame.Blackball => "Blackball",
        PoolGame.Snooker => "Snooker",
        PoolGame.Killer => "Killer",
        PoolGame.Speed => "Speed pool",
        _ => "Pool",
    };
}
