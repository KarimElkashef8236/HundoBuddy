using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy;

// The game has things of these names, too.
using Phase = HundoBuddy.Tennis.Phase;
using PlayMode = HundoBuddy.Tennis.PlayMode;

// The panel beside you: which page it shows, and what its buttons do.
internal static partial class TableTennis
{
    private const float TimeStep = 0.010f; // Seconds, for buzz, sound and bat.

    private static PageKind _pageShown;
    private static PanelButton[] _buttonsShown;
    private static string _titleShown;
    private static bool _isPanelOnLeft, _isPanelBrought, _hasSeenCard;
    private static TalkNews _offer;

    private static readonly PanelButton[] YesOrNotYet = { PanelButton.Yes, PanelButton.NotYet, PanelButton.Leave };
    private const string WantsPool = "Your friend wants to play pool with you.";
    private static string _question; // Not about this game: whether we go over to the pool, or whether an onlooker may play me.

    private static void ForgetPages()
    {
        KeepTuning();
        Buttons.Clear();
        _pageShown = PageKind.None;
        _buttonsShown = null;
        _titleShown = null;
    }

    private static void Panel(double now)
    {
        Buttons.See(new AroundPanel
        {
            HasSeenCard = _hasSeenCard, HasKept = _hasKept, IsTurning = TennisStand.IsTurning, IsFar = _isFar, IsWindowOpen = Watch.IsWindowOpen,
            IsReached = TennisPanel.IsReached || RadioPanel.IsReached, IsPen = TennisHands.IsPen,
            IsAsked = HallGames.IsAsked?.Invoke() == true || HallGames.Question != null,
        }, now);
        PageKind page = Buttons.Page;
        PanelButton[] buttons = Buttons.Buttons;
        // It comes before the page of the game, but never in the middle of a rally or of another question of his.
        bool mayAsk = Game.IsBallDead && page is not (PageKind.Asked or PageKind.FixAsked or PageKind.Cut or PageKind.LookAhead);
        string question = !mayAsk ? null : HallGames.IsAsked?.Invoke() == true ? WantsPool : HallGames.Question;
        bool isAsked = question != null;
        if (question != _question)
        {
            _question = question;
            _titleShown = null;
        }
        buttons = isAsked ? YesOrNotYet : buttons;
        Tune(page is PageKind.Sits or PageKind.Times or PageKind.TimesMore);

        string title = isAsked ? question : page == _pageShown && _titleShown != null && !IsTitleAlive(page) ? _titleShown : TitleFor(page);
        if (page != _pageShown || buttons != _buttonsShown || title != _titleShown)
        {
            _pageShown = page;
            _buttonsShown = buttons;
            _titleShown = title;
            TennisPanel.Show(title, buttons);
        }
        TennisPanel.ShowBelow(!TennisHands.HasFreeHand ? PanelButton.None : TennisHands.IsLeft ? PanelButton.RightHand : PanelButton.LeftHand,
            PanelButton.Surroundings, HallGames.HasPool && Buttons.MayPlayPool ? PanelButton.Pool : PanelButton.None);
        bool isDim = Buttons.IsDim;
        TennisPanel.Dim(isDim); // Only the panel remembers it. With a second flag here, a new game could leave it dark.
        if ((_isFar || page == PageKind.LookAhead) && !isDim)
        {
            BringPanel();
        }
        else if (_isPanelBrought || _isPanelOnLeft != IsPanelOnLeft)
        {
            PlacePanel();
        }
        if (Game.Kind is GameKind.WarmUp or GameKind.KnockUp && TennisHands.FreeTriggerDown && !Game.IsTryingOut
            && Game.Match.Truth.Phase is Phase.Hold or Phase.Called && Game.Match.Truth.Word != Game.Me)
        {
            Game.Match.Ask(AskKind.TakeBall); // The ball lies at the other end. It's a warm-up, so just take it.
        }
        // The end of the bat's handle also comes by in the middle of a stroke, and the ball machine doesn't dim the panel.
        Vector3 point = TennisHands.PressPoint;
        bool canPress = Handle.IsSlow(Time.unscaledTime, point) || !TennisHands.DoesBatPress;
        if (!TennisPanel.TryPressed(point, canPress, Time.unscaledTime, out PanelButton button))
        {
            return;
        }
        if (isAsked && !Watch.IsWindowOpen && button is PanelButton.Yes or PanelButton.NotYet) // With a window open nobody can go over.
        {
            if (ReferenceEquals(question, WantsPool))
            {
                HallGames.Answer(button == PanelButton.Yes);
            }
            else
            {
                HallGames.Asks.Answer(button == PanelButton.Yes);
            }
        }
        else if (Buttons.CanPress(button) || (isAsked && button == PanelButton.Leave))
        {
            Press(button, page, now);
        }
    }

    /// <summary>On the side of the hand that presses: the free one, or the bat's when there is no other controller.</summary>
    private static bool IsPanelOnLeft => TennisHands.IsLeft == TennisHands.DoesBatPress;

    private static void PlacePanel()
    {
        _isPanelOnLeft = IsPanelOnLeft;
        _isPanelBrought = false;
        TennisPanel.Place(_end, _isPanelOnLeft, TableEyes.Metres - TableEyes.Standing / 100f);
    }

    /// <summary>
    /// From where the card says "too far", nobody reaches the panel at its usual place. And whoever turns to where he wants
    /// to play has to see what it says there.
    /// </summary>
    private static void BringPanel()
    {
        if (TennisStand.TryEyes(out Vector3 eyes, out Quaternion way))
        {
            _isPanelBrought |= TennisPanel.Bring(eyes, StandSums.Heading(way));
        }
    }

    /// <summary>Whether the title can change while the page stays.</summary>
    private static bool IsTitleAlive(PageKind page) => page is PageKind.Times or PageKind.TimesMore or PageKind.WarmUp or PageKind.WarmUpMore
        or PageKind.Alone or PageKind.AloneMore or PageKind.Machine or PageKind.Sits or PageKind.Break or PageKind.BreakWaits
        or PageKind.FixAsked or PageKind.LookAhead;

    private static string TitleFor(PageKind page) => page switch
    {
        PageKind.AllFree => "Swing your arm once all around. Is the room free? Wrist straps on. The table isn't real, don't lean on it.",
        PageKind.Cut => "Connection lost",
        PageKind.FixAsked => FixTitle(),
        PageKind.Asked => OfferTitle(),
        PageKind.Sits => TennisHands.HasFreeHand ? "Hold the grip of your free hand and move it. The bat follows." : "Needs both controllers",
        PageKind.Times => TimesTitle(),
        PageKind.TimesMore => TimesTitle(),
        PageKind.FixWaits => "Your friend has to agree",
        PageKind.WrongCall => "What should it have been?",
        PageKind.LookAhead => TennisHands.DoesBatPress ? "Turn the way you want to play and look straight ahead. Then pull the trigger."
            : "Turn the way you want to play and look straight ahead. Then pull the trigger of your free hand.",
        PageKind.StandHere => "You are too far from the table",
        PageKind.OfferWaits => Talk.IsFriendsLot ? "Your friend won the lot and may choose" : "Waiting for your friend's answer",
        PageKind.Lot => "You won the lot. If you take the other end, your friend serves first.",
        PageKind.Break => BreakTitle(),
        PageKind.BreakWaits => Watch.Need != ShipNeed.None ? "Goes on when the alarm is over" : "Waiting for your friend",
        PageKind.Over => "Game over",
        PageKind.Points => "Match",
        PageKind.Computer => TennisWords.Button(LevelButton()), // The same words as on the button that led here.
        PageKind.Machine => MachineTitle(),
        PageKind.WarmUp or PageKind.WarmUpMore => _hasKept ? _keptTitle : "Warm-up",
        _ => "Play alone",
    };

    private static PanelButton LevelButton() => Game.Level switch
    {
        RobotLevel.Strong => PanelButton.Strong,
        RobotLevel.Club => PanelButton.Club,
        _ => PanelButton.Friendly,
    };

    private static string BreakTitle() => Game.Phase switch
    {
        Phase.Interval => "Next game",
        Phase.Ends => "You change ends now",
        _ => "Pause",
    };

    /// <summary>What the friend wants right now. He may have taken his question back and asked another one.</summary>
    private static string FixTitle() => TennisPages.WinnerOf(Game.WrongCall.Theirs) switch
    {
        Side.None => "Your friend wants to play that point again",
        Side winner when winner == Game.Me => "Your friend says it was your point",
        _ => "Your friend says it was his point",
    };

    /// <summary>His rules are on the panel before you say yes to them.</summary>
    private static string OfferTitle()
    {
        MatchRules rules = _offer.Rules;
        string help = TennisWords.Help(_offer.Help);
        string what = _offer.KeptMatch != 0 ? "wants to go on with your last match" : "wants to play for points";
        if (rules.Mode != PlayMode.Match)
        {
            return $"{FriendsName} wants to go back to the warm-up.";
        }
        string serves = rules.Serve == ServeRules.Easy ? "easy serves" : rules.Serve == ServeRules.Strict ? "strict serves" : "normal serves";
        return $"{FriendsName} {what}. Best of {rules.BestOf}, {serves}, {help}." + (Talk.IsMyLot ? " You won the lot." : "");
    }

    private static int _titleTimes = -1;
    private static string _timesTitle, _machineTitle;
    private static MachineProgram _titleProgram;

    private static string MachineTitle()
    {
        if (_machineTitle == null || _titleProgram != Game.Program)
        {
            _titleProgram = Game.Program;
            _machineTitle = $"Ball machine: {_titleProgram}";
        }
        return _machineTitle;
    }

    private static string TimesTitle()
    {
        int buzz = Ms(TennisNumbers.BuzzDelay), sound = Ms(TennisNumbers.SoundDelay), bat = Ms(TennisNumbers.BatAhead);
        int all = (buzz * 1000 + sound + 500) * 1000 + bat;
        if (all != _titleTimes)
        {
            _titleTimes = all;
            _timesTitle = $"Buzz {buzz}, sound {sound}, bat ahead {bat}, in thousandths of a second";
        }
        return _timesTitle;
    }

    private static int Ms(double seconds) => (int)System.Math.Round(seconds * 1000);

    // ---------- Buttons ----------

    private static void Press(PanelButton button, PageKind page, double now)
    {
        if (Buttons.Press(button, now))
        {
            return;
        }
        if (TableEyes.Press(button, out string said, out bool isRefused))
        {
            if (isRefused)
            {
                PlayingHand.Refused(IsPanelOnLeft ? 0 : 1); // The hand on the panel's side is the one that presses it.
            }
            Say(said);
            return;
        }
        switch (button)
        {
            case PanelButton.AllFree:
                _hasSeenCard = true;
                Records.IsDirty |= Book.KeepBest(Card, 1);
                break;
            case PanelButton.Friendly:
                PlayRobot(GameKind.Computer, RobotLevel.Friendly);
                break;
            case PanelButton.Club:
                PlayRobot(GameKind.Computer, RobotLevel.Club);
                break;
            case PanelButton.Strong:
                PlayRobot(GameKind.Computer, RobotLevel.Strong);
                break;
            case PanelButton.Machine:
                PlayMachine(Game.Kind == GameKind.Machine ? (MachineProgram)(((int)Game.Program + 1) % 4) : MachineProgram.Easy);
                break;
            case PanelButton.PlayForPoints:
                Talk.Offer(Rules, 0, Side.None, now);
                break;
            case PanelButton.IServe:
            case PanelButton.IReceive:
            case PanelButton.OtherEnd:
                MatchRules rules = Rules;
                Side end = Talk.Choose(TennisPages.LotFor(button), ref rules);
                Talk.Offer(rules, 0, end, now);
                break;
            case PanelButton.GoOn when TryKept(out KeptMatch kept):
                Talk.Offer(kept.Rules, kept.Id, kept.EndOf(MyName), now);
                break;
            case PanelButton.Again:
                PlayAgain(now);
                break;
            case PanelButton.StandHere:
                TennisStand.FaceHead();
                break;
            case PanelButton.GameMenu:
                TennisStand.OpenMenu();
                break;
            case PanelButton.Leave:
                Leave(null);
                break;
            case PanelButton.Back:
                GoBack(page);
                break;
            case PanelButton.Surroundings:
                HallRoom.Next();
                break;
            case PanelButton.LeftHand:
            case PanelButton.RightHand:
                ChangeHands(now, "with the button");
                break;
            case PanelButton.Pool:
                if (HallGames.Want(HallKind.Pool) && HallGames.CanFriendCome) // Otherwise the board says already why not.
                {
                    Say(_hasToAgree);
                }
                break;
            default:
                Adjust(button);
                break;
        }
    }

    private static void PlayAgain(double now)
    {
        if (Game.Kind == GameKind.Machine)
        {
            PlayMachine(Game.Program);
        }
        else if (Game.Kind == GameKind.Computer)
        {
            PutMatchAway();
            PlayRobot(GameKind.Computer, Game.Level);
        }
        else
        {
            // The result is written when the next match begins. Until then the friend can say no and correct the last point.
            Talk.Offer(TennisTalk.RulesAgain(Game.Match.Truth.Rules, _rulesThen, Rules), 0, Side.None, now);
        }
    }

    private static void GoBack(PageKind page)
    {
        switch (page)
        {
            case PageKind.LookAhead:
                TennisStand.StopTurning();
                break;
            case PageKind.Computer:
            case PageKind.Over:
            case PageKind.Machine:
                PutMatchAway();
                KnockUp();
                break;
            case PageKind.Times:
            case PageKind.TimesMore:
                KeepFit();
                break;
        }
    }
}
