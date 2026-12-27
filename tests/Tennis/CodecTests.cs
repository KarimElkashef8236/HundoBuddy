using System;
using System.Globalization;
using System.Linq;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

/// <summary>The messages of the table: there and back, refused when anything is wrong, and laid out as the design says.</summary>
internal static partial class CodecTests
{
    private static readonly Random Rnd = new(20261225);

    public static void Run()
    {
        BitsAcrossWords();
        AsDesigned();
        ThereAndBack();
        TwoRubbers();
        Refused();
        OtherVersions();
        Ways();
        SameFlight();
        Heads();
        Counting();
    }

    private static double Between(double low, double high) => low + (high - low) * Rnd.NextDouble();

    private static V3 Vector(double x, double y, double z) => new(Between(-x, x), Between(-y, y), Between(-z, z));

    private static V3 Place() => new(Between(-4.09, 4.09), Between(-4.09, 4.09), Between(-1.02, 3.07));

    private static Side SomeSide() => (Side)Rnd.Next(0, 3);

    private static bool Same(V3 a, V3 b) => a.x == b.x && a.y == b.y && a.z == b.z;

    private static bool Near(V3 a, V3 b, double most) => Math.Abs(a.x - b.x) <= most && Math.Abs(a.y - b.y) <= most && Math.Abs(a.z - b.z) <= most;

    internal static float[] Floats(Seven f) => new[] { f.A, f.B, f.C, f.D, f.E, f.F, f.G };

    internal static Seven Of(float[] f) => new() { A = f[0], B = f[1], C = f[2], D = f[3], E = f[4], F = f[5], G = f[6] };

    private static void BitsAcrossWords()
    {
        bool ok = true;
        for (int n = 0; n < 3000; n++)
        {
            Bits bits = default;
            var values = new uint[60];
            var sizes = new int[60];
            int count = 0;
            while (true)
            {
                int size = Rnd.Next(1, 33);
                if (bits.At + size > Bits.Room)
                {
                    break;
                }
                uint value = (uint)Rnd.Next(int.MinValue, int.MaxValue);
                bits.Put(value, size);
                values[count] = size == 32 ? value : value & ((1u << size) - 1);
                sizes[count++] = size;
            }
            Seven floats = bits.ToFloats();
            ok &= Floats(floats).All(f => f >= 0f && f <= 16777215f && Math.Floor(f) == f) && Bits.TryFrom(floats, out bits) && bits.At == 0;
            for (int i = 0; i < count; i++)
            {
                ok &= bits.Take(sizes[i]) == values[i];
            }
        }
        Check("tennis codec: fields of any size come back, all floats whole and finite", ok);
    }

    /// <summary>The same messages packed by a script that was written from the design alone.</summary>
    private static void AsDesigned()
    {
        int lines = 0, wrong = 0;
        string first = "";
        foreach (string line in TableTennisTests.Data("codec.txt").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] words = line.Trim().Split(' ');
            double[] v = words.Skip(1).Select(w => double.Parse(w, CultureInfo.InvariantCulture)).ToArray();
            Seven expected = Of(v.Skip(v.Length - 7).Select(x => (float)x).ToArray());
            Seven got = FromWords(words[0], v);
            lines++;
            if (!got.Equals(expected))
            {
                wrong++;
                first = first.Length > 0 ? first : line;
            }
        }
        Check("tennis codec: 280 messages have the layout of the design, bit by bit", lines == 280 && wrong == 0, $"{wrong} of {lines} differ {first}");
    }

    private static Seven FromWords(string kind, double[] v)
    {
        byte n = (byte)v[0], round = (byte)v[1];
        V3 At(int i) => new(v[i], v[i + 1], v[i + 2]);
        switch (kind)
        {
            case "HIT":
                return Codec.Pack(new HitMessage
                {
                    N = n, Launch = new Launch { P = At(2), V = At(5), W = At(8), Kind = (HitKind)v[13], By = Side.A }, BeforeTime = v[11],
                    Card = (byte)v[12], WasNotReady = v[14] != 0, Impact = (byte)v[15], Age = v[16],
                }, round);
            case "END":
                return Codec.Pack(new EndMessage
                {
                    N = n, Passed = (byte)v[2], Fact = (Fact)v[3], Who = (Side)v[4], IsOverTable = v[5] != 0, WouldLand = v[6] != 0,
                    Excuse = (byte)v[7], IsTossed = v[8] != 0, Breach = (byte)v[9],
                    Call = new Call { Verdict = (Verdict)v[10], For = (Side)v[11], Why = (byte)v[12] },
                    WorldSeconds = (uint)v[13], Checksum = (uint)v[14], Where = At(15),
                }, round);
            case "RULE":
                return Codec.Pack(new RuleMessage
                {
                    N = n, What = (RuleKind)v[2], Who = (Side)v[3], Why = (byte)v[4], Fix = (FixTo)v[5], IsAgreed = v[6] != 0,
                    AskBy = (Side)v[7], AskNumber = (byte)v[8], WorldSeconds = (uint)v[9], Checksum = (uint)v[10],
                }, round);
            case "ASK":
                return Codec.Pack(new AskMessage { Number = n, What = (AskKind)v[2], Why = (byte)v[3], Fix = (FixTo)v[4], About = (byte)v[5] }, round);
            case "BEAT":
                return Codec.Pack(new BeatMessage { N = n, Checksum = (uint)v[2], Stamp = (uint)v[3], Echo = (uint)v[4], Held = v[5], Rate = (byte)v[6] }, round);
            case "TABLE":
                return Codec.Pack(new TableMessage
                {
                    What = (TableKind)n, Version = 1, Round = round, Spot = (byte)v[2], Side = (Side)v[3], DoesAsk = v[4] != 0,
                    Rules = new MatchRules { Mode = (PlayMode)v[5], Serve = (ServeRules)v[6], BestOf = (byte)v[7], ChangeEnds = v[8] != 0, First = (Side)v[9] },
                    Help = (HelpLevel)v[10], MatchId = (uint)v[11], KeptMatch = (uint)v[12],
                });
            default:
                return Codec.Pack(new HandMessage { Palm = At(2), Ball = At(5), BallSpeed = At(8), State = (BallHand)v[11] }, round);
        }
    }

    internal static HitMessage SomeHit() => new()
    {
        N = (byte)Rnd.Next(1, 256),
        Launch = new Launch { P = Place(), V = Vector(40, 40, 40), W = Vector(1000, 1000, 1000), By = Rnd.Next(2) == 0 ? Side.A : Side.B, Kind = (HitKind)Rnd.Next(0, 3) },
        BeforeTime = Between(0, 4), Age = Between(0, 0.031), Card = (byte)Rnd.Next(0, 10), Impact = (byte)Rnd.Next(0, 32), WasNotReady = Rnd.Next(2) == 0,
    };

    private static EndMessage SomeEnd() => new()
    {
        N = (byte)Rnd.Next(1, 256), Passed = (byte)Rnd.Next(0, 4), Excuse = (byte)(Rnd.Next(3) switch { 0 => 0, 1 => 32, _ => 33 }),
        Breach = (byte)Rnd.Next(14, 21), Fact = (Fact)Rnd.Next((int)Fact.Hit, (int)Fact.Past + 1), Who = SomeSide(), IsOverTable = Rnd.Next(2) == 0,
        WouldLand = Rnd.Next(2) == 0, IsTossed = Rnd.Next(2) == 0,
        Call = new Call { Verdict = (Verdict)Rnd.Next(0, 10), For = SomeSide(), Why = (byte)Rnd.Next(0, 64) },
        WorldSeconds = (uint)Rnd.Next(0, 1 << 24), Checksum = (uint)Rnd.Next(0, 1 << 24), Where = Place(),
    };

    private static RuleMessage SomeRule()
    {
        Side by = SomeSide();
        return new RuleMessage
        {
            N = (byte)Rnd.Next(1, 256), What = (RuleKind)Rnd.Next(1, 9), Who = SomeSide(), Why = (byte)Rnd.Next(0, 64), Fix = (FixTo)Rnd.Next(0, 4),
            IsAgreed = Rnd.Next(2) == 0, AskBy = by, AskNumber = by == Side.None ? (byte)0 : (byte)Rnd.Next(1, 256),
            WorldSeconds = (uint)Rnd.Next(0, 1 << 24), Checksum = (uint)Rnd.Next(0, 1 << 24),
        };
    }

    private static AskMessage SomeAsk() => new()
    {
        Number = (byte)Rnd.Next(1, 256), What = (AskKind)Rnd.Next(1, 9), Why = (byte)Rnd.Next(0, 64), Fix = (FixTo)Rnd.Next(0, 4), About = (byte)Rnd.Next(0, 256),
    };

    private static BeatMessage SomeBeat() => new()
    {
        N = (byte)Rnd.Next(0, 256), Rate = (byte)Rnd.Next(0, 256), Checksum = (uint)Rnd.Next(0, 1 << 24), Stamp = (uint)Rnd.Next(0, 1 << 30),
        Echo = (uint)Rnd.Next(0, 1 << 30), Held = Rnd.Next(0, 16384) * 0.00025,
    };

    private static TableMessage SomeTable() => new()
    {
        What = (TableKind)Rnd.Next(1, 9), Version = Codec.Version, Spot = (byte)Rnd.Next(0, 4), Round = (byte)Rnd.Next(0, 4), Side = SomeSide(), DoesAsk = Rnd.Next(2) == 0,
        Rules = new MatchRules
        {
            Mode = Rnd.Next(3) switch { 0 => PlayMode.Match, 1 => PlayMode.Free, _ => PlayMode.Machine }, Serve = (ServeRules)Rnd.Next(0, 3),
            BestOf = (byte)(2 * Rnd.Next(0, 4) + 1), ChangeEnds = Rnd.Next(2) == 0, First = Rnd.Next(2) == 0 ? Side.A : Side.B,
        },
        Help = (HelpLevel)Rnd.Next(0, 3), MatchId = (uint)Rnd.Next(1, 1 << 24), KeptMatch = (uint)Rnd.Next(0, 1 << 24),
    };

    private static BatMessage SomeBat() => new()
    {
        Pose = new BatPose { Place = Place(), Way = SomeWay(), Speed = Vector(25, 25, 25), Turning = Vector(60, 60, 60) },
        IsTracked = Rnd.Next(2) == 0, IsReady = Rnd.Next(2) == 0, IsLeft = Rnd.Next(2) == 0, IsPen = Rnd.Next(2) == 0, Sequence = (byte)Rnd.Next(0, 256),
        Bat = Rnd.Next(2) == 0 ? (BatKind)Rnd.Next(0, 5) : new Rubbers((BatKind)Rnd.Next(0, 5), (BatKind)Rnd.Next(0, 5)),
    };

    private static HandMessage SomeHand() => new() { Palm = Place(), Ball = Place(), BallSpeed = Vector(40, 40, 40), State = (BallHand)Rnd.Next(0, 3) };

    private static Rot SomeWay()
    {
        double x = Between(-1, 1), y = Between(-1, 1), z = Between(-1, 1), w = Between(-1, 1), size = Math.Sqrt(x * x + y * y + z * z + w * w);
        return new Rot(x / size, y / size, z / size, w / size);
    }

    private static bool Same(in Launch a, in Launch b) => Same(a.P, b.P) && Same(a.V, b.V) && Same(a.W, b.W) && a.By == b.By && a.Kind == b.Kind;

    private static void ThereAndBack()
    {
        bool hit = true, end = true, rule = true, ask = true, beat = true, table = true, bat = true, hand = true, whole = true;
        for (int i = 0; i < 2000; i++)
        {
            byte round = (byte)Rnd.Next(0, 4);
            HitMessage h = SomeHit();
            Seven f = Codec.Pack(h, round);
            whole &= Floats(f).All(x => x >= 0f && x <= 16777215f && Math.Floor(x) == x);
            hit &= Codec.TryRead(h.N, f, round, h.Launch.By, out HitMessage h2) && Same(h2.Launch, Codec.AsSent(h.Launch)) && h2.N == h.N
                && Near(h2.Launch.P, h.Launch.P, 0.000251) && Near(h2.Launch.V, h.Launch.V, 0.00126) && Near(h2.Launch.W, h.Launch.W, 0.0672)
                && Math.Abs(h2.BeforeTime - h.BeforeTime) <= 0.0001251 && Math.Abs(h2.Age - h.Age) <= 0.000501 && h2.Card == h.Card
                && h2.Impact == h.Impact && h2.WasNotReady == h.WasNotReady && Codec.Pack(h2, round).Equals(f);

            EndMessage e = SomeEnd();
            f = Codec.Pack(e, round);
            bool ok = Codec.TryRead(f, round, out EndMessage e2) && Near(e2.Where, e.Where, 0.000251);
            e2.Where = e.Where;
            end &= ok && e2.Equals(e);

            RuleMessage r = SomeRule();
            rule &= Codec.TryRead(Codec.Pack(r, round), round, out RuleMessage r2) && r2.Equals(r);

            AskMessage a = SomeAsk();
            ask &= Codec.TryRead(a.Number, Codec.Pack(a, round), round, out AskMessage a2) && a2.Equals(a);

            BeatMessage b = SomeBeat();
            ok = Codec.TryRead(b.N, Codec.Pack(b, round), round, out BeatMessage b2) && Math.Abs(b2.Held - b.Held) < 1e-9;
            b2.Held = b.Held;
            beat &= ok && b2.Equals(b);

            TableMessage t = SomeTable();
            table &= Codec.TryRead((byte)t.What, Codec.Pack(t), out TableMessage t2) && t2.Equals(t);

            BatMessage p = SomeBat();
            bat &= Codec.TryRead(Codec.Pack(p, round), round, out BatMessage p2) && Near(p2.Pose.Place, p.Pose.Place, 0.000251)
                && Near(p2.Pose.Speed, p.Pose.Speed, 0.0063) && Near(p2.Pose.Turning, p.Pose.Turning, 0.0301) && p2.IsTracked == p.IsTracked
                && p2.IsReady == p.IsReady && p2.IsLeft == p.IsLeft && p2.Bat.Equals(p.Bat) && p2.IsPen == p.IsPen && p2.Sequence == p.Sequence;

            HandMessage q = SomeHand();
            hand &= Codec.TryRead(Codec.Pack(q, round), round, out HandMessage q2) && Near(q2.Palm, q.Palm, 0.000251) && Near(q2.Ball, q.Ball, 0.000251)
                && Near(q2.BallSpeed, q.BallSpeed, 0.00126) && q2.State == q.State;
        }
        Check("tennis codec: 2,000 hits there and back", hit && whole);
        Check("tennis codec: 2,000 ends, rules and asks there and back", end && rule && ask, $"{end} {rule} {ask}");
        Check("tennis codec: 2,000 beats and table messages there and back", beat && table, $"{beat} {table}");
        Check("tennis codec: 2,000 bats and hands there and back", bat && hand, $"{bat} {hand}");

        HitMessage most = SomeHit();
        most.N = 255;
        most.Launch.P = new V3(4.096, -4.096, 3.072);
        most.Launch.V = new V3(-40.96, 40.96, -40.96);
        most.Launch.W = new V3(1100, -1100, 1100);
        most.BeforeTime = 16383 * 0.00025;
        most.Age = 0.031;
        most.Impact = 31;
        most.Card = 9;
        bool limits = Codec.TryRead(255, Codec.Pack(most, 3), 3, most.Launch.By, out HitMessage back) && Near(back.Launch.P, most.Launch.P, 1e-9)
            && Near(back.Launch.V, most.Launch.V, 1e-9) && Near(back.Launch.W, most.Launch.W, 1e-9) && Math.Abs(back.BeforeTime - most.BeforeTime) < 1e-9;
        most.Launch.P = new V3(99, -99, double.NaN);
        most.Launch.V = new V3(45, double.NegativeInfinity, double.PositiveInfinity);
        most.BeforeTime = 60;
        most.Age = -1;
        most.Impact = 200;
        limits &= Codec.TryRead(255, Codec.Pack(most, 3), 3, most.Launch.By, out back) && Near(back.Launch.P, new V3(4.096, -4.096, 0), 0.0002)
            && Near(back.Launch.V, new V3(40.96, -40.96, 40.96), 1e-9) && back.BeforeTime > 4.09 && back.Age == 0 && back.Impact == 31;
        Check("tennis codec: a hit at its limits, and what lies outside is cut off there", limits);
    }

    // As 0.7.0 reads the end of it: two bits for the kind, and nothing after the round.
    private static bool OldReads(in Seven f, byte round, out uint kind)
    {
        kind = 9;
        if (!Bits.TryFrom(f, out Bits bits))
        {
            return false;
        }
        bits.At = 152;
        kind = bits.Take(2);
        bits.Take(8);
        return bits.Take(2) == round && bits.Take(4) == 0 && kind <= 2;
    }

    // Two rubbers go to a friend with the same version. One with an older version is told something that it can draw.
    private static void TwoRubbers()
    {
        int wrong = 0, refused = 0, told = 0;
        for (int red = 0; red < 5; red++)
        {
            for (int black = 0; black < 5; black++)
            {
                BatMessage bat = SomeBat();
                bat.IsPen = true;
                bat.Bat = new Rubbers((BatKind)red, (BatKind)black);
                refused += OldReads(Codec.Pack(bat, 2), 2, out _) ? 1 : 0;
                wrong += Codec.TryRead(Codec.Pack(bat, 2), 2, out BatMessage pen) && pen.Bat.Equals(bat.Bat) && pen.IsPen ? 0 : 1;
                bat.IsPen = false;
                wrong += Codec.TryRead(Codec.Pack(bat, 2), 2, out BatMessage back) && back.Bat.Red == (BatKind)red && back.Bat.Black == (BatKind)black && !back.IsPen ? 0 : 1;
                bool isOldKind = red == black && red < 3;
                refused += OldReads(Codec.Pack(bat, 2), 2, out uint kind) == isOldKind && (!isOldKind || kind == red) ? 0 : 1;
                bat.Bat = bat.Bat.ForOldFriend;
                told += OldReads(Codec.Pack(bat, 2), 2, out kind) && kind == (red < 3 ? red : black < 3 ? black : 2) ? 1 : 0;
            }
        }
        Check("tennis codec: any two rubbers there and back, also held like a pen", wrong == 0, $"{wrong} of 50 wrong");
        Check("tennis codec: 0.7.0 reads its own three bats as ever, and refuses the others", refused == 0, $"{refused}");
        Check("tennis codec: so it is only told of bats that it can draw", told == 25, $"{told} of 25");

        int invented = 0;
        for (uint number = 0; number < 64; number++)
        {
            Bits.TryFrom(Codec.Pack(new BatMessage { Pose = new BatPose { Way = Rot.None } }, 1), out Bits bits);
            bits.At = 152;
            bits.Put(number & 3, 2);
            bits.At = 164;
            bits.Put(number >> 2, 4);
            invented += Codec.TryRead(bits.ToFloats(), 1, out BatMessage read) ? 1 : 0;
        }
        Check("tennis codec: no other number is a bat", invented == 50, $"{invented}");
    }

    private static void Ways()
    {
        double worst = 0;
        for (int i = 0; i < 5000; i++)
        {
            Rot way = i < 8 ? new Rot((i & 1) == 0 ? 0.5 : -0.5, (i & 2) == 0 ? 0.5 : -0.5, (i & 4) == 0 ? 0.5 : -0.5, 0.5) : SomeWay();
            Bits bits = default;
            bits.PutWay(way);
            bits.At = 0;
            Rot back = bits.TakeWay();
            worst = Math.Max(worst, Degrees(way, back));
        }
        Check("tennis codec: 5,000 ways to hold a bat come back within 0.07 degrees", worst < 0.07, $"worst {worst:F3}");
        Bits none = default;
        none.PutWay(default);
        none.At = 0;
        Rot rest = none.TakeWay();
        Check("tennis codec: a rotation of nothing becomes none", rest.w > 0.9999 && Math.Abs(rest.x) < 0.001);
    }

    /// <summary>Between two rotations, exact for small angles too.</summary>
    internal static double Degrees(Rot a, Rot b)
    {
        double sign = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w < 0 ? -1 : 1;
        double x = a.x - sign * b.x, y = a.y - sign * b.y, z = a.z - sign * b.z, w = a.w - sign * b.w;
        return 4 * 180 / Math.PI * Math.Asin(Math.Min(1, Math.Sqrt(x * x + y * y + z * z + w * w) / 2));
    }

    private static void SameFlight()
    {
        bool same = true, kept = true;
        for (int i = 0; i < 3000; i++)
        {
            Launch launch = SomeHit().Launch;
            Launch once = Codec.AsSent(launch);
            same &= Same(once, Codec.AsSent(once));
            kept &= once.By == launch.By && once.Kind == launch.Kind;
        }
        Check("tennis codec: packing a second time changes nothing, so both PCs fly the same ball", same && kept);
    }

    private static void Heads()
    {
        var most = new StreamHead { Stamp = Codec.StampMask, N = 255, BallAge = 99, Copy = CopyKind.Rule };
        double number = most.Pack();
        bool ok = number == 9007199254740991.0 && StreamHead.TryRead(number, out StreamHead got) && got.Stamp == most.Stamp && got.N == 255
            && got.BallAge >= 4 && got.Copy == CopyKind.Rule;
        ok &= new StreamHead().Pack() == 0 && StreamHead.TryRead(0, out got) && got.Equals(new StreamHead());
        for (int i = 0; i < 2000; i++)
        {
            var head = new StreamHead { Stamp = (uint)Rnd.Next(0, 1 << 30), N = (byte)Rnd.Next(0, 256), BallAge = Between(0, 3.9), Copy = (CopyKind)Rnd.Next(0, 4) };
            ok &= StreamHead.TryRead(head.Pack(), out got) && got.Stamp == head.Stamp && got.N == head.N && got.Copy == head.Copy
                && Math.Abs(got.BallAge - head.BallAge) <= 0.0002501;
        }
        Check("tennis codec: the head of a packet there and back, up to 2^53 - 1", ok);
        bool refused = !StreamHead.TryRead(9007199254740992.0, out _) && !StreamHead.TryRead(-1, out _) && !StreamHead.TryRead(0.5, out _)
            && !StreamHead.TryRead(double.NaN, out _) && !StreamHead.TryRead(double.PositiveInfinity, out _);
        Check("tennis codec: a head that isn't one is refused", refused);
    }

    private static void Counting()
    {
        bool never = Codec.NumberOf(0) == 0 && Codec.NumberOf(1) == 1 && Codec.NumberOf(255) == 255 && Codec.NumberOf(256) == 1 && Codec.NumberOf(510) == 255;
        for (int i = 1; i < 2000; i++)
        {
            never &= Codec.NumberOf(i) != 0 && Codec.NumberOf(i + 1) != Codec.NumberOf(i);
        }
        Check("tennis codec: 255 is followed by 1, and no message has the number 0", never);

        bool across = true;
        for (int i = 0; i < 2000; i++)
        {
            double at = Between(0, 1e6), step = Between(-3000, 3000);
            uint one = Codec.StampOf(at), two = Codec.StampOf(at + step);
            across &= one <= Codec.StampMask && Math.Abs(Codec.Since(two, one) - step) < 0.00026;
        }
        double turn = (Codec.StampMask + 1.0) / 4000; // 74 hours
        across &= Codec.StampOf(turn) == 0 && Math.Abs(Codec.Since(Codec.StampOf(turn + 0.01), Codec.StampOf(turn - 0.01)) - 0.02) < 0.0003;
        Check("tennis codec: the time between two stamps, also across the turn of the counter", across);
    }
}
