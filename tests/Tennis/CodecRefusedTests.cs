using System;
using System.Linq;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

/// <summary>What isn't one of our messages is refused.</summary>
internal static partial class CodecTests
{
    private static void Refused()
    {
        int wrongBit = 0, wrongRound = 0, wrongNumber = 0, odd = 0, tries = 0, noise = 0;
        bool good = true, otherKind = true;
        for (int i = 0; i < 300; i++)
        {
            byte round = (byte)Rnd.Next(0, 4), other = (byte)((round + Rnd.Next(1, 4)) & 3);
            HitMessage h = SomeHit();
            EndMessage e = SomeEnd();
            RuleMessage r = SomeRule();
            AskMessage a = SomeAsk();
            BeatMessage b = SomeBeat();
            TableMessage t = SomeTable();
            HandMessage q = SomeHand();
            Seven[] all = { Codec.Pack(h, round), Codec.Pack(e, round), Codec.Pack(r, round), Codec.Pack(a, round), Codec.Pack(b, round), Codec.Pack(q, round), Codec.Pack(t) };
            byte[] numbers = { h.N, e.N, r.N, a.Number, b.N, 0, (byte)t.What };
            for (int k = 0; k < all.Length; k++)
            {
                tries++;
                good &= Reads(k, numbers[k], all[k], round);
                int bit = Rnd.Next(0, Bits.Room);
                wrongBit += Reads(k, numbers[k], Turned(all[k], bit), round) ? 1 : 0;
                float[] any = Floats(all[k]).Select(_ => (float)Rnd.Next(0, 1 << 24)).ToArray();
                noise += Reads(k, numbers[k], Of(any), round) ? 1 : 0;
                wrongRound += k != 6 && Reads(k, numbers[k], all[k], other) ? 1 : 0;
                wrongNumber += k is 0 or 3 or 4 or 6 && Reads(k, (byte)(numbers[k] ^ (1 << Rnd.Next(0, 3))), all[k], round) ? 1 : 0;
                float[] f = Floats(all[k]);
                f[Rnd.Next(0, 7)] = Rnd.Next(6) switch { 0 => 0.5f, 1 => float.NaN, 2 => 16777216f, 3 => -1f, 4 => float.PositiveInfinity, _ => 1234.25f };
                odd += Reads(k, numbers[k], Of(f), round) ? 1 : 0;
            }
            // One kind of message is never taken for another.
            otherKind &= !Codec.TryRead(all[1], round, out RuleMessage _) && !Codec.TryRead(all[2], round, out EndMessage _);
        }
        Check("tennis codec: a message with one wrong bit is refused", good && wrongBit == 0, $"{wrongBit} of {tries}");
        Check("tennis codec: numbers by chance hardly ever look like a message", noise * 100 < tries, $"{noise} of {tries}");
        Check("tennis codec: another round, another number, an end taken for a rule: refused", wrongRound == 0 && wrongNumber == 0 && otherKind, $"{wrongRound} {wrongNumber} {otherKind}");
        Check("tennis codec: 0.5, a negative number, 2^24, infinite and no number at all: refused", odd == 0, $"{odd} of {tries}");

        HitMessage hit = SomeHit();
        EndMessage end = SomeEnd();
        RuleMessage rule = SomeRule();
        bool none = !Codec.TryRead(hit.N, Codec.Pack(hit, 1), 1, Side.None, out HitMessage _);
        hit.N = 0;
        end.N = 0;
        rule.N = 0;
        none &= !Codec.TryRead(0, Codec.Pack(hit, 1), 1, Side.A, out HitMessage _) && !Codec.TryRead(Codec.Pack(end, 1), 1, out EndMessage _)
            && !Codec.TryRead(Codec.Pack(rule, 1), 1, out RuleMessage _) && !Codec.TryRead(0, Codec.Pack(new AskMessage { What = AskKind.Ready }, 1), 1, out AskMessage _);
        Check("tennis codec: number 0 and no sender are refused", none);

        hit = SomeHit();
        hit.Card = 10;
        end = SomeEnd();
        end.Fact = Fact.Next;
        rule = SomeRule();
        rule.What = RuleKind.None;
        var ask = new AskMessage { Number = 1 };
        TableMessage table = SomeTable();
        table.What = TableKind.Start;
        table.MatchId = 0;
        bool values = !Codec.TryRead(hit.N, Codec.Pack(hit, 1), 1, Side.A, out HitMessage _) && !Codec.TryRead(Codec.Pack(end, 1), 1, out EndMessage _)
            && !Codec.TryRead(Codec.Pack(rule, 1), 1, out RuleMessage _) && !Codec.TryRead(1, Codec.Pack(ask, 1), 1, out AskMessage _)
            && !Codec.TryRead((byte)TableKind.Start, Codec.Pack(table), out TableMessage _);
        table.MatchId = 5;
        table.Rules.First = Side.None;
        values &= !Codec.TryRead((byte)TableKind.Start, Codec.Pack(table), out TableMessage _);
        Check("tennis codec: values that don't exist are refused, and a start without a match or a first server", values);
        Check("tennis codec: a hello with nothing in it is fine", Codec.TryRead(1, Codec.Pack(new TableMessage { What = TableKind.Hello }), out TableMessage hello)
            && hello.Version == Codec.Version && hello.What == TableKind.Hello);
    }

    private static bool Reads(int kind, byte number, in Seven f, byte round) => kind switch
    {
        0 => Codec.TryRead(number, f, round, Side.A, out HitMessage _),
        1 => Codec.TryRead(f, round, out EndMessage _),
        2 => Codec.TryRead(f, round, out RuleMessage _),
        3 => Codec.TryRead(number, f, round, out AskMessage _),
        4 => Codec.TryRead(number, f, round, out BeatMessage _),
        5 => Codec.TryRead(f, round, out HandMessage _),
        _ => Codec.TryRead(number, f, out TableMessage _),
    };

    private static Seven Turned(Seven f, int bit)
    {
        float[] all = Floats(f);
        all[bit / 24] = (uint)all[bit / 24] ^ (1u << (bit % 24));
        return Of(all);
    }

    private static void OtherVersions()
    {
        TableMessage table = SomeTable();
        table.Version = 9;
        table.Rules.Mode = PlayMode.Unused; // Something this version doesn't know.
        bool read = Codec.TryRead((byte)table.What, Codec.Pack(table), out TableMessage got);
        Check("tennis codec: a table with another version tells its version and nothing else",
            read && got.Equals(new TableMessage { What = table.What, Version = 9 }));
    }
}
