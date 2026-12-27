using System;

namespace HundoBuddy.Tennis;

internal enum RobotLevel : byte { KnockUp, Friendly, Club, Strong }

/// <summary>What the computer player sees of the table in its last picture. Taken from its match.</summary>
internal struct RobotView
{
    public Side Me, Word;
    public Phase Phase;
    public bool IsSecondServe;

    /// <summary>The ball that it must play, or null, and the shown time of its ball time 0.</summary>
    public Flight Incoming;
    public double IncomingZero;

    public bool HasBall, IsBallHeld;
    public V3 Ball, BallSpeed;
    public bool HasFriendBat;
    public V3 FriendBat;
}

/// <summary>
/// Plays one side of a TennisMatch. It has no ball of its own and changes nothing in the match: it only says in each frame
/// where its bat and its free hand are, as a person's controllers would. Whether it hits the ball, and what the ball does
/// then, comes out of the same sums as for a person. So it can't cheat, and it can stand in for a person in a test.
///
/// It sees a ball a moment after it was struck, works out where to meet it and how the bat has to move for the ball it
/// wants, and then does that with the small mistakes of its level. All of that is planned in time, not in frames.
/// </summary>
internal sealed partial class Robot
{
    private const double SeesAfter = 0.20;             // Seconds from the friend's stroke. Nobody reacts faster.
    private const double LongestFrame = 0.1;           // After that nobody knows which way the bat took.
    private const double ReadyAfter = 0.7, ReadyAgain = 5.0;
    private const double ReadyX = 1.85, ReadyZ = 0.18; // Where it waits for the ball, behind its own end line.

    private readonly RobotLevel _level;
    private readonly RobotSkill _skill;
    private readonly Random _chance;                   // For what it plays. Asked once for each ball, never for a frame.
    private readonly Random _luck;                     // For lost tracking, in every frame.
    private readonly RobotArm _arm = new();
    private double _errors;

    private Side _me;
    private HelpLevel _help;                           // Of its match, which throws and strikes a little differently for each.
    private double _end;                               // Sign of x at its own end.
    private double _shown = double.NaN;                // The last picture's time.
    private bool _isAtRest;                            // On its way to the ready place, or there.
    private double _strikeAt = double.NegativeInfinity;
    private double _askReadyAt;

    private double _lostUntil = double.NegativeInfinity;
    private RawBat _lastSeen;
    private bool _isDistracted, _wasFriendsServe, _hasSeenBall;

    /// <summary>When it meets the ball that it swings at, in shown time.</summary>
    internal double StrikeAt => _strikeAt;

    /// <param name="seed">The same seed plays the same.</param>
    public Robot(RobotLevel level, int seed)
    {
        _level = level;
        _skill = RobotSkill.Of(level);
        _chance = new Random(seed);
        _luck = new Random(seed ^ 0x5EED);
        Bat = _skill.Bat;
        _errors = level == RobotLevel.KnockUp ? 0.5 : level == RobotLevel.Friendly ? TennisNumbers.RobotErrors : 1.0;
    }

    /// <summary>How large its mistakes are. 1: as its level says.</summary>
    public double Errors
    {
        get => _errors;
        set => _errors = value > 0.0 ? value : 0.0;
    }

    /// <summary>The bat that its match was given. At first the one that its level likes.</summary>
    public BatKind Bat { get; set; }

    /// <summary>Where it wants to have its bat at a shown moment, also a little ahead. Only for the look of the player.</summary>
    public void Means(double shown, out V3 place, out Rot way) => _arm.At(shown, out place, out way);

    /// <summary>For tests: how often a second its controller is lost, for 20 to 300 ms each time.</summary>
    public double LosesTracking { get; set; }

    /// <summary>For tests: the share of balls that it strikes before the bounce, which is a fault.</summary>
    public double Volleys { get; set; }

    /// <summary>For tests: the share of the friend's serves in which its ready sign goes off during the toss.</summary>
    public double NotReady { get; set; }

    /// <summary>What the hands do in this frame. Call it right before the match's own Frame.</summary>
    public void Play(TennisMatch match, double now, double shown, int rate, out FrameInput input)
    {
        _help = match.Help;
        IReferee truth = match.Truth;
        Picture picture = match.Picture;
        var view = new RobotView
        {
            Me = match.Me, Word = truth.Word, Phase = truth.Phase, IsSecondServe = truth.IsSecondServe,
            Incoming = match.Incoming, IncomingZero = match.IncomingZero,
            HasBall = picture.HasBall, IsBallHeld = picture.IsBallHeld, Ball = picture.Ball, BallSpeed = picture.BallSpeed,
            HasFriendBat = picture.HasFriendBat, FriendBat = picture.FriendBat.Place,
        };
        SayReady(match, view.Phase, now);
        Play(view, now, shown, rate, out input);
    }

    internal void Play(in RobotView view, double now, double shown, int rate, out FrameInput input)
    {
        double gap = shown - _shown;
        bool isNewPath = !(gap > 0.0 && gap <= LongestFrame);
        if (double.IsNaN(_shown) || view.Me != _me)
        {
            Arrive(view.Me, shown);
            isNewPath = true;
        }
        else if (!(gap > 0.0))
        {
            _shown = shown; // The clock was set back.
        }
        SeeServe(view, shown);
        SeeBall(view, shown);
        if (!_isAtRest && shown > _arm.End && !_isServing)
        {
            Rest(Math.Max(_arm.End, _shown));
        }
        _shown = shown;

        input = new FrameInput { Now = now, Shown = shown, Rate = rate, IsNewPath = isNewPath, IsReady = IsReadyFor(view), Hand = HandAt(shown) };
        _arm.At(shown, out input.Bat.Place, out input.Bat.Way);
        input.Bat.IsValid = true;
        LoseTracking(shown, gap, ref input.Bat);
    }

    // ---------- Waiting ----------

    private void Arrive(Side me, double shown)
    {
        _me = me;
        _end = Sides.Sign(me);
        _shown = shown;
        _hasBall = _isServing = false;
        _arm.Stand(shown, ReadyPlace, ReadyWay);
        _isAtRest = true;
        _hand = new Glide(shown, HandHome, default, shown, HandHome, default);
        _closedUntil = double.NegativeInfinity;
    }

    private V3 ReadyPlace => new V3(_end * ReadyX, 0, ReadyZ);

    // The tip points to the net and up, the faces to both sides: from here it is as far to a forehand as to a backhand.
    private Rot ReadyWay => RobotArm.Facing(Right, new V3(-_end, 0, 0.6), true);

    // Its own right hand side. It is right-handed.
    private V3 Right => new V3(0, -_end, 0);

    private void Rest(double start)
    {
        _arm.At(start, out V3 from, out _);
        _arm.MoveTo(start, ReadyPlace, ReadyWay, start + Math.Max(0.40, (ReadyPlace - from).Len / (0.6 * _skill.Runs)));
        _isAtRest = true;
    }

    /// <summary>In a break both have to say that they are ready. Again now and then, because a new pause wipes it out.</summary>
    private void SayReady(TennisMatch match, Phase phase, double now)
    {
        if (phase is not (Phase.Interval or Phase.Ends or Phase.Paused))
        {
            _askReadyAt = 0.0;
        }
        else if (_askReadyAt == 0.0)
        {
            _askReadyAt = now + ReadyAfter;
        }
        else if (now >= _askReadyAt)
        {
            _askReadyAt = now + ReadyAgain;
            match.Ask(AskKind.Ready);
        }
    }

    // ---------- What goes wrong with people ----------

    private bool IsReadyFor(in RobotView view)
    {
        bool isFriendsServe = view.Phase == Phase.Hold && view.Word == Sides.Other(view.Me);
        if (isFriendsServe && !_wasFriendsServe)
        {
            _isDistracted = NotReady > 0.0 && _luck.NextDouble() < NotReady;
            _hasSeenBall = false;
        }
        _wasFriendsServe = isFriendsServe;
        _hasSeenBall |= view.IsBallHeld;
        // Not before the toss, or the ball would never come to the friend's hand. The one of the last rally isn't it.
        return !(_isDistracted && isFriendsServe && _hasSeenBall && view.HasBall && !view.IsBallHeld);
    }

    private void LoseTracking(double shown, double gap, ref RawBat bat)
    {
        if (LosesTracking > 0.0 && gap > 0.0 && shown > _lostUntil + LongestFrame && _luck.NextDouble() < LosesTracking * Math.Min(gap, LongestFrame))
        {
            _lostUntil = shown + 0.020 + 0.280 * _luck.NextDouble();
        }
        if (shown < _lostUntil)
        {
            bat = _lastSeen;
            bat.IsValid = false;
            return;
        }
        _lastSeen = bat;
    }

    // ---------- Chance ----------

    private double Between(double least, double most) => least + (most - least) * _chance.NextDouble();

    private double Normal() => Math.Sqrt(-2.0 * Math.Log(1.0 - _chance.NextDouble())) * Math.Cos(2.0 * Math.PI * _chance.NextDouble());
}
