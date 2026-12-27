using System;
using System.Threading.Tasks;
using HundoBuddy;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.
using PlayMode = HundoBuddy.Tennis.PlayMode;

/// <summary>
/// Playing alone as the game does it: two whole matches in one PC, joined by two direct links, each with its robot.
/// </summary>
internal static class RobotMatchTests
{
    /// <summary>The two players of one PC.</summary>
    private sealed class Pair
    {
        public readonly TennisMatch Mine, Theirs;
        public double Now = 50.0;
        public int MyStrokes, SeenStrokes;
        private readonly Robot _me, _other;
        private readonly int _rate;
        private bool _doTheyAsk;

        /// <summary>Points for and against me.</summary>
        public int Won, Lost;

        /// <summary>The other one is the easy computer, which gets better and worse with me.</summary>
        public bool DoesFollow;

        public Pair(RobotLevel me, RobotLevel other, PlayMode mode, int rate, int seed, byte bestOf = 1, HelpLevel help = HelpLevel.Off, double errors = 0.0)
        {
            var rules = new MatchRules { Mode = mode, Serve = ServeRules.Normal, BestOf = bestOf, ChangeEnds = true, First = Side.A };
            _me = new Robot(me, seed);
            _other = new Robot(other, seed + 1);
            _me.Errors = errors > 0.0 ? errors : _me.Errors;
            _rate = rate;
            TennisMatch mine = null, theirs = null;
            mine = new TennisMatch(7, 1, Side.A, rules, help, _me.Bat, new DirectLink(() => theirs, () => Now));
            theirs = new TennisMatch(7, 1, Side.B, rules, HelpLevel.Off, _other.Bat, new DirectLink(() => mine, () => Now));
            Mine = mine;
            Theirs = theirs;
        }

        public void Step()
        {
            Now += 1.0 / _rate;
            Mine.Poll(Now);
            Theirs.Poll(Now);
            double shown = Now + 2.0 / _rate;
            _me.Play(Mine, Now, shown, _rate, out FrameInput mine);
            Mine.Frame(mine);
            _other.Play(Theirs, Now, shown, _rate, out FrameInput theirs);
            Theirs.Frame(theirs);
            while (Mine.TryNews(out News news))
            {
                MyStrokes += news.Kind == NewsKind.MyStroke ? 1 : 0;
                if (news.Kind == NewsKind.Call && news.Call.Verdict == Verdict.Point)
                {
                    bool isMine = news.Call.For == Side.A;
                    Won += isMine ? 1 : 0;
                    Lost += isMine ? 0 : 1;
                    _other.Errors = DoesFollow ? TableTennis.FriendlyErrors(_other.Errors, isMine) : _other.Errors;
                }
            }
            while (Theirs.TryNews(out News news))
            {
                SeenStrokes += news.Kind == NewsKind.FriendStroke ? 1 : 0;
                _doTheyAsk |= news.Kind == NewsKind.FriendAsks;
            }
            if (_doTheyAsk)
            {
                _doTheyAsk = false;
                Theirs.AgreeToFriend(true);
            }
        }

        public bool AreSame => Mine.Truth.Checksum() == Theirs.Truth.Checksum() && Mine.Truth.ToSheet() == Theirs.Truth.ToSheet();
    }

    public static void Run()
    {
        Beginner();
        foreach (int rate in TableTennisTests.IsLong ? new[] { 36, 52, 90, 120 } : new[] { 72 })
        {
            foreach (RobotLevel level in new[] { RobotLevel.Friendly, RobotLevel.Club, RobotLevel.Strong })
            {
                // Between two games they change ends, and nobody but the robots says that they are ready.
                byte bestOf = level == RobotLevel.Club ? (byte)3 : (byte)1;
                var pair = new Pair(RobotLevel.Club, level, PlayMode.Match, rate, 5, bestOf);
                while (pair.Mine.Truth.Phase != Phase.Over && pair.Now < 1500.0)
                {
                    pair.Step();
                }
                for (int i = 0; i < rate; i++)
                {
                    pair.Step();
                }
                Check($"tennis alone: a whole match against {level} at {rate} pictures ends, and both sides have the same", pair.Mine.Truth.Phase == Phase.Over && pair.AreSame
                    && pair.MyStrokes > 10 && pair.SeenStrokes == pair.MyStrokes,
                    $"{string.Join(" ", pair.Mine.Truth.Games)} after {pair.Now - 50:F0} s, {pair.MyStrokes} strokes, {pair.SeenStrokes} seen");
            }
        }
        var free = new Pair(RobotLevel.KnockUp, RobotLevel.KnockUp, PlayMode.Free, 72, 9);
        while (free.Now < 170.0)
        {
            free.Step();
        }
        // One's own next stroke comes after 1.9 s, and after eight strokes a ball dies. So 60 are the most there could ever be.
        Check("tennis alone: a knock-up goes on and on", free.MyStrokes > 38 && Math.Abs(free.SeenStrokes - free.MyStrokes) <= 1 && free.AreSame,
            $"{free.MyStrokes} strokes in two minutes");
    }
    /// <summary>
    /// Somebody who has never played, with the help that nobody has to choose, wins about three of five points against the
    /// easy computer, and few against the others. A lot of help is worth more than a little, and that more than none.
    /// </summary>
    private static void Beginner()
    {
        double Share(RobotLevel level, HelpLevel help)
        {
            int won = 0, all = 0;
            var gate = new object();
            Parallel.For(0, TableTennisTests.IsLong ? 80 : 16, new ParallelOptions { MaxDegreeOfParallelism = 4 }, k =>
            {
                var pair = new Pair(RobotLevel.Friendly, level, PlayMode.Match, 90, 3 * k + 1, 5, help, 2.2) { DoesFollow = level == RobotLevel.Friendly };
                while (pair.Won + pair.Lost < 60 && pair.Mine.Truth.Phase != Phase.Over && pair.Now < 1500.0)
                {
                    pair.Step();
                }
                lock (gate)
                {
                    won += pair.Won;
                    all += pair.Won + pair.Lost;
                }
            });
            return 100.0 * won / all;
        }
        double none = Share(RobotLevel.Friendly, HelpLevel.Off), little = Share(RobotLevel.Friendly, HelpLevel.ALittle), lot = Share(RobotLevel.Friendly, HelpLevel.ALot);
        double club = Share(RobotLevel.Club, HelpLevel.ALittle);
        Check("tennis alone: a beginner with a little help wins about 60 % of the points against the easy computer", little is > 55 and < 65 && none < little - 1.0 && lot > little + 1.0,
            $"{none:F0} % without help, {little:F0} % with a little, {lot:F0} % with a lot");
        Check("tennis alone: and against the medium one it is still hard", club is > 8 and < 25, $"{club:F0} %");
    }
}
