using System;
using System.Collections.Generic;

namespace HundoBuddy.Tennis;

internal enum Phase : byte { Hold, Toss, Served, Cross, In, Fly, Called, Interval, Ends, Paused, Over }

internal enum Fact : byte
{
    None, Toss, Hit, Catch, Court, Net, TableSide, Floor, Past, Feed, Excuse,
    Next, Ready, Unready, Pause, Clear, Fix, Stop, TakeBall,
}

internal enum Verdict : byte { None, Point, Let, Again, Warning, NotNow, Good, RallyOver, Fixed, Stopped }
internal enum FixTo : byte { Let, A, B, OneMoreBack }

/// <summary>They belong to the match and come with its start. The referee never looks at a setting of this PC.</summary>
internal struct MatchRules
{
    public PlayMode Mode;
    public ServeRules Serve;

    /// <summary>1, 3, 5 or 7 games.</summary>
    public byte BestOf;
    public bool ChangeEnds;

    /// <summary>Who serves first in the match. In free play, who has the ball first.</summary>
    public Side First;
}

/// <summary>One thing that happened, in the order in which it did. What isn't needed for its kind stays empty.</summary>
internal struct RefereeEvent
{
    public Fact Kind;

    /// <summary>Whose bat, whose court, whose wish. Feed: at whose end the ball machine stands, B when it is empty.</summary>
    public Side Who;

    /// <summary>Hit and Floor of a serve: 0, or the reason that is wrong with it. Excuse, Pause, Clear: the reason.</summary>
    public byte Why;

    /// <summary>
    /// A hit before the bounce: how long before it. Only looked at when WouldLand is set, and not at all for a ball that has
    /// bounced already. From an END it is 1000, because a strike in an END was always too early.
    /// </summary>
    public double EarlyMs;
    public int Kmh;

    /// <summary>A hit or catch before the bounce: the ball was over the table, or would still have landed on it.</summary>
    public bool IsOverTable, WouldLand;

    /// <summary>A hit in free play: its card is 0 or 1. Else the word stays with whoever struck.</summary>
    public bool GoesOver;
    public FixTo Fix;
    public bool IsAgreed;
}

/// <summary>What the referee says. Verdict None: nothing was decided.</summary>
internal struct Call
{
    public Verdict Verdict;

    /// <summary>Who gets the point, who is warned, whose ball it was, or who asked.</summary>
    public Side For;

    /// <summary>See Referee.Text.</summary>
    public byte Why;
}

internal struct ScoreNow
{
    public int GamesA, GamesB, A, B;
    public Side Server, Winner;

    /// <summary>Where the players should stand at this score. Where they do stand is IReferee.AreEndsChanged.</summary>
    public bool AreEndsChanged, IsOver;
}

internal struct MatchFacts
{
    public int LongestRally, FastestKmh, AcesA, AcesB;
    public Side FastestBy;
}

internal interface IReferee
{
    MatchRules Rules { get; }
    Phase Phase { get; }
    ScoreNow Score { get; }
    MatchFacts Facts { get; }

    /// <summary>Whose PC may change the match now. Exactly one, in every state.</summary>
    Side Word { get; }
    Side LastHitter { get; }

    /// <summary>Who may strike the ball next. None outside of a rally.</summary>
    Side Turn { get; }

    /// <summary>Strokes that landed, in this rally. In free play, in a row.</summary>
    int Strokes { get; }

    /// <summary>Easy rules: the first serve of this point went wrong.</summary>
    bool IsSecondServe { get; }

    /// <summary>Where the players stand now.</summary>
    bool AreEndsChanged { get; }

    /// <summary>
    /// For the board, until the next serve. A pause between two rallies decides nothing, but is in here, too: Verdict None,
    /// For whoever asked, and Why.
    /// </summary>
    Call LastCall { get; }

    /// <summary>The games that are over, as "11:7". A's points come first.</summary>
    IReadOnlyList<string> Games { get; }
    Call Step(in RefereeEvent e);
    IReferee Clone();

    /// <summary>So that Preview needs no new object.</summary>
    void CopyFrom(IReferee other);

    /// <summary>24 bits over everything that both PCs must agree on, which is all there is.</summary>
    uint Checksum();
    string ToSheet();

    /// <summary>False, and nothing is changed, when it isn't a sheet.</summary>
    bool TryReadSheet(string sheet);
}

/// <summary>
/// Knows the rules and keeps the score. It is told what happened, one event at a time, and says what that means.
///
/// It never looks at a clock, a random number or a setting. Two PCs that give it the same events have the same match, and
/// that is the only thing that keeps them together. So nothing in here may depend on this PC.
/// </summary>
internal sealed partial class Referee : IReferee
{
    /// <summary>Why something is refused. Only for whoever asked, never sent.</summary>
    internal const byte NotNow = 47, NothingToChange = 48, NeedsConsent = 49;

    private const byte DoubleBounce = 1, NotReturned = 2, Out = 3, Net = 4, OwnSide = 5, TableSide = 6, TooEarly = 7, WentBack = 8,
        Caught = 9, ServeNet = 10, ServeOut = 11, ServeOtherSide = 12, ServeTwice = 13, ServeMissed = 14, TossAgain = 20, Missed = 21,
        LetNet = 30, LetNotReady = 31, FirstPause = 40, Away = 42, TimeOut = 44, Stopped = 45, Corrected = 46;

    // A bat this much before the bounce still counts as in time. Not a number to tune: both PCs must have the same.
    private const double GraceMs = 15;

    // 45 m/s. The world record is 149 km/h, so anything above is a controller that jumped.
    private const int FastestPossible = 162;

    /// <summary>Everything but the points. A copy of it is a copy of the match.</summary>
    private struct State
    {
        public Phase Phase, Back;
        public Side Striker;      // Who hit last.
        public Side Result;       // Who won the last rally. None: a let, or no rally yet.
        public Side Holder;       // Free play: whose ball it is. Ball machine: at whose end it stands.
        public Side FastestBy;
        public bool IsNet;        // The ball touched the net since the last stroke.
        public bool GoesOver;     // Free play: the last stroke goes over the net.
        public bool IsUnready;    // The receiver wasn't ready when the serve was struck.
        public bool IsSecond, IsReadyA, IsReadyB, IsWarnedA, IsWarnedB, AreEndsChanged, WasStopped;
        public byte Excuse;       // Why whoever is to hit couldn't.
        public int Rallies;       // That were decided, lets included.
        public int Strokes;       // In this rally.
        public int Landed;        // Of these.
        public int Kmh;           // Of the last stroke.
        public int Pauses;        // One bit for each reason and side.
        public int Longest, FastestKmh, AcesA, AcesB;
        public Call LastCall;
    }

    private readonly RefereePoints _points;
    private State _now;

    public Referee(in MatchRules rules)
    {
        Rules = Possible(rules);
        _points = new RefereePoints(Rules);
        _now.Holder = Rules.First;
        Hold();
    }

    public MatchRules Rules { get; private set; }

    public Phase Phase => _now.Phase;

    public ScoreNow Score => _points.Score;

    public MatchFacts Facts => new()
    {
        LongestRally = Math.Max(_now.Longest, _now.Landed),
        FastestKmh = _now.FastestKmh,
        FastestBy = _now.FastestBy,
        AcesA = _now.AcesA,
        AcesB = _now.AcesB,
    };

    public Side Word => IsRally ? Turn : Rules.Mode == PlayMode.Free ? _now.Holder : Score.Server;

    public Side LastHitter => _now.Striker;

    // In free play a ball that doesn't go over stays with whoever struck it. He may bounce it on his bat or try again.
    public Side Turn => !IsRally ? Side.None : Rules.Mode == PlayMode.Free && !_now.GoesOver ? _now.Striker : Opponent;

    public int Strokes => _now.Landed;

    public bool IsSecondServe => _now.IsSecond;

    public bool AreEndsChanged => _now.AreEndsChanged;

    public Call LastCall => _now.LastCall;

    public IReadOnlyList<string> Games => _points.Games;

    /// <summary>Who won each point.</summary>
    internal RefereePoints Points => _points;

    private bool IsRally => _now.Phase is Phase.Served or Phase.Cross or Phase.In or Phase.Fly;

    private Side Opponent => Sides.Other(_now.Striker);

    /// <summary>Rules from outside can hold anything, but there is always somebody who serves, and always an end.</summary>
    private static MatchRules Possible(MatchRules rules)
    {
        rules.Mode = rules.Mode is PlayMode.Free or PlayMode.Machine ? rules.Mode : PlayMode.Match;
        rules.Serve = rules.Serve <= ServeRules.Strict ? rules.Serve : ServeRules.Normal;
        rules.BestOf = (byte)Math.Min(7, rules.BestOf | 1);
        rules.First = rules.First == Side.B ? Side.B : Side.A;
        return rules;
    }

    public Call Step(in RefereeEvent e)
    {
        switch (e.Kind)
        {
            case Fact.Ready:
                SetReady(e.Who, true);
                GoOn();
                return default;
            case Fact.Unready:
                if (_now.Phase == Phase.Toss) // It is about the one serve that is being struck, never about the next.
                {
                    SetReady(e.Who, false);
                }
                return default;
            case Fact.Pause:
                return Pause(e);
            case Fact.Clear:
                _now.Pauses &= ~PauseBit(e.Who, e.Why);
                GoOn();
                return default;
            case Fact.Fix:
                return Fix(e);
            case Fact.Stop:
                return Stop();
        }
        if (_now.Phase is Phase.Paused or Phase.Over)
        {
            return default;
        }
        switch (Rules.Mode)
        {
            case PlayMode.Free:
                return FreePlay(e);
            case PlayMode.Machine:
                return FromMachine(e);
        }
        switch (_now.Phase)
        {
            case Phase.Hold:
                if (e.Kind == Fact.Toss && e.Who == Score.Server)
                {
                    Toss();
                }
                return default;
            case Phase.Toss:
                return Tossed(e);
            case Phase.Called:
                if (e.Kind == Fact.Next)
                {
                    Follow();
                }
                return default;
            default:
                return IsRally ? Rally(e) : default;
        }
    }

    public IReferee Clone()
    {
        var copy = new Referee(Rules);
        copy.CopyFrom(this);
        return copy;
    }

    public void CopyFrom(IReferee other)
    {
        if (other is not Referee one)
        {
            throw new ArgumentException("Not one of ours", nameof(other));
        }
        Rules = one.Rules;
        _now = one._now;
        _points.CopyFrom(one._points);
    }

    private Call Say(Verdict verdict, Side who, byte why)
    {
        _now.LastCall = new Call { Verdict = verdict, For = who, Why = why };
        return _now.LastCall;
    }

    /// <summary>What the board says for a reason. The numbers are sent, so they never change.</summary>
    public static string Text(byte reason) => reason switch
    {
        DoubleBounce => "Double bounce",
        NotReturned => "Not returned",
        Out => "Out",
        Net => "Net",
        OwnSide => "Own side first",
        TableSide => "Side of the table",
        TooEarly => "Hit before the bounce",
        WentBack => "Went back over the net",
        Caught => "Caught",
        ServeNet => "Serve into the net",
        ServeOut => "Serve out",
        ServeOtherSide => "Serve must bounce on your side first",
        ServeTwice => "Serve bounced twice on your side",
        ServeMissed => "Missed serve",
        15 => "Toss it higher",
        16 => "Toss it straight up",
        17 => "Hit it on its way down",
        18 => "Serve from behind the end line",
        19 => "Serve from above the table",
        TossAgain => "Toss again",
        Missed => "Missed",
        LetNet => "Let: net",
        LetNotReady => "Let: not ready",
        32 => "Let: controller lost",
        33 => "Let: slow connection",
        FirstPause => "Pause: headset off",
        41 => "Pause: connection lost",
        Away => "Pause: away from the table",
        43 => "Pause: the ship needs you",
        TimeOut => "Time-out",
        Stopped => "Stopped",
        Corrected => "Corrected",
        NotNow => "Not now",
        NothingToChange => "Nothing to change",
        NeedsConsent => "Your friend has to agree",
        _ => "",
    };
}
