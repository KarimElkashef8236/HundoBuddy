using System;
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

        public Pair(RobotLevel me, RobotLevel other, PlayMode mode, int rate, int seed, byte bestOf = 1)
        {
            var rules = new MatchRules { Mode = mode, Serve = ServeRules.Normal, BestOf = bestOf, ChangeEnds = true, First = Side.A };
            _me = new Robot(me, seed);
            _other = new Robot(other, seed + 1);
            _rate = rate;
            TennisMatch mine = null, theirs = null;
            mine = new TennisMatch(7, 1, Side.A, rules, HelpLevel.Off, _me.Bat, new DirectLink(() => theirs, () => Now));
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
}
