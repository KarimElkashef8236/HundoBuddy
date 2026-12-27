namespace HundoBuddy.Pool;

/// <summary>The facts of a shot as bits: about 20 to 45 bytes. Writing and reading are the same lines, so they can't differ.</summary>
internal static class FactsBook
{
    public static void Write(BitBook to, in PoolFacts facts)
    {
        PoolFacts copy = facts;
        Pass(to, true, ref copy);
    }

    /// <summary>Balls and pockets are always ones that exist. Whether the book was long enough, it says itself.</summary>
    public static PoolFacts Read(BitBook from)
    {
        PoolFacts facts = default;
        Pass(from, false, ref facts);
        facts.CalledBall = facts.CalledBall < PoolBalls.Most ? facts.CalledBall : (byte)0;
        facts.Aim = facts.Aim < PoolBalls.Most ? facts.Aim : (byte)0;
        facts.HiddenBy = facts.HiddenBy < PoolBalls.Most ? facts.HiddenBy : (byte)0;
        facts.LastBallAt = facts.LastBallAt <= NearRack.Potted ? facts.LastBallAt : NearRack.Free;
        facts.CueBallAt = facts.CueBallAt <= NearRack.Potted ? facts.CueBallAt : NearRack.Free;
        return facts;
    }

    private static void Pass(BitBook book, bool writes, ref PoolFacts f)
    {
        Balls(book, writes, ref f.First);
        Balls(book, writes, ref f.Driven);
        Balls(book, writes, ref f.Over);
        Balls(book, writes, ref f.Potted);
        Balls(book, writes, ref f.Off);
        Balls(book, writes, ref f.Plain);
        Balls(book, writes, ref f.Jumped);
        Balls(book, writes, ref f.JumpedEarly);
        Balls(book, writes, ref f.Moved);
        Balls(book, writes, ref f.Touched);
        Balls(book, writes, ref f.TouchingBefore);
        Balls(book, writes, ref f.TouchingAfter);
        Flag(book, writes, ref f.IsBehindLine);
        Flag(book, writes, ref f.HasRailAfter);
        Flag(book, writes, ref f.HasAnyRail);
        Flag(book, writes, ref f.IsCueBallPotted);
        Flag(book, writes, ref f.IsCueBallOff);
        Flag(book, writes, ref f.IsDouble);
        Flag(book, writes, ref f.IsPush);
        Flag(book, writes, ref f.IsLate);
        Flag(book, writes, ref f.IsSafety);
        Flag(book, writes, ref f.IsPushOut);
        f.CueRailsAfter = (byte)One(book, writes, f.CueRailsAfter, 8);
        f.CalledBall = (byte)One(book, writes, f.CalledBall, 5);
        f.CalledPocket = (byte)One(book, writes, f.CalledPocket, 3);
        f.Aim = (byte)One(book, writes, f.Aim, 5);
        f.SightBefore = (byte)One(book, writes, f.SightBefore, 2);
        f.SightAfter = (byte)One(book, writes, f.SightAfter, 2);
        f.HiddenBy = (byte)One(book, writes, f.HiddenBy, 5);
        f.TakenSpots = (byte)One(book, writes, f.TakenSpots, 6);
        f.LastBallAt = (NearRack)One(book, writes, (uint)f.LastBallAt, 3);
        f.CueBallAt = (NearRack)One(book, writes, (uint)f.CueBallAt, 3);
        f.Clock = (ushort)One(book, writes, f.Clock, 16);
        for (int ball = 0; ball < PoolBalls.Most; ball++)
        {
            if (ball == PoolBalls.Cue ? f.IsCueBallPotted : PoolBalls.Has(f.Potted, ball)) // The others fell into none.
            {
                f.SetPocket(ball, (int)One(book, writes, (uint)f.PocketOf(ball), 3));
            }
        }
    }

    /// <summary>Most of these are empty in most shots.</summary>
    private static void Balls(BitBook book, bool writes, ref uint balls) =>
        balls = One(book, writes, balls != 0 ? 1u : 0, 1) != 0 ? One(book, writes, balls, PoolBalls.Most) : 0;

    private static void Flag(BitBook book, bool writes, ref bool flag) => flag = One(book, writes, flag ? 1u : 0, 1) != 0;

    private static uint One(BitBook book, bool writes, uint value, int bits)
    {
        if (!writes)
        {
            return book.Take(bits);
        }
        book.Put(value, bits);
        return value;
    }

    /// <summary>The pocket that a ball fell into. See <see cref="PoolFacts.PocketOf"/>.</summary>
    public static void SetPocket(this ref PoolFacts facts, int ball, int pocket) =>
        facts.Pockets = (facts.Pockets & ~(7ul << (3 * ball))) | (ulong)(pocket & 7) << (3 * ball);
}
