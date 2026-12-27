using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.
using PlayMode = HundoBuddy.Tennis.PlayMode;

/// <summary>
/// Looks at a game of two PCs from outside, frame by frame, and writes down whatever two players must never see. It works
/// everything out for itself from the messages and the pictures, and believes the matches nothing.
/// </summary>
internal sealed partial class Watcher
{
    /// <summary>What has to be true. The names are those of the design's table.</summary>
    public enum Row
    {
        Same, OneGiver, EndsInTime, OneCall, GetsOn, LateIsLet, RealSpeed, StartsNear, NoJump, NeverHangs, NeverBoth, Sounds, Finishes,
    }

    /// <summary>One side, as far as it can be told from outside.</summary>
    private sealed class Eye
    {
        public TennisMatch Match;
        public Flight Ball;            // The incoming one.
        public double Zero, SeenAt;    // And when it began to come.
        public bool WasThere;
        public int Calls;              // How many the news told in this rally.
        public bool WasRally;
        public double BlendUntil, BlendSpeed;
        public double StandsFor;       // Seconds that the ball hasn't moved.
        public double HeardAt;         // When the message with the last hit arrived.
        public double PacketAt, DeadUntil; // After a dead line his hand is somewhere else, and nothing can hide that.
        public readonly List<News> Ahead = new();
        public readonly Seen[] Last = new Seen[64]; // Pictures, the newest at Pictures - 1.
        public int Pictures, Count;    // Count: of the messages, in the last picture.
    }

    private struct Said
    {
        public byte Type;
        public Side By;
        public double At, Shown, Taken; // Shown: by the clock of who said it.
        public HitMessage Hit;
        public EndMessage End;
        public bool? IsBlack;    // The side of the bat, as the one who struck hears it.
    }

    /// <summary>What one picture had.</summary>
    private struct Seen
    {
        public double Shown;
        public V3 MyBat, FriendBat, Ball, BallSpeed;
        public bool HasBall, IsHeld;
    }

    private readonly TwoPcs _game;
    private readonly Dictionary<TwoPcs.Pc, Eye> _eyes = new();
    private readonly Dictionary<int, Said> _said = new();
    private readonly List<double> _ways = new();
    private double _quietSince, _lastSign;
    private int _rallies;
    private double _lastLate;
    private int _roundsSeen;

    public readonly int[] Wrong = new int[Enum.GetValues(typeof(Row)).Length];
    public readonly string[] First = new string[Enum.GetValues(typeof(Row)).Length];
    public readonly List<double> EndWays = new();
    public readonly List<(double Contact, double Gap)> Gaps = new();
    public readonly List<(bool IsServe, double Off)> StartsOff = new();
    public readonly Dictionary<byte, int> Calls = new();
    public int Rallies => _rallies;
    public int Strokes, Compared, LateHits, LateMisses, LineLets, Bounces, StrokesAhead, StrokesTakenBack, RedHeard, BlackHeard, OtherSideHeard;
    public double WorstJump, LongestWait, WorstEnd, WorstAlong;

    public Watcher(TwoPcs game)
    {
        _game = game;
        _eyes[game.A] = new Eye();
        _eyes[game.B] = new Eye();
        _quietSince = _lastSign = game.Time;
        game.OnSaid = OnSaid;
        game.OnTaken = OnTaken;
        game.OnFrame = OnFrame;
    }

    private void Fail(Row row, string what)
    {
        First[(int)row] ??= $"{_game.Setting} at {_game.Time:F2}: {what}";
        Wrong[(int)row]++;
    }

    private bool IsCalm => _game.Time > _game.CalmSince + 6;

    // ---------- Messages ----------

    private void OnSaid(TwoPcs.Pc pc, BadLink.Parcel parcel)
    {
        if (parcel.Type is not (Codec.HitEvent or Codec.EndEvent or Codec.RuleEvent))
        {
            return;
        }
        _quietSince = _lastSign = _game.Time;
        int count = pc.Match.Count;
        if (_roundsSeen != _game.Restarts)
        {
            _roundsSeen = _game.Restarts; // The numbers of what only one of them had are given again.
            _said.Clear();
        }
        if (_said.TryGetValue(count, out Said other) && other.By != pc.Me)
        {
            Fail(Row.OneGiver, $"both gave message {count}");
        }
        var said = new Said { Type = parcel.Type, By = pc.Me, At = _game.Time, Shown = pc.Shown, Taken = double.NaN };
        if (parcel.Type == Codec.HitEvent)
        {
            Codec.TryRead(parcel.Data, parcel.Floats, pc.Match.Round, pc.Me, out said.Hit);
            Strokes++;
            _rallies += said.Hit.BeforeTime == 0 ? 1 : 0;
        }
        else if (parcel.Type == Codec.EndEvent)
        {
            Codec.TryRead(parcel.Floats, pc.Match.Round, out said.End);
            CheckEnd(pc, said.End);
            byte why = said.End.Call.Why;
            Calls[why] = Calls.TryGetValue(why, out int n) ? n + 1 : 1;
            LineLets += why == 33 ? 1 : 0;
        }
        _said[count] = said;
    }

    /// <summary>The end must come when the ball ends in the judge's own picture, and a hit that was very late never costs him the point.</summary>
    private void CheckEnd(TwoPcs.Pc judge, in EndMessage end)
    {
        if (_game.Setting.Rules.Mode == PlayMode.Free || end.IsTossed)
        {
            return;
        }
        Eye eye = _eyes[judge];
        if (eye.Ball == null)
        {
            return;
        }
        if (end.Fact != Fact.Hit)
        {
            double late = judge.Shown - eye.Zero - EndOf(eye.Ball);
            WorstEnd = IsCalm ? Math.Max(WorstEnd, late) : WorstEnd;
            if ((late > (_game.Setting.Hitches > 0 ? 0.35 : 0.2) || late < 0) && IsCalm)
            {
                Fail(Row.EndsInTime, $"the call {end.Call.Why} came {late:F2} s after the ball's end");
            }
        }
        // The usual way there is in it, so only what is far beyond the limit is certain.
        if (_lastLate > 0.150 + 0.030 && eye.Ball.Card <= 1 && IsMissed(end.Call.Why))
        {
            LateMisses++;
            if (end.Call.Verdict == Verdict.Point && end.Call.For != judge.Me)
            {
                Fail(Row.LateIsLet, $"a point for a hit that came {_lastLate * 1000:F0} ms late");
            }
        }
    }

    private static bool IsMissed(byte why) => why is 1 or 2 or 8 or 31 or 32 or 33;

    /// <summary>Ball time at which nobody can do anything any more.</summary>
    private static double EndOf(Flight ball)
    {
        bool isGood = ball.Card == 0 || (ball.Card == 1 && ball.Start.Kind != HitKind.Serve);
        if (!isGood)
        {
            return ball.CardTime;
        }
        for (int i = 0; i < ball.EventCount; i++)
        {
            FlightEvent touch = ball.Event(i);
            if (touch.Time > ball.Lands + 1e-9 && touch.What is not (Mark.Net or Mark.Past))
            {
                return touch.Time;
            }
        }
        return 5;
    }

    private void OnTaken(TwoPcs.Pc pc, BadLink.Parcel parcel)
    {
        Eye eye = _eyes[pc];
        eye.DeadUntil = _game.Time - eye.PacketAt > 0.3 ? _game.Time + 0.1 : eye.DeadUntil;
        eye.PacketAt = _game.Time;
        // The first way that brings the newest hit, event or copy.
        int n = pc.Match.Count + 1;
        if (!_said.TryGetValue(n, out Said said) || said.By == pc.Me || !double.IsNaN(said.Taken))
        {
            return;
        }
        bool isCopy = parcel.IsStream && parcel.HasCopy && parcel.Sent >= said.At && Brings(parcel, n, said, pc);
        bool isEvent = !parcel.IsStream && parcel.Sheet == null && parcel.Type == said.Type;
        if (!isCopy && !isEvent)
        {
            return;
        }
        said.Taken = _game.Time;
        _said[n] = said;
        eye.HeardAt = _game.Time; // Also of a hit that came before this one and had to wait for it.
        double way = _game.Time - said.At;
        if (said.Type == Codec.EndEvent)
        {
            EndWays.Add(way);
            if (way > 1.3 && IsCalm)
            {
                Fail(Row.EndsInTime, $"the other one learns of it after {way:F2} s");
            }
        }
        if (said.Type == Codec.HitEvent)
        {
            double[] usual = _ways.Skip(Math.Max(0, _ways.Count - 20)).OrderBy(x => x).ToArray();
            _lastLate = usual.Length > 4 ? way - usual[usual.Length / 2] : 0;
            LateHits += _lastLate > 0.150 ? 1 : 0;
            _ways.Add(way);
        }
    }

    private static bool Brings(in BadLink.Parcel parcel, int n, in Said said, TwoPcs.Pc pc)
    {
        StreamHead.TryRead(parcel.Head, out StreamHead head);
        return said.Type switch
        {
            Codec.HitEvent => head.Copy == CopyKind.Hit && head.N == Codec.NumberOf(n),
            Codec.EndEvent => head.Copy == CopyKind.End && Codec.TryRead(parcel.Copy, pc.Match.Round, out EndMessage end) && end.N == Codec.NumberOf(n),
            _ => head.Copy == CopyKind.Rule && Codec.TryRead(parcel.Copy, pc.Match.Round, out RuleMessage rule) && rule.N == Codec.NumberOf(n),
        };
    }

    // ---------- Every frame ----------

    private void OnFrame(TwoPcs.Pc pc, TwoPcs.Pc other)
    {
        Eye eye = _eyes[pc];
        if (eye.Match != pc.Match)
        {
            _eyes[pc] = eye = new Eye { Match = pc.Match }; // Started anew.
        }
        CheckBall(pc, eye);
        CheckJump(pc, eye);
        CheckHang(pc, eye);
        CheckSounds(pc, eye);
        CheckRally(pc, eye);
        Remember(pc, eye);
        if (pc.Match.Incoming != null && other.Match.Incoming != null && !_game.Setting.Restarts)
        {
            Fail(Row.NeverBoth, "both have the ball");
        }
        // Both have been told everything a second ago.
        double calm = 1 + 3 * _game.Setting.Line.Ping;
        if (_game.Time - _quietSince > calm && IsCalm && !pc.IsGone && !other.IsGone)
        {
            Compared++;
            TennisMatch a = pc.Match, b = other.Match;
            if (a.Count != b.Count || a.Truth.Checksum() != b.Truth.Checksum() || a.Truth.ToSheet() != b.Truth.ToSheet())
            {
                Fail(Row.Same, $"{a.Count} {a.Truth.Phase} and {b.Count} {b.Truth.Phase}");
                _quietSince = _game.Time;
            }
        }
        LongestWait = Math.Max(LongestWait, _game.Time - _lastSign);
        if (_game.Time - _lastSign > 20 && !_game.IsOver)
        {
            Fail(Row.GetsOn, $"nothing happens in {pc.Match.Truth.Phase} and {other.Match.Truth.Phase}, message {pc.Match.Count}");
            _lastSign = _game.Time;
        }
    }

    /// <summary>One call for each rally, on both PCs, and the end of it on the other PC soon after.</summary>
    private void CheckRally(TwoPcs.Pc pc, Eye eye)
    {
        foreach (News news in pc.News)
        {
            eye.Calls += news.Kind == NewsKind.Call && news.Call.Verdict is Verdict.Point or Verdict.Let or Verdict.Again or Verdict.Warning or Verdict.RallyOver
                or Verdict.Stopped ? 1 : 0;
        }
        bool isRally = ChainRules.IsRally(pc.Match.Truth.Phase);
        if (isRally && !eye.WasRally)
        {
            eye.Calls = 0;
        }
        else if (!isRally && eye.WasRally)
        {
            if (eye.Calls != 1 && IsCalm)
            {
                Fail(Row.OneCall, $"{eye.Calls} calls in a rally");
            }
        }
        eye.WasRally = isRally;
    }

    /// <summary>After the match. Nobody does anything new for some seconds.</summary>
    public void Finish(bool hasToBeOver)
    {
        if (hasToBeOver && !_game.IsOver)
        {
            Fail(Row.Finishes, $"not over: {_game.A.Match.Truth.Phase} {_game.A.Match.Count} and {_game.B.Match.Truth.Phase} {_game.B.Match.Count}");
        }
        _game.KeepLine();
        _game.Run(4);
        for (int i = 0; hasToBeOver && !_game.IsOver && i < 20; i++)
        {
            // The last call was wrong, and the match goes on.
            _game.Run(600, () => _game.IsOver);
            _game.Run(4);
        }
        TennisMatch a = _game.A.Match, b = _game.B.Match;
        if (hasToBeOver && (a.Count != b.Count || a.ToSheet().Split('|')[4] != b.ToSheet().Split('|')[4]))
        {
            Fail(Row.Same, $"at the end: {a.Count} {a.Truth.Phase} and {b.Count} {b.Truth.Phase}");
        }
    }

    public bool IsFine => Wrong.All(n => n == 0);

    public override string ToString() => string.Join("; ", Enum.GetValues(typeof(Row)).Cast<Row>().Where(row => Wrong[(int)row] > 0)
        .Select(row => $"{row} x{Wrong[(int)row]}: {First[(int)row]}"));
}
