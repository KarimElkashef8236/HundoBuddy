using System;

namespace HundoBuddy.Tennis;

/// <summary>What the panel has to know that only the game itself can say.</summary>
internal struct AroundPanel
{
    public bool HasSeenCard, HasKept;    // See PageFacts.
    public bool IsTurning, IsFar, IsWindowOpen;
    public bool IsReached;               // A finger is on its way to a button.
    public bool IsAsked;                 // Somebody who looks on or stands at the pool wants an answer.
    public bool IsPen;                   // The bat is held like a pen.
}

/// <summary>
/// Which page the panel shows right now, and what a press on it does, as far as no game object is needed for that. The
/// conductor (TableTennis) draws it and does the rest.
///
/// It is on its own so that a test can press anything at any moment, in a real match with a friend: whatever leads into a
/// dead end there would do so for the players as well. No game objects.
/// </summary>
internal sealed class TennisButtons
{
    private readonly TennisGame _game;
    private readonly TennisTalk _talk;
    private readonly Action<string> _say;
    private static double _reachFor = 3, _answersIn = 10; // Seconds.
    private bool _isWindowOpen;
    private double _reachedAt = double.NaN, _askedAt = double.NaN;

    /// <param name="say">A line for the board.</param>
    public TennisButtons(TennisGame game, TennisTalk talk, Action<string> say)
    {
        _game = game;
        _talk = talk;
        _say = say;
    }

    /// <summary>The page you opened yourself, or None.</summary>
    public PageKind Opened { get; private set; }

    public PageKind Page { get; private set; }

    public PanelButton[] Buttons { get; private set; } = { };

    /// <summary>
    /// In a rally the panel is dark and dead, or a wide swing would press something. But when the line dies in the middle of
    /// one, that rally never ends, and then it has to show the way out.
    /// </summary>
    public bool IsDim => TennisPages.IsRally(_game.Phase) && !_game.IsTryingOut && Page != PageKind.Cut;

    public void Open(PageKind page) => Opened = page;

    /// <summary>A new game: no page is open any more.</summary>
    public void Clear()
    {
        Opened = Page = PageKind.None;
        Buttons = new PanelButton[0];
    }

    /// <summary>Every frame. Chooses the page, and says with it whether a serve may come.</summary>
    public void See(in AroundPanel around, double now)
    {
        bool isMatchOn = _game.Kind == GameKind.Points && !_game.Match.Truth.Score.IsOver;
        if (isMatchOn && _talk.IsMyOfferOpen)
        {
            // "Play again", and then the last point was corrected. A yes would end the match that goes on now.
            _talk.Answer(false, now);
        }
        _isWindowOpen = around.IsWindowOpen;
        var facts = new PageFacts
        {
            Game = _game.Kind,
            Phase = _game.Phase,
            Opened = Opened,
            HasSeenCard = around.HasSeenCard,
            IsCut = _game.Picture.IsCut,
            IsTurning = around.IsTurning,
            IsFar = around.IsFar,
            IsWindowOpen = around.IsWindowOpen,
            DoesFriendOffer = _talk.DoesFriendOffer && !isMatchOn,
            IsMyOfferOpen = _talk.IsMyOfferOpen,
            HasKept = _game.Kind == GameKind.WarmUp && around.HasKept,
            CanFix = _game.WrongCall.CanChange,
            DoesFriendFix = _game.WrongCall.IsTheirs,
            IsMyFixOpen = _game.WrongCall.IsMine,
            HaveSaidReady = _game.HasSaidReady,
            IsMyLot = _talk.IsMyLot,
            IsPen = around.IsPen,
        };
        Opened = facts.Opened = TennisPages.StillOpened(facts);
        Page = TennisPages.Choose(facts);
        Buttons = TennisPages.Buttons(Page, facts);
        bool isWaiting = IsReaching(around.IsReached, now) | IsAnswering(around.IsAsked, now);
        _game.IsReady = TennisPages.IsReady(Page, facts) && !isWaiting;
    }

    /// <summary>
    /// A question can only be read between two rallies, and the computer would serve again a second later. So it waits once
    /// for an answer. Whoever gives none wants to go on, and is only asked, but not held up any more.
    /// </summary>
    private bool IsAnswering(bool isAsked, double now)
    {
        if (!isAsked)
        {
            _askedAt = double.NaN;
            return false;
        }
        if (double.IsNaN(_askedAt) && _game.IsBallDead)
        {
            _askedAt = now;
        }
        return now - _askedAt < _answersIn; // Not in the middle of a rally: false as long as nobody has seen it.
    }

    /// <summary>
    /// "Wrong call?" is only there until the next serve, and a quick friend would serve while you still reach for it. A hand
    /// that stays there for longer only hangs there, and doesn't hold up the match.
    /// </summary>
    private bool IsReaching(bool isReached, double now)
    {
        if (!isReached)
        {
            _reachedAt = double.NaN;
            return false;
        }
        _reachedAt = double.IsNaN(_reachedAt) ? now : _reachedAt;
        return now - _reachedAt < _reachFor;
    }

    /// <summary>
    /// Whether a finger on this button counts. Not while the game's menu is open, but the page about a lost connection comes
    /// up together with a window of the game.
    /// </summary>
    public bool CanPress(PanelButton button) =>
        !IsDim && (!_isWindowOpen || Page == PageKind.Cut) && (IsBelow(button) || TennisPages.Has(Buttons, button));

    /// <summary>
    /// What stands on the strips below every page. They aren't its buttons: which room you see around you, how high the table
    /// is and which hand has the bat have nothing to do with any page.
    /// </summary>
    private bool IsBelow(PanelButton button) => button is PanelButton.Surroundings or PanelButton.Lower or PanelButton.Higher or PanelButton.Sitting
        or PanelButton.Standing or PanelButton.LeftHand or PanelButton.RightHand || (button == PanelButton.Pool && MayPlayPool);

    /// <summary>Nothing is lost by going over to the other game now: you play alone, both of you warm up, or a match has just ended.</summary>
    public bool MayPlayPool => Page is PageKind.Alone or PageKind.AloneMore or PageKind.WarmUp or PageKind.WarmUpMore or PageKind.Over;

    /// <returns>False when there is something left to do for whoever has the things in the game.</returns>
    public bool Press(PanelButton button, double now)
    {
        switch (button)
        {
            case PanelButton.WarmUp:
                _talk.Offer(new MatchRules { Mode = PlayMode.Free, BestOf = 1 }, 0, Side.None, now);
                return true;
            case PanelButton.Yes:
            case PanelButton.NotYet:
                Answer(button == PanelButton.Yes, now);
                return true;
            case PanelButton.PlayForPoints when _talk.HasWonLot():
                Opened = PageKind.Lot; // Then the offer already says what I chose.
                return true;
            case PanelButton.IServe:
            case PanelButton.IReceive:
            case PanelButton.OtherEnd:
                if (Page == PageKind.Asked)
                {
                    _talk.Answer(true, now, TennisPages.LotFor(button));
                    return true;
                }
                Opened = PageKind.None;
                return false;
            case PanelButton.TimeOut:
                _game.Want(TennisPause.TimeOut, true);
                return true;
            case PanelButton.Ready:
                _game.SayReady();
                return true;
            case PanelButton.WrongCall:
                Opened = PageKind.WrongCall;
                return true;
            case PanelButton.SitsWrong:
                Opened = PageKind.Sits;
                return true;
            case PanelButton.PlayAgain:
            case PanelButton.MyPoint:
            case PanelButton.FriendsPoint:
                Opened = PageKind.None;
                if (!_game.TryAskFix(TennisPages.FixFor(button, _game.Me)))
                {
                    _say("It was called like that");
                }
                return true;
            case PanelButton.NextPage:
                Opened = TennisPages.Next(Page);
                return true;
            case PanelButton.Back:
                return GoBack(now);
            default:
                return false;
        }
    }

    private void Answer(bool isYes, double now)
    {
        if (Page == PageKind.FixAsked)
        {
            _game.AnswerFix(isYes);
        }
        else
        {
            _talk.Answer(isYes, now);
        }
    }

    private bool GoBack(double now)
    {
        switch (Page)
        {
            case PageKind.FixWaits:
                _game.TakeFixBack();
                return true;
            case PageKind.OfferWaits:
                _talk.Answer(false, now);
                return true;
            case PageKind.LookAhead:
            case PageKind.Computer:
            case PageKind.Over:
            case PageKind.Machine:
                return false;
            case PageKind.Times:
            case PageKind.TimesMore:
                Opened = PageKind.Sits;
                return false; // What was set there has to be kept.
            default:
                Opened = PageKind.None;
                return true;
        }
    }
}
