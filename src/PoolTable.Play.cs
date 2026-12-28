using System;
using System.Diagnostics;
using System.Globalization;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy;

// One picture: hands, stroke, match, balls, cues, sounds, in this order.
internal sealed partial class PoolTable
{
    private const double SoundAhead = 0.064;     // Seconds. The PC needs some time to make a sound.
    private const double FilmAhead = 0.1;        // So far the balls should be worked out beyond the picture.
    private const double MostWork = 0.0010, MostWhenLate = 0.0040; // Seconds in one picture.
    private const double LateSound = 0.15;       // What was longer ago than this isn't heard any more: he has only just come.
    private const float WarnsFor = 1.0f;
    private const float HintFor = 2.5f;          // Seconds that the words stay at the bridge hand.
    private static float _lowEyes = 0.40f;       // Metres over the cloth when somebody bends down with a button.
    private static int _portion = 20;            // Steps of the shot between two looks at the clock. A hundred can take 2.5 ms in a break.

    private static readonly FriendCue FriendsCue = new();
    private static readonly PoolHearing Hearing = new();
    private static readonly LineUp Lines = new();
    private static readonly BallView[] Views = new BallView[PoolBalls.Most];
    private static readonly V3[] Before = new V3[PoolBalls.Most]; // Of the last picture, for the murmur of rolling balls.

    private static HandWishes _wishes;      // Of the last picture. Whatever moves the view comes before the hands are read.
    private static double _drawnAt, _heardBegan;
    private static PoolMatch _drawnMatch;   // What the looks were made for.
    private static PoolGame _drawnGame;
    private static uint _racked, _onBefore; // Every ball that was on the table since the rack was set up, and before the last shot.
    private static bool _isLow, _isTrigger, _isStopped, _mayPlay, _isLostSaid, _isOneHandSaid;
    private static float _warnUntil, _hintUntil;
    private static BridgeRefusal _hint;
    private static V3 _warnAt;
    private static CueMessage _otherCue; // The computer's or the friend's as it was drawn last, for those who look on.
    private static bool _hasOtherCue;

    public Vector3 PressPoint => PoolHands.PressPoint;

    public bool IsTriggerHeld => _isTrigger;

    public bool IsGripTight => Cue.IsPlanted;

    /// <summary>One picture, just before it is drawn. Whatever it throws is caught and counted by the hub.</summary>
    public void Frame(in HallFrame given)
    {
        if (!_isAt || Evening.Match == null || !_root)
        {
            return;
        }
        HallFrame frame = given;
        _drawnAt = frame.Now;
        frame.IsNewPath |= Move(frame.Seconds) | ChangeHands();
        PoolHands.Read(frame, Cue.IsPlanted, _magnet.Value != HandMagnet.Strong, out CueInput input, out _wishes);
        _isTrigger = PoolHands.IsBridgeHandGone ? input.IsTriggerHeld : input.IsPlantHeld;
        if (PoolHands.IsBridgeHandGone && !_isOneHandSaid)
        {
            _isOneHandSaid = true;
            PoolBoard.Tell("One controller: its trigger lays the cue on a rest.");
        }
        PoolMatch match = Evening.Match;
        _mayPlay = !_isStopped && frame.IsLocked && !HallStand.IsTurning && HallRoom.IsLit && !Evening.IsCut;
        var habits = new CueHabits
        {
            Line = _lineHelp.Value, Steady = _steady.Value, MayJump = _mayJump.Value, HasSecondTouch = _hasSecondTouch.Value,
            IsOneHanded = _isOneHanded.Value || PoolHands.IsBridgeHandGone, DoesChalkCount = _doesChalkCount.Value,
            Magnet = _magnet.Value,
        };
        Cue.Step(input, _wishes, match, habits, _mayPlay);
        WatchHands(frame.Now);
        bool hasFriend = FriendsCue.TryCue(frame.Shown, out CueMessage friend);
        bool hasHands = FriendsCue.TryHands(frame.Shown, out HandsMessage hands);
        HoldBall(match, hasHands && Evening.IsShared, hands);
        Feel(match, frame.Shown);
        ExpectStrike(frame.Shown);
        Evening.Play(frame.Shown, _isStopped || HallStand.IsTurning);
        Work(match, frame.Shown);
        Draw(match, frame, hasFriend, friend, hasHands, hands);
        Listen(match, frame);
        if (Talk.HasOpponent || Evening.HasCrowd)
        {
            PoolWire.Stream(frame.Shown, Cue.Cue(PoolHands.IsLeft), Cue.Hands(), Evening.HasCrowd && _hasOtherCue, _otherCue);
        }
    }

    // ---------- Where I stand ----------

    /// <summary>What the sticks and buttons of the last picture asked for. Always in a blink, except for walking.</summary>
    /// <returns>True when my hands are somewhere else now without having gone there.</returns>
    private static bool Move(float seconds)
    {
        int jumps = HallStand.Jumps;
        if (_wishes.Turn != 0)
        {
            HallStand.TurnBy(30f * _wishes.Turn);
        }
        if (_wishes.Lean != 0)
        {
            HallStand.Lean(0.05f * _wishes.Lean);
        }
        if (_wishes.WantsLowOrHigh)
        {
            BendDown(!_isLow);
        }
        if (_wishes.WantsLineUp)
        {
            GoToShot();
        }
        if (_wishes.WantsNextCue && Cue.TryNextCue())
        {
            PoolHands.BuzzCue(_vibration.Value);
            PoolBoard.Tell(PoolWords.Cue(Cue.Scene.Cue));
            _nextPanel = 0; // Its button says at once which one it is.
        }
        HallStand.Walk(_wishes.Walk, seconds);
        return HallStand.Jumps != jumps;
    }

    private static void BendDown(bool isLow)
    {
        _isLow = isLow;
        HallStand.SetEyes(isLow ? _lowEyes : null, _root.localPosition.y);
    }

    /// <summary>"Line up": behind the cue ball for the ball that I look at, or for the next one.</summary>
    private static void GoToShot()
    {
        PoolMatch match = Evening.Match;
        if (match.Moment is PoolMoment.Shot or PoolMoment.Waits || !HallStand.TryEyes(out Vector3 eyes, out Quaternion way))
        {
            return; // The balls still roll, so nobody knows from where the next shot is.
        }
        V3 look = PoolAxes.ToTable(way * Vector3.forward);
        CueScene scene = Cue.Scene;
        int ball = Lines.Choose(scene, match.Now.On, PoolAxes.ToTable(eyes), look, TennisHub.Now);
        LineUp.Stand(scene, ball, look, out double x, out double y, out V3 ahead);
        HallStand.MoveTo(PoolStandPlan.SpotOf(x, y), PoolStandPlan.YawOf(ahead), byHead: !TableEyes.IsSitting); // A chair doesn't turn.
    }

    // ---------- What the hands do ----------

    /// <summary>A ball in somebody's hand is drawn there, in mine or in the friend's.</summary>
    private static void HoldBall(PoolMatch match, bool hasHands, in HandsMessage hands)
    {
        if (Cue.Held >= 0)
        {
            match.Hold(Cue.Held, Cue.HeldAt);
        }
        else
        {
            HoldHisBall(match, hasHands, hands);
        }
    }

    private static void HoldHisBall(PoolMatch match, bool hasHands, in HandsMessage hands)
    {
        bool isHeld = hasHands && hands.HoldsBall && hands.Ball < PoolBalls.Most;
        match.Hold(isHeld ? hands.Ball : -1, isHeld ? UnderHand(match, hands.Bridge) : default);
    }

    /// <summary>A ball that is carried follows the hand on the cloth. Beyond the table it is in the hand.</summary>
    private static V3 UnderHand(PoolMatch match, V3 hand)
    {
        TablePlan table = TablePlan.Of(match.Rules.Table);
        bool isOver = Math.Abs(hand.x) < table.OuterLength / 2 && Math.Abs(hand.y) < table.OuterWidth / 2;
        return new V3(hand.x, hand.y, isOver ? table.Radius : hand.z);
    }

    /// <summary>What was felt in this picture goes to the hands, the ears and the board.</summary>
    private static void Feel(PoolMatch match, double shown)
    {
        CueFeel feel = Cue.Feel;
        if (HallPanel.IsReached || RadioPanel.IsReached)
        {
            feel &= ~CueFeel.Refused; // The trigger was meant for a button.
        }
        PoolHands.Buzz(feel, Cue.StruckWith, Cue.IsMiscue, _vibration.Value);
        if ((feel & CueFeel.Planted) != 0)
        {
            Sound(PoolTone.Bridge, 1f, Cue.View.Bridge, shown);
        }
        if (Cue.HasPutDown)
        {
            Sound(PoolTone.BallDown, 1f, Cue.HeldAt, shown);
        }
        if ((feel & CueFeel.Leans) != 0)
        {
            _warnUntil = Time.unscaledTime + WarnsFor;
            _warnAt = Cue.Hands().Bridge;
            PoolBoard.Tell("There is no table here!");
        }
        if ((feel & CueFeel.LostTwice) != 0 && !_isLostSaid)
        {
            _isLostSaid = true; // Once in each game. After that it is known.
            GameMessages.Show("Your cue hand is out of the headset's sight. Hold it further forward.");
        }
        TellOfBridge(feel);
        if (PoolLook.IsOnChalk && _doesChalkCount.Value)
        {
            Cue.Chalk.Rub();
        }
    }

    /// <summary>
    /// Why no bridge came is said on the board and at the hand, if I could have struck. And every bridge leaves a line in the
    /// log: the first evening with the table left nothing that told which magnet was meant.
    /// </summary>
    private static void TellOfBridge(CueFeel feel)
    {
        if ((feel & CueFeel.Refused) != 0)
        {
            HandLog.Say("pool-refused", $"{Cue.Refused}: {Cue.Numbers()}");
            if (Cue.Scene.MayStrike)
            {
                (_hint, _hintUntil) = (Cue.Refused, Time.unscaledTime + HintFor);
                PoolBoard.Tell(BridgeWords.Of(_hint));
            }
        }
        else if ((feel & CueFeel.WentAway) != 0)
        {
            HandLog.Say("pool-away", Cue.Numbers());
        }
        else if ((feel & CueFeel.Planted) != 0)
        {
            _hintUntil = 0f;
            HandLog.Say("pool-bridge", Cue.Numbers());
        }
        if (Cue.HasStruck)
        {
            HandLog.Say("pool-strike", $"{Cue.StruckWith.ToString("0.0", CultureInfo.InvariantCulture)} m/s: {Cue.Numbers()}");
        }
        if (Time.unscaledTime < _hintUntil)
        {
            bool isCueHand = _isOneHanded.Value || PoolHands.IsBridgeHandGone;
            HandHint.Near(PoolHands.IsLeft == isCueHand ? 0 : 1, BridgeWords.Key(_hint), BridgeWords.Of(_hint));
        }
    }

    /// <summary>The button on the page "Aiming help": calm, strong, off, and calm again.</summary>
    internal static void NextMagnet()
    {
        _magnet.Value = (HandMagnet)(((int)_magnet.Value + 1) % 3);
        PoolBoard.Tell(BridgeWords.Of(_magnet.Value));
    }

    /// <summary>The sound of a strike that is about to come, mine or the computer's, is ordered before it happens.</summary>
    private static void ExpectStrike(double shown)
    {
        if (Cue.WillStrike(SoundAhead, out double at, out double speed, out bool isMiscue))
        {
            PoolSpeaker.Expect(at, speed, isMiscue);
        }
        else if (Evening.WillRobotStrike(SoundAhead, shown, out at, out speed))
        {
            PoolSpeaker.Expect(at, speed, false);
        }
        else
        {
            PoolSpeaker.TakeBack();
        }
    }

    /// <summary>The shot is worked out ahead of the picture, as much as there is time for.</summary>
    private static void Work(PoolMatch match, double shown)
    {
        long began = Stopwatch.GetTimestamp();
        double spent;
        do
        {
            if (Evening.Work(_portion))
            {
                return;
            }
            spent = (Stopwatch.GetTimestamp() - began) / (double)Stopwatch.Frequency;
        }
        while (spent < (IsBehind(match, shown) ? MostWhenLate : MostWork));
    }

    private static bool IsBehind(PoolMatch match, double shown) =>
        match.Moment == PoolMoment.Shot && match.Run.Known < shown - match.RunBegan + FilmAhead;

    // ---------- What is drawn ----------

    /// <summary>Another match, another table: the looks are changed and nobody is left standing in the middle of it.</summary>
    private static void SeeMatch(PoolMatch match)
    {
        PoolRules rules = match.Rules;
        if (ReferenceEquals(match, _drawnMatch) && rules.Game == _drawnGame)
        {
            return;
        }
        _drawnMatch = match;
        _drawnGame = rules.Game;
        _racked = _onBefore = 0;
        _isLostSaid = false;
        Hearing.Restart();
        Lines.Restart();
        TablePlan table = TablePlan.Of(rules.Table);
        if (!ReferenceEquals(table, _plan.Table))
        {
            _plan.Table = table;
            _root.localPosition = HeightOf(table);
            PoolLook.Change(table);
            PoolBoard.Build(_root, table);
            StepBack(table);
        }
    }

    /// <summary>In every picture, because the Cyclops can also be chosen in the middle of a match on a large table. Said once.</summary>
    private static void SeeTight()
    {
        if (HallRoom.TightWord(_plan.Table.Kind) != null)
        {
            _tightUntil = TennisHub.Now + TightFor;
        }
    }

    /// <summary>A larger table came, and I would stand in it.</summary>
    private static void StepBack(TablePlan table)
    {
        if (_isLow)
        {
            BendDown(true); // The new cloth may have another height.
        }
        if (!HallStand.TryEyes(out Vector3 eyes, out Quaternion way))
        {
            return;
        }
        V3 at = PoolAxes.ToTable(eyes);
        Vector2 spot = PoolStandPlan.SpotOf(at.x, at.y), beside = PoolStandPlan.BesideTable(table, spot);
        if (beside != spot)
        {
            HallStand.MoveTo(beside, StandSums.Heading(way), byHead: true);
        }
    }

    private static void Draw(PoolMatch match, in HallFrame frame, bool hasFriend, in CueMessage friend, bool hasHands, in HandsMessage hands)
    {
        SeeMatch(match);
        SeeTight();
        match.Balls(frame.Shown, Views); // Only once a picture: whatever is asked twice may be answered in two ways.
        PoolLook.For(GameOf(match));
        PoolLook.Balls(Views, 0f);
        PoolLook.Potted(Potted(match));
        PoolLook.Cue(Cue.View, PoolHands.IsLeft, HallPanel.IsReached || RadioPanel.IsReached, Cue.Held >= 0 ? Cue.HeldAt : (V3?)null, MagnetNumbers.Of(_magnet.Value));
        PoolLook.Aids(Cue.Aim, Cue.Aids, Cue.View, _hasTipDot.Value && Cue.Scene.MayStrike);
        PoolLook.Pocket(match.CalledPocket);
        PoolBoard.Chalk(Cue.Chalk.Left);
        float warns = (_warnUntil - Time.unscaledTime) / WarnsFor;
        PoolLook.Warn(_warnAt, warns > 0f ? warns : 0f);
        SeeRobot();
        bool isRobot = Evening.TryRobot(frame.Shown, out CueView robot);
        _hasOtherCue = isRobot || hasFriend && Talk.HasOpponent;
        _otherCue = isRobot ? MyCue.ToMessage(robot, isLeft: false) : friend;
        PoolLook.OtherCue(_otherCue, _hasOtherCue);
        if (isRobot)
        {
            DrawRobot(robot, match, frame);
        }
        else if (_hasOtherCue)
        {
            PoolLook.FriendsHands(friend, hands, hasHands, HisBall(match, hasHands, hands));
        }
        DrawFriendsLine(match, !isRobot && _hasOtherCue && Evening.IsShared, friend, Talk.FriendsHelp);
    }

    /// <summary>The ball that the friend carries in one of his gloves, or null.</summary>
    private static V3? HisBall(PoolMatch match, bool hasHands, in HandsMessage hands) =>
        hasHands && hands.HoldsBall && hands.Ball < PoolBalls.Most ? UnderHand(match, hands.Bridge) : (V3?)null;

    /// <summary>The game whose lines are on the cloth, and whose balls are racked. In practice that is the last one of whoever plays here.</summary>
    private static PoolGame GameOf(PoolMatch match) => match.Rules.Game != PoolGame.Practice ? match.Rules.Game
        : _isAt ? Evening.LastGame : Evening.Onlooker.LastGame;

    /// <summary>What he aims at, if both want that: his setting says whether he shows it.</summary>
    private static void DrawFriendsLine(PoolMatch match, bool isThere, in CueMessage friend, in PoolHelp help)
    {
        double flat = Math.Sqrt(friend.Way.x * friend.Way.x + friend.Way.y * friend.Way.y);
        if (!isThere || !help.ShowsLine || help.Line == LineHelp.Off || friend.State is not (CueState.Planted or CueState.OnRest)
            || match.Moment != PoolMoment.Rest || match.Now.Turn == match.Me || flat < 0.1)
        {
            PoolLook.FriendsLine(default, default, false);
            return;
        }
        V3 from = Views[PoolBalls.Cue].Place, way = friend.Way * (1 / flat);
        double far = PoolAids.First(TablePlan.Of(match.Rules.Table), match.Layout, from.x, from.y, way.x, way.y, out _);
        PoolLook.FriendsLine(from, new V3(from.x + far * way.x, from.y + far * way.y, from.z), true);
    }

    /// <summary>The balls that aren't on the table any more. A ball that never was isn't one of them, as the ten in 9-ball.</summary>
    private static uint Potted(PoolMatch match)
    {
        uint on = match.Layout.On;
        if (Count(on & ~_onBefore) > 2)
        {
            _racked = 0; // Nobody puts so many balls back but for a new rack.
        }
        _onBefore = on;
        _racked |= on;
        uint off = match.Moment is PoolMoment.Shot or PoolMoment.Waits ? match.Run.Off : 0;
        return _racked & (~on | off) & ~PoolBalls.Bit(PoolBalls.Cue);
    }

    private static int Count(uint balls)
    {
        int count = 0;
        for (; balls != 0; balls &= balls - 1)
        {
            count++;
        }
        return count;
    }

    // ---------- What is heard ----------

    private static void Sound(PoolTone tone, float speed, V3 at, double when) =>
        PoolSpeaker.Play(new PoolHeard { Tone = tone, Speed = speed, At = at }, _plan.Table, when);

    /// <summary>The contacts of the shot, ordered as far ahead as the film knows them, and the murmur of the balls.</summary>
    private static void Listen(PoolMatch match, in HallFrame frame)
    {
        if (match.Moment is not (PoolMoment.Shot or PoolMoment.Waits))
        {
            PoolSpeaker.Roll(0, default);
            Remember();
            return;
        }
        if (match.RunBegan != _heardBegan)
        {
            _heardBegan = match.RunBegan;
            Hearing.Restart();
        }
        TablePlan table = _plan.Table;
        double until = Math.Min(frame.Shown + SoundAhead - match.RunBegan, match.Run.Known);
        while (match.Run.TryNote(until, out ShotNote note))
        {
            Hearing.Hear(note, note.At, table);
        }
        while (Hearing.TryNext(until, out PoolHeard heard))
        {
            double when = match.RunBegan + heard.Time;
            if (when > frame.Shown - LateSound)
            {
                PoolSpeaker.Play(heard, table, when);
            }
        }
        Roll(frame, table);
    }

    private static void Roll(in HallFrame frame, TablePlan table)
    {
        double fastest = 0;
        V3 at = default;
        for (int i = 0; i < Views.Length && frame.Seconds > 0.001f; i++)
        {
            V3 place = Views[i].Place;
            double speed = Views[i].IsThere && Math.Abs(place.z - table.Radius) < 0.002 ? (place - Before[i]).Len / frame.Seconds : 0;
            if (speed > fastest && speed < 12) // Faster than any strike: it was put there.
            {
                (fastest, at) = (speed, place);
            }
        }
        PoolSpeaker.Roll(fastest, at);
        Remember();
    }

    private static void Remember()
    {
        for (int i = 0; i < Views.Length; i++)
        {
            Before[i] = Views[i].Place;
        }
    }
}
