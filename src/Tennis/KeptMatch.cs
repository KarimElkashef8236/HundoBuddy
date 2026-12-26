using System.Globalization;

namespace HundoBuddy.Tennis;

/// <summary>
/// A match that two players haven't finished, as one line of text: the match's own sheet, and beside it what the table
/// has to know before there is a match. Who stood where is known by the names, because next time they may take the bats
/// the other way round. No game objects.
/// </summary>
internal struct KeptMatch
{
    private const int Parts = 13;

    public uint Id;
    public string NameA, NameB, Sheet;
    public MatchRules Rules;
    public int GamesA, GamesB, A, B;

    /// <summary>Nothing to go on with. Its result just wasn't written down yet.</summary>
    public bool IsOver;

    /// <summary>Where this player stood. None: it was somebody else's match.</summary>
    public Side EndOf(string name) => name == NameA ? Side.A : name == NameB ? Side.B : Side.None;

    /// <summary>"1-0, 5:7", with this player's points first.</summary>
    public string ScoreFor(string name) => EndOf(name) == Side.B ? $"{GamesB}-{GamesA}, {B}:{A}" : $"{GamesA}-{GamesB}, {A}:{B}";

    /// <summary>
    /// Takes up a match that was kept, on both PCs. Both send what they have, and the longer one counts, so it doesn't
    /// matter who lost the last rally. Somebody whose file has gone waits for the friend's all the same. Otherwise he would
    /// be at 0:0 until it comes, and whatever he decides there, such as a pause, would be lost.
    /// </summary>
    /// <param name="line">What my file has for us two, or null. It can be another match than this one.</param>
    public static void GoOn(TennisMatch match, string line) =>
        match.GoOnFrom(TryRead(line, out KeptMatch kept) && kept.Id == match.MatchId ? kept.Sheet : null);

    /// <summary>
    /// For the records, when it was over and the game ended before its result was written down. Null when nobody has won.
    /// </summary>
    public string ResultLine(long day, double worldSeconds)
    {
        var match = new TennisMatch(Id, 0, Side.A, Rules, HelpLevel.Off, BatKind.AllRound, new DirectLink(() => null, () => 0));
        return match.GoOnFrom(Sheet) ? TennisResult.LineOf(Id, match.Count, NameA, NameB, match.Truth, day, worldSeconds) : null;
    }

    public override string ToString() => string.Join("|", Id.ToString("x6", CultureInfo.InvariantCulture), IsOver ? "1" : "0",
        MailCodec.Pack(NameA), MailCodec.Pack(NameB), Text((int)Rules.Serve), Text(Rules.BestOf), Rules.ChangeEnds ? "1" : "0",
        Text((int)Rules.First), Text(GamesA), Text(GamesB), Text(A), Text(B), MailCodec.Pack(Sheet));

    /// <summary>False for anything that isn't one. The file may have been edited or cut off.</summary>
    public static bool TryRead(string line, out KeptMatch kept)
    {
        kept = default;
        string[] parts = (line ?? "").Split('|');
        if (parts.Length != Parts || !uint.TryParse(parts[0], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint id) || id == 0
            || !TryNumber(parts[1], 1, out int over) || MailCodec.Unpack(parts[2]) is not string nameA || MailCodec.Unpack(parts[3]) is not string nameB
            || !TryNumber(parts[4], (int)ServeRules.Strict, out int serve) || !TryNumber(parts[5], 7, out int bestOf) || bestOf % 2 == 0
            || !TryNumber(parts[6], 1, out int changes) || !TryNumber(parts[7], 2, out int first) || first == 0
            || !TryNumber(parts[8], 9, out int gamesA) || !TryNumber(parts[9], 9, out int gamesB) || !TryNumber(parts[10], 999, out int a)
            || !TryNumber(parts[11], 999, out int b) || MailCodec.Unpack(parts[12]) is not string sheet)
        {
            return false;
        }
        kept = new KeptMatch
        {
            Id = id, IsOver = over == 1, NameA = nameA, NameB = nameB, Sheet = sheet, GamesA = gamesA, GamesB = gamesB, A = a, B = b,
            Rules = new MatchRules { Serve = (ServeRules)serve, BestOf = (byte)bestOf, ChangeEnds = changes == 1, First = (Side)first },
        };
        return true;
    }

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static bool TryNumber(string text, int most, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number <= most;
}
