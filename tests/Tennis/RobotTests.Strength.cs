using System;
using System.Linq;
using System.Threading.Tasks;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using PlayMode = HundoBuddy.Tennis.PlayMode; // Other parts of the game have one, too.

/// <summary>How strong each level is, against the others and against a beginner. Whole matches, so it is all about chance.</summary>
internal static partial class RobotTests
{
    /// <summary>
    /// So many matches of one game at once on a few threads. Each has its own seeds, so the result is always the same.
    /// </summary>
    /// <returns>Null when one of them got stuck.</returns>
    private static RobotTable[] Matches(int count, Func<int, RobotTable> make, int rallies = 500)
    {
        var tables = new RobotTable[count];
        bool isFine = true;
        Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, k =>
        {
            tables[k] = make(k);
            if (!tables[k].PlayRallies(rallies))
            {
                isFine = false;
            }
        });
        return isFine ? tables : null;
    }

    /// <summary>Whole games between two robots. The share of the points that the one at end B wins, in percent.</summary>
    private static double Share(RobotLevel a, RobotLevel b, int games, double rate, out double strokes, out double returns)
    {
        RobotTable[] tables = Matches(games, k => new RobotTable(new Robot(a, 100 + k) { Errors = 1 }, new Robot(b, 200 + k) { Errors = 1 }, k, rate, bestOf: 1));
        double won = 0, all = 0, rallies = 0, struck = 0, good = 0, balls = 0;
        foreach (RobotTable table in tables ?? new RobotTable[0])
        {
            won += table.B.Won;
            all += table.A.Won + table.B.Won;
            rallies += table.Rallies;
            struck += table.Strokes;
            good += table.B.Good - table.B.GoodServes;
            balls += table.B.Balls;
        }
        strokes = struck / rallies;
        returns = 100.0 * good / balls;
        return 100.0 * won / all;
    }

    private static void Strength()
    {
        int games = IsLong ? 100 : 6;
        double club = Share(RobotLevel.Friendly, RobotLevel.Club, games, 60, out double strokes, out _);
        double strong = Share(RobotLevel.Club, RobotLevel.Strong, games, 60, out double strongStrokes, out _);
        Check("tennis robot: each strength wins about three rallies of four against the one below", club is > 65 and < 90 && strong is > 65 and < 90,
            $"club {club:F0} % ({strokes:F1} strokes a rally), strong {strong:F0} % ({strongStrokes:F1})");
        double even = Share(RobotLevel.Club, RobotLevel.Club, games, 60, out strokes, out _);
        double best = Share(RobotLevel.Strong, RobotLevel.Strong, games, 60, out strongStrokes, out _);
        Check("tennis robot: both ends are the same, and the better they are the longer the rallies", even is > 38 and < 62 && best is > 38 and < 62
            && strokes is > 3.5 and < 7 && strongStrokes > strokes && strongStrokes < 9,
            $"club {even:F0} % at B ({strokes:F1} strokes a rally), strong {best:F0} % ({strongStrokes:F1})");
    }

    /// <summary>As the conductor does it: more mistakes after a point that it won, fewer after one that it lost.</summary>
    private static double Follow(double errors, bool hasLost) => Math.Max(1.0, Math.Min(2.5, errors * (hasLost ? 0.9 : 1.15)));

    private static void Friendly()
    {
        int count = IsLong ? 150 : 10;
        int[] won = new int[count], all = new int[count];
        double[] errors = new double[count];
        Matches(count, k =>
        {
            var robot = new Robot(RobotLevel.Friendly, k);
            var table = new RobotTable(null, robot, k, 60, bestOf: 5);
            int points = 0;
            table.OnPoint = who =>
            {
                robot.Errors = Follow(robot.Errors, who == Side.A);
                if (++points > 20)
                {
                    won[k] += who == Side.A ? 1 : 0;
                    all[k]++;
                    errors[k] += robot.Errors;
                }
            };
            return table;
        }, 70);
        double share = 100.0 * won.Sum() / all.Sum();
        Check("tennis robot: a beginner who gets half of the balls back wins half of the points against the friendly one", all.Sum() > 300 && share is > 40 and < 60,
            $"{share:F0} % of {all.Sum()} after the first 20, with {errors.Sum() / all.Sum():F1} times its mistakes");
    }

    private static void Rates()
    {
        // The same robots, once with slow pictures and once with fast ones.
        int games = IsLong ? 160 : 8;
        double slow = Share(RobotLevel.Friendly, RobotLevel.Club, games, 36, out _, out double slowReturns);
        double fast = Share(RobotLevel.Friendly, RobotLevel.Club, games, 120, out _, out double fastReturns);
        double most = IsLong ? 5.0 : 12.0; // A few games say no more.
        Check("tennis robot: plays as well at 36 as at 120 pictures a second", Math.Abs(slow - fast) < most && Math.Abs(slowReturns - fastReturns) < most,
            $"wins {slow:F1} and {fast:F1} %, brings back {slowReturns:F1} and {fastReturns:F1} %");
    }

    private static void KnockUp()
    {
        // Without a score, with somebody who gets four of five back.
        var table = new RobotTable(null, new Robot(RobotLevel.KnockUp, 8), 2, 90, PlayMode.Free);
        table.A.Returns = 0.8;
        bool isFine = table.PlayRallies(60);
        double average = (double)table.Strokes / table.Rallies;
        double returns = (double)(table.B.Good - table.B.GoodServes) / table.B.Balls;
        Check("tennis robot: keeps a knock-up going", isFine && average > 5.0 && returns > 0.88, $"{average:F1} strokes, longest {table.LongestRally}, brings back {100 * returns:F0} %");

        var alone = new RobotTable(new Robot(RobotLevel.Friendly, 8), new Robot(RobotLevel.Friendly, 9), 2, 90, PlayMode.Free);
        isFine = alone.PlayRallies(40);
        Check("tennis robot: serves whenever the ball died on its side", isFine && alone.A.Serves > 3 && alone.B.Serves > 3, $"{alone.A.Serves} and {alone.B.Serves} serves");
    }
}
