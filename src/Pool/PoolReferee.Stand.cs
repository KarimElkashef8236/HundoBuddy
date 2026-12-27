using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>What the referee knows, as numbers: kept for "Wrong call?", compared between the PCs, and sent.</summary>
internal sealed partial class PoolReferee
{
    /// <summary>One number for each player.</summary>
    internal struct Pair
    {
        public int A, B;

        public Pair(int a, int b)
        {
            A = a;
            B = b;
        }

        public int this[Side side]
        {
            readonly get => side == Side.A ? A : B;
            set
            {
                if (side == Side.A)
                {
                    A = value;
                }
                else
                {
                    B = value;
                }
            }
        }
    }

    internal struct Flags
    {
        public bool A, B;

        public bool this[Side side]
        {
            readonly get => side == Side.A ? A : B;
            set
            {
                if (side == Side.A)
                {
                    A = value;
                }
                else
                {
                    B = value;
                }
            }
        }
    }

    /// <summary>How the match stands.</summary>
    internal struct Stand
    {
        public PoolPhase Phase;
        public Side Turn, Breaker, Winner;
        public CueBallHand Hand;
        public uint Left;
        public BallGroup Group;
        public PoolChoice Choices;
        /// <summary>A push out may be played now. Kept: he may do so if the break is given back to him.</summary>
        public bool MayPush, IsPushKept;
        /// <summary>A free shot or a free ball. One more miss loses the frame. The black alone decides.</summary>
        public bool IsFree, IsWarned, IsTie;
        /// <summary>Snooker: <see cref="OnRed"/>, <see cref="OnColour"/> or the number of the one ball.</summary>
        public byte On;
        public int Run, Misses, Worth;
        public Pair Points, Racks, Fouls, Lives, Times, Penalties;
        /// <summary>He has been told that a push was one, although it is no foul in this match.</summary>
        public Flags Hinted;
        /// <summary>Snooker: how it stood before the first miss, for "Balls back".</summary>
        public bool HasOld, WasFree;
        public uint OldLeft;
        public byte OldOn;
        public Side OldTurn;
        public CueBallHand OldHand;
    }

    // As many bits as a number can need. What grows without an end stops there.
    private const int PointBits = 14, RunBits = 10, TimeBits = 18, LifeBits = 6, RackBits = 8;
    private const int MostPoints = (1 << (PointBits - 1)) - 1, MostRun = (1 << RunBits) - 1, MostTime = (1 << TimeBits) - 2, MostLives = (1 << LifeBits) - 1;

    /// <summary>All of it as it is, to begin a test in the middle of a match.</summary>
    internal ref Stand Standing => ref _now;

    private enum Way : byte { Write, Read, Sum }

    private uint _sum;

    public override void CopyFrom(PoolJudge other)
    {
        var from = (PoolReferee)other;
        Rules = from.Rules;
        _now = from._now;
        _before = from._before;
        _last = from._last;
        _canFix = from._canFix;
        _ruling = from._ruling;
        Say.Clear();
        Say.AddRange(from.Say);
        Spots.Clear();
        Spots.AddRange(from.Spots);
        Rack = from.Rack;
    }

    public override int Check() => Sum(_now);

    private bool IsSame(Stand one, Stand other)
    {
        one.Worth = other.Worth = 0;
        one.Hinted = other.Hinted = default;
        return Sum(one) == Sum(other);
    }

    private int Sum(Stand stand)
    {
        _sum = 2166136261;
        Pass(null, Way.Sum, ref stand);
        return (int)_sum;
    }

    public override void Write(BitBook to)
    {
        Pass(to, Way.Write, ref _now);
        to.Put(_canFix);
        if (_canFix)
        {
            Pass(to, Way.Write, ref _before);
            FactsBook.Write(to, in _last);
        }
    }

    public override bool TryRead(BitBook from)
    {
        Stand now = default, before = default;
        PoolFacts last = default;
        Pass(from, Way.Read, ref now);
        bool canFix = from.TakeFlag();
        if (canFix)
        {
            Pass(from, Way.Read, ref before);
            last = FactsBook.Read(from);
        }
        if (from.IsPastEnd || !IsSane(in now) || (canFix && (!IsSane(in before) || before.Phase is not (PoolPhase.Break or PoolPhase.Shot))))
        {
            return false;
        }
        _now = now;
        _before = before;
        _last = last;
        _canFix = canFix;
        Quiet();
        return true;
    }

    /// <summary>Writing, reading and summing up in one, so that nothing can be read in another order or be forgotten.</summary>
    private void Pass(BitBook book, Way way, ref Stand s)
    {
        s.Phase = (PoolPhase)One(book, way, (int)s.Phase, 3);
        s.Turn = (Side)One(book, way, (int)s.Turn, 2);
        s.Breaker = (Side)One(book, way, (int)s.Breaker, 2);
        s.Winner = (Side)One(book, way, (int)s.Winner, 2);
        s.Hand = (CueBallHand)One(book, way, (int)s.Hand, 2);
        s.Left = (uint)One(book, way, (int)s.Left, PoolBalls.Most);
        s.Group = (BallGroup)One(book, way, (int)s.Group, 2);
        s.Choices = (PoolChoice)One(book, way, (int)s.Choices, 6);
        s.MayPush = One(book, way, s.MayPush);
        s.IsPushKept = One(book, way, s.IsPushKept);
        s.IsFree = One(book, way, s.IsFree);
        s.IsWarned = One(book, way, s.IsWarned);
        s.IsTie = One(book, way, s.IsTie);
        s.On = (byte)One(book, way, s.On, 5);
        s.Run = One(book, way, s.Run, RunBits);
        s.Misses = One(book, way, s.Misses, 4);
        s.Worth = One(book, way, s.Worth, 2);
        Both(book, way, ref s.Points, PointBits, 1 << (PointBits - 1));
        Both(book, way, ref s.Racks, RackBits, 0);
        Both(book, way, ref s.Fouls, 2, 0);
        Both(book, way, ref s.Lives, LifeBits, 0);
        Both(book, way, ref s.Times, TimeBits, 1);
        Both(book, way, ref s.Penalties, TimeBits, 0);
        s.Hinted.A = One(book, way, s.Hinted.A);
        s.Hinted.B = One(book, way, s.Hinted.B);
        s.HasOld = One(book, way, s.HasOld);
        if (s.HasOld)
        {
            s.OldLeft = (uint)One(book, way, (int)s.OldLeft, PoolBalls.Most);
            s.OldOn = (byte)One(book, way, s.OldOn, 5);
            s.OldTurn = (Side)One(book, way, (int)s.OldTurn, 2);
            s.OldHand = (CueBallHand)One(book, way, (int)s.OldHand, 2);
            s.WasFree = One(book, way, s.WasFree);
        }
    }

    private int One(BitBook book, Way way, int value, int bits)
    {
        switch (way)
        {
            case Way.Read:
                return (int)book.Take(bits);
            case Way.Write:
                book.Put((ulong)value, bits);
                return value;
            default:
                _sum = (_sum ^ (uint)value) * 16777619;
                _sum ^= _sum >> 15;
                return value;
        }
    }

    private bool One(BitBook book, Way way, bool value) => One(book, way, value ? 1 : 0, 1) != 0;

    private void Both(BitBook book, Way way, ref Pair pair, int bits, int above)
    {
        pair.A = One(book, way, pair.A + above, bits) - above;
        pair.B = One(book, way, pair.B + above, bits) - above;
    }

    /// <summary>Whether a match can stand like that. What comes from outside is never trusted.</summary>
    private bool IsSane(in Stand s)
    {
        bool isPlayed = s.Phase < PoolPhase.Over;
        if (s.Phase > PoolPhase.Match || s.Turn is not (Side.A or Side.B) || s.Breaker is not (Side.A or Side.B) || s.Winner > Side.B
            || s.Group > BallGroup.High || (s.Left & ~FullRack()) != 0 || (s.Choices != PoolChoice.None) != (s.Phase == PoolPhase.Choice)
            || (isPlayed && (s.Winner != Side.None || s.Left == 0)) || (s.Phase == PoolPhase.Match && s.Winner == Side.None)
            || (s.Phase == PoolPhase.Choice && (s.Choices & PoolChoice.Play) == 0) || ((s.Choices & PoolChoice.Back) != 0 && !s.HasOld))
        {
            return false;
        }
        if (s.HasOld && (Rules.Game != PoolGame.Snooker || s.OldTurn is not (Side.A or Side.B) || (s.OldLeft & ~FullRack()) != 0 || !IsOn(s.OldOn, s.OldLeft)))
        {
            return false;
        }
        return !isPlayed || Rules.Game switch
        {
            PoolGame.EightBall or PoolGame.Blackball => Has(s.Left, PoolBalls.Eight),
            PoolGame.NineBall => Has(s.Left, 9),
            PoolGame.TenBall => Has(s.Left, 10),
            PoolGame.Snooker => Has(s.Left, PoolBalls.Black) && IsOn(s.On, s.Left) && (!s.IsTie || s.Left == PoolBalls.Bit(PoolBalls.Black)),
            PoolGame.Killer => s.Lives.A > 0 && s.Lives.B > 0,
            _ => true,
        };
    }

    private static bool IsOn(byte on, uint left) => on == OnColour ? (left & PoolBalls.Colours) == PoolBalls.Colours
        : on == OnRed ? (left & PoolBalls.Reds) != 0 : on >= PoolBalls.Yellow && on <= PoolBalls.Black && on == NextOn(left);
}
