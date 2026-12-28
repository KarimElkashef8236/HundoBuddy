using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy;

// What is looked after once a frame: alarms, the panel beside me, the board, and what the match has to say.
internal sealed partial class PoolTable
{
    private const float FadeIn = 0.5f, FadeOut = 0.3f;
    private const double PanelEvery = 0.1, BoardEvery = 0.2, FromAboveEvery = 0.2, TightFor = 12, NoPictureFor = 0.25; // Seconds.
    private const string DangerCard = "pool card there is no table"; // The name under which it is kept that somebody has read it.

    private static readonly HallWatch Watch = new();
    private static readonly PanelButton[] BackOnly = { PanelButton.Back }, Answers = { PanelButton.Yes, PanelButton.NotYet, PanelButton.Leave };

    private static double _nextPanel, _nextBoard, _nextFromAbove, _tightUntil;
    private static bool _isHallShown, _isAlarmShown, _wasRoomShown, _isFromAbove, _hasSeenDanger;
    private static PoolPage _page;
    private static string _titleShown, _question; // The second one is whether an onlooker may play me.
    private static PanelButton[] _buttonsShown;
    private static uint _onAtStrike;

    /// <summary>I have just come: everything is asked anew.</summary>
    private static void ArriveAnew(double now)
    {
        _drawnMatch = null;
        _wishes = default;
        _isLow = _isFromAbove = _isStopped = _isOneHandSaid = _wantsOtherHand = false;
        _drawnAt = now;
        _nextPanel = _nextBoard = 0;
        _titleShown = null;
        _buttonsShown = null;
        _hasSeenDanger = TableTennis.HasSeen(DangerCard);
    }

    private static void ForgetWatches()
    {
        Watch.Clear();
        _isHallShown = _isAlarmShown = _wasRoomShown = false;
        _tightUntil = 0;
        _warnUntil = 0f;
    }

    /// <summary>Every frame at the table, long before its picture.</summary>
    private static void Play(double now)
    {
        Settle();
        HallStand.IsPaused = Evening.IsSilent; // The line is dead. The game's own window about it needs the buttons.
        Watch.Look(_ship, now);
        TellAlarm();
        ShowHall(Watch.MayShowHall);
        RoomTalk.Say(Evening.HasCrowd, _isHallShown ? HallRoom.Chosen : Surroundings.Cyclops, now);
        _isStopped = Watch.Need != ShipNeed.None || Watch.IsHeadsetOff || Watch.IsWindowOpen;
        if (now - _drawnAt > NoPictureFor)
        {
            Evening.Play(now + TennisHub.Lead, isStopped: true); // No picture is made, as with the headset off. The match still goes on for the friend.
            Work(Evening.Match, now + TennisHub.Lead);
        }
        PoseFriend(now + TennisHub.Lead);
        Hear(now + TennisHub.Lead);
        Panel(now);
        if (!_isAt)
        {
            return; // "Leave" was pressed, or the other game was chosen.
        }
        Board(now, now + TennisHub.Lead);
        PoolSpeaker.Tick();
        HallRoom.Tick();
    }

    // ---------- What stops it ----------

    /// <summary>What is wrong with the ship, on the board. Each time that somebody has looked, because the words may change.</summary>
    private static void TellAlarm()
    {
        if (!Watch.HasSeenShip)
        {
            return;
        }
        bool isAlarm = Watch.Alarm != null;
        if (isAlarm || _isAlarmShown)
        {
            PoolBoard.Alarm(Watch.Alarm);
        }
        _isAlarmShown = isAlarm;
    }

    private static void ShowHall(bool isShown)
    {
        // In an alarm a room is gone in this very picture, so that you see what is wrong with your ship. The dark hall fades.
        bool isInTheWay = !isShown && Watch.Need != ShipNeed.None && HallRoom.IsShown;
        if (isShown != _isHallShown || isInTheWay)
        {
            _isHallShown = isShown;
            HallRoom.Fade(isShown, isShown ? FadeIn : isInTheWay ? 0f : FadeOut, _root);
        }
        bool isRoom = HallRoom.IsShown;
        if (_wasRoomShown && !isRoom)
        {
            HallStand.ComeHome(); // The hall was larger than the ship's room, and nobody shall stand in a wall.
        }
        _wasRoomShown = isRoom;
    }

    // ---------- What the match says ----------

    /// <summary>Sounds and hands for what has just been decided. The board says the rest by itself.</summary>
    private static void Hear(double shown)
    {
        while (Evening.TryNews(out PoolNews news))
        {
            PoolMatch match = Evening.Match;
            bool isMine = news.Who == match.Me;
            HearBalls(match, news);
            switch (news.Kind)
            {
                case PoolNewsKind.Called when isMine:
                    if (Cue.TakeDiary(isPotted: (_onAtStrike & ~match.Layout.On & ~PoolBalls.Bit(PoolBalls.Cue)) != 0) is string line)
                    {
                        Plugin.Verbose(line);
                    }
                    break;
                case PoolNewsKind.Turn when isMine && !Evening.IsKnockUp && match.Rules.Game != PoolGame.Practice:
                    PoolHands.BuzzTurn(_vibration.Value);
                    PoolSpeaker.Play(new PoolHeard { Tone = PoolTone.Turn, Speed = 1f, Loud = 0.3f }, _plan.Table, shown);
                    break;
            }
        }
        while (Evening.TryLine(out string line))
        {
            PoolBoard.Tell(line);
        }
    }

    /// <summary>The tip meets a ball, or balls are put on the table. Heard by whoever plays and whoever looks on.</summary>
    private static void HearBalls(PoolMatch match, in PoolNews news)
    {
        if (news.Kind == PoolNewsKind.Struck)
        {
            _onAtStrike = match.Layout.On;
            PoolTone tone = match.Run.IsMiscue ? PoolTone.Miscue : PoolTone.Tip;
            Sound(tone, (float)match.LastStrike.MetresPerSecond, match.Run.CueBall(0), news.At);
        }
        else if (news.Kind == PoolNewsKind.Placed)
        {
            ShowRack(match, news.At);
        }
    }

    /// <summary>Many balls were put on the table at once: the frame lies around them for a moment, and one hears them roll together.</summary>
    private static void ShowRack(PoolMatch match, double at)
    {
        uint on = match.Layout.On;
        if (Count(on & ~_onAtStrike) <= 2)
        {
            _onAtStrike = on;
            return; // A ball that goes back to its spot.
        }
        _onAtStrike = on;
        TablePlan table = TablePlan.Of(match.Rules.Table);
        bool isSnooker = table.Balls == BallSet.Snooker;
        double first = table.FootSpotX;
        for (int i = 1; isSnooker && i < PoolBalls.FirstColour; i++)
        {
            first = i == 1 || (PoolBalls.Has(on, i) && match.Layout.XOf(i) < first) ? match.Layout.XOf(i) : first;
        }
        var place = new V3(first, 0, 0);
        bool isSmall = match.Rules.Game == PoolGame.Practice && !isSnooker && Count(on) <= 10;
        PoolLook.Rack(isSmall ? PoolGame.NineBall : GameOf(match), place);
        Sound(PoolTone.Rack, 1f, place, at);
    }

    // ---------- The panel ----------

    private static void Panel(double now)
    {
        if (now >= _nextPanel)
        {
            _nextPanel = now + PanelEvery;
            ShowPage(now);
        }
        // Not while the bridge stands or a ball is in the hand: the same hand would press something on its way.
        HallPanel.Dim(Cue.IsPlanted || Cue.Held >= 0);
        bool isCalled = HallHands.IsCalled, hasEyes = HallStand.TryEyes(out Vector3 eyes, out Quaternion way);
        float heading = hasEyes ? StandSums.Heading(way) : 0f;
        HoldDoes does = PoolPages.Hold(Cue.IsPlanted, hasEyes && HallPanel.IsFar(eyes, heading));
        HallPanel.Ring(PoolPages.Ring(does));
        if (isCalled && does == HoldDoes.GameMenu)
        {
            HallStand.OpenMenu();
        }
        else if ((isCalled || IsUrgent(_page) || _question != null || HallStand.IsTurning) && !Cue.IsPlanted && hasEyes)
        {
            HallPanel.Bring(eyes, heading, PoolPages.Aside(isCalled || RadioPanel.IsFaced, PoolHands.IsLeft), PoolPages.LowestPanel); // Not between me and the radio.
        }
        bool isFree = !Watch.IsWindowOpen || _page == PoolPage.Cut; // That page comes up together with a window of the game.
        if (HallPanel.TryPressed(isFree && !Cue.IsPlanted && Cue.Held < 0, Time.unscaledTime, out PanelButton button))
        {
            _nextPanel = 0; // What it has done is shown at once.
            Press(button, now);
        }
    }

    private static void ShowPage(double now)
    {
        var around = new PoolAround
        {
            HasSeenDanger = _hasSeenDanger, HasRoomBelow = true, HasLowerButtons = HallHands.HasLowerButtons,
            IsTight = now < _tightUntil, Room = (byte)HallRoom.Chosen, Cue = Cue.Scene.Cue, Magnet = _magnet.Value,
        };
        _page = Evening.Page(around, out PoolPageFacts facts);
        bool isTurning = HallStand.IsTurning;
        _question = isTurning || _page is PoolPage.Danger or PoolPage.Asked or PoolPage.Choice or PoolPage.Cut ? null : HallGames.Question;
        string title = isTurning ? "Turn the way you want to play, look ahead and pull the trigger of your free hand."
            : _question ?? PoolPages.Title(_page, facts);
        PanelButton[] buttons = isTurning ? BackOnly : _question != null ? Answers : PoolPages.Buttons(_page, facts);
        if (title != _titleShown || !ReferenceEquals(buttons, _buttonsShown))
        {
            if (_titleShown == null && HallStand.TryEyes(out Vector3 eyes, out Quaternion way))
            {
                // The first page of the evening comes to me by itself.
                HallPanel.Bring(eyes, StandSums.Heading(way), 0f, PoolPages.LowestPanel);
            }
            _titleShown = title;
            _buttonsShown = buttons;
            HallPanel.Show(title, buttons);
        }
        PanelButton hand = PoolHands.IsBridgeHandGone ? PanelButton.None : PoolHands.IsLeft ? PanelButton.RightHand : PanelButton.LeftHand;
        HallPanel.ShowBelow(hand, PanelButton.Surroundings);
    }

    /// <summary>Nothing goes on before this is answered, so it comes to wherever I stand.</summary>
    private static bool IsUrgent(PoolPage page) =>
        page is PoolPage.Danger or PoolPage.Asked or PoolPage.Choice or PoolPage.Cut or PoolPage.RackOver or PoolPage.MatchOver;

    private static void Press(PanelButton button, double now)
    {
        if (HallStand.IsTurning && button == PanelButton.Back)
        {
            HallStand.StopTurning();
            return;
        }
        if (button is PanelButton.Yes or PanelButton.NotYet && _question != null)
        {
            HallGames.Asks.Answer(button == PanelButton.Yes);
            return;
        }
        if (button is PanelButton.Yes or PanelButton.NotYet && Talk.DoesFriendOffer)
        {
            _isSwitchAsked = false;
        }
        switch (button)
        {
            case PanelButton.Surroundings:
                HallRoom.Next();
                return;
            case PanelButton.LeftHand:
            case PanelButton.RightHand:
                AskOtherHand(now);
                return;
            case PanelButton.Leave:
                HearCue(SoundStock.CueIn);
                Leave(null);
                return;
            case PanelButton.GameMenu:
                HallStand.OpenMenu();
                return;
            case PanelButton.StandHere:
                HallStand.FaceHead();
                return;
        }
        if (TableEyes.Press(button, out string said, out bool isRefused))
        {
            if (isRefused)
            {
                PlayingHand.Refused(PoolHands.IsLeft == PoolHands.IsBridgeHandGone ? 0 : 1);
            }
            PoolBoard.Tell(said);
            return;
        }
        switch ((PoolButton)button)
        {
            case PoolButton.Understood:
                _hasSeenDanger = true;
                TableTennis.Remember(DangerCard);
                break;
            case PoolButton.TableTennis:
                HallGames.Want(HallKind.Tennis);
                break;
            case PoolButton.HelpOff:
                Help(LineHelp.Off, false, SteadyHelp.Off);
                break;
            case PoolButton.HelpNormal:
                Help(LineHelp.CueLine, true, SteadyHelp.Off);
                break;
            case PoolButton.HelpEasy:
                Help(LineHelp.Path, true, SteadyHelp.Half);
                break;
            case PoolButton.LineUp:
                _wishes.WantsLineUp = true; // Carried out before the next picture, as if it were the button on the controller.
                break;
            case PoolButton.LowView:
                _wishes.WantsLowOrHigh = true;
                break;
            case PoolButton.CueUsual:
            case PoolButton.CueJump:
            case PoolButton.CueBreak:
                _wishes.WantsNextCue = true;
                break;
            case PoolButton.MagnetCalm:
            case PoolButton.MagnetStrong:
            case PoolButton.MagnetOff:
                NextMagnet();
                break;
            case PoolButton.HighView:
                _isFromAbove = !_isFromAbove;
                _nextFromAbove = 0;
                break;
            default:
                Evening.Press(button, now);
                break;
        }
    }

    private static void Help(LineHelp line, bool hasTipDot, SteadyHelp steady)
    {
        _lineHelp.Value = line;
        _hasTipDot.Value = hasTipDot;
        _steady.Value = steady;
        PoolBoard.Tell("Aiming help: " + PoolWords.Help(new PoolHelp { Line = line, HasTipDot = hasTipDot, Steady = steady }));
    }

    // ---------- The board ----------

    private static void Board(double now, double shown)
    {
        if (now >= _nextBoard)
        {
            _nextBoard = now + BoardEvery;
            PoolWords.Lines lines = Evening.Board(shown, out PoolSituation situation);
            PoolHelp mine = Talk.Help, theirs = Talk.FriendsHelp;
            string my = PoolWords.Help(mine), other = Evening.IsShared ? PoolWords.Help(theirs) : "";
            bool isA = Evening.Match.Me == Side.A;
            PoolBoard.Show(situation, lines, Evening.NameOf(Side.A), Evening.NameOf(Side.B), isA ? my : other, isA ? other : my);
            PoolBoard.Clock(Evening.Clock);
        }
        if (now >= _nextFromAbove)
        {
            _nextFromAbove = now + FromAboveEvery;
            PoolBoard.FromAbove(Views, _isFromAbove);
        }
    }
}
