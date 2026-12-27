using System;
using System.Collections.Generic;
using System.IO;
using HundoBuddy.Tennis;

namespace HundoBuddy;

// What stays: the matches of you two, one that isn't finished, how the bat sits, and your best alone.
internal static partial class TableTennis
{
    // Numbers that are kept under a name, see TennisRecords.Best.
    private const string Card = "card all free", WithComputer = "warm-up with the computer";

    private static RecordsFile _records;
    private static bool _hasKept;
    private static string _keptTitle;
    private static string _rowName = WithComputer; // Under which the longest row of this warm-up is kept.

    private static RecordsFile Records => _records ??= new RecordsFile(Path.Combine(BepInEx.Paths.ConfigPath, "HundoBuddy-tennis.json"));

    private static TennisRecords Book => Records.Book;

    private static readonly MatchKeeper Keeper = new(() => Book, ShipsLog.MatchPlayed, ShipsLog.LongRally);

    /// <summary>Every frame, but never in the middle of a rally: putting the text together takes long enough to be seen.</summary>
    private static void Save(float now)
    {
        if (!_isAt || Game.IsBallDead)
        {
            Records.Save(now);
        }
        LogProblem();
    }

    private static void SaveNow()
    {
        Records.SaveNow();
        LogProblem();
    }

    /// <summary>Whether somebody on this PC has read a card. The pool keeps its own ones here, too.</summary>
    internal static bool HasSeen(string card) => Book.Best(card) > 0;

    internal static void Remember(string card) => Records.IsDirty |= Book.KeepBest(card, 1);

    private static void LogProblem()
    {
        if (Records.TakeProblem() is string problem)
        {
            Plugin.LogOnce("tennis-records", $"The table tennis records {problem}");
        }
    }

    private static void Closing()
    {
        Safely(PutMatchAway);
        ShipsLog.SaveNow(); // It has closed before us, without this match.
        SaveNow();
    }

    // ---------- The matches of you two ----------

    /// <summary>After every decision.</summary>
    private static void KeepMatch()
    {
        if (Game.Kind == GameKind.Points)
        {
            Records.IsDirty |= Keeper.Keep(Game.Match, _nameA, _nameB);
        }
    }

    private static bool TryKept(out KeptMatch kept)
    {
        kept = default;
        return Talk.HasOpponent && KeptMatch.TryRead(Book.Kept(MyName, FriendsName), out kept) && !kept.IsOver && kept.EndOf(MyName) != Side.None;
    }

    private static void LookForKept()
    {
        _hasKept = TryKept(out KeptMatch kept);
        _keptTitle = _hasKept ? $"Your last match, {kept.ScoreFor(MyName)}" : null;
        if (kept.IsOver && Game.Match?.MatchId != kept.Id)
        {
            Keeper.PutAwayLate(kept, PhotoWall.Day(), PhotoWall.WorldSeconds());
            Records.IsDirty = true;
        }
    }

    /// <summary>Before anything else is played, and before you go: from now on nobody can correct the last point.</summary>
    private static void PutMatchAway()
    {
        if (Game.Kind == GameKind.Points)
        {
            Records.IsDirty |= Keeper.PutAway(Game.Match, _nameA, _nameB, PhotoWall.Day(), PhotoWall.WorldSeconds());
        }
        else if (Game.Kind == GameKind.Computer && Game.Match.Truth.Score.IsOver)
        {
            string name = (Game.Match.Truth.Score.Winner == Game.Me ? "won against " : "lost against ") + Game.Level;
            Records.IsDirty |= Book.KeepBest(name, Book.Best(name) + 1);
        }
    }

    /// <summary>What the board tells after a match, one line after the other.</summary>
    private static string[] OverLines()
    {
        TennisMatch match = Game.Match;
        MatchFacts facts = match.Truth.Facts;
        var lines = new List<string> { TennisWords.Games(match.Truth), $"Longest rally: {facts.LongestRally}" };
        if (facts.FastestKmh > 0)
        {
            lines.Add($"Fastest: {facts.FastestKmh} km/h, {(facts.FastestBy == Side.A ? _nameA : _nameB)}");
        }
        if (facts.AcesA + facts.AcesB > 0)
        {
            lines.Add($"Aces: {facts.AcesA} : {facts.AcesB}");
        }
        if (Game.Kind == GameKind.Points && Keeper.LineOf(match, _nameA, _nameB, PhotoWall.Day(), PhotoWall.WorldSeconds()) is string line)
        {
            lines.AddRange(Book.News(line));
        }
        return lines.ToArray();
    }

    // ---------- Alone ----------

    private static string Series(MachineProgram program) => "series " + program;

    /// <summary>In the warm-up: the longest row of strokes that stayed on the table.</summary>
    private static void CountRow()
    {
        if (Game.Kind is GameKind.WarmUp or GameKind.KnockUp && Game.Match.Truth.Strokes > _bestRow)
        {
            _bestRow = Game.Match.Truth.Strokes;
            Records.IsDirty |= Book.KeepBest(_rowName, _bestRow);
        }
    }

    private static int _bestRow; // Kept beside the book, which is too slow to be asked in every frame.

    private static void KeepSeries(MachineProgram program, int landed) => Records.IsDirty |= Book.KeepBest(Series(program), landed);

    // ---------- How the bat sits ----------

    /// <summary>For this hand, with these controllers. Whoever has never changed anything gets the usual fit.</summary>
    private static void LoadFit()
    {
        string driver = TennisHands.Driver;
        TennisHands.Grip = Book.Grip(driver, TennisHands.IsLeft);
        if (Book.Times(driver, out double buzz, out double sound, out double batAhead))
        {
            TennisNumbers.BuzzDelay = buzz;
            TennisNumbers.SoundDelay = sound;
            TennisNumbers.BatAhead = batAhead;
        }
    }

    private static void KeepFit()
    {
        string driver = TennisHands.Driver;
        Book.KeepGrip(driver, TennisHands.IsLeft, _gripBefore);
        Book.KeepTimes(driver, TennisNumbers.BuzzDelay, TennisNumbers.SoundDelay, TennisNumbers.BatAhead);
        Records.IsDirty = true;
    }
}
