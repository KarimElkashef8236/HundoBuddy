using System;
using System.Collections.Generic;

namespace HundoBuddy.Tennis;

/// <summary>
/// What is being played at your end right now: a match with your friend, one against the computer, or the ball machine.
///
/// The hub gives it each frame's hands and gets a picture and news back. The table's own business, such as pages and
/// scores, goes through here as well, so nobody else has to know that the computer has a match of its own, or that the
/// ball machine feeds you while the match waits. No game objects.
/// </summary>
internal sealed class TennisGame
{
    private const uint RobotsMatch = 1;

    private static double _robotReadyAgain = 3; // Seconds. The computer has no hands to press "Ready" with.

    private readonly Func<double> _clock;
    private readonly Queue<News> _told = new();
    private readonly TennisWishes _wishes;
    private TennisMatch _theirs;
    private Robot _robot, _standIn;
    private RobotLevel? _standInIs;
    private Machine _tryOut;
    private HelpLevel _help;
    private double _nextRobotReady;

    /// <param name="clock">The hub's time.</param>
    public TennisGame(Func<double> clock)
    {
        _clock = clock;
        _wishes = new TennisWishes((what, why) => Match.Ask(what, why));
    }

    /// <summary>For tests in the running game: the computer plays for this player. Null: you play yourself.</summary>
    internal static RobotLevel? AutoPlay { get; set; }

    public GameKind Kind { get; private set; }

    /// <summary>With a friend or the computer. Null at the ball machine.</summary>
    public TennisMatch Match { get; private set; }

    public Machine Machine { get; private set; }
    public RobotLevel Level { get; private set; }
    public MachineProgram Program { get; private set; }
    public Side Me { get; private set; }

    /// <summary>The bat that this game was begun with, and that strikes the ball until it is over.</summary>
    public Rubbers Bat { get; private set; }

    /// <summary>A serve may come. Said by the panel, see TennisPages.</summary>
    public bool IsReady { get; set; }

    /// <summary>Something else needs you just now, so no more balls are fed, see StopFor.</summary>
    public bool IsHalted { get; private set; }

    public Picture Picture { get; private set; }

    /// <summary>The moment that this picture shows.</summary>
    public double Shown { get; private set; }

    /// <summary>The machine that feeds you now: the one that you play with, or the one with which you try out the bat. Or null.</summary>
    public Machine Feeder => _tryOut ?? Machine;

    /// <summary>Who won the last point, and the shown moment of the call. Before the first one that is long ago.</summary>
    public Side LastPointTo { get; private set; }
    public double LastPointAt { get; private set; } = double.NegativeInfinity;

    /// <summary>The ball machine feeds you while you move the bat in your hand. Everything else waits.</summary>
    public bool IsTryingOut => _tryOut != null;

    /// <summary>How many mistakes the computer makes. 1: as its level says.</summary>
    public double RobotErrors
    {
        set
        {
            if (_robot != null)
            {
                _robot.Errors = value;
            }
        }
    }

    /// <summary>The other bat is the computer's, and there it wants to have it at that shown moment. False with a friend.</summary>
    public bool TryRobot(double shown, out V3 place, out Rot way)
    {
        place = default;
        way = default;
        _robot?.Means(shown, out place, out way);
        return _robot != null;
    }

    public bool HasSaidReady => _wishes.HasSaidReady;

    /// <summary>"Wrong call?": what can be changed, and who has asked.</summary>
    public WrongCall WrongCall { get; } = new();

    public bool IsFriendReady => Match == null || Match.IsFriendReady;

    /// <summary>I have thrown the ball up in this game.</summary>
    public bool HasThrown { get; private set; }

    /// <summary>The speed (m/s) and the turns a second of the last stroke, for the board.</summary>
    public double StrokeSpeed { get; private set; }
    public double StrokeTurns { get; private set; }

    public Phase Phase => Match?.Truth.Phase ?? Phase.Hold;

    /// <summary>Nothing is lost if this ends now.</summary>
    public bool IsBallDead => Match == null || !TennisPages.IsRally(Match.Truth.Phase);

    /// <summary>The bat may go to the other hand: between two rallies, and at any time while nobody counts.</summary>
    public bool MayChangeHands => Kind is not (GameKind.Points or GameKind.Computer) || (IsBallDead && Match is not { IsTossing: true });

    // ---------- What is played ----------

    /// <param name="help">As the match was made with, like the bat.</param>
    public void PlayFriend(TennisMatch match, GameKind kind, HelpLevel help, Rubbers bat)
    {
        Stop();
        Match = match;
        Begin(kind, match.Me, help, bat);
    }

    private void Begin(GameKind kind, Side me, HelpLevel help, Rubbers bat)
    {
        Kind = kind;
        Me = me;
        _help = help;
        Bat = bat;
    }

    /// <param name="kind">KnockUp or Computer.</param>
    /// <param name="errors">Of the computer. 0: as the level says.</param>
    public void PlayRobot(GameKind kind, RobotLevel level, Side me, byte round, in MatchRules rules, HelpLevel help, Rubbers bat, int seed, double errors)
    {
        Stop();
        TennisMatch mine = null, theirs = null;
        mine = new TennisMatch(RobotsMatch, round, me, rules, help, bat, new DirectLink(() => theirs, _clock));
        theirs = new TennisMatch(RobotsMatch, round, Sides.Other(me), rules, HelpLevel.Off,
            level == RobotLevel.Strong ? BatKind.Spinny : BatKind.AllRound, new DirectLink(() => mine, _clock));
        _robot = new Robot(level, seed);
        if (errors > 0)
        {
            _robot.Errors = errors;
        }
        Match = mine;
        _theirs = theirs;
        Level = level;
        Begin(kind, me, help, bat);
    }

    public void PlayMachine(MachineProgram program, Side me, HelpLevel help, Rubbers bat, int seed)
    {
        Stop();
        Machine = new Machine(program, me, help, bat, seed);
        Program = program;
        Begin(GameKind.Machine, me, help, bat);
    }

    /// <summary>The page "Bat sits wrong": slow balls for you alone, for as long as you like, with the bat of this game.</summary>
    public void TryOut(bool isOn, int seed) =>
        _tryOut = isOn ? new Machine(MachineProgram.Easy, Me, _help, Bat, seed) { IsEndless = true } : null;

    public void Stop()
    {
        Kind = GameKind.None;
        Match = _theirs = null;
        Machine = _tryOut = null;
        _robot = _standIn = null;
        _wishes.Clear();
        WrongCall.Clear();
        HasThrown = false;
        _nextRobotReady = 0;
        LastPointAt = double.NegativeInfinity;
        StrokeSpeed = StrokeTurns = 0;
        _told.Clear();
        Picture = default;
    }

    // ---------- Each picture ----------

    /// <summary>Once for each picture, just before it is drawn. False when nothing is played.</summary>
    public bool Play(ref FrameInput input, out Picture picture)
    {
        input.IsReady &= IsReady && !_wishes.IsPaused;
        Shown = input.Shown;
        if (_tryOut != null)
        {
            Picture = TryOutFrame(input);
        }
        else if (Machine != null)
        {
            input.IsReady &= !IsHalted;
            Machine.Frame(input);
            Picture = Machine.Picture;
        }
        else if (Match != null)
        {
            PlayMatch(ref input);
            Picture = Match.Picture;
        }
        picture = Picture;
        return Kind != GameKind.None;
    }

    private void PlayMatch(ref FrameInput input)
    {
        if (AutoPlay is RobotLevel level)
        {
            if (_standIn == null || _standInIs != level)
            {
                _standIn = new Robot(level, (int)Match.MatchId) { Bat = Bat.Red };
                _standInIs = level;
            }
            bool isReady = input.IsReady, isLeft = input.IsLeft, isPen = input.IsPen;
            double worldSeconds = input.WorldSeconds;
            _standIn.Play(Match, input.Now, input.Shown, input.Rate, out input);
            input.IsReady &= isReady;
            input.IsLeft = isLeft;
            input.IsPen = isPen;
            input.WorldSeconds = worldSeconds;
        }
        Match.Frame(input);
        if (_robot != null)
        {
            _robot.Play(_theirs, input.Now, input.Shown, input.Rate, out FrameInput theirs);
            theirs.WorldSeconds = input.WorldSeconds;
            _theirs.Frame(theirs);
        }
    }

    /// <summary>
    /// The match goes on hearing where the bat is, because the friend sees it. But it doesn't hear of the free hand, which
    /// is busy turning the bat and would throw up the ball in passing.
    /// </summary>
    private Picture TryOutFrame(in FrameInput input)
    {
        FrameInput forTheMatch = input;
        forTheMatch.IsReady = false;
        forTheMatch.Hand = default;
        forTheMatch.BatTrigger = false;
        Match?.Frame(forTheMatch);
        FrameInput forTheMachine = input;
        forTheMachine.IsReady = !IsHalted;
        _tryOut.Frame(forTheMachine);

        Picture shown = _tryOut.Picture;
        if (Match != null)
        {
            Picture match = Match.Picture;
            shown.HasFriendBat = match.HasFriendBat;
            shown.IsFriendFresh = match.IsFriendFresh;
            shown.IsFriendLeft = match.IsFriendLeft;
            shown.IsFriendPen = match.IsFriendPen;
            shown.FriendBat = match.FriendBat;
            shown.FriendBatKind = match.FriendBatKind;
            shown.IsWaiting = match.IsWaiting;
            shown.IsCut = match.IsCut;
        }
        return shown;
    }

    /// <summary>What there is to hear and feel. Whatever concerns the score is kept for TryTold as well.</summary>
    public bool TryNews(out News news)
    {
        if (_tryOut != null)
        {
            while (Match != null && Match.TryNews(out News hidden))
            {
                Note(hidden);
            }
            return _tryOut.TryNews(out news);
        }
        news = default;
        if (Match == null)
        {
            return Machine != null && Machine.TryNews(out news);
        }
        if (!Match.TryNews(out news))
        {
            return false;
        }
        Note(news);
        return true;
    }

    /// <summary>For the table: calls and ends.</summary>
    public bool TryTold(out News news)
    {
        bool any = _told.Count > 0;
        news = any ? _told.Dequeue() : default;
        return any;
    }

    private void Note(in News news)
    {
        switch (news.Kind)
        {
            case NewsKind.MyStroke:
            case NewsKind.FriendStroke:
                StrokeSpeed = Length(Match.Picture.BallSpeed);
                StrokeTurns = news.Turns;
                break;
            case NewsKind.BallThrown:
                HasThrown = true;
                break;
            case NewsKind.Call:
            case NewsKind.GameEnd:
            case NewsKind.MatchEnd:
            case NewsKind.EndsChange:
                if (news.Kind == NewsKind.Call && news.Call.Verdict == Verdict.Point)
                {
                    LastPointTo = news.Call.For;
                    LastPointAt = news.At;
                }
                _told.Enqueue(news);
                break;
        }
    }

    private static double Length(V3 v) => Math.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);

    // ---------- Between the rallies ----------

    /// <summary>Several times a second: waiting, asking, and being ready.</summary>
    public void Poll(double now)
    {
        if (Match == null)
        {
            return;
        }
        Match.Poll(now);
        Phase phase = Match.Truth.Phase;
        _wishes.Poll(phase, Match.Truth.Rules.Mode == PlayMode.Free || Match.Truth.Score.IsOver, now);
        WrongCall.See(Match.Truth, Match.Count, Match);
        if (_theirs == null)
        {
            return;
        }
        _theirs.Poll(now);
        while (_theirs.TryNews(out _))
        {
            // The computer has no ears. But its match keeps no more than a few.
        }
        if (_theirs.FriendWants(out _))
        {
            _theirs.AgreeToFriend(true); // It never argues.
        }
        if (!TennisPages.IsBreak(_theirs.Truth.Phase))
        {
            _nextRobotReady = 0;
        }
        else if (now >= _nextRobotReady)
        {
            _nextRobotReady = now + _robotReadyAgain;
            _theirs.Ask(AskKind.Ready);
        }
    }

    /// <summary>The button "Ready".</summary>
    public void SayReady() => _wishes.SayReady(Phase);

    /// <summary>
    /// What needs you more than the game does, every frame. A match pauses for both of you. The ball machine has nobody to
    /// ask for a pause: it once threw the rest of its balls at somebody who was putting out a fire.
    /// </summary>
    /// <param name="isAway">In the game's menu, or too far from the table.</param>
    public void StopFor(bool isShip, bool isHeadsetOff, bool isAway)
    {
        IsHalted = isShip || isHeadsetOff || isAway;
        Want(TennisPause.Ship, isShip);
        Want(TennisPause.Headset, isHeadsetOff);
        Want(TennisPause.Away, isAway);
    }

    /// <summary>Whether I need a pause for this reason, see TennisWishes.</summary>
    public void Want(byte why, bool isPause)
    {
        if (Match != null)
        {
            _wishes.Want(why, isPause, Phase);
        }
    }

    // ---------- "Wrong call?" ----------

    /// <summary>The last rally shall have ended like this.</summary>
    /// <returns>False when it has: then there is nothing to ask.</returns>
    public bool TryAskFix(FixTo fix)
    {
        if (!WrongCall.WouldChange(Me, fix))
        {
            return false;
        }
        Match.Ask(AskKind.Fix, 0, fix);
        return true;
    }

    public void TakeFixBack()
    {
        WrongCall.TakeBack();
        Match.Ask(AskKind.Withdraw);
    }

    public void AnswerFix(bool isYes) => Match.AgreeToFriend(isYes);
}
