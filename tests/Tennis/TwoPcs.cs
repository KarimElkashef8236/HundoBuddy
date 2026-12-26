using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.
using PlayMode = HundoBuddy.Tennis.PlayMode;

/// <summary>Everything that makes one game of two PCs different from the next.</summary>
internal struct Setting
{
    public LineKind Line;
    public double RateA, RateB;

    /// <summary>Seconds that the clock of B is ahead of that of A, and how much faster it runs.</summary>
    public double Apart, Drift;
    public MatchRules Rules;
    public RobotLevel LevelA, LevelB;
    public HelpLevel Help;
    public int Seed;

    /// <summary>What people do now and then: volleys, no ready sign, lost controllers, wrong calls, time-outs.</summary>
    public bool IsUgly;

    /// <summary>Hitches a minute, of 150 ms.</summary>
    public double Hitches;

    /// <summary>Lengths of cuts of the line, one after the other. Null: none.</summary>
    public double[] Cuts;
    public bool Restarts;

    public override string ToString() => $"ping {Line.Ping * 1000:F0}, jitter {Line.Jitter * 1000:F1}, loss {Line.Loss * 100:F0} %, {RateA:F0}/{RateB:F0}, seed {Seed}";
}

/// <summary>
/// Two whole players: two matches, two robots, a bad line between them, and clocks and pictures of their own. Whoever
/// watches gets every frame.
/// </summary>
internal sealed class TwoPcs
{
    internal sealed class Pc
    {
        public Side Me;
        public TennisMatch Match;
        public Robot Robot;
        public BadLink Out; // To the other one.
        public double Apart, Drift, Rate, Next, Lead;
        public double Now, Shown;
        public FrameInput Input;
        public Picture Before, Picture;
        public double ShownBefore;
        public readonly List<News> News = new();
        public double ClearAt = double.MaxValue, AnswerAt = double.MaxValue;
        public bool IsYes;

        /// <summary>His game is closed or hangs.</summary>
        public bool IsGone;
    }

    public const uint MatchId = 77;

    private readonly Random _random;
    private byte _round = 1;
    private double _nextHitch, _nextCut;
    private int _cut;

    public readonly Setting Setting;
    public readonly Pc A, B;
    public double Time { get; private set; } = 10;
    public int Frames { get; private set; }
    public int Restarts;

    /// <summary>When the last cut or restart was over.</summary>
    public double CalmSince { get; private set; }

    /// <summary>What a player does otherwise than his robot, in this frame.</summary>
    public Action<Pc> OnInput;

    /// <summary>After each frame of a PC, with its news.</summary>
    public Action<Pc, Pc> OnFrame;

    /// <summary>Says something on the first PC that has to arrive on the second one.</summary>
    public Action<Pc, BadLink.Parcel> OnSaid;

    /// <summary>Just before a PC takes a message.</summary>
    public Action<Pc, BadLink.Parcel> OnTaken;

    public TwoPcs(in Setting setting)
    {
        Setting = setting;
        _random = new Random(setting.Seed);
        A = new Pc { Me = Side.A, Rate = setting.RateA, Lead = 0.025, Robot = NewRobot(setting.LevelA, 1) };
        B = new Pc { Me = Side.B, Rate = setting.RateB, Lead = 0.035, Apart = setting.Apart, Drift = setting.Drift, Robot = NewRobot(setting.LevelB, 2) };
        foreach (Pc pc in new[] { A, B })
        {
            pc.Out = new BadLink(setting.Line, setting.Seed * 7 + (int)pc.Me) { OnSent = parcel => OnSaid?.Invoke(pc, parcel) };
            pc.Next = Time + _random.NextDouble() / pc.Rate;
            pc.Match = NewMatch(pc);
        }
        _nextHitch = setting.Hitches > 0 ? Time + Wait(60 / setting.Hitches) : double.MaxValue;
        _nextCut = setting.Cuts != null ? Time + 5 + 10 * _random.NextDouble() : double.MaxValue;
    }

    private double Wait(double usual) => -usual * Math.Log(1 - _random.NextDouble());

    private Robot NewRobot(RobotLevel level, int which)
    {
        var robot = new Robot(level, Setting.Seed * 31 + which) { Errors = 1 };
        if (Setting.IsUgly)
        {
            robot.Volleys = 0.02;
            robot.NotReady = 0.02;
            robot.LosesTracking = 2.0 / 60;
        }
        return robot;
    }

    public TennisMatch NewMatch(Pc pc) => new(MatchId, _round, pc.Me, Setting.Rules, Setting.Help, pc.Robot.Bat, pc.Out);

    public Pc Other(Pc pc) => pc == A ? B : A;

    public bool IsOver => A.Match.Truth.Phase == Phase.Over && B.Match.Truth.Phase == Phase.Over;

    /// <summary>Until so many seconds have passed, or it is done.</summary>
    public void Run(double seconds, Func<bool> isDone = null)
    {
        double end = Time + seconds;
        while (Time < end && !(isDone?.Invoke() ?? false))
        {
            Pc pc = A.Next <= B.Next ? A : B;
            Time = pc.Next;
            pc.Next += (0.92 + 0.2 * _random.NextDouble()) / pc.Rate;
            if (Time >= _nextHitch)
            {
                pc.Next = Time + 0.15;
                _nextHitch = Time + 1 + Wait(60 / Setting.Hitches);
            }
            CutLine();
            if (!pc.IsGone)
            {
                Step(pc);
            }
        }
    }

    /// <summary>The headset of one of them is off: no pictures, but a tick now and then.</summary>
    public void RunWithoutPictures(Pc pc, double seconds)
    {
        Run(seconds);
        TakeAll(pc, Time);
        pc.Match.Poll(pc.Now);
    }

    /// <summary>From now on the line holds.</summary>
    public void KeepLine() => _nextCut = double.MaxValue;

    /// <summary>Nothing gets through for so many seconds, in both directions.</summary>
    public void CutLine(double length)
    {
        foreach (Pc pc in new[] { A, B })
        {
            pc.Out.Time = Time;
            pc.Out.CutFrom = Time;
            pc.Out.CutUntil = Time + length;
            pc.Out.Break();
        }
        CalmSince = Time + length;
    }

    private void CutLine()
    {
        if (Time < _nextCut)
        {
            return;
        }
        double length = Setting.Cuts[_cut++ % Setting.Cuts.Length];
        CutLine(length);
        if (length > 5)
        {
            StartAnew(length);
        }
        _nextCut = Time + length + 12 + 25 * _random.NextDouble();
    }

    /// <summary>One of them has gone, and is back with what is in the file, or without. Both begin a new object.</summary>
    public void StartAnew(Pc gone, string itsFile, string otherFile)
    {
        _round = (byte)((_round + 1) & 3);
        foreach (Pc pc in new[] { A, B })
        {
            pc.Out.Clear();
            pc.Out.CutFrom = double.MaxValue;
            pc.Match = NewMatch(pc);
            pc.Picture = default;
            pc.IsGone = false;
            pc.Next = Math.Max(pc.Next, Time);
            pc.Match.GoOnFrom(pc == gone ? itsFile : otherFile);
        }
    }

    /// <summary>Nitrox gives up after 5 s. One of the two has to load the world again, and only has what is in the file.</summary>
    private void StartAnew(double length)
    {
        Restarts++;
        Pc gone = _random.Next(2) == 0 ? A : B;
        StartAnew(gone, _random.Next(3) > 0 ? gone.Match.ToSheet() : null, Other(gone).Match.ToSheet());
        foreach (Pc pc in new[] { A, B })
        {
            pc.ClearAt = pc.AnswerAt = double.MaxValue;
            pc.Next = Math.Max(pc.Next, Time + length);
        }
        if (Setting.Restarts)
        {
            gone.Apart += 100 * _random.NextDouble() - 50; // A new clock, too.
            gone.Robot = NewRobot(gone == A ? Setting.LevelA : Setting.LevelB, 3 + Restarts);
        }
    }

    private void TakeAll(Pc pc, double time)
    {
        pc.Now = time * (1 + pc.Drift) + pc.Apart;
        pc.Shown = pc.Now + pc.Lead;
        BadLink from = Other(pc).Out;
        from.Time = pc.Out.Time = time;
        while (from.TryNext(out BadLink.Parcel parcel))
        {
            OnTaken?.Invoke(pc, parcel);
            if (parcel.Sheet != null)
            {
                pc.Match.OnSheet(parcel.Sheet, pc.Now);
            }
            else if (parcel.IsStream)
            {
                pc.Match.OnStream(parcel.Head, true, parcel.Floats, parcel.HasCopy, parcel.Copy, parcel.HasHand, parcel.Hand, pc.Shown);
            }
            else
            {
                pc.Match.OnEvent(parcel.Type, parcel.Data, parcel.Floats, pc.Now);
            }
        }
    }

    private void Step(Pc pc)
    {
        Frames++;
        pc.ShownBefore = pc.Shown;
        pc.Before = pc.Picture;
        TakeAll(pc, Time);
        pc.Match.Poll(pc.Now);
        pc.Robot.Play(pc.Match, pc.Now, pc.Shown, (int)pc.Rate, out pc.Input);
        pc.Input.WorldSeconds = Time;
        OnInput?.Invoke(pc);
        pc.Match.Frame(pc.Input);
        pc.Picture = pc.Match.Picture;
        pc.News.Clear();
        while (pc.Match.TryNews(out News news))
        {
            pc.News.Add(news);
        }
        if (Setting.IsUgly)
        {
            BeHuman(pc);
        }
        OnFrame?.Invoke(pc, Other(pc));
    }

    // Wrong calls, answers to them, and time-outs.
    private void BeHuman(Pc pc)
    {
        foreach (News news in pc.News)
        {
            if (news.Kind == NewsKind.FriendAsks)
            {
                pc.AnswerAt = Time + 0.5 + _random.NextDouble();
                pc.IsYes = _random.Next(5) > 0;
            }
            if (news.Kind == NewsKind.Call && news.Call.Verdict == Verdict.Point && _random.NextDouble() < 0.03)
            {
                pc.Match.Ask(AskKind.Fix, 0, (FixTo)_random.Next(3));
            }
            if (news.Kind == NewsKind.MyStroke && _random.NextDouble() < 0.004)
            {
                pc.Match.Ask(AskKind.Pause, 44);
                pc.ClearAt = Time + 2 + 6 * _random.NextDouble();
            }
        }
        if (Time >= pc.AnswerAt)
        {
            pc.AnswerAt = double.MaxValue;
            pc.Match.AgreeToFriend(pc.IsYes);
        }
        if (Time >= pc.ClearAt)
        {
            pc.ClearAt = double.MaxValue;
            pc.Match.Ask(AskKind.Clear, 44);
        }
    }
}
