using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// What is written down of a match between you two, and when.
///
/// The ship's log can't take anything back. But as long as a finished match is on the board, its last point can still be
/// corrected, after an hour as well as after a second, and then the match goes on. So its result is written when the match
/// is put away, and not before. Until then it is kept like one that isn't finished, so a crash costs nothing. No game
/// objects.
/// </summary>
internal sealed class MatchKeeper
{
    private const int WorthLogging = 20; // Strokes.

    private readonly Func<TennisRecords> _book;
    private readonly Action<string[], string, int> _logMatch;
    private readonly Action<string[], int> _logRally;

    /// <param name="logMatch">For the ship's log: names, score, and the longest rally.</param>
    /// <param name="logRally">For the ship's log: a rally that was longer than ever before.</param>
    public MatchKeeper(Func<TennisRecords> book, Action<string[], string, int> logMatch, Action<string[], int> logRally)
    {
        _book = book;
        _logMatch = logMatch;
        _logRally = logRally;
    }

    /// <summary>After every decision, on both PCs, so a crash costs one rally at most.</summary>
    /// <returns>Whether something in the book has changed.</returns>
    public bool Keep(TennisMatch match, string nameA, string nameB)
    {
        IReferee truth = match.Truth;
        ScoreNow score = truth.Score;
        if (score.A + score.B + score.GamesA + score.GamesB == 0)
        {
            // Nothing to lose yet. But the first point may have been kept and then taken back.
            bool isKept = IsKept(match, nameA, nameB);
            if (isKept)
            {
                _book().Keep(nameA, nameB, null);
            }
            return isKept;
        }
        var kept = new KeptMatch
        {
            Id = match.MatchId, NameA = nameA, NameB = nameB, Rules = truth.Rules, IsOver = score.IsOver,
            GamesA = score.GamesA, GamesB = score.GamesB, A = score.A, B = score.B, Sheet = match.ToSheet(),
        };
        _book().Keep(nameA, nameB, kept.ToString());
        return true;
    }

    /// <summary>
    /// Whether this very match can be gone on with another day. Without a point there is nothing to keep, and the one in
    /// the book may be an older one.
    /// </summary>
    public bool IsKept(TennisMatch match, string nameA, string nameB) =>
        KeptMatch.TryRead(_book().Kept(nameA, nameB), out KeptMatch kept) && kept.Id == match.MatchId;

    /// <summary>Nobody can correct anything any more. A finished match is written down, any other is kept for another day.</summary>
    /// <returns>Whether something in the book has changed.</returns>
    public bool PutAway(TennisMatch match, string nameA, string nameB, long day, double worldSeconds)
    {
        TennisRecords book = _book();
        string line = LineOf(match, nameA, nameB, day, worldSeconds);
        if (line == null)
        {
            return Keep(match, nameA, nameB);
        }
        book.Keep(nameA, nameB, null);
        // Somebody may have left when it was over, and the friend, who never heard of the last point, goes on with it another
        // time. Then it ends once more. The book takes the new end, but the ship's log would have the match twice.
        bool isLogged = book.HasMatch(line);
        if (book.AddMatch(line) && !isLogged)
        {
            string[] names = { nameA, nameB };
            _logMatch(names, TennisRecords.LogWhat(line), match.Truth.Facts.LongestRally);
            int longest = book.NewLongestRally(line);
            if (longest >= WorthLogging)
            {
                _logRally(names, longest);
            }
        }
        return true;
    }

    /// <summary>
    /// This one was over, but the game ended before it was put away. The friend's PC has written it down when we had gone,
    /// also in the ship's log.
    /// </summary>
    public void PutAwayLate(in KeptMatch kept, long day, double worldSeconds)
    {
        if (kept.ResultLine(day, worldSeconds) is string line)
        {
            _book().AddMatch(line);
        }
        _book().Keep(kept.NameA, kept.NameB, null);
    }

    /// <summary>Null when nobody has won.</summary>
    public string LineOf(TennisMatch match, string nameA, string nameB, long day, double worldSeconds) =>
        _book().MatchLine(match.MatchId, match.Count, nameA, nameB, match.Truth, day, worldSeconds);
}
