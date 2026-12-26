using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.
using PlayMode = HundoBuddy.Tennis.PlayMode;

/// <summary>
/// Two PCs with everything that decides whether a match goes on between two rallies: the chain, the panel's pages, the
/// question about a wrong call, and the wishes for pauses. What one of them says arrives when the test lets it.
/// </summary>
internal sealed class QuestionTable
{
    /// <summary>One PC, as TableTennis and TennisGame put it together.</summary>
    internal sealed class Pc : IMatchState
    {
        public readonly Side Me;
        public readonly TennisChain Chain;
        public readonly ChainPlayer Player;
        public readonly WrongCall WrongCall = new();
        public readonly TennisWishes Wishes;
        public readonly Queue<Action<Pc>> Out = new(); // On its way to the other one, in order.
        public PageKind Opened, Page;
        public PanelButton[] Buttons = { };
        public bool IsReady, IsFriendReady, IsWindowOpen, IsAlarm;
        public int Refusals;

        public Pc(Side me, in MatchRules rules)
        {
            Me = me;
            Player = new ChainPlayer(rules, me, new Random((int)me));
            Chain = Player.Chain;
            Wishes = new TennisWishes((what, why) => Ask(what, why));
        }

        public Phase Phase => Chain.Truth.Phase;

        // What TennisMatch has to say of itself.
        public bool IsMyFixOpen
        {
            get
            {
                for (int next = 0; Chain.TryOpenAsk(ref next, out AskMessage ask);)
                {
                    if (ask.What == AskKind.Fix)
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        bool IMatchState.IsFriendReady => IsFriendReady;

        public bool FriendWants(out FixTo fix)
        {
            bool wants = Chain.FriendWants(out AskMessage ask);
            fix = ask.Fix;
            return wants;
        }

        public void Ask(AskKind what, byte why = 0, FixTo fix = default)
        {
            if (Chain.Ask(what, why, fix) != 0)
            {
                AskMessage ask = Chain.LastAsk;
                Out.Enqueue(friend => ChainPair.GiveAsk(friend.Chain, ask));
            }
        }

        public void Say(ChainLink link)
        {
            if (!Chain.Commit(ref link))
            {
                throw new InvalidOperationException(Chain.Problem);
            }
            Out.Enqueue(friend =>
            {
                if (!ChainPlayer.TryOpen(ChainPlayer.Pack(link, 3), 3, Me, out ChainLink read) || friend.Chain.Take(read, 0) != Arrival.Applied)
                {
                    throw new InvalidOperationException(friend.Chain.Problem);
                }
            });
        }

        public PageFacts Facts => new()
        {
            Game = GameKind.Points, Phase = Phase, Opened = Opened, HasSeenCard = true, IsWindowOpen = IsWindowOpen, CanFix = WrongCall.CanChange,
            DoesFriendFix = WrongCall.IsTheirs, IsMyFixOpen = WrongCall.IsMine, HaveSaidReady = Wishes.HasSaidReady,
        };

        public void Frame(double now, bool isNext)
        {
            while (Chain.HasWord && Chain.TryRuleAsk(out RuleMessage rule))
            {
                Say(new ChainLink { Kind = LinkKind.Rule, Rule = rule });
            }
            if (isNext && Chain.HasWord && Phase == Phase.Called)
            {
                Say(ChainPlayer.Rule(RuleKind.Next));
            }
            Wishes.Want(TennisPause.Away, IsWindowOpen, Phase);
            Wishes.Want(TennisPause.Ship, IsAlarm, Phase);
            Wishes.Poll(Phase, false, now);
            WrongCall.See(Chain.Truth, Chain.Count, this);
            Refusals += WrongCall.WasRefused ? 1 : 0;
            PageFacts facts = Facts;
            Opened = facts.Opened = TennisPages.StillOpened(facts);
            Page = TennisPages.Choose(facts);
            Buttons = TennisPages.Buttons(Page, facts);
            bool isReady = TennisPages.IsReady(Page, facts) && !Wishes.IsPaused && !Chain.IsFixOpen;
            if (isReady != IsReady)
            {
                IsReady = isReady;
                Out.Enqueue(friend => friend.IsFriendReady = isReady);
            }
        }

        /// <summary>I have the ball in my hand and could throw it up.</summary>
        public bool CanServe => Chain.HasWord && Phase == Phase.Hold && IsReady && IsFriendReady;

        /// <returns>False when this button isn't there.</returns>
        public bool Press(PanelButton button)
        {
            if (!TennisPages.Has(Buttons, button) || TennisPages.IsRally(Phase) || IsWindowOpen)
            {
                return false;
            }
            switch (button)
            {
                case PanelButton.WrongCall:
                    Opened = PageKind.WrongCall;
                    break;
                case PanelButton.PlayAgain:
                case PanelButton.MyPoint:
                case PanelButton.FriendsPoint:
                    Opened = PageKind.None;
                    FixTo fix = TennisPages.FixFor(button, Me);
                    if (WrongCall.WouldChange(Me, fix))
                    {
                        Ask(AskKind.Fix, 0, fix);
                    }
                    break;
                case PanelButton.Yes:
                    Ask(AskKind.Agree, 1);
                    break;
                case PanelButton.NotYet:
                    Ask(AskKind.Withdraw, 1);
                    break;
                case PanelButton.Back when Page == PageKind.FixWaits:
                    WrongCall.TakeBack();
                    Ask(AskKind.Withdraw);
                    break;
                case PanelButton.SitsWrong:
                    Opened = PageKind.Sits;
                    break;
                case PanelButton.Keep:
                case PanelButton.Back:
                    Opened = PageKind.None;
                    break;
                case PanelButton.TimeOut:
                    Wishes.Want(TennisPause.TimeOut, true, Phase);
                    break;
                case PanelButton.Ready:
                    Wishes.SayReady(Phase);
                    break;
                default:
                    return false;
            }
            return true;
        }
    }

    public readonly Pc A, B;
    public double Now { get; private set; }

    /// <summary>A server waits before "Next" for a while, so what happens in that time can be tried out, too.</summary>
    public bool IsNextHeld;

    public QuestionTable(byte bestOf = 3)
    {
        MatchRules rules = ChainPlayer.Rules(PlayMode.Match, ServeRules.Normal, bestOf, Side.A);
        A = new Pc(Side.A, rules);
        B = new Pc(Side.B, rules);
        Settle();
    }

    public Pc Other(Pc pc) => pc == A ? B : A;

    public Pc Server => A.Chain.HasWord ? A : B;

    public ScoreNow Score => A.Chain.Truth.Score;

    public void Frame(Pc pc, double seconds = 0.02)
    {
        Now += seconds;
        pc.Frame(Now, !IsNextHeld);
    }

    /// <summary>The oldest message of this PC arrives.</summary>
    public bool Deliver(Pc from)
    {
        bool any = from.Out.Count > 0;
        if (any)
        {
            from.Out.Dequeue()(Other(from));
        }
        return any;
    }

    /// <summary>Everything arrives, and both have seen it.</summary>
    public void Settle()
    {
        for (int i = 0; i < 12; i++)
        {
            Frame(A);
            Frame(B);
            while (Deliver(A) | Deliver(B))
            {
            }
        }
        Frame(A);
        Frame(B);
    }

    /// <summary>Presses it and lets it take effect on both.</summary>
    public bool Press(Pc pc, PanelButton button)
    {
        bool isThere = pc.Press(button);
        Settle();
        return isThere;
    }

    /// <summary>A rally that this player wins.</summary>
    public void Play(Side winner)
    {
        Serve(winner);
        Settle();
    }

    private void Serve(Side winner)
    {
        Pc server = Server;
        ChainLink hit = server.Player.Hit(HitKind.Serve, 0);
        server.Say(hit);
        Pass(server);
        Pc hitter = server;
        if (server.Me != winner)
        {
            hitter = Other(server);
            hit = hitter.Player.Hit(HitKind.Return, 0);
            hitter.Say(hit);
            Pass(hitter);
        }
        Other(hitter).Say(ChainPair.Missed(hit));
    }

    /// <summary>What this one has said until now has arrived.</summary>
    public void Pass(Pc from)
    {
        while (Deliver(from))
        {
        }
    }

    /// <summary>The server throws the ball up and lets it drop.</summary>
    public void DropToss()
    {
        const byte TossAgain = 20;
        Server.Say(ChainPlayer.Rule(RuleKind.Again, TossAgain));
        Settle();
    }

    public bool AreSame => A.Chain.Count == B.Chain.Count && A.Chain.Truth.Checksum() == B.Chain.Truth.Checksum();

    /// <summary>A serve may come, or the match is over and nothing is open.</summary>
    public bool GoesOn => Server.CanServe || (Score.IsOver && A.Phase == Phase.Over && B.Phase == Phase.Over && !A.Chain.IsFixOpen && !B.Chain.IsFixOpen);

    public override string ToString() => $"A: {Line(A)}; B: {Line(B)}";

    private static string Line(Pc pc) => $"{pc.Phase}, {pc.Page}{(pc.IsReady ? ", ready" : "")}{(pc.Chain.IsFixOpen ? ", a question open" : "")}";
}
