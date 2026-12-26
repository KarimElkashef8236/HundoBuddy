using HundoBuddy.Tennis;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

// The game has things of these names, too.
using Phase = HundoBuddy.Tennis.Phase;
using PlayMode = HundoBuddy.Tennis.PlayMode;

// What is played, what stops it for a moment, and what the board says about it.
internal static partial class TableTennis
{
    private const float AlarmEvery = 0.5f, OpenFor = 0.3f, FadeIn = 0.5f, FadeOut = 0.3f, SaidFor = 4f, StrokeFor = 1.5f, FactFor = 3f;

    private static readonly AlarmWatch Alarm = new();
    private static readonly HeadRest Head = new();
    private static readonly RateWatch Rate = new();
    private static readonly SlowHandle Handle = new();
    private static readonly HintWatch Hints = new();

    private static double _nextAlarm, _openSince = -1, _overSince = -1, _saidUntil, _callAt;
    private static bool _isHallShown, _isAlarmShown, _areEndsChanged, _isTooSlowSaid;
    private static int _headsetLevel = HeadsetWatch.InUse;
    private static string _said;                 // A line of ours on the board, for a few seconds.
    private static double _friendlyErrors;       // 0: not known yet.
    private static string[] _overLines = { };

    private static int _shownCount = -1, _shownStrokes;
    private static Phase _shownPhase;
    private static string _shownLine, _shownA, _shownB;
    private static string _nameA, _nameB;
    private static string _hasToAgree, _isntReady; // Lines with the friend's name, made once.
    private static MatchRules _rulesThen;          // My settings when this match with the friend began.

    // ---------- What is played ----------

    /// <summary>The friendly computer player keeps the ball going until somebody comes.</summary>
    private static void KnockUp() => PlayRobot(GameKind.KnockUp, RobotLevel.KnockUp);

    private static void PlayRobot(GameKind kind, RobotLevel level)
    {
        MatchRules rules = kind == GameKind.Computer ? Rules : new MatchRules { Mode = PlayMode.Free, BestOf = 1 };
        bool isRematch = Game.Kind == GameKind.Computer && Game.Match.Truth.Score.IsOver;
        rules.First = kind == GameKind.KnockUp ? Talk.End : isRematch ? Sides.Other(Game.Match.Truth.Rules.First)
            : Chance.Next(2) == 0 ? Side.A : Side.B;
        double errors = level == RobotLevel.Friendly ? _friendlyErrors : 0;
        Game.PlayRobot(kind, level, Talk.End, Talk.NextRound(), rules, _help.Value, _bat.Value, Chance.Next(), errors);
        NewGame();
    }

    private static void PlayMachine(MachineProgram program)
    {
        Game.PlayMachine(program, Talk.End, _help.Value, _bat.Value, Chance.Next());
        NewGame();
    }

    /// <summary>With the friend: the warm-up, or a match.</summary>
    private static void Begin(in TalkNews start)
    {
        PutMatchAway();
        bool isMatch = start.Rules.Mode == PlayMode.Match;
        if (start.End != _end)
        {
            ArriveAt(start.End);
        }
        var match = new TennisMatch(start.MatchId, start.Round, start.End, start.Rules, _help.Value, _bat.Value, new TennisWire());
        if (start.KeptMatch != 0)
        {
            KeptMatch.GoOn(match, Book.Kept(MyName, FriendsName));
        }
        Game.PlayFriend(match, isMatch ? GameKind.Points : GameKind.WarmUp, _help.Value, _bat.Value);
        NewGame();
        _rulesThen = Rules;
        if (isMatch)
        {
            string first = start.KeptMatch != 0 ? "The match goes on" : start.Rules.First == start.End ? "You serve first" : $"{FriendsName} serves first";
            Say($"{first}. {FriendsName} plays with {TennisWords.Help(Talk.FriendsHelp)}");
        }
    }

    private static void NewGame()
    {
        _overSince = -1;
        _overLines = new string[0];
        _shownCount = _lineFed = -1;
        ForgetPages();
        LookForKept();
        TennisSound.Me = Game.Me;
        bool isMine = Game.Me == Side.A;
        string friend = Game.Kind is GameKind.WarmUp or GameKind.Points ? FriendsName : Game.Kind == GameKind.Machine ? "Ball machine" : "Computer";
        _rowName = Game.Kind == GameKind.WarmUp ? TennisRecords.WarmUpOf(MyName, friend) : WithComputer;
        _bestRow = Book.Best(_rowName);
        _hasSeenCard = Book.Best(Card) > 0;
        _nameA = isMine ? MyName : friend;
        _nameB = isMine ? friend : MyName;
        _hasToAgree = $"{friend} has to agree";
        _isntReady = $"{friend} isn't ready yet";
    }

    /// <summary>To this end of the table, with everything that belongs to a player there.</summary>
    private static void ArriveAt(Side end)
    {
        _end = end;
        _areEndsChanged = false;
        TennisPlace.TurnEnds(false);
        TennisStand.ToEnd(end, false);
        PlacePanel();
    }

    // ---------- Every frame at the table ----------

    private static void Play(double now)
    {
        Settle();
        TennisStand.IsPaused = Game.Picture.IsCut; // The game's own window about it needs the buttons.
        WatchShip(now);
        WatchHead();
        WatchWindows(now);
        Game.StopFor(Alarm.Need != ShipNeed.None, Head.IsOff, _isWindowOpen || _isFar);
        Game.Poll(now);
        Hear(now);
        WatchEnds();
        WatchOver(now);
        CountRow();
        WatchRate();
        PoseFriend();
        Panel(now);
        if (!_isAt)
        {
            return; // "Leave" was pressed.
        }
        Board(now);
        TennisSound.Tick();
        TennisHall.Tick();
    }

    /// <summary>Calls of the referee, and the friend's no.</summary>
    private static void Hear(double now)
    {
        if (Game.WrongCall.WasRefused)
        {
            Say($"{FriendsName}: no");
        }
        bool isDecided = false;
        while (Game.TryTold(out News news))
        {
            isDecided = true;
            if (news.Kind != NewsKind.Call)
            {
                continue;
            }
            _callAt = now;
            if (Game.Kind == GameKind.Computer && Game.Level == RobotLevel.Friendly && news.Call.Verdict == Verdict.Point)
            {
                _friendlyErrors = FriendlyErrors(_friendlyErrors, news.Call.For == Game.Me);
                Game.RobotErrors = _friendlyErrors;
            }
        }
        if (isDecided)
        {
            KeepMatch();
        }
    }

    // How many more mistakes than its level says: after a point it lost or won, and the limits.
    private static double _errorsAfterLost = 0.9, _errorsAfterWon = 1.15, _leastErrors = 1, _mostErrors = 2.5;

    /// <summary>It should lose to a beginner about half of the time, so it gets better and worse with you.</summary>
    internal static double FriendlyErrors(double errors, bool hasLostPoint)
    {
        double now = (errors > 0 ? errors : TennisNumbers.RobotErrors) * (hasLostPoint ? _errorsAfterLost : _errorsAfterWon);
        return now < _leastErrors ? _leastErrors : now > _mostErrors ? _mostErrors : now;
    }

    /// <summary>The table turns round, and you with it.</summary>
    private static void WatchEnds()
    {
        bool areChanged = Game.Match != null && Game.Match.Truth.AreEndsChanged;
        if (areChanged == _areEndsChanged)
        {
            return;
        }
        _areEndsChanged = areChanged;
        TennisPlace.TurnEnds(areChanged);
        TennisStand.ToEnd(Game.Me, areChanged);
        PlacePanel();
    }

    private static void WatchOver(double now)
    {
        if (Game.Match == null || !Game.Match.Truth.Score.IsOver || Game.Match.Truth.Rules.Mode != PlayMode.Match)
        {
            _overSince = -1; // The last point may have been taken back.
        }
        else if (_overSince < 0)
        {
            _overSince = now;
            _overLines = OverLines();
        }
    }

    // ---------- What stops it ----------

    private static bool _isWindowOpen, _isFar;

    /// <summary>
    /// Twice a second. The hull's own warnings: the game sets them for a friend's report, too, so both of you stop.
    /// </summary>
    private static void WatchShip(double now)
    {
        if (now < _nextAlarm)
        {
            return;
        }
        _nextAlarm = now + AlarmEvery;
        Alarm.See(now, NeedOf(TennisPlace.Ship));
        string text = Alarm.Need switch
        {
            ShipNeed.Sinking => "The ship is sinking!",
            ShipNeed.Attack => "Something attacks the ship!",
            ShipNeed.Fire => "Fire on board!",
            ShipNeed.Leak => "Water comes in!",
            _ => null,
        };
        bool isAlarm = text != null;
        if (isAlarm || _isAlarmShown)
        {
            TennisBoard.Alarm(text);
        }
        _isAlarmShown = isAlarm;
        if (isAlarm)
        {
            ShowHall(false); // At once, so that you see what is wrong with your ship.
        }
    }

    private static CyclopsHelmHUDManager _helm;
    private static SubRoot _helmOf;

    private static ShipNeed NeedOf(SubRoot ship)
    {
        if (_helmOf != ship)
        {
            _helmOf = ship;
            _helm = ship.GetComponentInChildren<CyclopsHelmHUDManager>(true);
        }
        if (ship.subDestroyed)
        {
            return ShipNeed.Sinking;
        }
        if (_helm && _helm.creatureAttackWarning)
        {
            return ShipNeed.Attack;
        }
        if (ship.fireSuppressionState || (_helm && _helm.fireWarning))
        {
            return ShipNeed.Fire;
        }
        return ship.IsLeaking() ? ShipNeed.Leak : ShipNeed.None;
    }

    private static void WatchHead()
    {
        if (!XRSettings.enabled || !MainCamera.camera)
        {
            _isFar = false;
            return;
        }
        Transform head = MainCamera.camera.transform; // Its place within its parent is where the headset is in the room.
        if (Time.frameCount % 32 == 0)
        {
            _headsetLevel = HeadsetSense.Look(out int level, out bool isConnected) && isConnected ? level : HeadsetWatch.InUse;
        }
        Head.See(Time.unscaledTime, _headsetLevel, head.localPosition, head.localRotation);
        V3 place = TennisAxes.ToCourt(TennisPlace.TableRoot.InverseTransformPoint(head.position));
        _isFar = StandArea.IsFar(place, Game.Me, _isFar);
    }

    /// <summary>
    /// The game has its buttons back: its menu is open, or another window of it. A moment of that is nothing, as when the
    /// picture stutters.
    /// </summary>
    private static void WatchWindows(double now)
    {
        if (TennisStand.IsLocked)
        {
            _openSince = -1;
        }
        else if (_openSince < 0)
        {
            _openSince = now;
        }
        _isWindowOpen = _openSince >= 0 && now - _openSince > OpenFor;
        ShowHall(_calmHall.Value && !_isWindowOpen && Alarm.Need == ShipNeed.None);
    }

    private static void ShowHall(bool isShown)
    {
        if (isShown != _isHallShown)
        {
            _isHallShown = isShown;
            TennisHall.Fade(isShown, isShown ? FadeIn : FadeOut);
        }
    }

    /// <summary>Once: a hint when this PC can't keep up. A ball that jumps can't be struck.</summary>
    private static void WatchRate()
    {
        if (_isTooSlowSaid || !XRSettings.enabled)
        {
            return;
        }
        float rate = 1f / Mathf.Max(0.001f, Time.smoothDeltaTime);
        if (Rate.See(Time.unscaledDeltaTime, rate, TennisPages.IsRally(Game.Phase)))
        {
            _isTooSlowSaid = true;
            GameMessages.Show($"Your PC makes {Mathf.RoundToInt(rate)} pictures a second."
                + (XRDevice.refreshRate > 75f ? " A lower rate in the headset's settings, 72 or 90 Hz, would be smoother." : ""));
        }
    }

    private static void ForgetWatches()
    {
        Alarm.Clear();
        Head.Clear();
        Rate.Clear();
        _isHallShown = _isAlarmShown = _isWindowOpen = _isFar = false;
        _openSince = _overSince = -1;
        _saidUntil = 0;
        _headsetLevel = HeadsetWatch.InUse;
        _helm = null;
        _helmOf = null;
    }
}
