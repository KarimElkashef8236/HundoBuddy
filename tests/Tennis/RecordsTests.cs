using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other tests have one, too.

/// <summary>What is remembered of the matches: the same line on both PCs, one line for each match, and a file that may be broken.</summary>
internal static class RecordsTests
{
    private const string Ann = "Ann", Ben = "Ben";

    public static void Run()
    {
        Lines();
        Corrected();
        Broken();
        Newest();
        ForTheLog();
        OtherThings();
        Limits();
    }

    private static Referee Played(uint seed, byte bestOf = 3)
    {
        var rnd = new PyRandom(seed);
        var model = new RefereeModel(new MatchRules { BestOf = bestOf, ChangeEnds = true, First = seed % 2 == 0 ? Side.A : Side.B, Serve = ServeRules.Normal });
        while (model.Referee.Phase != Phase.Over)
        {
            if (model.Likely(rnd) is { } likely)
            {
                model.Step(likely);
                continue;
            }
            model.Step(new Happening("ready", Side.A));
            model.Step(new Happening("ready", Side.B));
        }
        return model.Referee;
    }

    /// <summary>A match with these points and nothing else.</summary>
    private static Referee Of(string points, byte bestOf = 1) =>
        RefereeModel.At(new MatchRules { BestOf = bestOf, ChangeEnds = true, First = Side.A, Serve = ServeRules.Normal }, points).Referee;

    private static string Line(TennisRecords records, uint id, Referee referee, string a = Ann, string b = Ben, int count = 500) =>
        records.MatchLine(id, count, a, b, referee, 12, 34567.8);

    private static int MatchesIn(TennisRecords records) => records.Write().Split('\n').Count(line => line.Contains("\"m|"));

    private static void Lines()
    {
        var mine = new TennisRecords();
        var his = new TennisRecords();
        Referee truth = Played(1), other = new(default);
        other.TryReadSheet(truth.ToSheet());
        string line = Line(mine, 0xABCDEF, truth), hisLine = Line(his, 0xABCDEF, other);
        Check("tennis records: both PCs write the same line", line != null && line == hisLine, line);
        Check("tennis records: a match is new once", mine.AddMatch(line) && !mine.AddMatch(line) && !mine.AddMatch(hisLine) && MatchesIn(mine) == 1);
        bool hasAWon = truth.Score.Winner == Side.A;
        mine.Standing(Ann, Ben, out int annWon, out int annLost);
        mine.Standing(Ben, Ann, out int benWon, out int benLost);
        Check("tennis records: the standing, from both sides", annWon == (hasAWon ? 1 : 0) && annLost == 1 - annWon && benWon == annLost && benLost == annWon);

        // The sides are given out by who takes a bat first, so they swap from match to match.
        for (uint i = 0; i < 9; i++)
        {
            string points = new string('A', 11);
            bool isAnnA = i % 2 == 0;
            mine.AddMatch(Line(mine, 100 + i, Of(points), isAnnA ? Ann : Ben, isAnnA ? Ben : Ann));
        }
        mine.Standing(Ann, Ben, out int won, out int lost);
        Check("tennis records: it doesn't matter who was A", won == annWon + 5 && lost == annLost + 4, $"{won}:{lost}");
        mine.Standing(Ann, "Cem", out won, out lost);
        Check("tennis records: other friends have a standing of their own", won == 0 && lost == 0);

        Check("tennis records: only a finished match is a line", Line(mine, 1, Of("AAAAA")) == null && Line(mine, 1, new Referee(new MatchRules { Mode = PlayMode.Free })) == null);
        Referee stopped = Of("AAAAA");
        stopped.Step(new RefereeEvent { Kind = Fact.Stop });
        Check("tennis records: also not one that was stopped", Line(mine, 1, stopped) == null && !mine.AddMatch(null));
        string[] parts = Line(mine, 1, Of("AAAAAAAAAAA")).Split('|');
        bool isGood = parts[8] == "11.ff7" && new TennisRecords().AddMatch(string.Join("|", parts));
        parts[8] = "10.ff3"; // It was 11.ff7: each letter is four points, and a point for A is a 1.
        Check("tennis records: a line in which nobody has won isn't believed", isGood && !new TennisRecords().AddMatch(string.Join("|", parts)), parts[8]);
    }

    private static void Corrected()
    {
        var records = new TennisRecords();
        RefereeModel model = RefereeModel.At(new MatchRules { BestOf = 1, ChangeEnds = true, First = Side.A, Serve = ServeRules.Normal }, "AAAAAAAAAA");
        Referee r = model.Referee;
        void Rally(char winner)
        {
            Side x = r.Score.Server, y = Sides.Other(x);
            string back = winner.ToString() == y.ToString() ? $"{y} hits; on {x}; " : "";
            foreach (Happening h in RefereeModel.Parse($"toss {x}; {x} hits; on {x}; on {y}; {back}floor; next"))
            {
                model.Step(h);
            }
        }
        Rally('A');
        string first = Line(records, 7, r, count: 60);
        bool isOver = r.Phase == Phase.Over;
        records.AddMatch(first);
        r.Step(new RefereeEvent { Kind = Fact.Fix, Who = Side.A, Fix = FixTo.B });
        r.Step(new RefereeEvent { Kind = Fact.Next });
        bool goesOn = r.Phase == Phase.Hold && r.Score.A == 10 && r.Score.B == 1 && Line(records, 7, r, count: 62) == null;
        for (int i = 0; i < 11; i++)
        {
            Rally('B');
        }
        string second = Line(records, 7, r, count: 100);
        Check("tennis records: the last point is taken back, and the match goes on", isOver && goesOn && r.Phase == Phase.Over && r.Score.Winner == Side.B, string.Join(",", r.Games));
        Check("tennis records: its new line replaces the old one", records.AddMatch(second) && MatchesIn(records) == 1 && records.Write().Contains(second) && !records.Write().Contains(first));
        Check("tennis records: and the old one doesn't come back", !records.AddMatch(first) && records.Write().Contains(second));
        records.Standing(Ann, Ben, out int won, out int lost);
        Check("tennis records: with it goes the standing", won == 0 && lost == 1);
    }

    private static TennisRecords Full(int matches, uint firstId, out List<string> lines)
    {
        var records = new TennisRecords();
        lines = new List<string>();
        for (uint i = 0; i < matches; i++)
        {
            lines.Add(Line(records, firstId + i, Played(firstId + i, (byte)((firstId + i) % 2 == 0 ? 1 : 3)), "\"Q|x\\\" \u00e9\ud83d\udc1f", Ben));
            records.AddMatch(lines[lines.Count - 1]);
        }
        records.Keep(Ann, Ben, "1|abc|Ann|\"Ben\"\\|0,1|77|00ff00|r1,2,3|");
        records.Keep(Ann, "Cem", "another");
        records.KeepGrip("lighthouse", true, "0.01 0.02 {x}");
        records.KeepGrip("lighthouse", false, "right one");
        records.KeepTimes("oculus", 0.025, -0.04, 0.01);
        records.KeepBest("machine Easy", 17);
        records.KeepBest(TennisRecords.WarmUpOf(Ann, Ben), 43);
        return records;
    }

    private static void Broken()
    {
        TennisRecords records = Full(4, 1, out List<string> lines);
        string text = records.Write();
        Check("tennis records: written and read, it is the same", TennisRecords.Read(text).Write() == text, $"{text.Length} letters");
        foreach (string nothing in new[] { null, "", "{}", "{ \"tennis\": [", "\0\0\0\0", "[\"m|\", \"k|\", \"t|x|y\", \"b|!|1\", \"g||\"]" })
        {
            TennisRecords empty = TennisRecords.Read(nothing);
            if (MatchesIn(empty) != 0 || empty.Kept(Ann, Ben) != null || empty.Best("machine Easy") != 0)
            {
                Check("tennis records: nothing is read from nothing", false, nothing);
            }
        }

        bool isCutRight = true;
        for (int length = 0; length < text.Length; length += 7)
        {
            string cut = text.Substring(0, length);
            isCutRight &= MatchesIn(TennisRecords.Read(cut)) == lines.Count(line => cut.Contains(line + "\""));
        }
        Check("tennis records: a file that was cut off keeps what is whole", isCutRight);

        // One broken letter costs at most the line it is in. When it is a quotation mark, also the line next to it.
        bool isRestKept = true;
        int believed = 0;
        for (int at = 0; at < text.Length; at += 3)
        {
            foreach (char c in "7\"|\n")
            {
                TennisRecords read = TennisRecords.Read(text.Substring(0, at) + c + text.Substring(at + 1));
                string back = read.Write();
                isRestKept &= lines.Count(line => back.Contains(line)) >= lines.Count - 2;
                believed += c == '7' && MatchesIn(read) > lines.Count ? 1 : 0;
            }
        }
        Check("tennis records: one broken letter costs a line, not the file", isRestKept && believed == 0);

        TennisRecords mine = Full(3, 1, out _), his = Full(4, 2, out _); // The matches 1 to 3, and 2 to 5.
        Check("tennis records: two files put together have each match once", MatchesIn(TennisRecords.Read(mine.Write() + his.Write())) == 5);
    }

    private static void Newest()
    {
        var records = new TennisRecords();
        Referee r = Played(5);
        string first = Line(records, 1, r);
        Check("tennis records: the first match of two players breaks no record", records.News(first).Count == 0);
        Check("tennis records: but its longest rally is one for the ship's log", records.NewLongestRally(first) == r.Facts.LongestRally && r.Facts.LongestRally > 3, $"{r.Facts.LongestRally}");
        records.AddMatch(first);
        Check("tennis records: also after it was added", records.NewLongestRally(first) == r.Facts.LongestRally);

        uint seed = 6;
        while (Played(seed).Facts.LongestRally <= r.Facts.LongestRally)
        {
            seed++;
        }
        Referee longer = Played(seed);
        string second = Line(records, 2, longer);
        string want = $"New record: {longer.Facts.LongestRally} strokes";
        Check("tennis records: a longer rally is a record", records.News(second).Contains(want) && records.NewLongestRally(second) == longer.Facts.LongestRally, want);
        Check("tennis records: against another friend it isn't, that is the first match", records.News(Line(records, 2, longer, Ann, "Cem")).Count == 0);
        records.AddMatch(second);
        Check("tennis records: the same news after it was added", records.News(second).Contains(want));
        string again = Line(records, 3, longer);
        Check("tennis records: as long as before is no record", records.News(again).Count == 0 && records.NewLongestRally(again) == 0, string.Join(", ", records.News(again)));

        records = new TennisRecords();
        records.AddMatch(Line(records, 1, Of("AAAABBBBAAAABBBBAAA")));
        string close = "ABABABABABABABABABAB" + "ABABABABABAB" + "BB";
        IReadOnlyList<string> news = records.News(Line(records, 2, Of(close)));
        Check("tennis records: the longest game", news.Count == 1 && news[0] == "New record: a game of 18:16", string.Join(", ", news));
        news = records.News(Line(records, 3, Of("BBBBBBBBBBB")));
        Check("tennis records: points in a row", news.Count == 1 && news[0] == "New record: 11 points in a row", string.Join(", ", news));
        Check("tennis records: no news from something else", records.News("m|1").Count == 0 && records.News(null).Count == 0);
    }

    private static void ForTheLog()
    {
        // A wins 2:1, with 11:7, 9:11 and 12:10.
        string points = "AAAAAAAAAABBBBBBBA" + "AAAAAAAAABBBBBBBBBBB" + "AAAAAAAAAABBBBBBBBBBAA";
        string turned = new(points.Select(c => c == 'A' ? 'B' : 'A').ToArray());
        var records = new TennisRecords();
        foreach (bool hasAWon in new[] { true, false })
        {
            foreach (bool isAnnA in new[] { true, false })
            {
                string a = isAnnA ? Ann : Ben, b = isAnnA ? Ben : Ann, winner = hasAWon ? a : b, loser = hasAWon ? b : a;
                string what = TennisRecords.LogWhat(Line(records, 1, Of(hasAWon ? points : turned, 3), a, b));
                var entry = new LogBook.Entry(1000, 1, Deed.Match, 12, what ?? "", "", new[] { b, a });
                string text = what != null && LogWords.IsScore(what) ? LogWords.Text(entry) : "";
                Check($"tennis records: the ship's log says that {winner} beat {loser}, playing as {(hasAWon ? "A" : "B")}",
                    text.Contains($"{winner} beat {loser}") && text.Contains("2:1 (11:7, 9:11, 12:10)"), $"{what}: {text}");
            }
        }
        string endless = string.Concat(Enumerable.Repeat("AB", 110)) + "AA";
        Check("tennis records: it can write down any match", LogWords.IsScore(TennisRecords.LogWhat(Line(records, 1, Of(endless)))), TennisRecords.LogWhat(Line(records, 1, Of(endless))));
        string close = string.Concat(Enumerable.Repeat("ABABABABABABABABABABAA" + "ABABABABABABABABABABBB", 3)) + "ABABABABABABABABABABAA";
        string longest = TennisRecords.LogWhat(Line(records, 1, Of(close, 7)));
        Check("tennis records: also one of seven close games", LogWords.IsScore(longest), longest);
        Check("tennis records: and nothing else", TennisRecords.LogWhat("m|x") == null && TennisRecords.LogWhat(null) == null);
    }

    private static void OtherThings()
    {
        TennisRecords records = TennisRecords.Read(Full(0, 1, out _).Write());
        Check("tennis records: the unfinished match, for both the same", records.Kept(Ann, Ben) == "1|abc|Ann|\"Ben\"\\|0,1|77|00ff00|r1,2,3|"
            && records.Kept(Ben, Ann) == records.Kept(Ann, Ben) && records.Kept(Ann, "Cem") == "another" && records.Kept(Ben, "Cem") == null);
        records.Keep(Ben, Ann, "newer");
        Check("tennis records: only the last one of a pair", TennisRecords.Read(records.Write()).Kept(Ann, Ben) == "newer");
        records.Keep(Ann, Ben, null);
        Check("tennis records: gone when it is finished", TennisRecords.Read(records.Write()).Kept(Ann, Ben) == null && records.Kept(Ann, "Cem") == "another");

        Check("tennis records: how the bat sits, for each hand", records.Grip("lighthouse", true) == "0.01 0.02 {x}" && records.Grip("lighthouse", false) == "right one"
            && records.Grip("oculus", true) == null);
        bool hasTimes = records.Times("oculus", out double buzz, out double sound, out double ahead);
        Check("tennis records: times, for each driver", hasTimes && buzz == 0.025 && sound == -0.04 && ahead == 0.01 && !records.Times("lighthouse", out _, out _, out _));
        records.KeepTimes("odd", double.NaN, 0, 0);
        Check("tennis records: times that make no sense are nothing", !records.Times("odd", out buzz, out _, out _) && buzz == 0 && !records.Times(null, out _, out _, out _));

        Check("tennis records: the best series", records.Best("machine Easy") == 17 && !records.KeepBest("machine Easy", 17) && records.KeepBest("machine Easy", 18)
            && records.Best("machine Easy") == 18 && records.Best("never") == 0);
        Check("tennis records: the longest warm-up, for both the same", records.Best(TennisRecords.WarmUpOf(Ben, Ann)) == 43);
    }

    private static void Limits()
    {
        var records = new TennisRecords();
        Referee r = Of("AAAAAAAAAAA");
        for (uint i = 1; i <= 3010; i++)
        {
            records.AddMatch(Line(records, i, r));
        }
        string text = records.Write();
        TennisRecords read = TennisRecords.Read(text);
        Check("tennis records: the file doesn't grow for ever, and the oldest go first", MatchesIn(read) == 3000 && read.Write() == text
            && text.Contains("m|000bc2|") && !text.Contains("m|00000a|") && text.Contains("m|00000b|"), $"{text.Length / 1024} KB");
    }
}
