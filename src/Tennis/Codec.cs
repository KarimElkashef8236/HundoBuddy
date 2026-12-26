using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// How the messages of the table are laid out in seven whole numbers (see Bits).
///
/// Each one ends with the round, which tells the matches of an evening apart, and a check over its type, its data byte
/// and everything before it. What doesn't fit is refused: a wrong check, another round, a number of 0, an unknown
/// value, or anything in the bits that should be empty. END and RULE bring their n in their bits, because they travel
/// a second time in the stream, where there is no data byte. The data byte of the event has to be the same.
/// </summary>
internal static partial class Codec
{
    /// <summary>Of these layouts. Two different ones can't play together.</summary>
    public const byte Version = 1;

    /// <summary>The types of the events.</summary>
    public const byte TableEvent = PeerEvents.TennisTable, HitEvent = PeerEvents.TennisHit, AskEvent = PeerEvents.TennisSpin,
        EndEvent = PeerEvents.TennisBall, RuleEvent = PeerEvents.TennisScore, BeatEvent = PeerEvents.TennisClock;

    /// <summary>The types of the entries in a movement packet.</summary>
    public const byte BatEntry = 5, CopyEntry = 6, HandEntry = 7;

    public const uint StampMask = (1u << 30) - 1;
    public const uint ChecksumMask = (1u << 24) - 1;

    private const double StampSteps = 4000.0;
    private const double LongestFlight = 16383 * 0.00025;
    private const double LongestAge = 0.031;
    private const double BatSpeed = 25.6, BatTurning = 61.44;

    // How many bits each message takes, round and check included.
    private const int HitSize = 168, EndSize = 142, RuleSize = 89, AskSize = 28, BeatSize = 114, TableSize = 79, BatSize = 164, HandSize = 139;
    private const int NumberSize = 8, RoundSize = 2, CheckSize = 6;

    public static Seven Pack(in HitMessage m, byte round)
    {
        Bits bits = default;
        bits.PutPlace(m.Launch.P);
        bits.PutSpeed(m.Launch.V);
        bits.PutSpin(m.Launch.W);
        bits.PutNumber(m.BeforeTime, 0.0, LongestFlight, 14);
        bits.Put(m.Card, 4);
        bits.Put((uint)m.Launch.Kind, 2);
        bits.Put(m.WasNotReady);
        bits.Put(Math.Min((uint)m.Impact, 31), 5);
        bits.PutNumber(m.Age, 0.0, LongestAge, 5);
        return Close(ref bits, HitEvent, m.N, round);
    }

    public static bool TryRead(byte n, in Seven f, byte round, Side sender, out HitMessage m)
    {
        m = default;
        if (n == 0 || sender == Side.None || !TryOpen(f, HitEvent, n, round, HitSize, out Bits bits))
        {
            return false;
        }
        HitMessage read = default;
        read.N = n;
        read.Launch.By = sender;
        read.Launch.P = bits.TakePlace();
        read.Launch.V = bits.TakeSpeed();
        read.Launch.W = bits.TakeSpin();
        read.BeforeTime = bits.TakeNumber(0.0, LongestFlight, 14);
        read.Card = (byte)bits.Take(4);
        read.Launch.Kind = (HitKind)bits.Take(2);
        read.WasNotReady = bits.TakeFlag();
        read.Impact = (byte)bits.Take(5);
        read.Age = bits.TakeNumber(0.0, LongestAge, 5);
        if (read.Card > 9 || read.Launch.Kind > HitKind.Free)
        {
            return false;
        }
        m = read;
        return true;
    }

    public static Seven Pack(in EndMessage m, byte round)
    {
        Bits bits = default;
        bits.Put(Math.Min((uint)m.Passed, 3), 2);
        bits.Put((uint)m.Fact, 5);
        bits.Put((uint)m.Who, 2);
        bits.Put(m.IsOverTable);
        bits.Put(m.WouldLand);
        bits.Put(m.Excuse, 6);
        bits.Put(m.IsTossed);
        bits.Put(m.Breach, 6);
        bits.Put((uint)m.Call.Verdict, 4);
        bits.Put((uint)m.Call.For, 2);
        bits.Put(m.Call.Why, 6);
        bits.Put(m.WorldSeconds, 24);
        bits.Put(m.Checksum, 24);
        bits.PutPlace(m.Where);
        bits.Put(m.N, NumberSize);
        return Close(ref bits, EndEvent, m.N, round);
    }

    public static bool TryRead(in Seven f, byte round, out EndMessage m)
    {
        m = default;
        if (!TryOpenNumbered(f, EndEvent, round, EndSize, out Bits bits, out byte n))
        {
            return false;
        }
        EndMessage read = default;
        read.N = n;
        read.Passed = (byte)bits.Take(2);
        read.Fact = (Fact)bits.Take(5);
        read.Who = (Side)bits.Take(2);
        read.IsOverTable = bits.TakeFlag();
        read.WouldLand = bits.TakeFlag();
        read.Excuse = (byte)bits.Take(6);
        read.IsTossed = bits.TakeFlag();
        read.Breach = (byte)bits.Take(6);
        read.Call.Verdict = (Verdict)bits.Take(4);
        read.Call.For = (Side)bits.Take(2);
        read.Call.Why = (byte)bits.Take(6);
        read.WorldSeconds = bits.Take(24);
        read.Checksum = bits.Take(24);
        read.Where = bits.TakePlace();
        // A rally ends with something the ball or a hand does, never with a rule.
        if (read.Fact < Fact.Hit || read.Fact > Fact.Past || read.Who > Side.B || read.Call.For > Side.B
            || read.Call.Verdict > Verdict.Stopped)
        {
            return false;
        }
        m = read;
        return true;
    }

    public static Seven Pack(in RuleMessage m, byte round)
    {
        Bits bits = default;
        bits.Put((uint)m.What, 4);
        bits.Put((uint)m.Who, 2);
        bits.Put(m.Why, 6);
        bits.Put((uint)m.Fix, 2);
        bits.Put(m.IsAgreed);
        bits.Put((uint)m.AskBy, 2);
        bits.Put(m.AskNumber, 8);
        bits.Put(m.WorldSeconds, 24);
        bits.Put(m.Checksum, 24);
        bits.Put(m.N, NumberSize);
        return Close(ref bits, RuleEvent, m.N, round);
    }

    public static bool TryRead(in Seven f, byte round, out RuleMessage m)
    {
        m = default;
        if (!TryOpenNumbered(f, RuleEvent, round, RuleSize, out Bits bits, out byte n))
        {
            return false;
        }
        RuleMessage read = default;
        read.N = n;
        read.What = (RuleKind)bits.Take(4);
        read.Who = (Side)bits.Take(2);
        read.Why = (byte)bits.Take(6);
        read.Fix = (FixTo)bits.Take(2);
        read.IsAgreed = bits.TakeFlag();
        read.AskBy = (Side)bits.Take(2);
        read.AskNumber = (byte)bits.Take(8);
        read.WorldSeconds = bits.Take(24);
        read.Checksum = bits.Take(24);
        if (read.What == RuleKind.None || read.What > RuleKind.TakeBall || read.Who > Side.B || read.AskBy > Side.B
            || (read.AskBy == Side.None) != (read.AskNumber == 0))
        {
            return false;
        }
        m = read;
        return true;
    }

    public static Seven Pack(in AskMessage m, byte round)
    {
        Bits bits = default;
        bits.Put((uint)m.What, 4);
        bits.Put(m.Why, 6);
        bits.Put((uint)m.Fix, 2);
        bits.Put(m.About, 8);
        return Close(ref bits, AskEvent, m.Number, round);
    }

    public static bool TryRead(byte number, in Seven f, byte round, out AskMessage m)
    {
        m = default;
        if (number == 0 || !TryOpen(f, AskEvent, number, round, AskSize, out Bits bits))
        {
            return false;
        }
        AskMessage read = default;
        read.Number = number;
        read.What = (AskKind)bits.Take(4);
        read.Why = (byte)bits.Take(6);
        read.Fix = (FixTo)bits.Take(2);
        read.About = (byte)bits.Take(8);
        if (read.What == AskKind.None || read.What > AskKind.Withdraw)
        {
            return false;
        }
        m = read;
        return true;
    }

    public static Seven Pack(in BeatMessage m, byte round)
    {
        Bits bits = default;
        bits.Put(m.Checksum, 24);
        bits.Put(m.Stamp, 30);
        bits.Put(m.Echo, 30);
        bits.PutNumber(m.Held, 0.0, LongestFlight, 14);
        bits.Put(m.Rate, 8);
        return Close(ref bits, BeatEvent, m.N, round);
    }

    /// <summary>Here n may be 0: nothing has happened in the match yet.</summary>
    public static bool TryRead(byte n, in Seven f, byte round, out BeatMessage m)
    {
        m = default;
        if (!TryOpen(f, BeatEvent, n, round, BeatSize, out Bits bits))
        {
            return false;
        }
        m.N = n;
        m.Checksum = bits.Take(24);
        m.Stamp = bits.Take(30);
        m.Echo = bits.Take(30);
        m.Held = bits.TakeNumber(0.0, LongestFlight, 14);
        m.Rate = (byte)bits.Take(8);
        return true;
    }
}
