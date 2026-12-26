using System;
using System.Linq;
using System.Reflection;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.
using PlayMode = HundoBuddy.Tennis.PlayMode;

/// <summary>Without a score, clocks at their turn, rubbish from the line, and that nothing is thrown away.</summary>
internal static partial class MatchTests
{
    private static void RunRest()
    {
        WithoutScore();
        DroppedToss();
        ClockTurns();
        Rubbish();
        NoGarbage();
    }

    /// <summary>In a warm-up the ball is with one of them again soon, wherever it died.</summary>
    private static void WithoutScore()
    {
        Setting setting = Clean(5);
        setting.Rules.Mode = PlayMode.Free;
        setting.LevelA = setting.LevelB = RobotLevel.Friendly;
        var game = new TwoPcs(setting);
        int ends = 0, wrong = 0, onA = 0;
        double endedAt = double.NaN, longest = 0;
        Side owner = Side.None;
        game.OnSaid = (pc, parcel) =>
        {
            if (parcel.Type == Codec.EndEvent && Codec.TryRead(parcel.Floats, pc.Match.Round, out EndMessage end))
            {
                ends++;
                onA += end.Who == Side.A ? 1 : 0;
                owner = end.Who;
                endedAt = game.Time;
            }
        };
        game.OnFrame = (pc, _) =>
        {
            foreach (News news in pc.News)
            {
                if (news.Kind == NewsKind.BallTaken && !double.IsNaN(endedAt))
                {
                    wrong += pc.Me == owner ? 0 : 1;
                    longest = Math.Max(longest, game.Time - endedAt);
                    endedAt = double.NaN;
                }
            }
        };
        // Stand aside now and then, so that the ball also dies behind each of them.
        game.OnInput = pc =>
        {
            if ((int)(game.Time / 4) % 3 == (int)pc.Me)
            {
                StepAside(pc);
            }
        };
        game.Run(TableTennisTests.IsLong ? 1200 : 200);
        bool isEnough = ends > 30 && onA > 5 && ends - onA > 5;
        Check("tennis match: in a warm-up the ball belongs to the side where it died, a second later", isEnough && wrong == 0 && longest < 1.6,
            $"{ends} balls, {onA} on one side, {wrong} wrong, {longest:F1} s at the most");
    }

    /// <summary>
    /// Somebody throws the ball up and pulls hand and bat away. The friend sees it fall to the floor as he does. It used to
    /// stop at the height of the hand until the next packet came, so it fell in leaps.
    /// </summary>
    private static void DroppedToss()
    {
        var games = All(Games, seed =>
        {
            Setting setting = Clean(seed);
            setting.Line = new LineKind { Ping = 0.12, Jitter = 0.010, Loss = seed % 2 == 0 ? 0.25 : 0 }; // The throw itself is often lost.
            setting.RateA = 36;
            setting.RateB = 120;
            var game = new TwoPcs(setting);
            var watcher = new Watcher(game);
            game.OnInput = pc =>
            {
                if (pc.Match.Truth.Phase == Phase.Hold && pc.Match.Truth.Word == pc.Me && pc.Picture.HasBall && !pc.Picture.IsBallHeld)
                {
                    StepAside(pc);
                }
            };
            double lowest = 0;
            int pictures = 0;
            game.OnFrame += (pc, _) => // The watcher looks, too.
            {
                Picture seen = pc.Picture;
                if (pc.Match.Truth.Phase == Phase.Hold && pc.Match.Truth.Word != pc.Me && seen.HasBall && !seen.IsBallHeld)
                {
                    lowest = Math.Min(lowest, seen.Ball.z);
                    pictures++;
                }
            };
            game.Run(20);
            return (IsSmooth: watcher.Wrong[(int)Watcher.Row.NoJump] == 0, Lowest: lowest, Pictures: pictures, First: watcher.First[(int)Watcher.Row.NoJump]);
        });
        Check("tennis match: a tossed ball that nobody catches falls to the floor at the friend, too", games.All(game => game.Pictures > 50 && game.Lowest is < -0.65 and > -0.745),
            $"down to {games.Min(game => game.Lowest):F3} m, {games.Min(game => game.Pictures)} pictures at least");
        Check("tennis match: and it falls smoothly", games.All(game => game.IsSmooth), games.Select(game => game.First).FirstOrDefault(text => text != null) ?? "");
    }

    /// <summary>The number that packets carry instead of the time begins again after three days.</summary>
    private static void ClockTurns()
    {
        Setting setting = Clean(3);
        const double Turn = (Codec.StampMask + 1.0) / 4000;
        setting.Apart = Turn - 40;
        var game = new TwoPcs(setting);
        var watcher = new Watcher(game);
        game.Run(TableTennisTests.IsLong ? 300 : 60, () => game.IsOver);
        watcher.Finish(false);
        Check("tennis match: nobody notices when the clock of the packets turns", watcher.IsFine && watcher.Strokes > 20 && game.B.Now > Turn, watcher.ToString());

        // The very first packet can be there before the first picture.
        setting.RateB = 5;
        game = new TwoPcs(setting);
        bool isNumber = true;
        game.OnFrame = (pc, _) =>
        {
            Picture now = pc.Picture;
            isNumber &= !double.IsNaN(now.Ball.x + now.FriendBat.Place.x + now.FriendPalm.x + now.MyBat.Place.x);
        };
        game.Run(5);
        Check("tennis match: a packet that is there before the first picture does no harm", isNumber);
    }

    /// <summary>Whatever comes from the line, it doesn't throw and the match goes on.</summary>
    private static void Rubbish()
    {
        var game = new TwoPcs(Clean(7));
        var random = new Random(4);
        string failed = null;
        float Any() => random.Next(4) switch
        {
            0 => float.NaN, 1 => float.PositiveInfinity, 2 => (float)(random.NextDouble() * 1e9), _ => BitConverter.ToSingle(BitConverter.GetBytes(random.Next()), 0),
        };
        Seven Some() => new() { A = Any(), B = Any(), C = Any(), D = Any(), E = Any(), F = Any(), G = Any() };
        game.OnInput = pc =>
        {
            try
            {
                TennisMatch match = pc.Match;
                match.OnEvent((byte)random.Next(256), (byte)random.Next(256), Some(), pc.Now);
                match.OnEvent(Codec.HitEvent, (byte)(match.Count + 1), Some(), pc.Now);
                match.OnStream(random.NextDouble() * 1e16, true, Some(), true, Some(), true, Some(), pc.Shown);
                match.OnStream(double.NaN, true, Some(), true, Some(), true, Some(), pc.Shown);
                if (game.Frames % 50 == 0)
                {
                    string sheet = match.ToSheet();
                    match.OnSheet(sheet.Substring(0, random.Next(sheet.Length)), pc.Now);
                    match.OnSheet("1|77|" + new string('x', random.Next(50)), pc.Now);
                    match.OnSheet(null, pc.Now);
                }
            }
            catch (Exception e)
            {
                failed ??= e.GetType().Name + " " + e.StackTrace.Split('\n')[0].Trim();
            }
        };
        game.Run(20);
        game.OnInput = null;
        Check("tennis match: rubbish from the line does no harm", failed == null && PlaysOn(game, 20), failed ?? $"{game.A.Match.Count} messages");
    }

    // ---------- Memory ----------

    /// <summary>A line that keeps everything in the same few places.</summary>
    private sealed class CleanLink : ITennisLink
    {
        private readonly BadLink.Parcel[] _all = new BadLink.Parcel[256];
        private int _first, _count;

        public double Time;

        private void Add(in BadLink.Parcel parcel) => _all[(_first + _count++) % _all.Length] = parcel;

        public void Event(byte type, byte data, in Seven floats, bool isUrgent) => Add(new BadLink.Parcel { At = Time + 0.03, Type = type, Data = data, Floats = floats });

        public void Stream(double head, in Seven bat, bool hasCopy, in Seven copy, bool hasHand, in Seven hand) =>
            Add(new BadLink.Parcel { At = Time + 0.03, IsStream = true, Head = head, Floats = bat, HasCopy = hasCopy, Copy = copy, HasHand = hasHand, Hand = hand });

        public void Sheet(string text) => Add(new BadLink.Parcel { At = Time + 0.03, Sheet = text });

        public bool TryNext(out BadLink.Parcel parcel)
        {
            parcel = _all[_first];
            if (_count == 0 || parcel.At > Time)
            {
                return false;
            }
            _first = (_first + 1) % _all.Length;
            _count--;
            return true;
        }
    }

    private static void NoGarbage()
    {
        // The game's own framework can count a single byte, but only tells who asks like this.
        MethodInfo method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        if (method == null)
        {
            Check("tennis match: no garbage in a frame", false, "this framework can't count it");
            return;
        }
        var count = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
        var links = new[] { new CleanLink(), new CleanLink() };
        var matches = new TennisMatch[2];
        var robots = new Robot[2];
        MatchRules rules = Clean(2, 5).Rules;
        for (int i = 0; i < 2; i++)
        {
            robots[i] = new Robot(RobotLevel.Club, 9 + i);
            matches[i] = new TennisMatch(1, 1, i == 0 ? Side.A : Side.B, rules, HelpLevel.ALittle, BatKind.AllRound, links[i]);
        }
        const double Rate = 90, WarmsUp = 30, Lasts = 150;
        long all = 0, worst = 0;
        int frames = 0, dirty = 0;
        for (int step = 0; step < Lasts * Rate; step++)
        {
            double time = 5 + step / Rate;
            links[0].Time = links[1].Time = time;
            for (int i = 0; i < 2; i++)
            {
                TennisMatch match = matches[i];
                long before = count();
                while (links[1 - i].TryNext(out BadLink.Parcel parcel))
                {
                    if (parcel.Sheet != null)
                    {
                        match.OnSheet(parcel.Sheet, time);
                    }
                    else if (parcel.IsStream)
                    {
                        match.OnStream(parcel.Head, true, parcel.Floats, parcel.HasCopy, parcel.Copy, parcel.HasHand, parcel.Hand, time + 0.03);
                    }
                    else
                    {
                        match.OnEvent(parcel.Type, parcel.Data, parcel.Floats, time);
                    }
                }
                match.Poll(time);
                long used = count() - before;
                robots[i].Play(match, time, time + 0.03, (int)Rate, out FrameInput input);
                before = count();
                match.Frame(input);
                while (match.TryNews(out _))
                {
                }
                used += count() - before;
                if (time > 5 + WarmsUp)
                {
                    frames++;
                    all += used;
                    worst = Math.Max(worst, used);
                    dirty += used > 0 ? 1 : 0;
                }
            }
        }
        Check("tennis match: no garbage in a frame", all < 2000 && matches[0].Count > 100,
            $"{all} bytes in {frames} frames and {matches[0].Count} messages, {dirty} frames with some, {worst} at the most");
    }
}
