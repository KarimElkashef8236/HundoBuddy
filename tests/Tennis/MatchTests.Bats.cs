using System;
using System.Linq;
using System.Reflection;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.Tennis.BallTests;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.
using PlayMode = HundoBuddy.Tennis.PlayMode;

// The controller goes out of sight in the middle of a stroke.
internal static partial class MatchTests
{
    private static void RunBats()
    {
        LateBounces();
        TwoRubbers();
        BlindStrokes();
        OnePicture();
        Test("a ball that goes through the bat because the controller was only just seen again is a let", -0.075, 0.004, true);
        Test("but not when it was seen all the time", 1.0, 1.0, false);

        void Test(string name, double from, double to, bool isLet)
        {
            Call[] calls = All(3 * Games, seed => MissBlind(seed, from, to));
            int lets = calls.Count(call => call.Verdict == Verdict.Let && call.Why == BatLost), points = calls.Count(call => call.Verdict == Verdict.Point);
            Check($"tennis match: {name}", (isLet ? lets : points) == calls.Length, $"{lets} lets and {points} points of {calls.Length}");
        }
    }

    /// <summary>A ball that falls off the table long after the stroke, when nobody has another one yet.</summary>
    private static void LateBounces()
    {
        const BindingFlags Inside = BindingFlags.NonPublic | BindingFlags.Instance;
        Setting setting = Clean(1);
        setting.Rules.First = Side.B;
        setting.Rules.Mode = PlayMode.Free;
        var game = new TwoPcs(setting);
        TennisMatch match = game.A.Match;
        game.OnInput = pc =>
        {
            pc.Input.Hand.IsTracked = false;
            pc.Input.IsReady = false;
        };
        game.Run(1);
        // It rolls towards the end of the table and is there after five seconds or so.
        double zero = game.A.Shown;
        var ball = (Flight)typeof(TennisMatch).GetField("_out", Inside).GetValue(match);
        ball.Compute(new Launch { P = new V3(0.62, 0.3, 0.03), V = new V3(0.32, 0, 0), By = Side.A, Kind = HitKind.Free });
        typeof(TennisMatch).GetField("_outZero", Inside).SetValue(match, zero);
        ((OutgoingBall)typeof(TennisMatch).GetField("_slide", Inside).GetValue(match)).Start(zero, 0.0, 0.0, false);
        MethodInfo show = typeof(TennisMatch).GetMethod("Show", Inside);
        show.Invoke(match, new[] { Enum.Parse(show.GetParameters()[0].ParameterType, "Outgoing"), ball });
        int heard = 0;
        double worst = 0;
        game.OnFrame = (pc, _) =>
        {
            foreach (News news in pc.News.Where(news => pc == game.A && news.Kind == NewsKind.FloorBounce && news.At > zero + Flight.Longest))
            {
                heard++;
                worst = Math.Max(worst, news.At - TennisNumbers.BounceAhead - pc.Shown);
            }
        };
        game.Run(14);
        int real = Enumerable.Range(0, ball.EventsUntil(13)).Count(i => ball.Event(i).What == Mark.Floor && ball.Event(i).Impact > 0.2);
        Check("tennis match: a ball that falls off the table after 5 s is seen and heard to do so", real >= 3 && heard >= real && worst < 0.02 && Watcher.IsLying(game.A.Picture.Ball) && game.A.Picture.Ball.z < -0.5,
            $"{heard} bounces heard of {real}, ball at {game.A.Picture.Ball.x:F2}, {game.A.Picture.Ball.z:F2}");
    }

    private sealed class Blind
    {
        public int Good, Lets, Bad, Edges, TooSoon;
    }

    /// <summary>
    /// A friend with this version sees both rubbers and how the bat is held. One with 0.7.0 would drop every message about a
    /// bat that he doesn't know, and then nobody could serve, so he is told of one that he knows.
    /// </summary>
    private static void TwoRubbers()
    {
        string wrong = "";
        foreach (bool isNew in new[] { false, true })
        {
            Setting setting = Clean(3);
            var game = new TwoPcs(setting);
            var bat = new Rubbers(BatKind.LongPimples, BatKind.Spinny);
            game.A.Match = new TennisMatch(TwoPcs.MatchId, 1, Side.A, setting.Rules, setting.Help, bat, game.A.Out) { IsFriendNew = isNew };
            game.OnInput = pc => pc.Input.IsPen = true;
            game.Run(1.0);
            Picture his = game.B.Picture;
            Rubbers right = isNew ? bat : new Rubbers(BatKind.Spinny, BatKind.Spinny);
            wrong += his.HasFriendBat && his.FriendBatKind.Equals(right) && his.IsFriendPen == isNew ? "" : $" {isNew}: {his.FriendBatKind.Red} {his.FriendBatKind.Black} {his.IsFriendPen}";
        }
        Check("tennis match: a friend with this version sees both rubbers, one with 0.7.0 a bat that he knows", wrong == "", wrong);
    }

    /// <summary>
    /// Two robots that make no mistakes. One of them can't see its controller for a while in each stroke, until shortly
    /// before the ball. Where the bat is then, is partly a guess, so it may be a let, but never a stroke that costs the point.
    /// Only a ball that really came to the edge of the blade may go astray, and that is rare.
    /// </summary>
    private static void BlindStrokes()
    {
        RobotLevel[] levels = { RobotLevel.Friendly, RobotLevel.Club, RobotLevel.Strong };
        Blind[] all = All(levels.Length * Games, seed => PlayBlind(seed, levels[seed % levels.Length]));
        int good = all.Sum(one => one.Good), lets = all.Sum(one => one.Lets), bad = all.Sum(one => one.Bad), edges = all.Sum(one => one.Edges);
        Check("tennis match: a bat that slides back to its controller never strikes a ball away", bad == 0 && edges <= 1 + good / 500 && good > 20 * Games && good > 2 * lets,
            $"{good} land, {lets} lets, {bad} points lost by a stroke, {edges} by the edge");
        Check("tennis match: and its sound is never told for a wrong moment", all.All(one => one.TooSoon == 0), $"{all.Sum(one => one.TooSoon)}");
    }

    /// <summary>
    /// Before half of one player's strokes his controller isn't seen for one single picture, 5 to 50 ms before the ball.
    /// Nobody notices that, so his strokes have to count, good and bad ones, and he may not lose more points by it.
    /// </summary>
    private static void OnePicture()
    {
        foreach (double rate in new[] { 72.0, 120.0 })
        {
            var all = All(2 * Games, seed => PlayWithGaps(seed, rate));
            int gaps = all.Sum(one => one.Gaps), lets = all.Sum(one => one.Lets), points = all.Sum(one => one.Points), lost = all.Sum(one => one.Lost);
            Check($"tennis match: one picture without tracking makes no hole in the bat, {rate} a second",
                gaps > 25 * Games && lets < 0.04 * gaps && lost < 0.62 * points, $"{gaps} times: {lets} lets, {lost} of {points} points lost");
        }
    }

    private static (int Gaps, int Lets, int Points, int Lost) PlayWithGaps(int seed, double rate)
    {
        Setting setting = Clean(seed);
        setting.RateA = rate;
        var game = new TwoPcs(setting);
        var random = new Random(seed);
        double meets = double.NaN, from = double.NaN;
        int gaps = 0, lets = 0, points = 0, lost = 0;
        game.OnInput = pc =>
        {
            double at = game.A.Robot.StrikeAt;
            if (pc != game.A)
            {
                return;
            }
            if (at > pc.Shown && at < pc.Shown + 0.2 && at != meets)
            {
                meets = at;
                from = random.NextDouble() < 0.5 ? at - 1 / rate - Between(random, 0.005, 0.05) : double.NaN;
            }
            if (pc.Shown >= from)
            {
                pc.Input.Bat.IsValid = false;
                from = double.NaN;
                gaps++;
            }
        };
        game.OnFrame = (pc, _) =>
        {
            foreach (News news in pc.News.Where(news => pc == game.A && news.Kind == NewsKind.Call))
            {
                lets += news.Call.Why == BatLost ? 1 : 0;
                points += news.Call.Verdict == Verdict.Point ? 1 : 0;
                lost += news.Call.Verdict == Verdict.Point && news.Call.For == Side.B ? 1 : 0;
            }
        };
        game.Run(200, () => game.IsOver);
        return (gaps, lets, points, lost);
    }

    private static Blind PlayBlind(int seed, RobotLevel level)
    {
        Setting setting = Clean(seed);
        setting.LevelA = setting.LevelB = level;
        setting.Rules.Serve = ServeRules.Easy;
        setting.Rules.First = Side.B;
        var game = new TwoPcs(setting);
        game.A.Robot.Errors = game.B.Robot.Errors = 0;
        var random = new Random(seed);
        var result = new Blind();
        double meets = double.NaN, from = 0, to = 0;
        bool isOpen = false;
        RawBat seen = default;
        game.OnInput = pc =>
        {
            if (pc != game.A)
            {
                return;
            }
            if (pc.Robot.StrikeAt > pc.Shown - 0.5 && pc.Robot.StrikeAt != meets && pc.Match.Incoming != null)
            {
                meets = pc.Robot.StrikeAt;
                to = meets - Between(random, 0.005, 0.05);
                from = to - Between(random, 0.05, 0.11);
                isOpen = true;
            }
            if (isOpen && pc.Shown >= from && pc.Shown < to)
            {
                pc.Input.Bat = seen;
                pc.Input.Bat.IsValid = false;
            }
            seen = pc.Input.Bat;
        };
        // A bat that is back on its controller may tell it, but then the stroke has to come, and at that moment.
        double told = double.NaN;
        bool isAstray = false;
        game.OnFrame = (pc, _) =>
        {
            foreach (News news in pc.News.Where(_ => pc == game.A))
            {
                if (news.Kind == NewsKind.MyStroke && isAstray)
                {
                    result.Edges += news.IsRim ? 1 : 0;
                    result.Bad += news.IsRim ? 0 : 1;
                    isAstray = false;
                }
                if (news.Kind == NewsKind.MyStrokeSoon && pc.Shown >= from && pc.Shown < to + 0.02)
                {
                    told = news.At;
                    result.TooSoon += pc.Shown < to && pc.Match.Incoming != null && !pc.Input.Bat.IsValid ? 1 : 0;
                }
                else if (!double.IsNaN(told) && news.Kind is NewsKind.MyStroke or NewsKind.Silence)
                {
                    result.TooSoon += news.Kind == NewsKind.Silence ? news.At == told ? 1 : 0 : Math.Abs(news.At - told) > 0.002 ? 1 : 0;
                    told = double.NaN;
                }
            }
        };
        game.OnSaid = (pc, parcel) =>
        {
            if (pc != game.A || !isOpen)
            {
                return;
            }
            if (parcel.Type == Codec.HitEvent && Codec.TryRead(parcel.Data, parcel.Floats, pc.Match.Round, pc.Me, out HitMessage hit) && hit.BeforeTime > 0.0)
            {
                result.Good += hit.Card <= 1 ? 1 : 0;
                isAstray = hit.Card > 1;
                isOpen = false;
            }
            else if (TryEnd(pc, parcel, out EndMessage end))
            {
                result.Lets += end.Call.Verdict == Verdict.Let ? 1 : 0;
                result.Bad += end.Call.Verdict != Verdict.Let && end.Fact == Fact.Hit ? 1 : 0;
                isOpen = false;
            }
        };
        game.Run(60, () => game.IsOver);
        return result;
    }

    /// <summary>
    /// The bat waits half a metre behind the place where the ball will be, and is there in no time: 8 m/s. The controller is
    /// out of sight from one moment to another, in seconds after the bat and the ball meet.
    /// </summary>
    /// <returns>The call.</returns>
    private static Call MissBlind(int seed, double from, double to)
    {
        const double Speed = 8.0, Starts = -0.07, Behind = 0.25;
        var game = new TwoPcs(Clean(seed));
        game.Run(AFewRallies);
        TwoPcs.Pc blind = null;
        double meets = 0;
        var ball = new Flight();
        Call call = default;
        RawBat seen = default;
        game.OnInput = pc =>
        {
            TennisMatch match = pc.Match;
            if (blind == null && match.Incoming != null && match.Incoming.Card == 0 && match.Truth.Strokes > 0 && pc.Shown - match.IncomingZero < 0.1)
            {
                ball.Compute(match.Incoming.Start);
                double passes = ball.PassesAt(Behind);
                // A short one that bounces twice on the table is a point, whatever the bat does.
                if (Enumerable.Range(0, ball.EventCount).Count(i => ball.Event(i).What == Mark.Court && ball.Event(i).On == pc.Me && ball.Event(i).Time < passes) == 1)
                {
                    blind = pc;
                    meets = match.IncomingZero + passes;
                }
            }
            if (pc != blind || call.Verdict != Verdict.None)
            {
                return;
            }
            ball.At(meets - match.IncomingZero, out V3 place, out _, out _);
            double left = pc.Shown - meets;
            // To the side of the ball when nothing is lost: then it is a plain miss.
            var aside = new V3(0, from > 0.5 ? 0.5 : 0.0, 0);
            pc.Input.Bat.Place = place + aside + new V3(-Sides.Sign(pc.Me) * Speed * Math.Min(0.05, Math.Max(Starts, left)), 0, 0);
            pc.Input.Bat.Way = RobotArm.Facing(new V3(-Sides.Sign(pc.Me), 0, 0), new V3(0, -Sides.Sign(pc.Me), 0), true);
            pc.Input.Bat.IsValid = left < from || left >= to;
            pc.Input.Bat.Place = pc.Input.Bat.IsValid ? pc.Input.Bat.Place : seen.Place;
            pc.Input.Hand.Palm = place + new V3(Sides.Sign(pc.Me), 0, -0.5);
            seen = pc.Input.Bat;
        };
        game.OnSaid = (pc, parcel) => call = pc == blind && TryEnd(pc, parcel, out EndMessage end) ? end.Call : call;
        game.Run(60, () => call.Verdict != Verdict.None);
        return call;
    }
}
