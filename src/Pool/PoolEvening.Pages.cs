using System;
using System.Collections.Generic;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>What the pages have to know of the place and the player.</summary>
internal struct PoolAround
{
    public bool HasSeenDanger, HasRoomBelow, HasLowerButtons, IsTight;
    public byte Room;
    public CueKind Cue;
    public HandMagnet Magnet;
}

// What the panel offers, what its buttons do, and what is on the board.
internal sealed partial class PoolEvening
{
    private const string Computer = "Computer";

    private static readonly byte[] Nothing = { };

    private readonly List<byte> _said = new(8); // The referee's words about the last shot, until they were read.
    private readonly TableSize?[] _tables = new TableSize?[(int)PoolGame.Practice + 1]; // What somebody chose for each game this evening.
    private Side _striker;
    private double _saidUntil = double.NegativeInfinity;
    private PoolRules _rules, _wanted; // Of the game that was played last, and of the one that is being put together.
    private PoolLevel _level = PoolLevel.Normal;
    private byte _reds = 6;
    private bool _isWithFriend;
    private PoolPage _opened;
    private PoolPageFacts _facts;
    private PoolTalkNews _offer;

    /// <summary>The computer's skill, or null when it doesn't play.</summary>
    public PoolLevel? Level => _now?.Robot?.Level;

    /// <summary>Whose balls lie there while nobody plays a game.</summary>
    public PoolGame LastGame => _rules.Game;

    // ---------- Rules ----------

    /// <summary>A game as the settings and the last choices of this evening want it.</summary>
    internal PoolRules RulesFor(PoolGame game)
    {
        PoolRules rules = PoolRules.Usual(game, Wants.Length);
        rules.Table = _tables[(int)game] ?? rules.Table;
        rules.Reds = _reds;
        rules.Cloth = game == PoolGame.Snooker && Wants.Cloth == ClothSpeed.Normal ? ClothSpeed.Fast : Wants.Cloth; // Its cloth is a finer one.
        rules.Calls = Wants.IsCalled ? CallRule.Obvious : CallRule.Off;
        rules.IsStrict = Wants.IsStrict;
        return rules;
    }

    private void Remember(in PoolRules rules)
    {
        if (rules.Game == PoolGame.Practice)
        {
            return; // Whose balls these are is known by whoever racked them.
        }
        _rules = rules;
        _tables[(int)rules.Game] = rules.Table;
        _reds = rules.Reds;
    }

    // ---------- Pages ----------

    /// <summary>Which page is shown, with its facts for the title and the buttons.</summary>
    public PoolPage Page(in PoolAround around, out PoolPageFacts facts)
    {
        PoolMatch match = _now.Match;
        PoolSituation now = match.Now;
        _facts = new PoolPageFacts
        {
            Now = now, Moment = match.Moment, Opened = _opened, HasSeenDanger = around.HasSeenDanger, IsPlaying = !_now.IsPractice,
            IsMyTurn = now.Turn == match.Me, HasFriend = Talk.HasOpponent, DoesFriendOffer = Talk.DoesFriendOffer,
            IsMyOfferOpen = Talk.IsMyOfferOpen && !_isAskedByItself, MayFix = match.MayFix, IsPractice = _now.IsPractice && !_now.IsKnockUp,
            CanUndo = match.CanUndo, CanRedo = match.CanRedo, HasShot = match.HasShot, IsCut = IsCut && !IsQuestionOpen,
            IsFriendAlone = IsFriendAlone, OpenWish = match.OpenWish,
            IsMyWish = match.Asker == match.Me, MaySwitch = Talk.HasOpponent, LastGame = _rules.Game, HasKept = HasKept, Wanted = _wanted,
            Offered = _offer.Rules.Game, OfferedHall = _offer.To, AskedFix = match.OpenFix, Room = around.Room,
            HasRoomBelow = around.HasRoomBelow, IsTight = around.IsTight, HasLowerButtons = around.HasLowerButtons,
            HasNoTennis = HasNoTennis, Cue = around.Cue, Magnet = around.Magnet,
        };
        facts = _facts;
        return PoolPages.Choose(_facts);
    }

    private void Turn(PoolPage page) => _opened = page;

    private void ClosePages() => _opened = PoolPage.Danger;

    /// <summary>A button of the page that was shown last.</summary>
    /// <returns>False when it is about the place, the view or the settings: those are the conductor's.</returns>
    public bool Press(PanelButton button, double now)
    {
        _time = now;
        PoolPage page = PoolPages.Choose(_facts);
        if (PoolPages.TryOpen(button, page, _facts, out PoolPage opened))
        {
            if (PoolPages.TryGame(button, out PoolGame game))
            {
                _wanted = RulesFor(game);
            }
            Turn(opened);
            return true;
        }
        PoolMatch match = _now.Match;
        Side me = match.Me;
        switch (button)
        {
            case PanelButton.Yes:
            case PanelButton.NotYet:
                bool isYes = button == PanelButton.Yes;
                if (Talk.DoesFriendOffer)
                {
                    Talk.Answer(isYes, now);
                }
                else
                {
                    match.Do(me, isYes ? PoolWish.Yes : PoolWish.No);
                }
                return true;
            case PanelButton.GoOn:
                GoOn();
                return true;
        }
        switch ((PoolButton)button)
        {
            case PoolButton.WithFriend:
                Against(isFriend: true, _level);
                break;
            case PoolButton.Easy:
                Against(isFriend: false, PoolLevel.Easy);
                break;
            case PoolButton.Normal:
                Against(isFriend: false, PoolLevel.Normal);
                break;
            case PoolButton.Hard:
                Against(isFriend: false, PoolLevel.Hard);
                break;
            case PoolButton.Reds6:
                _wanted.Reds = 6;
                break;
            case PoolButton.Reds10:
                _wanted.Reds = 10;
                break;
            case PoolButton.Reds15:
                _wanted.Reds = 15;
                break;
            case PoolButton.SmallTable:
                _wanted.Table = _wanted.Game == PoolGame.Snooker ? TableSize.Snooker9 : TableSize.Pool8;
                break;
            case PoolButton.LargeTable:
                _wanted.Table = _wanted.Game == PoolGame.Snooker ? TableSize.Snooker12 : TableSize.Pool9;
                break;
            case PoolButton.Start:
                Begin();
                break;
            case PoolButton.Practice:
                Practise(page);
                break;
            case PoolButton.Play:
                match.Do(me, PoolWish.Choose, PoolChoice.Play);
                break;
            case PoolButton.Again:
                match.Do(me, PoolWish.Choose, PoolChoice.Again);
                break;
            case PoolButton.Back:
                match.Do(me, PoolWish.Choose, PoolChoice.Back);
                break;
            case PoolButton.RackForMe:
                match.Do(me, PoolWish.Choose, PoolChoice.RackForMe);
                break;
            case PoolButton.RackForYou:
                match.Do(me, PoolWish.Choose, PoolChoice.RackForYou);
                break;
            case PoolButton.Anywhere:
                match.Do(me, PoolWish.Choose, PoolChoice.Anywhere);
                break;
            case PoolButton.PushOut when match.Do(me, PoolWish.PushOut):
                Say(match.IsPushOut ? "Push out: this shot may go anywhere" : "No push out");
                ClosePages();
                break;
            case PoolButton.Safety when match.Do(me, PoolWish.Safety):
                string other = _now.Robot != null ? "the computer" : PoolWords.Short(NameOf(Sides.Other(me)));
                Say(match.IsSafety ? "Safety: " + other + " plays next, whatever falls" : "No safety");
                ClosePages();
                break;
            case PoolButton.WasGood:
                Fix(match, PoolFix.WasGood);
                break;
            case PoolButton.WasFoul:
                Fix(match, PoolFix.WasFoul);
                break;
            case PoolButton.PlayAgain:
                Fix(match, PoolFix.PlayAgain);
                break;
            case PoolButton.Really:
                match.Do(me, PoolWish.GiveUp);
                ClosePages();
                break;
            case PoolButton.Stalemate:
                match.Do(me, PoolWish.AskStalemate);
                ClosePages();
                break;
            case PoolButton.NextRack:
                match.Do(me, PoolWish.NextRack);
                break;
            case PoolButton.OneMore:
                OneMore(match);
                break;
            case PoolButton.Undo:
                match.Do(me, PoolWish.AskTakeBack);
                break;
            case PoolButton.Redo:
                match.Do(me, PoolWish.Redo);
                break;
            case PoolButton.SameShot:
                match.Do(me, PoolWish.AskSameAgain);
                break;
            case PoolButton.NewRack:
                match.Do(me, PoolWish.Rack, rack: RackFor(match.Rules.Table));
                break;
            case PoolButton.Withdraw when Talk.IsMyOfferOpen:
                Talk.Answer(false, now);
                ForgetQuestion();
                break;
            case PoolButton.Withdraw:
                match.Do(me, PoolWish.Withdraw);
                break;
            case PoolButton.PlayAlone:
                PlayAlone();
                break;
            default:
                return false;
        }
        return true;
    }

    private void Fix(PoolMatch match, PoolFix fix)
    {
        match.Do(match.Me, PoolWish.AskFix, fix: fix);
        ClosePages();
    }

    private void Against(bool isFriend, PoolLevel level)
    {
        _isWithFriend = isFriend;
        _level = level;
        if (PoolPages.HasTablePage(_wanted.Game))
        {
            Turn(PoolPage.Table);
        }
        else
        {
            Begin();
        }
    }

    private void Begin()
    {
        ClosePages();
        Remember(_wanted);
        if (!_isWithFriend)
        {
            PlayRobot(_wanted, _level, Side.None);
        }
        else if (Talk.HasOpponent)
        {
            ForgetQuestion();
            Talk.Offer(_wanted, _time);
        }
    }

    /// <summary>On the first page: with the balls that are there. After choosing a game: with those of that game.</summary>
    private void Practise(PoolPage page)
    {
        if (page != PoolPage.Against)
        {
            _now.IsKnockUp = false;
            ClosePages();
            return;
        }
        Remember(_wanted);
        PutAway();
        Practise(_wanted.Game, isKnockUp: false);
        if (Talk.HasOpponent && !_waitsForWord) // Else our match waits for him, and that is what he is asked for.
        {
            Ask(_now, _time); // Nobody is left alone at a table.
            _isAskedByItself = true;
        }
    }

    private PoolGame RackFor(TableSize table) => TablePlan.Fits(_rules.Game, table) ? _rules.Game
        : TablePlan.Of(table).Balls == BallSet.Snooker ? PoolGame.Snooker : TablePlan.Of(table).Balls == BallSet.Blackball ? PoolGame.Blackball
        : PoolGame.EightBall;

    private void OneMore(PoolMatch match)
    {
        Side first = Sides.Other(match.Now.Breaker);
        if (_now.Robot != null)
        {
            PlayRobot(match.Rules, _now.Robot.Level, first);
        }
        else if (Talk.HasOpponent)
        {
            ForgetQuestion();
            Talk.Offer(match.Rules, first, 0, match.Me, _time);
        }
        else
        {
            KnockUp();
        }
    }

    private void GoOn()
    {
        if (!HasKept)
        {
            return;
        }
        if (_kept.Friend != null)
        {
            Ask(_kept, _time);
            return;
        }
        Table kept = _kept;
        PutAway();
        Play(kept);
    }

    /// <summary>The match waits for the friend, and I hit a few balls until then.</summary>
    private void PlayAlone()
    {
        PutAway();
        KnockUp();
        if (Talk.HasOpponent)
        {
            _waitsForWord = true; // He is still at the table as far as anybody knows. The line is dead, or his PC is.
            _asksAt = _time + _silentFor;
        }
    }

    // ---------- The board ----------

    /// <summary>What is on the board now. Both PCs make the same words out of the same match.</summary>
    public PoolWords.Lines Board(double shown, out PoolSituation now)
    {
        PoolMatch match = _now.Match;
        now = match.Now;
        if (_now.IsPractice)
        {
            return new PoolWords.Lines
            {
                Main = _now.IsKnockUp ? "Choose a game on the panel" : "Practice",
                Small = !_now.IsKnockUp ? "Your free hand can move every ball" : !Talk.HasOpponent || IsShared ? "Or just hit some balls"
                    : PoolWords.Short(FriendsName) + " has a game of their own", // Against the computer, say. That is why his balls aren't here.
            };
        }
        if (IsCut && !_now.IsOver) // Of a match that is over, who has won stays there.
        {
            string friend = PoolWords.Short(_now.Friend); // Somebody else may have the other cue by now.
            return new PoolWords.Lines
            {
                Main = IsFriendAlone ? friend + " plays on alone" : "Waiting for " + friend, Small = "The game goes on when he is back",
            };
        }
        return PoolWords.Say(now, shown < _saidUntil ? _said : Nothing, _striker, match.Rules, NameOf(Side.A), NameOf(Side.B));
    }

    public string NameOf(Side side) => _now == null || side == _now.Match.Me ? MyName
        : _now.Robot != null ? Computer : IsShared || _now.IsCut ? _now.Friend : "";

    /// <summary>Seconds for the clock on the board, or -1: how long somebody has been thinking, and the time of a speed pool rack.</summary>
    public int Clock
    {
        get
        {
            PoolMatch match = Match ?? Onlooker.Match;
            bool isSpeed = match.Rules.Game == PoolGame.Speed && match.Now.Phase == PoolPhase.Shot;
            bool isLong = match.Rules.Game != PoolGame.Practice && match.Now.Phase < PoolPhase.Over && match.Thinking >= 60;
            return isSpeed ? (int)match.Clock : isLong ? (int)match.Thinking : -1;
        }
    }
}
