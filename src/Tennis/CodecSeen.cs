using System;

namespace HundoBuddy.Tennis;

/// <summary>What somebody who only looks on is told. Each of them says all of it anew, so one that is lost is soon made good.</summary>
internal enum SeenKind : byte { None, Ball, Score, Games, Game, Feed, Room }

/// <summary>A ball that was struck, or that the machine threw. Whoever looks on works out its whole way from this.</summary>
internal struct SeenBall
{
    /// <summary>1 to 255, one more with every ball. The packets with the bats say which one flies.</summary>
    public byte N;
    public Launch Launch;

    /// <summary>For its sound. Metres a second against what it met.</summary>
    public double Impact;
    public bool IsBlack;
}

/// <summary>All that a board shows of the referee.</summary>
internal struct SeenScore : IEquatable<SeenScore>
{
    public MatchRules Rules;
    public Phase Phase;
    public ScoreNow Score;
    public bool AreEndsChanged, IsSecondServe;
    public int Strokes;
    public Side LastHitter;
    public Call LastCall;

    /// <summary>The last stroke, for the line below the call.</summary>
    public int Kmh, Turns;

    public readonly bool Equals(SeenScore o) =>
        Phase == o.Phase && Strokes == o.Strokes && AreEndsChanged == o.AreEndsChanged && IsSecondServe == o.IsSecondServe && LastHitter == o.LastHitter
        && Kmh == o.Kmh && Turns == o.Turns
        && Rules.Mode == o.Rules.Mode && Rules.Serve == o.Rules.Serve && Rules.BestOf == o.Rules.BestOf && Rules.ChangeEnds == o.Rules.ChangeEnds && Rules.First == o.Rules.First
        && Score.A == o.Score.A && Score.B == o.Score.B && Score.GamesA == o.Score.GamesA && Score.GamesB == o.Score.GamesB && Score.Server == o.Score.Server
        && Score.Winner == o.Score.Winner && Score.IsOver == o.Score.IsOver && Score.AreEndsChanged == o.Score.AreEndsChanged
        && LastCall.Verdict == o.LastCall.Verdict && LastCall.For == o.LastCall.For && LastCall.Why == o.LastCall.Why;
}

/// <summary>How the games of this match ended that are over. A's points and B's, one pair after the other.</summary>
internal struct SeenGames
{
    public const int Most = 7;
    public int Count;
    public byte[] Points; // Two for each, A's first. May be longer than that.
}

/// <summary>What is played, and by whom.</summary>
internal struct SeenGame : IEquatable<SeenGame>
{
    /// <summary>Tells the games of an evening apart.</summary>
    public byte Number;
    public GameKind Kind;
    public RobotLevel Level;
    public MachineProgram Program;

    /// <summary>The end of the one who tells this.</summary>
    public Side Side;

    /// <summary>His own bat goes with these packets of his match with somebody else.</summary>
    public byte BatRound;

    /// <summary>The player at the other end. Without one it is the computer or the machine.</summary>
    public bool HasOther;
    public ushort Other;

    /// <summary>Which room he has around him, see HallRoom. And whether he sees it now: not in an alarm.</summary>
    public byte Room;
    public bool IsRoomShown;

    public readonly bool Equals(SeenGame o) => Number == o.Number && Kind == o.Kind && Level == o.Level && Program == o.Program && Side == o.Side
        && BatRound == o.BatRound && HasOther == o.HasOther && Other == o.Other && Room == o.Room && IsRoomShown == o.IsRoomShown;
}

/// <summary>How far the ball machine is.</summary>
internal struct SeenFeed : IEquatable<SeenFeed>
{
    public int Fed, Landed;
    public bool IsOver, HasNext, IsEndless;

    /// <summary>The speed of the ball that comes next, for where the machine looks.</summary>
    public V3 Next;

    /// <summary>When that one and the last one are thrown, as stamps.</summary>
    public uint NextAt, ThrownAt;
    public bool HasThrown;

    public readonly bool Equals(SeenFeed o) => Fed == o.Fed && Landed == o.Landed && IsOver == o.IsOver && HasNext == o.HasNext && IsEndless == o.IsEndless
        && ThrownAt == o.ThrownAt && HasThrown == o.HasThrown;
}

/// <summary>What the ball does in one picture of the player's.</summary>
internal enum BallState : byte { None, Held, Tossed, Flying }

internal struct BallMessage
{
    public BallState State;

    /// <summary>Held or thrown up by the other one, or lying in the machine.</summary>
    public bool IsOthers;

    /// <summary>Flying: which ball, and how long it has been on its way in his picture.</summary>
    public byte N;
    public double Time;
    public V3 Place, Speed;

    /// <summary>The hand below a ball that is held or thrown up.</summary>
    public bool HasPalm;
    public V3 Palm;
}

internal static partial class Codec
{
    public const byte SeenEvent = PeerEvents.TennisSeen;

    /// <summary>In a movement packet: the bat at the other end, and the ball, both as the player sees them. The cues have 8 to 10.</summary>
    public const byte OtherBatEntry = 11, BallEntry = 12;

    private const int SeenBallSize = 157, SeenScoreSize = 96, SeenGamesSize = 109, SeenGameSize = 48, SeenFeedSize = 135, SeenRoomSize = 12, BallSize = 165;
    private const int Points = 7;                 // Bits.
    private const double MostImpact = 32.0;
    private const double LongestSeen = 16.0;      // Seconds that a time of a ball can say.

    public static Seven Pack(in SeenBall m)
    {
        Bits bits = default;
        bits.Put(m.N, 8);
        bits.Put(m.Launch.By == Side.B);
        bits.Put((uint)m.Launch.Kind, 2);
        bits.PutPlace(m.Launch.P);
        bits.PutSpeed(m.Launch.V);
        bits.PutSpin(m.Launch.W);
        bits.PutNumber(m.Impact, 0.0, MostImpact, 8);
        bits.Put(m.IsBlack);
        return Close(ref bits, SeenEvent, (byte)SeenKind.Ball, 0);
    }

    public static bool TryRead(in Seven f, out SeenBall m)
    {
        m = default;
        if (!TryOpen(f, SeenEvent, (byte)SeenKind.Ball, 0, SeenBallSize, out Bits bits))
        {
            return false;
        }
        m.N = (byte)bits.Take(8);
        m.Launch.By = bits.TakeFlag() ? Side.B : Side.A;
        m.Launch.Kind = (HitKind)bits.Take(2);
        m.Launch.P = bits.TakePlace();
        m.Launch.V = bits.TakeSpeed();
        m.Launch.W = bits.TakeSpin();
        m.Impact = bits.TakeNumber(0.0, MostImpact, 8);
        m.IsBlack = bits.TakeFlag();
        return m.N != 0;
    }

    public static Seven Pack(in SeenScore m)
    {
        Bits bits = default;
        bits.Put((uint)m.Rules.Mode, 2);
        bits.Put((uint)m.Rules.Serve, 2);
        bits.Put(m.Rules.BestOf, 3);
        bits.Put(m.Rules.ChangeEnds);
        bits.Put((uint)m.Rules.First, 2);
        bits.Put((uint)m.Phase, 4);
        bits.Put(Few(m.Score.GamesA, 3), 3);
        bits.Put(Few(m.Score.GamesB, 3), 3);
        bits.Put(Few(m.Score.A, Points), Points);
        bits.Put(Few(m.Score.B, Points), Points);
        bits.Put((uint)m.Score.Server, 2);
        bits.Put((uint)m.Score.Winner, 2);
        bits.Put(m.Score.IsOver);
        bits.Put(m.Score.AreEndsChanged);
        bits.Put(m.AreEndsChanged);
        bits.Put(m.IsSecondServe);
        bits.Put(Few(m.Strokes, 13), 13);
        bits.Put((uint)m.LastHitter, 2);
        bits.Put((uint)m.LastCall.Verdict, 4);
        bits.Put((uint)m.LastCall.For, 2);
        bits.Put(m.LastCall.Why, 8);
        bits.Put(Few(m.Kmh, 8), 8);
        bits.Put(Few(m.Turns, 9), 9);
        return Close(ref bits, SeenEvent, (byte)SeenKind.Score, 0);
    }

    public static bool TryRead(in Seven f, out SeenScore m)
    {
        m = default;
        if (!TryOpen(f, SeenEvent, (byte)SeenKind.Score, 0, SeenScoreSize, out Bits bits))
        {
            return false;
        }
        m.Rules.Mode = (PlayMode)bits.Take(2);
        m.Rules.Serve = (ServeRules)bits.Take(2);
        m.Rules.BestOf = (byte)bits.Take(3);
        m.Rules.ChangeEnds = bits.TakeFlag();
        m.Rules.First = (Side)bits.Take(2);
        m.Phase = (Phase)bits.Take(4);
        m.Score.GamesA = (int)bits.Take(3);
        m.Score.GamesB = (int)bits.Take(3);
        m.Score.A = (int)bits.Take(Points);
        m.Score.B = (int)bits.Take(Points);
        m.Score.Server = (Side)bits.Take(2);
        m.Score.Winner = (Side)bits.Take(2);
        m.Score.IsOver = bits.TakeFlag();
        m.Score.AreEndsChanged = bits.TakeFlag();
        m.AreEndsChanged = bits.TakeFlag();
        m.IsSecondServe = bits.TakeFlag();
        m.Strokes = (int)bits.Take(13);
        m.LastHitter = (Side)bits.Take(2);
        m.LastCall.Verdict = (Verdict)bits.Take(4);
        m.LastCall.For = (Side)bits.Take(2);
        m.LastCall.Why = (byte)bits.Take(8);
        m.Kmh = (int)bits.Take(8);
        m.Turns = (int)bits.Take(9);
        return m.Phase <= Phase.Over && m.LastCall.Verdict <= Verdict.Stopped && m.Rules.First <= Side.B && m.Score.Server <= Side.B
            && m.Score.Winner <= Side.B && m.LastHitter <= Side.B && m.LastCall.For <= Side.B && m.Rules.Serve <= ServeRules.Strict;
    }

    public static Seven Pack(in SeenGames m)
    {
        Bits bits = default;
        int count = Math.Min(m.Count, SeenGames.Most);
        bits.Put((uint)count, 3);
        for (int i = 0; i < 2 * SeenGames.Most; i++)
        {
            bits.Put(i < 2 * count ? Few(m.Points[i], Points) : 0u, Points);
        }
        return Close(ref bits, SeenEvent, (byte)SeenKind.Games, 0);
    }

    public static bool TryRead(in Seven f, out SeenGames m)
    {
        m = default;
        if (!TryOpen(f, SeenEvent, (byte)SeenKind.Games, 0, SeenGamesSize, out Bits bits))
        {
            return false;
        }
        m.Count = (int)bits.Take(3);
        m.Points = new byte[2 * SeenGames.Most];
        for (int i = 0; i < m.Points.Length; i++)
        {
            m.Points[i] = (byte)bits.Take(Points);
        }
        return true;
    }

    public static Seven Pack(in SeenGame m)
    {
        Bits bits = default;
        bits.Put(m.Number, 8);
        bits.Put((uint)m.Kind, 3);
        bits.Put((uint)m.Level, 2);
        bits.Put((uint)m.Program, 2);
        bits.Put(m.Side == Side.B);
        bits.Put(m.BatRound, 2);
        bits.Put(m.HasOther);
        bits.Put(m.Other, 16);
        bits.Put(m.Room, 4);
        bits.Put(m.IsRoomShown);
        return Close(ref bits, SeenEvent, (byte)SeenKind.Game, 0);
    }

    public static bool TryRead(in Seven f, out SeenGame m)
    {
        m = default;
        if (!TryOpen(f, SeenEvent, (byte)SeenKind.Game, 0, SeenGameSize, out Bits bits))
        {
            return false;
        }
        m.Number = (byte)bits.Take(8);
        m.Kind = (GameKind)bits.Take(3);
        m.Level = (RobotLevel)bits.Take(2);
        m.Program = (MachineProgram)bits.Take(2);
        m.Side = bits.TakeFlag() ? Side.B : Side.A;
        m.BatRound = (byte)bits.Take(2);
        m.HasOther = bits.TakeFlag();
        m.Other = (ushort)bits.Take(16);
        m.Room = (byte)bits.Take(4);
        m.IsRoomShown = bits.TakeFlag();
        return m.Kind <= GameKind.Points;
    }

    public static Seven Pack(in SeenFeed m)
    {
        Bits bits = default;
        bits.Put(Few(m.Fed, 9), 9);
        bits.Put(Few(m.Landed, 9), 9);
        bits.Put(m.IsOver);
        bits.Put(m.HasNext);
        bits.Put(m.IsEndless);
        bits.PutSpeed(m.Next);
        bits.Put(m.NextAt, 30);
        bits.Put(m.ThrownAt, 30);
        bits.Put(m.HasThrown);
        return Close(ref bits, SeenEvent, (byte)SeenKind.Feed, 0);
    }

    public static bool TryRead(in Seven f, out SeenFeed m)
    {
        m = default;
        if (!TryOpen(f, SeenEvent, (byte)SeenKind.Feed, 0, SeenFeedSize, out Bits bits))
        {
            return false;
        }
        m.Fed = (int)bits.Take(9);
        m.Landed = (int)bits.Take(9);
        m.IsOver = bits.TakeFlag();
        m.HasNext = bits.TakeFlag();
        m.IsEndless = bits.TakeFlag();
        m.Next = bits.TakeSpeed();
        m.NextAt = bits.Take(30);
        m.ThrownAt = bits.Take(30);
        m.HasThrown = bits.TakeFlag();
        return true;
    }

    /// <summary>The room around a game of pool, see RoomTalk.</summary>
    public static Seven PackRoom(byte room)
    {
        Bits bits = default;
        bits.Put(room, 4);
        return Close(ref bits, SeenEvent, (byte)SeenKind.Room, 0);
    }

    public static bool TryReadRoom(in Seven f, out byte room)
    {
        bool isRead = TryOpen(f, SeenEvent, (byte)SeenKind.Room, 0, SeenRoomSize, out Bits bits);
        room = isRead ? (byte)bits.Take(4) : (byte)0;
        return isRead;
    }

    public static Seven Pack(in BallMessage m, byte round)
    {
        Bits bits = default;
        bits.Put((uint)m.State, 2);
        bits.Put(m.IsOthers);
        bits.Put(m.N, 8);
        bits.PutNumber(m.Time, 0.0, LongestSeen, 16);
        bits.PutPlace(m.Place);
        bits.PutSpeed(m.Speed);
        bits.Put(m.HasPalm);
        bits.PutPlace(m.HasPalm ? m.Palm : default);
        return Close(ref bits, BallEntry, 0, round);
    }

    public static bool TryRead(in Seven f, byte round, out BallMessage m)
    {
        m = default;
        if (!TryOpen(f, BallEntry, 0, round, BallSize, out Bits bits))
        {
            return false;
        }
        m.State = (BallState)bits.Take(2);
        m.IsOthers = bits.TakeFlag();
        m.N = (byte)bits.Take(8);
        m.Time = bits.TakeNumber(0.0, LongestSeen, 16);
        m.Place = bits.TakePlace();
        m.Speed = bits.TakeSpeed();
        m.HasPalm = bits.TakeFlag();
        m.Palm = bits.TakePlace();
        return true;
    }

    private static uint Few(int number, int bits) => (uint)Math.Max(0, Math.Min((1 << bits) - 1, number));
}
