using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.
using PlayMode = HundoBuddy.Tennis.PlayMode;
using Row = Watcher.Row;

/// <summary>
/// Two whole players over a bad line: the table of the design's part 20. The long run plays all of it, the ordinary one a
/// small but nasty choice.
/// </summary>
internal static class TwoPlayers
{
    public const int Threads = 6; // Two games run on this PC while it is tested.
    private const double LongestMatch = 2500, WarmUp = 200;

    private static readonly (double A, double B)[] Rates = { (90, 90), (52, 72), (36, 120) };
    private static readonly double[] Pings = { 0.02, 0.06, 0.12 }, Losses = { 0, 0.02, 0.05 }, Jitters = { 0.0016, 0.010 };

    private static readonly (Row Row, string Text)[] Rows =
    {
        (Row.Same, "after every quiet second both have the same number, checksum and score"),
        (Row.OneGiver, "each number was given by one PC only"),
        (Row.EndsInTime, "a rally ends on both boards within 1.5 s of the ball's end"),
        (Row.OneCall, "exactly one call for each rally, on both PCs"),
        (Row.GetsOn, "a serve or a call at least every 20 s, until it is over"),
        (Row.Finishes, "every match comes to its end"),
        (Row.LateIsLet, "a ball that came more than 150 ms late and is missed never costs a point"),
        (Row.RealSpeed, "the ball that comes flies at real speed and is never moved"),
        (Row.StartsNear, "and it starts at most 40 ms along"),
        (Row.NoJump, "no drawn ball jumps by more than 5 cm"),
        (Row.NeverHangs, "no drawn ball stands still in the air"),
        (Row.NeverBoth, "never do both have the ball, and never does nobody have it for longer than two pictures"),
        (Row.Sounds, "every sound that was told ahead comes when the ball is there, or is taken back"),
    };

    // Part 10 of the design: how many centimetres ball and bat are apart in 95 of 100 strikes of the friend. By the time
    // since my hit, and by ping.
    private static readonly double[] StrikeTimes = { 0.18, 0.25, 0.35, 0.50, 0.80 };
    private static readonly double[][] GapTable = { new double[] { 18, 9, 6, 3, 2 }, new double[] { 50, 16, 7, 4, 2 }, new double[] { 101, 48, 10, 5, 2 } };

    private static int _seed;

    public static void Run()
    {
        _seed = 0;
        TheTable();
        Line("everything is sent twice", 36, 3, (ref Setting game) => game.Line.IsDoubled = true);
        Line("the line is dead for 1, 3 and 4.5 s", 36, 3, (ref Setting game) => game.Cuts = new[] { 1, 3, 4.5 });
        Line("and what was on its way is lost for good", 36, 3, (ref Setting game) =>
        {
            game.Cuts = new[] { 1, 3, 4.5 };
            game.Line.ForgetsEvents = true;
        });
        Line("one of them starts the game anew, and has the file or not", 60, 4, (ref Setting game) =>
        {
            game.Cuts = new[] { 6.0, 1, 9 };
            game.Restarts = true;
        });
        Line("36 pictures a second, and many of them hang for 150 ms", 36, 3, (ref Setting game) =>
        {
            game.RateA = game.RateB = 36;
            game.Hitches = 20;
        });
        Line("by strict rules", 18, 1, (ref Setting game) => game.Rules.Serve = ServeRules.Strict);
        Line("easy serves, help, and a strong one against a friendly one", 18, 2, (ref Setting game) =>
        {
            game.Rules.Serve = ServeRules.Easy;
            game.Help = HelpLevel.ALot;
            game.LevelA = RobotLevel.Strong;
            game.LevelB = RobotLevel.Friendly;
        });
        Line("a warm-up without a score", 36, 4, (ref Setting game) => game.Rules.Mode = PlayMode.Free);
    }

    // ---------- The runs ----------

    private delegate void Change(ref Setting game);

    private static Setting Game(double ping, double loss, double jitter, (double A, double B) rates)
    {
        _seed++;
        return new Setting
        {
            Line = new LineKind { Ping = ping, Jitter = jitter, Loss = loss }, RateA = rates.A, RateB = rates.B, Seed = _seed,
            // The clocks run apart by 40 ms to hours, and one of them is faster.
            Apart = _seed % 4 == 0 ? 4000 * _seed : 0.04 * _seed, Drift = 1e-4, IsUgly = true,
            Rules = new MatchRules { BestOf = (byte)(TableTennisTests.IsLong ? 3 : 1), Serve = ServeRules.Normal, First = _seed % 2 == 0 ? Side.A : Side.B },
            LevelA = RobotLevel.Club, LevelB = RobotLevel.Club,
        };
    }

    private static Watcher[] Play(List<Setting> settings)
    {
        var watchers = new Watcher[settings.Count];
        Parallel.For(0, settings.Count, new ParallelOptions { MaxDegreeOfParallelism = Threads }, i =>
        {
            bool isFree = settings[i].Rules.Mode == PlayMode.Free;
            var game = new TwoPcs(settings[i]);
            watchers[i] = new Watcher(game);
            game.Run(isFree ? WarmUp : LongestMatch, () => game.IsOver);
            watchers[i].Finish(!isFree);
        });
        return watchers;
    }

    private static string FirstOf(Watcher[] all, Row row) => all.Select(one => one.First[(int)row]).FirstOrDefault(text => text != null);

    private static void Line(string name, int whenLong, int else_, Change change)
    {
        var settings = new List<Setting>();
        for (int i = 0; i < (TableTennisTests.IsLong ? whenLong : else_); i++)
        {
            Setting game = Game(Pings[(i + 1) % 3], Losses[(i / 3 + 1) % 3], Jitters[i / 9 % 2], Rates[(i + 2) % 3]);
            change(ref game);
            settings.Add(game);
        }
        Watcher[] all = Play(settings);
        int rallies = all.Sum(one => one.Rallies);
        Check($"tennis two players: {name}", all.All(one => one.IsFine) && rallies > 8 * all.Length,
            all.FirstOrDefault(one => !one.IsFine)?.ToString()
                ?? $"{all.Length} games, {rallies} rallies, {all.Sum(one => one.Strokes)} strokes, longest wait {all.Max(one => one.LongestWait):F0} s");
    }

    // ---------- The table ----------

    private static void TheTable()
    {
        var settings = new List<Setting>();
        for (int round = 0; round < (TableTennisTests.IsLong ? 3 : 1); round++)
        {
            foreach (double jitter in Jitters)
            foreach (double ping in Pings)
            foreach (double loss in Losses)
            foreach ((double, double) rates in Rates)
            {
                Setting game = Game(ping, loss, jitter, rates);
                if (TableTennisTests.IsLong || IsNasty(ping, loss, jitter, rates.Item1))
                {
                    settings.Add(game);
                }
            }
        }
        Watcher[] all = Play(settings);
        int rallies = all.Sum(one => one.Rallies), strokes = all.Sum(one => one.Strokes);
        Check("tennis two players: they really play", strokes > 3 * rallies && rallies > 15 * all.Length && all.All(one => one.Compared > 100),
            $"{all.Length} matches, {rallies} rallies, {strokes} strokes, {all.Sum(one => one.Bounces)} bounces");
        foreach ((Row row, string text) in Rows)
        {
            Check($"tennis two players: {text}", all.All(one => one.Wrong[(int)row] == 0), FirstOf(all, row) ?? DetailOf(row, all));
        }
        EndsComeSoon(settings, all);
        GapsAreSmall(settings, all);
        StartsAreRight(all, false, 0.006, "his ball leaves his bat when his bat is there");
        StartsAreRight(all, true, 0.010, "also at his serve"); // There it is known only when the packet comes with the message.
        SidesAreHeard(all);
        FewLets(settings, all);
        int ahead = all.Sum(one => one.StrokesAhead), back = all.Sum(one => one.StrokesTakenBack);
        Check("tennis two players: one's own stroke is told ahead, and hardly ever for nothing", ahead > 0.95 * strokes && back < 0.005 * strokes,
            $"{ahead} of {strokes}, {back} taken back");
    }

    // All pings, all losses, all frame rates and both kinds of jitter, but not all of them with each other.
    private static bool IsNasty(double ping, double loss, double jitter, double rate) => (jitter == Jitters[0] || loss > 0)
        && (Array.IndexOf(Pings, ping) + Array.IndexOf(Losses, loss) + Array.FindIndex(Rates, one => one.A == rate)) % 3 == 2;

    private static string DetailOf(Row row, Watcher[] all) => row switch
    {
        Row.EndsInTime => $"{all.Max(one => one.WorstEnd):F2} s until the call, {all.Max(one => one.EndWays.Max()) * 1000:F0} ms to the friend",
        Row.GetsOn => $"{all.Max(one => one.LongestWait):F1} s",
        Row.StartsNear => $"{all.Max(one => one.WorstAlong) * 1000:F0} ms",
        Row.NoJump => $"{all.Max(one => one.WorstJump) * 100:F1} cm",
        Row.LateIsLet => $"{all.Sum(one => one.LateHits)} late, {all.Sum(one => one.LateMisses)} of them missed",
        Row.Same => $"looked at {all.Sum(one => one.Compared)} times",
        _ => "",
    };

    private static void EndsComeSoon(List<Setting> settings, Watcher[] all)
    {
        int ends = 0, late = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (settings[i].Line.Loss == 0.02)
            {
                double limit = settings[i].Line.Ping / 2 + 0.015 + 0.120;
                ends += all[i].EndWays.Count;
                late += all[i].EndWays.Count(way => way > limit);
            }
        }
        Check("tennis two players: with 2 % lost, 99 of 100 calls are there within one way and 120 ms", late <= 0.01 * ends, $"{late} of {ends} later");
    }

    private static double GapLimit(double time, double[] row)
    {
        for (int i = 1; i < StrikeTimes.Length; i++)
        {
            if (time < StrikeTimes[i])
            {
                double part = Math.Max(0, (time - StrikeTimes[i - 1]) / (StrikeTimes[i] - StrikeTimes[i - 1]));
                return 0.01 * (row[i - 1] + part * (row[i] - row[i - 1]));
            }
        }
        return 0.01 * row[row.Length - 1];
    }

    private static void GapsAreSmall(List<Setting> settings, Watcher[] all)
    {
        for (int p = 0; p < Pings.Length; p++)
        {
            int count = 0, larger = 0;
            double sum = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (settings[i].Line.Ping != Pings[p] || settings[i].Line.Jitter != Jitters[0] || settings[i].Line.Loss > 0.02)
                {
                    continue;
                }
                foreach ((double contact, double gap) in all[i].Gaps)
                {
                    if (contact > 0)
                    {
                        count++;
                        sum += gap;
                        larger += gap > 1.2 * GapLimit(contact, GapTable[p]) ? 1 : 0;
                    }
                }
            }
            Check($"tennis two players: at ping {Pings[p] * 1000:F0} the friend's bat meets the ball in my picture, too", larger <= 0.05 * count,
                $"{100.0 * larger / count:F1} % of {count} strikes are further off than the design says, mean {sum / count * 100:F1} cm");
        }
    }

    /// <summary>The message doesn't say which rubber struck. The friend works it out from the bat, to hear the right one.</summary>
    private static void SidesAreHeard(Watcher[] all)
    {
        int red = all.Sum(one => one.RedHeard), black = all.Sum(one => one.BlackHeard), other = all.Sum(one => one.OtherSideHeard);
        Check("tennis two players: both hear the same side of the bat", red > 100 && black > 100 && other == 0, $"{other} wrong of {red} red and {black} black");
    }

    private static void StartsAreRight(Watcher[] all, bool isServe, double limit, string text)
    {
        double[] off = all.SelectMany(one => one.StartsOff).Where(one => one.IsServe == isServe).Select(one => one.Off).OrderBy(x => x).ToArray();
        double half = off[off.Length / 2], most = off[off.Length * 9 / 10];
        Check($"tennis two players: {text}, in 9 of 10 strokes within {limit * 1000:F0} ms", off.Length > 100 && most < limit,
            $"half of {off.Length} within {half * 1000:F1} ms, 9 of 10 within {most * 1000:F1} ms");
    }

    private static void FewLets(List<Setting> settings, Watcher[] all)
    {
        int rallies = 0, lets = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (settings[i].Line.Ping <= 0.06 && settings[i].Line.Loss <= 0.02)
            {
                rallies += all[i].Rallies;
                lets += all[i].LineLets;
            }
        }
        Check("tennis two players: at ping 60 and 2 % lost the line spoils at most 1 rally of 100", lets <= 0.01 * rallies, $"{lets} of {rallies}");
    }
}
