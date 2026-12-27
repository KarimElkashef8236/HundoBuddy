using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What a button beside the board does.</summary>
internal enum BoardButton { None, Noughts, Four, Signs, PutAway, Again, Undo, Switch, OtherGames, Rock, Paper, Scissors }

/// <summary>
/// Where everything lies on a table, in millimetres. Pure sums.
///
/// The board lies or stands in the middle. Each of you has a panel of your own in front of you, which only your own
/// game draws, so the words are always the right way round for whoever reads them.
/// </summary>
internal static class BoardLayout
{
    /// <summary>A button on the panel: its middle and its size.</summary>
    internal readonly struct Spot
    {
        public readonly BoardButton Button;
        public readonly float X, Y, Width, Height;

        public Spot(BoardButton button, float x, float y, float width, float height)
        {
            Button = button;
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public bool Contains(float x, float y) => Math.Abs(x - X) <= Width / 2f && Math.Abs(y - Y) <= Height / 2f;
    }

    public const float Square = 100f;                    // Noughts and crosses, as wide as a fist.
    public const float Pitch = 56f, RackFoot = 24f;      // Four in a row. The lowest row begins this far above the table.
    private const float AboveRack = 70f;                 // You can also press into the air above a column.
    public const float PanelWidth = 372f, PanelHeight = 214f;
    private const float Words = 58f, Gap = 8f, Low = 46f;
    private const float High = PanelHeight - Words - Low - 3f * Gap;

    /// <summary>The square at this place of the board that lies on the table, or -1. The middle is 0, 0.</summary>
    public static int SquareAt(float x, float y)
    {
        int column = (int)Math.Floor(x / Square + 1.5f), row = (int)Math.Floor(1.5f - y / Square);
        return column >= 0 && column < 3 && row >= 0 && row < 3 ? row * 3 + column : -1;
    }

    public static Vector2 SquareMiddle(int square) => new((square % 3 - 1) * Square, (1 - square / 3) * Square);

    /// <summary>The column at this place of the rack, or -1. x is 0 in the middle, y is 0 on the table.</summary>
    public static int ColumnAt(float x, float y)
    {
        int column = (int)Math.Floor(x / Pitch + FourInARow.Columns / 2f);
        return column >= 0 && column < FourInARow.Columns && y >= 0f && y <= RackFoot + FourInARow.Rows * Pitch + AboveRack ? column : -1;
    }

    /// <param name="row">Rows is the place above the rack, where a piece begins to fall.</param>
    public static Vector2 HoleMiddle(int column, float row) =>
        new((column - (FourInARow.Columns - 1) / 2f) * Pitch, RackFoot + (row + 0.5f) * Pitch);

    /// <summary>Where the words are on the panel, whose middle is 0, 0.</summary>
    public static Spot WordsSpot => new(BoardButton.None, 0f, (PanelHeight - Words) / 2f - Gap / 2f, PanelWidth - 2f * Gap, Words);

    private static readonly BoardButton[] Games = { BoardButton.Noughts, BoardButton.Four, BoardButton.Signs };
    private static readonly BoardButton[] Hands = { BoardButton.Rock, BoardButton.Paper, BoardButton.Scissors };
    private static readonly BoardButton[] Away = { BoardButton.PutAway };
    private static readonly BoardButton[] InGame = { BoardButton.Again, BoardButton.Undo, BoardButton.Switch, BoardButton.OtherGames };
    private static readonly BoardButton[] InMatch = { BoardButton.Again, BoardButton.Switch, BoardButton.OtherGames };

    /// <summary>The buttons of the panel for this game.</summary>
    public static List<Spot> Buttons(BoardGame game)
    {
        var spots = new List<Spot>();
        switch (game)
        {
            case BoardGame.Menu:
                Row(spots, Games, high: true);
                Row(spots, Away, high: false);
                break;
            case BoardGame.Noughts:
            case BoardGame.Four:
                Row(spots, InGame, high: false);
                break;
            case BoardGame.Signs:
                Row(spots, Hands, high: true);
                Row(spots, InMatch, high: false);
                break;
        }
        return spots;
    }

    private static void Row(List<Spot> into, BoardButton[] buttons, bool high)
    {
        float width = (PanelWidth - Gap * (buttons.Length + 1)) / buttons.Length, height = high ? High : Low;
        float y = -PanelHeight / 2f + Gap + Low / 2f + (high ? Low / 2f + Gap + High / 2f : 0f);
        for (int i = 0; i < buttons.Length; i++)
        {
            into.Add(new Spot(buttons[i], -PanelWidth / 2f + Gap + width / 2f + i * (width + Gap), y, width, height));
        }
    }

    public static BoardButton ButtonAt(List<Spot> buttons, float x, float y)
    {
        foreach (Spot spot in buttons)
        {
            if (spot.Contains(x, y))
            {
                return spot.Button;
            }
        }
        return BoardButton.None;
    }

    /// <summary>How far a piece is still above its place. It falls, hops once, and lies still.</summary>
    /// <param name="from">Millimetres above its place at the start.</param>
    public static float Fall(float seconds, float from)
    {
        const float pull = 5000f, hop = 0.3f; // Half of real gravity, so that you can follow it.
        float lands = Mathf.Sqrt(2f * from / pull);
        if (seconds < lands)
        {
            return from - 0.5f * pull * seconds * seconds;
        }
        float since = seconds - lands;
        return Math.Max(0f, hop * pull * lands * since - 0.5f * pull * since * since);
    }

    /// <summary>
    /// In which eighth of a circle something is, seen from the middle of the table, with 0 at the board's own front.
    /// Stays with the last answer until it is well into the next eighth, so that the panel doesn't jump to and fro.
    /// </summary>
    /// <param name="degrees">The angle around the table.</param>
    /// <param name="step">45 for a round table, 180 for one that has only two long sides.</param>
    public static int Facing(float degrees, int last, float step)
    {
        if (last >= 0 && Math.Abs(Mathf.DeltaAngle(degrees, last * 45f)) < step * 0.65f)
        {
            return last;
        }
        return ((int)Math.Round(degrees / step) * (int)(step / 45f) % 8 + 8) % 8;
    }
}

/// <summary>The words on the panel. Pure code.</summary>
internal static class BoardWords
{
    /// <summary>What is going on, for this player.</summary>
    /// <param name="picked">In rock, paper, scissors: the sides that have already chosen.</param>
    public static string Status(BoardState state, byte me, Func<byte, bool> isHere, Func<byte, string> name, bool[] picked)
    {
        if (state.Game == BoardGame.Menu)
        {
            return "What do you want to play?";
        }
        int mine = BoardPlay.SideFor(state, me, isHere), winner = BoardPlay.Winner(state);
        if (state.Game == BoardGame.Signs)
        {
            return Round(state, mine, winner, isHere, name, picked);
        }
        if (winner != BoardPlay.Nobody)
        {
            return winner == BoardPlay.Draw ? "A draw" : Wins(state, winner, mine, name) + "!";
        }
        int turn = BoardPlay.Turn(state);
        Seat next = state.SeatOf(turn);
        if (turn == mine)
        {
            return next.Is(me) ? "Your turn" : "Your turn. Sit down with a first move";
        }
        if (next.Kind == SeatKind.Computer)
        {
            return BoardPlay.IsFree(state.SeatOf(1 - turn), isHere) ? "Press New game to play" : "The computer is thinking";
        }
        return next.Kind == SeatKind.Open ? "Waiting for a friend's first move"
            : isHere(next.Id) ? name(next.Id) + "'s turn" : name(next.Id) + " has left";
    }

    private static string Round(BoardState state, int mine, int winner, Func<byte, bool> isHere, Func<byte, string> name, bool[] picked)
    {
        if (mine != BoardPlay.Nobody && picked[mine])
        {
            Seat other = state.SeatOf(1 - mine);
            return other.Kind == SeatKind.Player && isHere(other.Id) ? "Waiting for " + name(other.Id) : "Waiting for a friend";
        }
        if (winner != BoardPlay.Nobody)
        {
            return Wins(state, winner, mine, name) + " the match!";
        }
        if (state.FirstSign != HandSign.None)
        {
            int better = Signs.Compare(state.FirstSign, state.SecondSign);
            return better == 0 ? "The same. Once more" : Wins(state, better > 0 ? 0 : 1, mine, name) + " the round";
        }
        return mine == BoardPlay.Nobody ? "Two friends are playing" : "Choose one. Three rounds win";
    }

    private static string Wins(BoardState state, int side, int mine, Func<byte, string> name)
    {
        Seat seat = state.SeatOf(side);
        return side == mine ? "You win" : seat.Kind == SeatKind.Computer ? "The computer wins" : name(seat.Id) + " wins";
    }

    /// <summary>
    /// Before your very first move, instead of the score: that your hand can take a piece. "" at any other time.
    /// </summary>
    public static string Hint(BoardState state, byte me, Func<byte, bool> isHere)
    {
        int turn = BoardPlay.Turn(state);
        bool first = turn != BoardPlay.Nobody && (turn == 0 ? state.FirstStones : state.SecondStones) == 0 && state.FirstWins + state.SecondWins == 0;
        if (!first || BoardPlay.SideFor(state, me, isHere) != turn)
        {
            return "";
        }
        return $"Take a {(state.Game == BoardGame.Four ? "disc" : turn == 0 ? "cross" : "ring")} from your tray";
    }

    /// <summary>"You 2 : 1 Ann", with this player first.</summary>
    public static string Score(BoardState state, byte me, Func<byte, string> name)
    {
        if (state.Game < BoardGame.Noughts || state.First.Kind == SeatKind.Open || state.Second.Kind == SeatKind.Open)
        {
            return "";
        }
        int left = state.Second.Is(me) ? 1 : 0;
        string Who(Seat seat) => seat.Kind == SeatKind.Computer ? "Computer" : seat.Is(me) ? "You" : name(seat.Id);
        int Won(int side) => side == 0 ? state.FirstWins : state.SecondWins;
        return $"{Who(state.SeatOf(left))} {Won(left)} : {Won(1 - left)} {Who(state.SeatOf(1 - left))}";
    }

    public static string Label(BoardButton button, bool computerPlays) => button switch
    {
        BoardButton.Noughts => "Noughts and crosses",
        BoardButton.Four => "Four in a row",
        BoardButton.Signs => "Rock, paper, scissors",
        BoardButton.PutAway => "Put it away",
        BoardButton.Again => "New game",
        BoardButton.Undo => "Take back",
        BoardButton.Switch => computerPlays ? "Play a friend" : "Play the computer",
        BoardButton.OtherGames => "Other games",
        BoardButton.Rock => "Rock",
        BoardButton.Paper => "Paper",
        BoardButton.Scissors => "Scissors",
        _ => "",
    };
}
