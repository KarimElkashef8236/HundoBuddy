using System;
using System.Linq;
using System.Threading.Tasks;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.

/// <summary>
/// What a match does with one certain thing that happens to it. Two robots play over a clean line of 60 ms until it does,
/// each time in several games. This file: how a ball ends, and what excuses a miss.
/// </summary>
internal static partial class MatchTests
{
    private const double AFewRallies = 12;
    private const byte NetServe = 30, NotReady = 31, BatLost = 32, SlowLine = 33;

    /// <summary>In how many games each thing is tried.</summary>
    private static int Games => TableTennisTests.IsLong ? 24 : 4;

    public static void Run()
    {
        LateBalls();
        LostBats();
        RunBats();
        ServedTooSoon();
        AfterTheEnd();
        RunPauses();
        RunCalls();
        RunRest();
    }

    /// <summary>One result for each of the numbers 1 to count.</summary>
    private static T[] All<T>(int count, Func<int, T> play)
    {
        var results = new T[count];
        Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = TwoPlayers.Threads }, i => results[i] = play(i + 1));
        return results;
    }

    private static Setting Clean(int seed, int bestOf = 1) => new()
    {
        Line = new LineKind { Ping = 0.06, Jitter = 0.0016 }, RateA = 90, RateB = 72, Apart = 123.4, Seed = seed,
        Rules = new MatchRules { BestOf = (byte)bestOf, Serve = ServeRules.Normal, First = seed % 2 == 0 ? Side.A : Side.B },
        LevelA = RobotLevel.Club, LevelB = RobotLevel.Club,
    };

    /// <summary>Two PCs that have the same, whatever else is said about them.</summary>
    private static bool AreSame(TwoPcs game) =>
        game.A.Match.Count == game.B.Match.Count && game.A.Match.Truth.ToSheet() == game.B.Match.Truth.ToSheet();

    /// <summary>So far that no ball comes near the bat.</summary>
    private static void StepAside(TwoPcs.Pc pc)
    {
        pc.Input.Bat.Place = new V3(3.4 * Sides.Sign(pc.Me), 2.6, 0);
        pc.Input.Hand.Palm = new V3(3.2 * Sides.Sign(pc.Me), 1.2, 0);
    }

    private static bool TryEnd(TwoPcs.Pc pc, BadLink.Parcel parcel, out EndMessage end)
    {
        end = default;
        return parcel.Type == Codec.EndEvent && Codec.TryRead(parcel.Floats, pc.Match.Round, out end);
    }

    // ---------- Excuses ----------

    /// <summary>
    /// One player stands aside. The other one strikes a good ball, and at that moment the line dies for a while. Or
    /// something else happens to the one who misses.
    /// </summary>
    /// <param name="each">For every frame of the one who misses, with the seconds since the friend struck.</param>
    /// <returns>The call.</returns>
    private static Call MissOne(int seed, double dead, Action<TwoPcs.Pc, double> each)
    {
        Setting setting = Clean(seed);
        setting.Line.ForgetsEvents = seed % 2 == 0;
        var game = new TwoPcs(setting);
        game.Run(AFewRallies);
        TwoPcs.Pc misses = null;
        double struckAt = 0;
        Call call = default;
        game.OnInput = pc =>
        {
            if (pc == misses)
            {
                StepAside(pc);
                each?.Invoke(pc, game.Time - struckAt);
            }
        };
        foreach (TwoPcs.Pc pc in new[] { game.A, game.B })
        {
            pc.Out.OnSending = parcel =>
            {
                if (misses == null && parcel.Type == Codec.HitEvent && Codec.TryRead(parcel.Data, parcel.Floats, pc.Match.Round, pc.Me, out HitMessage hit)
                    && hit.Card == 0 && hit.BeforeTime > 0)
                {
                    misses = game.Other(pc);
                    struckAt = game.Time;
                    if (dead > 0)
                    {
                        game.CutLine(dead);
                    }
                }
            };
        }
        game.OnFrame = (pc, _) =>
        {
            foreach (News news in pc.News)
            {
                call = pc == misses && call.Verdict == Verdict.None && news.Kind == NewsKind.Call ? news.Call : call;
            }
        };
        game.Run(60, () => call.Verdict != Verdict.None);
        return call;
    }

    /// <summary>How they end. Let: with this reason, or because the line was dead for so long that nobody saw how it went on.</summary>
    private static void Misses(string name, byte why, bool isLet, double dead = 0, Action<TwoPcs.Pc, double> each = null)
    {
        Call[] calls = All(3 * Games, seed => MissOne(seed, dead, each));
        int lets = calls.Count(call => call.Verdict == Verdict.Let && (call.Why == why || call.Why == Connection)), points = calls.Count(call => call.Verdict == Verdict.Point);
        Check($"tennis match: {name}", (isLet ? lets : points) == calls.Length, $"{lets} lets and {points} points of {calls.Length}");
    }

    private static void LateBalls()
    {
        foreach (double dead in new[] { 0, 0.030, 0.200, 0.300, 0.600, 1.200, 2.500, 4.300, 4.600 })
        {
            bool isLate = dead > TennisNumbers.VeryLate;
            Misses($"a ball that comes {dead * 1000:F0} ms late and is missed is {(isLate ? "always a let" : "a point")}", SlowLine, isLate, dead);
        }
    }

    private static void LostBats()
    {
        // A ball takes 0.45 to 0.8 s to the bat, and it has to be lost for 0.1 s of that.
        Misses("a controller that is lost when the ball comes is a let", BatLost, true, 0, (pc, since) => pc.Input.Bat.IsValid = since < 0.3 || since > 1.5);
        Misses("but not one that was lost for a moment long before", BatLost, false, 0, (pc, since) => pc.Input.Bat.IsValid = since < 0.02 || since > 0.10);
        Misses("and not one that blinks for single pictures", BatLost, false, 0, (pc, since) => pc.Input.Bat.IsValid = (int)(since * pc.Rate) % 11 != 0);
    }

    /// <summary>The friend opens his menu while the ball is in the air for the serve.</summary>
    private static void ServedTooSoon()
    {
        const double BusyFor = 6;
        var games = All(3 * Games, seed =>
        {
            var game = new TwoPcs(Clean(seed));
            game.Run(AFewRallies);
            TwoPcs.Pc busy = null;
            double busyUntil = 0;
            int early = 0;
            Call first = default;
            game.OnFrame = (pc, _) =>
            {
                foreach (News news in pc.News)
                {
                    if (news.Kind == NewsKind.BallThrown && busy == null)
                    {
                        busy = game.Other(pc);
                        busyUntil = game.Time + BusyFor;
                    }
                    else if (news.Kind == NewsKind.BallThrown && game.Time < busyUntil)
                    {
                        early++;
                    }
                    if (busy != null && news.Kind == NewsKind.Call && first.Verdict == Verdict.None)
                    {
                        first = news.Call;
                    }
                }
            };
            game.OnInput = pc =>
            {
                if (pc == busy && game.Time < busyUntil)
                {
                    pc.Input.IsReady = false;
                    StepAside(pc); // Who strikes it anyway was ready, by the rules of the sport.
                }
            };
            game.Run(60, () => busy != null && game.Time > busyUntil);
            bool isLet = first.Verdict == Verdict.Let && first.Why is NotReady or NetServe;
            return (IsLet: isLet || (first.Verdict == Verdict.Point && first.For == busy.Me), Early: early, GoesOn: PlaysOn(game));
        });
        Check("tennis match: a serve at a friend who isn't ready is a let, or the server's own fault", games.All(game => game.IsLet), $"{games.Count(game => game.IsLet)} of {games.Length}");
        Check("tennis match: nobody can serve while the friend is busy, and then it goes on", games.All(game => game.Early == 0 && game.GoesOn));
    }

    // ---------- At the end of a ball ----------

    /// <summary>Swings the bat so that it meets the friend's ball at this ball time, right through it and back over the table.</summary>
    private static void SwingAt(TwoPcs.Pc pc, Flight ball, double zero, double when)
    {
        const double Speed = 6.0;
        ball.At(when, out V3 place, out _, out _);
        var way = new V3(-Sides.Sign(pc.Me), 0, 0.3);
        way *= 1 / way.Len;
        double left = pc.Shown - zero - when;
        pc.Input.Bat.Place = place + way * (Speed * Math.Max(-0.2, Math.Min(0.05, left)));
        pc.Input.Bat.Way = RobotArm.Facing(way, new V3(0, -Sides.Sign(pc.Me), 0), true);
        pc.Input.Bat.IsValid = true;
        pc.Input.Hand.Palm = place + new V3(Sides.Sign(pc.Me), 0, -0.5);
    }

    private static double SecondBounce(Flight ball)
    {
        for (int i = 0; i < ball.EventCount; i++)
        {
            FlightEvent touch = ball.Event(i);
            if (touch.Time > ball.Lands && touch.What is Mark.Court or Mark.Side or Mark.Floor or Mark.Wall)
            {
                return touch.Time;
            }
        }
        return ball.End;
    }

    /// <summary>One player waits for a good ball until so long after its second bounce, and strikes it then.</summary>
    /// <param name="strokes">That he heard.</param>
    /// <returns>Whether the friend was told of a stroke, and the call.</returns>
    private static (bool IsHit, Call Call, int Strokes) StrikeAfterEnd(int seed, double after)
    {
        const double Through = 0.1;
        var game = new TwoPcs(Clean(seed));
        game.Run(AFewRallies);
        TwoPcs.Pc late = null;
        var ball = new Flight();
        double zero = 0, until = 0;
        (bool IsHit, Call Call, int Strokes) result = default;
        game.OnInput = pc =>
        {
            TennisMatch match = pc.Match;
            if (late == null && match.Incoming != null && match.Incoming.Card == 0 && match.Truth.Strokes > 0 && pc.Shown - match.IncomingZero < Through)
            {
                late = pc;
                ball.Compute(match.Incoming.Start);
                zero = match.IncomingZero;
                until = zero + SecondBounce(ball) + after + Through;
            }
            if (pc == late && pc.Shown < until)
            {
                SwingAt(pc, ball, zero, until - zero - Through);
            }
        };
        game.OnFrame = (pc, _) => result.Strokes += pc == late ? pc.News.Count(news => news.Kind == NewsKind.MyStroke) : 0;
        game.OnSaid = (pc, parcel) =>
        {
            result.IsHit |= pc == late && parcel.Type == Codec.HitEvent;
            result.Call = pc == late && TryEnd(pc, parcel, out EndMessage end) ? end.Call : result.Call;
        };
        game.Run(60, () => late != null && late.Shown > until);
        return result;
    }

    private static void AfterTheEnd()
    {
        var together = All(3 * Games, seed => StrikeAfterEnd(seed, 0.006));
        Check("tennis match: a bat that is there together with the second bounce still has the ball", together.All(ball => ball.IsHit),
            $"{together.Count(ball => ball.IsHit)} of {together.Length}");
        var late = All(3 * Games, seed => StrikeAfterEnd(seed, 0.045));
        Check("tennis match: but not one that comes clearly after it", late.All(ball => !ball.IsHit && ball.Call.Verdict == Verdict.Point),
            $"{late.Count(ball => !ball.IsHit)} of {late.Length}");
        var dead = All(3 * Games, seed => StrikeAfterEnd(seed, 0.090));
        Check("tennis match: a ball that is out already still bounces off the bat, and that changes nothing", dead.All(ball => !ball.IsHit && ball.Strokes == 1),
            $"felt {dead.Count(ball => ball.Strokes == 1)} of {dead.Length}, {dead.Count(ball => ball.IsHit)} counted");
    }
}
