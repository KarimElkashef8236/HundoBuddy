using System;
using System.Collections.Generic;

namespace HundoBuddy;

/// <summary>
/// The games won this evening, for each two players and for each player against the computer.
///
/// Won games only ever become more, so when two of you know different numbers, the higher one is right. That way it
/// doesn't matter who was away for a moment, and nobody has to keep the list.
/// </summary>
internal sealed class Evening
{
    private const int Computer = 256;

    private readonly Dictionary<int, byte> _won = new();

    private static int Number(Seat seat) => seat.Kind == SeatKind.Computer ? Computer : seat.Id;

    private static int Key(Seat winner, Seat loser) => Number(winner) * 512 + Number(loser);

    private byte Won(Seat winner, Seat loser) => _won.TryGetValue(Key(winner, loser), out byte won) ? won : (byte)0;

    /// <summary>Puts the score of these two into the game.</summary>
    public void Write(ref BoardState state)
    {
        bool two = state.First.Kind != SeatKind.Open && state.Second.Kind != SeatKind.Open;
        state.FirstWins = two ? Won(state.First, state.Second) : (byte)0;
        state.SecondWins = two ? Won(state.Second, state.First) : (byte)0;
    }

    /// <summary>Learns from a friend's game.</summary>
    public void Read(BoardState state)
    {
        if (state.First.Kind != SeatKind.Open && state.Second.Kind != SeatKind.Open)
        {
            Learn(state.First, state.Second, state.FirstWins);
            Learn(state.Second, state.First, state.SecondWins);
        }
    }

    public void Add(Seat winner, Seat loser) => _won[Key(winner, loser)] = (byte)Math.Min(BoardState.MostWins, Won(winner, loser) + 1);

    private void Learn(Seat winner, Seat loser, byte won)
    {
        if (won > Won(winner, loser))
        {
            _won[Key(winner, loser)] = won;
        }
    }

    public void Clear() => _won.Clear();
}

/// <summary>
/// The rules of a table: who sits where, whose turn it is, and what comes after a press. Pure code.
///
/// Every change gives a new state with the next version, for sending to the others. Where a function returns false,
/// that press means nothing now.
/// </summary>
internal static class BoardPlay
{
    public const int Nobody = -1, Draw = 2;

    /// <summary>The side that won (0 or 1), Draw, or Nobody while it goes on.</summary>
    public static int Winner(BoardState state)
    {
        switch (state.Game)
        {
            case BoardGame.Noughts:
                return Noughts.Line(state.FirstStones) != 0 ? 0 : Noughts.Line(state.SecondStones) != 0 ? 1
                    : Noughts.IsFull(state.AllStones) ? Draw : Nobody;
            case BoardGame.Four:
                return FourInARow.HasFour(state.FirstStones) ? 0 : FourInARow.HasFour(state.SecondStones) ? 1
                    : FourInARow.IsFull(state.AllStones) ? Draw : Nobody;
            case BoardGame.Signs:
                return state.FirstRounds >= Signs.Wins ? 0 : state.SecondRounds >= Signs.Wins ? 1 : Nobody;
            default:
                return Nobody;
        }
    }

    /// <summary>The places of the winning line, or 0.</summary>
    public static ulong Line(BoardState state) => state.Game switch
    {
        BoardGame.Noughts => Noughts.Line(state.FirstStones) | Noughts.Line(state.SecondStones),
        BoardGame.Four => FourInARow.Line(state.FirstStones) | FourInARow.Line(state.SecondStones),
        _ => 0,
    };

    /// <summary>The side whose turn it is, or Nobody. In rock, paper, scissors both show at once.</summary>
    public static int Turn(BoardState state) =>
        (state.Game == BoardGame.Noughts || state.Game == BoardGame.Four) && Winner(state) == Nobody
            ? (state.Starter + Stones.Count(state.AllStones)) % 2 : Nobody;

    /// <summary>
    /// The side this player would play, or Nobody. The one they have, or else one that is free. A side of somebody who
    /// left the session is free, too.
    /// </summary>
    public static int SideFor(BoardState state, byte me, Func<byte, bool> isHere)
    {
        int mine = state.SideOf(me), turn = Turn(state);
        return mine != Nobody ? mine : turn != Nobody && IsFree(state.SeatOf(turn), isHere) ? turn
            : IsFree(state.Second, isHere) ? 1 : IsFree(state.First, isHere) ? 0 : Nobody;
    }

    public static bool IsFree(Seat seat, Func<byte, bool> isHere) =>
        seat.Kind == SeatKind.Open || (seat.Kind == SeatKind.Player && !isHere(seat.Id));

    private static BoardState Next(BoardState state, byte me)
    {
        state.Version = (ushort)Math.Min(ushort.MaxValue, state.Version + 1); // No evening is that long.
        state.Author = me;
        return state;
    }

    // ---------- The board as such ----------

    /// <param name="turned">In eighths of a full turn, so that the board looks at whoever opens it.</param>
    public static BoardState Open(BoardState state, byte me, byte turned)
    {
        BoardState next = Next(state, me);
        next.Turned = turned;
        return Clean(next, BoardGame.Menu);
    }

    public static BoardState ToMenu(BoardState state, byte me) => Clean(Next(state, me), BoardGame.Menu);

    public static BoardState PutAway(BoardState state, byte me)
    {
        BoardState next = Clean(Next(state, me), BoardGame.Away);
        next.First = next.Second = Seat.Open;
        next.FirstWins = next.SecondWins = 0;
        return next;
    }

    private static BoardState Clean(BoardState state, BoardGame game)
    {
        state.Game = game;
        state.FirstStones = state.SecondStones = 0;
        state.Last = 0;
        state.FirstSign = state.SecondSign = HandSign.None;
        state.FirstRounds = state.SecondRounds = 0;
        return state;
    }

    /// <summary>Starts a game from the menu. Whoever chooses plays, and begins the first time.</summary>
    /// <param name="friendNear">Whether there is a friend at the table. Without one, the computer plays.</param>
    public static BoardState Choose(BoardState state, byte me, BoardGame game, bool friendNear, Func<byte, bool> isHere, Evening evening)
    {
        BoardState next = Clean(Next(state, me), game);
        bool again = next.First.Kind != SeatKind.Open;
        for (int side = 0; side < 2; side++)
        {
            if (IsFree(next.SeatOf(side), isHere))
            {
                next.SetSeat(side, Seat.Open);
            }
        }
        if (next.SideOf(me) == Nobody)
        {
            int side = next.First.Kind == SeatKind.Player && next.Second.Kind != SeatKind.Player ? 1 : 0;
            if (next.SeatOf(side).Kind != SeatKind.Player) // Otherwise two friends play, and you chose for them.
            {
                next.SetSeat(side, Seat.Of(me));
            }
        }
        int mine = next.SideOf(me);
        if (mine != Nobody && next.SeatOf(1 - mine).Kind != SeatKind.Player)
        {
            next.SetSeat(1 - mine, friendNear ? Seat.Open : Seat.Computer);
        }
        next.Starter = again ? (byte)(1 - state.Starter) : (byte)Math.Max(0, mine);
        evening.Write(ref next);
        return next;
    }

    /// <summary>The same game again. The other side begins. Whoever asks for it sits down, if a side is free.</summary>
    public static BoardState Again(BoardState state, byte me, Func<byte, bool> isHere, Evening evening)
    {
        BoardState next = Clean(Next(state, me), state.Game);
        next.Starter = (byte)(1 - state.Starter);
        int side = SideFor(state, me, isHere);
        if (side != Nobody)
        {
            next.SetSeat(side, Seat.Of(me));
        }
        evening.Write(ref next);
        return next;
    }

    /// <summary>Lets the computer play the other side, or gives that side back to a friend. A new game starts.</summary>
    public static bool TrySwitch(BoardState state, byte me, Func<byte, bool> isHere, Evening evening, out BoardState next)
    {
        next = Again(state, me, isHere, evening);
        int mine = next.SideOf(me);
        if (mine == Nobody || state.Game < BoardGame.Noughts)
        {
            return false;
        }
        next.SetSeat(1 - mine, IsComputersSide(state, me, isHere) ? Seat.Open : Seat.Computer);
        evening.Write(ref next);
        return true;
    }

    /// <summary>Whether the computer plays against this player now.</summary>
    public static bool IsComputersSide(BoardState state, byte me, Func<byte, bool> isHere)
    {
        int mine = SideFor(state, me, isHere);
        return mine != Nobody && state.SeatOf(1 - mine).Kind == SeatKind.Computer;
    }

    // ---------- Pieces ----------

    /// <summary>Puts a piece down for this player.</summary>
    /// <param name="place">The square, or the column.</param>
    public static bool TryMove(BoardState state, byte me, int place, Func<byte, bool> isHere, Evening evening, out BoardState next)
    {
        next = Next(state, me);
        int turn = Turn(state);
        if (turn == Nobody || SideFor(state, me, isHere) != turn || !CanPut(state, place))
        {
            return false;
        }
        if (!state.SeatOf(turn).Is(me))
        {
            next.SetSeat(turn, Seat.Of(me)); // Somebody sits down.
        }
        Put(ref next, turn, place);
        Finish(ref next, evening);
        return true;
    }

    /// <summary>The computer's piece. Only one game makes it: that of whoever plays against it.</summary>
    public static bool TryComputer(BoardState state, byte me, Random random, Evening evening, out BoardState next)
    {
        next = Next(state, me);
        int turn = Turn(state);
        if (turn == Nobody || state.SeatOf(turn).Kind != SeatKind.Computer || !state.SeatOf(1 - turn).Is(me))
        {
            return false;
        }
        ulong mine = turn == 0 ? state.FirstStones : state.SecondStones, theirs = turn == 0 ? state.SecondStones : state.FirstStones;
        Put(ref next, turn, state.Game == BoardGame.Noughts ? Noughts.Think(mine, theirs, random) : FourInARow.Think(mine, theirs, random));
        Finish(ref next, evening);
        return true;
    }

    public static bool CanPut(BoardState state, int place) =>
        state.Game == BoardGame.Noughts ? Noughts.CanPlace(state.AllStones, place)
        : state.Game == BoardGame.Four && FourInARow.CanDrop(state.AllStones, place);

    private static void Put(ref BoardState state, int side, int place)
    {
        int at = state.Game == BoardGame.Noughts ? place : FourInARow.Place(place, FourInARow.Height(state.AllStones, place));
        if (side == 0)
        {
            state.FirstStones |= 1UL << at;
        }
        else
        {
            state.SecondStones |= 1UL << at;
        }
        state.Last = (byte)place;
    }

    private static void Finish(ref BoardState state, Evening evening)
    {
        int winner = Winner(state);
        if (winner == 0 || winner == 1)
        {
            evening.Add(state.SeatOf(winner), state.SeatOf(1 - winner));
        }
        evening.Write(ref state);
    }

    // ---------- Rock, paper, scissors ----------

    /// <summary>
    /// The next round, once both have chosen. Every game works this out by itself from the same two signs, so nobody's
    /// sign is shown before the other one has arrived everywhere it matters. The author is 0, because it is the same
    /// for everyone.
    /// </summary>
    public static BoardState Reveal(BoardState state, Seat first, HandSign firstSign, Seat second, HandSign secondSign, Evening evening)
    {
        BoardState next = Next(state, 0);
        if (Winner(state) != Nobody)
        {
            next.FirstRounds = next.SecondRounds = 0; // The first round of a new match.
        }
        next.First = first;
        next.Second = second;
        next.FirstSign = firstSign;
        next.SecondSign = secondSign;
        int better = Signs.Compare(firstSign, secondSign);
        next.FirstRounds += (byte)(better > 0 ? 1 : 0);
        next.SecondRounds += (byte)(better < 0 ? 1 : 0);
        Finish(ref next, evening);
        return next;
    }
}

/// <summary>
/// What has been chosen for the next round of rock, paper, scissors. Nobody is told what it is before both are there.
/// The first sign for a round is final: a friend's game may already have used it.
/// </summary>
internal sealed class SignPicks
{
    private struct Pick
    {
        public int Stamp;
        public byte Player;
        public HandSign Sign;
    }

    private readonly Pick[] _picks = new Pick[2];

    /// <summary>False when it comes too late.</summary>
    public bool Add(int stamp, int side, byte player, HandSign sign)
    {
        if (stamp <= _picks[side].Stamp)
        {
            return false;
        }
        _picks[side] = new Pick { Stamp = stamp, Player = player, Sign = sign };
        return true;
    }

    /// <summary>What this side has chosen for the round after this version, or None.</summary>
    public HandSign For(int stamp, int side) => _picks[side].Stamp == stamp ? _picks[side].Sign : HandSign.None;

    public byte Player(int side) => _picks[side].Player;

    public bool Both(int stamp) => For(stamp, 0) != HandSign.None && For(stamp, 1) != HandSign.None;

    public void Clear() => _picks[0] = _picks[1] = default;
}

/// <summary>
/// Taking back a wrong tap. Only the one who made it can, and only until somebody else has moved. The computer's
/// answer doesn't count as that: it goes back in the box as well. A game that is over stays as it is.
/// </summary>
internal sealed class TakeBack
{
    private BoardState _before;
    private int _until;

    /// <summary>You put a piece down.</summary>
    public void Moved(BoardState before, BoardState after)
    {
        _before = before;
        _until = after.Stamp;
    }

    /// <summary>The computer answered your move.</summary>
    public void Answered(BoardState before, BoardState after)
    {
        if (_until == before.Stamp)
        {
            _until = after.Stamp;
        }
    }

    public bool CanUndo(BoardState state) => _until != 0 && state.Stamp == _until && BoardPlay.Winner(state) == BoardPlay.Nobody;

    public bool TryUndo(BoardState state, byte me, out BoardState next)
    {
        next = _before;
        if (!CanUndo(state))
        {
            return false;
        }
        next.Version = (ushort)(state.Version + 1);
        next.Author = me;
        _until = 0;
        return true;
    }

    public void Clear() => _until = 0;
}
