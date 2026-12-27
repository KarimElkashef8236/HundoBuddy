using System;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // The game has one, too.

/// <summary>What the panel offers in every situation that there is, all of them tried out.</summary>
internal static class PagesTests
{
    private static readonly PageKind[] Opened =
        { PageKind.None, PageKind.Sits, PageKind.Times, PageKind.TimesMore, PageKind.WrongCall, PageKind.WarmUpMore, PageKind.AloneMore, PageKind.Lot };

    public static void Run()
    {
        int seen = 0, tooMany = 0, noButtons = 0, stuck = 0, split = 0, hidden = 0, notReady = 0;
        string first = "";
        void Wrong(ref int count, in PageFacts f, PageKind page, string what)
        {
            if (count++ == 0)
            {
                first += $" {what}: {page} for {f.Game}, {f.Phase}, opened {f.Opened}.";
            }
        }
        foreach (PageFacts facts in All())
        {
            PageFacts f = facts;
            f.Opened = TennisPages.StillOpened(f);
            PageKind page = TennisPages.Choose(f);
            PanelButton[] buttons = TennisPages.Buttons(page, f);
            seen++;
            if (buttons.Length > TennisPages.Most)
            {
                Wrong(ref tooMany, f, page, "too many");
            }
            if (buttons.Length == 0)
            {
                Wrong(ref noButtons, f, page, "nothing");
            }
            if (!CanGetOut(f))
            {
                Wrong(ref stuck, f, page, "no way out");
            }
            int lower = Array.IndexOf(buttons, PanelButton.Lower);
            if (lower >= 0 && (lower % 2 != 0 || lower + 1 >= buttons.Length || buttons[lower + 1] != PanelButton.Higher))
            {
                Wrong(ref split, f, page, "split");
            }
            if ((f.DoesFriendOffer && !f.DoesFriendFix && !f.IsCut && f.HasSeenCard) != (page == PageKind.Asked)
                || (f.DoesFriendFix && !f.IsCut && f.HasSeenCard) != (page == PageKind.FixAsked))
            {
                Wrong(ref hidden, f, page, "a question nobody sees");
            }
            // Whoever reads, asks or is away must not be served at. And whoever just plays must be ready by himself.
            bool isReady = TennisPages.IsReady(page, f);
            bool isBusy = f.IsWindowOpen || f.IsCut || f.IsTurning || f.IsFar || f.Opened is PageKind.Sits or PageKind.Times or PageKind.TimesMore
                || f.DoesFriendFix || f.IsMyFixOpen || (f.CanFix && f.Opened == PageKind.WrongCall);
            bool isIdle = f.HasSeenCard && !isBusy && !TennisPages.IsBreak(f.Phase);
            if ((isBusy && isReady && page != PageKind.Asked) || (isIdle && !isReady))
            {
                Wrong(ref notReady, f, page, isReady ? "ready while busy" : "never ready");
            }
        }
        Check("tennis pages: never more buttons than fit", tooMany == 0, $"{seen} situations.{first}");
        Check("tennis pages: something to press everywhere", noButtons == 0, first);
        Check("tennis pages: from every page it is three presses at most to Leave", stuck == 0, first);
        Check("tennis pages: lower and higher stand beside each other", split == 0, first);
        Check("tennis pages: a friend's question is seen", hidden == 0, first);
        Check("tennis pages: nobody is served at while busy, and nobody else has to say that they are ready", notReady == 0, first);
        CheckFix();
    }

    private static System.Collections.Generic.IEnumerable<PageFacts> All()
    {
        foreach (GameKind game in new[] { GameKind.KnockUp, GameKind.Computer, GameKind.Machine, GameKind.WarmUp, GameKind.Points })
        {
            foreach (Phase phase in Enum.GetValues(typeof(Phase)))
            {
                foreach (PageKind opened in Opened)
                {
                    for (int bits = 0; bits < 2048; bits++)
                    {
                        bool isWithFriend = game is GameKind.WarmUp or GameKind.Points;
                        var f = new PageFacts
                        {
                            Game = game, Phase = phase, Opened = opened, HasSeenCard = (bits & 1) == 0, IsCut = (bits & 2) != 0, IsFar = (bits & 4) != 0,
                            IsWindowOpen = (bits & 8) != 0, DoesFriendOffer = (bits & 16) != 0, IsMyOfferOpen = (bits & 32) != 0, HasKept = (bits & 64) != 0,
                            CanFix = (bits & 128) != 0, DoesFriendFix = (bits & 256) != 0, IsMyFixOpen = (bits & 512) != 0,
                            IsTurning = (bits & 1024) != 0,
                        };
                        f.HaveSaidReady = f.IsMyLot = f.IsPen = f.IsWindowOpen; // Any mixture will do.
                        bool isPossible = (isWithFriend || !(f.IsCut || f.DoesFriendOffer || f.IsMyOfferOpen || f.HasKept || f.DoesFriendFix))
                            && !(f.DoesFriendOffer && f.IsMyOfferOpen) && (!f.CanFix || (game is GameKind.Computer or GameKind.Points && !TennisPages.IsRally(phase)));
                        if (isPossible)
                        {
                            yield return f;
                        }
                    }
                }
            }
        }
    }

    /// <summary>Presses what leads away: "Leave" if it is there, or else the ways back.</summary>
    private static bool CanGetOut(PageFacts f)
    {
        for (int press = 0; press < 4; press++)
        {
            f.Opened = TennisPages.StillOpened(f);
            PageKind page = TennisPages.Choose(f);
            PanelButton[] buttons = TennisPages.Buttons(page, f);
            if (TennisPages.Has(buttons, PanelButton.Leave))
            {
                return true;
            }
            if (page == PageKind.FixAsked)
            {
                f.DoesFriendFix = false;
            }
            else if (page == PageKind.Asked)
            {
                f.DoesFriendOffer = false;
            }
            else if (page is PageKind.Times or PageKind.TimesMore && TennisPages.Has(buttons, PanelButton.Back))
            {
                f.Opened = PageKind.Sits;
            }
            else if (TennisPages.Has(buttons, PanelButton.Back))
            {
                f.Opened = PageKind.None;
            }
            else if (TennisPages.Has(buttons, PanelButton.NextPage))
            {
                f.Opened = TennisPages.Next(page);
            }
            else
            {
                return false;
            }
        }
        return false;
    }

    private static void CheckFix()
    {
        Check("tennis pages: my point is mine at either end", TennisPages.FixFor(PanelButton.MyPoint, Side.A) == FixTo.A
            && TennisPages.FixFor(PanelButton.MyPoint, Side.B) == FixTo.B && TennisPages.FixFor(PanelButton.FriendsPoint, Side.A) == FixTo.B
            && TennisPages.FixFor(PanelButton.PlayAgain, Side.B) == FixTo.Let);
    }
}
