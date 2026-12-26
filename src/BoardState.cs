using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What lies on a table. The numbers are part of what is sent.</summary>
internal enum BoardGame : byte { Away, Menu, Noughts, Four, Signs }

internal enum SeatKind : byte { Open, Player, Computer }

/// <summary>One side of a game: whoever plays it.</summary>
internal readonly struct Seat : IEquatable<Seat>
{
    public static readonly Seat Open = default, Computer = new(SeatKind.Computer, 0);

    public readonly SeatKind Kind;
    /// <summary>The end of the player's number in Nitrox. That is enough to tell the players of one game apart.</summary>
    public readonly byte Id;

    public Seat(SeatKind kind, byte id)
    {
        Kind = kind;
        Id = id;
    }

    public static Seat Of(byte player) => new(SeatKind.Player, player);

    public bool Is(byte player) => Kind == SeatKind.Player && Id == player;

    public bool Equals(Seat other) => Kind == other.Kind && Id == other.Id;
}

/// <summary>
/// Everything about the game on one table, small enough for a single message.
///
/// Whoever changes something sends all of it, with a version that is one higher. If two of you change something at the
/// same moment, both versions are the same, and then the player's number decides. So every game picks the same one,
/// no matter in which order the messages come in, and what a friend missed is made up for by the next message.
/// </summary>
internal struct BoardState
{
    /// <summary>The highest number of won games that fits into a message.</summary>
    public const int MostWins = 127;

    public ushort Version;
    /// <summary>Who made this version. 0 when every game works it out by itself, see BoardPlay.Reveal.</summary>
    public byte Author;
    public BoardGame Game;
    /// <summary>Which way the board looks, in eighths of a full turn.</summary>
    public byte Turned;
    public Seat First, Second;
    /// <summary>The side that begins: 0 or 1.</summary>
    public byte Starter;
    public ulong FirstStones, SecondStones;
    /// <summary>Where the last piece was put: a square, or a column. Only right while there are pieces.</summary>
    public byte Last;
    /// <summary>What both showed in the last round of rock, paper, scissors.</summary>
    public HandSign FirstSign, SecondSign;
    /// <summary>Rounds of this match.</summary>
    public byte FirstRounds, SecondRounds;
    /// <summary>Games won this evening.</summary>
    public byte FirstWins, SecondWins;

    public ulong AllStones => FirstStones | SecondStones;

    /// <summary>Version and author in one number. A higher one replaces a lower one.</summary>
    public int Stamp => (Version << 8) | Author;

    public Seat SeatOf(int side) => side == 0 ? First : Second;

    /// <summary>The side this player has, or -1.</summary>
    public int SideOf(byte player) => First.Is(player) ? 0 : Second.Is(player) ? 1 : -1;

    public void SetSeat(int side, Seat seat)
    {
        if (side == 0)
        {
            First = seat;
        }
        else
        {
            Second = seat;
        }
    }

    /// <summary>Whether every game should use this one instead of the other.</summary>
    public bool Replaces(BoardState other)
    {
        if (Stamp != other.Stamp)
        {
            return Stamp > other.Stamp;
        }
        // Only when two games worked out different things from the same version. Then any fixed order will do.
        float[] mine = BoardCodec.Numbers(this), theirs = BoardCodec.Numbers(other);
        for (int i = 0; i < mine.Length; i++)
        {
            if (mine[i] != theirs[i])
            {
                return mine[i] > theirs[i];
            }
        }
        return false;
    }
}

/// <summary>
/// A game as the seven numbers of a message. Each of them holds 24 bits exactly. The first two are the table, by the
/// first 48 bits of its id in Nitrox, as in ShipId.
/// </summary>
internal static class BoardCodec
{
    private const int PerNumber = 24, Limit = 1 << PerNumber, NumberCount = 5;

    /// <summary>Written from the start, and after Rewind read in the same order.</summary>
    private sealed class Bits
    {
        private readonly bool[] _bits = new bool[NumberCount * PerNumber];
        private int _at;

        public void Put(ulong value, int count)
        {
            for (int i = 0; i < count; i++)
            {
                _bits[_at++] = ((value >> i) & 1) != 0;
            }
        }

        public ulong Take(int count)
        {
            ulong value = 0;
            for (int i = 0; i < count; i++)
            {
                value |= (_bits[_at++] ? 1UL : 0UL) << i;
            }
            return value;
        }

        public void Rewind() => _at = 0;
    }

    public static void Pack(long table, BoardState state, out Vector3 position, out Quaternion rotation)
    {
        float[] n = Numbers(state);
        position = new Vector3(table & (Limit - 1), (table >> PerNumber) & (Limit - 1), n[0]);
        rotation = new Quaternion(n[1], n[2], n[3], n[4]);
    }

    internal static float[] Numbers(BoardState state)
    {
        var bits = new Bits();
        bits.Put(state.Version, 16);
        bits.Put(state.Author, 8);
        bits.Put((ulong)state.Game, 3);
        bits.Put(state.Turned, 3);
        Put(bits, state.First);
        Put(bits, state.Second);
        bits.Put(state.Starter, 1);
        bits.Put(state.FirstWins, 7);
        bits.Put(state.SecondWins, 7);
        switch (state.Game)
        {
            case BoardGame.Noughts:
                bits.Put(state.FirstStones, Noughts.Squares);
                bits.Put(state.SecondStones, Noughts.Squares);
                bits.Put(state.Last, 4);
                break;
            case BoardGame.Four:
                // Per column the pieces from the bottom, 1 for the second side, and one more 1 on top to say how many.
                for (int column = 0; column < FourInARow.Columns; column++)
                {
                    int height = FourInARow.Height(state.AllStones, column);
                    ulong second = (state.SecondStones >> (column * FourInARow.Stride)) & ((1UL << height) - 1);
                    bits.Put(second | (1UL << height), FourInARow.Stride);
                }
                bits.Put(state.Last, 3);
                break;
            case BoardGame.Signs:
                bits.Put((ulong)state.FirstSign, 2);
                bits.Put((ulong)state.SecondSign, 2);
                bits.Put(state.FirstRounds, 2);
                bits.Put(state.SecondRounds, 2);
                break;
        }
        bits.Rewind();
        var numbers = new float[NumberCount];
        for (int i = 0; i < NumberCount; i++)
        {
            numbers[i] = bits.Take(PerNumber);
        }
        return numbers;
    }

    /// <summary>False when it isn't a game that could exist. It comes from outside.</summary>
    public static bool Unpack(Vector3 position, Quaternion rotation, out long table, out BoardState state)
    {
        state = default;
        if (!TryTable(position, out table) || !IsWhole(position.z) || !IsWhole(rotation.x) || !IsWhole(rotation.y)
            || !IsWhole(rotation.z) || !IsWhole(rotation.w))
        {
            return false;
        }
        var bits = new Bits();
        foreach (float number in new[] { position.z, rotation.x, rotation.y, rotation.z, rotation.w })
        {
            bits.Put((ulong)number, PerNumber);
        }
        bits.Rewind();
        state.Version = (ushort)bits.Take(16);
        state.Author = (byte)bits.Take(8);
        state.Game = (BoardGame)bits.Take(3);
        state.Turned = (byte)bits.Take(3);
        state.First = TakeSeat(bits);
        state.Second = TakeSeat(bits);
        state.Starter = (byte)bits.Take(1);
        state.FirstWins = (byte)bits.Take(7);
        state.SecondWins = (byte)bits.Take(7);
        if (state.Version == 0 || state.Game > BoardGame.Signs || state.First.Kind > SeatKind.Computer || state.Second.Kind > SeatKind.Computer)
        {
            return false;
        }
        switch (state.Game)
        {
            case BoardGame.Noughts:
                state.FirstStones = bits.Take(Noughts.Squares);
                state.SecondStones = bits.Take(Noughts.Squares);
                state.Last = (byte)bits.Take(4);
                return (state.FirstStones & state.SecondStones) == 0 && state.Last < Noughts.Squares;
            case BoardGame.Four:
                for (int column = 0; column < FourInARow.Columns; column++)
                {
                    if (!TakeColumn(bits.Take(FourInARow.Stride), column, ref state))
                    {
                        return false;
                    }
                }
                state.Last = (byte)bits.Take(3);
                return state.Last < FourInARow.Columns;
            case BoardGame.Signs:
                state.FirstSign = (HandSign)bits.Take(2);
                state.SecondSign = (HandSign)bits.Take(2);
                state.FirstRounds = (byte)bits.Take(2);
                state.SecondRounds = (byte)bits.Take(2);
                return true;
            default:
                return true;
        }
    }

    private static bool TakeColumn(ulong stones, int column, ref BoardState state)
    {
        int height = FourInARow.Rows;
        while (height >= 0 && !Stones.Has(stones, height))
        {
            height--;
        }
        if (height < 0)
        {
            return false;
        }
        ulong pile = (1UL << height) - 1, second = stones & pile;
        state.SecondStones |= second << (column * FourInARow.Stride);
        state.FirstStones |= (pile & ~second) << (column * FourInARow.Stride);
        return true;
    }

    private static void Put(Bits bits, Seat seat)
    {
        bits.Put((ulong)seat.Kind, 2);
        bits.Put(seat.Id, 8);
    }

    private static Seat TakeSeat(Bits bits)
    {
        var kind = (SeatKind)bits.Take(2);
        return new Seat(kind, (byte)bits.Take(8));
    }

    // ---------- What somebody shows in rock, paper, scissors ----------

    /// <param name="stamp">The version of the game it is meant for.</param>
    public static void PackSign(long table, int stamp, int side, byte player, HandSign sign, out Vector3 position, out Quaternion rotation)
    {
        position = new Vector3(table & (Limit - 1), (table >> PerNumber) & (Limit - 1), stamp);
        rotation = new Quaternion(side, player, (float)sign, 0f);
    }

    public static bool UnpackSign(Vector3 position, Quaternion rotation, out long table, out int stamp, out int side,
        out byte player, out HandSign sign)
    {
        stamp = side = 0;
        player = 0;
        sign = HandSign.None;
        if (!TryTable(position, out table) || !IsWhole(position.z) || !IsWhole(rotation.x) || !IsWhole(rotation.y)
            || !IsWhole(rotation.z) || rotation.x > 1f || rotation.y > byte.MaxValue || rotation.z < 1f || rotation.z > 3f)
        {
            return false;
        }
        stamp = (int)position.z;
        side = (int)rotation.x;
        player = (byte)rotation.y;
        sign = (HandSign)rotation.z;
        return true;
    }

    private static bool TryTable(Vector3 position, out long table)
    {
        table = 0;
        if (!IsWhole(position.x) || !IsWhole(position.y))
        {
            return false;
        }
        table = (long)position.x | ((long)position.y << PerNumber);
        return table != 0;
    }

    private static bool IsWhole(float value) => value >= 0f && value < Limit && value == (int)value;
}
