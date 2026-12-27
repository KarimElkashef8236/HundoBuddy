using System;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

internal enum PoolTableWord : byte
{
    None = 0,
    /// <summary>I have this version and a pool table. Asks for the same when somebody is new.</summary>
    Hello = 1,
    /// <summary>I have taken a cue, or hung it up.</summary>
    Join = 2, Leave = 3,
    /// <summary>Let us play this. Then yes or not yet. The PC with the lower number in Nitrox starts what both want.</summary>
    Offer = 4, Yes = 5, No = 6, Start = 7,
    /// <summary>Let us play the other game of the hall.</summary>
    Switch = 8,
    /// <summary>I have switched the pool table off.</summary>
    Gone = 9,
    /// <summary>
    /// I have no cue and look at your balls. Said every few seconds, and when I have something new. Side: yours. Number and
    /// Kept: the match as I have it, or 0.
    /// </summary>
    LooksOn = 10,
}

/// <summary>Event 0x76: who is at the table and what they want.</summary>
internal struct PoolTableMessage
{
    public PoolTableWord Word;
    public byte Version;
    /// <summary>Of the offer that is made or answered, and of the match that starts.</summary>
    public byte Number;
    public Side Side;
    public bool DoesAsk;
    public PoolRules Rules;
    /// <summary>Who breaks. None: the coin. With Hello and Join: the end of the table where he stands, see <see cref="PoolTalk.Place"/>.</summary>
    public Side First;
    public PoolHelp Help;
    /// <summary>With <see cref="PoolTableWord.Switch"/>: the game that he wants.</summary>
    public HallKind To;
    /// <summary>The check number of a match that an alarm has cut off, or 0. When both have the same one, it goes on.</summary>
    public uint Kept;
}

/// <summary>What somebody has switched on, for the friend's board.</summary>
internal struct PoolHelp
{
    public LineHelp Line;
    public bool HasTipDot;
    public SteadyHelp Steady;
    /// <summary>My cue line may be drawn for the friend.</summary>
    public bool ShowsLine;
}

/// <summary>Event 0x77: a strike. Everything that the friend's PC needs to see the same shot.</summary>
internal struct StrikeMessage
{
    public byte Game, Shot;
    /// <summary>The cue ball, in the steps of <see cref="PoolLayout"/>. It may have been in the hand.</summary>
    public int CueX, CueY;
    public PoolStrike Strike;
    /// <summary>Of the whole match before it, with the cue ball there. When it is another one here, the sheet has to be waited for.</summary>
    public int Check;
    /// <summary>Milliseconds on the clock of the cue stream, the lowest 16 bits: when the tip met the ball.</summary>
    public int At;
}

internal enum PoolWish : byte
{
    None = 0,
    /// <summary>From whoever has the word, and done with that: a choice, the next rack, a rack given up, a called pocket, the colour.</summary>
    Choose = 1, NextRack = 2, GiveUp = 3, CallPocket = 4, NameColour = 5, Safety = 6, PushOut = 7,
    /// <summary>Questions. They change nothing until the friend says yes, or whoever has the word may do it alone.</summary>
    AskFix = 8, AskStalemate = 9, AskTakeBack = 10, AskSameAgain = 11,
    Yes = 12, No = 13, Withdraw = 14,
    /// <summary>Practice: a ball was put somewhere, taken away, and the whole table racked, undone or done again.</summary>
    PutBall = 16, TakeBall = 17, Rack = 18, Undo = 19, Redo = 20, SameShot = 21,
    /// <summary>I have missed something: send all of it.</summary>
    WantSheet = 24,
    /// <summary>The coin, thrown by the PC that has the word. <see cref="ActMessage.Who"/> has won.</summary>
    Coin = 25,
}

/// <summary>
/// Event 0x78: everything that isn't a strike. What changes the match is counted, so a lost one is noticed by the next
/// beat. A question and a wish for the PC that has the word change nothing by themselves, see <see cref="IsAsked"/>.
/// </summary>
internal struct ActMessage
{
    public byte Game, Shot, Number;
    public PoolWish Wish;
    /// <summary>Who does it, asks or answers.</summary>
    public Side Who;
    /// <summary>"Please do that, you have the word." Shot and Number are then how it stands with whoever asks.</summary>
    public bool IsAsked;
    /// <summary>The question that is answered.</summary>
    public byte About;
    public PoolChoice Choice;
    public PoolFix Fix;
    public byte Ball, Pocket;
    public PoolGame Rack;
    /// <summary>A place, in the steps of <see cref="PoolLayout"/>. With a new rack its <see cref="Seed"/>, with a question its number.</summary>
    public int X, Y;

    /// <summary>What a new rack is made from, so that both PCs lay the same one and no mail is needed for it.</summary>
    public int Seed
    {
        readonly get => (X + (1 << (PoolLayout.BitsX - 1))) | (Y + (1 << (PoolLayout.BitsY - 1))) << PoolLayout.BitsX;
        set
        {
            X = (value & ((1 << PoolLayout.BitsX) - 1)) - (1 << (PoolLayout.BitsX - 1));
            Y = (value >> PoolLayout.BitsX & ((1 << (PoolLayout.BitsY - 2)) - 1)) - (1 << (PoolLayout.BitsY - 1));
        }
    }
}

/// <summary>
/// Event 0x7A: the tip has met the cue ball again. Each message has the last three touches, so one that got lost is made
/// good by the next, and all of them come once more with the result.
/// </summary>
internal struct TouchMessage
{
    public const int Most = 3;

    public byte Game, Shot;
    /// <summary>The number of the first one here, counted from 0, and how many there are.</summary>
    public byte From, Count;
    public PoolTouch One, Two, Three;

    public PoolTouch this[int at]
    {
        readonly get => at == 0 ? One : at == 1 ? Two : Three;
        set
        {
            if (at == 0)
            {
                One = value;
            }
            else if (at == 1)
            {
                Two = value;
            }
            else
            {
                Three = value;
            }
        }
    }
}

/// <summary>Event 0x79, every two seconds and after each change: how the match stands here.</summary>
internal struct PoolBeat
{
    public byte Game, Shot, Number;
    /// <summary>Of the layout and of the judge.</summary>
    public int Lies, Judge;
    public bool IsMoving;
    /// <summary>Whose PC made the last change. When two PCs differ although they count the same, that one is right.</summary>
    public Side Author;
    /// <summary>The newest change that has arrived here, also while it waits for the balls to lie still.</summary>
    public byte HeardShot, HeardNumber;
}

/// <summary>The friend's cue, stream entry 8. Sixty times a second while it is planted, otherwise twenty.</summary>
internal struct CueMessage
{
    public V3 Tip, Way;
    public CueState State;
    public CueKind Cue;
    public bool IsLeft;
    /// <summary>Metres from the tip to the fist.</summary>
    public double Fist;
    public byte Sequence;
}

/// <summary>The friend's other hand and head, stream entry 9. While he holds the cue ball it is in that hand.</summary>
internal struct HandsMessage
{
    public V3 Bridge, Eyes;
    public bool HoldsBall, IsDown;
    public byte Ball, Sequence;
}

/// <summary>
/// All of these as bits (POOL.md 11). Like the tennis: the first four bits are the version, the last ones a check, and
/// what isn't one of ours is thrown away without a word. All bits between them have to be empty.
/// </summary>
internal static class PoolCodec
{
    public const byte Version = 2;
    /// <summary>Entries of the movement packet, beside the tennis's 5 to 7. The other cue is only for somebody who looks on.</summary>
    public const byte CueEntry = 8, HandsEntry = 9, OtherCueEntry = 10;

    /// <summary>Bits of the rules, which are in the whole sheet, too.</summary>
    internal const int RulesBits = 67;

    private const int CheckBits = 7, CheckAt = Bits.Room - CheckBits;
    private const double TipReach = 3.27675, HandReach = 3.2766, FistReach = 1.53; // Metres, at 0.1, 0.4 and 6 mm a step.
    private const int TouchPlaces = 64;

    // ---------- Who is at the table ----------

    public static Seven Pack(in PoolTableMessage message)
    {
        Bits bits = Open(message.Version == 0 ? Version : message.Version);
        bits.Put((uint)message.Word, 4);
        bits.Put(message.Number, 8);
        bits.Put((uint)message.Side, 2);
        bits.Put((uint)message.First, 2);
        bits.Put(message.DoesAsk);
        bits.Put((uint)message.To, 2);
        bits.Put((uint)message.Help.Line, 2);
        bits.Put(message.Help.HasTipDot);
        bits.Put((uint)message.Help.Steady, 2);
        bits.Put(message.Help.ShowsLine);
        PutRules(ref bits, message.Rules);
        bits.Put(message.Kept, 32);
        return Close(ref bits, PeerEvents.PoolTable, 0);
    }

    /// <summary>
    /// A friend with other messages can be told by the version, and nothing else of it is read. So the first eight bits
    /// and the check have to stay as they are in every version to come.
    /// </summary>
    public static bool TryRead(in Seven floats, out PoolTableMessage message)
    {
        message = default;
        if (!TryOpen(floats, PeerEvents.PoolTable, 0, out Bits bits, out byte version))
        {
            return false;
        }
        PoolTableMessage read = default;
        read.Version = version;
        read.Word = (PoolTableWord)bits.Take(4);
        if (read.Word is PoolTableWord.None or > PoolTableWord.LooksOn)
        {
            return false;
        }
        if (version == Version)
        {
            read.Number = (byte)bits.Take(8);
            read.Side = (Side)bits.Take(2);
            read.First = (Side)bits.Take(2);
            read.DoesAsk = bits.TakeFlag();
            read.To = (HallKind)bits.Take(2);
            read.Help.Line = (LineHelp)bits.Take(2);
            read.Help.HasTipDot = bits.TakeFlag();
            read.Help.Steady = (SteadyHelp)bits.Take(2);
            read.Help.ShowsLine = bits.TakeFlag();
            read.Rules = TakeRules(ref bits);
            read.Kept = bits.Take(32);
            bool needsRules = read.Word is PoolTableWord.Offer or PoolTableWord.Start;
            if (read.Side > Side.B || read.First > Side.B || read.To > HallKind.Pool || read.Help.Line > LineHelp.Path
                || read.Help.Steady > SteadyHelp.Lock
                || (needsRules && !IsSane(read.Rules)) || !IsClosed(ref bits))
            {
                return false;
            }
        }
        message = read;
        return true;
    }

    private static void PutRules(ref Bits bits, in PoolRules rules)
    {
        bits.Put((uint)rules.Game, 4);
        bits.Put((uint)rules.Table, 3);
        bits.Put((uint)rules.Cloth, 2);
        bits.Put((uint)rules.Calls, 1);
        bits.Put((uint)rules.Order, 2);
        bits.Put((uint)rules.Miss, 2);
        bits.Put(rules.RaceA, 4);
        bits.Put(rules.RaceB, 4);
        bits.Put(rules.StartA, 7);
        bits.Put(rules.StartB, 7);
        bits.Put(rules.TargetA, 8);
        bits.Put(rules.TargetB, 8);
        bits.Put(rules.LivesA, 3);
        bits.Put(rules.LivesB, 3);
        bits.Put(rules.Reds, 4);
        bits.Put(rules.IsLineAfterFoul);
        bits.Put(rules.HasThreeFouls);
        bits.Put(rules.HasThreeBall);
        bits.Put(rules.HasExtraLife);
        bits.Put(rules.IsStrict);
    }

    private static PoolRules TakeRules(ref Bits bits) => new()
    {
        Game = (PoolGame)bits.Take(4), Table = (TableSize)bits.Take(3), Cloth = (ClothSpeed)bits.Take(2), Calls = (CallRule)bits.Take(1),
        Order = (BreakOrder)bits.Take(2), Miss = (MissRule)bits.Take(2), RaceA = (byte)bits.Take(4), RaceB = (byte)bits.Take(4),
        StartA = (byte)bits.Take(7), StartB = (byte)bits.Take(7), TargetA = (byte)bits.Take(8), TargetB = (byte)bits.Take(8),
        LivesA = (byte)bits.Take(3), LivesB = (byte)bits.Take(3), Reds = (byte)bits.Take(4), IsLineAfterFoul = bits.TakeFlag(),
        HasThreeFouls = bits.TakeFlag(), HasThreeBall = bits.TakeFlag(), HasExtraLife = bits.TakeFlag(), IsStrict = bits.TakeFlag(),
    };

    /// <summary>The same bits in a sheet.</summary>
    internal static void Write(BitBook to, in PoolRules rules)
    {
        Bits bits = default;
        PutRules(ref bits, rules);
        Copy(bits, to, RulesBits);
    }

    /// <summary>What an event holds, in a sheet. Up to 128 bits.</summary>
    private static void Copy(in Bits from, BitBook to, int bits)
    {
        to.Put(from.Low, Math.Min(64, bits));
        to.Put(from.Middle, Math.Max(0, bits - 64));
    }

    private static Bits Copy(BitBook from, int bits)
    {
        Bits read = default;
        read.Low = from.TakeLong(Math.Min(64, bits));
        read.Middle = from.TakeLong(Math.Max(0, bits - 64));
        return read;
    }

    internal static bool TryRead(BitBook from, out PoolRules rules)
    {
        Bits bits = Copy(from, RulesBits);
        rules = TakeRules(ref bits);
        return !from.IsPastEnd && IsSane(rules);
    }

    /// <summary>Whether a match can be played like that. It comes from another PC, so it can be anything.</summary>
    internal static bool IsSane(in PoolRules rules) =>
        rules.Game <= PoolGame.Practice && rules.Table <= TableSize.Carom10 && rules.Cloth <= ClothSpeed.Fast && rules.Order <= BreakOrder.Loser
        && rules.Miss <= MissRule.Full && TablePlan.Fits(rules.Game, rules.Table) && rules.RaceA > 0 && rules.RaceB > 0
        && (rules.Game != PoolGame.Straight || (rules.TargetA > 0 && rules.TargetB > 0))
        && (rules.Game != PoolGame.Killer || (rules.LivesA > 0 && rules.LivesB > 0))
        && (rules.Game != PoolGame.Snooker || rules.Reds is 6 or 10 or 15);

    // ---------- The match ----------

    /// <param name="type">PoolSeen: for somebody who only looks on. Whoever plays doesn't read it then.</param>
    public static Seven Pack(in StrikeMessage message, byte type = PeerEvents.PoolStrike)
    {
        Bits bits = Open(Version);
        bits.Put(message.Game, 8);
        bits.Put(message.Shot, 8);
        PutPlace(ref bits, message.CueX, message.CueY);
        Put(ref bits, message.Strike);
        bits.Put((uint)message.Check, 16);
        bits.Put((uint)message.At, 16);
        return Close(ref bits, type, 0);
    }

    public static bool TryRead(in Seven floats, out StrikeMessage message, byte type = PeerEvents.PoolStrike)
    {
        message = default;
        if (!TryOpen(floats, type, 0, out Bits bits, out byte version) || version != Version)
        {
            return false;
        }
        StrikeMessage read = default;
        read.Game = (byte)bits.Take(8);
        read.Shot = (byte)bits.Take(8);
        TakePlace(ref bits, out read.CueX, out read.CueY);
        read.Strike = TakeStrike(ref bits);
        read.Check = (int)bits.Take(16);
        read.At = (int)bits.Take(16);
        if (!IsSane(read.Strike) || !IsClosed(ref bits))
        {
            return false;
        }
        message = read;
        return true;
    }

    private const int StrikeBits = PoolStrike.WayBits + PoolStrike.SpeedBits + PoolStrike.LiftBits + 2 * PoolStrike.OffsetBits
        + PoolStrike.WornBits + 3;

    private static void Put(ref Bits bits, in PoolStrike strike)
    {
        bits.Put((uint)strike.Around, PoolStrike.WayBits);
        bits.Put((uint)strike.Speed, PoolStrike.SpeedBits);
        bits.Put((uint)strike.Lift, PoolStrike.LiftBits);
        PutOffsets(ref bits, strike.Side, strike.High);
        bits.Put((uint)strike.Worn, PoolStrike.WornBits);
        bits.Put((uint)strike.Cue, 2);
        bits.Put(strike.HasSecondTouch);
    }

    private static PoolStrike TakeStrike(ref Bits bits)
    {
        PoolStrike strike = default;
        strike.Around = (int)bits.Take(PoolStrike.WayBits);
        strike.Speed = (int)bits.Take(PoolStrike.SpeedBits);
        strike.Lift = (int)bits.Take(PoolStrike.LiftBits);
        TakeOffsets(ref bits, out strike.Side, out strike.High);
        strike.Worn = (int)bits.Take(PoolStrike.WornBits);
        strike.Cue = (CueKind)bits.Take(2);
        strike.HasSecondTouch = bits.TakeFlag();
        return strike;
    }

    /// <summary>The numbers that <see cref="PoolStrike.Round"/> never makes: a cue that doesn't move, stands upright, or is outside.</summary>
    private static bool IsSane(in PoolStrike strike) =>
        strike.Speed > 0 && strike.Lift < (1 << PoolStrike.LiftBits) - 1 && IsOffset(strike.Side) && IsOffset(strike.High);

    private static bool IsOffset(int steps) => steps > -(1 << (PoolStrike.OffsetBits - 1));

    private static void PutOffsets(ref Bits bits, int side, int high)
    {
        bits.Put((uint)(side + (1 << (PoolStrike.OffsetBits - 1))), PoolStrike.OffsetBits);
        bits.Put((uint)(high + (1 << (PoolStrike.OffsetBits - 1))), PoolStrike.OffsetBits);
    }

    private static void TakeOffsets(ref Bits bits, out int side, out int high)
    {
        side = (int)bits.Take(PoolStrike.OffsetBits) - (1 << (PoolStrike.OffsetBits - 1));
        high = (int)bits.Take(PoolStrike.OffsetBits) - (1 << (PoolStrike.OffsetBits - 1));
    }

    private static void PutPlace(ref Bits bits, int x, int y)
    {
        bits.Put((uint)(x + (1 << (PoolLayout.BitsX - 1))), PoolLayout.BitsX);
        bits.Put((uint)(y + (1 << (PoolLayout.BitsY - 1))), PoolLayout.BitsY);
    }

    private static void TakePlace(ref Bits bits, out int x, out int y)
    {
        x = (int)bits.Take(PoolLayout.BitsX) - (1 << (PoolLayout.BitsX - 1));
        y = (int)bits.Take(PoolLayout.BitsY) - (1 << (PoolLayout.BitsY - 1));
    }

    internal static void Write(BitBook to, in PoolStrike strike)
    {
        Bits bits = default;
        Put(ref bits, strike);
        Copy(bits, to, StrikeBits);
    }

    internal static bool TryRead(BitBook from, out PoolStrike strike)
    {
        Bits bits = Copy(from, StrikeBits);
        strike = TakeStrike(ref bits);
        return !from.IsPastEnd && IsSane(strike);
    }

    private const int TouchBits = PoolTouch.TimeBits + PoolTouch.SpeedBits + 2 * PoolTouch.OffsetBits;

    private static void Put(ref Bits bits, in PoolTouch touch)
    {
        bits.Put((uint)touch.Time, PoolTouch.TimeBits);
        bits.Put((uint)touch.Speed, PoolTouch.SpeedBits);
        PutOffsets(ref bits, touch.Side, touch.High);
    }

    private static PoolTouch TakeTouch(ref Bits bits)
    {
        PoolTouch touch = default;
        touch.Time = (int)bits.Take(PoolTouch.TimeBits);
        touch.Speed = (int)bits.Take(PoolTouch.SpeedBits);
        TakeOffsets(ref bits, out touch.Side, out touch.High);
        return touch;
    }

    internal static void Write(BitBook to, in PoolTouch touch)
    {
        Bits bits = default;
        Put(ref bits, touch);
        Copy(bits, to, TouchBits);
    }

    internal static bool TryRead(BitBook from, out PoolTouch touch)
    {
        Bits bits = Copy(from, TouchBits);
        touch = TakeTouch(ref bits);
        return !from.IsPastEnd && IsOffset(touch.Side) && IsOffset(touch.High);
    }

    /// <param name="data">The byte of the event: three touches fill the rest to the last bit, so their number goes there.</param>
    public static Seven Pack(in TouchMessage message, out byte data, byte type = PeerEvents.PoolTouches)
    {
        data = (byte)(message.From * 4 + message.Count);
        Bits bits = Open(Version);
        bits.Put(message.Game, 8);
        bits.Put(message.Shot, 8);
        for (int i = 0; i < message.Count; i++)
        {
            Put(ref bits, message[i]);
        }
        return Close(ref bits, type, data);
    }

    public static bool TryRead(byte data, in Seven floats, out TouchMessage message, byte type = PeerEvents.PoolTouches)
    {
        message = default;
        int count = data & 3;
        if (count == 0 || !TryOpen(floats, type, data, out Bits bits, out byte version) || version != Version)
        {
            return false;
        }
        TouchMessage read = default;
        read.From = (byte)(data / 4);
        read.Count = (byte)count;
        read.Game = (byte)bits.Take(8);
        read.Shot = (byte)bits.Take(8);
        for (int i = 0; i < count; i++)
        {
            PoolTouch touch = TakeTouch(ref bits);
            if (!IsOffset(touch.Side) || !IsOffset(touch.High))
            {
                return false;
            }
            read[i] = touch;
        }
        if (read.From + count > TouchPlaces || !IsClosed(ref bits))
        {
            return false;
        }
        message = read;
        return true;
    }

    public static Seven Pack(in ActMessage message)
    {
        Bits bits = Open(Version);
        bits.Put(message.Game, 8);
        bits.Put(message.Shot, 8);
        bits.Put(message.Number, 8);
        bits.Put((uint)message.Wish, 5);
        bits.Put((uint)message.Who, 2);
        bits.Put(message.IsAsked);
        bits.Put(message.About, 5);
        bits.Put((uint)message.Choice, 6);
        bits.Put((uint)message.Fix, 2);
        bits.Put(message.Ball, 5);
        bits.Put(message.Pocket, 3);
        bits.Put((uint)message.Rack, 4);
        PutPlace(ref bits, message.X, message.Y);
        return Close(ref bits, PeerEvents.PoolAct, 0);
    }

    public static bool TryRead(in Seven floats, out ActMessage message)
    {
        message = default;
        if (!TryOpen(floats, PeerEvents.PoolAct, 0, out Bits bits, out byte version) || version != Version)
        {
            return false;
        }
        ActMessage read = default;
        read.Game = (byte)bits.Take(8);
        read.Shot = (byte)bits.Take(8);
        read.Number = (byte)bits.Take(8);
        read.Wish = (PoolWish)bits.Take(5);
        read.Who = (Side)bits.Take(2);
        read.IsAsked = bits.TakeFlag();
        read.About = (byte)bits.Take(5);
        read.Choice = (PoolChoice)bits.Take(6);
        read.Fix = (PoolFix)bits.Take(2);
        read.Ball = (byte)bits.Take(5);
        read.Pocket = (byte)bits.Take(3);
        read.Rack = (PoolGame)bits.Take(4);
        TakePlace(ref bits, out read.X, out read.Y);
        if (!IsWish(read.Wish) || !(read.Who is Side.A or Side.B) || (read.Choice & (read.Choice - 1)) != 0 || read.Fix > PoolFix.PlayAgain
            || read.Ball >= PoolBalls.Most || read.Rack > PoolGame.Practice || !IsClosed(ref bits))
        {
            return false;
        }
        message = read;
        return true;
    }

    private static bool IsWish(PoolWish wish) =>
        wish is (>= PoolWish.Choose and <= PoolWish.Withdraw) or (>= PoolWish.PutBall and <= PoolWish.SameShot)
            or PoolWish.WantSheet or PoolWish.Coin;

    public static Seven Pack(in PoolBeat message)
    {
        Bits bits = Open(Version);
        bits.Put(message.Game, 8);
        bits.Put(message.Shot, 8);
        bits.Put(message.Number, 8);
        bits.Put((uint)message.Lies, 16);
        bits.Put((uint)message.Judge, 16);
        bits.Put(message.IsMoving);
        bits.Put((uint)message.Author, 2);
        bits.Put(message.HeardShot, 8);
        bits.Put(message.HeardNumber, 8);
        return Close(ref bits, PeerEvents.PoolBeat, 0);
    }

    public static bool TryRead(in Seven floats, out PoolBeat message)
    {
        message = default;
        if (!TryOpen(floats, PeerEvents.PoolBeat, 0, out Bits bits, out byte version) || version != Version)
        {
            return false;
        }
        PoolBeat read = default;
        read.Game = (byte)bits.Take(8);
        read.Shot = (byte)bits.Take(8);
        read.Number = (byte)bits.Take(8);
        read.Lies = (int)bits.Take(16);
        read.Judge = (int)bits.Take(16);
        read.IsMoving = bits.TakeFlag();
        read.Author = (Side)bits.Take(2);
        read.HeardShot = (byte)bits.Take(8);
        read.HeardNumber = (byte)bits.Take(8);
        if (read.Author > Side.B || !IsClosed(ref bits))
        {
            return false;
        }
        message = read;
        return true;
    }

    // ---------- The friend's cue and hands ----------

    public static Seven Pack(in CueMessage message, byte entry = CueEntry)
    {
        Bits bits = Open(Version);
        bits.Put(message.Sequence, 8);
        bits.PutThree(message.Tip, TipReach, 16);
        bits.PutThree(message.Way, 1.0, 15);
        bits.Put((uint)message.State, 3);
        bits.Put(message.IsLeft);
        bits.PutNumber(message.Fist, 0.0, FistReach, 8);
        bits.Put((uint)message.Cue, 2);
        return Close(ref bits, entry, 0);
    }

    public static bool TryRead(in Seven floats, out CueMessage message, byte entry = CueEntry)
    {
        message = default;
        if (!TryOpen(floats, entry, 0, out Bits bits, out byte version) || version != Version)
        {
            return false;
        }
        CueMessage read = default;
        read.Sequence = (byte)bits.Take(8);
        read.Tip = bits.TakeThree(TipReach, 16);
        read.Way = bits.TakeThree(1.0, 15);
        read.State = (CueState)bits.Take(3);
        read.IsLeft = bits.TakeFlag();
        read.Fist = bits.TakeNumber(0.0, FistReach, 8);
        read.Cue = (CueKind)bits.Take(2);
        double length = read.Way.Len;
        if (read.State > CueState.Lost || read.Cue > CueKind.Jump || !(length > 0.9 && length < 1.1) || !IsClosed(ref bits))
        {
            return false;
        }
        read.Way *= 1.0 / length;
        message = read;
        return true;
    }

    public static Seven Pack(in HandsMessage message)
    {
        Bits bits = Open(Version);
        bits.Put(message.Sequence, 8);
        bits.PutThree(message.Bridge, HandReach, 14);
        bits.PutThree(message.Eyes, HandReach, 14);
        bits.Put(message.HoldsBall);
        bits.Put(message.Ball, 5);
        bits.Put(message.IsDown);
        return Close(ref bits, HandsEntry, 0);
    }

    public static bool TryRead(in Seven floats, out HandsMessage message)
    {
        message = default;
        if (!TryOpen(floats, HandsEntry, 0, out Bits bits, out byte version) || version != Version)
        {
            return false;
        }
        HandsMessage read = default;
        read.Sequence = (byte)bits.Take(8);
        read.Bridge = bits.TakeThree(HandReach, 14);
        read.Eyes = bits.TakeThree(HandReach, 14);
        read.HoldsBall = bits.TakeFlag();
        read.Ball = (byte)bits.Take(5);
        read.IsDown = bits.TakeFlag();
        if (read.Ball >= PoolBalls.Most || !IsClosed(ref bits))
        {
            return false;
        }
        message = read;
        return true;
    }

    // ---------- What all of them share ----------

    private static Bits Open(byte version)
    {
        Bits bits = default;
        bits.Put(version, 4);
        return bits;
    }

    private static Seven Close(ref Bits bits, byte type, byte data)
    {
        bits.At = CheckAt;
        bits.Put(Sum(bits, type, data), CheckBits);
        return bits.ToFloats();
    }

    private static bool TryOpen(in Seven floats, byte type, byte data, out Bits bits, out byte version)
    {
        version = 0;
        if (!Bits.TryFrom(floats, out bits))
        {
            return false;
        }
        bits.At = CheckAt;
        if (bits.Take(CheckBits) != Sum(bits, type, data))
        {
            return false;
        }
        bits.At = 0;
        version = (byte)bits.Take(4);
        return true;
    }

    /// <summary>Everything between what was read and the check is empty.</summary>
    private static bool IsClosed(ref Bits bits)
    {
        while (bits.At < CheckAt)
        {
            if (bits.Take(Math.Min(32, CheckAt - bits.At)) != 0)
            {
                return false;
            }
        }
        return bits.At == CheckAt;
    }

    /// <summary>
    /// CRC-7 (x^7 + x^3 + 1) over the type, the data byte and every bit before the check. So an entry of one kind is never
    /// taken for another, and a few wrong bits next to each other are always seen.
    /// </summary>
    private static uint Sum(Bits bits, byte type, byte data)
    {
        uint sum = 0x7F;
        Add(ref sum, type, 8);
        Add(ref sum, data, 8);
        bits.At = 0;
        while (bits.At < CheckAt)
        {
            int count = Math.Min(32, CheckAt - bits.At);
            Add(ref sum, bits.Take(count), count);
        }
        return sum;
    }

    private static void Add(ref uint sum, uint value, int count)
    {
        for (int i = 0; i < count; i++)
        {
            uint top = (sum >> 6 ^ value >> i) & 1;
            sum = (sum << 1 & 0x7F) ^ (top != 0 ? 0x09u : 0u);
        }
    }
}
