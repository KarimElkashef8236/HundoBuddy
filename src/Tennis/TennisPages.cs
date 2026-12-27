using System;

namespace HundoBuddy.Tennis;

/// <summary>What is played at the table right now.</summary>
internal enum GameKind : byte { None, KnockUp, Computer, Machine, WarmUp, Points }

/// <summary>What the panel beside you shows.</summary>
internal enum PageKind : byte
{
    None, AllFree, Cut, FixAsked, Asked, Sits, Times, TimesMore, FixWaits, WrongCall, LookAhead, StandHere, OfferWaits, Break, BreakWaits, Over,
    Points, Computer, Machine, WarmUp, WarmUpMore, Alone, AloneMore, Lot,
}

/// <summary>All that decides which page it is and which buttons are on it.</summary>
internal struct PageFacts
{
    public GameKind Game;
    public Phase Phase;

    /// <summary>The page you opened yourself: Sits, Times, TimesMore, WrongCall, WarmUpMore, AloneMore, Lot, or None.</summary>
    public PageKind Opened;

    public bool HasSeenCard;       // "Is the room free?", once ever.
    public bool IsCut;             // Nothing has come from the friend for a long time.
    public bool IsTurning;         // "Stand here" was pressed and waits for the trigger.
    public bool IsFar;             // The head is far outside the place for the player.
    public bool IsWindowOpen;      // The game's menu, or another window of it.
    public bool DoesFriendOffer, IsMyOfferOpen, HasKept;
    public bool CanFix;            // The last rally can still be corrected, see WrongCall.
    public bool DoesFriendFix, IsMyFixOpen; // The match has this question open. Nobody can serve before it is closed.
    public bool HaveSaidReady;     // In this break.
    public bool IsMyLot;           // The friend asks for a match, and I won the lot for it.
    public bool IsPen;             // The bat is held like a pen.
}

/// <summary>
/// Which page the panel shows, with which buttons, and who may do what when. Pure decisions, in one place, because each
/// of them was a way to get stuck: a question that hides the way out, one that the match waits for and nobody can see, a
/// serve that comes while the other one reads.
///
/// Every page that can stay has "Leave" on it, or a way back to one that has. No page has more than six buttons, which is
/// what fits, and the two for the height of the table always share a row.
/// </summary>
internal static class TennisPages
{
    internal const int Most = 6;

    private static readonly PanelButton[] None = { };
    private static readonly PanelButton[] AllFree = { PanelButton.AllFree, PanelButton.Leave };
    private static readonly PanelButton[] Cut = { PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] Asked = { PanelButton.Yes, PanelButton.NotYet };
    private static readonly PanelButton[] AskedLot = { PanelButton.IServe, PanelButton.IReceive, PanelButton.OtherEnd, PanelButton.NotYet };
    private static readonly PanelButton[] LotWon =
        { PanelButton.IServe, PanelButton.IReceive, PanelButton.OtherEnd, PanelButton.Back, PanelButton.Leave };
    private static readonly PanelButton[] Sits =
        { PanelButton.Keep, PanelButton.Undo, PanelButton.Reset, PanelButton.PenGrip, PanelButton.NextPage, PanelButton.Leave };
    private static readonly PanelButton[] SitsPen =
        { PanelButton.Keep, PanelButton.Undo, PanelButton.Reset, PanelButton.FistGrip, PanelButton.NextPage, PanelButton.Leave };
    private static readonly PanelButton[] Times =
    {
        PanelButton.BuzzEarlier, PanelButton.BuzzLater, PanelButton.SoundEarlier, PanelButton.SoundLater, PanelButton.NextPage, PanelButton.Back,
    };
    private static readonly PanelButton[] TimesMore = { PanelButton.BatLess, PanelButton.BatMore, PanelButton.Back };
    private static readonly PanelButton[] Waits = { PanelButton.Back, PanelButton.Leave };
    private static readonly PanelButton[] WrongCall = { PanelButton.PlayAgain, PanelButton.MyPoint, PanelButton.FriendsPoint, PanelButton.Back };
    private static readonly PanelButton[] LookAhead = { PanelButton.Back, PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] StandHere = { PanelButton.StandHere, PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] Break = { PanelButton.Ready, PanelButton.StandHere, PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] BreakFix =
        { PanelButton.Ready, PanelButton.WrongCall, PanelButton.StandHere, PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] BreakWaits = { PanelButton.StandHere, PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] Over = { PanelButton.Again, PanelButton.WarmUp, PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] OverFix =
        { PanelButton.Again, PanelButton.WrongCall, PanelButton.WarmUp, PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] OverAlone = { PanelButton.Again, PanelButton.Back, PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] OverAloneFix =
        { PanelButton.Again, PanelButton.WrongCall, PanelButton.Back, PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] Points = { PanelButton.TimeOut, PanelButton.SitsWrong, PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] PointsFix =
        { PanelButton.TimeOut, PanelButton.WrongCall, PanelButton.SitsWrong, PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] Computer =
        { PanelButton.TimeOut, PanelButton.SitsWrong, PanelButton.Back, PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] ComputerFix =
        { PanelButton.TimeOut, PanelButton.WrongCall, PanelButton.SitsWrong, PanelButton.Back, PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] Machine =
        { PanelButton.Machine, PanelButton.Again, PanelButton.SitsWrong, PanelButton.Back, PanelButton.GameMenu, PanelButton.Leave };
    private static readonly PanelButton[] WarmUp =
        { PanelButton.PlayForPoints, PanelButton.SitsWrong, PanelButton.Lower, PanelButton.Higher, PanelButton.NextPage, PanelButton.Leave };
    private static readonly PanelButton[] WarmUpKept =
        { PanelButton.PlayForPoints, PanelButton.GoOn, PanelButton.Lower, PanelButton.Higher, PanelButton.NextPage, PanelButton.Leave };
    private static readonly PanelButton[] WarmUpMore = { PanelButton.StandHere, PanelButton.SitsWrong, PanelButton.GameMenu, PanelButton.NextPage };
    private static readonly PanelButton[] Alone =
        { PanelButton.Friendly, PanelButton.Club, PanelButton.Strong, PanelButton.Machine, PanelButton.NextPage, PanelButton.Leave };
    private static readonly PanelButton[] AloneMore =
        { PanelButton.Lower, PanelButton.Higher, PanelButton.SitsWrong, PanelButton.StandHere, PanelButton.GameMenu, PanelButton.NextPage };

    /// <summary>The page for these facts. What needs an answer comes before what you opened yourself.</summary>
    public static PageKind Choose(in PageFacts f)
    {
        if (!f.HasSeenCard)
        {
            return PageKind.AllFree;
        }
        if (f.IsCut)
        {
            return PageKind.Cut;
        }
        if (f.DoesFriendFix)
        {
            return PageKind.FixAsked;
        }
        if (f.DoesFriendOffer)
        {
            return PageKind.Asked;
        }
        if (f.Opened is PageKind.Sits or PageKind.Times or PageKind.TimesMore)
        {
            return f.Opened;
        }
        if (f.IsMyFixOpen)
        {
            return PageKind.FixWaits;
        }
        if (f.Opened == PageKind.WrongCall && f.CanFix)
        {
            return PageKind.WrongCall;
        }
        if (f.IsTurning)
        {
            return PageKind.LookAhead;
        }
        if (f.IsFar)
        {
            return PageKind.StandHere;
        }
        if (f.IsMyOfferOpen)
        {
            return PageKind.OfferWaits;
        }
        if (IsBreak(f.Phase) && f.Game != GameKind.Machine)
        {
            return f.HaveSaidReady ? PageKind.BreakWaits : PageKind.Break;
        }
        if (f.Phase == Phase.Over && f.Game is GameKind.Points or GameKind.Computer)
        {
            return PageKind.Over;
        }
        return f.Game switch
        {
            GameKind.Points => PageKind.Points,
            GameKind.Computer => PageKind.Computer,
            GameKind.Machine => PageKind.Machine,
            GameKind.WarmUp => f.Opened is PageKind.WarmUpMore or PageKind.Lot ? f.Opened : PageKind.WarmUp,
            _ => f.Opened == PageKind.AloneMore ? PageKind.AloneMore : PageKind.Alone,
        };
    }

    /// <summary>Always the same arrays, so nothing is made anew.</summary>
    public static PanelButton[] Buttons(PageKind page, in PageFacts f)
    {
        bool isAlone = f.Game == GameKind.Computer;
        return page switch
        {
            PageKind.AllFree => AllFree,
            PageKind.Cut => Cut,
            PageKind.Asked when f.IsMyLot => AskedLot,
            PageKind.FixAsked or PageKind.Asked => Asked,
            PageKind.Lot => LotWon,
            PageKind.Sits => f.IsPen ? SitsPen : Sits,
            PageKind.Times => Times,
            PageKind.TimesMore => TimesMore,
            PageKind.FixWaits or PageKind.OfferWaits => Waits,
            PageKind.WrongCall => WrongCall,
            PageKind.LookAhead => LookAhead,
            PageKind.StandHere => StandHere,
            PageKind.Break => f.CanFix ? BreakFix : Break,
            PageKind.BreakWaits => BreakWaits,
            PageKind.Over => isAlone ? f.CanFix ? OverAloneFix : OverAlone : f.CanFix ? OverFix : Over,
            PageKind.Points => f.CanFix ? PointsFix : Points,
            PageKind.Computer => f.CanFix ? ComputerFix : Computer,
            PageKind.Machine => Machine,
            PageKind.WarmUp => f.HasKept ? WarmUpKept : WarmUp,
            PageKind.WarmUpMore => WarmUpMore,
            PageKind.Alone => Alone,
            PageKind.AloneMore => AloneMore,
            _ => None,
        };
    }

    /// <summary>Whether this button means something right now. The panel may still show the page of a moment ago.</summary>
    public static bool Has(PanelButton[] buttons, PanelButton button) => button != PanelButton.None && Array.IndexOf(buttons, button) >= 0;

    /// <summary>The ball is in play or in the air. The panel is dead then, or a wide swing would press something.</summary>
    public static bool IsRally(Phase phase) => phase is Phase.Toss or Phase.Served or Phase.Cross or Phase.In or Phase.Fly;

    /// <summary>Nothing goes on until both have said that they are ready.</summary>
    public static bool IsBreak(Phase phase) => phase is Phase.Interval or Phase.Ends or Phase.Paused;

    /// <summary>
    /// My sign that a serve may come. The other one can't serve without it, so nobody loses a point while reading.
    /// </summary>
    public static bool IsReady(PageKind page, in PageFacts f) =>
        !f.IsWindowOpen && page is not (PageKind.None or PageKind.AllFree or PageKind.Cut or PageKind.FixAsked or PageKind.Sits or PageKind.Times
            or PageKind.TimesMore or PageKind.FixWaits or PageKind.WrongCall or PageKind.LookAhead or PageKind.StandHere
            or PageKind.Break);

    /// <summary>What the page you opened becomes when it doesn't fit any more.</summary>
    public static PageKind StillOpened(in PageFacts f) => f.Opened switch
    {
        PageKind.WrongCall when !f.CanFix || f.DoesFriendFix => PageKind.None, // The friend's answer or question comes first.
        PageKind.WarmUpMore or PageKind.Lot when f.Game != GameKind.WarmUp => PageKind.None,
        PageKind.AloneMore when f.Game != GameKind.KnockUp => PageKind.None,
        _ => f.Opened,
    };

    /// <summary>Where the arrow leads.</summary>
    public static PageKind Next(PageKind page) => page switch
    {
        PageKind.Sits => PageKind.Times,
        PageKind.Times => PageKind.TimesMore,
        PageKind.WarmUp => PageKind.WarmUpMore,
        PageKind.Alone => PageKind.AloneMore,
        _ => PageKind.None,
    };

    /// <summary>Whose point it shall be, for one of the three buttons of "Wrong call?".</summary>
    public static FixTo FixFor(PanelButton button, Side me) => button switch
    {
        PanelButton.MyPoint => me == Side.A ? FixTo.A : FixTo.B,
        PanelButton.FriendsPoint => me == Side.A ? FixTo.B : FixTo.A,
        _ => FixTo.Let,
    };

    /// <summary>What the winner of the lot wants, for one of the three buttons.</summary>
    public static Lot LotFor(PanelButton button) => button switch
    {
        PanelButton.IServe => Lot.Serve,
        PanelButton.IReceive => Lot.Receive,
        PanelButton.OtherEnd => Lot.OtherEnd,
        _ => Lot.None,
    };

    /// <summary>Whose point it would be then. None: it is played again.</summary>
    public static Side WinnerOf(FixTo fix) => fix == FixTo.A ? Side.A : fix == FixTo.B ? Side.B : Side.None;
}
