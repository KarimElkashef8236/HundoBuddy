namespace HundoBuddy.Pool;

/// <summary>
/// What the referee says, as numbers that are sent and never change (rules.md 7). The fouls are 1 to 29, in the order in
/// which they are named. Gaps are for later.
/// </summary>
internal static class PoolCodes
{
    public const byte Scratch = 1, CueBallOff = 2, WrongBall = 3, NothingHit = 4, NoRail = 5, BallOff = 6, BehindLine = 7, Jumped = 8, DoubleHit = 9,
        Push = 10, Touched = 11, Moved = 12, TheirBall = 13, Late = 14, WrongPot = 15, TwoBalls = 16, RedTwice = 17, BehindFreeBall = 18,
        BehindColour = 19, AgreedFoul = 21, LastFoul = 29;

    public const byte WeakBreak = 30, WeakBreakMinusTwo = 31, EightOnBreak = 32, BlackOnBreak = 33, EightEarly = 34, EightWithFoul = 35,
        EightWrongPocket = 36, EightOff = 37, BlackEarly = 38, BlackWithFoul = 39, TwoFouls = 40, ThreeFouls = 41, FoulAndMiss = 42,
        Warning = 43, ThreeMisses = 44, FreeBall = 45, FreeShot = 46, TouchingBall = 47, TheirPot = 48, Potted = 50, Missed = 51,
        NotCalled = 52, Safety = 53, PushOut = 54, Solids = 55, Stripes = 56, OnLastBall = 57, Spotted = 58, FourteenBalls = 59,
        FifteenBalls = 60, BlackAgain = 61, Draw = 63, LifeLost = 64, LifeWon = 65, TimeSet = 66,
        PushHint = 67, DoubleHint = 68, WarningAnywhere = 69;

    public const byte RackWon = 70, MatchWon = 71, GivenUp = 72, Stalemate = 73, Corrected = 80, NotNow = 81, NeedsYes = 82, NothingToChange = 83;

    /// <summary>For the board. The two hints are for a match in which a second touch of the tip is no foul.</summary>
    public static string Words(byte code) => code switch
    {
        Scratch => "Cue ball potted",
        CueBallOff => "Cue ball off the table",
        WrongBall => "Wrong ball first",
        NothingHit => "No ball hit",
        NoRail => "No cushion after the hit",
        BallOff => "Ball off the table",
        BehindLine => "First ball was behind the line",
        Jumped => "Jumped over a ball",
        DoubleHit => "Double hit",
        Push => "Pushed, not struck",
        Touched => "Touched a ball",
        Moved => "Play away from the touching ball",
        TheirBall => "Friend's ball potted",
        Late => "Out of time",
        WrongPot => "Wrong ball potted",
        TwoBalls => "Two balls at once",
        RedTwice => "Red after red",
        BehindFreeBall => "Snookered behind the free ball",
        BehindColour => "Snookered behind the colour",
        AgreedFoul => "Foul, as you both agreed",
        WeakBreak => "Weak break",
        WeakBreakMinusTwo => "Weak break, minus 2",
        EightOnBreak => "8 potted on the break",
        BlackOnBreak => "Black on the break, rack again",
        EightEarly => "8 potted too early",
        EightWithFoul => "8 potted with a foul",
        EightWrongPocket => "8 in a pocket that wasn't called",
        EightOff => "8 off the table",
        BlackEarly => "Black potted too early",
        BlackWithFoul => "Black potted with a foul",
        TwoFouls => "On two fouls",
        ThreeFouls => "Three fouls in a row",
        FoulAndMiss => "Foul and a miss",
        Warning => "One more miss loses the frame",
        ThreeMisses => "Third miss, frame lost",
        FreeBall => "Free ball",
        FreeShot => "Free shot",
        TouchingBall => "Touching ball",
        TheirPot => "Only your friend's ball fell",
        Potted => "Potted",
        Missed => "Missed",
        NotCalled => "Not called, turn over",
        Safety => "Safety",
        PushOut => "Push out: play or pass",
        Solids => "Solids",
        Stripes => "Stripes",
        OnLastBall => "On the last ball",
        Spotted => "Back on its spot",
        FourteenBalls => "14 new balls",
        FifteenBalls => "15 new balls",
        BlackAgain => "Level! Black again",
        Draw => "Draw",
        LifeLost => "Lost a life",
        LifeWon => "Extra life",
        TimeSet => "Time set",
        PushHint => "That was a push",
        DoubleHint => "The tip touched it twice",
        WarningAnywhere => "One more miss: cue ball anywhere",
        RackWon => "Wins the rack",
        MatchWon => "Wins the match",
        GivenUp => "Conceded",
        Stalemate => "Stalemate, rack again",
        Corrected => "Corrected",
        NotNow => "Not now",
        NeedsYes => "Your friend has to agree",
        NothingToChange => "Nothing to change",
        _ => "",
    };

    /// <summary>The same in the words of one game: blackball has reds and yellows.</summary>
    public static string Words(byte code, PoolGame game) => game != PoolGame.Blackball ? Words(code)
        : code == Solids ? "Reds" : code == Stripes ? "Yellows" : Words(code);

    public static bool IsFoul(byte code) => code >= Scratch && code <= LastFoul;
}
