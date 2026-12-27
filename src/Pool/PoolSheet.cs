using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>What came of one shot: what the referee has to know, and where the balls lie.</summary>
internal sealed class ShotResult
{
    public bool IsThere;
    public byte Shot;
    public Side Who;
    public PoolFacts Facts;

    /// <summary>At the end of the film, and after balls were put back on their spots or in a new rack.</summary>
    public readonly PoolLayout End = new(), Placed = new();

    /// <summary>Of the judge after the shot.</summary>
    public int Check;

    /// <summary>Every further touch of the tip that this result knows of. One with more of them is newer.</summary>
    public readonly List<PoolTouch> Touches = new(8);
}

/// <summary>
/// What goes as mail, because it is too long for an event: the result of a shot right behind its strike, and the whole
/// match for a friend who comes back or has missed something. The PC that has the word writes it, and it wins.
/// </summary>
internal static class PoolSheet
{
    private const uint OfShot = 1, OfMatch = 2;
    private const int MostTouches = 63;

    /// <summary>The result of a shot. 95 bytes at 8-ball, 120 at snooker.</summary>
    /// <param name="who">Who struck.</param>
    /// <param name="end">Where the balls lie at the end of the film, so that the friend's film can be led there.</param>
    /// <param name="placed">The balls after they were put back on their spots, or in a new rack.</param>
    /// <param name="check">Of the judge after the shot.</param>
    /// <param name="touches">Every further touch of the tip. Null: none.</param>
    public static string Shot(byte game, byte shot, Side who, in PoolFacts facts, PoolLayout end, PoolLayout placed, int check,
        List<PoolTouch> touches = null)
    {
        var book = new BitBook();
        book.Put(OfShot, 8);
        book.Put(game, 8);
        book.Put(shot, 8);
        book.Put(who == Side.B);
        Write(book, touches);
        FactsBook.Write(book, in facts);
        Write(book, end, null);
        Write(book, placed, end);
        book.Put((uint)check, 32);
        return book.ToText();
    }

    /// <param name="touches">Is filled with the further touches. Null: nobody asks.</param>
    public static bool TryReadShot(string text, out byte game, out byte shot, out Side who, out PoolFacts facts, PoolLayout end, PoolLayout placed,
        out int check, List<PoolTouch> touches = null)
    {
        game = shot = 0;
        who = Side.None;
        facts = default;
        check = 0;
        var book = new BitBook();
        return book.TryFrom(text) && book.Take(8) == OfShot
            && TryReadShot(book, out game, out shot, out who, out facts, end, placed, out check, touches ?? new List<PoolTouch>());
    }

    private static bool TryReadShot(BitBook book, out byte game, out byte shot, out Side who, out PoolFacts facts, PoolLayout end, PoolLayout placed,
        out int check, List<PoolTouch> touches)
    {
        game = (byte)book.Take(8);
        shot = (byte)book.Take(8);
        who = book.TakeFlag() ? Side.B : Side.A;
        bool isSane = TryRead(book, touches);
        facts = FactsBook.Read(book);
        Read(book, end, null);
        Read(book, placed, end);
        check = (int)book.Take(32);
        return isSane && !book.IsPastEnd;
    }

    /// <summary>All of it: the rules, the judge and the balls now, and before the last shot for "Wrong call?". About 330 bytes.</summary>
    public static string Whole(PoolMatch match)
    {
        var book = new BitBook();
        book.Put(OfMatch, 8);
        match.Write(book);
        return book.ToText();
    }

    /// <summary>A new match that stands exactly as the friend's. Null when the text makes no sense.</summary>
    public static PoolMatch ReadWhole(string text, Side me, Side owned, IPoolLine line, int seed) =>
        ReadWhole(text, me, owned, line, seed, PoolKit.Usual);

    internal static PoolMatch ReadWhole(string text, Side me, Side owned, IPoolLine line, int seed, PoolKit kit)
    {
        var book = new BitBook();
        if (!book.TryFrom(text) || book.Take(8) != OfMatch || !PoolMatch.TryReadHead(book, out byte number, out PoolRules rules))
        {
            return null;
        }
        var match = new PoolMatch(number, me, owned, rules, Side.A, seed, line, kit);
        return match.TryRead(book) ? match : null;
    }

    /// <summary>Which match it is that this has the whole of.</summary>
    internal static bool TryHead(string text, out byte number, out PoolRules rules)
    {
        number = 0;
        rules = default;
        BitBook book = Open(text, out bool isWhole);
        return isWhole && PoolMatch.TryReadHead(book, out number, out rules);
    }

    /// <summary>Which of the two it is, opened and ready to be read by <see cref="TryRead"/> or by the match itself.</summary>
    internal static BitBook Open(string text, out bool isWhole)
    {
        var book = new BitBook();
        uint kind = book.TryFrom(text) ? book.Take(8) : 0;
        isWhole = kind == OfMatch;
        return kind is OfShot or OfMatch ? book : null;
    }

    internal static bool TryRead(BitBook book, out byte game, ShotResult to)
    {
        to.IsThere = false;
        return TryReadShot(book, out game, out to.Shot, out to.Who, out to.Facts, to.End, to.Placed, out to.Check, to.Touches);
    }

    // ---------- What is in them ----------

    internal static void Write(BitBook to, List<PoolTouch> touches)
    {
        int count = touches?.Count ?? 0;
        to.Put((uint)count, 6);
        for (int i = 0; i < count; i++)
        {
            PoolCodec.Write(to, touches[i]);
        }
    }

    internal static bool TryRead(BitBook from, List<PoolTouch> touches)
    {
        touches.Clear();
        for (int left = (int)from.Take(6); left > 0; left--)
        {
            if (!PoolCodec.TryRead(from, out PoolTouch touch))
            {
                return false;
            }
            touches.Add(touch);
        }
        return touches.Count <= MostTouches;
    }

    /// <param name="like">A ball that lies as in this one takes a single bit. Null: there is none.</param>
    internal static void Write(BitBook to, PoolLayout layout, PoolLayout like)
    {
        for (int ball = 0; ball < PoolBalls.Most; ball++)
        {
            bool isOn = PoolBalls.Has(layout.On, ball);
            if (like != null)
            {
                bool isSame = isOn == PoolBalls.Has(like.On, ball) && (!isOn || (layout.X[ball] == like.X[ball] && layout.Y[ball] == like.Y[ball]));
                to.Put(isSame);
                if (isSame)
                {
                    continue;
                }
            }
            to.Put(isOn);
            if (isOn)
            {
                to.PutSigned(layout.X[ball], PoolLayout.BitsX);
                to.PutSigned(layout.Y[ball], PoolLayout.BitsY);
            }
        }
    }

    internal static void Read(BitBook from, PoolLayout layout, PoolLayout like)
    {
        layout.Clear();
        for (int ball = 0; ball < PoolBalls.Most; ball++)
        {
            bool isSame = like != null && from.TakeFlag();
            if (isSame ? PoolBalls.Has(like.On, ball) : from.TakeFlag())
            {
                layout.X[ball] = isSame ? like.X[ball] : from.TakeSigned(PoolLayout.BitsX);
                layout.Y[ball] = isSame ? like.Y[ball] : from.TakeSigned(PoolLayout.BitsY);
                layout.On |= PoolBalls.Bit(ball);
            }
        }
    }
}

/// <summary>What a match sends. The real one is <see cref="PoolWire"/>, the tests have a bad line of their own.</summary>
internal interface IPoolLine
{
    void Strike(in StrikeMessage message);

    void Touches(in TouchMessage message);

    void Act(in ActMessage message);

    void Beat(in PoolBeat message);

    void Sheet(string text);
}

/// <summary>Where a match goes for somebody who only looks on. Nothing comes back from there. Also <see cref="PoolWire"/>.</summary>
internal interface IPoolCrowd
{
    /// <param name="at">When the tip meets the ball in the picture here.</param>
    void Struck(in StrikeMessage message, double at);

    void Touched(in TouchMessage message);

    /// <summary>How the match stands, as <see cref="PoolOnlooker"/> reads it. Only while all balls lie still.</summary>
    void Lies(string text);
}
