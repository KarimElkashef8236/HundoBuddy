using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HundoBuddy.Tennis;

/// <summary>
/// One finished match, as a line of text and back. It holds who won each point, and the score is counted from that, so a
/// line can't say something that didn't happen.
/// </summary>
internal sealed class TennisResult
{
    private const int LastCount = 1 << 24, Parts = 12;

    private uint _id;
    private RefereePoints _points;

    /// <summary>How long the chain of the match was. It grows when the last point is taken back and played again.</summary>
    public int Count { get; private set; }

    public string NameA { get; private set; }
    public string NameB { get; private set; }
    public int LongestRally { get; private set; }
    public int FastestKmh { get; private set; }

    /// <summary>Most points in a row, over the end of a game, too.</summary>
    public int LongestRow { get; private set; }

    /// <summary>All of it as text.</summary>
    public string Line { get; private set; }

    public ScoreNow Score => _points.Score;

    /// <summary>As the ship's log cleans them: an entry there sorts the names, and we have to sort them in the same way.</summary>
    public static string Clean(string name) => WallBook.PlayerName(name);

    public string NameOf(Side side) => side == Side.A ? NameA : NameB;

    public bool IsSameMatch(TennisResult other) => _id == other._id && NameA == other.NameA && NameB == other.NameB;

    /// <summary>Null when nobody has won.</summary>
    public static string LineOf(uint matchId, int count, string nameA, string nameB, IReferee referee, long day, double worldSeconds)
    {
        if (referee == null || referee.Rules.Mode != PlayMode.Match || !referee.Score.IsOver)
        {
            return null;
        }
        var match = new Referee(referee.Rules);
        match.CopyFrom(referee);
        MatchRules rules = match.Rules;
        MatchFacts facts = match.Facts;
        var points = new StringBuilder();
        match.Points.Write(points);
        return string.Join("|", "m", matchId.ToString("x6", CultureInfo.InvariantCulture), Text(count), Text(day),
            Text(worldSeconds > 0 ? (long)worldSeconds : 0),
            $"{(int)rules.Serve}.{rules.BestOf}.{(rules.ChangeEnds ? 1 : 0)}.{(int)rules.First}",
            MailCodec.Pack(Clean(nameA)), MailCodec.Pack(Clean(nameB)), points.ToString(), Text(facts.LongestRally),
            $"{Text(facts.FastestKmh)}.{(int)facts.FastestBy}", $"{Text(facts.AcesA)}.{Text(facts.AcesB)}");
    }

    public static bool TryRead(string line, out TennisResult match)
    {
        match = null;
        string[] parts = (line ?? "").Split('|');
        if (parts.Length != Parts || parts[0] != "m" || !TryNumbers(parts[2], 1, LastCount, out int[] count)
            || !uint.TryParse(parts[1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint id)
            || !long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out _)
            || !long.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out _)
            || !TryNumbers(parts[5], 4, 7, out int[] rules) || rules[0] > (int)ServeRules.Strict || rules[1] % 2 == 0 || rules[2] > 1
            || (Side)rules[3] is not (Side.A or Side.B)
            || MailCodec.Unpack(parts[6]) is not string nameA || nameA != Clean(nameA)
            || MailCodec.Unpack(parts[7]) is not string nameB || nameB != Clean(nameB)
            || !TryNumbers(parts[9], 1, LastCount, out int[] longest) || !TryNumbers(parts[10], 2, LastCount, out int[] fastest)
            || !TryNumbers(parts[11], 2, LastCount, out _))
        {
            return false;
        }
        var points = new RefereePoints(default);
        var played = new MatchRules { Serve = (ServeRules)rules[0], BestOf = (byte)rules[1], ChangeEnds = rules[2] == 1, First = (Side)rules[3] };
        if (!points.TryRead(parts[8], played) || !points.Score.IsOver)
        {
            return false;
        }
        match = new TennisResult
        {
            _id = id, _points = points, Count = count[0], NameA = nameA, NameB = nameB, LongestRally = longest[0], FastestKmh = fastest[0],
            LongestRow = RowOf(points), Line = line,
        };
        return true;
    }

    /// <summary>How many points were played in the longest game.</summary>
    /// <param name="points">"17:15", the higher one first.</param>
    public int LongestGame(out string points)
    {
        int most = 0;
        points = "";
        for (int i = 0; i < _points.GameCount; i++)
        {
            _points.PointsOf(i, out int a, out int b);
            if (a + b > most)
            {
                most = a + b;
                points = $"{Math.Max(a, b)}:{Math.Min(a, b)}";
            }
        }
        return most;
    }

    /// <summary>"2-1-2-7.11-11.9-10.12": which of the two names won, in the order of the log, then the games, then the points.</summary>
    public string ForLog()
    {
        const int Highest = 99; // The log has room for two digits.
        bool isTurned = string.CompareOrdinal(NameA, NameB) > 0;
        ScoreNow score = Score;
        var text = new StringBuilder();
        text.Append(score.Winner == Side.A != isTurned ? 1 : 2);
        text.Append('-').Append(isTurned ? score.GamesB : score.GamesA).Append('-').Append(isTurned ? score.GamesA : score.GamesB);
        for (int i = 0; i < _points.GameCount; i++)
        {
            _points.PointsOf(i, out int a, out int b);
            text.Append('-').Append(Math.Min(Highest, isTurned ? b : a)).Append('.').Append(Math.Min(Highest, isTurned ? a : b));
        }
        return text.ToString();
    }

    private static int RowOf(RefereePoints points)
    {
        int row = 0, longest = 0;
        for (int i = 0; i < points.Count; i++)
        {
            row = i > 0 && points[i] == points[i - 1] ? row + 1 : 1;
            longest = Math.Max(longest, row);
        }
        return longest;
    }

    private static string Text(long number) => Math.Max(0, number).ToString(CultureInfo.InvariantCulture);

    /// <summary>"1.3.1": so many whole numbers, none of them higher than this.</summary>
    private static bool TryNumbers(string text, int count, int highest, out int[] numbers)
    {
        string[] parts = text.Split('.');
        numbers = new int[count];
        bool isGood = parts.Length == count;
        for (int i = 0; i < count && isGood; i++)
        {
            isGood = int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]) && numbers[i] <= highest;
        }
        return isGood;
    }
}
