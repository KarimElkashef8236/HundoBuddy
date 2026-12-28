using System;

namespace HundoBuddy.Tennis;

/// <summary>The messages around a match, the ones that come many times a second, and what all of them share.</summary>
internal static partial class Codec
{
    public static Seven Pack(in TableMessage m)
    {
        Bits bits = default;
        bits.Put(m.Version == 0 ? Version : m.Version, 4);
        bits.Put(m.Spot, 2);
        bits.Put((uint)m.Side, 2);
        bits.Put(m.DoesAsk);
        bits.Put((uint)m.Rules.Mode, 2);
        bits.Put((uint)m.Rules.Serve, 2);
        bits.Put(m.Rules.BestOf, 3);
        bits.Put(m.Rules.ChangeEnds);
        bits.Put((uint)m.Rules.First, 2);
        bits.Put((uint)m.Help, 2);
        bits.Put(m.MatchId, 24);
        bits.Put(m.KeptMatch, 24);
        bits.Put(m.Round, 2);
        return Close(ref bits, TableEvent, (byte)m.What, 0);
    }

    /// <summary>
    /// A table with another version of the messages can be told by its version, and nothing else of it is read. So the
    /// first four bits, the size and the check have to stay as they are in every version to come.
    /// </summary>
    public static bool TryRead(byte kind, in Seven f, out TableMessage m)
    {
        m = default;
        if (kind == 0 || kind > (byte)TableKind.WantsIn || !TryOpen(f, TableEvent, kind, 0, TableSize, out Bits bits))
        {
            return false;
        }
        TableMessage read = default;
        read.What = (TableKind)kind;
        read.Version = (byte)bits.Take(4);
        if (read.Version != Version)
        {
            m = read;
            return true;
        }
        read.Spot = (byte)bits.Take(2);
        read.Side = (Side)bits.Take(2);
        read.DoesAsk = bits.TakeFlag();
        read.Rules.Mode = (PlayMode)bits.Take(2);
        read.Rules.Serve = (ServeRules)bits.Take(2);
        read.Rules.BestOf = (byte)bits.Take(3);
        read.Rules.ChangeEnds = bits.TakeFlag();
        read.Rules.First = (Side)bits.Take(2);
        read.Help = (HelpLevel)bits.Take(2);
        read.MatchId = bits.Take(24);
        read.KeptMatch = bits.Take(24);
        read.Round = (byte)bits.Take(2);
        if (read.Side > Side.B || read.Rules.First > Side.B || read.Rules.Serve > ServeRules.Strict || read.Help > HelpLevel.ALot
            || read.Rules.Mode == PlayMode.Unused || !CanBegin(read))
        {
            return false;
        }
        m = read;
        return true;
    }

    /// <summary>An offer has to say how many games, and a start also which match it is and who begins.</summary>
    private static bool CanBegin(in TableMessage m)
    {
        bool needsGames = m.What is TableKind.Offer or TableKind.Start && m.Rules.Mode == PlayMode.Match;
        return (!needsGames || (m.Rules.BestOf & 1) == 1)
            && (m.What != TableKind.Start || (m.MatchId != 0 && m.Rules.First != Side.None));
    }

    /// <summary>The bat comes so often that a wrong one is replaced at once, so it has a round, but no check.</summary>
    public static Seven Pack(in BatMessage m, byte round)
    {
        Bits bits = default;
        bits.PutPlace(m.Pose.Place);
        bits.PutWay(m.Pose.Way);
        bits.PutThree(m.Pose.Speed, BatSpeed, 12);
        bits.PutThree(m.Pose.Turning, BatTurning, 11);
        bits.Put(m.IsTracked);
        bits.Put(m.IsReady);
        bits.Put(m.IsLeft);
        uint rubbers = NumberOf(m.Bat, m.IsPen);
        bits.Put(rubbers & 3, 2);
        bits.Put(m.Sequence, 8);
        bits.Put(round, RoundSize);
        bits.Put(rubbers >> 2, Bits.Room - BatSize);
        return bits.ToFloats();
    }

    public static bool TryRead(in Seven f, byte round, out BatMessage m)
    {
        m = default;
        if (!Bits.TryFrom(f, out Bits bits))
        {
            return false;
        }
        BatMessage read = default;
        read.Pose.Place = bits.TakePlace();
        read.Pose.Way = bits.TakeWay();
        read.Pose.Speed = bits.TakeThree(BatSpeed, 12);
        read.Pose.Turning = bits.TakeThree(BatTurning, 11);
        read.IsTracked = bits.TakeFlag();
        read.IsReady = bits.TakeFlag();
        read.IsLeft = bits.TakeFlag();
        uint rubbers = bits.Take(2);
        read.Sequence = (byte)bits.Take(8);
        if (bits.Take(RoundSize) != (round & 3u) || !TryRubbers(rubbers | bits.Take(Bits.Room - BatSize) << 2, out read.Bat, out read.IsPen))
        {
            return false;
        }
        m = read;
        return true;
    }

    // Two rubbers and the grip in six bits, of which 0.7.0 only knows two and wants the others empty. So one of its three kinds
    // on both sides, in a fist, is still 0 to 2, and everything else comes after that.
    private const uint Kinds = 5, Pairs = Kinds * Kinds;

    private static uint NumberOf(in Rubbers bat, bool isPen) => !isPen && bat.Red == bat.Black && bat.Red <= BatKind.Slow ? (uint)bat.Red
        : 4 + (isPen ? Pairs : 0) + (uint)bat.Red * Kinds + (uint)bat.Black;

    private static bool TryRubbers(uint number, out Rubbers bat, out bool isPen)
    {
        isPen = number >= 4 + Pairs;
        uint pair = number < 4 ? 0 : (number - 4) % Pairs;
        bat = number < 4 ? (BatKind)number : new Rubbers((BatKind)(pair / Kinds), (BatKind)(pair % Kinds));
        return NumberOf(bat, isPen) == number;
    }

    public static Seven Pack(in HandMessage m, byte round)
    {
        Bits bits = default;
        bits.PutPlace(m.Palm);
        bits.PutPlace(m.Ball);
        bits.PutSpeed(m.BallSpeed);
        bits.Put((uint)m.State, 2);
        return Close(ref bits, HandEntry, 0, round);
    }

    public static bool TryRead(in Seven f, byte round, out HandMessage m)
    {
        m = default;
        if (!TryOpen(f, HandEntry, 0, round, HandSize, out Bits bits))
        {
            return false;
        }
        HandMessage read = default;
        read.Palm = bits.TakePlace();
        read.Ball = bits.TakePlace();
        read.BallSpeed = bits.TakeSpeed();
        read.State = (BallHand)bits.Take(2);
        if (read.State > BallHand.Tossed)
        {
            return false;
        }
        m = read;
        return true;
    }

    // ---------- Numbers ----------

    /// <summary>The number of a message in the chain as one byte: 1 to 255 and then 1 again. 0 means there is none.</summary>
    public static byte NumberOf(int count) => count <= 0 ? (byte)0 : (byte)((count - 1) % 255 + 1);

    /// <summary>A moment in steps of a quarter of a millisecond. It starts again at 0 after 74 hours.</summary>
    public static uint StampOf(double shown) => (uint)((ulong)(long)Math.Floor(shown * StampSteps + 0.5) & StampMask);

    /// <summary>Seconds from the earlier one to the other, right across the turn of the counter. Below 0 when it is the later one.</summary>
    public static double Since(uint stamp, uint earlier)
    {
        int steps = (int)((stamp - earlier) & StampMask);
        return (steps > StampMask / 2 ? steps - (int)StampMask - 1 : steps) / StampSteps;
    }

    /// <summary>Packs and unpacks, so that the sender flies the same numbers.</summary>
    public static Launch AsSent(in Launch launch)
    {
        Bits bits = default;
        bits.PutPlace(launch.P);
        bits.PutSpeed(launch.V);
        bits.PutSpin(launch.W);
        bits.At = 0;
        Launch sent = launch;
        sent.P = bits.TakePlace();
        sent.V = bits.TakeSpeed();
        sent.W = bits.TakeSpin();
        return sent;
    }

    // ---------- Round and check ----------

    private static Seven Close(ref Bits bits, byte type, byte data, byte round)
    {
        bits.Put(round, RoundSize);
        bits.Put(CheckOf(bits, bits.At, type, data), CheckSize);
        return bits.ToFloats();
    }

    private static bool TryOpen(in Seven f, byte type, byte data, byte round, int size, out Bits bits)
    {
        if (!Bits.TryFrom(f, out bits))
        {
            return false;
        }
        bits.At = size - CheckSize - RoundSize;
        uint itsRound = bits.Take(RoundSize);
        uint check = bits.Take(CheckSize);
        bool isEmpty = true;
        while (bits.At < Bits.Room)
        {
            isEmpty &= bits.Take(Math.Min(24, Bits.Room - bits.At)) == 0;
        }
        bits.At = 0;
        return isEmpty && itsRound == (round & 3u) && check == CheckOf(bits, size - CheckSize, type, data);
    }

    /// <summary>For END and RULE, which have their n right before the round.</summary>
    private static bool TryOpenNumbered(in Seven f, byte type, byte round, int size, out Bits bits, out byte n)
    {
        n = 0;
        if (!Bits.TryFrom(f, out bits))
        {
            return false;
        }
        bits.At = size - CheckSize - RoundSize - NumberSize;
        n = (byte)bits.Take(NumberSize);
        return n != 0 && TryOpen(f, type, n, round, size, out bits);
    }

    /// <summary>CRC-6 with x^6 + x + 1, lowest bit first, starting with all ones, so that empty fields in front count too.</summary>
    private static uint CheckOf(Bits bits, int count, byte type, byte data)
    {
        uint check = Turn(Turn(63, type, 8), data, 8);
        bits.At = 0;
        while (bits.At < count)
        {
            int next = Math.Min(24, count - bits.At);
            check = Turn(check, bits.Take(next), next);
        }
        return check;
    }

    private static uint Turn(uint check, uint value, int bits)
    {
        for (int i = 0; i < bits; i++)
        {
            uint falls = (check ^ (value >> i)) & 1;
            check = (check >> 1) ^ (falls * 0x30u);
        }
        return check;
    }
}
