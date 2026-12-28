using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // The game has one, too.

/// <summary>Somebody looks on while a friend plays the computer: does he see and hear the same game?</summary>
internal static class TennisOnlookTests
{
    private const double Lead = 0.030, OtherClock = 1234.5678;

    public static void Run()
    {
        Codecs();
        foreach ((string name, double ping, double jitter, double loss, int rate) in new[]
        {
            ("on a good line", 0.030, 0.002, 0.0, 72), ("on a shaky line", 0.080, 0.008, 0.03, 90), ("at 30 pictures a second", 0.050, 0.004, 0.01, 30),
        })
        {
            Look(name, ping, jitter, loss, rate);
        }
        ComesInTheMiddle();
        AtTheMachine();
        Quiet();
    }

    // ---------- What is sent ----------

    private static void Codecs()
    {
        var random = new Random(5);
        V3 Any(double most) => new(most * (2 * random.NextDouble() - 1), most * (2 * random.NextDouble() - 1), most * (2 * random.NextDouble() - 1));
        bool isBall = true, isScore = true, isGames = true, isGame = true, isFeed = true, isNow = true, isSafe = true;
        for (int i = 0; i < 300; i++)
        {
            Launch start = Codec.AsSent(new Launch { P = Any(1.0), V = Any(20), W = Any(500) });
            start.By = i % 2 == 0 ? Side.A : Side.B;
            start.Kind = (HitKind)(i % 4);
            var ball = new SeenBall { N = (byte)(1 + i % 255), Launch = start, Impact = i % 30, IsBlack = i % 3 == 0 };
            isBall &= Codec.TryRead(Codec.Pack(ball), out SeenBall b) && b.N == ball.N && b.Launch.By == start.By && b.Launch.Kind == start.Kind && b.IsBlack == ball.IsBlack
                && (b.Launch.P - start.P).Len == 0 && (b.Launch.V - start.V).Len == 0 && (b.Launch.W - start.W).Len == 0 && Math.Abs(b.Impact - ball.Impact) < 0.07;
            var score = new SeenScore
            {
                Rules = new MatchRules { Mode = (PlayMode)(i % 2), Serve = (ServeRules)(i % 3), BestOf = (byte)(1 + 2 * (i % 4)), ChangeEnds = i % 5 == 0, First = (Side)(1 + i % 2) },
                Phase = (Phase)(i % 11), Strokes = i * 20, IsSecondServe = i % 7 == 0, AreEndsChanged = i % 2 == 1, LastHitter = (Side)(i % 3), Kmh = i % 200, Turns = i % 300,
                Score = new ScoreNow { A = i % 40, B = i % 37, GamesA = i % 5, GamesB = i % 4, Server = (Side)(1 + i % 2), Winner = (Side)(i % 3), IsOver = i % 9 == 0, AreEndsChanged = i % 3 == 0 },
                LastCall = new Call { Verdict = (Verdict)(i % 10), For = (Side)(i % 3), Why = (byte)(i % 256) },
            };
            isScore &= Codec.TryRead(Codec.Pack(score), out SeenScore s) && s.Equals(score);
            var games = new SeenGames { Count = i % 8, Points = new byte[14] };
            random.NextBytes(games.Points);
            for (int k = 0; k < 14; k++)
            {
                games.Points[k] = k < 2 * games.Count ? (byte)(games.Points[k] % 100) : (byte)0;
            }
            isGames &= Codec.TryRead(Codec.Pack(games), out SeenGames g) && g.Count == games.Count && Same(g.Points, games.Points);
            var game = new SeenGame
            {
                Number = (byte)i, Kind = (GameKind)(i % 6), Level = (RobotLevel)(i % 4), Program = (MachineProgram)(i % 4), Side = (Side)(1 + i % 2), BatRound = (byte)(i % 4),
                HasOther = i % 2 == 0, Other = (ushort)(i * 200), Room = (byte)(i % 9), IsRoomShown = i % 3 == 0,
            };
            isGame &= Codec.TryRead(Codec.Pack(game), out SeenGame w) && w.Equals(game);
            var feed = new SeenFeed
            {
                Fed = i, Landed = i / 2, IsOver = i % 2 == 0, HasNext = i % 3 == 0, IsEndless = i % 5 == 0, HasThrown = i % 4 == 0, Next = Any(9),
                NextAt = (uint)random.Next() & Codec.StampMask, ThrownAt = (uint)random.Next() & Codec.StampMask,
            };
            isFeed &= Codec.TryRead(Codec.Pack(feed), out SeenFeed f) && f.Equals(feed) && f.NextAt == feed.NextAt && (f.Next - feed.Next).Len < 0.01;
            var now = new BallMessage
            {
                State = (BallState)(i % 4), IsOthers = i % 2 == 0, N = (byte)i, Time = i * 0.01, Place = Any(1), Speed = Any(20), HasPalm = i % 3 == 0, Palm = i % 3 == 0 ? Any(1) : default,
            };
            byte round = (byte)(i % 4);
            isNow &= Codec.TryRead(Codec.Pack(now, round), round, out BallMessage n) && n.State == now.State && n.IsOthers == now.IsOthers && n.N == now.N
                && Math.Abs(n.Time - now.Time) < 0.0002 && (n.Place - now.Place).Len < 0.001 && (n.Speed - now.Speed).Len < 0.01 && n.HasPalm == now.HasPalm;
            isNow &= !Codec.TryRead(Codec.Pack(now, round), (byte)((round + 1) % 4), out BallMessage _);
            Seven broken = Codec.Pack(ball);
            broken.C += 1;
            isSafe &= !Codec.TryRead(broken, out SeenBall _) && !Codec.TryRead(Codec.Pack(ball), out SeenScore _) && !Codec.TryRead(Codec.Pack(score), out SeenBall _);
        }
        Check("looking on at tennis: a ball travels unchanged", isBall);
        Check("the score, too", isScore);
        Check("and the games that are over", isGames);
        Check("who plays what", isGame);
        Check("the ball machine", isFeed);
        Check("the ball of the moment, only in its own game", isNow);
        Check("and what is broken or something else isn't read", isSafe);
    }

    private static bool Same(byte[] a, byte[] b)
    {
        bool isSame = a.Length == b.Length;
        for (int i = 0; isSame && i < a.Length; i++)
        {
            isSame = a[i] == b[i];
        }
        return isSame;
    }

    // ---------- Two PCs ----------

    /// <summary>What the player saw, by his own time.</summary>
    private struct Drawn
    {
        public double Shown;
        public Picture Picture;
        public bool IsFlying;
    }

    private sealed class TwoPcs
    {
        public readonly SeenLine Line;
        public readonly TennisOnlooker Onlooker = new();
        public readonly List<Drawn> Player = new();
        public readonly List<double> Off = new(), OffBat = new(), OffOther = new(), Leaps = new();
        public readonly List<News> Heard = new();
        public readonly List<(double At, NewsKind Kind)> Played = new();
        public TennisGame Game;
        public double Time;
        public bool IsLooking = true;
        public int Unseen, Pictures;
        private readonly TennisCrowd _crowd;
        private readonly double _playerFrame, _onlookerFrame;
        private double _nextPlayer, _nextOnlooker;
        private bool _isNew = true;
        private V3 _last;
        private bool _hasLast;

        public TwoPcs(double ping, double jitter, double loss, int onlookersRate, int playersRate = 90)
        {
            Line = new SeenLine(ping, jitter, loss, 11);
            _crowd = new TennisCrowd(Line);
            Game = new TennisGame(() => Time);
            _playerFrame = 1.0 / playersRate;
            _onlookerFrame = 1.0 / onlookersRate;
        }

        public void Run(double seconds)
        {
            for (double until = Time + seconds; Time < until; Time += 0.001)
            {
                Line.Time = Time;
                if (Time >= _nextPlayer)
                {
                    _nextPlayer += _playerFrame;
                    Play();
                }
                if (Time >= _nextOnlooker)
                {
                    _nextOnlooker += _onlookerFrame;
                    See();
                }
            }
        }

        private void Play()
        {
            Game.IsReady = true;
            Game.Poll(Time);
            var input = new FrameInput { Now = Time, Shown = Time + Lead, Rate = 90, IsReady = true };
            input.Bat = new RawBat { Place = new V3(-2.5, 0.5, 0.3), Way = new Rot(0, 0, 0, 1), IsValid = true };
            Game.Play(ref input, out Picture picture);
            while (Game.TryNews(out News news))
            {
                Played.Add((news.At, news.Kind));
            }
            BallState state = Game.Match != null && picture.HasBall ? Game.Match.SeeBall(out _, out _, out _, out _) : BallState.None;
            Player.Add(new Drawn { Shown = input.Shown, Picture = picture, IsFlying = state == BallState.Flying });
            if (IsLooking)
            {
                _crowd.Frame(Game, in input, in picture, default, _isNew);
                _isNew = false;
            }
            else
            {
                _crowd.Rest();
                _isNew = true;
            }
        }

        private void See()
        {
            double shown = Time + Lead + OtherClock;
            Line.Bring(Onlooker, shown - Lead, shown);
            if (!Onlooker.Frame(shown, out SeenPicture seen))
            {
                return;
            }
            while (Onlooker.TryNews(out News news, out _))
            {
                news.At += HisShown() - shown; // By the player's clock.
                Heard.Add(news);
            }
            Pictures++;
            Compare(HisShown(), in seen);
        }

        /// <summary>Where the player's clock was when he drew what is seen now.</summary>
        private double HisShown() => Time + Codec.Since(Onlooker.SeenStamp, Codec.StampOf(Time));

        private void Compare(double his, in SeenPicture seen)
        {
            int next = Player.Count - 1;
            while (next > 0 && Player[next - 1].Shown > his)
            {
                next--;
            }
            if (next <= 0)
            {
                return;
            }
            Drawn a = Player[next - 1], b = Player[next];
            double u = (his - a.Shown) / (b.Shown - a.Shown);
            if (u < 0 || u > 1.5 || !a.Picture.HasBall || !b.Picture.HasBall)
            {
                _hasLast = false;
                return;
            }
            OffBat.Add((V3.Add(a.Picture.MyBat.Place, b.Picture.MyBat.Place - a.Picture.MyBat.Place, u) - seen.Picture.MyBat.Place).Len);
            if (a.Picture.HasFriendBat && seen.Picture.HasFriendBat)
            {
                OffOther.Add((V3.Add(a.Picture.FriendBat.Place, b.Picture.FriendBat.Place - a.Picture.FriendBat.Place, u) - seen.Picture.FriendBat.Place).Len);
            }
            if (!seen.Picture.HasBall)
            {
                Unseen++;
                return;
            }
            // Between two of his pictures the ball may have turned round on a bat or on the table. Then either place is right.
            V3 way = b.Picture.Ball - a.Picture.Ball;
            double off = Math.Min((V3.Add(a.Picture.Ball, way, u) - seen.Picture.Ball).Len,
                Math.Min((V3.Add(a.Picture.Ball, a.Picture.BallSpeed, his - a.Shown) - seen.Picture.Ball).Len,
                    (V3.Add(b.Picture.Ball, b.Picture.BallSpeed, his - b.Shown) - seen.Picture.Ball).Len));
            Off.Add(off);
            if (_hasLast)
            {
                Leaps.Add((seen.Picture.Ball - _last).Len / _onlookerFrame);
            }
            _last = seen.Picture.Ball;
            _hasLast = true;
        }
    }

    private static double Share(List<double> of, double share)
    {
        if (of.Count == 0)
        {
            return double.NaN;
        }
        var sorted = new List<double>(of);
        sorted.Sort();
        return sorted[Math.Min(sorted.Count - 1, (int)(share * sorted.Count))];
    }

    private static MatchRules Match => new() { Mode = PlayMode.Match, Serve = ServeRules.Normal, BestOf = 1, ChangeEnds = true, First = Side.A };

    private static void Look(string name, double ping, double jitter, double loss, int rate)
    {
        TennisGame.AutoPlay = RobotLevel.Club;
        try
        {
            var pcs = new TwoPcs(ping, jitter, loss, rate);
            pcs.Game.PlayRobot(GameKind.Computer, RobotLevel.Club, Side.A, 1, Match, HelpLevel.Off, BatKind.Spinny, 9, 0);
            pcs.Run(1.0);
            pcs.Off.Clear();
            pcs.OffBat.Clear();
            pcs.OffOther.Clear();
            pcs.Run(45.0);
            string many = $"{pcs.Off.Count} pictures, half {Share(pcs.Off, 0.5) * 1000:0} mm, 99 of 100 {Share(pcs.Off, 0.99) * 1000:0} mm, most {Share(pcs.Off, 1) * 1000:0} mm, unseen {pcs.Unseen}";
            Check($"{name} the ball of who looks on is where the player's is", pcs.Off.Count > 700 && Share(pcs.Off, 0.99) < 0.05 && Share(pcs.Off, 0.5) < 0.01, many);
            Check($"{name} it is always there when his is", pcs.Unseen < pcs.Pictures / 100, $"{pcs.Unseen} of {pcs.Pictures}");
            Check($"{name} his bat is where he has it", Share(pcs.OffBat, 0.95) < 0.05, $"95 of 100: {Share(pcs.OffBat, 0.95) * 1000:0} mm");
            Check($"{name} and the computer's as well", Share(pcs.OffOther, 0.95) < 0.05, $"95 of 100: {Share(pcs.OffOther, 0.95) * 1000:0} mm");
            Check($"{name} no ball leaps", Share(pcs.Leaps, 0.995) < 35, $"{Share(pcs.Leaps, 0.995):0.0} m/s");
            IReferee truth = pcs.Game.Match.Truth;
            pcs.Game.IsReady = false;
            pcs.Run(0.4);
            SeenReferee seen = pcs.Onlooker.Referee;
            bool isSame = seen.Score.A == truth.Score.A && seen.Score.B == truth.Score.B && seen.Score.GamesA == truth.Score.GamesA && seen.Score.Server == truth.Score.Server
                && seen.LastCall.Verdict == truth.LastCall.Verdict && seen.LastCall.Why == truth.LastCall.Why && string.Join(" ", seen.Games) == string.Join(" ", truth.Games);
            Check($"{name} the score is the same", isSame && truth.Score.A + truth.Score.B + truth.Games.Count > 2, $"{truth.Score.A}:{truth.Score.B} and {seen.Score.A}:{seen.Score.B}");
            Sounds(name, pcs);
        }
        finally
        {
            TennisGame.AutoPlay = null;
        }
    }

    /// <summary>Each stroke and bounce that the player hears is heard by who looks on, once and at the same moment of the picture.</summary>
    private static void Sounds(string name, TwoPcs pcs)
    {
        int found = 0, all = 0, strokes = 0, heardStrokes = 0, calls = 0, heardCalls = 0;
        double worst = 0;
        foreach ((double at, NewsKind kind) in pcs.Played)
        {
            if (at < 2 || at > pcs.Time - 1)
            {
                continue;
            }
            calls += kind == NewsKind.Call ? 1 : 0;
            if (kind is not (NewsKind.MyStroke or NewsKind.FriendStroke or NewsKind.TableBounce or NewsKind.NetTouch))
            {
                continue;
            }
            bool isStroke = kind is NewsKind.MyStroke or NewsKind.FriendStroke;
            strokes += isStroke ? 1 : 0;
            all++;
            NewsKind like = isStroke ? NewsKind.FriendStroke : kind;
            double least = 1;
            foreach (News news in pcs.Heard)
            {
                least = news.Kind == like ? Math.Min(least, Math.Abs(news.At - at)) : least;
            }
            found += least < 0.025 ? 1 : 0;
            worst = least < 0.025 ? Math.Max(worst, least) : worst;
        }
        foreach (News news in pcs.Heard)
        {
            heardStrokes += news.Kind == NewsKind.FriendStroke && news.At >= 2 && news.At <= pcs.Time - 1 ? 1 : 0;
            heardCalls += news.Kind == NewsKind.Call && news.At >= 2 ? 1 : 0;
        }
        // A stroke that was lost on the way and sent again comes too late to be heard with the ball.
        Check($"{name} he hears what the player hears", all > 60 && found >= 0.93 * all, $"{found} of {all}, up to {worst * 1000:0} ms apart");
        Check($"{name} no stroke twice", Math.Abs(heardStrokes - strokes) <= Math.Max(1, strokes / 40), $"{heardStrokes} of {strokes}");
        Check($"{name} and the calls", Math.Abs(heardCalls - calls) <= 1 && calls > 2, $"{heardCalls} of {calls}");
    }

    // ---------- Coming and going ----------

    private static void ComesInTheMiddle()
    {
        TennisGame.AutoPlay = RobotLevel.Club;
        try
        {
            var pcs = new TwoPcs(0.040, 0.003, 0.0, 72) { IsLooking = false };
            pcs.Game.PlayRobot(GameKind.Computer, RobotLevel.Club, Side.B, 2, Match, HelpLevel.Off, BatKind.AllRound, 4, 0);
            pcs.Run(12.0);
            Check("nobody looks on: nothing is sent", pcs.Line.Events == 0 && pcs.Line.Packets == 0);
            for (int i = 0; i < 4000 && pcs.Game.Phase != Phase.Fly; i++)
            {
                pcs.Run(0.001);
            }
            pcs.Run(0.1);
            bool isMiddle = pcs.Game.Phase is Phase.Fly or Phase.In or Phase.Cross;
            pcs.IsLooking = true;
            double from = pcs.Time;
            while (pcs.Off.Count == 0 && pcs.Time < from + 2)
            {
                pcs.Run(0.01);
            }
            double took = pcs.Time - from;
            pcs.Run(0.3);
            Check("somebody comes in the middle of a rally and sees the ball at once", isMiddle && took < 0.35, $"after {took * 1000:0} ms");
            Check("it is the right place at once", Share(pcs.Off, 1) < 0.08, $"most {Share(pcs.Off, 1) * 1000:0} mm");
            Check("with the score", !pcs.Onlooker.IsLacking && pcs.Onlooker.Referee.Score.A == pcs.Game.Match.Truth.Score.A && pcs.Onlooker.Game.Kind == GameKind.Computer
                && pcs.Onlooker.Game.Side == Side.B);

            // Another game begins while he looks on.
            byte before = pcs.Onlooker.Game.Number;
            pcs.Game.PlayRobot(GameKind.KnockUp, RobotLevel.KnockUp, Side.A, 3, new MatchRules { Mode = PlayMode.Free, BestOf = 1, First = Side.A }, HelpLevel.Off, BatKind.AllRound, 4, 0);
            pcs.Off.Clear();
            pcs.Run(10.0);
            Check("the player begins another game", pcs.Onlooker.Game.Number != before && pcs.Onlooker.Game.Kind == GameKind.KnockUp && pcs.Onlooker.Referee.Rules.Mode == PlayMode.Free
                && pcs.Off.Count > 300 && Share(pcs.Off, 0.99) < 0.05, $"{pcs.Off.Count} pictures, {Share(pcs.Off, 0.99) * 1000:0} mm");
            Check("and the strokes of the warm-up are counted", Math.Abs(pcs.Onlooker.Referee.Strokes - pcs.Game.Match.Truth.Strokes) <= 1, $"{pcs.Onlooker.Referee.Strokes}");

            // The line is gone for a while, and comes back.
            pcs.Line.IsDeaf = true;
            pcs.Run(4.0);
            pcs.Line.IsDeaf = false;
            pcs.Off.Clear();
            pcs.Run(3.0);
            pcs.Off.Clear();
            pcs.Run(4.0);
            Check("after four seconds without a line everything is right again", Share(pcs.Off, 0.99) < 0.05 && pcs.Off.Count > 50, $"{Share(pcs.Off, 0.99) * 1000:0} mm");
        }
        finally
        {
            TennisGame.AutoPlay = null;
        }
    }

    private static void AtTheMachine()
    {
        var pcs = new TwoPcs(0.040, 0.003, 0.01, 72);
        pcs.Game.PlayMachine(MachineProgram.Mixed, Side.A, HelpLevel.Off, BatKind.AllRound, 3);
        pcs.Run(14.0);
        TennisOnlooker seen = pcs.Onlooker;
        Check("the ball machine throws where it does for the player", pcs.Off.Count > 300 && Share(pcs.Off, 0.99) < 0.05, $"{pcs.Off.Count} pictures, {Share(pcs.Off, 0.99) * 1000:0} mm");
        Check("it has thrown as many", seen.Fed == pcs.Game.Machine.Fed && seen.Fed > 3 && seen.HasNext && (seen.Mouth - pcs.Game.Machine.Mouth).Len == 0, $"{seen.Fed}");
        double next = seen.NextAt - OtherClock - pcs.Time - Lead, his = pcs.Game.Machine.NextAt - pcs.Time - Lead;
        Check("and turns to the next ball at the right moment", Math.Abs(next - his) < 0.15 && (seen.NextBall.V - pcs.Game.Machine.NextBall.V).Len < 0.01, $"in {next:0.00} s, his {his:0.00} s");
        int throws = 0;
        foreach (News news in pcs.Heard)
        {
            throws += news.Kind == NewsKind.FriendStroke ? 1 : 0;
        }
        Check("each throw is heard", Math.Abs(throws - seen.Fed) <= 1, $"{throws} of {seen.Fed}");
    }

    /// <summary>What it costs the line.</summary>
    private static void Quiet()
    {
        TennisGame.AutoPlay = RobotLevel.Club;
        try
        {
            var pcs = new TwoPcs(0.040, 0.0, 0.0, 72);
            pcs.Game.PlayRobot(GameKind.Computer, RobotLevel.Club, Side.A, 1, Match, HelpLevel.Off, BatKind.AllRound, 9, 0);
            pcs.Run(30.0);
            Check("a few events a second and no more than sixty packets", pcs.Line.Events < 30 * 8 && pcs.Line.Packets <= 30 * 62 + 60, $"{pcs.Line.Events / 30.0:0.0} and {pcs.Line.Packets / 30.0:0.0} a second");
            pcs.Line.IsDeaf = true;
            pcs.Run(3.5);
            pcs.Onlooker.Frame(pcs.Time + Lead + OtherClock, out SeenPicture seen);
            Check("three seconds without a word are noticed", seen.Picture.IsWaiting);
        }
        finally
        {
            TennisGame.AutoPlay = null;
        }
    }
}
