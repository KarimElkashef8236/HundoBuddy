using System;
using System.Collections.Generic;
using System.Reflection;
using HundoBuddy;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>Messages: there and back, and what is thrown away.</summary>
internal static class PoolCodecTests
{
    private const int Many = 2000;

    private static readonly Random Chance = new(76);

    /// <summary>One kind of message: packs one of a random content, and says whether it came back the same.</summary>
    private sealed class Kind
    {
        public string Name;
        public Func<Seven> Pack;     // A new one each time.
        public Func<Seven, bool> IsRead, IsSame; // Is: the last one that was packed.
    }

    private static byte _data; // Of the last touches: they need the data byte of the event as well.

    public static void Run()
    {
        ThereAndBack();
        Refused();
        Versions();
        Sheets();
        Facts();
        Plain();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("pool messages: " + name, ok, detail);

    private static T Any<T>(int count) where T : Enum => (T)Enum.ToObject(typeof(T), Chance.Next(count));

    private static bool Coin => Chance.Next(2) == 0;

    private static byte Byte => (byte)Chance.Next(256);

    private static int Signed(int bits) => Chance.Next(1 << bits) - (1 << (bits - 1));

    private static int Offset => Chance.Next((1 << PoolStrike.OffsetBits) - 1) - (1 << (PoolStrike.OffsetBits - 1)) + 1;

    private static PoolRules SomeRules()
    {
        PoolRules rules = PoolRules.Usual(Any<PoolGame>(9), Any<MatchLength>(3));
        rules.Cloth = Any<ClothSpeed>(3);
        rules.Calls = Any<CallRule>(2);
        rules.Order = Any<BreakOrder>(3);
        rules.Miss = Any<MissRule>(3);
        rules.RaceA = (byte)(1 + Chance.Next(15));
        rules.StartB = (byte)Chance.Next(128);
        rules.TargetA = (byte)(1 + Chance.Next(255));
        rules.LivesB = (byte)(1 + Chance.Next(7));
        rules.Reds = rules.Reds == 0 ? (byte)0 : new byte[] { 6, 10, 15 }[Chance.Next(3)];
        rules.IsLineAfterFoul = Coin;
        rules.HasThreeBall = Coin;
        rules.IsStrict = Coin;
        rules.HasThreeFouls = Coin;
        rules.HasExtraLife = Coin;
        rules.RaceB = (byte)(1 + Chance.Next(15));
        rules.StartA = (byte)Chance.Next(128);
        rules.TargetB = (byte)(1 + Chance.Next(255));
        rules.LivesA = (byte)(1 + Chance.Next(7));
        return Fill(rules, "Game", "Table", "Cloth", "Calls", "Order", "Miss", "RaceA", "RaceB", "StartA", "StartB", "TargetA", "TargetB", "LivesA",
            "LivesB", "Reds", "IsLineAfterFoul", "HasThreeFouls", "HasThreeBall", "HasExtraLife", "IsStrict");
    }

    /// <summary>
    /// Gives a random value to each field that this test doesn't know. When somebody adds one and doesn't send it, the two
    /// PCs would compute different shots without a word. Like this the test says so.
    /// </summary>
    private static T Fill<T>(T thing, params string[] known) where T : struct
    {
        object all = thing;
        foreach (FieldInfo field in typeof(T).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (Array.IndexOf(known, field.Name) < 0)
            {
                object value = field.FieldType == typeof(bool) ? Coin : field.FieldType == typeof(double) ? Chance.Next(1, 100)
                    : field.FieldType == typeof(float) ? (float)Chance.Next(1, 100) : (byte)Chance.Next(1, 100);
                field.SetValue(all, field.FieldType.IsEnum ? Enum.ToObject(field.FieldType, 1) : Convert.ChangeType(value, field.FieldType));
            }
        }
        return (T)all;
    }

    private static PoolStrike SomeStrike() => Fill(new PoolStrike
    {
        Around = Chance.Next(1 << PoolStrike.WayBits), Speed = 1 + Chance.Next((1 << PoolStrike.SpeedBits) - 1),
        Lift = Chance.Next((1 << PoolStrike.LiftBits) - 1), Side = Offset, High = Offset, Cue = Any<CueKind>(4), HasSecondTouch = Coin,
        Worn = Chance.Next(1 << PoolStrike.WornBits),
    }, "Around", "Speed", "Lift", "Side", "High", "Worn", "Cue", "HasSecondTouch");

    private static PoolTouch SomeTouch() => new()
    {
        Time = Chance.Next(1 << PoolTouch.TimeBits), Speed = Chance.Next(1 << PoolTouch.SpeedBits), Side = Offset, High = Offset,
    };

    private static Kind Of<T>(string name, Func<T> some, Func<T, Seven> pack, TryReadOne<T> read, Func<T, T, bool> isSame = null) where T : struct
    {
        T last = default;
        return new Kind
        {
            Name = name,
            Pack = () => pack(last = some()),
            IsRead = floats => read(floats, out _),
            IsSame = floats => read(floats, out T back) && (isSame != null ? isSame(last, back) : last.Equals(back)),
        };
    }

    private delegate bool TryReadOne<T>(in Seven floats, out T message);

    private static readonly List<Kind> All = new()
    {
        Of("table", () => new PoolTableMessage
        {
            Word = (PoolTableWord)(1 + Chance.Next(10)), Version = PoolCodec.Version, Number = Byte, Side = Any<Side>(3),
            First = Any<Side>(3), DoesAsk = Coin,
            To = Any<HallKind>(3), Kept = (uint)Chance.Next(), Rules = SomeRules(),
            Help = new PoolHelp { Line = Any<LineHelp>(3), HasTipDot = Coin, Steady = Any<SteadyHelp>(3), ShowsLine = Coin },
        }, one => PoolCodec.Pack(one), (in Seven floats, out PoolTableMessage back) =>
            PoolCodec.TryRead(floats, out back) && back.Version == PoolCodec.Version),
        Of("strike", () => new StrikeMessage
        {
            Game = Byte, Shot = Byte, CueX = Signed(PoolLayout.BitsX), CueY = Signed(PoolLayout.BitsY), Strike = SomeStrike(),
            Check = Chance.Next(1 << 16),
            At = Chance.Next(1 << 16),
        }, one => PoolCodec.Pack(one), (in Seven floats, out StrikeMessage back) => PoolCodec.TryRead(floats, out back)),
        Of("act", () => new ActMessage
        {
            Game = Byte, Shot = Byte, Number = Byte, Wish = (PoolWish)(1 + Chance.Next(14)), Who = Coin ? Side.A : Side.B, IsAsked = Coin,
            About = (byte)Chance.Next(26), Choice = (PoolChoice)(1 << Chance.Next(6)), Fix = Any<PoolFix>(3), Ball = (byte)Chance.Next(22),
            Pocket = (byte)Chance.Next(8), Rack = Any<PoolGame>(9), Seed = Chance.Next(),
        }, one => PoolCodec.Pack(one), PoolCodec.TryRead),
        Of("beat", () => new PoolBeat
        {
            Game = Byte, Shot = Byte, Number = Byte, Lies = Chance.Next(1 << 16), Judge = Chance.Next(1 << 16), IsMoving = Coin,
            Author = Any<Side>(3),
            HeardShot = Byte, HeardNumber = Byte,
        }, one => PoolCodec.Pack(one), PoolCodec.TryRead),
        Of("touches", () =>
        {
            var some = new TouchMessage { Game = Byte, Shot = Byte, Count = (byte)(1 + Chance.Next(3)), From = (byte)Chance.Next(60) };
            for (int i = 0; i < some.Count; i++)
            {
                some[i] = SomeTouch();
            }
            return some;
        }, one => PoolCodec.Pack(one, out _data), (in Seven floats, out TouchMessage back) => PoolCodec.TryRead(_data, floats, out back)),
        Of("cue", () => new CueMessage
        {
            Tip = new V3(Number(3), Number(3), Number(1)), Way = Way(), State = Any<CueState>(5), IsLeft = Coin,
            Fist = 1.5 * Chance.NextDouble(), Sequence = Byte, Cue = Any<CueKind>(3),
        }, one => PoolCodec.Pack(one), (in Seven floats, out CueMessage back) => PoolCodec.TryRead(floats, out back),
            (a, b) => Far(a.Tip, b.Tip) < 0.0001 && Far(a.Way, b.Way) < 0.0001
            && a.State == b.State && a.IsLeft == b.IsLeft && Math.Abs(a.Fist - b.Fist) < 0.0031 && a.Sequence == b.Sequence && a.Cue == b.Cue),
        Of("hands", () => new HandsMessage
        {
            Bridge = new V3(Number(3), Number(3), Number(2)), Eyes = new V3(Number(3), Number(3), Number(2)), HoldsBall = Coin, IsDown = Coin,
            Ball = (byte)Chance.Next(22), Sequence = Byte,
        }, one => PoolCodec.Pack(one), PoolCodec.TryRead, (a, b) => Far(a.Bridge, b.Bridge) < 0.0008 && Far(a.Eyes, b.Eyes) < 0.0008
            && a.HoldsBall == b.HoldsBall && a.IsDown == b.IsDown && a.Ball == b.Ball && a.Sequence == b.Sequence),
    };

    private static double Number(double most) => most * (2 * Chance.NextDouble() - 1);

    private static V3 Way()
    {
        var way = new V3(Number(1), Number(1), Number(1));
        return way.Len > 0.1 ? way * (1 / way.Len) : new V3(0, 1, 0);
    }

    private static double Far(V3 a, V3 b) => (a - b).Len;

    private static void ThereAndBack()
    {
        string bad = "";
        foreach (Kind kind in All)
        {
            int same = 0;
            for (int i = 0; i < Many; i++)
            {
                same += kind.IsSame(kind.Pack()) ? 1 : 0;
            }
            bad += same == Many ? "" : $"{kind.Name} {same} of {Many} ";
        }
        Check($"{All.Count} kinds come back as they were sent", bad.Length == 0, bad.Length == 0 ? $"{Many} of each" : bad);
        // The largest seed that a random number can be, and the smallest one.
        bool isKept = true;
        foreach (int seed in new[] { 0, 1, int.MaxValue, 0x40000000, 0x3FFFFFFF, 12345678 })
        {
            isKept &= new ActMessage { Seed = seed }.Seed == seed;
        }
        Check("a rack's seed fits into the place of a ball", isKept);
    }

    private static float Get(in Seven f, int at) => at switch { 0 => f.A, 1 => f.B, 2 => f.C, 3 => f.D, 4 => f.E, 5 => f.F, _ => f.G };

    private static float Whole(uint bits) => BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);

    private static Seven With(Seven f, int at, float value)
    {
        switch (at)
        {
            case 0: f.A = value; break;
            case 1: f.B = value; break;
            case 2: f.C = value; break;
            case 3: f.D = value; break;
            case 4: f.E = value; break;
            case 5: f.F = value; break;
            default: f.G = value; break;
        }
        return f;
    }

    private static void Refused()
    {
        int flipped = 0, asAnother = 0, junk = 0, strange = 0;
        foreach (Kind kind in All)
        {
            for (int i = 0; i < 40; i++)
            {
                Seven good = kind.Pack();
                for (int bit = 0; bit < Bits.Room; bit++)
                {
                    int number = (int)Get(good, bit / 24) ^ 1 << (bit % 24);
                    flipped += kind.IsRead(With(good, bit / 24, number)) ? 1 : 0;
                }
                foreach (Kind other in All)
                {
                    asAnother += other != kind && other.IsRead(good) ? 1 : 0;
                }
                foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f, 0.5f, 16777216f, float.MaxValue })
                {
                    strange += kind.IsRead(With(good, i % 7, value)) ? 1 : 0;
                }
            }
            for (int i = 0; i < 20000; i++)
            {
                var random = new Seven();
                for (int at = 0; at < 7; at++)
                {
                    random = With(random, at, Chance.Next(1 << 24));
                }
                junk += kind.IsRead(random) ? 1 : 0;
            }
            strange += kind.IsRead(default) ? 1 : 0;
        }
        Check("one wrong bit, and it isn't read", flipped == 0, $"{flipped} of {All.Count * 40 * Bits.Room} were");
        Check("one kind is never taken for another", asAnother <= 14, $"{asAnother} of {All.Count * (All.Count - 1) * 40} were");
        Check("what isn't a whole number is no message", strange == 0, $"{strange} were");
        Check("of random numbers almost none is a message", junk < 20, $"{junk} of {All.Count * 20000} were");
    }

    private static void Versions()
    {
        var hello = new PoolTableMessage { Word = PoolTableWord.Hello, Version = PoolCodec.Version + 1, Number = 77 };
        bool isTold = PoolCodec.TryRead(PoolCodec.Pack(hello), out PoolTableMessage heard);
        Check("a newer friend is known by the version, and nothing else of him is believed",
            isTold && heard.Version == PoolCodec.Version + 1 && heard.Word == PoolTableWord.Hello && heard.Number == 0);
        // The first four bits of each message are its version.
        int read = 0;
        foreach (Kind kind in All)
        {
            Seven floats = kind.Pack();
            read += kind.Name != "table" && kind.IsRead(With(floats, 0, (int)floats.A ^ 3)) ? 1 : 0;
        }
        Check("no other message of another version is read", read == 0, $"{read} were");
        // Said by 0.8.0 itself: hello, start, his cue, his hands and a strike.
        Seven Said(params uint[] whole) => new()
        {
            A = Whole(whole[0]), B = Whole(whole[1]), C = Whole(whole[2]), D = Whole(whole[3]), E = Whole(whole[4]), F = Whole(whole[5]), G = Whole(whole[6]),
        };
        bool isHello = PoolCodec.TryRead(Said(0x49C82888, 0x4B1A1000, 0x4AC80002, 0x4AA66CC8, 0x429A0000, 0, 0x4B040000), out PoolTableMessage old);
        bool isStart = PoolCodec.TryRead(Said(0x49C82B88, 0x4B1A1000, 0x4AC80002, 0x4AA66CC8, 0x429A0000, 0, 0x4B540000), out PoolTableMessage start);
        bool isMore = PoolCodec.TryRead(Said(0x4A7A0244, 0x4B087D08, 0x4B7FF8BB, 0x480001C0, 0x49B72800, 0, 0x4A580000), out CueMessage _)
            || PoolCodec.TryRead(Said(0x497A0910, 0x4B6D87D2, 0x49270E20, 0x4B138A00, 0, 0, 0x4B000000), out HandsMessage _)
            || PoolCodec.TryRead(Said(0x4B002031, 0x455CD000, 0x41800000, 0x45000000, 0x48802000, 0x4B200000, 0x4B080000), out StrikeMessage _);
        Check("a friend with 0.8.0 is known by the version, and neither his cue nor his strikes are read", isHello && old.Version == 1 && old.Word == PoolTableWord.Hello
            && old.Number == 0 && isStart && start.Version == 1 && start.Word == PoolTableWord.Start && start.Number == 0 && !isMore, $"{old.Version} {old.Word} {start.Word}");
        // What is sent for somebody who only looks on is never read by a match, and the other way round.
        StrikeMessage strike = default;
        strike.Strike.Speed = 5;
        TouchMessage touches = default;
        touches.Count = 1;
        Seven seen = PoolCodec.Pack(strike, PeerEvents.PoolSeen), seenTouches = PoolCodec.Pack(touches, out byte data, PeerEvents.PoolSeen);
        Check("a strike for an onlooker isn't one for a player", PoolCodec.TryRead(seen, out StrikeMessage _, PeerEvents.PoolSeen)
            && !PoolCodec.TryRead(seen, out StrikeMessage _) && !PoolCodec.TryRead(PoolCodec.Pack(strike), out StrikeMessage _, PeerEvents.PoolSeen)
            && PoolCodec.TryRead(data, seenTouches, out TouchMessage _, PeerEvents.PoolSeen) && !PoolCodec.TryRead(data, seenTouches, out TouchMessage _));
        // Somebody with 0.7.0 gets these packets, too. The bats have 5 to 7, the hands and their voices 2 to 4.
        bool isOurs = true, isTennis = false;
        foreach (byte entry in new[] { PoolCodec.CueEntry, PoolCodec.HandsEntry, PoolCodec.OtherCueEntry })
        {
            byte[] id = HandCodec.PoseId(entry, 4711);
            isOurs &= NitroxBridge.Pool.TryReadId(id, out byte type, out ushort sender) && type == entry && sender == 4711;
            isTennis |= NitroxBridge.Tennis.TryReadId(id, out _, out _);
        }
        for (byte entry = 0; entry < 32; entry++)
        {
            isOurs &= entry is >= PoolCodec.CueEntry and <= PoolCodec.OtherCueEntry || !NitroxBridge.Pool.TryReadId(HandCodec.PoseId(entry, 1), out _, out _);
        }
        Check("cue and hands have ids that nobody else takes", isOurs && !isTennis);
        var numbers = new HashSet<byte>();
        bool isAlone = true;
        foreach (FieldInfo field in typeof(PeerEvents).GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
        {
            isAlone &= !field.IsLiteral || field.FieldType != typeof(byte) || numbers.Add((byte)field.GetRawConstantValue());
        }
        Check("no two events have the same number", isAlone && numbers.Contains(PeerEvents.PoolTouches), $"{numbers.Count} events");
    }

    // ---------- Mail ----------

    private static PoolLayout SomeLayout(int balls)
    {
        var layout = new PoolLayout();
        for (int i = 0; i < balls; i++)
        {
            int ball = Chance.Next(PoolBalls.Most);
            layout.X[ball] = Signed(PoolLayout.BitsX);
            layout.Y[ball] = Signed(PoolLayout.BitsY);
            layout.On |= PoolBalls.Bit(ball);
        }
        return layout;
    }

    private static uint SomeBalls => Coin ? 0 : (uint)Chance.Next(1 << PoolBalls.Most);

    private static PoolFacts SomeFacts()
    {
        var facts = new PoolFacts
        {
            First = SomeBalls, Driven = SomeBalls, Over = SomeBalls, Potted = SomeBalls & ~1u, Off = SomeBalls, Plain = SomeBalls,
            Jumped = SomeBalls,
            JumpedEarly = SomeBalls, Moved = SomeBalls, Touched = SomeBalls, TouchingBefore = SomeBalls, TouchingAfter = SomeBalls,
            IsBehindLine = Coin, HasRailAfter = Coin, HasAnyRail = Coin, IsCueBallPotted = Coin, IsCueBallOff = Coin, IsDouble = Coin,
            IsPush = Coin,
            IsLate = Coin, CueRailsAfter = Byte, CalledBall = (byte)Chance.Next(22), CalledPocket = (byte)Chance.Next(8), IsSafety = Coin,
            IsPushOut = Coin, Aim = (byte)Chance.Next(22), SightBefore = (byte)Chance.Next(4), SightAfter = (byte)Chance.Next(4),
            HiddenBy = (byte)Chance.Next(22), TakenSpots = (byte)Chance.Next(64), LastBallAt = Any<NearRack>(5), CueBallAt = Any<NearRack>(5),
            Clock = (ushort)Chance.Next(65536),
        };
        for (int ball = 0; ball < PoolBalls.Most; ball++)
        {
            bool hasFallen = PoolBalls.Has(facts.Potted, ball) || (ball == 0 && facts.IsCueBallPotted);
            facts.Pockets |= hasFallen ? (ulong)Chance.Next(6) << (3 * ball) : 0;
        }
        return facts;
    }

    /// <summary>A field that is added to the facts later and forgotten in the sheet would be a wrong call on one PC only.</summary>
    private static void Facts()
    {
        int same = 0;
        var used = new Dictionary<string, HashSet<object>>();
        for (int i = 0; i < Many; i++)
        {
            PoolFacts facts = SomeFacts();
            var book = new BitBook();
            FactsBook.Write(book, in facts);
            var back = new BitBook();
            same += back.TryFrom(book.ToText()) && FactsBook.Read(back).Equals(facts) && !back.IsPastEnd ? 1 : 0;
            foreach (FieldInfo field in typeof(PoolFacts).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (!used.TryGetValue(field.Name, out HashSet<object> values))
                {
                    used[field.Name] = values = new HashSet<object>();
                }
                values.Add(field.GetValue(facts));
            }
        }
        string constant = "";
        foreach (KeyValuePair<string, HashSet<object>> one in used)
        {
            constant += one.Value.Count < 2 ? one.Key + " " : "";
        }
        Check("everything that the referee has to know comes back", same == Many && constant.Length == 0,
            $"{same} of {Many}, {used.Count} fields" + (constant.Length > 0 ? ", never tried: " + constant : ""));
    }

    private static void Sheets()
    {
        int same = 0, wrong = 0, longest = 0;
        for (int i = 0; i < 400; i++)
        {
            PoolLayout end = SomeLayout(Chance.Next(23)), placed = new();
            placed.CopyFrom(end);
            placed.Put(Chance.Next(22), 0.1, 0.2);
            PoolFacts facts = SomeFacts();
            var touches = new List<PoolTouch>();
            for (int n = Chance.Next(4); n > 0; n--)
            {
                touches.Add(SomeTouch());
            }
            int check = Chance.Next();
            byte game = Byte, shot = Byte;
            Side who = Coin ? Side.A : Side.B;
            string text = PoolSheet.Shot(game, shot, who, facts, end, placed, check, touches);
            longest = Math.Max(longest, text.Length);
            PoolLayout end2 = new(), placed2 = new();
            var touches2 = new List<PoolTouch>();
            bool isSame = PoolSheet.TryReadShot(text, out byte game2, out byte shot2, out Side who2, out PoolFacts facts2, end2, placed2,
                out int check2, touches2)
                && game == game2 && shot == shot2 && who == who2 && facts.Equals(facts2) && check == check2 && end.Check() == end2.Check()
                && placed.Check() == placed2.Check() && touches.Count == touches2.Count && end.On == end2.On;
            for (int n = 0; isSame && n < touches.Count; n++)
            {
                isSame = touches[n].Equals(touches2[n]);
            }
            same += isSame && MailCodec.IsPlain(text) && text.IndexOf('|') < 0 ? 1 : 0;
            char[] letters = text.ToCharArray();
            int at = Chance.Next(letters.Length - 4); // The last ones have bits that mean nothing.
            letters[at] = letters[at] == 'A' ? 'B' : 'A';
            string[] bad = { new(letters), text.Substring(0, at), text + "AAAA", "", null, "not base64 %%%" };
            foreach (string one in bad)
            {
                wrong += one != text && PoolSheet.Open(one, out _) != null ? 1 : 0;
            }
        }
        Check("the result of a shot comes back as it was sent", same == 400,
            $"{same} of 400, {longest} letters at most, a piece of mail has {MailCodec.PieceLength}");
        Check("a sheet with a wrong letter or without its end isn't read", wrong <= 1, $"{wrong} were");
        Check("a result fits into one piece of mail", longest <= MailCodec.PieceLength);
    }

    private static void Plain()
    {
        var book = new BitBook();
        for (int i = 0; i < 5000; i++)
        {
            book.Put(1, 13);
        }
        Check("a book that is too long has no text, and no error either", book.IsFull && book.ToText() == null);
        // The rules of a match are one of the few things that somebody else's PC decides for mine.
        PoolRules rules = PoolRules.Usual(PoolGame.Snooker);
        rules.Reds = 9;
        PoolRules other = PoolRules.Usual(PoolGame.NineBall);
        other.Table = TableSize.Carom10;
        PoolRules none = PoolRules.Usual(PoolGame.EightBall);
        none.RaceB = 0;
        bool isRefused = true;
        foreach (PoolRules bad in new[] { rules, other, none })
        {
            isRefused &= !PoolCodec.TryRead(PoolCodec.Pack(new PoolTableMessage { Word = PoolTableWord.Start, Rules = bad }),
                out PoolTableMessage _);
        }
        Check("rules that can't be played are refused", isRefused);
    }
}
