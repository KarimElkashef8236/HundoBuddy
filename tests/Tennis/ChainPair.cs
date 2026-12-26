using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other tests have one, too.

/// <summary>Two chains, and a message goes from one to the other when the test says so.</summary>
internal sealed class ChainPair
{
    public readonly ChainPlayer PlayerA, PlayerB;

    /// <summary>All calls so far, as both PCs heard them.</summary>
    public readonly List<Call> Calls = new();

    public ChainPair(PlayMode mode = PlayMode.Match, ServeRules serve = ServeRules.Normal, byte bestOf = 1)
    {
        MatchRules rules = ChainPlayer.Rules(mode, serve, bestOf, Side.A);
        PlayerA = new ChainPlayer(rules, Side.A, new Random(1));
        PlayerB = new ChainPlayer(rules, Side.B, new Random(2));
    }

    public TennisChain A => PlayerA.Chain;
    public TennisChain B => PlayerB.Chain;
    public ScoreNow Score => A.Truth.Score;

    public bool AreSame => A.Count == B.Count && A.Truth.Checksum() == B.Truth.Checksum();

    private TennisChain Other(TennisChain chain) => chain == A ? B : A;

    /// <summary>Whoever has the word says it. It isn't on the other PC yet.</summary>
    public ChainLink Say(ChainLink link)
    {
        TennisChain from = A.HasWord ? A : B;
        if (!from.Commit(ref link))
        {
            throw new InvalidOperationException(from.Problem);
        }
        Calls.Add(link.Kind == LinkKind.End ? link.End.Call : link.Kind == LinkKind.Rule ? from.Truth.LastCall : default);
        return link;
    }

    /// <summary>It reaches the friend, packed and unpacked.</summary>
    public Arrival Give(TennisChain to, ChainLink link, double now = 0) =>
        ChainPlayer.TryOpen(ChainPlayer.Pack(link, 3), 3, to == A ? Side.B : Side.A, out ChainLink read) ? to.Take(read, now) : Arrival.Trouble;

    public ChainLink SayAndGive(ChainLink link)
    {
        TennisChain to = A.HasWord ? B : A;
        link = Say(link);
        if (Give(to, link) != Arrival.Applied)
        {
            throw new InvalidOperationException(to.Problem);
        }
        return link;
    }

    public ChainLink Hit(byte card = 0) => (A.HasWord ? PlayerA : PlayerB).Hit(ChainRules.IsRally(A.Truth.Phase) ? HitKind.Return : HitKind.Serve, card);

    /// <summary>The ball landed, and whoever has the word didn't get it.</summary>
    public static ChainLink Missed(ChainLink hit)
    {
        bool isServe = hit.Hit.Launch.Kind == HitKind.Serve;
        return new ChainLink { Kind = LinkKind.End, End = new EndMessage { Passed = (byte)(isServe ? 2 : 1), Fact = Fact.Floor } };
    }

    /// <summary>The winner scores with a serve or with the first return. Goes on until the next one may serve.</summary>
    public void Point(Side winner, bool isNext = true)
    {
        ChainLink hit = SayAndGive(Hit());
        if (hit.Hit.Launch.By != winner)
        {
            hit = SayAndGive(Hit());
        }
        SayAndGive(Missed(hit));
        if (isNext)
        {
            SayAndGive(ChainPlayer.Rule(RuleKind.Next));
            BothReady();
        }
    }

    /// <summary>After a game or in its middle the players change ends, and say when they stand there.</summary>
    public void BothReady()
    {
        for (Side side = Side.A; side <= Side.B && A.Truth.Phase is Phase.Ends or Phase.Interval; side++)
        {
            ChainLink ready = ChainPlayer.Rule(RuleKind.Ready);
            ready.Rule.Who = side;
            SayAndGive(ready);
        }
    }

    public AskMessage Ask(TennisChain from, AskKind what, byte why = 0, FixTo fix = default, bool isGiven = true)
    {
        from.Ask(what, why, fix);
        AskMessage ask = from.LastAsk;
        if (isGiven)
        {
            GiveAsk(Other(from), ask);
        }
        return ask;
    }

    public static void GiveAsk(TennisChain to, AskMessage ask)
    {
        if (Codec.TryRead(ask.Number, Codec.Pack(ask, 3), 3, out AskMessage read))
        {
            to.TakeAsk(read);
        }
    }

    /// <summary>Whoever has the word answers what is open, as TennisMatch does it in every frame. Returns what was ruled.</summary>
    public string RuleAll()
    {
        var ruled = new List<string>();
        while (true)
        {
            TennisChain from = A.HasWord ? A : B;
            if (from.MustEndFirst(out EndMessage end))
            {
                SayAndGive(new ChainLink { Kind = LinkKind.End, End = end });
                ruled.Add("End");
            }
            else if (from.TryRuleAsk(out RuleMessage rule))
            {
                SayAndGive(new ChainLink { Kind = LinkKind.Rule, Rule = rule });
                ruled.Add(rule.What + (rule.Why != 0 ? rule.Why.ToString() : ""));
            }
            else
            {
                return string.Join(" ", ruled);
            }
        }
    }

    /// <summary>Neither PC has an open ask.</summary>
    public bool IsQuiet => !HasOpenAsk(A) && !HasOpenAsk(B) && !A.TryRuleAsk(out _) && !B.TryRuleAsk(out _) && !A.IsFixOpen && !B.IsFixOpen;

    // A no is said a few times more, but nothing waits for it.
    private static bool HasOpenAsk(TennisChain chain)
    {
        for (int next = 0; chain.TryOpenAsk(ref next, out AskMessage ask);)
        {
            if (ask.What != AskKind.Withdraw)
            {
                return true;
            }
        }
        return false;
    }
}
