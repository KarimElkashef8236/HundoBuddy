using System;

namespace HundoBuddy;

/// <summary>
/// What the two games with pieces have in common. The pieces of a side are bits of a number, one for each place, so
/// that a whole game fits into a message and the computer can look ahead quickly.
/// </summary>
internal static class Stones
{
    public static int Count(ulong stones)
    {
        int count = 0;
        for (; stones != 0; stones &= stones - 1)
        {
            count++;
        }
        return count;
    }

    public static bool Has(ulong stones, int place) => (stones & (1UL << place)) != 0;
}

/// <summary>Noughts and crosses. The nine squares are numbered from the top left, row by row. Pure code.</summary>
internal static class Noughts
{
    public const int Squares = 9;
    private const ulong All = (1UL << Squares) - 1;

    private static readonly ulong[] Lines = { 7, 7 << 3, 7 << 6, 73, 73 << 1, 73 << 2, 273, 84 };

    public static bool CanPlace(ulong all, int square) => square >= 0 && square < Squares && !Stones.Has(all, square);

    public static bool IsFull(ulong all) => (all & All) == All;

    /// <summary>The squares of every finished line, or 0. One move can finish two at once.</summary>
    public static ulong Line(ulong stones)
    {
        ulong found = 0;
        foreach (ulong line in Lines)
        {
            if ((stones & line) == line)
            {
                found |= line;
            }
        }
        return found;
    }

    /// <summary>
    /// The computer's move. It never misses three in a row, its own or yours, and otherwise likes the middle and the
    /// corners. It doesn't look further ahead than that, so two threats at once beat it.
    /// </summary>
    /// <returns>The square, or -1 when the board is full.</returns>
    public static int Think(ulong mine, ulong theirs, Random random)
    {
        ulong all = mine | theirs;
        int winning = Finishing(mine, all), saving = Finishing(theirs, all);
        if (winning >= 0 || saving >= 0)
        {
            return winning >= 0 ? winning : saving;
        }
        int best = -1, most = -1;
        for (int square = 0; square < Squares; square++)
        {
            if (!CanPlace(all, square))
            {
                continue;
            }
            int worth = (square == 4 ? 14 : square % 2 == 0 ? 10 : 6) + random.Next(8);
            if (worth > most)
            {
                most = worth;
                best = square;
            }
        }
        return best;
    }

    private static int Finishing(ulong stones, ulong all)
    {
        for (int square = 0; square < Squares; square++)
        {
            if (CanPlace(all, square) && Line(stones | (1UL << square)) != 0)
            {
                return square;
            }
        }
        return -1;
    }
}

/// <summary>
/// Four in a row: seven columns, six rows, and pieces fall to the bottom. Pure code.
///
/// Place = column * 7 + row, with row 0 at the bottom. The seventh place of a column always stays empty, so that a line
/// can't run out of the top of one column and into the bottom of the next.
/// </summary>
internal static class FourInARow
{
    public const int Columns = 7, Rows = 6, Stride = 7;
    private const int LookAhead = 4; // Moves, with the computer's own as the first.
    private const int Won = 10000, Best = 2 * Won;

    private static readonly int[] MiddleFirst = { 3, 2, 4, 1, 5, 0, 6 };
    private static readonly int[] Steps = { 1, Stride - 1, Stride, Stride + 1 }; // Up, down to the right, right, up to the right.

    public static int Place(int column, int row) => column * Stride + row;

    /// <summary>How many pieces lie in a column.</summary>
    public static int Height(ulong all, int column)
    {
        int row = 0;
        while (row < Rows && Stones.Has(all, Place(column, row)))
        {
            row++;
        }
        return row;
    }

    public static bool CanDrop(ulong all, int column) => column >= 0 && column < Columns && !Stones.Has(all, Place(column, Rows - 1));

    public static bool IsFull(ulong all)
    {
        for (int column = 0; column < Columns; column++)
        {
            if (CanDrop(all, column))
            {
                return false;
            }
        }
        return true;
    }

    public static bool HasFour(ulong stones)
    {
        foreach (int step in Steps)
        {
            ulong pairs = stones & (stones >> step);
            if ((pairs & (pairs >> (2 * step))) != 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Every place that belongs to a line of four or more, or 0.</summary>
    public static ulong Line(ulong stones)
    {
        ulong found = 0;
        foreach (int step in Steps)
        {
            ulong starts = stones & (stones >> step) & (stones >> (2 * step)) & (stones >> (3 * step));
            found |= starts | (starts << step) | (starts << (2 * step)) | (starts << (3 * step));
        }
        return found;
    }

    /// <summary>
    /// The computer's move. It sees everything that happens within its next two moves and yours, and beyond that likes
    /// the middle. So it can be beaten, but only with a plan.
    /// </summary>
    /// <returns>The column, or -1 when the board is full.</returns>
    public static int Think(ulong mine, ulong theirs, Random random)
    {
        ulong all = mine | theirs;
        int best = -1, most = int.MinValue;
        foreach (int column in MiddleFirst)
        {
            if (!CanDrop(all, column))
            {
                continue;
            }
            // Among moves that are worth the same, not always the same one.
            int worth = -Outlook(theirs, mine | Dropped(all, column), LookAhead - 1, -Best, Best) * 4 + random.Next(4);
            if (worth > most)
            {
                most = worth;
                best = column;
            }
        }
        return best;
    }

    private static ulong Dropped(ulong all, int column) => 1UL << Place(column, Height(all, column));

    /// <summary>
    /// How good things look for whoever moves next, when both sides play as well as this can see. Stops early at
    /// anything outside of what the caller could still use.
    /// </summary>
    private static int Outlook(ulong mine, ulong theirs, int moves, int least, int most)
    {
        if (HasFour(theirs))
        {
            return -Won - moves; // The later the better.
        }
        if (moves == 0)
        {
            return Liking(mine) - Liking(theirs);
        }
        ulong all = mine | theirs;
        bool full = true;
        foreach (int column in MiddleFirst)
        {
            if (!CanDrop(all, column))
            {
                continue;
            }
            full = false;
            least = Math.Max(least, -Outlook(theirs, mine | Dropped(all, column), moves - 1, -most, -least));
            if (least >= most)
            {
                break;
            }
        }
        return full ? 0 : least;
    }

    /// <summary>Pieces near the middle belong to more lines.</summary>
    private static int Liking(ulong stones)
    {
        int liking = 0;
        for (int column = 0; column < Columns; column++)
        {
            liking += (3 - Math.Abs(column - 3)) * Stones.Count((stones >> (column * Stride)) & 0x3F);
        }
        return liking;
    }
}

/// <summary>Rock, paper, scissors.</summary>
internal enum HandSign : byte { None, Rock, Paper, Scissors }

internal static class Signs
{
    /// <summary>Rounds for a match.</summary>
    public const int Wins = 3;

    /// <summary>Above 0 when the first one wins, below 0 when the second one does, 0 for a draw.</summary>
    public static int Compare(HandSign first, HandSign second)
    {
        if (first == second || first == HandSign.None || second == HandSign.None)
        {
            return 0;
        }
        return ((int)first - (int)second + 3) % 3 == 1 ? 1 : -1;
    }

    public static HandSign Any(Random random) => (HandSign)(1 + random.Next(3));

    public static string Name(HandSign sign) => sign switch
    {
        HandSign.Rock => "Rock",
        HandSign.Paper => "Paper",
        HandSign.Scissors => "Scissors",
        _ => "",
    };
}
